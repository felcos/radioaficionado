using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Api.Dtos;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Servicios.Mensajeria;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Buzon minimo de emergencias de la app movil (<c>api/movil/emergencias/mensajes</c>, ADR-043). La web publica NO controla la radio ni es el
/// almacen de emergencias (ADR-007, ADR-023): solo recibe el mensaje, lo sanea y acota, lo guarda de forma idempotente y lo entrega por el
/// tunel a la estacion de casa de ESA persona, que lo mete en su cola. Sin la tabla (migracion preparada y no aplicada) contesta un 503
/// uniforme, nunca un 500: la app conserva el mensaje en su cola y reintenta.
/// </summary>
/// <remarks>
/// Contrato (cuerpo de error <c>{ codigo }</c>): 200 guardado o ya guardado, 400 mensaje invalido, 401 sin sesion, 404 mensaje ajeno o
/// inexistente, 413 contenido demasiado grande, 429 demasiados envios o buzon lleno, 503 buzon no disponible.
/// </remarks>
[ApiController]
[Route("api/movil/emergencias")]
[Authorize(AuthenticationSchemes = ManejadoresMovil.EsquemaBearer)]
public sealed class EmergenciasMovilController : ControllerBase
{
    /// <summary>Codigo estable del 503 (mismo que tenia el 501 anterior, que la app ya trata como "funcion no disponible").</summary>
    public const string CodigoNoDisponible = "emergencias_no_disponibles";

    /// <summary>Envios por persona dentro de la ventana (la cola del movil se vacia en rafaga al volver la red).</summary>
    public const int MaximoEnviosPorVentana = 60;

    /// <summary>Ventana del limite de envios.</summary>
    public static readonly TimeSpan VentanaEnvios = TimeSpan.FromMinutes(1);

    private readonly ServicioBuzonEmergenciasMovil _servicio;
    private readonly ILimitadorEnviosCorreo _limitador;
    private readonly ILogger<EmergenciasMovilController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="servicio">Buzon de emergencias.</param>
    /// <param name="limitador">Limitador en memoria por persona.</param>
    /// <param name="logger">Registro (sin contenido de mensajes).</param>
    public EmergenciasMovilController(ServicioBuzonEmergenciasMovil servicio, ILimitadorEnviosCorreo limitador, ILogger<EmergenciasMovilController> logger)
    {
        _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
        _limitador = limitador ?? throw new ArgumentNullException(nameof(limitador));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private string UsuarioId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;

    /// <summary>true si la excepcion (o alguna interna) es "la tabla no existe" de PostgreSQL (SQLSTATE 42P01).</summary>
    /// <param name="excepcion">Excepcion capturada.</param>
    /// <returns>true si falta la tabla.</returns>
    public static bool EsTablaInexistente(Exception? excepcion)
    {
        for (Exception? actual = excepcion; actual is not null; actual = actual.InnerException)
        {
            if (actual is PostgresException pg && string.Equals(pg.SqlState, PostgresErrorCodes.UndefinedTable, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Recibe un mensaje de la cola del telefono (idempotente por <c>Id</c>) y lo entrega a la estacion de casa si esta conectada.</summary>
    /// <param name="envio">Mensaje.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado del mensaje o el error del contrato.</returns>
    [HttpPost("mensajes")]
    [RequestSizeLimit(65_536)]
    public async Task<IActionResult> RecibirMensaje([FromBody] EnvioMensajeEmergenciaMovil? envio, CancellationToken ct)
    {
        if (!_limitador.Permitir("movil-emerg:" + UsuarioId, MaximoEnviosPorVentana, VentanaEnvios))
        {
            Response.Headers.RetryAfter = ((int)VentanaEnvios.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Error(StatusCodes.Status429TooManyRequests, "demasiados_envios");
        }

        if (envio is null)
        {
            return Error(StatusCodes.Status400BadRequest, "mensaje_invalido");
        }

        try
        {
            ResultadoRecepcionBuzon r = await _servicio.RecibirAsync(UsuarioId, envio.Id, envio.Formulario, envio.Campos, envio.CreadoUtc, ct);
            switch (r.Resultado)
            {
                case ResultadoBuzonEmergencias.Aceptado:
                case ResultadoBuzonEmergencias.Duplicado:
                    return Ok(Proyectar(r.Mensaje!, r.Resultado == ResultadoBuzonEmergencias.Duplicado));
                case ResultadoBuzonEmergencias.TamanoExcedido:
                    return Error(StatusCodes.Status413PayloadTooLarge, "mensaje_demasiado_grande");
                case ResultadoBuzonEmergencias.BuzonLleno:
                    Response.Headers.RetryAfter = "300";
                    return Error(StatusCodes.Status429TooManyRequests, "buzon_lleno");
                case ResultadoBuzonEmergencias.CamposInvalidos:
                    return Error(StatusCodes.Status400BadRequest, "campos_invalidos");
                default:
                    return Error(StatusCodes.Status400BadRequest, "mensaje_invalido");
            }
        }
        catch (Exception ex) when (EsTablaInexistente(ex))
        {
            return NoDisponible(ex);
        }
    }

    /// <summary>Estado de un mensaje propio (nunca devuelve el contenido).</summary>
    /// <param name="id">Identificador del mensaje.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado, 404 si no existe o es de otra persona.</returns>
    [HttpGet("mensajes/{id:guid}")]
    public async Task<IActionResult> Estado(Guid id, CancellationToken ct)
    {
        try
        {
            MensajeEmergenciaMovil? m = await _servicio.ObtenerAsync(UsuarioId, id, ct);
            return m is null ? Error(StatusCodes.Status404NotFound, "mensaje_no_encontrado") : Ok(Proyectar(m, false));
        }
        catch (Exception ex) when (EsTablaInexistente(ex))
        {
            return NoDisponible(ex);
        }
    }

    /// <summary>Ultimos mensajes propios con su estado (sin contenido).</summary>
    /// <param name="tomar">Maximo de filas (1 a 100, por defecto 50).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Lista, del mas reciente al mas antiguo.</returns>
    [HttpGet("mensajes")]
    public async Task<IActionResult> Listar([FromQuery] int tomar = 50, CancellationToken ct = default)
    {
        try
        {
            IReadOnlyList<MensajeEmergenciaMovil> lista = await _servicio.ListarAsync(UsuarioId, Math.Clamp(tomar, 1, 100), ct);
            return Ok(lista.Select(m => Proyectar(m, false)).ToList());
        }
        catch (Exception ex) when (EsTablaInexistente(ex))
        {
            return NoDisponible(ex);
        }
    }

    private static EstadoMensajeEmergenciaMovilDto Proyectar(MensajeEmergenciaMovil m, bool duplicado)
        => new(m.Id, m.Estado.ToString().ToLowerInvariant(), m.Formulario, m.RecibidoEn, m.EntregadoEn, m.MotivoDescarte, duplicado);

    private ObjectResult NoDisponible(Exception ex)
    {
        _logger.LogWarning(ex, "Buzon de emergencias no disponible: falta la tabla (migracion preparada y no aplicada). Se responde 503");
        Response.Headers.RetryAfter = "300";
        return Error(StatusCodes.Status503ServiceUnavailable, CodigoNoDisponible);
    }

    private ObjectResult Error(int estado, string codigo) => StatusCode(estado, new ErrorApiMovil(codigo));
}
