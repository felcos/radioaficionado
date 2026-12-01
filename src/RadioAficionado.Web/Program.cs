using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Serilog;
using RadioAficionado.Aplicacion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Infraestructura;
using RadioAficionado.Infraestructura.Postgres;
using RadioAficionado.Infraestructura.Salud;
using RadioAficionado.IA;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Data;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Middleware;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Admin;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.Servicios.Idiomas;
using RadioAficionado.Web.Servicios.Movil;
using RadioAficionado.Web.Servicios.Paridad;
using RadioAficionado.Dominio.Movil;

// Configurar Serilog
string plantillaLog =
    "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] [{CorrelationId}] {Message:lj}{NewLine}{Exception}";

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Debug()
    // El hub del movil recibe un ticket de un solo uso en la URL (?ticket=): el registro de peticiones del host escribiria la URL
    // completa, asi que se sube su nivel para que el ticket no llegue a los registros (PRP movil-control-remoto, ADR-016).
    .MinimumLevel.Override("Microsoft.AspNetCore.Hosting.Diagnostics", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: plantillaLog)
    .WriteTo.File("logs/radioaficionado-web-.log", rollingInterval: RollingInterval.Day, outputTemplate: plantillaLog)
    .CreateLogger();

try
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog();

    // Registrar Serilog.ILogger para componentes que lo inyectan directamente
    builder.Services.AddSingleton(Log.Logger);
    builder.Services.AddSingleton(proveedor => new ServicioDescargas(
        builder.Configuration["Sitio:RutaDescargas"] is { Length: > 0 } rutaDescargas
            ? rutaDescargas
            : Path.Combine(builder.Environment.ContentRootPath, "descargas")));

    // CORS — permitir que la app de escritorio se comunique con la API
    builder.Services.AddCors(opciones =>
    {
        opciones.AddPolicy("PermitirEscritorio", politica =>
        {
            politica.WithOrigins(
                       "http://localhost:5200",
                       "https://localhost:5200",
                       "https://ham.felcos.es")
                   .AllowAnyMethod()
                   .AllowAnyHeader();
        });
    });

    // Servicios
    // Localizacion (PRP i18n-web): recursos RecursoWeb.*.resx con respaldo al espanol; sin ResourcesPath (ver RecursoWeb).
    builder.Services.AgregarLocalizacionWeb(builder.Environment.IsDevelopment(), builder.Configuration);
    builder.Services.AddControllersWithViews().AgregarLocalizacionDeVistas();
    // M4: IP real del cliente detras de nginx, solo si la peticion viene de un proxy conocido (por defecto loopback; Proxy:Confiables).
    builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(opciones => ProxiesReenviados.Configurar(opciones, builder.Configuration));
    RadioAficionado.Web.Hubs.OpcionesLimiteInvocacionesHub opcionesLimiteHub = builder.Configuration.GetSection(RadioAficionado.Web.Hubs.OpcionesLimiteInvocacionesHub.Seccion).Get<RadioAficionado.Web.Hubs.OpcionesLimiteInvocacionesHub>() ?? new();
    RadioAficionado.Web.Hubs.FiltroLimiteInvocacionesHub filtroLimiteHub = new(opcionesLimiteHub);
    builder.Services.AddSignalR(opciones =>
    {
        // Deteccion de conexiones muertas mas rapida que el valor por defecto; el PTT del movil se libera ademas por latido propio (2 s).
        opciones.KeepAliveInterval = TimeSpan.FromSeconds(10);
        opciones.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
        // Limite de invocaciones por conexion (ventana deslizante; Hubs:LimiteInvocaciones:Maximo / VentanaSegundos).
        Microsoft.AspNetCore.SignalR.HubOptionsExtensions.AddFilter(opciones, filtroLimiteHub);
        // H4 (auditoria 2026-11-27): registra las conexiones por usuario para cortarlas al bloquear la cuenta.
        Microsoft.AspNetCore.SignalR.HubOptionsExtensions.AddFilter<RadioAficionado.Web.Hubs.FiltroCorteUsuariosBloqueados>(opciones);
    });
    builder.Services.AddSingleton<RadioAficionado.Web.Hubs.RegistroConexionesHub>();
    builder.Services.AgregarCapaDeAplicacion();
    builder.Services.AgregarCapaDeInfraestructura();
    // AgregarModosDigitales() retirado (saneamiento-tecnico Fase 6): la Web no decodifica; ADR-006/ADR-007.
    builder.Services.AgregarCapaDeIa();

    // Servicios de tunelado remoto
    builder.Services.AddScoped<IUnidadDeTrabajoIdentidad, UnidadDeTrabajoIdentidad>();
    builder.Services.AddScoped<IServicioApiKeys, ServicioApiKeys>();
    builder.Services.AddScoped<IRepositorioPreferenciasUi, RepositorioPreferenciasUi>();
    builder.Services.AddSingleton<RegistroServiciosConectados>();
    builder.Services.AddSingleton<RadioAficionado.Web.Hubs.RegistroInvitadosSdr>();
    builder.Services.AddSingleton<ControladorTimeoutPtt>();
    builder.Services.AddSingleton<MetricasConexion>();
    // Estacion compartida con roles, cuotas y turnos (PRP estacion-compartida-roles)
    builder.Services.AgregarEstacionCompartidaWeb();
    // Demostracion para visitantes sin sesion y datos propios con sesion (PRP paridad web/app): proveedor demo en memoria.
    builder.Services.AgregarDatosDemoWeb();
    builder.Services.AgregarParidadWeb();

    // App movil (PRP movil-control-remoto): token por dispositivo, ticket del hub, revocacion inmediata y anillo de claves persistible.
    builder.Services.AgregarDataProtectionWeb(builder.Configuration);
    builder.Services.AgregarServiciosMovil(builder.Configuration);
    // API REST del movil: estado de turno de la estacion compartida y emisor de ordenes (la estacion de casa decide).
    builder.Services.AddSingleton<CacheEstadoEstacion>();
    builder.Services.AddSingleton<EmisorOrdenesEstacionMovil>();

    // PostgreSQL — cadena de conexión desde configuración (obligatoria)
    string cadenaConexion = builder.Configuration.GetConnectionString("RadioAficionado")
        ?? throw new InvalidOperationException(
            "Falta la cadena de conexión 'RadioAficionado'. Ya no se guarda en appsettings.json (sin secretos en el repositorio). " +
            "En producción defínela en appsettings.Production.json o en la variable de entorno ConnectionStrings__RadioAficionado; " +
            "en desarrollo usa 'dotnet user-secrets set \"ConnectionStrings:RadioAficionado\" \"<cadena>\"' (ver docs/guias/secretos-desarrollo.md).");
    builder.Services.AgregarPostgres(cadenaConexion);

    // Comprobaciones de salud reales (PRP saneamiento-tecnico, Fase 5): la base de datos decide "no disponible" (3 s maximo).
    builder.Services.AddHealthChecks()
        .Add(new HealthCheckRegistration(
            "base-de-datos",
            proveedor => ComprobacionBaseDeDatos.Crear(proveedor),
            HealthStatus.Unhealthy,
            new[] { "ready" },
            ComprobacionBaseDeDatos.LimitePorDefecto));

    // ASP.NET Identity — contexto separado para no afectar la app de escritorio
    builder.Services.AddDbContext<ContextoIdentidadRadioAficionado>(opciones =>
    {
        opciones.UseNpgsql(cadenaConexion, npgsqlOpciones =>
            npgsqlOpciones.MigrationsAssembly("RadioAficionado.Infraestructura.Postgres"));
    });

    builder.Services.AddIdentity<UsuarioRadio, IdentityRole>(opciones =>
    {
        // Contraseña: razonable sin ser molesto
        opciones.Password.RequiredLength = 8;
        opciones.Password.RequireDigit = true;
        opciones.Password.RequireLowercase = true;
        opciones.Password.RequireUppercase = true;
        opciones.Password.RequireNonAlphanumeric = false;
        opciones.Password.RequiredUniqueChars = 4;

        // Bloqueo por intentos fallidos
        opciones.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        opciones.Lockout.MaxFailedAccessAttempts = 5;
        opciones.Lockout.AllowedForNewUsers = true;

        // Usuario
        opciones.User.RequireUniqueEmail = true;
        opciones.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789/";

        // No requerir confirmación de email por ahora
        opciones.SignIn.RequireConfirmedEmail = false;
    })
    .AddEntityFrameworkStores<ContextoIdentidadRadioAficionado>()
    .AddDefaultTokenProviders();

    // Correo de cuenta (verificacion y restablecimiento): SMTP si Email:Smtp esta configurado; si no, solo se registra el enlace en el log.
    builder.Services.Configure<RadioAficionado.Web.Servicios.Mensajeria.OpcionesCorreo>(builder.Configuration.GetSection(RadioAficionado.Web.Servicios.Mensajeria.OpcionesCorreo.Seccion));
    builder.Services.Configure<DataProtectionTokenProviderOptions>(opciones =>
    {
        int horas = builder.Configuration.GetValue<int?>("Email:CaducidadEnlaceHoras") ?? 24;
        opciones.TokenLifespan = TimeSpan.FromHours(Math.Clamp(horas, 1, 72));
    });
    builder.Services.TryAddSingleton(TimeProvider.System);
    builder.Services.TryAddSingleton<RadioAficionado.Web.Servicios.Mensajeria.IEjecutorSegundoPlano, RadioAficionado.Web.Servicios.Mensajeria.EjecutorSegundoPlano>();
    builder.Services.AddSingleton<RadioAficionado.Web.Servicios.Mensajeria.ILimitadorEnviosCorreo, RadioAficionado.Web.Servicios.Mensajeria.LimitadorEnviosCorreo>();
    // Panel de administracion (solo propietario): ajustes de correo cifrados en fichero, con prioridad sobre Email:* y lectura en caliente.
    builder.Services.AgregarPanelAdministracion();
    builder.Services.AddScoped<RadioAficionado.Web.Servicios.Mensajeria.IEnviadorCorreo>(RadioAficionado.Web.Servicios.Mensajeria.SelectorEnviadorCorreo.Crear);
    builder.Services.AddScoped<RadioAficionado.Web.Servicios.Mensajeria.IServicioCorreosCuenta, RadioAficionado.Web.Servicios.Mensajeria.ServicioCorreosCuenta>();

    // Esquema de autenticacion por clave de API (para el servicio local)
    builder.Services.AddAuthentication()
        .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
            ApiKeyAuthenticationHandler.NombreEsquema, null)
        .AddScheme<AuthenticationSchemeOptions, MovilBearerAuthenticationHandler>(
            ManejadoresMovil.EsquemaBearer, null)
        .AddScheme<AuthenticationSchemeOptions, TicketHubAuthenticationHandler>(
            ManejadoresMovil.EsquemaTicketHub, null);

    // Politica de escritura del log global (H1 auditoria 2026-11-26): solo los propietarios listados en Sitio:Propietarios (vacio = nadie).
    builder.Services.AgregarPoliticaPropietarioDelSitio();

    // Configurar cookie de autenticación
    builder.Services.ConfigureApplicationCookie(opciones =>
    {
        opciones.LoginPath = "/Cuenta/IniciarSesion";
        opciones.LogoutPath = "/Cuenta/CerrarSesion";
        opciones.AccessDeniedPath = "/Cuenta/IniciarSesion";
        opciones.Cookie.HttpOnly = true;
        opciones.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        // Lax y no Strict: los enlaces de verificacion de correo y de restablecimiento llegan desde fuera (cliente de correo) y con Strict la primera navegacion iria sin sesion (ver ADR-009).
        opciones.Cookie.SameSite = SameSiteMode.Lax;
        opciones.ExpireTimeSpan = TimeSpan.FromDays(14);
        opciones.SlidingExpiration = true;
    });

    // H4 (auditoria 2026-11-27): el sello de seguridad se revalida cada minuto (por defecto 30). Al bloquear a un usuario se renueva el sello,
    // asi que su cookie deja de valer en como mucho 1 minuto.
    builder.Services.Configure<SecurityStampValidatorOptions>(opciones => opciones.ValidationInterval = TimeSpan.FromMinutes(1));

    WebApplication app = builder.Build();

    // Comprueba si el anillo de claves es persistente y avisa si no lo es (los tokens de los moviles dependen de el).
    app.Services.GetRequiredService<VerificadorAnilloClaves>().Registrar();

    // M3 (auditoria 2026-11-27): las cabeceras reenviadas (esquema y IP) se aplican antes de HSTS y de la redireccion a HTTPS.
    app.UseForwardedHeaders();

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Inicio/Error");
        app.UseHsts();
    }

    app.UseMiddleware<CabecerasSeguridadMiddleware>();

    // 404 con la marca del sitio para paginas; las rutas de API, hubs y ficheros estaticos conservan su respuesta original.
    app.UseWhen(
        contexto => !contexto.Request.Path.StartsWithSegments("/api")
            && !contexto.Request.Path.StartsWithSegments("/hubs")
            && !Path.HasExtension(contexto.Request.Path.Value),
        rama => rama.UseStatusCodePagesWithReExecute("/Inicio/NoEncontrado"));
    app.UseHttpsRedirection();
    // Descargas de instaladores: carpeta fuera de wwwroot (Sitio:RutaDescargas), solo lectura y siempre como adjunto.
    ServicioDescargas servicioDescargas = app.Services.GetRequiredService<ServicioDescargas>();
    Directory.CreateDirectory(servicioDescargas.Carpeta);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(Path.GetFullPath(servicioDescargas.Carpeta)),
        RequestPath = "/descargas",
        ServeUnknownFileTypes = true,
        DefaultContentType = "application/octet-stream",
        OnPrepareResponse = contexto => contexto.Context.Response.Headers.ContentDisposition = "attachment"
    });
    app.UseStaticFiles();
    app.UseRouting();
    app.UsarLocalizacionWeb();
    app.UseCors("PermitirEscritorio");
    app.UseAuthentication();
    // M4: el limitador va tras la autenticacion (limita por usuario; antes siempre veia un anonimo) y antes de la autorizacion (cuenta tambien los 401).
    app.UseMiddleware<RateLimitingMiddleware>();
    app.UseAuthorization();

    // Correlation ID: adjunta el identificador de traza de cada request a los logs (Art. 17)
    app.Use(async (contexto, siguiente) =>
    {
        using (Serilog.Context.LogContext.PushProperty("CorrelationId", contexto.TraceIdentifier))
        {
            await siguiente();
        }
    });

    app.UseSerilogRequestLogging();

    app.MapControllers();
    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Inicio}/{action=Index}/{id?}");

    // Salud: /health/live (el proceso responde) y /health/ready o /health (base de datos). Cuerpo minimo, sin detalles internos.
    app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = registro => registro.Tags.Contains("ready") });
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = registro => registro.Tags.Contains("ready") });

    // Hubs de SignalR para tunelado remoto
    app.MapHub<HubTunelServicio>("/hubs/tunel-servicio");
    app.MapHub<HubRelayRig>("/hubs/relay-rig");
    app.MapHub<HubRelaySdr>("/hubs/relay-sdr");

    // Endpoint de metricas (solo en desarrollo)
    if (app.Environment.IsDevelopment())
    {
        app.MapGet("/api/metricas", (MetricasConexion metricas) => Results.Ok(metricas.ObtenerSnapshot()));
    }

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "La aplicación web terminó inesperadamente");
}
finally
{
    Log.CloseAndFlush();
}
