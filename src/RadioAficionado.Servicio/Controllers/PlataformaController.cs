using Microsoft.AspNetCore.Mvc;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Pantalla de plataforma de la app de casa: copias de seguridad, exportar e importar la configuracion, credenciales locales para programas externos,
/// diagnostico, salud del sistema, extensiones, actualizaciones, telemetria y webhooks.
/// </summary>
public sealed class PlataformaController : Controller
{
    /// <summary>
    /// Muestra la pantalla de plataforma.
    /// </summary>
    /// <returns>La vista.</returns>
    public IActionResult Index()
    {
        ViewData["Seccion"] = "Plataforma";
        return View();
    }
}
