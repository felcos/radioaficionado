using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Compliance;
using RadioAficionado.Infraestructura.Configuracion;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.DxCluster;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Activaciones;
using RadioAficionado.Infraestructura.Propagacion;
using RadioAficionado.Infraestructura.PskReporter;
using RadioAficionado.Infraestructura.Qsl;
using RadioAficionado.Infraestructura.Aprs;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Satelites;
using RadioAficionado.Infraestructura.Alertas;
using RadioAficionado.Infraestructura.Backup;
using RadioAficionado.Infraestructura.Sincronizacion;
using RadioAficionado.Infraestructura.Seguridad;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Infraestructura.Interoperabilidad;

namespace RadioAficionado.Infraestructura;

/// <summary>
/// Extensiones para registrar los servicios de la capa de infraestructura en el contenedor de DI.
/// </summary>
public static class ConfiguracionServicios
{
    /// <summary>
    /// Registra los servicios de infraestructura (repositorios, unidad de trabajo, DX Cluster) en el contenedor de DI.
    /// </summary>
    /// <param name="servicios">Colección de servicios.</param>
    /// <returns>La colección de servicios para encadenar llamadas.</returns>
    public static IServiceCollection AgregarCapaDeInfraestructura(this IServiceCollection servicios)
    {
        servicios.AddScoped<IRepositorioQso, RepositorioQso>();
        servicios.AddScoped<IRepositorioActivaciones, RepositorioActivaciones>();
        servicios.AddScoped<IUnidadDeTrabajo, UnidadDeTrabajo>();
        servicios.AddScoped<IServicioActivaciones, ServicioActivaciones>();
        servicios.AddSingleton<IDxCluster, ClienteDxCluster>();
        servicios.AddSingleton<IServicioCompliance, ServicioCompliance>();
        servicios.AddSingleton<ConfiguracionPskReporter>();
        servicios.AddSingleton<IPskReporter, ClientePskReporter>();
        servicios.AddSingleton<IServicioConfiguracion, ServicioConfiguracionJson>();

        // Confirmaciones externas (LoTW, eQSL, Club Log)
        servicios.AddSingleton<ConfiguracionLoTW>();
        servicios.AddSingleton<ConfiguracionEQsl>();
        servicios.AddSingleton<ConfiguracionClubLog>();
        servicios.TryAddSingleton(TimeProvider.System);
        servicios.AddSingleton<ConfiguracionConfirmaciones>();
        servicios.AddSingleton<ControlEnviosConfirmaciones>();
        servicios.AddSingleton<IEjecutorProcesos, EjecutorProcesos>();
        servicios.AddSingleton<IFirmadorLoTW, FirmadorTqsl>();
        servicios.AddSingleton<IAlmacenCredenciales>(
            _ => new AlmacenCredencialesProtegido(AlmacenCredencialesProtegido.ObtenerCarpetaPorDefecto()));
        servicios.AgregarClientesDeConfirmaciones();
        servicios.AddScoped<IRepositorioConfirmaciones, RepositorioConfirmaciones>();
        servicios.AddScoped<IServicioConfirmaciones, ServicioConfirmaciones>();
        servicios.AddScoped<IServicioEnvioConfirmaciones, ServicioEnvioConfirmaciones>();
        servicios.AddScoped<IServicioQslPapel, ServicioQslPapel>();
        servicios.AddSingleton<EstadoAutomatizacionConfirmaciones>();
        servicios.AddScoped<IServicioPanelConfirmaciones, ServicioPanelConfirmaciones>();
        servicios.AddSingleton<EjecutorAutomatizacionConfirmaciones>();
        servicios.AddSingleton<BucleAutomatizacionConfirmaciones>();
        // Fase 7: estado de confirmaciones hacia la Web (opcional, desactivado por defecto)
        servicios.AddSingleton<EstadoSincronizacionConfirmaciones>();
        servicios.AddHttpClient<IPuertaConfirmacionesWeb, PuertaConfirmacionesWebHttp>().RemoveAllLoggers();
        servicios.AddScoped<ISincronizadorConfirmaciones, SincronizadorConfirmaciones>();

        // Interoperabilidad del log: estado de entrega, campos ADIF conservados, importacion y Wavelog
        servicios.AddScoped<IRepositorioEntregas, RepositorioEntregas>();
        servicios.AddScoped<IRepositorioCamposAdif, RepositorioCamposAdif>();
        servicios.AddScoped<IServicioImportacionContactos, ServicioImportacionContactos>();
        servicios.AddScoped<IServicioEntregaWavelog, ServicioEntregaWavelog>();
        servicios.AddSingleton<EstadoEntregaWavelogEnMemoria>();
        servicios.AddSingleton<ServicioTablaPrefijos>();
        // Sin registradores de peticiones: la clave de la API viaja en el cuerpo y nunca debe llegar a los registros (Art. 6)
        servicios.AddHttpClient<IClienteWavelog, ClienteWavelog>().RemoveAllLoggers();

        // Propagacion HF
        servicios.AddSingleton<ConfiguracionPropagacion>();
        servicios.AddSingleton<IServicioPropagacion, ServicioPropagacion>();

        // Cliente de datos solares en tiempo real (NOAA + N0NBH)
        servicios.AddHttpClient<IClienteDatosSolares, ClienteDatosSolares>();

        // Sincronización de QSOs con la API web
        servicios.AddHttpClient<IServicioSincronizacion, ServicioSincronizacion>();

        // Generador de tarjetas QSL digitales
        servicios.AddSingleton<IGeneradorQsl, GeneradorQslSkia>();

        // APRS-IS (Automatic Packet Reporting System)
        servicios.AddSingleton<IServicioAprs, ClienteAprsIs>();

        // Alertas de DX Cluster
        servicios.AddSingleton<IServicioAlertas, ServicioAlertas>();

        // Backup automatico
        servicios.AddSingleton<IServicioBackup, ServicioBackup>();

        // Tracking de satélites amateur
        servicios.AddSingleton<ConfiguracionSatelites>();
        servicios.AddSingleton<IAlmacenTle>(sp => new AlmacenTleEnDisco(
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado", "tle-cache.txt"),
            sp.GetService<Microsoft.Extensions.Logging.ILogger<AlmacenTleEnDisco>>()));
        // Un unico servicio con estado (copia de TLE en memoria y en disco, espera de reintentos) para las dos interfaces.
        servicios.AddSingleton<ServicioSatelites>(sp => new ServicioSatelites(
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ServicioSatelites>>(),
            new System.Net.Http.HttpClient(new System.Net.Http.SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10) }),
            sp.GetRequiredService<ConfiguracionSatelites>(),
            sp.GetRequiredService<IAlmacenTle>(),
            sp.GetService<TimeProvider>()));
        servicios.AddSingleton<IServicioSatelites>(sp => sp.GetRequiredService<ServicioSatelites>());
        servicios.AddSingleton<IFuenteElementosOrbitales>(sp => sp.GetRequiredService<ServicioSatelites>());

        return servicios;
    }

    /// <summary>
    /// Registra los clientes HTTP de LoTW, eQSL y Club Log SIN los registradores de peticiones de
    /// <c>IHttpClientFactory</c>: por defecto estos registran la URL completa y la descarga de LoTW lleva
    /// usuario y contraseña en la query (Art. 6: ninguna credencial en los registros).
    /// </summary>
    /// <param name="servicios">Colección de servicios.</param>
    /// <returns>La colección de servicios para encadenar llamadas.</returns>
    public static IServiceCollection AgregarClientesDeConfirmaciones(this IServiceCollection servicios)
    {
        servicios.AddHttpClient<IClienteLoTW, ClienteLoTW>().RemoveAllLoggers();
        servicios.AddHttpClient<IClienteEQsl, ClienteEQsl>().RemoveAllLoggers();
        servicios.AddHttpClient<IClienteClubLog, ClienteClubLog>().RemoveAllLoggers();
        return servicios;
    }
}
