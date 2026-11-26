using Microsoft.AspNetCore.Mvc;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Pantalla de accesibilidad de la app de casa: anuncios para lector de pantalla, avisos por voz, perfil de bajo consumo, atajos de teclado
/// reasignables y acceso a los ajustes de apariencia (tema, tamano de texto, densidad y movimiento).
/// </summary>
public sealed class AccesibilidadController : Controller
{
    /// <summary>
    /// Muestra la pantalla de accesibilidad.
    /// </summary>
    /// <returns>La vista.</returns>
    public IActionResult Index()
    {
        ViewData["Seccion"] = "Accesibilidad";
        return View();
    }
}
