using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Infraestructura.Aprs;
using RadioAficionado.Infraestructura.Packet;
using RadioAficionado.Nativo.Packet;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Packet;

/// <summary>
/// Registro en DI de Packet y APRS por radio (PRP packet-kiss-direwolf): enlaces con el TNC, transmision controlada, concentrador, mensajes,
/// baliza, digipeater, iGate, registro de tramas, Direwolf opcional y el orquestador. Todo arranca desactivado: la app solo escucha.
/// </summary>
public static class ConfiguracionPacketServicio
{
    /// <summary>Registra los servicios de Packet y APRS por radio.</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c> para la carpeta de datos).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarPacket(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");
        string carpetaPacket = Path.Combine(carpeta, "packet");

        servicios.AddSingleton(_ => new RepositorioConfiguracionPacket(Path.Combine(carpeta, "packet.json")));
        servicios.AddSingleton<ClienteKissTcp>();
        servicios.AddSingleton<ClienteKissSerie>();
        servicios.AddSingleton<ClienteAgw>();
        servicios.AddSingleton<EnlaceTncConmutable>();
        servicios.AddSingleton<IEnlaceTnc>(sp => sp.GetRequiredService<EnlaceTncConmutable>());

        servicios.AddSingleton(sp => new ProveedorEstacionPacket(sp.GetRequiredService<IServicioConfiguracion>(), sp.GetService<ServicioEstadoOperacion>()));
        servicios.AddSingleton<IProveedorEstacionPacket>(sp => sp.GetRequiredService<ProveedorEstacionPacket>());
        servicios.AddSingleton<IRegistroTramas>(sp =>
        {
            RepositorioConfiguracionPacket repo = sp.GetRequiredService<RepositorioConfiguracionPacket>();
            return new GrabadorTramas(carpetaPacket, () => repo.Actual.Registro, sp.GetService<ILogger<GrabadorTramas>>());
        });
        servicios.AddSingleton<IInterpretePaqueteAprs, InterpretePaqueteAprs>();

        servicios.AddSingleton(sp =>
        {
            RepositorioConfiguracionPacket repo = sp.GetRequiredService<RepositorioConfiguracionPacket>();
            return new ConcentradorAprs(sp.GetRequiredService<IInterpretePaqueteAprs>(), () => repo.Actual, sp.GetService<TimeProvider>());
        });
        servicios.AddSingleton(sp =>
        {
            RepositorioConfiguracionPacket repo = sp.GetRequiredService<RepositorioConfiguracionPacket>();
            return new ControladorTransmision(
                () => repo.Actual,
                sp.GetRequiredService<IProveedorEstacionPacket>(),
                sp.GetRequiredService<IEnlaceTnc>(),
                sp.GetRequiredService<ICoordinadorPtt>(),
                sp.GetService<IServicioCompliance>(),
                sp.GetRequiredService<IRegistroTramas>(),
                sp.GetService<TimeProvider>(),
                sp.GetService<ILogger<ControladorTransmision>>());
        });
        servicios.AddSingleton<IControladorTransmision>(sp => sp.GetRequiredService<ControladorTransmision>());
        servicios.AddSingleton<IEmisorAprs>(sp =>
        {
            RepositorioConfiguracionPacket repo = sp.GetRequiredService<RepositorioConfiguracionPacket>();
            return new EmisorAprsRf(() => repo.Actual, sp.GetRequiredService<IProveedorEstacionPacket>(), sp.GetRequiredService<IControladorTransmision>());
        });
        servicios.AddSingleton(sp => new ClienteAprsRf(sp.GetRequiredService<IEnlaceTnc>(), sp.GetRequiredService<IEmisorAprs>(), sp.GetService<ILogger<ClienteAprsRf>>()));

        servicios.AddSingleton<IAlmacenMensajesAprs>(_ => new AlmacenMensajesAprsJson(Path.Combine(carpeta, "mensajes-aprs.json")));
        servicios.AddSingleton(sp =>
        {
            RepositorioConfiguracionPacket repo = sp.GetRequiredService<RepositorioConfiguracionPacket>();
            IProveedorEstacionPacket estacion = sp.GetRequiredService<IProveedorEstacionPacket>();
            return new GestorMensajesAprs(
                sp.GetRequiredService<IEmisorAprs>(),
                sp.GetRequiredService<IAlmacenMensajesAprs>(),
                () => repo.Actual,
                () =>
                {
                    string basico = estacion.Indicativo.Split('-')[0];
                    return DireccionAx25.TryParse(basico, out DireccionAx25? d) ? new IdentificadorAprs(d.Indicativo, repo.Actual.Baliza.Ssid) : null;
                },
                sp.GetService<TimeProvider>(),
                sp.GetService<ILogger<GestorMensajesAprs>>());
        });
        servicios.AddSingleton(sp =>
        {
            RepositorioConfiguracionPacket repo = sp.GetRequiredService<RepositorioConfiguracionPacket>();
            return new ServicioBaliza(() => repo.Actual, sp.GetRequiredService<IProveedorEstacionPacket>(), sp.GetRequiredService<IEmisorAprs>(), sp.GetRequiredService<IControladorTransmision>(), sp.GetService<TimeProvider>(), sp.GetService<ILogger<ServicioBaliza>>());
        });
        servicios.AddSingleton(sp =>
        {
            RepositorioConfiguracionPacket repo = sp.GetRequiredService<RepositorioConfiguracionPacket>();
            return new ServicioDigipeater(() => repo.Actual, sp.GetRequiredService<IProveedorEstacionPacket>(), sp.GetRequiredService<IControladorTransmision>(), sp.GetService<TimeProvider>());
        });
        servicios.AddSingleton(sp =>
        {
            RepositorioConfiguracionPacket repo = sp.GetRequiredService<RepositorioConfiguracionPacket>();
            return new ServicioIgate(() => repo.Actual, sp.GetRequiredService<IProveedorEstacionPacket>(), sp.GetRequiredService<ConcentradorAprs>(), sp.GetRequiredService<IEmisorAprs>(), sp.GetRequiredService<IControladorTransmision>(), sp.GetService<TimeProvider>());
        });

        // Conexion propia con APRS-IS para el iGate: instancia aparte del cliente de APRS-IS de la interfaz de escritorio.
        servicios.AddSingleton<IPasarelaAprsIs>(sp => new ClienteAprsIs(sp.GetRequiredService<ILogger<ClienteAprsIs>>()));
        servicios.AddSingleton<IGestorProcesoTnc>(sp => new GestorProcesoDirewolf(carpetaPacket, null, sp.GetService<ILogger<GestorProcesoDirewolf>>()));

        servicios.AddSingleton<ServicioPacket>();
        servicios.AddHostedService(sp => sp.GetRequiredService<ServicioPacket>());
        return servicios;
    }
}
