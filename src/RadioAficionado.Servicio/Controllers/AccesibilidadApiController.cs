using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Accesibilidad;
using RadioAficionado.Servicio.Accesibilidad;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// API local de accesibilidad: anuncios para lector de pantalla, avisos por voz, perfil de bajo consumo y atajos de teclado reasignables
/// (PRP de plataforma y accesibilidad). Las reglas de atajos (formato, reservas, conflictos) las aplica <see cref="GestorAtajos"/> en el servidor;
/// el navegador solo muestra el resultado. Los errores usan los codigos del PRP: 400 parametros invalidos, 404 esquema inexistente, 413 fichero
/// demasiado grande.
/// </summary>
[Route("api/accesibilidad")]
[ApiController]
public sealed class AccesibilidadApiController : ControllerBase
{
    private readonly ServicioPreferenciasAccesibilidad _servicio;

    /// <summary>
    /// Crea el controlador.
    /// </summary>
    /// <param name="servicio">Servicio de preferencias de accesibilidad.</param>
    public AccesibilidadApiController(ServicioPreferenciasAccesibilidad servicio)
    {
        _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
    }

    /// <summary>
    /// Estado actual de accesibilidad.
    /// </summary>
    /// <returns>Preferencias y atajos efectivos.</returns>
    [HttpGet]
    public ActionResult<EstadoAccesibilidadDto> Obtener()
    {
        return Ok(_servicio.ObtenerEstado());
    }

    /// <summary>
    /// Guarda preferencias (los campos nulos no cambian).
    /// </summary>
    /// <param name="dto">Cambios.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado resultante.</returns>
    [HttpPut("preferencias")]
    public async Task<ActionResult<EstadoAccesibilidadDto>> GuardarPreferencias([FromBody] PreferenciasAccesibilidadDto dto, CancellationToken ct)
    {
        if (dto is null)
        {
            return BadRequest(new { error = "cuerpo" });
        }

        await _servicio.ActualizarAsync(p => p with
        {
            Anuncios = dto.Anuncios ?? p.Anuncios,
            AvisosVoz = dto.AvisosVoz ?? p.AvisosVoz,
            BajoConsumo = dto.BajoConsumo ?? p.BajoConsumo,
            Voz = dto.Voz ?? p.EventosDeVoz
        }, ct);
        return Ok(_servicio.ObtenerEstado());
    }

    /// <summary>
    /// Asigna o quita el atajo de un comando en el esquema activo.
    /// </summary>
    /// <param name="dto">Comando, atajo y si se confirma sustituir los conflictos.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la asignacion y estado. Con conflicto no se guarda nada (409 con los comandos en conflicto).</returns>
    [HttpPost("atajos/asignar")]
    public async Task<IActionResult> Asignar([FromBody] AsignarAtajoDto dto, CancellationToken ct)
    {
        if (dto is null || string.IsNullOrWhiteSpace(dto.IdComando))
        {
            return BadRequest(new { error = "idComando" });
        }

        GestorAtajos gestor = _servicio.CrearGestor();
        ResultadoAsignacion resultado = gestor.Asignar(dto.IdComando, dto.Atajo, dto.Sustituir);

        switch (resultado.Estado)
        {
            case EstadoAsignacion.ComandoDesconocido:
                return NotFound(new { error = "comando", resultado });
            case EstadoAsignacion.Invalido:
            case EstadoAsignacion.EsquemaDeFabrica:
                return BadRequest(new { error = resultado.Estado.ToString(), resultado });
            case EstadoAsignacion.Conflicto:
                return Conflict(new { error = "conflicto", resultado });
            default:
                await _servicio.GuardarAtajosAsync(gestor, ct);
                return Ok(new { resultado, estado = _servicio.ObtenerEstado() });
        }
    }

    /// <summary>
    /// Crea un esquema propio como copia del activo y lo activa.
    /// </summary>
    /// <param name="dto">Nombre.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado resultante.</returns>
    [HttpPost("atajos/esquemas")]
    public async Task<IActionResult> CrearEsquema([FromBody] NombreEsquemaDto dto, CancellationToken ct)
    {
        GestorAtajos gestor = _servicio.CrearGestor();
        if (dto is null || !gestor.CrearEsquema(dto.Nombre ?? string.Empty))
        {
            return BadRequest(new { error = "nombre" });
        }

        await _servicio.GuardarAtajosAsync(gestor, ct);
        return Ok(_servicio.ObtenerEstado());
    }

    /// <summary>
    /// Activa un esquema (cambio instantaneo de atajos).
    /// </summary>
    /// <param name="dto">Nombre del esquema.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado resultante, o 404 si no existe.</returns>
    [HttpPost("atajos/activar")]
    public async Task<IActionResult> Activar([FromBody] NombreEsquemaDto dto, CancellationToken ct)
    {
        GestorAtajos gestor = _servicio.CrearGestor();
        if (dto is null || !gestor.Activar(dto.Nombre ?? string.Empty))
        {
            return NotFound(new { error = "esquema" });
        }

        await _servicio.GuardarAtajosAsync(gestor, ct);
        return Ok(_servicio.ObtenerEstado());
    }

    /// <summary>
    /// Elimina un esquema propio.
    /// </summary>
    /// <param name="nombre">Nombre.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado resultante, o 404 si no existe.</returns>
    [HttpDelete("atajos/esquemas/{nombre}")]
    public async Task<IActionResult> Eliminar(string nombre, CancellationToken ct)
    {
        GestorAtajos gestor = _servicio.CrearGestor();
        if (!gestor.Eliminar(nombre))
        {
            return NotFound(new { error = "esquema" });
        }

        await _servicio.GuardarAtajosAsync(gestor, ct);
        return Ok(_servicio.ObtenerEstado());
    }

    /// <summary>
    /// Vuelve el esquema activo a los valores de fabrica.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado resultante.</returns>
    [HttpPost("atajos/restaurar")]
    public async Task<IActionResult> Restaurar(CancellationToken ct)
    {
        GestorAtajos gestor = _servicio.CrearGestor();
        gestor.RestaurarPorDefecto();
        await _servicio.GuardarAtajosAsync(gestor, ct);
        return Ok(_servicio.ObtenerEstado());
    }

    /// <summary>
    /// Exporta todos los esquemas como JSON.
    /// </summary>
    /// <returns>Fichero JSON.</returns>
    [HttpGet("atajos/exportar")]
    public IActionResult Exportar()
    {
        return Content(_servicio.CrearGestor().Exportar(), "application/json");
    }

    /// <summary>
    /// Importa esquemas desde JSON (cuerpo de la peticion como texto JSON).
    /// </summary>
    /// <param name="cuerpo">Contenido del fichero exportado.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la importacion y estado. 413 si es demasiado grande, 400 si es ilegible.</returns>
    [HttpPost("atajos/importar")]
    public async Task<IActionResult> Importar([FromBody] JsonElement cuerpo, CancellationToken ct)
    {
        string texto = cuerpo.ValueKind == JsonValueKind.String ? cuerpo.GetString() ?? string.Empty : cuerpo.GetRawText();
        if (texto.Length > GestorAtajos.TamanoMaximoImportacion)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "tamano" });
        }

        GestorAtajos gestor = _servicio.CrearGestor();
        ResultadoImportacionAtajos resultado = gestor.Importar(texto);
        if (resultado.Error is not null)
        {
            return BadRequest(new { error = resultado.Error });
        }

        await _servicio.GuardarAtajosAsync(gestor, ct);
        return Ok(new { resultado, estado = _servicio.ObtenerEstado() });
    }
}

/// <summary>
/// Cambios de preferencias de accesibilidad (los campos nulos no cambian).
/// </summary>
/// <param name="Anuncios">Anuncios para lector de pantalla.</param>
/// <param name="AvisosVoz">Avisos por voz.</param>
/// <param name="BajoConsumo">Perfil de bajo consumo.</param>
/// <param name="Voz">Eventos que se hablan.</param>
public sealed record PreferenciasAccesibilidadDto(bool? Anuncios = null, bool? AvisosVoz = null, bool? BajoConsumo = null, EventosVoz? Voz = null);

/// <summary>
/// Peticion de asignar un atajo.
/// </summary>
/// <param name="IdComando">Identificador del comando.</param>
/// <param name="Atajo">Atajo nuevo (null o vacio para quitarlo).</param>
/// <param name="Sustituir">True si el usuario confirmo quitar el atajo a los comandos en conflicto.</param>
public sealed record AsignarAtajoDto(string IdComando, string? Atajo, bool Sustituir = false);

/// <summary>
/// Nombre de un esquema de atajos.
/// </summary>
/// <param name="Nombre">Nombre.</param>
public sealed record NombreEsquemaDto(string? Nombre);
