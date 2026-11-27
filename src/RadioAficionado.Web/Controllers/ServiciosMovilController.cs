using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Web.Api.Dtos;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Servicios.Mensajeria;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Consulta de indicativos para la app movil (<c>api/movil/servicios/indicativo/{base}</c>). La web no guarda credenciales de QRZ ni de
/// HamQTH (viven en la estacion de casa), asi que responde con lo que deduce del prefijo (entidad DXCC, continente y zonas) y lo marca
/// como aproximado. Nunca devuelve direccion postal ni correo.
/// </summary>
[ApiController]
[Route("api/movil/servicios")]
[Authorize(AuthenticationSchemes = ManejadoresMovil.EsquemaBearer)]
public sealed class ServiciosMovilController : ControllerBase
{
    /// <summary>Consultas por persona dentro de la ventana.</summary>
    public const int MaximoConsultasPorVentana = 120;

    /// <summary>Ventana del limite de consultas.</summary>
    public static readonly TimeSpan Ventana = TimeSpan.FromMinutes(1);

    private readonly ILimitadorEnviosCorreo _limitador;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el controlador.</summary>
    /// <param name="limitador">Limitador en memoria.</param>
    /// <param name="reloj">Reloj.</param>
    public ServiciosMovilController(ILimitadorEnviosCorreo limitador, TimeProvider reloj)
    {
        _limitador = limitador ?? throw new ArgumentNullException(nameof(limitador));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Datos de un indicativo deducidos del prefijo, sin direccion ni correo.</summary>
    /// <param name="indicativo">Indicativo escrito (con o sin sufijo portatil).</param>
    /// <returns>Datos, 400 si no es un indicativo valido o 404 con codigo si el prefijo no se conoce.</returns>
    [HttpGet("indicativo/{indicativo}")]
    public IActionResult Indicativo(string indicativo)
    {
        string persona = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anonimo";
        if (!_limitador.Permitir("movil-indicativo:" + persona, MaximoConsultasPorVentana, Ventana))
        {
            Response.Headers.RetryAfter = ((int)Ventana.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests, new ErrorApiMovil("demasiados_intentos"));
        }

        (bool valido, string baseCall, _) = ServicioConsultaIndicativos.Normalizar(indicativo);
        if (!valido)
        {
            return StatusCode(StatusCodes.Status400BadRequest, new ErrorApiMovil("indicativo_invalido"));
        }

        DatosIndicativo? datos = ServicioConsultaIndicativos.DatosDePrefijo(baseCall, _reloj.GetUtcNow());
        return datos is null
            ? StatusCode(StatusCodes.Status404NotFound, new ErrorApiMovil("indicativo_no_encontrado"))
            : Ok((datos with { Aproximado = true }).SinDatosPrivados());
    }
}
