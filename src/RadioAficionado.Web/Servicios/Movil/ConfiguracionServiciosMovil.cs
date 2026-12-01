using Microsoft.Extensions.Options;
using RadioAficionado.Dominio.Movil;

namespace RadioAficionado.Web.Servicios.Movil;

/// <summary>Registro en DI de los servicios de la app movil (PRP movil-control-remoto).</summary>
public static class ConfiguracionServiciosMovil
{
    /// <summary>
    /// Registra opciones (seccion <c>Movil</c>), servicio de dispositivos y de sesion (la misma instancia por peticion), tickets del
    /// hub, registro de revocados, conexiones y suscripciones, limitador de login, cache de gracia y proveedor push sin configurar.
    /// </summary>
    /// <param name="servicios">Servicios.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <returns>Los servicios.</returns>
    public static IServiceCollection AgregarServiciosMovil(this IServiceCollection servicios, IConfiguration configuracion)
    {
        servicios.Configure<OpcionesMovil>(configuracion.GetSection(OpcionesMovil.Seccion));
        servicios.AddMemoryCache();
        servicios.TryAddSingletonReloj();

        servicios.AddSingleton<FormatoTokenMovil>();
        servicios.AddSingleton<RegistroDispositivosRevocados>();
        servicios.AddSingleton<RegistroConexionesMovil>();
        servicios.AddSingleton<RegistroSuscripciones>();
        servicios.AddSingleton<CacheGraciaRotacion>();
        servicios.AddSingleton<ComprobadorVigenciaMovil>();
        servicios.AddSingleton(proveedor =>
            new TicketsHub(proveedor.GetRequiredService<TimeProvider>(), proveedor.GetRequiredService<IOptions<OpcionesMovil>>().Value.SegundosTicketHub));
        servicios.AddSingleton(proveedor =>
            new LimitadorLoginMovil(proveedor.GetRequiredService<TimeProvider>(), proveedor.GetRequiredService<IOptions<OpcionesMovil>>().Value.LoginPorMinutoYDireccion));
        servicios.AddSingleton<IProveedorPush, ProveedorPushNulo>();
        servicios.AddHostedService<VigilanteConexionesMovil>();

        servicios.AddScoped<ServicioDispositivosMovil>();
        servicios.AddScoped<IServicioDispositivosMovil>(p => p.GetRequiredService<ServicioDispositivosMovil>());
        servicios.AddScoped<IServicioSesionMovil>(p => p.GetRequiredService<ServicioDispositivosMovil>());
        // Buzon minimo de emergencias del movil (ADR-043): transito hacia la estacion de casa, no almacen.
        servicios.AddScoped<RepositorioBuzonEmergenciasMovilEf>();
        // El contenido se cifra en reposo con Data Protection (decorador); hacia fuera siempre en claro.
        servicios.AddScoped<RadioAficionado.Dominio.Movil.IRepositorioBuzonEmergenciasMovil>(p => new RepositorioBuzonEmergenciasMovilCifrado(
            p.GetRequiredService<RepositorioBuzonEmergenciasMovilEf>(),
            p.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(),
            p.GetRequiredService<Microsoft.Extensions.Logging.ILogger<RepositorioBuzonEmergenciasMovilCifrado>>()));
        servicios.AddScoped<ServicioBuzonEmergenciasMovil>();
        return servicios;
    }

    private static void TryAddSingletonReloj(this IServiceCollection servicios)
    {
        if (!servicios.Any(d => d.ServiceType == typeof(TimeProvider)))
        {
            servicios.AddSingleton(TimeProvider.System);
        }
    }
}
