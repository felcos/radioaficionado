using Microsoft.AspNetCore.Mvc;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Pagina de emergencias (EmComm): formularios, cola de mensajes, registro de red, canales, intercambio y ajustes. La sirve al propio equipo y, si el acceso desde la
/// red local esta activado, a los dispositivos autorizados por PIN (lo decide el middleware de emergencias, que mantiene una lista cerrada de rutas).
/// </summary>
public sealed class EmergenciasController : Controller
{
    /// <summary>Pagina principal de emergencias.</summary>
    /// <returns>Vista.</returns>
    public IActionResult Index()
    {
        ViewData["Seccion"] = "Emergencias";
        return View();
    }
}
