using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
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
using RadioAficionado.Web.Servicios.Idiomas;
using RadioAficionado.Web.Servicios.Movil;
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
    builder.Services.AddSignalR(opciones =>
    {
        // Deteccion de conexiones muertas mas rapida que el valor por defecto; el PTT del movil se libera ademas por latido propio (2 s).
        opciones.KeepAliveInterval = TimeSpan.FromSeconds(10);
        opciones.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
    });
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

    // App movil (PRP movil-control-remoto): token por dispositivo, ticket del hub, revocacion inmediata y anillo de claves persistible.
    builder.Services.AgregarDataProtectionWeb(builder.Configuration);
    builder.Services.AgregarServiciosMovil(builder.Configuration);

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
        opciones.ExpireTimeSpan = TimeSpan.FromDays(14);
        opciones.SlidingExpiration = true;
    });

    WebApplication app = builder.Build();

    // Comprueba si el anillo de claves es persistente y avisa si no lo es (los tokens de los moviles dependen de el).
    app.Services.GetRequiredService<VerificadorAnilloClaves>().Registrar();

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Inicio/Error");
        app.UseHsts();
    }

    app.UseHttpsRedirection();
    app.UseStaticFiles();
    app.UseMiddleware<RateLimitingMiddleware>();
    app.UseRouting();
    app.UsarLocalizacionWeb();
    app.UseCors("PermitirEscritorio");
    app.UseAuthentication();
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
