using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Demo;
using RadioAficionado.Nativo.ModosDigitales.Sintetico;
using RadioAficionado.Servicio.Interoperabilidad;

namespace RadioAficionado.Servicio.Demo;

/// <summary>
/// Filtro global del modo demo: mientras la aplicacion esta en demo o reproduccion, las llamadas que cambian el estado de los subsistemas
/// con salida al exterior (confirmaciones, Wavelog y UDP, correo, Packet, SDR real, seguimiento de satelites, conexion del radio real)
/// responden 409 con el codigo <c>Demo_Err_BloqueadoEnDemo</c>. Es la segunda barrera: la primera es el conmutador de cada servicio.
/// </summary>
public sealed class FiltroModoDemo : IAsyncActionFilter
{
    /// <summary>Codigo estable del bloqueo.</summary>
    public const string CodigoBloqueo = "Demo_Err_BloqueadoEnDemo";

    private static readonly HashSet<string> _controladoresConSalida = new(StringComparer.Ordinal)
    {
        "ConfirmacionesApi", "InteropApi", "CorreoApi", "Correo", "PacketApi", "SdrApi", "SeguimientoSatelitesApi", "SatelitesApi", "ControlRigApi"
    };

    private readonly IServicioModoDemo _modo;

    /// <summary>Crea el filtro.</summary>
    /// <param name="modo">Estado del modo.</param>
    public FiltroModoDemo(IServicioModoDemo modo)
    {
        _modo = modo;
    }

    /// <inheritdoc />
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        if (_modo.EsSimulado && context.ActionDescriptor is ControllerActionDescriptor accion && _controladoresConSalida.Contains(accion.ControllerName))
        {
            string metodo = context.HttpContext.Request.Method;
            bool lectura = HttpMethods.IsGet(metodo) || HttpMethods.IsHead(metodo) || HttpMethods.IsOptions(metodo);
            if (!lectura)
            {
                context.Result = new ObjectResult(new { mensaje = "Modo demo activo: esta operacion esta bloqueada.", codigoMensaje = CodigoBloqueo })
                {
                    StatusCode = StatusCodes.Status409Conflict
                };
                return Task.CompletedTask;
            }
        }

        return next();
    }
}

/// <summary>Registro en DI del modo demo y de las sesiones (PRP modo-demo-grabacion).</summary>
public static class ConfiguracionModoDemoServicio
{
    /// <summary>
    /// Registra el modo demo. Debe llamarse DESPUES de registrar el audio, la infraestructura (libro de contactos) y el control del radio:
    /// sustituye el audio y el libro por sus conmutadores y anade el filtro global de la API.
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>Demo:CarpetaSesiones</c>, <c>Demo:UsarAudioSintetico</c>, <c>Demo:CuotaSesionesMb</c>).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarModoDemo(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpetaDatos = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } c
            ? c
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");
        ConfiguracionModoDemo ajustes = new()
        {
            CarpetaSesiones = configuracion?["Demo:CarpetaSesiones"] is { Length: > 0 } s ? s : Path.Combine(carpetaDatos, "sesiones"),
            UsarAudioSintetico = configuracion?.GetValue<bool?>("Demo:UsarAudioSintetico") ?? false,
            CuotaSesionesBytes = (configuracion?.GetValue<long?>("Demo:CuotaSesionesMb") ?? 0) * 1024L * 1024L,
            VersionAplicacion = typeof(ConfiguracionModoDemoServicio).Assembly.GetName().Version?.ToString(3) ?? "1.0"
        };

        servicios.TryAddSingleton(TimeProvider.System);
        servicios.AddSingleton(ajustes);
        servicios.AddSingleton<EstadoModoDemo>();
        servicios.AddSingleton<IServicioModoDemo>(sp => sp.GetRequiredService<EstadoModoDemo>());
        servicios.AddSingleton(sp => new PipelineAudioSimulado(sp.GetRequiredService<TimeProvider>()));
        servicios.AddSingleton<RepositorioQsoDemo>();
        servicios.AddSingleton<IGeneradorSenalSintetica>(sp => new GeneradorSenalSintetica(sp.GetService<ICodificadorTonos>()));
        servicios.AddSingleton<IParticipanteModoDemo, ParticipanteSdrDemo>();
        servicios.AddSingleton<IParticipanteModoDemo, ParticipantePacketDemo>();

        // Conmutadores: el resto del Servicio sigue pidiendo IAudioPipeline e IRepositorioQso y recibe la fuente real o la simulada.
        Decorar<IAudioPipeline>(servicios, (sp, real) => new PipelineAudioConmutable(real, sp.GetRequiredService<PipelineAudioSimulado>(), sp.GetRequiredService<IServicioModoDemo>()));
        Decorar<IRepositorioQso>(servicios, (sp, real) => new RepositorioQsoConmutable(real, sp.GetRequiredService<RepositorioQsoDemo>(), sp.GetRequiredService<IServicioModoDemo>()));

        servicios.AddSingleton<ServicioModoDemo>();
        servicios.AddSingleton(sp => new RepositorioSesionesEnDisco(ajustes.CarpetaSesiones, ajustes.CuotaSesionesBytes));
        servicios.AddSingleton<ServicioSesiones>();
        servicios.AddSingleton(sp => new ServicioKiosco(sp.GetRequiredService<ServicioModoDemo>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<ServicioKiosco>>(), Path.Combine(carpetaDatos, "demo-kiosco.clave")));

        servicios.AddHostedService<ArranqueModoDemo>();
        servicios.Configure<MvcOptions>(opciones => opciones.Filters.Add<FiltroModoDemo>());
        return servicios;
    }

    /// <summary>Sustituye un servicio registrado por un decorador que recibe el original (conserva el tiempo de vida).</summary>
    private static void Decorar<TServicio>(IServiceCollection servicios, Func<IServiceProvider, TServicio, TServicio> fabrica)
        where TServicio : class
    {
        ServiceDescriptor? original = servicios.LastOrDefault(d => d.ServiceType == typeof(TServicio));
        if (original is null)
        {
            return;
        }

        servicios.Remove(original);
        Func<IServiceProvider, TServicio> crearOriginal = sp =>
        {
            if (original.ImplementationFactory is not null)
            {
                return (TServicio)original.ImplementationFactory(sp);
            }

            if (original.ImplementationInstance is not null)
            {
                return (TServicio)original.ImplementationInstance;
            }

            return (TServicio)ActivatorUtilities.CreateInstance(sp, original.ImplementationType!);
        };

        servicios.Add(new ServiceDescriptor(typeof(TServicio), sp => fabrica(sp, crearOriginal(sp)), original.Lifetime));
    }
}

/// <summary>Engancha las sesiones a los eventos de la estacion al arrancar y avisa en el registro de las grabaciones sin cerrar que se pueden recuperar.</summary>
public sealed class ArranqueModoDemo : IHostedService
{
    private readonly ServicioSesiones _sesiones;
    private readonly ILogger<ArranqueModoDemo> _logger;

    /// <summary>Crea el servicio de arranque.</summary>
    /// <param name="sesiones">Sesiones.</param>
    /// <param name="logger">Registro.</param>
    public ArranqueModoDemo(ServicioSesiones sesiones, ILogger<ArranqueModoDemo> logger)
    {
        _sesiones = sesiones;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            _sesiones.Enganchar();
            IReadOnlyList<Dominio.Demo.ResumenSesion> sinCerrar = (await _sesiones.Biblioteca.ListarAsync(null, cancellationToken).ConfigureAwait(false)).Where(s => s.Estado == "sin_cerrar").ToList();
            if (sinCerrar.Count > 0)
            {
                _logger.LogWarning("Hay {Cantidad} grabaciones de sesion sin cerrar que se pueden recuperar desde la pantalla de Demo.", sinCerrar.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo preparar el modo demo al arrancar.");
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
