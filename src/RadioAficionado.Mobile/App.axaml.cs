using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.Markup.Xaml;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Serilog;
using RadioAficionado.Aplicacion;
using RadioAficionado.Infraestructura;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Sqlite;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.ViewModels;
using RadioAficionado.Mobile.Vistas;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Interfaz.Temas;

namespace RadioAficionado.Mobile;

/// <summary>
/// Aplicación principal de Avalonia Mobile con inyección de dependencias.
/// Registra únicamente los servicios relevantes para la versión móvil:
/// logbook, propagación, mapa y configuración. No registra servicios de
/// hardware (rig, audio, rotador) que no aplican en dispositivos móviles.
/// </summary>
public class App : Application
{
    /// <summary>
    /// Contenedor de servicios de la aplicación móvil.
    /// </summary>
    public static ServiceProvider? Servicios { get; private set; }

    /// <summary>
    /// Registro de los servicios propios de la plataforma (almacen seguro, biometria, vibracion, pantalla encendida, push). Los heads
    /// de Android e iOS lo asignan antes de arrancar la app; sin el se usan versiones sin funcionalidad (sin almacen seguro la app
    /// no guarda la sesion).
    /// </summary>
    public static Action<IServiceCollection>? RegistrarPlataforma { get; set; }

    /// <summary>
    /// Inicializa los recursos XAML de la aplicación.
    /// </summary>
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>
    /// Configura Serilog, registra todos los servicios en el contenedor de DI
    /// y lanza la vista principal móvil.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File("logs/radioaficionado-mobile-.log", rollingInterval: RollingInterval.Day)
            .WriteTo.Console()
            .CreateLogger();

        ServiceCollection coleccion = new ServiceCollection();
        ConfigurarServicios(coleccion);
        Servicios = coleccion.BuildServiceProvider();

        AplicarMigraciones(Servicios);

        // Tema inicial: se aplica el de por defecto (o el del sistema si pide contraste) de forma sincrona,
        // antes de crear la ventana, para que ningun {DynamicResource Tema*} quede sin valor. Despues se carga
        // la preferencia guardada (asincrono) y se cambia en caliente si es distinta.
        IServicioTemas servicioTemas = Servicios.GetRequiredService<IServicioTemas>();
        servicioTemas.ReevaluarSistema();

        VentanaPrincipalMobile vista = new();
        if (ApplicationLifetime is ISingleViewApplicationLifetime vistaUnica)
        {
            vistaUnica.MainView = vista;
        }

        IniciarControlRemoto(vista);

        _ = InicializarTemasAsync(servicioTemas);

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Arranca el control remoto (recupera la sesion guardada) y enlaza el ciclo de vida: al pasar a segundo plano se libera el PTT
    /// ANTES de suspenderse y se dejan de recibir espectro y decodificaciones.
    /// </summary>
    /// <param name="vista">Vista principal.</param>
    private void IniciarControlRemoto(VentanaPrincipalMobile vista)
    {
        if (vista.DataContext is not VentanaPrincipalMobileViewModel viewModel)
        {
            return;
        }

        IActivatableLifetime? ciclo = TryGetFeature(typeof(IActivatableLifetime)) as IActivatableLifetime;
        if (ciclo is not null)
        {
            ciclo.Deactivated += (_, _) => _ = EjecutarSeguroAsync(viewModel.AlPasarASegundoPlanoAsync);
            ciclo.Activated += (_, _) => _ = EjecutarSeguroAsync(viewModel.AlVolverAPrimerPlanoAsync);
        }

        _ = EjecutarSeguroAsync(viewModel.InicializarAsync);
    }

    private static async Task EjecutarSeguroAsync(Func<Task> accion)
    {
        try
        {
            await accion().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Fallo en el control remoto ({Tipo})", ex.GetType().Name);
        }
    }

    /// <summary>
    /// Carga la preferencia de tema guardada, la aplica en caliente y vigila los cambios de modo
    /// oscuro o contraste del sistema. Un fallo no impide arrancar (degradacion elegante, Art. 19).
    /// </summary>
    /// <param name="servicioTemas">Servicio de temas.</param>
    private static async Task InicializarTemasAsync(IServicioTemas servicioTemas)
    {
        try
        {
            await servicioTemas.InicializarAsync();
            DetectorPreferenciasSistemaAvalonia.Suscribir(servicioTemas.ReevaluarSistema);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "No se pudo cargar la preferencia de tema; se mantiene el tema por defecto.");
        }
    }

    /// <summary>
    /// Aplica las migraciones pendientes de Entity Framework Core al iniciar la aplicación.
    /// Si la migración falla, registra el error y continúa (la app puede funcionar parcialmente).
    /// </summary>
    /// <param name="proveedor">Proveedor de servicios de la aplicación.</param>
    private static void AplicarMigraciones(ServiceProvider proveedor)
    {
        try
        {
            using IServiceScope scope = proveedor.CreateScope();
            ContextoRadioAficionado contexto = scope.ServiceProvider
                .GetRequiredService<ContextoRadioAficionado>();
            contexto.Database.Migrate();
            Log.Information("Migraciones de base de datos aplicadas correctamente en mobile.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error al aplicar migraciones de base de datos al iniciar la aplicación móvil.");
        }
    }

    /// <summary>
    /// Registra los servicios necesarios para la versión móvil.
    /// Excluye servicios de hardware: IControlRig, IControlRotador, IAudioPipeline, IServicioWaterfall.
    /// </summary>
    /// <param name="servicios">Colección de servicios del contenedor de DI.</param>
    private static void ConfigurarServicios(IServiceCollection servicios)
    {
        // Logging
        servicios.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog();
        });

        // Capas de aplicación e infraestructura
        servicios.AgregarCapaDeAplicacion();
        servicios.AgregarCapaDeInfraestructura();
        servicios.AgregarSqlite();
        servicios.AgregarTemasAvalonia();

        // Control remoto (PRP movil-control-remoto): primero lo que aporte la plataforma, despues los valores por defecto.
        RegistrarPlataforma?.Invoke(servicios);
        servicios.TryAddSingleton(TimeProvider.System);
        servicios.TryAddSingleton<IAlmacenSeguroCredencial, AlmacenSeguroNoDisponible>();
        servicios.TryAddSingleton<IConfirmacionBiometrica, ConfirmacionBiometricaNoDisponible>();
        servicios.TryAddSingleton<IVibracion, VibracionNula>();
        servicios.TryAddSingleton<IPantallaEncendida, PantallaEncendidaNula>();
        servicios.TryAddSingleton<IRegistroPushMovil, RegistroPushMovilNulo>();
        servicios.TryAddSingleton<IAlmacenLocal>(_ => new AlmacenLocalArchivo());
        servicios.TryAddSingleton<IHiloUi, HiloUiAvalonia>();
        servicios.TryAddSingleton<IFabricaConexionHub, FabricaConexionHubSignalR>();
        servicios.AddSingleton<TextosMovil>();
        servicios.AddSingleton<ServicioAjustesMovil>();
        servicios.AddSingleton<ServicioConsumoDatos>();
        servicios.AddSingleton<ServicioAlertasMovil>();
        servicios.AddSingleton<RegistroTransmisionesLocal>();
        servicios.AddSingleton<IServicioSesion>(p => new ServicioSesionMovil(
            new HttpClient(), p.GetRequiredService<IAlmacenSeguroCredencial>(), p.GetRequiredService<ILogger<ServicioSesionMovil>>(), p.GetRequiredService<TimeProvider>()));
        servicios.AddSingleton<ClienteRelayMovil>();
        servicios.AddSingleton<RadioSimulada>();
        servicios.AddSingleton(p => new ConmutadorRelay(p.GetRequiredService<ClienteRelayMovil>(), p.GetRequiredService<RadioSimulada>()));
        servicios.AddSingleton<IClienteRelay>(p => p.GetRequiredService<ConmutadorRelay>());
        servicios.AddSingleton<PantallaConexionMobileViewModel>();
        servicios.AddSingleton<PanelRadioMobileViewModel>();
        servicios.AddSingleton<PanelWaterfallMobileViewModel>();
        servicios.AddSingleton<PanelDecodificacionesMobileViewModel>();
        servicios.AddSingleton<AjustesMobileViewModel>();
        servicios.AddSingleton<RemotosMovil>();

        // Pestana "Mas": estacion compartida, emergencias, servicios en linea y consulta rapida
        servicios.TryAddSingleton<IEscanerQr, EscanerQrNoDisponible>();
        servicios.AddSingleton<IClienteApiMovil>(p => new ClienteApiMovil(new HttpClient(), p.GetRequiredService<IServicioSesion>()));
        servicios.AddSingleton<IServicioEstacionMovil, ServicioEstacionMovil>();
        servicios.AddSingleton<ProtectorDatosMovil>();
        servicios.AddSingleton(p => new ColaEmergenciasMovil(p.GetRequiredService<IAlmacenLocal>(), p.GetRequiredService<TimeProvider>(), p.GetRequiredService<ProtectorDatosMovil>()));
        servicios.AddSingleton<IConsultaIndicativoMovil, ConsultaIndicativoMovil>();
        servicios.AddSingleton<IServiciosLineaMovil>(p => ServiciosLineaMovil.CrearReal(p.GetRequiredService<IAlmacenLocal>(), p.GetRequiredService<TimeProvider>()));
        servicios.AddSingleton<PanelEstacionMobileViewModel>();
        servicios.AddSingleton<PanelEmergenciasMobileViewModel>();
        servicios.AddSingleton<PanelServiciosLineaMobileViewModel>();
        servicios.AddTransient<ConsultaRapidaMobileViewModel>();
        servicios.AddTransient<MasMobileViewModel>();

        // ViewModels móviles
        servicios.AddTransient<VentanaPrincipalMobileViewModel>();
        servicios.AddTransient<PanelLogbookMobileViewModel>();
        servicios.AddTransient<PanelMapaMobileViewModel>();
        servicios.AddTransient<PanelPropagacionMobileViewModel>();
    }
}

/// <summary>Ejecuta las acciones en el hilo de la interfaz de Avalonia (inmediato si ya se esta en el).</summary>
public sealed class HiloUiAvalonia : IHiloUi
{
    /// <inheritdoc />
    public void Publicar(Action accion)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            accion();
        }
        else
        {
            Dispatcher.UIThread.Post(accion);
        }
    }
}
