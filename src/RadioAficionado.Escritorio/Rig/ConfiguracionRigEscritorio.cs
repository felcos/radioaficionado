using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Escritorio.Rig;

/// <summary>
/// Registro en DI del control de radio de Escritorio: es un cliente del Servicio, sin control directo del hardware.
/// </summary>
public static class ConfiguracionRigEscritorio
{
    /// <summary>
    /// Registra <see cref="IControlRig"/> como <see cref="ClienteRigServicio"/> (singleton) con su localizador del Servicio.
    /// No registra ni instancia <c>ClienteCatSerial</c> ni <c>ClienteRigctld</c>.
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="opciones">Opciones del Servicio local (por defecto las predeterminadas).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarControlRigEscritorio(this IServiceCollection servicios, OpcionesServicioLocal? opciones = null)
    {
        OpcionesServicioLocal efectivas = opciones ?? OpcionesServicioLocal.Predeterminadas();

        servicios.AddSingleton(efectivas);
        servicios.AddSingleton<IComprobadorSaludServicio, ComprobadorSaludServicioHttp>();
        servicios.AddSingleton<ILanzadorProcesos, LanzadorProcesosSistema>();
        servicios.AddSingleton<ILocalizadorServicioLocal>(sp => new LocalizadorServicioLocal(
            sp.GetRequiredService<IComprobadorSaludServicio>(),
            sp.GetRequiredService<ILanzadorProcesos>(),
            sp.GetRequiredService<OpcionesServicioLocal>(),
            null,
            sp.GetService<ILogger<LocalizadorServicioLocal>>()));
        servicios.AddSingleton<IConexionHubRig>(sp => new ConexionHubRigSignalR(sp.GetRequiredService<OpcionesServicioLocal>().UrlHub));
        servicios.AddSingleton<ClienteRigServicio>(sp => new ClienteRigServicio(
            sp.GetRequiredService<IConexionHubRig>(),
            sp.GetRequiredService<ILocalizadorServicioLocal>(),
            sp.GetService<ILogger<ClienteRigServicio>>()));
        servicios.AddSingleton<IControlRig>(sp => sp.GetRequiredService<ClienteRigServicio>());
        servicios.AddSingleton<IClientePerfilesRig>(sp => sp.GetRequiredService<ClienteRigServicio>());
        return servicios;
    }
}
