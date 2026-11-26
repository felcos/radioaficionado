using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;
using RadioAficionado.Nativo.Sdr;
using RadioAficionado.Servicio.Hubs;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Sdr;

/// <summary>
/// Registro en DI del SDR avanzado del Servicio (PRP sdr-avanzado): motor de receptores virtuales (ya registrado por la capa nativa),
/// memorias, perfiles, invitaciones minimas con revocacion persistente, politica y servicio de comparticion, y el dueno del SDR.
/// </summary>
public static class ConfiguracionSdrServicio
{
    /// <summary>Registra el SDR del Servicio.</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c>, <c>Sdr:CarpetaGrabaciones</c>, <c>Sdr:MaximoOyentes</c>, <c>Sdr:SubidaKbps</c>).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarSdrServicio(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");
        string grabaciones = configuracion?["Sdr:CarpetaGrabaciones"] is { Length: > 0 } g ? g : Path.Combine(carpeta, "sdr", "grabaciones");
        int subidaKbps = int.TryParse(configuracion?["Sdr:SubidaKbps"], out int k) && k > 0 ? k : 512;
        int maximoOyentes = int.TryParse(configuracion?["Sdr:MaximoOyentes"], out int m) && m > 0 ? m : 3;

        servicios.AddSingleton(_ => new AlmacenMemoriasSdr(Path.Combine(carpeta, "memorias-sdr.json")));
        servicios.AddSingleton(_ => new RepositorioPerfilesSdr(Path.Combine(carpeta, "sdr-perfiles.json")));
        servicios.AddSingleton(sp => new ProveedorInvitacionesSdrMinimo(
            Path.Combine(carpeta, "invitaciones-sdr.json"),
            Path.Combine(carpeta, "invitaciones-sdr.clave"),
            sp.GetService<TimeProvider>()));
        // Invitaciones del SDR: por defecto sobre la tabla UNICA de la estacion compartida (PRP estacion-compartida-roles; "Sdr:Invitaciones" =
        // "minimo" vuelve al proveedor transitorio con tokens firmados). Los tokens del proveedor minimo ya emitidos dejan de valer al cambiar.
        servicios.AddSingleton<IProveedorInvitacionesSdr>(sp =>
        {
            if (string.Equals(configuracion?["Sdr:Invitaciones"], "minimo", StringComparison.OrdinalIgnoreCase))
            {
                return sp.GetRequiredService<ProveedorInvitacionesSdrMinimo>();
            }

            RadioAficionado.Servicio.EstacionCompartida.PoliticaEstacionLocal politica = sp.GetRequiredService<RadioAficionado.Servicio.EstacionCompartida.PoliticaEstacionLocal>();
            RadioAficionado.Servicio.EstacionCompartida.AlmacenInvitacionesServicio almacen = new(
                politica,
                new RadioAficionado.Infraestructura.EstacionCompartida.AlmacenInvitacionesJson(Path.Combine(carpeta, "invitaciones-estacion-local.json"), Guid.Empty));
            return new RadioAficionado.Infraestructura.EstacionCompartida.ProveedorInvitacionesSdrEstacion(
                almacen,
                () => sp.GetRequiredService<PoliticaComparticionSdr>().LimitesPorDefecto(),
                sp.GetService<TimeProvider>());
        });
        servicios.AddSingleton(sp =>
        {
            RegionItu region = RegionItu.Region1;
            try
            {
                IServicioConfiguracion? config = sp.GetService<IServicioConfiguracion>();
                if (config is not null)
                {
                    region = config.CargarAsync().GetAwaiter().GetResult().Estacion.RegionItu;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException)
            {
                // Sin configuracion legible se usa la Region 1 (la mas restrictiva en bandas por defecto).
            }

            return new PoliticaComparticionSdr(region);
        });
        servicios.AddSingleton(sp => new ServicioComparticionSdr(
            sp.GetRequiredService<IProveedorInvitacionesSdr>(),
            sp.GetRequiredService<MotorReceptores>(),
            sp.GetRequiredService<PoliticaComparticionSdr>(),
            PoliticaComparticionSdr.MaximoOyentesPorSubida(subidaKbps, CodecDeRespaldoKbps, maximoOyentes),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<ServicioComparticionSdr>>()));
        servicios.AddSingleton(sp => new ServicioSdr(
            sp.GetRequiredService<MotorReceptores>(),
            sp.GetRequiredService<IReceptorSdr>(),
            sp.GetRequiredService<IProveedorInvitacionesSdr>(),
            sp.GetRequiredService<ServicioComparticionSdr>(),
            sp.GetRequiredService<PoliticaComparticionSdr>(),
            sp.GetRequiredService<AlmacenMemoriasSdr>(),
            sp.GetRequiredService<RepositorioPerfilesSdr>(),
            sp.GetRequiredService<IHubContext<HubSdr, IClienteHubSdr>>(),
            sp.GetRequiredService<ILogger<ServicioSdr>>(),
            grabaciones,
            sp.GetService<ClienteRelaySignalR>(),
            sp.GetService<IRegistroDecodificadores>(),
            sp.GetService<IDxCluster>()));
        servicios.AddHostedService(sp => sp.GetRequiredService<ServicioSdr>());
        return servicios;
    }

    /// <summary>Tasa del codec de respaldo de audio de invitados (G.711 mu-law a 8 kHz) en kbit/s.</summary>
    public const int CodecDeRespaldoKbps = 64;
}
