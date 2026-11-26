using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.Apariencia;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// API local de apariencia avanzada: programacion del tema, temas propios (importar, exportar, quitar) e informe de contraste.
/// Codigos de error: 400 parametros invalidos, 404 tema inexistente, 413 fichero mayor de 64 KB, 422 tema propio invalido (lista de motivos).
/// El texto de cada tema importado nunca llega a la hoja de estilo sin pasar por la validacion de color estricto (Art. 6).
/// </summary>
[Route("api/apariencia")]
[ApiController]
public sealed class AparienciaApiController : ControllerBase
{
    private readonly ServicioApariencia _apariencia;
    private readonly IServicioConfiguracion _configuracion;

    /// <summary>
    /// Crea el controlador.
    /// </summary>
    /// <param name="apariencia">Servicio de apariencia avanzada.</param>
    /// <param name="configuracion">Servicio de configuracion.</param>
    public AparienciaApiController(ServicioApariencia apariencia, IServicioConfiguracion configuracion)
    {
        _apariencia = apariencia ?? throw new ArgumentNullException(nameof(apariencia));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <summary>
    /// Programacion actual del tema.
    /// </summary>
    /// <returns>La programacion.</returns>
    [HttpGet("programacion")]
    public ActionResult<ProgramacionTema> ObtenerProgramacion()
    {
        return Ok(_apariencia.ObtenerProgramacion());
    }

    /// <summary>
    /// Guarda la programacion del tema (valida todos los campos antes de tocar nada).
    /// </summary>
    /// <param name="programacion">Programacion nueva.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La programacion guardada, o 400 con la lista de errores.</returns>
    [HttpPut("programacion")]
    public async Task<IActionResult> GuardarProgramacion([FromBody] ProgramacionTema programacion, CancellationToken ct)
    {
        if (programacion is null)
        {
            return BadRequest(new { errores = new[] { "cuerpo: no puede ser nulo" } });
        }

        IReadOnlyList<string> errores = await _apariencia.GuardarProgramacionAsync(programacion, ct);
        return errores.Count > 0 ? BadRequest(new { errores }) : Ok(programacion);
    }

    /// <summary>
    /// Que tema toca ahora segun la programacion (lo consulta el navegador cada minuto).
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Si esta activa y el id del tema.</returns>
    [HttpGet("programacion/ahora")]
    public async Task<IActionResult> TemaAhora(CancellationToken ct)
    {
        ConfiguracionCompleta config = await _configuracion.CargarAsync(ct);
        string? tema = _apariencia.TemaProgramado(config.Estacion, DateTimeOffset.UtcNow);
        Response.Headers.CacheControl = "no-store";
        return Ok(new { activa = tema is not null, tema });
    }

    /// <summary>
    /// Lista los temas propios importados.
    /// </summary>
    /// <returns>Identificador, nombre y esquema de cada tema propio.</returns>
    [HttpGet("temas/propios")]
    public IActionResult ListarPropios()
    {
        return Ok(RegistroTemasPropios.Todos.Select(t => new { id = t.Id, nombre = t.Nombre, esquema = t.Esquema == EsquemaColor.Oscuro ? "oscuro" : "claro" }));
    }

    /// <summary>
    /// Importa un tema propio. El cuerpo es el contenido del fichero de tema (JSON), de hasta 64 KB.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200 con el tema importado, 413 si es demasiado grande o 422 con la lista de motivos.</returns>
    [HttpPost("temas/importar")]
    [RequestSizeLimit(ValidadorColor.TamanoMaximoTemaBytes + 1024)]
    public async Task<IActionResult> Importar(CancellationToken ct)
    {
        if (Request.ContentLength is > ValidadorColor.TamanoMaximoTemaBytes)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { errores = new[] { "fichero: supera el tamano maximo de 64 KB" } });
        }

        string contenido;
        using (StreamReader lector = new(Request.Body, Encoding.UTF8, true, 4096, true))
        {
            char[] buffer = new char[ValidadorColor.TamanoMaximoTemaBytes + 1];
            int leidos = await lector.ReadBlockAsync(buffer.AsMemory(), ct);
            if (leidos > ValidadorColor.TamanoMaximoTemaBytes)
            {
                return StatusCode(StatusCodes.Status413PayloadTooLarge, new { errores = new[] { "fichero: supera el tamano maximo de 64 KB" } });
            }

            contenido = new string(buffer, 0, leidos);
        }

        ResultadoImportacionTema resultado = await _apariencia.ImportarAsync(contenido, ct);
        if (!resultado.Correcta)
        {
            return UnprocessableEntity(new { errores = resultado.Errores });
        }

        return Ok(new { id = resultado.Tema!.Id, nombre = resultado.Tema.Nombre });
    }

    /// <summary>
    /// Quita un tema propio.
    /// </summary>
    /// <param name="id">Identificador del tema propio.</param>
    /// <returns>204 si se quito, 404 si no existe (los temas del catalogo no se pueden quitar).</returns>
    [HttpDelete("temas/propios/{id}")]
    public IActionResult QuitarPropio(string id)
    {
        return _apariencia.Quitar(id) ? NoContent() : NotFound(new { error = "tema propio inexistente" });
    }

    /// <summary>
    /// Exporta un tema (del catalogo o propio) como fichero de intercambio.
    /// </summary>
    /// <param name="id">Identificador del tema.</param>
    /// <returns>El fichero JSON para descargar, o 404.</returns>
    [HttpGet("temas/exportar/{id}")]
    public IActionResult Exportar(string id)
    {
        DefinicionTema? tema = CatalogoTemas.ObtenerPorId(id);
        if (tema is null)
        {
            return NotFound(new { error = "tema inexistente" });
        }

        string json = ArchivoTemaPropio.Exportar(tema);
        return File(Encoding.UTF8.GetBytes(json), "application/json", $"tema-{tema.Id}.ra-tema.json");
    }

    /// <summary>
    /// Informe de contraste por tema (Markdown).
    /// </summary>
    /// <returns>El informe como texto.</returns>
    [HttpGet("temas/informe-contraste")]
    public IActionResult InformeDeContraste()
    {
        return Content(InformeContraste.Generar(), "text/markdown; charset=utf-8");
    }
}
