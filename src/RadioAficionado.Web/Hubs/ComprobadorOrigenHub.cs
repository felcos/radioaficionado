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

        return Uri.TryCreate(origen, UriKind.Absolute, out Uri? uri)
            && string.Equals(uri.Authority, http.Request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }
}
