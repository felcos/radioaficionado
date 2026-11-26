using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Sirve los recursos web de temas generados desde el catalogo unico (<see cref="CatalogoTemas"/>):
/// la hoja de estilo con las variables CSS de cada tema y el script <c>ra-temas.js</c>.
/// No hay ficheros CSS de colores escritos a mano: todo sale del catalogo en tiempo de ejecucion.
/// </summary>
[Route("temas")]
public sealed class TemasController : ControllerBase
{
    /// <summary>
    /// Hoja de estilo con las variables de color de todos los temas, el puente de Bootstrap y las reglas de accesibilidad.
    /// </summary>
    [HttpGet("temas.css")]
    public IActionResult HojaDeEstilo()
    {
        return Servir(ExportadorTemaCss.HojaConPropios(), "text/css", ExportadorTemaCss.VersionConPropios());
    }

    /// <summary>
    /// Script <c>ra-temas.js</c>: cambio de tema en caliente, persistencia y paleta de datos.
    /// </summary>
    [HttpGet("ra-temas.js")]
    public IActionResult ScriptTemas()
    {
        return Servir(RecursosTemas.ScriptTemas, "text/javascript", RecursosTemas.VersionScriptTemas);
    }

    /// <summary>
    /// Avisos de licencia de los recursos de terceros usados como base (texto plano, contenido de <c>NOTICES.md</c>).
    /// </summary>
    [HttpGet("avisos-licencias")]
    public IActionResult AvisosDeLicencias()
    {
        return Content(RecursosTemas.Avisos, "text/plain; charset=utf-8");
    }

    private IActionResult Servir(string contenido, string tipo, string version)
    {
        string etag = $"\"{version}\"";
        Response.Headers.ETag = etag;
        Response.Headers.CacheControl = "no-cache";

        if (Request.Headers.IfNoneMatch.ToString() == etag)
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return Content(contenido, tipo + "; charset=utf-8");
    }
}
