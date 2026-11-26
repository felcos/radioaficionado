using Microsoft.AspNetCore.Mvc;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Pantalla local de la estacion compartida en el PC de casa: aprobacion de miembros (unica via en modo estricto), lista de bloqueo, corte
/// general, presencia del propietario y toma de la radio. Funciona sin internet: solo habla con la API local del propio Servicio.
/// </summary>
public sealed class EstacionLocalController : Controller
{
    /// <summary>Pantalla de gestion local.</summary>
    /// <returns>Vista.</returns>
    public IActionResult Index()
    {
        ViewData["Seccion"] = "EstacionCompartida";
        return View();
    }
}
