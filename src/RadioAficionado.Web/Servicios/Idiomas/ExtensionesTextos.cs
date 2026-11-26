using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Web.Resources;

namespace RadioAficionado.Web.Servicios.Idiomas;

/// <summary>
/// Utilidades de textos traducidos para vistas y controladores de la Web.
/// </summary>
public static class ExtensionesTextos
{
    /// <summary>
    /// Elige la forma singular o plural segun la regla del idioma activo: usa la clave <c>{clave}.one</c> o
    /// <c>{clave}.other</c> (por ejemplo "1 contacto" frente a "3 contactos").
    /// </summary>
    /// <param name="localizador">Localizador de recursos.</param>
    /// <param name="clave">Clave base (sin sufijo).</param>
    /// <param name="cantidad">Cantidad que decide el plural.</param>
    /// <param name="argumentos">Valores de los marcadores del texto.</param>
    /// <returns>El texto de la forma correcta.</returns>
    public static LocalizedString Plural(this IStringLocalizer localizador, string clave, double cantidad, params object[] argumentos)
    {
        ArgumentNullException.ThrowIfNull(localizador);
        string forma = ReglasPlural.Categoria(CultureInfo.CurrentUICulture.Name, cantidad);
        return localizador[clave + "." + forma, argumentos];
    }

    /// <summary>
    /// Traduce un mensaje de controlador (<c>TempData</c>, <c>ModelState</c>) cuya clave de recurso es el propio
    /// texto en espanol. Si no hay localizador disponible (pruebas unitarias sin servidor) devuelve el espanol.
    /// </summary>
    /// <param name="controlador">Controlador que emite el mensaje.</param>
    /// <param name="textoEs">Texto en espanol, que es tambien la clave.</param>
    /// <param name="argumentos">Valores de los marcadores, si los hay.</param>
    /// <returns>Texto en el idioma de la peticion.</returns>
    public static string Texto(this ControllerBase controlador, string textoEs, params object[] argumentos)
    {
        ArgumentNullException.ThrowIfNull(controlador);
        IStringLocalizer<RecursoWeb>? localizador = controlador.HttpContext?.RequestServices?.GetService<IStringLocalizer<RecursoWeb>>();
        if (localizador is null)
        {
            return argumentos.Length > 0 ? string.Format(CultureInfo.CurrentCulture, textoEs, argumentos) : textoEs;
        }

        return localizador[textoEs, argumentos].Value;
    }
}
