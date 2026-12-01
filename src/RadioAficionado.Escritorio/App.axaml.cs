using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using RadioAficionado.Aplicacion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Sqlite;
using RadioAficionado.Nativo.Audio;
using RadioAficionado.Nativo.Dsp;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Nativo.Rotador;
using RadioAficionado.Nativo.Sdr;
using RadioAficionado.Nativo.ModosDigitales;
using RadioAficionado.IA;
using RadioAficionado.Escritorio.Rig;
using RadioAficionado.Escritorio.ViewModels;
using RadioAficionado.Escritorio.Vistas;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Interfaz.Temas;

namespace RadioAficionado.Escritorio;

/// <summary>
/// Aplicación principal de Avalonia con inyección de dependencias.
/// </summary>
public class App : Application
{
    /// <summary>
    /// Contenedor de servicios de la aplicación.
    /// </summary>
    public static ServiceProvider? Servicios { get; private set; }

    private static CancellationTokenSource? _cancelacionAutomatizacion;

    /// <summary>
    /// Inicializa los recursos XAML de la aplicación.
    /// </summary>
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>
    /// Configura Serilog, registra todos los servicios en el contenedor de DI
    /// y lanza la ventana principal.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        // Configurar Serilog
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File("logs/radioaficionado-.log", rollingInterval: RollingInterval.Day)
            .WriteTo.Console()
            .CreateLogger();

        ServiceCollection coleccion = new ServiceCollection();
        ConfigurarServicios(coleccion);
        Servicios = coleccion.BuildServiceProvider();

        AplicarMigraciones(Servicios);
        AplicarIdiomaConfigurado(Servicios);

        // Tema inicial: se aplica el de por defecto (o el del sistema si pide contraste) de forma sincrona,
        // antes de crear la ventana, para que ningun {DynamicResource Tema*} quede sin valor. Despues se carga
        // la preferencia guardada (asincrono) y se cambia en caliente si es distinta.
        IServicioTemas servicioTemas = Servicios.GetRequiredService<IServicioTemas>();
        servicioTemas.ReevaluarSistema();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime escritorio)
        {
            MostrarAsistenteOVentanaPrincipal(escritorio, Servicios, servicioTemas);
        }

        _ = InicializarTemasAsync(servicioTemas);
        IniciarAutomatizacionConfirmaciones(Servicios);

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Muestra el asistente de primer arranque si aun no se completo y, al cerrarlo, abre la ventana principal.
    /// Si el asistente falla por cualquier motivo se abre la ventana principal directamente (Art. 19).
    /// </summary>
    /// <param name="escritorio">Ciclo de vida de escritorio.</param>
    /// <param name="proveedor">Proveedor de servicios.</param>
    /// <param name="servicioTemas">Servicio de temas.</param>
    private static void MostrarAsistenteOVentanaPrincipal(IClassicDesktopStyleApplicationLifetime escritorio, ServiceProvider proveedor, IServicioTemas servicioTemas)
    {
        try
        {
            string carpetaDatos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RadioAficionado");
            RadioAficionado.Escritorio.PrimerArranque.ServicioPrimerArranque primerArranque = new(carpetaDatos);
            if (primerArranque.DebeMostrarse())
            {
                RadioAficionado.Escritorio.PrimerArranque.DatosInstalacion datos = RadioAficionado.Escritorio.PrimerArranque.DatosInstalacion.Leer(AppContext.BaseDirectory);
                RadioAficionado.Infraestructura.Calidad.DetectorInstalacionWsjtx detector = new(new RadioAficionado.Infraestructura.Calidad.EjecutorProcesos(), () => datos.CarpetaBinWsjtx);
                AsistentePrimerArranqueViewModel vm = new(proveedor.GetRequiredService<IServicioConfiguracion>(), servicioTemas, primerArranque, detector.DetectarAsync, datos);
                AsistentePrimerArranque ventana = new() { DataContext = vm };
                escritorio.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
                escritorio.MainWindow = ventana;
                ventana.Closed += (_, _) =>
                {
                    VentanaPrincipal principal = new();
                    escritorio.MainWindow = principal;
                    escritorio.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
                    principal.Show();
                };
                return;
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "No se pudo mostrar el asistente de primer arranque; se abre la ventana principal.");
        }

        escritorio.MainWindow = new VentanaPrincipal();
    }

    /// <summary>
    /// Aplica el idioma de la interfaz guardado en la configuración a los textos localizados de los paneles nuevos.
    /// Un fallo deja el español por defecto.
    /// </summary>
    /// <param name="proveedor">Proveedor de servicios de la aplicación.</param>
    private static void AplicarIdiomaConfigurado(ServiceProvider proveedor)
    {
        try
        {
            IServicioConfiguracion configuracion = proveedor.GetRequiredService<IServicioConfiguracion>();
            RadioAficionado.Dominio.Configuracion.ConfiguracionCompleta completa = configuracion.CargarAsync().GetAwaiter().GetResult();
            TextosConfirmaciones.Instancia.EstablecerIdioma(completa.General.IdiomaInterfaz);
            TextosRig.Instancia.EstablecerIdioma(completa.General.IdiomaInterfaz);
            TextosEscritorio.Instancia.EstablecerIdioma(completa.General.IdiomaInterfaz);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "No se pudo leer el idioma de la configuración; se usa español.");
        }
    }

    /// <summary>
    /// Arranca el bucle de automatización de confirmaciones (envío y descarga programados). Está desactivado por defecto:
    /// con los ajustes por defecto cada ciclo no hace nada. Se detiene al cerrar la aplicación.
    /// </summary>
    /// <param name="proveedor">Proveedor de servicios de la aplicación.</param>
    private void IniciarAutomatizacionConfirmaciones(ServiceProvider proveedor)
    {
        try
        {
            _cancelacionAutomatizacion = new CancellationTokenSource();
            BucleAutomatizacionConfirmaciones bucle = proveedor.GetRequiredService<BucleAutomatizacionConfirmaciones>();
            CancellationToken token = _cancelacionAutomatizacion.Token;
            _ = Task.Run(() => bucle.EjecutarAsync(token), token);

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime escritorio)
            {
                escritorio.Exit += (_, _) => _cancelacionAutomatizacion?.Cancel();
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "No se pudo iniciar la automatización de confirmaciones.");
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

            // Tamano de texto: el elegido por el usuario y la escala propia del tema (proyector) se aplican como zoom de la interfaz.
            servicioTemas.TemaCambiado += (_, tema) => RadioAficionado.Escritorio.Controles.ZoomInterfaz.EstablecerEscalaDeTema(tema.EscalaTexto);
            RadioAficionado.Escritorio.Controles.ZoomInterfaz.EstablecerEscalaDeTema(servicioTemas.TemaActivo.EscalaTexto);
            if (Servicios is not null)
            {
                RadioAficionado.Dominio.Configuracion.ConfiguracionCompleta completa = await Servicios.GetRequiredService<IServicioConfiguracion>().CargarAsync();
                RadioAficionado.Escritorio.Controles.ZoomInterfaz.EstablecerTexto(completa.General.TamanoTexto);
            }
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
            Log.Information("Migraciones de base de datos aplicadas correctamente.");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error al aplicar migraciones de base de datos al iniciar la aplicación.");
        }
    }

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

        // Servicios nativos
        // Control de radio: Escritorio es un CLIENTE del Servicio (PRP control-rig-hamlib, Fase 6). IControlRig se registra como
        // ClienteRigServicio (SignalR); ya no se crean ClienteCatSerial ni ClienteRigctld desde Escritorio.
        servicios.AgregarControlRigEscritorio();

        servicios.AddSingleton<IControlRotador>(sp =>
        {
            ClienteRotctld cliente = new ClienteRotctld();
            return cliente;
        });

        servicios.AddSingleton<IAudioPipeline, PipelineAudioNAudio>();
        servicios.AddSingleton<RadioAficionado.Dominio.Sdr.ISalidaAudioSdr, SalidaAudioSdrNAudio>();
        servicios.AddSingleton<IServicioWaterfall, ServicioWaterfall>();
        servicios.AgregarCapaDeSdr();
        servicios.AgregarModosDigitales();
        servicios.AgregarCapaDeIa();

        // ViewModels
        servicios.AddTransient<VentanaPrincipalViewModel>();
        servicios.AddTransient<PanelRigViewModel>();
        servicios.AddTransient<PanelMensajesViewModel>();
        servicios.AddTransient<PanelRegistroQsoViewModel>();
        servicios.AddTransient<PanelLogbookViewModel>();
        servicios.AddTransient<PanelDxClusterViewModel>();
        servicios.AddTransient<PanelContestViewModel>();
        servicios.AddTransient<PanelActivacionesViewModel>();
        servicios.AddTransient<PanelPropagacionViewModel>();
        servicios.AddTransient<PanelDxccViewModel>();
        servicios.AddTransient<PanelConfirmacionesViewModel>();
        servicios.AddTransient<PanelRosterViewModel>();
        servicios.AddSingleton<RadioAficionado.Escritorio.Satelites.IClienteSeguimiento>(sp => new RadioAficionado.Escritorio.Satelites.ClienteSeguimientoServicio(
            sp.GetRequiredService<RadioAficionado.Escritorio.Rig.OpcionesServicioLocal>()));
        servicios.AddTransient<PanelSatelitesViewModel>();
        servicios.AddTransient<PanelAprsViewModel>();
        servicios.AddTransient<PanelSdrViewModel>();
        servicios.AddSingleton<RadioAficionado.Escritorio.ServicioLocal.IClienteApiLocal>(sp => new RadioAficionado.Escritorio.ServicioLocal.ClienteApiLocal(
            sp.GetRequiredService<RadioAficionado.Escritorio.Rig.OpcionesServicioLocal>()));
        servicios.AddSingleton<RadioAficionado.Escritorio.ServicioLocal.IFabricaEscuchasHub>(sp => new RadioAficionado.Escritorio.ServicioLocal.FabricaEscuchasHubSignalR(
            sp.GetRequiredService<RadioAficionado.Escritorio.Rig.OpcionesServicioLocal>().UrlHub));
        servicios.AddTransient<PanelHerramientasViewModel>();
        servicios.AddTransient<PanelEmergenciasViewModel>();
        servicios.AddTransient<PanelServiciosLineaViewModel>();
        servicios.AddTransient<PanelCorreoViewModel>();
        servicios.AddTransient<PanelEstacionCompartidaViewModel>();
        servicios.AddSingleton<RadioAficionado.Escritorio.ServicioLocal.IAccesoFicheros, RadioAficionado.Escritorio.ServicioLocal.AccesoFicheros>();
        servicios.AddTransient<PanelSdrServicioViewModel>();
        servicios.AddTransient<PanelEmergenciasFormulariosViewModel>();
        servicios.AddTransient<PanelEmergenciasRedViewModel>();
        servicios.AddTransient<PanelCorreoRedactarViewModel>();
        servicios.AddTransient<PanelMemoriasViewModel>();
        servicios.AddTransient<PanelesServicioViewModel>();
        servicios.AddTransient<PanelWaterfallViewModel>();
        servicios.AddTransient<EstadoSincronizacionViewModel>();
        servicios.AddTransient<ConfiguracionViewModel>();
    }
}
