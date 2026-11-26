using Microsoft.AspNetCore.Mvc;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Pagina del correo de radio (Winlink): bandeja, redaccion, plantillas, libreta, sesiones y ajustes. Solo se sirve al propio equipo: el buzon no existe en la web
/// publica ni se ofrece a la red local.
/// </summary>
[SoloLocalCorreo(ExigirCabeceraPanel = false)]
public sealed class CorreoController : Controller
{
    /// <summary>Pagina principal del correo de radio.</summary>
    /// <returns>Vista.</returns>
    public IActionResult Index()
    {
        ViewData["Seccion"] = "Correo";
        return View();
    }
}
