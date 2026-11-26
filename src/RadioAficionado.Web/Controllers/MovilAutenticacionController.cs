using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// API de la app movil: inicio de sesion por dispositivo, renovacion con rotacion, ticket del hub, cierre de sesion, gestion y
/// revocacion de dispositivos y registro de push (PRP movil-control-remoto). Solo acepta el token Bearer del dispositivo (nunca
/// cookie), de modo que no hay CSRF. La contrasena solo viaja en la peticion de login y no se registra.
/// </summary>
[ApiController]
[Route("api/movil")]
public sealed class MovilAutenticacionController(
    IServicioSesionMovil _sesion,
    IServicioDispositivosMovil _dispositivos) : ControllerBase
{
    private const string EsquemaBearer = ManejadoresMovil.EsquemaBearer;

    /// <summary>Version del protocolo, version minima y funciones del servidor (sin autenticacion).</summary>
    /// <returns>Version.</returns>
    [HttpGet("version")]
    [AllowAnonymous]
    public ActionResult<VersionProtocoloRelay> Version() => Ok(_sesion.ObtenerVersion());

    /// <summary>Inicia sesion con usuario y contrasena y emite la credencial del dispositivo.</summary>
    /// <param name="solicitud">Credenciales y datos del telefono.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesion o el error del contrato (400, 401, 426, 429).</returns>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] SolicitudLoginMovil solicitud, CancellationToken ct)
    {
        string direccion = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
        ResultadoSesionMovil resultado = await _sesion.IniciarSesionAsync(solicitud, direccion, ct);
        return Traducir(resultado);
    }

    /// <summary>Renueva la sesion rotando la credencial de renovacion.</summary>
    /// <param name="solicitud">Credencial de renovacion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesion renovada o error.</returns>
    [HttpPost("renovar")]
    [AllowAnonymous]
    public async Task<IActionResult> Renovar([FromBody] SolicitudRenovarMovil solicitud, CancellationToken ct)
    {
        ResultadoSesionMovil resultado = await _sesion.RenovarAsync(solicitud, ct);
        return Traducir(resultado);
    }

    /// <summary>Emite un ticket de un solo uso (30 s) para conectar con el hub sin poner el token en la URL.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Ticket.</returns>
    [HttpPost("ticket-hub")]
    [Authorize(AuthenticationSchemes = EsquemaBearer)]
    public async Task<IActionResult> TicketHub(CancellationToken ct)
    {
        (string usuarioId, Guid dispositivoId) = Identidad();
        TicketHubMovil? ticket = await _sesion.EmitirTicketHubAsync(usuarioId, dispositivoId, ct);
        return ticket is null ? Unauthorized(new { error = "No autorizado" }) : Ok(ticket);
    }

    /// <summary>Cierra la sesion del dispositivo que hace la peticion: lo revoca en el servidor.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204.</returns>
    [HttpPost("cerrar-sesion")]
    [Authorize(AuthenticationSchemes = EsquemaBearer)]
    public async Task<IActionResult> CerrarSesion(CancellationToken ct)
    {
        (string usuarioId, Guid dispositivoId) = Identidad();
        await _dispositivos.RevocarAsync(usuarioId, dispositivoId, ct);
        return NoContent();
    }

    /// <summary>Lista los dispositivos del usuario del token.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivos sin datos secretos.</returns>
    [HttpGet("dispositivos")]
    [Authorize(AuthenticationSchemes = EsquemaBearer)]
    public async Task<ActionResult<IReadOnlyList<DispositivoMovilDto>>> Listar(CancellationToken ct)
    {
        (string usuarioId, Guid actual) = Identidad();
        IReadOnlyList<DispositivoMovil> lista = await _dispositivos.ListarAsync(usuarioId, ct);
        return Ok(lista.Select(d => Convertir(d, actual)).ToList());
    }

    /// <summary>Revoca un dispositivo del usuario del token.</summary>
    /// <param name="id">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204, 403 si es de otro usuario o 404.</returns>
    [HttpDelete("dispositivos/{id:guid}")]
    [Authorize(AuthenticationSchemes = EsquemaBearer)]
    public async Task<IActionResult> Revocar(Guid id, CancellationToken ct)
    {
        (string usuarioId, _) = Identidad();
        bool? resultado = await _dispositivos.RevocarAsync(usuarioId, id, ct);
        return resultado switch
        {
            true => NoContent(),
            null => StatusCode(StatusCodes.Status403Forbidden, new { error = "No autorizado" }),
            _ => NotFound(new { error = "Dispositivo no encontrado" })
        };
    }

    /// <summary>Cierra la sesion en todos los dispositivos del usuario.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de dispositivos revocados.</returns>
    [HttpPost("dispositivos/revocar-todos")]
    [Authorize(AuthenticationSchemes = EsquemaBearer)]
    public async Task<IActionResult> RevocarTodos(CancellationToken ct)
    {
        (string usuarioId, _) = Identidad();
        IReadOnlyList<Guid> revocados = await _dispositivos.RevocarTodosAsync(usuarioId, ct);
        return Ok(new { revocados = revocados.Count });
    }

    /// <summary>Registra o da de baja el identificador push del dispositivo (se guarda cifrado).</summary>
    /// <param name="solicitud">Identificador del proveedor; vacio o ausente para dar de baja.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpPut("push")]
    [Authorize(AuthenticationSchemes = EsquemaBearer)]
    public async Task<IActionResult> RegistrarPush([FromBody] SolicitudRegistroPush solicitud, CancellationToken ct)
    {
        (string usuarioId, Guid dispositivoId) = Identidad();
        string? token = solicitud?.TokenPush;
        if (token is not null && token.Length > 4096)
        {
            return BadRequest(new { error = "TokenPush: demasiado largo" });
        }

        bool existe = await _dispositivos.RegistrarPushAsync(usuarioId, dispositivoId, token, ct);
        return existe ? NoContent() : NotFound(new { error = "Dispositivo no encontrado" });
    }

    private IActionResult Traducir(ResultadoSesionMovil resultado)
    {
        switch (resultado.Estado)
        {
            case EstadoSesionMovil.Correcto:
                return Ok(resultado.Respuesta);
            case EstadoSesionMovil.Invalido:
                return BadRequest(new { error = "Datos no validos" });
            case EstadoSesionMovil.Bloqueado:
                Response.Headers.RetryAfter = resultado.EsperaSegundos.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return StatusCode(StatusCodes.Status429TooManyRequests, new { error = "Demasiados intentos", esperaSegundos = resultado.EsperaSegundos });
            case EstadoSesionMovil.VersionAntigua:
                return StatusCode(StatusCodes.Status426UpgradeRequired, new { error = "Actualiza la app", version = resultado.VersionMinima });
            default:
                // Sin distinguir la causa (usuario, contrasena, credencial revocada o caducada).
                return Unauthorized(new { error = "No autorizado" });
        }
    }

    private (string UsuarioId, Guid DispositivoId) Identidad()
    {
        string usuarioId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;
        Guid dispositivoId = ClaimsMovil.ObtenerDispositivo(User) ?? Guid.Empty;
        return (usuarioId, dispositivoId);
    }

    /// <summary>Convierte la entidad en el DTO sin datos secretos.</summary>
    /// <param name="d">Entidad.</param>
    /// <param name="actual">Dispositivo que consulta.</param>
    /// <returns>DTO.</returns>
    public static DispositivoMovilDto Convertir(DispositivoMovil d, Guid actual) => new(
        d.Id, d.Nombre, d.Plataforma, d.CreadoEn, d.UltimoUso, d.RevocadoEn is not null, !d.PrimerUsoAvisado, d.Id == actual);
}
