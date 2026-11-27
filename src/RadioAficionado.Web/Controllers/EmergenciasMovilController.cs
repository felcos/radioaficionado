using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Web.Api.Dtos;
using RadioAficionado.Web.Autenticacion;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Entrada de mensajes de emergencia de la app movil (<c>api/movil/emergencias/mensajes</c>). La web publica NO guarda datos de
/// emergencia (ADR-007 y ADR-023: sin tablas, sin contexto y sin servicios de emergencias), asi que el endpoint existe para que la app
/// reciba una respuesta clara y conserve el mensaje en su cola local: contesta 501 y la app lo trata como "funcion no disponible", sin
/// marcarlo como enviado ni como fallido. Cuando se decida un almacen en servidor (ver DEUDA.md), se implementara aqui de forma
/// idempotente por <c>Id</c>, con validacion y saneado, tope de tamano y limite de ritmo por persona.
/// </summary>
[ApiController]
[Route("api/movil/emergencias")]
[Authorize(AuthenticationSchemes = ManejadoresMovil.EsquemaBearer)]
public sealed class EmergenciasMovilController : ControllerBase
{
    /// <summary>Codigo estable que acompana al 501.</summary>
    public const string CodigoNoDisponible = "emergencias_no_disponibles";

    /// <summary>Recibe un mensaje de la cola del telefono. Sin almacen de emergencias en la web: 501 sin leer ni guardar el cuerpo.</summary>
    /// <returns>501 con codigo estable (401 si no hay sesion).</returns>
    [HttpPost("mensajes")]
    [RequestSizeLimit(65_536)]
    public IActionResult RecibirMensaje() => StatusCode(StatusCodes.Status501NotImplemented, new ErrorApiMovil(CodigoNoDisponible));
}
