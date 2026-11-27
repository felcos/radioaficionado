using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Api.Dtos;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Servicios.Mensajeria;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// API de la estacion compartida para la app movil (<c>api/movil/estacion/...</c>). Solo acepta el token Bearer del dispositivo (nunca
/// cookie, de modo que no hay CSRF) y reutiliza el servicio de aplicacion de la estacion compartida: la web identifica y comprueba el rol y
/// los permisos; la estacion de casa decide el turno.
/// </summary>
/// <remarks>
/// Contrato de errores (cuerpo <c>{ codigo }</c>, igual que la web): 400 parametro invalido, 401 sin sesion, 403 sin permiso, 404 no
/// encontrado (sin revelar si la estacion existe), 409 conflicto, 410 invitacion caducada, agotada o revocada, 429 demasiados intentos,
/// 503 estacion no disponible.
/// </remarks>
[ApiController]
[Route("api/movil/estacion")]
[Authorize(AuthenticationSchemes = ManejadoresMovil.EsquemaBearer)]
public sealed partial class EstacionMovilController : ControllerBase
{
    /// <summary>Intentos de union por persona dentro de la ventana (frena la adivinacion de codigos de invitacion).</summary>
    public const int MaximoUnionesPorVentana = 10;

    /// <summary>Ventana del limite de uniones.</summary>
    public static readonly TimeSpan VentanaUniones = TimeSpan.FromMinutes(10);

    private const int LongitudMaximaPropietario = 64;

    private readonly ServicioEstacionCompartida _servicio;
    private readonly IRepositorioEstacionCompartida _repositorio;
    private readonly IProveedorDatosUsuarioEstacion _usuarios;
    private readonly EmisorOrdenesEstacionMovil _emisor;
    private readonly CacheEstadoEstacion _cache;
    private readonly ILimitadorEnviosCorreo _limitador;
    private readonly TimeProvider _reloj;

    [GeneratedRegex("^[A-Za-z0-9_-]{8,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronCodigo();

    /// <summary>Crea el controlador.</summary>
    /// <param name="servicio">Servicio de la estacion compartida.</param>
    /// <param name="repositorio">Repositorio de la estacion compartida.</param>
    /// <param name="usuarios">Datos de usuario (indicativos).</param>
    /// <param name="emisor">Emisor de ordenes a la estacion de casa.</param>
    /// <param name="cache">Ultimo estado de turno de cada estacion.</param>
    /// <param name="limitador">Limitador en memoria (uniones por persona).</param>
    /// <param name="reloj">Reloj.</param>
    public EstacionMovilController(
        ServicioEstacionCompartida servicio,
        IRepositorioEstacionCompartida repositorio,
        IProveedorDatosUsuarioEstacion usuarios,
        EmisorOrdenesEstacionMovil emisor,
        CacheEstadoEstacion cache,
        ILimitadorEnviosCorreo limitador,
        TimeProvider reloj)
    {
        _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _emisor = emisor ?? throw new ArgumentNullException(nameof(emisor));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _limitador = limitador ?? throw new ArgumentNullException(nameof(limitador));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    private string UsuarioId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;

    /// <summary>Estaciones a las que pertenece la cuenta, con rol, estado, permisos efectivos y aviso legal.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Lista (vacia si no es miembro de ninguna).</returns>
    [HttpGet("mis")]
    public async Task<ActionResult<IReadOnlyList<EstacionMiembroMovilDto>>> Mis(CancellationToken ct)
    {
        IReadOnlyList<AutorizacionEstacion> lista = await _servicio.EstacionesDelMiembroAsync(UsuarioId, ct);
        List<EstacionMiembroMovilDto> resultado = new();
        foreach (AutorizacionEstacion a in lista)
        {
            DatosUsuarioEstacion? propietario = await _usuarios.ObtenerAsync(a.PropietarioId, ct);
            MiembroEstacion? miembro = await _repositorio.ObtenerMiembroAsync(a.EstacionId, UsuarioId, ct);
            bool avisoVigente = string.Equals(miembro?.TextoLegalVersion, AvisosLegales.VersionActual, StringComparison.Ordinal);
            resultado.Add(new EstacionMiembroMovilDto(
                a.PropietarioId,
                propietario?.Indicativo ?? string.Empty,
                a.Rol.ToString(),
                a.Estado.ToString(),
                a.Permisos.Select(p => p.ToString()).OrderBy(p => p, StringComparer.Ordinal).ToList(),
                avisoVigente,
                a.EstacionDisponible && _emisor.EstaConectada(a.PropietarioId)));
        }

        return Ok(resultado);
    }

    /// <summary>Se une a una estacion con una invitacion, aceptando el aviso legal vigente y las reglas de la casa.</summary>
    /// <param name="solicitud">Codigo y aceptaciones.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estacion, rol y estado, o el error del contrato.</returns>
    [HttpPost("unirse")]
    public async Task<IActionResult> Unirse([FromBody] SolicitudUnirseEstacionMovil? solicitud, CancellationToken ct)
    {
        string codigo = solicitud?.Codigo?.Trim() ?? string.Empty;
        if (solicitud is null || !PatronCodigo().IsMatch(codigo))
        {
            return Error(StatusCodes.Status400BadRequest, "invitacion_invalida");
        }

        if (!_limitador.Permitir("movil-unirse:" + UsuarioId, MaximoUnionesPorVentana, VentanaUniones))
        {
            Response.Headers.RetryAfter = ((int)VentanaUniones.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests, new ErrorApiMovil("demasiados_intentos"));
        }

        NivelLicencia? nivel = Enum.TryParse(solicitud.Nivel, out NivelLicencia n) && Enum.IsDefined(n) ? n : null;
        string? pais = string.IsNullOrWhiteSpace(solicitud.Pais) ? null : solicitud.Pais.Trim();
        // La aceptacion del aviso legal es de la version vigente: la app solo envia el booleano y la web fija la version mostrada.
        string version = solicitud.AceptaAvisoLegal ? AvisosLegales.VersionActual : string.Empty;
        ResultadoEstacion<MiembroEstacion> r = await _servicio.AceptarInvitacionAsync(
            UsuarioId, codigo, new DeclaracionMiembro(pais, nivel, null, solicitud.AceptaAvisoLegal, solicitud.AceptaReglas, version), ct);
        if (!r.Exito || r.Valor is null)
        {
            return Error(EstadoHttpValido(r.CodigoHttp), r.Codigo);
        }

        EstacionCompartida? estacion = await _repositorio.ObtenerAsync(r.Valor.EstacionId, ct);
        return Ok(new ResultadoUnirseEstacionMovil(estacion?.PropietarioId ?? string.Empty, r.Valor.Rol.ToString(), r.Valor.Estado.ToString()));
    }

    /// <summary>Estado del turno y de la estacion (ultimo estado comunicado por la estacion de casa; pide uno fresco si es antiguo).</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado o el error del contrato.</returns>
    [HttpGet("{propietarioId}/estado")]
    public async Task<IActionResult> Estado(string propietarioId, CancellationToken ct)
    {
        (AutorizacionEstacion? a, IActionResult? error) = await AutorizarAsync(propietarioId, PermisoEstacion.VerEstado, ct);
        if (a is null)
        {
            return error!;
        }

        if (!_emisor.EstaConectada(a.PropietarioId))
        {
            return Error(StatusCodes.Status503ServiceUnavailable, "estacion_no_disponible");
        }

        (EstadoEstacionDto Estado, DateTimeOffset Fecha, long Version)? actual = _cache.Obtener(a.PropietarioId);
        if (actual is { } c && _reloj.GetUtcNow() - c.Fecha < CacheEstadoEstacion.AntiguedadMaxima)
        {
            return Ok(c.Estado);
        }

        // L12 (revision 2026-11-27): como mucho una orden de estado por estacion cada pocos segundos; las demas consultas reciben lo ultimo conocido.
        if (!_cache.ReservarPeticionFresca(a.PropietarioId))
        {
            return Ok(actual?.Estado ?? EstadoVacio());
        }

        long previa = actual?.Version ?? 0;
        if (!await _emisor.EnviarAsync(a.PropietarioId, UsuarioId, a.EstacionId, DispositivoId(), TipoComandoRig.ObtenerEstadoEstacion, ct))
        {
            return Error(StatusCodes.Status503ServiceUnavailable, "estacion_no_disponible");
        }

        EstadoEstacionDto? fresco = await _cache.EsperarNuevoAsync(a.PropietarioId, previa, ct);
        return Ok(fresco ?? actual?.Estado ?? EstadoVacio());
    }

    /// <summary>Pide el turno de transmision (la estacion de casa decide y comunica el resultado).</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado tras la peticion o el error del contrato.</returns>
    [HttpPost("{propietarioId}/turno/pedir")]
    public Task<IActionResult> PedirTurno(string propietarioId, CancellationToken ct) => OrdenDeTurnoAsync(propietarioId, TipoComandoRig.PedirTurno, true, ct);

    /// <summary>Libera el turno o sale de la cola.</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado tras la peticion o el error del contrato.</returns>
    [HttpPost("{propietarioId}/turno/liberar")]
    public Task<IActionResult> LiberarTurno(string propietarioId, CancellationToken ct) => OrdenDeTurnoAsync(propietarioId, TipoComandoRig.LiberarTurno, false, ct);

    /// <summary>Acepta la version vigente del aviso legal (tras un cambio de version) sin necesidad de una invitacion nueva.</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o el error del contrato.</returns>
    [HttpPost("{propietarioId}/aviso-legal")]
    public async Task<IActionResult> AceptarAvisoLegal(string propietarioId, CancellationToken ct)
    {
        AutorizacionEstacion? a = await ObtenerAutorizacionAsync(propietarioId, ct);
        if (a is null)
        {
            return Error(StatusCodes.Status404NotFound, "no_encontrado");
        }

        ResultadoEstacion r = await _servicio.AceptarAvisoLegalAsync(UsuarioId, a.EstacionId, AvisosLegales.VersionActual, ct);
        return r.Exito ? NoContent() : Error(EstadoHttpValido(r.CodigoHttp), r.Codigo);
    }

    private async Task<IActionResult> OrdenDeTurnoAsync(string propietarioId, TipoComandoRig tipo, bool exigeAvisoLegal, CancellationToken ct)
    {
        PermisoEstacion permiso = MatrizPermisos.PermisoNecesario(MatrizPermisos.Clasificar(tipo)) ?? PermisoEstacion.Transmitir;
        (AutorizacionEstacion? a, IActionResult? error) = await AutorizarAsync(propietarioId, permiso, ct);
        if (a is null)
        {
            return error!;
        }

        if (exigeAvisoLegal)
        {
            MiembroEstacion? miembro = await _repositorio.ObtenerMiembroAsync(a.EstacionId, UsuarioId, ct);
            if (!string.Equals(miembro?.TextoLegalVersion, AvisosLegales.VersionActual, StringComparison.Ordinal))
            {
                return Error(StatusCodes.Status403Forbidden, "aviso_legal_obligatorio");
            }
        }

        long previa = _cache.Obtener(a.PropietarioId)?.Version ?? 0;
        if (!await _emisor.EnviarAsync(a.PropietarioId, UsuarioId, a.EstacionId, DispositivoId(), tipo, ct))
        {
            return Error(StatusCodes.Status503ServiceUnavailable, "estacion_no_disponible");
        }

        EstadoEstacionDto? nuevo = await _cache.EsperarNuevoAsync(a.PropietarioId, previa, ct);
        return Ok(nuevo ?? _cache.Obtener(a.PropietarioId)?.Estado ?? EstadoVacio());
    }

    /// <summary>
    /// Comprueba membresia activa, que la estacion este compartida y disponible y el permiso necesario. Para no revelar si una estacion
    /// existe, quien no es miembro (o es el propietario) recibe el mismo 404 que si no existiera.
    /// </summary>
    private async Task<(AutorizacionEstacion? Autorizacion, IActionResult? Error)> AutorizarAsync(string propietarioId, PermisoEstacion permiso, CancellationToken ct)
    {
        AutorizacionEstacion? a = await ObtenerAutorizacionAsync(propietarioId, ct);
        if (a is null)
        {
            return (null, Error(StatusCodes.Status404NotFound, "no_encontrado"));
        }

        if (!a.EstacionDisponible)
        {
            return (null, Error(StatusCodes.Status503ServiceUnavailable, "estacion_no_disponible"));
        }

        if (!a.Permisos.Contains(permiso))
        {
            return (null, Error(StatusCodes.Status403Forbidden, "no_autorizado"));
        }

        return (a, null);
    }

    private async Task<AutorizacionEstacion?> ObtenerAutorizacionAsync(string propietarioId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(propietarioId) || propietarioId.Length > LongitudMaximaPropietario || string.IsNullOrWhiteSpace(UsuarioId))
        {
            return null;
        }

        AutorizacionEstacion? a = await _servicio.AutorizarAsync(propietarioId, UsuarioId, ct);
        return a is null || a.EsPropietario ? null : a;
    }

    private Guid DispositivoId() => ClaimsMovil.ObtenerDispositivo(User) ?? Guid.Empty;

    private static int EstadoHttpValido(int estado) => estado is >= 400 and < 600 ? estado : StatusCodes.Status400BadRequest;

    private static EstadoEstacionDto EstadoVacio() => new(null, [], false, null, false, false, false, []);

    private ObjectResult Error(int estado, string codigo) => StatusCode(estado, new ErrorApiMovil(codigo));
}
