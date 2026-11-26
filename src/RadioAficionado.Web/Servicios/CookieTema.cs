using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Web.Servicios;

/// <summary>
/// Lee y escribe la cookie <c>ra_tema</c> que lleva la preferencia de tema de la Web publica, de modo que el
/// servidor pueda escribir el tema en la etiqueta raiz al renderizar (sin parpadeo). Nunca se confia en su valor:
/// siempre se valida contra el catalogo.
/// </summary>
public static class CookieTema
{
    /// <summary>
    /// Devuelve la preferencia valida guardada en la cookie, o cadena vacia ("sin elegir").
    /// </summary>
    /// <param name="peticion">Peticion HTTP actual.</param>
    /// <returns>Id de tema, "automatico" o cadena vacia.</returns>
    public static string Leer(HttpRequest peticion)
    {
        ArgumentNullException.ThrowIfNull(peticion);

        string? valor = peticion.Cookies[PreferenciasApariencia.NombreCookieTema];
        return CatalogoTemas.EsPreferenciaValida(valor) ? valor!.Trim().ToLowerInvariant() : string.Empty;
    }

    /// <summary>
    /// Escribe (o borra, si esta vacia) la cookie de tema. No es HttpOnly: <c>ra-temas.js</c> tambien la escribe.
    /// </summary>
    /// <param name="respuesta">Respuesta HTTP.</param>
    /// <param name="preferencia">Preferencia ya validada.</param>
    /// <param name="https">Si la peticion es HTTPS (la cookie se marca Secure).</param>
    public static void Escribir(HttpResponse respuesta, string preferencia, bool https)
    {
        ArgumentNullException.ThrowIfNull(respuesta);

        if (string.IsNullOrEmpty(preferencia))
        {
            respuesta.Cookies.Delete(PreferenciasApariencia.NombreCookieTema, new CookieOptions { Path = "/" });
            return;
        }

        respuesta.Cookies.Append(PreferenciasApariencia.NombreCookieTema, preferencia, new CookieOptions
        {
            Path = "/",
            MaxAge = TimeSpan.FromDays(365),
            SameSite = SameSiteMode.Lax,
            Secure = https,
            HttpOnly = false,
            IsEssential = true
        });
    }
}
