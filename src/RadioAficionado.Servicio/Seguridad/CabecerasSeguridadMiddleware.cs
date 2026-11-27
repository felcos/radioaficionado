using RadioAficionado.Compartido.Seguridad;

namespace RadioAficionado.Servicio.Seguridad;

/// <summary>Anade a cada respuesta las cabeceras de seguridad (CSP con nonce, anti-clickjacking, nosniff...) y deja el nonce en <c>HttpContext.Items</c> para las vistas.</summary>
public sealed class CabecerasSeguridadMiddleware(RequestDelegate siguiente)
{
    /// <summary>Origenes de imagen adicionales: teselas de los mapas.</summary>
    public static readonly string[] OrigenesImagen = ["https://*.basemaps.cartocdn.com"];

    /// <summary>Anade las cabeceras y sigue con la tuberia.</summary>
    /// <param name="contexto">Contexto HTTP.</param>
    /// <returns>Tarea.</returns>
    public Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        string nonce = PoliticaCabecerasSeguridad.GenerarNonce();
        contexto.Items[PoliticaCabecerasSeguridad.ClaveNonce] = nonce;
        IHeaderDictionary cabeceras = contexto.Response.Headers;
        cabeceras["Content-Security-Policy"] = PoliticaCabecerasSeguridad.ConstruirCsp(nonce, OrigenesImagen);
        foreach (KeyValuePair<string, string> cabecera in PoliticaCabecerasSeguridad.CabecerasFijas)
        {
            cabeceras[cabecera.Key] = cabecera.Value;
        }

        return siguiente(contexto);
    }
}
