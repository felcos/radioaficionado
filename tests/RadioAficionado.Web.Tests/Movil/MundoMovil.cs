using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Data;

namespace RadioAficionado.Web.Tests.Movil;

/// <summary>Reloj de pruebas que solo avanza cuando se le ordena.</summary>
public sealed class RelojDePrueba : TimeProvider
{
    private DateTimeOffset _ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Avanza el reloj.</summary>
    /// <param name="tiempo">Tiempo a avanzar.</param>
    public void Avanzar(TimeSpan tiempo) => _ahora += tiempo;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _ahora;
}

/// <summary>Proveedor de registro que guarda todo lo escrito para comprobar que no hay credenciales en los logs.</summary>
public sealed class ProveedorLogCaptura : ILoggerProvider
{
    private readonly List<string> _mensajes = new();

    /// <summary>Todo lo registrado.</summary>
    public IReadOnlyList<string> Mensajes
    {
        get
        {
            lock (_mensajes)
            {
                return _mensajes.ToList();
            }
        }
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Capturador(this);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class Capturador(ProveedorLogCaptura padre) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (padre._mensajes)
            {
                padre._mensajes.Add(formatter(state, exception) + (exception?.ToString() ?? string.Empty));
            }
        }
    }
}

/// <summary>
/// Aplicacion real de la Web arrancada en memoria (EF InMemory, reloj manual, registro capturado) para probar la autenticacion del
/// movil de extremo a extremo: login, renovacion, revocacion, ticket del hub y aislamiento entre usuarios.
/// </summary>
public sealed class MundoMovil : WebApplicationFactory<Program>
{
    /// <summary>Contrasena valida de los usuarios de prueba.</summary>
    public const string Contrasena = "Abcdef1!xyz";

    private readonly string _bd = "movil_" + Guid.NewGuid().ToString("N");
    private readonly int _loginPorMinuto;

    /// <summary>Reloj manual usado por el servicio movil.</summary>
    public RelojDePrueba Reloj { get; } = new();

    /// <summary>Registro capturado.</summary>
    public ProveedorLogCaptura Log { get; } = new();

    /// <summary>Crea el mundo.</summary>
    /// <param name="loginPorMinuto">Limite de intentos de login por minuto y direccion.</param>
    public MundoMovil(int loginPorMinuto = 1000)
    {
        _loginPorMinuto = loginPorMinuto;
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:RadioAficionado", "Host=127.0.0.1;Port=1;Database=prueba;Username=prueba;Timeout=1");
        builder.UseSetting("Movil:SegundosVigilancia", "1");
        builder.UseSetting("Movil:LoginPorMinutoYDireccion", _loginPorMinuto.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.ConfigureServices(servicios =>
        {
            List<ServiceDescriptor> eliminar = servicios
                .Where(d => d.ServiceType == typeof(DbContextOptions<ContextoIdentidadRadioAficionado>)
                    || d.ServiceType == typeof(ContextoIdentidadRadioAficionado)
                    || (d.ServiceType.IsGenericType && d.ServiceType.GenericTypeArguments.Contains(typeof(ContextoIdentidadRadioAficionado))))
                .ToList();
            foreach (ServiceDescriptor d in eliminar)
            {
                servicios.Remove(d);
            }

            servicios.AddDbContext<ContextoIdentidadRadioAficionado>(o => o.UseInMemoryDatabase(_bd));
            servicios.RemoveAll<TimeProvider>();
            servicios.AddSingleton<TimeProvider>(Reloj);
            servicios.AddSingleton<ILoggerProvider>(Log);
        });
    }

    /// <summary>Crea un usuario con la contrasena de pruebas.</summary>
    /// <param name="nombre">Nombre de usuario (minusculas y digitos).</param>
    /// <returns>Identificador del usuario.</returns>
    public async Task<string> CrearUsuarioAsync(string nombre)
    {
        using IServiceScope ambito = Services.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        UsuarioRadio usuario = new() { UserName = nombre, Email = nombre + "@ejemplo.test", Indicativo = nombre.ToUpperInvariant(), Nombre = nombre, FechaRegistro = DateTime.UtcNow };
        IdentityResult resultado = await usuarios.CreateAsync(usuario, Contrasena);
        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException(string.Join(";", resultado.Errors.Select(e => e.Description)));
        }

        return usuario.Id;
    }

    /// <summary>Cambia la contrasena del usuario (renueva el sello de seguridad).</summary>
    /// <param name="usuarioId">Usuario.</param>
    public async Task CambiarContrasenaAsync(string usuarioId)
    {
        using IServiceScope ambito = Services.CreateScope();
        UserManager<UsuarioRadio> usuarios = ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>();
        UsuarioRadio usuario = (await usuarios.FindByIdAsync(usuarioId))!;
        string token = await usuarios.GeneratePasswordResetTokenAsync(usuario);
        IdentityResult resultado = await usuarios.ResetPasswordAsync(usuario, token, "Otra1Clave!xyz");
        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException("No se pudo cambiar la contrasena");
        }
    }

    /// <summary>Lee un dispositivo directamente de la base de datos.</summary>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <returns>Entidad o null.</returns>
    public async Task<DispositivoMovil?> LeerDispositivoAsync(Guid dispositivoId)
    {
        using IServiceScope ambito = Services.CreateScope();
        ContextoIdentidadRadioAficionado contexto = ambito.ServiceProvider.GetRequiredService<ContextoIdentidadRadioAficionado>();
        return await contexto.DispositivosMovil.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dispositivoId);
    }

    /// <summary>Cliente HTTP sin cookies ni redirecciones.</summary>
    /// <returns>Cliente.</returns>
    public HttpClient Cliente() => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });

    /// <summary>Inicia sesion como un telefono nuevo.</summary>
    /// <param name="cliente">Cliente HTTP.</param>
    /// <param name="usuario">Usuario.</param>
    /// <param name="contrasena">Contrasena.</param>
    /// <param name="nombreDispositivo">Nombre del telefono.</param>
    /// <returns>Respuesta HTTP.</returns>
    public static Task<HttpResponseMessage> LoginAsync(HttpClient cliente, string usuario, string contrasena = Contrasena, string nombreDispositivo = "Movil de prueba")
        => cliente.PostAsJsonAsync("/api/movil/login", new SolicitudLoginMovil(usuario, contrasena, nombreDispositivo, "android", "1.0.0"));

    /// <summary>Inicia sesion y devuelve la sesion (falla si no es correcto).</summary>
    /// <param name="cliente">Cliente HTTP.</param>
    /// <param name="usuario">Usuario.</param>
    /// <returns>Sesion emitida.</returns>
    public static async Task<RespuestaSesionMovil> LoginCorrectoAsync(HttpClient cliente, string usuario)
    {
        using HttpResponseMessage respuesta = await LoginAsync(cliente, usuario);
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<RespuestaSesionMovil>())!;
    }

    /// <summary>Peticion autenticada con el token Bearer.</summary>
    /// <param name="cliente">Cliente.</param>
    /// <param name="metodo">Metodo HTTP.</param>
    /// <param name="ruta">Ruta.</param>
    /// <param name="token">Token de acceso.</param>
    /// <param name="cuerpo">Cuerpo opcional.</param>
    /// <returns>Respuesta.</returns>
    public static async Task<HttpResponseMessage> ConTokenAsync(HttpClient cliente, HttpMethod metodo, string ruta, string? token, object? cuerpo = null)
    {
        using HttpRequestMessage peticion = new(metodo, ruta);
        if (token is not null)
        {
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (cuerpo is not null)
        {
            peticion.Content = JsonContent.Create(cuerpo);
        }

        return await cliente.SendAsync(peticion);
    }

    /// <summary>Pide un ticket de hub con el token.</summary>
    /// <param name="cliente">Cliente.</param>
    /// <param name="token">Token de acceso.</param>
    /// <returns>Ticket o null si se rechazo.</returns>
    public static async Task<TicketHubMovil?> PedirTicketAsync(HttpClient cliente, string token)
    {
        using HttpResponseMessage respuesta = await ConTokenAsync(cliente, HttpMethod.Post, "/api/movil/ticket-hub", token);
        return respuesta.IsSuccessStatusCode ? await respuesta.Content.ReadFromJsonAsync<TicketHubMovil>() : null;
    }

    /// <summary>Crea una conexion SignalR al hub del relay con un ticket, sin negociacion (un solo uso por conexion).</summary>
    /// <param name="ticket">Ticket de un solo uso.</param>
    /// <returns>Conexion sin iniciar.</returns>
    public HubConnection CrearConexionHub(string ticket)
    {
        Uri direccion = new(Server.BaseAddress, "hubs/relay-rig?ticket=" + Uri.EscapeDataString(ticket));
        return new HubConnectionBuilder()
            .WithUrl(direccion, opciones =>
            {
                opciones.SkipNegotiation = true;
                opciones.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.WebSockets;
                opciones.WebSocketFactory = async (contexto, ct) =>
                {
                    WebSocketClient cliente = Server.CreateWebSocketClient();
                    return await cliente.ConnectAsync(contexto.Uri, ct);
                };
            })
            .Build();
    }
}
