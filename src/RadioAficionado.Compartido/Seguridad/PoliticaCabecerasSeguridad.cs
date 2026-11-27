using System.Security.Cryptography;

namespace RadioAficionado.Compartido.Seguridad;

/// <summary>
/// Cabeceras de seguridad HTTP comunes del Servicio y la Web (M7 de la auditoria 2026-11-26): CSP con nonce para los scripts (sin <c>unsafe-inline</c>
/// en scripts), <c>frame-ancestors 'none'</c> contra el clickjacking, nosniff, politica de referer (strict-origin-when-cross-origin: las teselas de OpenStreetMap exigen Referer) y de permisos.
/// Los estilos tampoco admiten <c>unsafe-inline</c>: las vistas ya no usan atributos <c>style</c> ni bloques <c>&lt;style&gt;</c> (los estilos dinamicos se asignan por CSSOM desde JS, que la CSP permite).
/// </summary>
public static class PoliticaCabecerasSeguridad
{
    /// <summary>Clave de <c>HttpContext.Items</c> donde se guarda el nonce de la peticion para las vistas.</summary>
    public const string ClaveNonce = "ra.csp.nonce";

    /// <summary>Genera un nonce aleatorio (16 bytes en Base64 URL-safe, sin relleno: Razor no lo recodifica al escribirlo en el atributo).</summary>
    /// <returns>El nonce.</returns>
    public static string GenerarNonce() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Construye el valor de <c>Content-Security-Policy</c>.</summary>
    /// <param name="nonce">Nonce de la peticion.</param>
    /// <param name="origenesImagen">Origenes de imagen adicionales (teselas de mapa).</param>
    /// <returns>El valor de la cabecera.</returns>
    public static string ConstruirCsp(string nonce, IEnumerable<string>? origenesImagen = null)
    {
        if (string.IsNullOrWhiteSpace(nonce))
        {
            throw new ArgumentException("El nonce es obligatorio.", nameof(nonce));
        }

        string imagenes = "'self' data: blob:" + string.Concat((origenesImagen ?? []).Select(o => " " + o));
        return string.Join("; ",
            "default-src 'self'",
            $"script-src 'self' 'nonce-{nonce}'",
            "style-src 'self'",
            $"img-src {imagenes}",
            "font-src 'self' data:",
            // M4 (auditoria 2026-11-27): 'self' ya cubre ws/wss del mismo origen; "ws: wss:" abiertos permitian exfiltrar a cualquier host.
            "connect-src 'self'",
            "object-src 'none'",
            "frame-ancestors 'none'",
            "base-uri 'self'",
            "form-action 'self'");
    }

    /// <summary>Cabeceras fijas (no dependen de la peticion) y su valor.</summary>
    public static IReadOnlyDictionary<string, string> CabecerasFijas { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["X-Content-Type-Options"] = "nosniff",
        ["X-Frame-Options"] = "DENY",
        ["Referrer-Policy"] = "strict-origin-when-cross-origin",
        ["Permissions-Policy"] = "camera=(), microphone=(self), geolocation=(self), payment=(), usb=(self), serial=(self)",
        ["Cross-Origin-Opener-Policy"] = "same-origin"
    };
}
