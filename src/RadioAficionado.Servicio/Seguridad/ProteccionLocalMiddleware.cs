using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Seguridad;

/// <summary>
/// Protege el Servicio local (que solo escucha en localhost) frente a paginas de otros origenes abiertas en el navegador del propio usuario.
/// </summary>
/// <remarks>
/// <para>Dos amenazas que ni el filtro de loopback ni CORS cubren:</para>
/// <list type="bullet">
/// <item><b>Reasignacion de DNS (DNS rebinding):</b> una pagina de un dominio hostil cuyo nombre pasa a resolver a 127.0.0.1 hace
/// peticiones "del mismo origen" al Servicio, con conexion de loopback, y podria leer la pagina (y el token de sesion local) o
/// llamar a la API. Se rechaza todo <c>Host</c> que no sea localhost, 127.0.0.1 o [::1] (mas los de <c>Seguridad:HostsPermitidos</c>).</item>
/// <item><b>Secuestro de WebSocket entre sitios:</b> los navegadores no aplican CORS a los WebSocket, de modo que cualquier pagina
/// puede abrir <c>ws://localhost:5200/hubs/rig</c> y llamar a los metodos del hub (PTT, activar perfiles...). El navegador siempre envia
/// <c>Origin</c>: se rechaza si su host y puerto no coinciden con los de la propia peticion. Los clientes que no son navegadores
/// (Escritorio, pruebas) no envian <c>Origin</c> y pasan.</item>
/// </list>
/// </remarks>
public sealed class ProteccionLocalMiddleware
{
    /// <summary>Clave de configuracion con los nombres de host adicionales permitidos.</summary>
    public const string ClaveHostsPermitidos = "Seguridad:HostsPermitidos";

    private static readonly string[] _hostsLocales = ["localhost", "127.0.0.1", "[::1]"];

    private readonly RequestDelegate _siguiente;
    private readonly ILogger<ProteccionLocalMiddleware>? _logger;
    private readonly HashSet<string> _hostsPermitidos;

    /// <summary>Crea el middleware.</summary>
    /// <param name="siguiente">Siguiente paso de la tuberia.</param>
    /// <param name="configuracion">Configuracion (opcional) con hosts adicionales.</param>
    /// <param name="logger">Registro (opcional).</param>
    public ProteccionLocalMiddleware(
        RequestDelegate siguiente,
        IConfiguration? configuracion = null,
        ILogger<ProteccionLocalMiddleware>? logger = null)
    {
        _siguiente = siguiente ?? throw new ArgumentNullException(nameof(siguiente));
        _logger = logger;
        _hostsPermitidos = new HashSet<string>(_hostsLocales, StringComparer.OrdinalIgnoreCase);

        string[]? extra = configuracion?.GetSection(ClaveHostsPermitidos).Get<string[]>();
        if (extra is not null)
        {
            foreach (string host in extra.Where(h => !string.IsNullOrWhiteSpace(h)))
            {
                _hostsPermitidos.Add(host.Trim());
            }
        }
    }

    /// <summary>Comprueba el host y el origen y deja pasar o responde 403.</summary>
    /// <param name="contexto">Contexto HTTP.</param>
    /// <returns>Tarea.</returns>
    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);

        // Acceso desde la red local a emergencias (PRP emergencias): el middleware de emergencias, que va antes, ya valido el PIN del dispositivo y que la ruta
        // esta en su lista cerrada; el Host de esa peticion es la direccion de red del equipo, no localhost.
        if (contexto.Items.TryGetValue(RadioAficionado.Servicio.Emergencias.AccesoEmergenciasMiddleware.ItemValidada, out object? validada) && validada is true)
        {
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        string host = contexto.Request.Host.Host;
        if (!_hostsPermitidos.Contains(host))
        {
            await RechazarAsync(contexto, "host no permitido", host).ConfigureAwait(false);
            return;
        }

        string? origen = contexto.Request.Headers.Origin.ToString();
        if (!string.IsNullOrWhiteSpace(origen) && !OrigenCoincide(origen, contexto.Request))
        {
            await RechazarAsync(contexto, "origen no permitido", origen).ConfigureAwait(false);
            return;
        }

        await _siguiente(contexto).ConfigureAwait(false);
    }

    /// <summary>
    /// Un origen es valido si usa http o https y su host y puerto son los de la propia peticion.
    /// </summary>
    /// <param name="origen">Valor de la cabecera <c>Origin</c>.</param>
    /// <param name="peticion">Peticion en curso.</param>
    /// <returns>True si el origen es el propio Servicio.</returns>
    public static bool OrigenCoincide(string origen, HttpRequest peticion)
    {
        ArgumentNullException.ThrowIfNull(peticion);

        if (!Uri.TryCreate(origen, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            // Incluye el origen "null" (paginas locales, iframes aislados): nunca es el Servicio.
            return false;
        }

        int puertoPeticion = peticion.Host.Port ?? (string.Equals(peticion.Scheme, "https", StringComparison.OrdinalIgnoreCase) ? 443 : 80);
        return string.Equals(uri.Host, peticion.Host.Host, StringComparison.OrdinalIgnoreCase) && uri.Port == puertoPeticion;
    }

    private async Task RechazarAsync(HttpContext contexto, string motivo, string valor)
    {
        _logger?.LogWarning("Peticion al Servicio local rechazada ({Motivo}): {Valor}", motivo, RegistroAuditoriaRemota.Limpiar(valor, 80));
        contexto.Response.StatusCode = StatusCodes.Status403Forbidden;
        contexto.Response.ContentType = "text/plain; charset=utf-8";
        await contexto.Response.WriteAsync("No autorizado.").ConfigureAwait(false);
    }
}
