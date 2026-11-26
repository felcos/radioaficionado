using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Servicio.Plataforma;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Descripcion formal de la interfaz local (OpenAPI 3.0) y acceso al visor local, sin recursos externos: el visor es una pagina estatica del propio
/// Servicio que funciona sin conexion.
/// </summary>
[Route("api/docs")]
[ApiController]
public sealed class DocumentacionApiController : ControllerBase
{
    private readonly GeneradorOpenApi _generador;

    /// <summary>Crea el controlador.</summary>
    /// <param name="generador">Generador del documento.</param>
    public DocumentacionApiController(GeneradorOpenApi generador)
    {
        _generador = generador ?? throw new ArgumentNullException(nameof(generador));
    }

    /// <summary>Documento OpenAPI 3.0 de todos los puntos de acceso de la interfaz local, con descripcion, permiso exigido y ejemplo de uso.</summary>
    /// <returns>El documento JSON.</returns>
    [HttpGet("openapi.json")]
    public IActionResult ObtenerDocumento() =>
        Content(_generador.GenerarTexto(typeof(DocumentacionApiController).Assembly.GetName().Version?.ToString(3) ?? "0.0.0"), "application/json");

    /// <summary>Lista plana de los puntos de acceso con su resumen, para el visor local y para comprobar que ninguno queda sin documentar.</summary>
    /// <returns>Puntos de acceso.</returns>
    [HttpGet("puntos")]
    public ActionResult<IReadOnlyList<PuntoDeAcceso>> ObtenerPuntos() => Ok(_generador.ObtenerPuntos());

    /// <summary>Abre el visor local de la documentacion.</summary>
    /// <returns>Redireccion a la pagina del visor.</returns>
    [HttpGet]
    public IActionResult AbrirVisor() => Redirect("/documentacion-api/index.html");
}
