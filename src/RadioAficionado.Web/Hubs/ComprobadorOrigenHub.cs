namespace RadioAficionado.Web.Hubs;

/// <summary>
/// Comprobacion del encabezado <c>Origin</c> en la conexion de un hub con cookie (M14 de la auditoria 2026-11-26): un navegador siempre lo envia en un
/// WebSocket, asi que una pagina de otro origen (por ejemplo otra app del mismo dominio) no puede abrir el hub con la cookie del usuario.
/// Sin <c>Origin</c> (cliente nativo del movil con ticket) se admite: esos clientes no llevan cookie ambiental.
/// </summary>
public static class ComprobadorOrigenHub
{
    /// <summary>True si la conexion se admite por su origen.</summary>
    /// <param name="http">Contexto HTTP de la conexion (null en pruebas sin HTTP: se admite).</param>
    /// <returns>True si no hay <c>Origin</c> o coincide con el host de la peticion.</returns>
    public static bool Permitido(HttpContext? http)
    {
        if (http is null)
        {
            return true;
        }

        string origen = http.Request.Headers.Origin.ToString();
        if (string.IsNullOrWhiteSpace(origen))
        {
            return true;
        }

        if (!Uri.TryCreate(origen, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        if (string.Equals(uri.Authority, http.Request.Host.Value, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // L12 (revision 2026-11-27): si nginx no reenvia la cabecera Host, Request.Host es el de Kestrel (localhost:5700) y el origen real del navegador no
        // coincidiria nunca. Se admite tambien un origen cuyo host figure de forma EXPLICITA en AllowedHosts (la propia lista de hosts del sitio); un "*" no cuenta.
        return HostEnAllowedHosts(uri.Host, http.RequestServices?.GetService<IConfiguration>()?["AllowedHosts"]);
    }

    /// <summary>True si el host figura tal cual en la lista <c>AllowedHosts</c> (separada por punto y coma, sin comodines).</summary>
    /// <param name="host">Host del origen (sin puerto).</param>
    /// <param name="allowedHosts">Valor de <c>AllowedHosts</c>.</param>
    /// <returns>True si esta listado.</returns>
    public static bool HostEnAllowedHosts(string host, string? allowedHosts)
    {
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(allowedHosts))
        {
            return false;
        }

        foreach (string entrada in allowedHosts.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (entrada.Contains('*', StringComparison.Ordinal))
            {
                continue;
            }

            int puerto = entrada.LastIndexOf(':');
            string nombre = puerto > 0 && entrada.IndexOf(']') < puerto ? entrada[..puerto] : entrada;
            if (string.Equals(nombre, host, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
