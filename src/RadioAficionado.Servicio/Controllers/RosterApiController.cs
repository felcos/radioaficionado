using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Servicio.Dtos;
using RadioAficionado.Servicio.Interoperabilidad;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Exige la cabecera <c>X-Panel-Interop: 1</c> en las operaciones que cambian estado, envian datos o cambian la red. Una cabecera
/// propia fuerza la comprobacion previa del navegador (CORS), de modo que otra pagina abierta en el mismo equipo no puede
/// accionar el servicio local (Art. 6).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiereCabeceraInteropAttribute : ActionFilterAttribute
{
    /// <summary>Nombre de la cabecera exigida.</summary>
    public const string NombreCabecera = "X-Panel-Interop";

    /// <inheritdoc />
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.HttpContext.Request.Headers[NombreCabecera] != "1")
        {
            context.Result = new ObjectResult(new { mensaje = "No autorizado: falta la cabecera del panel." }) { StatusCode = StatusCodes.Status403Forbidden };
        }
    }
}

/// <summary>Cuerpo de la peticion para responder a una estacion.</summary>
/// <param name="Clave">Clave de la estacion en el roster.</param>
public sealed record ResponderRosterDto(string? Clave);

/// <summary>Cuerpo para guardar los ajustes del roster y del mapa.</summary>
/// <param name="Roster">Ajustes de la lista de llamadas y de las alertas.</param>
/// <param name="Mapa">Ajustes del mapa en vivo.</param>
public sealed record AjustesRosterDto(ConfiguracionRoster? Roster, ConfiguracionMapaVivo? Mapa);

/// <summary>
/// API local del roster (lista de llamadas con necesidades) y del mapa en vivo. Errores: 400 parametros invalidos, 403 sin
/// cabecera del panel, 404 estacion o preset no encontrado, 500 error interno generico (el detalle va al registro).
/// </summary>
[Route("api/roster")]
[ApiController]
public sealed class RosterApiController : ControllerBase
{
    private readonly RosterEnVivo _roster;
    private readonly ProveedorAjustesInterop _ajustes;
    private readonly IIndiceLogbook _indice;
    private readonly ServicioRespuestaRoster _respuesta;
    private readonly IResolutorEntidades _resolutor;
    private readonly TimeProvider _reloj;
    private readonly ILogger<RosterApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    public RosterApiController(
        RosterEnVivo roster,
        ProveedorAjustesInterop ajustes,
        IIndiceLogbook indice,
        ServicioRespuestaRoster respuesta,
        IResolutorEntidades resolutor,
        ILogger<RosterApiController> logger,
        TimeProvider? reloj = null)
    {
        _resolutor = resolutor ?? throw new ArgumentNullException(nameof(resolutor));
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _indice = indice ?? throw new ArgumentNullException(nameof(indice));
        _respuesta = respuesta ?? throw new ArgumentNullException(nameof(respuesta));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Estaciones vigentes con sus necesidades.</summary>
    [HttpGet]
    public IActionResult Obtener()
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        IReadOnlyList<EstacionRoster> estaciones = _roster.ObtenerEstaciones();
        return Ok(new
        {
            total = estaciones.Count,
            estaciones = estaciones.Select(e => EstacionRosterDto.Desde(e, ahora)),
            tienePosicionPropia = _roster.TienePosicionPropia,
            localizadorPropio = _ajustes.LocalizadorPropio,
            entidadPropia = string.IsNullOrWhiteSpace(_ajustes.IndicativoPropio) ? null : _resolutor.Resolver(_ajustes.IndicativoPropio).Entidad?.Prefijo,
            contactosEnIndice = _indice.TotalContactos,
            confirmacionDisponible = _indice.ConfirmacionesDisponibles,
            ajustes = new { _ajustes.Interop.Roster.CaducidadMin }
        });
    }

    /// <summary>Datos del mapa en vivo: estaciones con cuadricula, posicion propia y ajustes.</summary>
    [HttpGet("mapa")]
    public IActionResult ObtenerMapa()
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        ConfiguracionMapaVivo mapa = _ajustes.Interop.Mapa;
        IEnumerable<EstacionRosterDto> estaciones = _roster.ObtenerEstaciones()
            .Where(e => e.Latitud.HasValue && e.Longitud.HasValue && (ahora - e.UltimaVez).TotalMinutes <= mapa.EdadMaxMin)
            .Select(e => EstacionRosterDto.Desde(e, ahora));

        double? latitud = null;
        double? longitud = null;
        if (AnalizadorMensajeCq.EsCuadricula(_ajustes.LocalizadorPropio))
        {
            RadioAficionado.Dominio.ObjetosDeValor.Coordenadas coordenadas = new RadioAficionado.Dominio.ObjetosDeValor.Localizador(_ajustes.LocalizadorPropio).ObtenerCoordenadas();
            latitud = coordenadas.Latitud;
            longitud = coordenadas.Longitud;
        }

        return Ok(new
        {
            estaciones,
            qth = new { latitud, longitud, localizador = _ajustes.LocalizadorPropio },
            ajustes = mapa
        });
    }

    /// <summary>Ajustes del roster, de las alertas y del mapa.</summary>
    [HttpGet("ajustes")]
    public IActionResult ObtenerAjustes()
    {
        return Ok(new { roster = _ajustes.Interop.Roster, mapa = _ajustes.Interop.Mapa });
    }

    /// <summary>Guarda los ajustes del roster, de las alertas y del mapa.</summary>
    /// <param name="cuerpo">Ajustes nuevos.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("ajustes")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> GuardarAjustes([FromBody] AjustesRosterDto cuerpo, CancellationToken ct)
    {
        if (cuerpo?.Roster is null || cuerpo.Mapa is null)
        {
            return BadRequest(new { mensaje = "Faltan los ajustes del roster o del mapa." });
        }

        try
        {
            await _ajustes.GuardarAsync(c =>
            {
                ConfiguracionRoster anterior = c.Roster;
                c.Roster = cuerpo.Roster;
                c.Roster.Presets = anterior.Presets;
                c.Mapa = cuerpo.Mapa;
                string? error = ProveedorAjustesInterop.Validar(c);
                if (error is not null)
                {
                    throw new ArgumentException(error);
                }
            }, ct).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { mensaje = ex.Message });
        }

        _roster.EstablecerCaducidad(_ajustes.Interop.Roster.CaducidadMin);
        return Ok(new { roster = _ajustes.Interop.Roster, mapa = _ajustes.Interop.Mapa });
    }

    /// <summary>Filtros guardados.</summary>
    [HttpGet("presets")]
    public IActionResult ObtenerPresets()
    {
        return Ok(_ajustes.Interop.Roster.Presets);
    }

    /// <summary>Guarda (o sustituye) un preset de filtros con nombre.</summary>
    /// <param name="preset">Preset a guardar.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("presets")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> GuardarPreset([FromBody] PresetRoster preset, CancellationToken ct)
    {
        if (preset is null || string.IsNullOrWhiteSpace(preset.Nombre) || preset.Nombre.Trim().Length > 60)
        {
            return BadRequest(new { mensaje = "El preset necesita un nombre de hasta 60 caracteres." });
        }

        if (!string.IsNullOrEmpty(preset.Modificador) && !Enum.TryParse(preset.Modificador, true, out ModificadorCq _))
        {
            return BadRequest(new { mensaje = "El modificador de CQ no es valido." });
        }

        string nombre = preset.Nombre.Trim();
        await _ajustes.GuardarAsync(c =>
        {
            c.Roster.Presets.RemoveAll(p => string.Equals(p.Nombre, nombre, StringComparison.OrdinalIgnoreCase));
            preset.Nombre = nombre;
            c.Roster.Presets.Add(preset);
        }, ct).ConfigureAwait(false);
        return Ok(_ajustes.Interop.Roster.Presets);
    }

    /// <summary>Borra un preset de filtros.</summary>
    /// <param name="nombre">Nombre del preset.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpDelete("presets/{nombre}")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> BorrarPreset(string nombre, CancellationToken ct)
    {
        if (!_ajustes.Interop.Roster.Presets.Any(p => string.Equals(p.Nombre, nombre, StringComparison.OrdinalIgnoreCase)))
        {
            return NotFound(new { mensaje = "No encontrado" });
        }

        await _ajustes.GuardarAsync(c => c.Roster.Presets.RemoveAll(p => string.Equals(p.Nombre, nombre, StringComparison.OrdinalIgnoreCase)), ct).ConfigureAwait(false);
        return Ok(_ajustes.Interop.Roster.Presets);
    }

    /// <summary>Responde a una estacion con la decodificacion propia o por UDP a la aplicacion de origen.</summary>
    /// <param name="cuerpo">Estacion a la que responder.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("responder")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> Responder([FromBody] ResponderRosterDto cuerpo, CancellationToken ct)
    {
        if (cuerpo is null || string.IsNullOrWhiteSpace(cuerpo.Clave))
        {
            return BadRequest(new { mensaje = "Falta la clave de la estacion." });
        }

        try
        {
            ServicioRespuestaRoster.Resultado? resultado = await _respuesta.ResponderAsync(cuerpo.Clave, ct).ConfigureAwait(false);
            if (resultado is null)
            {
                return NotFound(new { mensaje = "No encontrado" });
            }

            return resultado.Correcto
                ? Ok(new { via = resultado.Via, mensaje = resultado.Mensaje })
                : StatusCode(StatusCodes.Status503ServiceUnavailable, new { via = resultado.Via, mensaje = resultado.Mensaje });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error al responder a una estacion del roster.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = "Error interno." });
        }
    }

    /// <summary>Vacia el roster.</summary>
    [HttpPost("limpiar")]
    [RequiereCabeceraInterop]
    public IActionResult Limpiar()
    {
        _roster.Limpiar("limpieza manual");
        return Ok(new { total = _roster.Total.ToString(CultureInfo.InvariantCulture) });
    }
}
