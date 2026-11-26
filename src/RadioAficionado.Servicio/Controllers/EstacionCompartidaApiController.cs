using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Servicio.EstacionCompartida;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Seguridad;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo del corte local.</summary>
/// <param name="Activo">True para cortar, false para levantar el corte local.</param>
public sealed record CorteLocalDto(bool Activo);

/// <summary>
/// API local de la estacion compartida en el PC de casa: aprobacion de miembros (la UNICA via de aprobacion en modo estricto), lista local de
/// bloqueo, corte general, presencia del propietario y toma de la radio. Todo funciona sin internet.
/// </summary>
/// <remarks>
/// Contrato de errores: 403 sin cabecera del panel, fuera del equipo o sin token de sesion local; 404 persona no encontrada en la politica;
/// 400 parametro invalido. Las acciones que cambian privilegios o cortan exigen el token de sesion local con el permiso <c>control</c>.
/// </remarks>
[Route("api/estacion-compartida")]
[ApiController]
[RequierePanelRig]
public sealed class EstacionCompartidaApiController : ControllerBase
{
    private readonly PoliticaEstacionLocal _politica;
    private readonly ArbitroTurnosEstacion _arbitro;
    private readonly GuardiaTerceros _guardia;
    private readonly IAuditoriaRemota _auditoria;
    private readonly PropietarioEstacion _propietario;

    /// <summary>Crea el controlador.</summary>
    /// <param name="politica">Politica local firmada.</param>
    /// <param name="arbitro">Arbitro de turnos.</param>
    /// <param name="guardia">Guardia de terceros.</param>
    /// <param name="auditoria">Auditoria.</param>
    /// <param name="propietario">Propietario de la estacion.</param>
    public EstacionCompartidaApiController(PoliticaEstacionLocal politica, ArbitroTurnosEstacion arbitro, GuardiaTerceros guardia, IAuditoriaRemota auditoria, PropietarioEstacion propietario)
    {
        _politica = politica ?? throw new ArgumentNullException(nameof(politica));
        _arbitro = arbitro ?? throw new ArgumentNullException(nameof(arbitro));
        _guardia = guardia ?? throw new ArgumentNullException(nameof(guardia));
        _auditoria = auditoria ?? throw new ArgumentNullException(nameof(auditoria));
        _propietario = propietario ?? throw new ArgumentNullException(nameof(propietario));
    }

    /// <summary>Estado de la estacion compartida para el panel local.</summary>
    /// <returns>Estado.</returns>
    [HttpGet("estado")]
    public IActionResult Estado()
    {
        PoliticaEstacionDto? p = _politica.Politica;
        EstadoTurno turno = _arbitro.Estado;
        DateTimeOffset ahora = DateTimeOffset.UtcNow;
        return Ok(new
        {
            habilitada = _politica.Habilitada,
            estricto = _politica.ModoEstricto,
            corte = _politica.CorteActivo,
            corteLocal = _politica.CorteLocalActivo,
            firmaInvalida = _politica.FirmaInvalidaAlArrancar,
            propietarioPresente = _politica.PropietarioPresente(ahora),
            pendientes = _politica.Pendientes(),
            bloqueados = _politica.Bloqueados,
            miembros = p?.Miembros.Select(m => new { m.UsuarioId, m.Indicativo, m.Rol, m.Estado, conectado = _guardia.Conectados().Contains(m.UsuarioId) }) ?? [],
            turno = new { turno.Titular, turno.Cola, turno.Suspendido, turno.TurnoCaducaEn }
        });
    }

    /// <summary>Aprueba a un miembro (modo estricto: solo se puede hacer aqui). Congela los permisos y el nivel que la web declara ahora.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("aprobar/{usuarioId}")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public IActionResult Aprobar(string usuarioId)
    {
        if (!UsuarioValido(usuarioId))
        {
            return BadRequest(new { mensaje = "Persona no valida.", codigoMensaje = "peticion_invalida" });
        }

        bool ok = _politica.AprobarLocal(usuarioId);
        _auditoria.Registrar("local", "AprobarMiembro", ok ? "ok" : "rechazado", ok ? 200 : 404, string.Empty);
        return ok ? Ok(new { ok = true }) : NotFound(new { mensaje = "No encontrado.", codigoMensaje = "no_encontrado" });
    }

    /// <summary>Retira la aprobacion local de un miembro (vuelve a solo escuchar) y le quita el turno.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("retirar/{usuarioId}")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public async Task<IActionResult> Retirar(string usuarioId)
    {
        if (!UsuarioValido(usuarioId))
        {
            return BadRequest(new { mensaje = "Persona no valida.", codigoMensaje = "peticion_invalida" });
        }

        bool ok = _politica.RetirarAprobacion(usuarioId);
        await _guardia.ExpulsarAsync(usuarioId, HttpContext.RequestAborted).ConfigureAwait(false);
        _auditoria.Registrar("local", "RetirarAprobacion", "ok", 200, string.Empty);
        return Ok(new { ok });
    }

    /// <summary>Bloquea a una persona en local (la lista local siempre gana a la web) y la expulsa.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("bloquear/{usuarioId}")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public async Task<IActionResult> Bloquear(string usuarioId)
    {
        if (!UsuarioValido(usuarioId))
        {
            return BadRequest(new { mensaje = "Persona no valida.", codigoMensaje = "peticion_invalida" });
        }

        _politica.Bloquear(usuarioId);
        await _guardia.ExpulsarAsync(usuarioId, HttpContext.RequestAborted).ConfigureAwait(false);
        _auditoria.Registrar("local", "BloquearMiembro", "ok", 200, string.Empty);
        return Ok(new { ok = true });
    }

    /// <summary>Quita el bloqueo local de una persona.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("desbloquear/{usuarioId}")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public IActionResult Desbloquear(string usuarioId)
    {
        if (!UsuarioValido(usuarioId))
        {
            return BadRequest(new { mensaje = "Persona no valida.", codigoMensaje = "peticion_invalida" });
        }

        _politica.Desbloquear(usuarioId);
        _auditoria.Registrar("local", "DesbloquearMiembro", "ok", 200, string.Empty);
        return Ok(new { ok = true });
    }

    /// <summary>Corte general local: libera el PTT y expulsa a todos los terceros en menos de 2 s, sin internet. Se sincroniza con la web al recuperar la conexion.</summary>
    /// <param name="cuerpo">Cuerpo con el estado deseado.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("corte")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public async Task<IActionResult> Corte([FromBody] CorteLocalDto cuerpo)
    {
        if (cuerpo is null)
        {
            return BadRequest(new { mensaje = "Cuerpo no valido.", codigoMensaje = "peticion_invalida" });
        }

        _politica.EstablecerCorteLocal(cuerpo.Activo);
        if (cuerpo.Activo)
        {
            await _guardia.CortarTodoAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        }

        _auditoria.Registrar("local", cuerpo.Activo ? "CorteGeneral" : "LevantarCorte", "ok", 200, string.Empty);
        return Ok(new { corte = _politica.CorteActivo });
    }

    /// <summary>Senal de presencia del propietario (el panel local la envia cada pocos segundos mientras esta abierto).</summary>
    /// <returns>Resultado.</returns>
    [HttpPost("presencia")]
    public IActionResult Presencia()
    {
        _politica.RegistrarPresencia();
        return Ok(new { ok = true });
    }

    /// <summary>El propietario toma la radio: el titular del turno lo pierde y recibe el aviso.</summary>
    /// <returns>Resultado.</returns>
    [HttpPost("tomar-radio")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public async Task<IActionResult> TomarRadio()
    {
        RespuestaTurno r = await _arbitro.PropietarioTomaLaRadioAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        _auditoria.Registrar("local", "TomarRadio", r.CodigoHttp == 200 ? "ok" : "rechazado", r.CodigoHttp, r.Motivo);
        return StatusCode(r.CodigoHttp, new { resultado = r.Resultado.ToString(), motivo = r.Motivo });
    }

    /// <summary>El propietario devuelve la radio: pasa al siguiente de la cola.</summary>
    /// <returns>Resultado.</returns>
    [HttpPost("devolver-radio")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public async Task<IActionResult> DevolverRadio()
    {
        string? propietario = _propietario.UsuarioId;
        if (string.IsNullOrWhiteSpace(propietario))
        {
            return NotFound(new { mensaje = "Propietario desconocido.", codigoMensaje = "no_encontrado" });
        }

        RespuestaTurno r = await _arbitro.LiberarAsync(propietario, HttpContext.RequestAborted).ConfigureAwait(false);
        return Ok(new { titular = r.Titular });
    }

    private static bool UsuarioValido(string usuarioId) => !string.IsNullOrWhiteSpace(usuarioId) && usuarioId.Length <= 64 && usuarioId.All(c => !char.IsControl(c));
}
