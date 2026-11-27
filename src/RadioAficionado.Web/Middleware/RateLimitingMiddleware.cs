using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;

namespace RadioAficionado.Web.Middleware;

/// <summary>
/// Middleware de rate limiting por usuario para rutas de hubs SignalR.
/// Limita a 20 requests por segundo por usuario autenticado.
/// Usa un ConcurrentDictionary en memoria con limpieza periodica de entradas viejas.
/// </summary>
public sealed class RateLimitingMiddleware : IDisposable
{
    private readonly RequestDelegate _siguiente;
    private readonly ILogger<RateLimitingMiddleware> _logger;
    private readonly ConcurrentDictionary<string, RegistroRateLimit> _registros = new();
    private readonly Timer _timerLimpieza;

    /// <summary>Ajuste (<c>RateLimiting:CuentaMaximoPorMinuto</c>): peticiones POST por IP y minuto a login, registro y restablecimiento de contrasena.</summary>
    public const string ClaveConfiguracionCuenta = "RateLimiting:CuentaMaximoPorMinuto";

    /// <summary>Politica estricta por defecto: peticiones POST por IP en una ventana deslizante de un minuto.</summary>
    public const int MaximoCuentaPorMinutoPorDefecto = 15;

    private static readonly Regex _rutaCuentaSensible = new(
        @"(^|/)Cuenta/(IniciarSesion|Registrar|OlvideContrasena|RestablecerContrasena|ConfirmarEmail)/?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(200));

    private readonly int _maximoCuentaPorMinuto;
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _intentosCuenta = new();

    private const int LimitePorSegundo = 20;
    private const int IntervaloLimpiezaSegundos = 60;

    /// <summary>
    /// Crea una nueva instancia del middleware de rate limiting.
    /// </summary>
    /// <param name="siguiente">Siguiente delegado en el pipeline.</param>
    /// <param name="logger">Logger para registrar eventos de rate limiting.</param>
    /// <param name="configuracion">Configuracion opcional (<see cref="ClaveConfiguracionCuenta"/>).</param>
    public RateLimitingMiddleware(
        RequestDelegate siguiente,
        ILogger<RateLimitingMiddleware> logger,
        IConfiguration? configuracion = null)
    {
        int configurado = configuracion?.GetValue<int?>(ClaveConfiguracionCuenta) ?? MaximoCuentaPorMinutoPorDefecto;
        _maximoCuentaPorMinuto = configurado > 0 ? configurado : MaximoCuentaPorMinutoPorDefecto;

        _siguiente = siguiente ?? throw new ArgumentNullException(nameof(siguiente));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _timerLimpieza = new Timer(
            LimpiarEntradasViejas,
            null,
            TimeSpan.FromSeconds(IntervaloLimpiezaSegundos),
            TimeSpan.FromSeconds(IntervaloLimpiezaSegundos));
    }

    /// <summary>
    /// Procesa la solicitud HTTP aplicando rate limiting a rutas de hubs.
    /// </summary>
    /// <param name="contexto">Contexto HTTP de la solicitud.</param>
    public async Task InvokeAsync(HttpContext contexto)
    {
        string ruta = contexto.Request.Path.Value ?? string.Empty;

        // Politica estricta (cierra la deuda de fuerza bruta): login, registro y restablecimiento por IP, solo en POST.
        if (HttpMethods.IsPost(contexto.Request.Method) && EsRutaDeCuentaSensible(ruta) && !PermitirIntentoDeCuenta(contexto))
        {
            contexto.Response.StatusCode = (int)HttpStatusCode.TooManyRequests;
            contexto.Response.Headers.Append("Retry-After", "60");
            return;
        }

        // Solo aplicar rate limiting a rutas de hubs SignalR y endpoints de API
        bool rutaLimitada =
            ruta.StartsWith("/hubs/", StringComparison.OrdinalIgnoreCase) ||
            ruta.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);

        if (!rutaLimitada)
        {
            await _siguiente(contexto);
            return;
        }

        string claveUsuario = ObtenerClaveUsuario(contexto);
        DateTime ahora = DateTime.UtcNow;

        RegistroRateLimit registro = _registros.GetOrAdd(claveUsuario, _ => new RegistroRateLimit());

        lock (registro)
        {
            // Si la ventana actual expiro, reiniciar
            if ((ahora - registro.InicioVentana).TotalSeconds >= 1.0)
            {
                registro.Contador = 0;
                registro.InicioVentana = ahora;
            }

            registro.Contador++;

            if (registro.Contador > LimitePorSegundo)
            {
                _logger.LogWarning(
                    "Rate limit excedido para usuario {Usuario}: {Contador} requests en la ventana actual",
                    claveUsuario,
                    registro.Contador);

                contexto.Response.StatusCode = (int)HttpStatusCode.TooManyRequests;
                contexto.Response.Headers.Append("Retry-After", "1");
                return;
            }
        }

        await _siguiente(contexto);
    }

    /// <summary>True si la ruta es de un formulario de cuenta sensible a la fuerza bruta (con o sin prefijo de cultura).</summary>
    /// <param name="ruta">Ruta de la peticion.</param>
    /// <returns>True si aplica la politica estricta.</returns>
    public static bool EsRutaDeCuentaSensible(string ruta)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(ruta) && _rutaCuentaSensible.IsMatch(ruta);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>Registra un intento POST de la IP y dice si cabe en la ventana deslizante de un minuto.</summary>
    private bool PermitirIntentoDeCuenta(HttpContext contexto)
    {
        string ip = contexto.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
        DateTime ahora = DateTime.UtcNow;
        Queue<DateTime> intentos = _intentosCuenta.GetOrAdd(ip, _ => new Queue<DateTime>());

        lock (intentos)
        {
            while (intentos.Count > 0 && (ahora - intentos.Peek()).TotalSeconds >= 60)
            {
                intentos.Dequeue();
            }

            if (intentos.Count >= _maximoCuentaPorMinuto)
            {
                _logger.LogWarning("Limite estricto de cuenta excedido para la IP {Ip}: {Cuenta} intentos en 60 s", ip, intentos.Count);
                return false;
            }

            intentos.Enqueue(ahora);
            return true;
        }
    }

    /// <summary>
    /// Obtiene la clave de identificacion del usuario para el rate limiting.
    /// Usa el usuario autenticado si existe (el middleware va tras la autenticacion) y la IP remota (ya corregida por UseForwardedHeaders) si no.
    /// </summary>
    public static string ObtenerClaveUsuario(HttpContext contexto)
    {
        if (contexto.User.Identity?.IsAuthenticated == true)
        {
            string? id = contexto.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? contexto.User.Identity.Name;
            if (!string.IsNullOrWhiteSpace(id))
            {
                return "u:" + id;
            }
        }

        return "ip:" + (contexto.Connection.RemoteIpAddress?.ToString() ?? "desconocido");
    }

    /// <summary>
    /// Limpia entradas del diccionario que llevan mas de 60 segundos sin actividad.
    /// </summary>
    private void LimpiarEntradasViejas(object? estado)
    {
        DateTime limite = DateTime.UtcNow.AddSeconds(-IntervaloLimpiezaSegundos);
        int eliminadas = 0;

        foreach (KeyValuePair<string, RegistroRateLimit> entrada in _registros)
        {
            if (entrada.Value.InicioVentana < limite)
            {
                if (_registros.TryRemove(entrada.Key, out _))
                {
                    eliminadas++;
                }
            }
        }

        foreach (KeyValuePair<string, Queue<DateTime>> entrada in _intentosCuenta)
        {
            bool vacia;
            lock (entrada.Value)
            {
                while (entrada.Value.Count > 0 && (DateTime.UtcNow - entrada.Value.Peek()).TotalSeconds >= 60)
                {
                    entrada.Value.Dequeue();
                }

                vacia = entrada.Value.Count == 0;
            }

            if (vacia)
            {
                _intentosCuenta.TryRemove(entrada.Key, out _);
            }
        }

        if (eliminadas > 0)
        {
            _logger.LogDebug("Limpieza de rate limiting: {Eliminadas} entradas viejas eliminadas", eliminadas);
        }
    }

    /// <summary>
    /// Libera los recursos del middleware (timer de limpieza).
    /// </summary>
    public void Dispose()
    {
        _timerLimpieza.Dispose();
    }

    /// <summary>
    /// Registro interno de rate limiting por usuario.
    /// </summary>
    private sealed class RegistroRateLimit
    {
        /// <summary>Cantidad de requests en la ventana actual.</summary>
        public int Contador { get; set; }

        /// <summary>Inicio de la ventana de tiempo actual.</summary>
        public DateTime InicioVentana { get; set; } = DateTime.UtcNow;
    }
}
