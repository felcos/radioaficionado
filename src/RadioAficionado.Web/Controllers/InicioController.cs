using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Web.Models;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Controlador para la landing page publica y paginas informativas del sitio.
/// </summary>
public class InicioController(ILogger<InicioController> logger) : Controller
{
    private readonly ILogger<InicioController> _logger = logger;

    /// <summary>
    /// Muestra la landing page publica del sitio con informacion de features y descarga.
    /// </summary>
    /// <returns>Vista de la landing page.</returns>
    [HttpGet]
    public IActionResult Index()
    {
        _logger.LogDebug("Cargando landing page publica");
        return View();
    }

    /// <summary>
    /// Muestra todas las secciones del sitio como tarjetas (sustituye al menu largo de la cabecera).
    /// </summary>
    /// <returns>Vista con la cuadricula de secciones.</returns>
    [HttpGet]
    public IActionResult Secciones()
    {
        return View();
    }

    /// <summary>
    /// Muestra la página de política de privacidad del sitio.
    /// </summary>
    /// <returns>Vista de privacidad.</returns>
    [HttpGet]
    public IActionResult Privacy()
    {
        return View();
    }

    /// <summary>
    /// Muestra la pagina "Acerca de y novedades": ficha de la plataforma e historial de cambios legible.
    /// </summary>
    /// <returns>Vista de acerca de.</returns>
    [HttpGet]
    public IActionResult Acerca()
    {
        return View();
    }

    /// <summary>
    /// Muestra la página de error con el identificador de solicitud.
    /// Usada por UseExceptionHandler("/Inicio/Error") en Program.cs.
    /// </summary>
    /// <returns>Vista de error con el RequestId.</returns>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    /// <summary>
    /// Pagina 404 con la marca del sitio. La usa <c>UseStatusCodePagesWithReExecute</c> (solo para rutas que no son de API ni de hubs).
    /// </summary>
    /// <returns>Vista de "no encontrado" con el codigo 404.</returns>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult NoEncontrado()
    {
        // La re-ejecucion conserva el codigo original: solo el 404 muestra la pagina con marca; el resto (400, 401, 403...) mantiene su respuesta.
        int codigo = Response.StatusCode;
        if (codigo != StatusCodes.Status404NotFound)
        {
            return new StatusCodeResult(codigo);
        }

        return View();
    }

}
