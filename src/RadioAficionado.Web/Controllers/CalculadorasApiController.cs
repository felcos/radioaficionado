using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Web.Controllers;

/// <summary>Entradas de una calculadora publica (en texto, con coma o punto decimal).</summary>
/// <param name="Entradas">Entradas por nombre.</param>
public sealed record SolicitudCalculoPublicaDto(Dictionary<string, string>? Entradas);

/// <summary>
/// API publica de las calculadoras de antena y de linea de transmision (sin sesion). Usa el mismo motor de Dominio que el Servicio local
/// (<see cref="DespachadorCalculos"/>), de modo que no hay formulas repetidas. No guarda nada ni lee ficheros del servidor: el catalogo de
/// cables es el de serie. El limite de peticiones lo aplica <c>RateLimitingMiddleware</c> a toda la ruta <c>/api/</c>.
/// </summary>
/// <remarks>
/// Contrato de errores: 400 entrada invalida (campo y motivo), 429 demasiadas peticiones (middleware), 500 error interno generico.
/// </remarks>
[Route("api/calculadoras")]
[ApiController]
public sealed class CalculadorasApiController : ControllerBase
{
    private readonly ILogger<CalculadorasApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="logger">Registro.</param>
    public CalculadorasApiController(ILogger<CalculadorasApiController> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Tipos de calculadora, ejemplos precargados y cables de serie.</summary>
    /// <returns>Datos para montar la pantalla.</returns>
    [HttpGet("calc/tipos")]
    public IActionResult Tipos()
    {
        return Ok(new
        {
            tipos = DespachadorCalculos.Tipos,
            ejemplos = DespachadorCalculos.Ejemplos,
            cables = CatalogoCables.PorDefecto.Cables.OrderBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
                .Select(c => new { c.Id, c.Nombre, c.ImpedanciaOhm, c.FactorVelocidad, c.Fuente, c.EsPersonalizado }),
        });
    }

    /// <summary>Ejecuta una calculadora.</summary>
    /// <param name="tipo">Tipo de calculadora.</param>
    /// <param name="cuerpo">Entradas.</param>
    /// <returns>Resultado con formulas, hipotesis y avisos; 400 con campo y motivo si la entrada es invalida.</returns>
    [HttpPost("calc/{tipo}")]
    public IActionResult Calcular(string tipo, [FromBody] SolicitudCalculoPublicaDto cuerpo)
    {
        try
        {
            RespuestaCalculo r = DespachadorCalculos.Calcular(tipo, cuerpo.Entradas ?? new Dictionary<string, string>());
            if (!r.Resultado.Valido)
            {
                string codigo = r.Resultado.CodigoError ?? "Calc_Err_Falta";
                return StatusCode(StatusCodes.Status400BadRequest, new { mensaje = codigo, codigoMensaje = codigo, campo = r.Resultado.Campo });
            }

            return Ok(new
            {
                tipo = r.Tipo,
                valido = true,
                valores = r.Resultado.Valores,
                formulas = r.Resultado.Formulas,
                hipotesis = r.Resultado.Hipotesis,
                avisos = r.Resultado.Avisos,
                esEstimacion = r.Resultado.EsEstimacion,
                elementos = r.Elementos,
                puntos = r.Puntos,
                lineasRechazadas = r.LineasRechazadas,
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error calculando {Tipo}", tipo);
            return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = "error_interno", codigoMensaje = "error_interno" });
        }
    }
}
