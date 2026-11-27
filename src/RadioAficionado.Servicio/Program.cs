using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Localization.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using RadioAficionado.Aplicacion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Salud;
using RadioAficionado.Infraestructura.Sqlite;
using RadioAficionado.Nativo.Audio;
using RadioAficionado.Nativo.Dsp;
using RadioAficionado.Nativo.ModosDigitales;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Nativo.Rotador;
using RadioAficionado.Nativo.Sdr;
using RadioAficionado.IA;
using RadioAficionado.Servicio.Accesibilidad;
using RadioAficionado.Servicio.Apariencia;
using RadioAficionado.Servicio.Correo;
using RadioAficionado.Servicio.Emergencias;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.EstacionCompartida;
using RadioAficionado.Servicio.Hubs;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Satelites;
using RadioAficionado.Servicio.Calidad;
using RadioAficionado.Servicio.HerramientasExtra;
using RadioAficionado.Servicio.ServiciosLinea;
using RadioAficionado.Servicio.Demo;
using RadioAficionado.Servicio.Packet;
using RadioAficionado.Servicio.Sdr;
using RadioAficionado.Servicio.Servicios;

// Configurar Serilog
string plantillaLog =
    "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] [{CorrelationId}] {Message:lj}{NewLine}{Exception}";

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Debug()
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: plantillaLog)
    .WriteTo.File("logs/radioaficionado-servicio-.log", rollingInterval: RollingInterval.Day, outputTemplate: plantillaLog)
    .CreateLogger();

try
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

    // Carpeta de datos: modo portable (portable.flag o --portable), puntero o variable de entorno redirigen a todos los servicios.
    RadioAficionado.Infraestructura.Plataforma.DecisionCarpetaDatos decisionDatos = RadioAficionado.Infraestructura.Plataforma.ModoPortable.Decidir(
        args, builder.Configuration["ControlRig:CarpetaDatos"], AppContext.BaseDirectory,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado"));
    if (decisionDatos.Redirigida)
    {
        builder.Configuration.AddInMemoryCollection(decisionDatos.AjustesDeConfiguracion());
        RadioAficionado.Compartido.Plataforma.RaizDatos.Establecer(decisionDatos.Carpeta);
        Log.Information("Carpeta de datos redirigida ({Origen}): {Carpeta}", decisionDatos.Origen, decisionDatos.Carpeta);
    }

    if (decisionDatos.Aviso is not null)
    {
        Log.Warning("AVISO: la carpeta de datos elegida no se puede usar ({Aviso}); se usan los datos predeterminados.", decisionDatos.Aviso);
    }

    builder.Host.UseSerilog();

    // Registrar Serilog.ILogger para componentes que lo inyectan directamente
    builder.Services.AddSingleton(Log.Logger);

    // ------------------------------------------------------------------
    // Localizacion (i18n)
    // ------------------------------------------------------------------
    // Sin ResourcesPath: el marcador RecursoCompartido ya vive en la carpeta Resources y su nombre completo
    // (RadioAficionado.Servicio.Resources.RecursoCompartido) coincide con el recurso incrustado. Con
    // ResourcesPath = "Resources" el localizador buscaba "...Resources.Resources.RecursoCompartido", no
    // encontraba nada y las vistas mostraban las claves (Nav_Logbook...) en vez de los textos.
    RadioAficionado.Servicio.Idiomas.ConfiguracionIdiomasServicio.AgregarLocalizacionServicio(builder.Services, builder.Environment.IsDevelopment(), builder.Configuration);

    // ------------------------------------------------------------------
    // Servicios MVC + SignalR
    // ------------------------------------------------------------------
    builder.Services.AddScoped<RadioAficionado.Servicio.Idiomas.FiltroIdiomaGuardado>();
    builder.Services.AddControllersWithViews(opciones => opciones.Filters.AddService<RadioAficionado.Servicio.Idiomas.FiltroIdiomaGuardado>())
        .AddViewLocalization()
        .AddDataAnnotationsLocalization();
    builder.Services.AddSignalR();

    // ------------------------------------------------------------------
    // Capas de aplicacion e infraestructura (mismas que App.axaml.cs)
    // ------------------------------------------------------------------
    builder.Services.AgregarCapaDeAplicacion();
    builder.Services.AgregarCapaDeInfraestructura();
    builder.Services.AgregarSqlite();

    // ------------------------------------------------------------------
    // Servicios nativos (rig, audio, waterfall, DSP, SDR, modos digitales, IA)
    // ------------------------------------------------------------------
    builder.Services.AddSingleton<IControlRotador>(sp =>
    {
        ClienteRotctld cliente = new ClienteRotctld();
        return cliente;
    });

    builder.Services.AddSingleton<IAudioPipeline, PipelineAudioNAudio>();
    builder.Services.AddSingleton<IServicioWaterfall, ServicioWaterfall>();
    builder.Services.AgregarCapaDeSdr();
    builder.Services.AgregarModosDigitales();
    builder.Services.AgregarCapaDeIa();

    // ------------------------------------------------------------------
    // Servicio de estado de operacion (singleton - estado global del rig)
    // ------------------------------------------------------------------
    // Control de radio: catalogo Hamlib, motor rigctld, perfiles, conexion unica y diagnostico (PRP control-rig-hamlib)
    builder.Services.AgregarControlRigServicio(builder.Configuration);
    // Estacion compartida con roles: politica local firmada, turnos, cuotas, corte y guardia de terceros (PRP estacion-compartida-roles)
    builder.Services.AgregarEstacionCompartidaServicio(builder.Configuration);
    // Seguimiento de satelites: Doppler automatico, rotor, alertas de pasos (PRP satelites-doppler-rotor)
    builder.Services.AgregarSeguimientoSatelites(builder.Configuration);
    builder.Services.AgregarCalidadDecodificadores(builder.Configuration);
    builder.Services.AgregarAccesibilidad(builder.Configuration);
    // Plataforma: paquetes de configuracion, copias con restaurar, credenciales locales, diagnostico, extensiones, actualizador, telemetria y webhooks (PRP plataforma-accesibilidad). Lo que sale a la red arranca desactivado.
    RadioAficionado.Servicio.Plataforma.ConfiguracionPlataformaServicio.AgregarPlataforma(builder.Services, builder.Configuration);
    // Apariencia avanzada: programacion del tema, temas propios importados (PRP sistema-temas-ux, Fase 7)
    builder.Services.AgregarApariencia(builder.Configuration);
    // Herramientas extra: memorias de radio, calculadoras de antena y linea, SatDump y simulador NEC opcionales (PRP herramientas-extra)
    builder.Services.AgregarHerramientasExtra(builder.Configuration);
    // Modo demo y sesiones: radio, audio y libro simulados, grabacion y reproduccion, kiosco (PRP modo-demo-grabacion). Va despues del audio y la infraestructura: decora IAudioPipeline e IRepositorioQso.
    builder.Services.AgregarModoDemo(builder.Configuration);
    // Packet y APRS por radio: KISS/AGW, transmision controlada, mensajes, baliza, digipeater e iGate opcionales (PRP packet-kiss-direwolf)
    builder.Services.AgregarPacket(builder.Configuration);
    // SDR avanzado: receptores virtuales, grabacion, fuentes por red y comparticion con invitados (PRP sdr-avanzado)
    builder.Services.AgregarSdrServicio(builder.Configuration);
    // Correo de radio (Winlink): buzon propio solo SQLite, pasarela Pat externa, sesiones y servidor simulado (PRP winlink)
    builder.Services.AgregarCorreoServicio(builder.Configuration);

    // Emergencias (EmComm): formularios, cola de mensajes, registro de red, modo emergencia y acceso por PIN (PRP emergencias). Contexto solo SQLite.
    builder.Services.AgregarEmergenciasServicio(builder.Configuration);
    // Servicios en linea: indicativos (QRZ, HamQTH), calendario de concursos, spots POTA y SOTA, premios adicionales y alertas ampliadas (PRP servicios-en-linea). Todo desactivado hasta que el usuario lo activa.
    builder.Services.AgregarServiciosEnLineaServicio();
    builder.Services.AddSingleton<ServicioEstadoOperacion>();
    builder.Services.AddSingleton<IServicioOperacionDigital, ServicioOperacionDigital>();
    // Interoperabilidad del log (PRP interoperabilidad-log). El antiguo ServidorUdpWsjtx (un solo socket en el 2237 con difusion
    // a la red) se conserva en el codigo pero ya no se registra: lo sustituyen el emisor y el receptor, que usan puertos y
    // destinos configurables (ver PENDIENTES.md: propuesta de borrado).
    builder.Services.AddSingleton<ProveedorAjustesInterop>();
    builder.Services.AddSingleton<MonitorUdp>();
    builder.Services.AddSingleton<RegistroModoDemo>();
    builder.Services.AddSingleton<RegistradorEntregas>();
    builder.Services.AddSingleton<ProcesadorMensajesUdp>();
    builder.Services.AddSingleton<GrabadorUdp>(proveedor => new GrabadorUdp(proveedor.GetRequiredService<MonitorUdp>()));
    builder.Services.AddSingleton<ReproductorUdp>();
    builder.Services.AddSingleton<ServicioRespuestaRoster>();
    builder.Services.AddSingleton<ReceptorUdpWsjtx>();
    builder.Services.AddHostedService(proveedor => proveedor.GetRequiredService<ReceptorUdpWsjtx>());
    builder.Services.AddSingleton<EmisorUdpWsjtx>();
    builder.Services.AddHostedService(proveedor => proveedor.GetRequiredService<EmisorUdpWsjtx>());
    builder.Services.AddHostedService<ServicioN1mm>();
    builder.Services.AddHostedService<ServicioRosterEnVivo>();
    builder.Services.AddHostedService<PuenteRosterSignalR>();
    builder.Services.AddSingleton<ServicioAutomatizacionWavelog>();
    builder.Services.AddHostedService(proveedor => proveedor.GetRequiredService<ServicioAutomatizacionWavelog>());
    builder.Services.AddSingleton<VigilanteCarpetaAdif>(proveedor => new VigilanteCarpetaAdif(
        proveedor.GetRequiredService<ProveedorAjustesInterop>(),
        proveedor.GetRequiredService<IServiceScopeFactory>(),
        proveedor.GetRequiredService<ILogger<VigilanteCarpetaAdif>>()));
    builder.Services.AddHostedService(proveedor => proveedor.GetRequiredService<VigilanteCarpetaAdif>());
    builder.Services.AddSingleton<ClienteDxClusterTelnet>();
    builder.Services.AddHostedService(proveedor => proveedor.GetRequiredService<ClienteDxClusterTelnet>());
    builder.Services.AddHostedService<ServicioAutomatizacionConfirmaciones>();

    // ------------------------------------------------------------------
    // Conexion remota al servidor web (tunelado SignalR)
    // ------------------------------------------------------------------
    builder.Services.Configure<ConfiguracionRemoto>(
        builder.Configuration.GetSection("Remoto"));
    builder.Services.AddSingleton<ClienteRelaySignalR>();
    builder.Services.AddHostedService(proveedor => proveedor.GetRequiredService<ClienteRelaySignalR>());

    // ------------------------------------------------------------------
    // Health check para el lanzador WebView2
    // ------------------------------------------------------------------
    // Comprobaciones reales (PRP saneamiento-tecnico, Fase 5): la base de datos decide "no disponible";
    // DX Cluster, relay con la Web y motor de radio solo pueden dejarlo en "degradado". Las respuestas son texto minimo.
    builder.Services.AddHealthChecks()
        .Add(new HealthCheckRegistration(
            "base-de-datos",
            proveedor => ComprobacionBaseDeDatos.Crear(proveedor),
            HealthStatus.Unhealthy,
            new[] { "ready" },
            ComprobacionBaseDeDatos.LimitePorDefecto))
        .Add(new HealthCheckRegistration(
            "dx-cluster",
            proveedor =>
            {
                ClienteDxClusterTelnet dx = proveedor.GetRequiredService<ClienteDxClusterTelnet>();
                return new ComprobacionServicioOpcional("DX Cluster", () => !dx.EstaConfigurado || dx.EstaConectado);
            },
            HealthStatus.Degraded,
            new[] { "ready", "opcional" }))
        .Add(new HealthCheckRegistration(
            "relay-web",
            proveedor =>
            {
                ClienteRelaySignalR relay = proveedor.GetRequiredService<ClienteRelaySignalR>();
                return new ComprobacionServicioOpcional("Relay con la Web", () => !relay.EstaHabilitado || relay.EstaConectado);
            },
            HealthStatus.Degraded,
            new[] { "ready", "opcional" }))
        .Add(new HealthCheckRegistration(
            "motor-de-radio",
            proveedor =>
            {
                IControlRig rig = proveedor.GetRequiredService<IControlRig>();
                return new ComprobacionServicioOpcional("Motor de radio", () => rig.EstaConectado);
            },
            HealthStatus.Degraded,
            new[] { "ready", "opcional" }));

    // ------------------------------------------------------------------
    // Kestrel en puerto 5200 por defecto
    // ------------------------------------------------------------------
    builder.WebHost.UseUrls("http://localhost:5200");

    WebApplication app = builder.Build();

    // Entorno seguro (deuda de seguridad): escucha fuera de loopback con el acceso por red desactivado = abortar (salvo Servicio:PermitirEscuchaFueraDeLoopback);
    // carpeta de datos en una ruta sincronizada (OneDrive, Dropbox, Google Drive...) = aviso fuerte.
    {
        bool accesoRedActivo = app.Services.GetService<RadioAficionado.Aplicacion.Emergencias.IConfiguracionEmergencias>()?.Actual.AccesoRedLocalActivo ?? false;
        RadioAficionado.Servicio.Seguridad.ResultadoEscucha escucha = RadioAficionado.Servicio.Seguridad.VerificadorEntornoServicio.EvaluarEscucha(app.Urls, accesoRedActivo);
        if (escucha.Incoherente)
        {
            if (!app.Configuration.GetValue<bool>(RadioAficionado.Servicio.Seguridad.VerificadorEntornoServicio.ClavePermitirEscuchaExterna))
            {
                throw new InvalidOperationException("Kestrel escucha fuera de loopback (" + string.Join(", ", escucha.UrlsFueraDeLoopback) + ") con el acceso por red desactivado. Escucha solo en localhost o activa el acceso por red en Emergencias (o fija Servicio:PermitirEscuchaFueraDeLoopback=true bajo tu responsabilidad).");
            }

            Log.Warning("AVISO DE SEGURIDAD: Kestrel escucha fuera de loopback ({Urls}) con el acceso por red desactivado; permitido por Servicio:PermitirEscuchaFueraDeLoopback.", string.Join(", ", escucha.UrlsFueraDeLoopback));
        }

        string carpetaDatos = RadioAficionado.Servicio.Seguridad.VerificadorEntornoServicio.ResolverCarpetaDatos(app.Configuration);
        string? sincronizador = RadioAficionado.Servicio.Seguridad.VerificadorEntornoServicio.DetectarRutaSincronizada(carpetaDatos, RadioAficionado.Servicio.Seguridad.VerificadorEntornoServicio.RaicesOneDriveDelEntorno());
        if (sincronizador is not null)
        {
            Log.Warning("AVISO: la carpeta de datos {Carpeta} esta en una ruta sincronizada ({Servicio}). La nube puede subir la base de datos, los tokens y las claves, y corromper SQLite. Muevela con ControlRig:CarpetaDatos.", carpetaDatos, sincronizador);
        }
    }

    // Aplicar migraciones SQLite
    try
    {
        using IServiceScope scope = app.Services.CreateScope();
        ContextoRadioAficionado contexto = scope.ServiceProvider
            .GetRequiredService<ContextoRadioAficionado>();
        contexto.Database.Migrate();
        Log.Information("Migraciones de base de datos aplicadas correctamente.");
    }
    catch (Exception ex)
    {
        Log.Error(ex, "Error al aplicar migraciones de base de datos.");
    }

    // Suscribir eventos del ServicioEstadoOperacion a SignalR
    ServicioEstadoOperacion estadoOperacion = app.Services.GetRequiredService<ServicioEstadoOperacion>();

    estadoOperacion.EstadoCambiado += (sender, dto) =>
    {
        IHubContext<HubRig, IClienteHubRig> hubRig =
            app.Services.GetRequiredService<IHubContext<HubRig, IClienteHubRig>>();
        _ = hubRig.Clients.All.RecibirEstadoRig(dto);
    };

    estadoOperacion.ConexionCambiada += (sender, args) =>
    {
        IHubContext<HubRig, IClienteHubRig> hubRig =
            app.Services.GetRequiredService<IHubContext<HubRig, IClienteHubRig>>();
        _ = hubRig.Clients.All.RecibirConexionCambiada(args.Conectado, args.Detalle);
    };

    // ------------------------------------------------------------------
    // Middleware
    // ------------------------------------------------------------------
    // Seguridad local: rechaza Host y Origin ajenos (reasignacion de DNS y secuestro de WebSocket desde otras paginas). Debe ir primero.
    // Acceso a emergencias desde la red local con PIN (lista cerrada de rutas): va antes de la proteccion local, que respeta su validacion.
    app.UseMiddleware<RadioAficionado.Servicio.Seguridad.CabecerasSeguridadMiddleware>();
    app.UseMiddleware<RadioAficionado.Servicio.Emergencias.AccesoEmergenciasMiddleware>();
    app.UseMiddleware<RadioAficionado.Servicio.Seguridad.ProteccionLocalMiddleware>();
    // Credencial local con permisos para programas externos y proteccion de escrituras frente a paginas ajenas (solo /api/*; PRP plataforma-accesibilidad)
    app.UseMiddleware<RadioAficionado.Servicio.Plataforma.CredencialLocalMiddleware>();

    app.UseStaticFiles();
    app.UseRouting();

    // Localizacion: culturas soportadas y por defecto derivadas del registro de idiomas (PRP i18n-web), detectado por ruta
    RadioAficionado.Compartido.Idiomas.RegistroIdiomas registroIdiomas = app.Services.GetRequiredService<RadioAficionado.Compartido.Idiomas.RegistroIdiomas>();
    app.UseRequestLocalization(RadioAficionado.Servicio.Idiomas.ConfiguracionIdiomasServicio.CrearOpciones(registroIdiomas));

    // Correlation ID: adjunta el identificador de traza de cada request a los logs (Art. 17)
    app.Use(async (contexto, siguiente) =>
    {
        using (Serilog.Context.LogContext.PushProperty("CorrelationId", contexto.TraceIdentifier))
        {
            await siguiente();
        }
    });

    app.UseSerilogRequestLogging();

    // ------------------------------------------------------------------
    // Endpoints
    // ------------------------------------------------------------------
    // /health: compatible con el Lanzador (200 salvo que la base de datos no responda). /health/live: el proceso responde.
    // /health/ready: todas las comprobaciones. El cuerpo es solo "Healthy", "Degraded" o "Unhealthy" (sin detalles).
    app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = registro => registro.Tags.Contains("ready") });
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = registro => registro.Tags.Contains("ready") });

    app.MapHub<HubRig>("/hubs/rig");
    app.MapHub<HubWaterfall>("/hubs/waterfall");
    app.MapHub<HubDecodificaciones>("/hubs/decodificaciones");
    app.MapHub<HubEstado>("/hubs/estado");
    app.MapHub<HubRoster>("/hubs/roster");
    app.MapHub<HubSeguimiento>("/hubs/seguimiento");
    app.MapHub<HubPacket>("/hubs/packet");
    app.MapHub<HubSdr>("/hubs/sdr");
    app.MapHub<HubCorreo>("/hubs/correo");
    app.MapHub<HubEmergencias>("/hubs/emergencias");

    // Ruta con prefijo de cultura: /es/Operacion/Index, /en/Operacion/Index
    app.MapControllerRoute(
        name: "localizada",
        pattern: "{cultura:regex(" + registroIdiomas.ExpresionRutaCultura + ")}/{controller=Operacion}/{action=Index}/{id?}");

    // Ruta sin prefijo de cultura (espanol por defecto)
    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Operacion}/{action=Index}/{id?}",
        defaults: new { cultura = "es" });

    Log.Information("RadioAficionado.Servicio iniciado en http://localhost:5200");
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "RadioAficionado.Servicio termino inesperadamente.");
}
finally
{
    Log.CloseAndFlush();
}
