using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Api;

/// <summary>
/// Lee y guarda las preferencias de apariencia del usuario autenticado (columna <c>usuarios.preferencias_ui</c>).
/// Contrato de errores: 400 campo y motivo, 401 no autenticado, 413 mas de 4 KB, 500 generico.
/// </summary>
[ApiController]
[Route("api/preferencias-ui")]
public sealed class PreferenciasUiApiController : ControllerBase
{
    private readonly IRepositorioPreferenciasUi _repositorio;
    private readonly ILogger<PreferenciasUiApiController> _logger;

    /// <summary>
    /// Crea el controlador.
    /// </summary>
    /// <param name="repositorio">Repositorio de preferencias.</param>
    /// <param name="logger">Logger.</param>
    public PreferenciasUiApiController(IRepositorioPreferenciasUi repositorio, ILogger<PreferenciasUiApiController> logger)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Devuelve el objeto de preferencias del usuario (vacio si no hay).
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>JSON de preferencias o 401.</returns>
    [HttpGet]
    public async Task<IActionResult> Obtener(CancellationToken ct)
    {
        string? usuarioId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (usuarioId is null)
        {
            return Unauthorized(new { mensaje = "No autorizado" });
        }

        string? json = await _repositorio.ObtenerJsonAsync(usuarioId, ct);
        return Content(json ?? "{}", "application/json");
    }

    /// <summary>
    /// Guarda las preferencias de apariencia enviadas (tema, tamanoTexto, densidad, movimiento), fusionandolas con
    /// el JSON existente para no pisar las claves de otros modulos (por ejemplo el idioma).
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200 con el JSON resultante, o el error del contrato.</returns>
    [HttpPut]
    public async Task<IActionResult> Guardar(CancellationToken ct)
    {
        string? usuarioId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (usuarioId is null)
        {
            return Unauthorized(new { mensaje = "No autorizado" });
        }

        if (Request.ContentLength is > PreferenciasApariencia.TamanoMaximoBytes)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { mensaje = "Preferencias demasiado grandes" });
        }

        string cuerpo = await LeerCuerpoLimitadoAsync(ct);
        if (Encoding.UTF8.GetByteCount(cuerpo) > PreferenciasApariencia.TamanoMaximoBytes)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { mensaje = "Preferencias demasiado grandes" });
        }

        IReadOnlyList<string> errores = PreferenciasApariencia.ValidarJson(cuerpo, out IReadOnlyDictionary<string, string> valores);
        if (errores.Count > 0)
        {
            return BadRequest(new { mensaje = "Preferencias no validas", errores });
        }

        try
        {
            string? actual = await _repositorio.ObtenerJsonAsync(usuarioId, ct);
            string fusionado = PreferenciasApariencia.Fusionar(actual, valores);

            if (Encoding.UTF8.GetByteCount(fusionado) > PreferenciasApariencia.TamanoMaximoBytes)
            {
                return StatusCode(StatusCodes.Status413PayloadTooLarge, new { mensaje = "Preferencias demasiado grandes" });
            }

            bool guardado = await _repositorio.GuardarJsonAsync(usuarioId, fusionado, ct);
            if (!guardado)
            {
                // La columna aun no existe (migracion diferida): el tema sigue funcionando por cookie.
                return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = "Error interno" });
            }

            if (valores.TryGetValue("tema", out string? tema))
            {
                CookieTema.Escribir(Response, tema.Trim().ToLowerInvariant(), Request.IsHttps);
            }

            return Content(fusionado, "application/json");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar las preferencias de apariencia ({CorrelationId}).", HttpContext.TraceIdentifier);
            return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = "Error interno" });
        }
    }

    private async Task<string> LeerCuerpoLimitadoAsync(CancellationToken ct)
    {
        using StreamReader lector = new(Request.Body, Encoding.UTF8);
        char[] buffer = new char[PreferenciasApariencia.TamanoMaximoBytes + 1];
        int leidos = await lector.ReadBlockAsync(buffer.AsMemory(), ct);
        return new string(buffer, 0, leidos);
    }
}
