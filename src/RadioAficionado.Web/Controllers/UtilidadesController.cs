using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Controlador de utilidades publicas para radioaficionados.
/// Herramientas, espectro radio, propagacion solar y satelites.
/// </summary>
public class UtilidadesController(ILogger<UtilidadesController> logger) : Controller
{
    private readonly ILogger<UtilidadesController> _logger = logger;

    /// <summary>
    /// Herramientas de calculo: conversor potencia, distancia grids, Maidenhead, plan bandas, RST, alfabeto NATO.
    /// </summary>
    public IActionResult Herramientas()
    {
        _logger.LogDebug("Accediendo a Utilidades/Herramientas");
        return View();
    }

    /// <summary>
    /// Calculadoras de antena y linea de transmision (dipolo, vertical, yagi, balun, perdidas, ROE y complementarias).
    /// </summary>
    public IActionResult Calculadoras()
    {
        _logger.LogDebug("Accediendo a Utilidades/Calculadoras");
        return View();
    }

    /// <summary>
    /// Tabla del espectro radioelectrico completo (0 Hz a THz).
    /// </summary>
    public IActionResult Espectro()
    {
        _logger.LogDebug("Accediendo a Utilidades/Espectro");
        return View();
    }

    /// <summary>
    /// Dashboard de propagacion solar con datos NOAA en tiempo real.
    /// </summary>
    public IActionResult Propagacion()
    {
        _logger.LogDebug("Accediendo a Utilidades/Propagacion");
        return View();
    }

    /// <summary>
    /// Informacion de satelites de radioaficion.
    /// </summary>
    public IActionResult Satelites()
    {
        _logger.LogDebug("Accediendo a Utilidades/Satelites");
        return View();
    }

    /// <summary>
    /// Pasarela JSON hacia NOAA SWPC para el panel de propagacion (la CSP impide llamar a NOAA desde el navegador).
    /// </summary>
    /// <param name="fuente">Nombre de una fuente de la lista cerrada.</param>
    /// <param name="cancelacion">Token de cancelacion.</param>
    /// <returns>El JSON de NOAA, 400 si la fuente no existe o 503 si no hay datos.</returns>
    [HttpGet]
    [ResponseCache(Duration = 120, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> DatosSolares(string? fuente, CancellationToken cancelacion)
    {
        if (!ProxyDatosSolares.EsFuenteValida(fuente))
        {
            return BadRequest();
        }

        string? cuerpo = await ProxyDatosSolares.ObtenerAsync(fuente!, cancelacion);
        return cuerpo is null ? StatusCode(StatusCodes.Status503ServiceUnavailable) : Content(cuerpo, "application/json");
    }
}
