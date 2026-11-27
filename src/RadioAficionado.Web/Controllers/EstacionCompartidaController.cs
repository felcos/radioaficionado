using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.EstacionCompartida;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Idiomas;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Estacion remota compartida: el propietario invita, aprueba (en modo estricto la aprobacion se hace en el PC de casa), fija limites,
/// cuotas y reservas, corta el acceso y consulta el registro; las personas invitadas se unen, ven sus estaciones y su actividad.
/// </summary>
/// <remarks>
/// Contrato de errores: 400 parametro invalido, 401/403 sin sesion o sin permiso, 404 no encontrado (sin revelar si la estacion existe),
/// 409 conflicto, 410 invitacion caducada, agotada o revocada, 503 estacion no disponible. Antiforgery en todos los POST y
/// <c>[Authorize]</c> en todo.
/// </remarks>
[Authorize]
[AutoValidateAntiforgeryToken]
public sealed class EstacionCompartidaController : Controller
{
    private readonly ServicioEstacionCompartida _servicio;
    private readonly ServicioReservas _reservas;
    private readonly ServicioRegistroActividad _registro;
    private readonly IRepositorioEstacionCompartida _repositorio;
    private readonly IProveedorDatosUsuarioEstacion _usuarios;
    private readonly IRepositorioQso _repositorioQso;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el controlador.</summary>
    /// <param name="servicio">Servicio de la estacion.</param>
    /// <param name="reservas">Servicio de reservas.</param>
    /// <param name="registro">Servicio del registro de actividad.</param>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="usuarios">Datos de usuario.</param>
    /// <param name="repositorioQso">Contactos del libro (para la exportacion ADIF).</param>
    /// <param name="reloj">Reloj.</param>
    public EstacionCompartidaController(
        ServicioEstacionCompartida servicio,
        ServicioReservas reservas,
        ServicioRegistroActividad registro,
        IRepositorioEstacionCompartida repositorio,
        IProveedorDatosUsuarioEstacion usuarios,
        IRepositorioQso repositorioQso,
        TimeProvider reloj)
    {
        _servicio = servicio;
        _reservas = reservas;
        _registro = registro;
        _repositorio = repositorio;
        _usuarios = usuarios;
        _repositorioQso = repositorioQso;
        _reloj = reloj;
    }

    private string UsuarioId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? throw new InvalidOperationException("No se pudo obtener el usuario.");

    // ================================================================
    // Panel del propietario
    // ================================================================

    /// <summary>Panel de gestion del propietario.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista del panel.</returns>
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        string propietario = UsuarioId;
        EstacionCompartida estacion = await _servicio.ObtenerOCrearAsync(propietario, ct);
        IReadOnlyList<MiembroEstacion> miembros = await _repositorio.ListarMiembrosAsync(estacion.Id, ct);
        IReadOnlyList<PlantillaRol> plantillas = await _repositorio.ListarPlantillasAsync(estacion.Id, ct);
        List<FilaMiembroVm> filas = new();
        foreach (MiembroEstacion m in miembros)
        {
            (IReadOnlySet<PermisoEstacion> permisos, LimitesOperador limites) = ResolutorPermisos.Resolver(m, plantillas);
            DatosUsuarioEstacion? datosMiembro = await _usuarios.ObtenerAsync(m.UsuarioId, ct);
            filas.Add(new FilaMiembroVm(m, permisos.OrderBy(p => p).ToList(), limites, SinVerificar: datosMiembro?.IndicativoVerificado == false));
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        IReadOnlyList<EntradaRegistroEstacion> ultimas = await _registro.ConsultarAsync(estacion.Id, propietario, true, maximo: 100, ct: ct);
        Dictionary<string, string> indicativos = miembros.ToDictionary(m => m.UsuarioId, m => m.Indicativo);
        DatosUsuarioEstacion? datos = await _usuarios.ObtenerAsync(propietario, ct);
        indicativos[propietario] = datos?.Indicativo ?? propietario;
        PanelEstacionVm vm = new()
        {
            Estacion = estacion,
            Miembros = filas,
            Invitaciones = await _repositorio.ListarInvitacionesAsync(estacion.Id, ct),
            Plantillas = plantillas,
            Reservas = await _reservas.ListarAsync(propietario, propietario, ct),
            Registro = ultimas.Reverse().ToList(),
            Indicativos = indicativos,
            Integridad = await _registro.VerificarIntegridadAsync(estacion.Id, null, ct),
            EnlaceNuevo = TempData["EnlaceNuevo"]?.ToString(),
            CodigoNuevo = TempData["CodigoNuevo"]?.ToString(),
            QrSvgNuevo = TempData["QrNuevo"]?.ToString()
        };
        _ = ahora;
        return View(vm);
    }

    /// <summary>Activa el uso compartido (la primera vez exige aceptar el aviso legal).</summary>
    /// <param name="aceptaAvisoLegal">True si acepta el aviso legal.</param>
    /// <param name="versionAviso">Version del aviso que vio.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> Habilitar(bool aceptaAvisoLegal, string? versionAviso)
        => Responder(await _servicio.HabilitarAsync(UsuarioId, aceptaAvisoLegal, versionAviso ?? string.Empty));

    /// <summary>Desactiva el uso compartido.</summary>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> Deshabilitar() => Responder(await _servicio.DeshabilitarAsync(UsuarioId));

    /// <summary>Cambia el modo estricto (desactivarlo exige confirmar).</summary>
    /// <param name="estricto">Nuevo valor.</param>
    /// <param name="confirmado">Confirmacion de responsabilidades.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> ModoEstricto(bool estricto, bool confirmado)
        => Responder(await _servicio.EstablecerModoEstrictoAsync(UsuarioId, estricto, confirmado));

    /// <summary>Guarda los ajustes de la estacion.</summary>
    /// <param name="maxOyentes">Tope de oyentes de audio.</param>
    /// <param name="zonaHoraria">Zona horaria.</param>
    /// <param name="turnoMaximoSegundos">Turno maximo.</param>
    /// <param name="inactividadSegundos">Inactividad maxima.</param>
    /// <param name="umbralSwr">Umbral de SWR.</param>
    /// <param name="reglas">Reglas de la casa.</param>
    /// <param name="retencionDias">Retencion del registro.</param>
    /// <param name="permiteSinLicenciaComprobada">Permite transmitir sin licencia comprobada.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> Ajustes(int? maxOyentes, string? zonaHoraria, int? turnoMaximoSegundos, int? inactividadSegundos, double? umbralSwr, string? reglas, int? retencionDias, bool permiteSinLicenciaComprobada)
        => Responder(await _servicio.ActualizarAjustesAsync(UsuarioId, new AjustesEstacion(maxOyentes, string.IsNullOrWhiteSpace(zonaHoraria) ? null : zonaHoraria, turnoMaximoSegundos, inactividadSegundos, umbralSwr, reglas, retencionDias, permiteSinLicenciaComprobada)));

    /// <summary>Corta el acceso de todos los terceros o levanta el corte (boton siempre visible).</summary>
    /// <param name="activo">True para cortar.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> Corte(bool activo) => Responder(await _servicio.CorteGeneralAsync(UsuarioId, activo));

    // ================================================================
    // Invitaciones
    // ================================================================

    /// <summary>Crea una invitacion y muestra el enlace y el QR una sola vez.</summary>
    /// <param name="rol">Rol que se otorga.</param>
    /// <param name="plantillaId">Plantilla propia (rol personalizado).</param>
    /// <param name="limites">Limites.</param>
    /// <param name="mensaje">Mensaje de bienvenida y reglas.</param>
    /// <param name="caducidadHoras">Validez en horas (48 por defecto).</param>
    /// <param name="usos">Usos maximos.</param>
    /// <param name="etiqueta">Nombre de la persona o del uso.</param>
    /// <param name="emergencia">Plantilla rapida de emergencia.</param>
    /// <returns>Redireccion al panel con el codigo en TempData.</returns>
    [HttpPost]
    public async Task<IActionResult> CrearInvitacion(RolEstacion rol, Guid? plantillaId, [FromForm] LimitesFormulario limites, string? mensaje, int? caducidadHoras, int usos, string? etiqueta, bool emergencia)
    {
        TimeSpan? caducidad = caducidadHoras is { } h and > 0 ? TimeSpan.FromHours(Math.Min(h, 24 * 30)) : null;
        ResultadoEstacion<InvitacionCreada> r = await _servicio.CrearInvitacionAsync(
            UsuarioId,
            new SolicitudInvitacion(rol, plantillaId, limites?.ALimites(), mensaje ?? string.Empty, caducidad, usos <= 0 ? 1 : usos, etiqueta ?? string.Empty, emergencia));
        if (!r.Exito || r.Valor is null)
        {
            return Responder(ResultadoEstacion.Fallo(r.CodigoHttp, r.Codigo));
        }

        string enlace = Url.Action(nameof(Unirse), "EstacionCompartida", new { codigo = r.Valor.Codigo }, Request.Scheme) ?? string.Empty;
        TempData["EnlaceNuevo"] = enlace;
        TempData["CodigoNuevo"] = r.Valor.Codigo;
        TempData["QrNuevo"] = enlace.Length <= GeneradorQr.CapacidadMaximaBytes ? GeneradorQr.GenerarSvg(enlace, this.Texto("Codigo QR de la invitacion")) : string.Empty;
        TempData["Exito"] = this.Texto("Invitacion creada. Copia el enlace ahora: no se puede volver a ver.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Revoca una invitacion.</summary>
    /// <param name="id">Invitacion.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> RevocarInvitacion(Guid id) => Responder(await _servicio.RevocarInvitacionAsync(UsuarioId, id));

    // ================================================================
    // Miembros
    // ================================================================

    /// <summary>Intenta aprobar a un miembro desde la web: en modo estricto se rechaza (la aprobacion es solo local).</summary>
    /// <param name="id">Miembro.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> Aprobar(Guid id) => Responder(await _servicio.AprobarMiembroAsync(UsuarioId, id, origenLocal: false));

    /// <summary>Suspende a un miembro.</summary>
    /// <param name="id">Miembro.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> Suspender(Guid id) => Responder(await _servicio.SuspenderAsync(UsuarioId, id));

    /// <summary>Reanuda a un miembro suspendido.</summary>
    /// <param name="id">Miembro.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> Reanudar(Guid id) => Responder(await _servicio.ReanudarAsync(UsuarioId, id));

    /// <summary>Revoca a un miembro.</summary>
    /// <param name="id">Miembro.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> Revocar(Guid id) => Responder(await _servicio.RevocarMiembroAsync(UsuarioId, id));

    /// <summary>Cambia el rol y los limites de un miembro.</summary>
    /// <param name="id">Miembro.</param>
    /// <param name="rol">Rol nuevo.</param>
    /// <param name="plantillaId">Plantilla.</param>
    /// <param name="limites">Limites nuevos.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> CambiarRol(Guid id, RolEstacion rol, Guid? plantillaId, [FromForm] LimitesFormulario limites)
        => Responder(await _servicio.CambiarRolAsync(UsuarioId, id, rol, plantillaId, limites?.ALimites()));

    /// <summary>El propietario confirma haber comprobado la licencia de un miembro.</summary>
    /// <param name="id">Miembro.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> ConfirmarLicencia(Guid id) => Responder(await _servicio.ConfirmarLicenciaAsync(UsuarioId, id));

    /// <summary>Crea una plantilla de rol propia.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <param name="permisos">Permisos (nombres).</param>
    /// <param name="limites">Limites.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> CrearPlantilla(string nombre, string[]? permisos, [FromForm] LimitesFormulario limites)
    {
        List<PermisoEstacion> lista = (permisos ?? []).Select(p => Enum.TryParse(p, out PermisoEstacion v) && Enum.IsDefined(v) ? (PermisoEstacion?)v : null).Where(v => v is not null).Select(v => v!.Value).ToList();
        ResultadoEstacion<PlantillaRol> r = await _servicio.CrearPlantillaAsync(UsuarioId, nombre ?? string.Empty, lista, limites?.ALimites() ?? LimitesOperador.SinRestricciones);
        return Responder(r.Exito ? ResultadoEstacion.Ok : ResultadoEstacion.Fallo(r.CodigoHttp, r.Codigo));
    }

    /// <summary>Edita una plantilla: el cambio se aplica a las siguientes ordenes de quien la usa.</summary>
    /// <param name="id">Plantilla.</param>
    /// <param name="permisos">Permisos (nombres).</param>
    /// <param name="limites">Limites.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> EditarPlantilla(Guid id, string[]? permisos, [FromForm] LimitesFormulario limites)
    {
        List<PermisoEstacion> lista = (permisos ?? []).Select(p => Enum.TryParse(p, out PermisoEstacion v) && Enum.IsDefined(v) ? (PermisoEstacion?)v : null).Where(v => v is not null).Select(v => v!.Value).ToList();
        return Responder(await _servicio.EditarPlantillaAsync(UsuarioId, id, lista, limites?.ALimites() ?? LimitesOperador.SinRestricciones));
    }

    // ================================================================
    // Unirse (la persona invitada)
    // ================================================================

    /// <summary>Muestra lo que vera la persona antes de aceptar (propietario, rol, mensaje, reglas y aviso legal) sin gastar la invitacion.</summary>
    /// <param name="codigo">Codigo de la invitacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista de union o error.</returns>
    [HttpGet]
    public async Task<IActionResult> Unirse(string? codigo, CancellationToken ct)
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        ResultadoEstacion<VistaPreviaInvitacion> r = await _servicio.VerInvitacionAsync(codigo ?? string.Empty, ct);
        if (!r.Exito || r.Valor is null)
        {
            TempData["Error"] = MensajeDe(r.Codigo);
            return StatusCode(r.CodigoHttp, View("UnirseError"));
        }

        return View(new UnirseVm { Codigo = codigo ?? string.Empty, Vista = r.Valor });
    }

    /// <summary>Acepta la invitacion con la declaracion de pais, licencia y aceptaciones.</summary>
    /// <param name="codigo">Codigo.</param>
    /// <param name="pais">Pais (ISO 3166-1 alfa-2).</param>
    /// <param name="nivel">Nivel de licencia declarado (vacio = sin licencia).</param>
    /// <param name="licenciaCaducaEn">Caducidad de la licencia declarada.</param>
    /// <param name="aceptaAvisoLegal">Acepta el aviso legal.</param>
    /// <param name="aceptaReglas">Acepta las reglas de la casa.</param>
    /// <param name="versionAviso">Version del aviso legal que vio.</param>
    /// <returns>Redireccion a "mis estaciones" o error.</returns>
    [HttpPost]
    public async Task<IActionResult> Unirse(string codigo, string? pais, string? nivel, DateOnly? licenciaCaducaEn, bool aceptaAvisoLegal, bool aceptaReglas, string? versionAviso)
    {
        NivelLicencia? nivelDeclarado = Enum.TryParse(nivel, out NivelLicencia n) && Enum.IsDefined(n) ? n : null;
        ResultadoEstacion<MiembroEstacion> r = await _servicio.AceptarInvitacionAsync(UsuarioId, codigo ?? string.Empty, new DeclaracionMiembro(pais, nivelDeclarado, licenciaCaducaEn, aceptaAvisoLegal, aceptaReglas, versionAviso ?? string.Empty));
        if (!r.Exito)
        {
            TempData["Error"] = MensajeDe(r.Codigo);
            return RedirectToAction(nameof(Unirse), new { codigo });
        }

        TempData["Exito"] = r.Valor?.Estado == EstadoMiembro.Pendiente
            ? this.Texto("Te has unido. El propietario debe aprobarte en el PC de casa antes de que puedas transmitir.")
            : this.Texto("Te has unido a la estacion.");
        return RedirectToAction(nameof(Mis));
    }

    /// <summary>Estaciones en las que la persona es miembro.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista con la lista.</returns>
    [HttpGet]
    public async Task<IActionResult> Mis(CancellationToken ct)
    {
        IReadOnlyList<AutorizacionEstacion> lista = await _servicio.EstacionesDelMiembroAsync(UsuarioId, ct);
        List<FilaMisEstacionesVm> filas = new();
        foreach (AutorizacionEstacion a in lista)
        {
            DatosUsuarioEstacion? p = await _usuarios.ObtenerAsync(a.PropietarioId, ct);
            filas.Add(new FilaMisEstacionesVm(a, p?.Indicativo ?? string.Empty));
        }

        return View(filas);
    }

    /// <summary>Acepta de nuevo el aviso legal tras un cambio de version.</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="version">Version que acepta.</param>
    /// <returns>Redireccion al panel del invitado.</returns>
    [HttpPost]
    public async Task<IActionResult> AceptarAvisoLegal(string propietarioId, string version)
    {
        AutorizacionEstacion? a = await _servicio.AutorizarAsync(propietarioId, UsuarioId);
        if (a is null)
        {
            return NotFound();
        }

        ResultadoEstacion r = await _servicio.AceptarAvisoLegalAsync(UsuarioId, a.EstacionId, version ?? string.Empty);
        TempData[r.Exito ? "Exito" : "Error"] = MensajeDe(r.Codigo);
        return RedirectToAction(nameof(Operar), new { propietarioId });
    }

    /// <summary>Panel del invitado para ver y operar una estacion.</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista del panel o 404 generico.</returns>
    [HttpGet]
    public async Task<IActionResult> Operar(string propietarioId, CancellationToken ct)
    {
        AutorizacionEstacion? a = await _servicio.AutorizarAsync(propietarioId ?? string.Empty, UsuarioId, ct);
        if (a is null || a.EsPropietario)
        {
            return NotFound();
        }

        EstacionCompartida? estacion = await _repositorio.ObtenerAsync(a.EstacionId, ct);
        DatosUsuarioEstacion? p = await _usuarios.ObtenerAsync(a.PropietarioId, ct);
        return View(new OperarVm
        {
            PropietarioId = a.PropietarioId,
            IndicativoPropietario = p?.Indicativo ?? string.Empty,
            Autorizacion = a,
            Reglas = estacion?.ReglasDeLaCasa ?? string.Empty,
            Reservas = await _reservas.ListarAsync(a.PropietarioId, UsuarioId, ct)
        });
    }

    // ================================================================
    // Reservas
    // ================================================================

    /// <summary>Reserva una franja.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="inicio">Inicio (UTC).</param>
    /// <param name="minutos">Duracion en minutos.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> Reservar(string propietarioId, DateTimeOffset inicio, int minutos)
    {
        ResultadoEstacion<ReservaEstacion> r = await _reservas.ReservarAsync(propietarioId ?? string.Empty, UsuarioId, inicio, inicio.AddMinutes(Math.Clamp(minutos, 1, 240)));
        TempData[r.Exito ? "Exito" : "Error"] = r.Exito ? this.Texto("Reserva confirmada.") : MensajeDe(r.Codigo);
        return string.Equals(propietarioId, UsuarioId, StringComparison.Ordinal) ? RedirectToAction(nameof(Index)) : RedirectToAction(nameof(Operar), new { propietarioId });
    }

    /// <summary>Cancela una reserva.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="id">Reserva.</param>
    /// <returns>Redireccion al panel.</returns>
    [HttpPost]
    public async Task<IActionResult> CancelarReserva(string propietarioId, Guid id)
    {
        ResultadoEstacion r = await _reservas.CancelarAsync(propietarioId ?? string.Empty, UsuarioId, id);
        TempData[r.Exito ? "Exito" : "Error"] = r.Exito ? this.Texto("Reserva cancelada.") : MensajeDe(r.Codigo);
        return string.Equals(propietarioId, UsuarioId, StringComparison.Ordinal) ? RedirectToAction(nameof(Index)) : RedirectToAction(nameof(Operar), new { propietarioId });
    }

    // ================================================================
    // Registro, exportacion y estadisticas
    // ================================================================

    /// <summary>Registro de actividad: el propietario ve a todos (y filtra por persona), una persona solo ve el suyo.</summary>
    /// <param name="propietarioId">Propietario de la estacion (por defecto, la propia).</param>
    /// <param name="usuarioId">Filtro por persona (solo lo respeta el propietario).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista del registro.</returns>
    [HttpGet]
    public async Task<IActionResult> Registro(string? propietarioId, string? usuarioId, CancellationToken ct)
    {
        string propietario = string.IsNullOrWhiteSpace(propietarioId) ? UsuarioId : propietarioId;
        AutorizacionEstacion? a = await _servicio.AutorizarAsync(propietario, UsuarioId, ct);
        if (a is null)
        {
            return NotFound();
        }

        IReadOnlyList<EntradaRegistroEstacion> entradas = await _registro.ConsultarAsync(a.EstacionId, UsuarioId, a.EsPropietario, usuarioId, maximo: 500, ct: ct);
        IReadOnlyList<MiembroEstacion> miembros = await _repositorio.ListarMiembrosAsync(a.EstacionId, ct);
        Dictionary<string, string> indicativos = miembros.ToDictionary(m => m.UsuarioId, m => m.Indicativo);
        return View(new RegistroVm { PropietarioId = propietario, EsPropietario = a.EsPropietario, Entradas = entradas.Reverse().ToList(), Indicativos = indicativos, Filtro = a.EsPropietario ? usuarioId : null });
    }

    /// <summary>Exporta el registro a CSV (el propietario todo, una persona solo lo suyo).</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Archivo CSV.</returns>
    [HttpGet]
    public async Task<IActionResult> ExportarRegistro(string? propietarioId, CancellationToken ct)
    {
        string propietario = string.IsNullOrWhiteSpace(propietarioId) ? UsuarioId : propietarioId;
        AutorizacionEstacion? a = await _servicio.AutorizarAsync(propietario, UsuarioId, ct);
        if (a is null)
        {
            return NotFound();
        }

        IReadOnlyList<EntradaRegistroEstacion> entradas = await _registro.ConsultarAsync(a.EstacionId, UsuarioId, a.EsPropietario, null, maximo: 5000, ct: ct);
        return File(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(ServicioRegistroActividad.ExportarCsv(entradas))).ToArray(), "text/csv; charset=utf-8", "registro-estacion.csv");
    }

    /// <summary>Exporta el libro de estacion del propietario: CSV de turnos u ADIF con el operador de cada contacto en OPERATOR.</summary>
    /// <param name="formato">"csv" o "adif".</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Archivo.</returns>
    [HttpGet]
    public async Task<IActionResult> ExportarLibro(string formato, CancellationToken ct)
    {
        string propietario = UsuarioId;
        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietario, ct);
        if (estacion is null)
        {
            return NotFound();
        }

        IReadOnlyList<MiembroEstacion> miembros = await _repositorio.ListarMiembrosAsync(estacion.Id, ct);
        DatosUsuarioEstacion? datos = await _usuarios.ObtenerAsync(propietario, ct);
        string indicativoEstacion = datos?.Indicativo ?? propietario;
        Dictionary<string, string> indicativos = miembros.ToDictionary(m => m.UsuarioId, m => m.Indicativo);
        IReadOnlyList<EntradaRegistroEstacion> registro = await _repositorio.ListarRegistroAsync(estacion.Id, null, null, null, null, ct);
        IReadOnlyList<TurnoLibro> turnos = LibroEstacion.ReconstruirTurnos(registro, indicativos);
        IReadOnlyList<Qso> qsos = await QsosPropiosDeLaEstacionAsync(indicativoEstacion, ct);
        IReadOnlyList<ContactoAtribuido> contactos = LibroEstacion.AtribuirContactos(qsos, turnos, indicativoEstacion);
        if (string.Equals(formato, "adif", StringComparison.OrdinalIgnoreCase))
        {
            return File(Encoding.UTF8.GetBytes(LibroEstacion.ExportarAdif(contactos, indicativoEstacion)), "text/plain; charset=utf-8", "libro-estacion.adi");
        }

        return File(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(LibroEstacion.ExportarCsv(turnos, contactos))).ToArray(), "text/csv; charset=utf-8", "libro-estacion.csv");
    }

    /// <summary>Estadisticas de un miembro para el propietario: horas, bandas, modos, contactos y consumo del periodo.</summary>
    /// <param name="id">Miembro.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista de estadisticas.</returns>
    [HttpGet]
    public async Task<IActionResult> Estadisticas(Guid id, CancellationToken ct)
    {
        string propietario = UsuarioId;
        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietario, ct);
        MiembroEstacion? miembro = estacion is null ? null : await _repositorio.ObtenerMiembroPorIdAsync(estacion.Id, id, ct);
        if (estacion is null || miembro is null)
        {
            return NotFound();
        }

        IReadOnlyList<MiembroEstacion> miembros = await _repositorio.ListarMiembrosAsync(estacion.Id, ct);
        Dictionary<string, string> indicativos = miembros.ToDictionary(m => m.UsuarioId, m => m.Indicativo);
        IReadOnlyList<EntradaRegistroEstacion> registro = await _repositorio.ListarRegistroAsync(estacion.Id, null, null, null, null, ct);
        DatosUsuarioEstacion? datos = await _usuarios.ObtenerAsync(propietario, ct);
        string indicativoEstacion = datos?.Indicativo ?? propietario;
        IReadOnlyList<TurnoLibro> turnos = LibroEstacion.ReconstruirTurnos(registro, indicativos);
        IReadOnlyList<Qso> qsos = await QsosPropiosDeLaEstacionAsync(indicativoEstacion, ct);
        IReadOnlyList<ContactoAtribuido> contactos = LibroEstacion.AtribuirContactos(qsos, turnos, indicativoEstacion);
        EstadisticasMiembro datosMiembro = LibroEstacion.Estadisticas(miembro.UsuarioId, registro, contactos, _reloj.GetUtcNow());
        return View(new EstadisticasVm { Miembro = miembro, Datos = datosMiembro, Cuotas = [] });
    }

    // ================================================================
    // Privado
    // ================================================================

    /// <summary>
    /// Contactos hechos con el indicativo de la estacion como indicativo propio. L5 (revision 2026-11-27): el filtro por indicativo se hace en la base de datos
    /// (antes se cargaba toda la tabla de QSO en memoria en cada peticion).
    /// </summary>
    private async Task<IReadOnlyList<Qso>> QsosPropiosDeLaEstacionAsync(string indicativoEstacion, CancellationToken ct)
    {
        Indicativo indicativo;
        try
        {
            indicativo = new Indicativo(indicativoEstacion.Trim().ToUpperInvariant());
        }
        catch (ArgumentException)
        {
            return [];
        }

        IReadOnlyList<Qso> candidatos = await _repositorioQso.BuscarPorIndicativoAsync(indicativo, ct);
        return candidatos.Where(q => string.Equals(q.IndicativoPropio.Valor, indicativoEstacion, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private IActionResult Responder(ResultadoEstacion r)
    {
        TempData[r.Exito ? "Exito" : "Error"] = MensajeDe(r.Codigo);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Traduce un codigo estable de resultado al texto del idioma de la peticion.</summary>
    /// <param name="codigo">Codigo estable.</param>
    /// <returns>Mensaje para la persona.</returns>
    private string MensajeDe(string codigo) => codigo switch
    {
        "ok" => this.Texto("Hecho."),
        "aviso_legal_obligatorio" => this.Texto("Debes aceptar el aviso legal vigente para continuar."),
        "confirmacion_requerida" => this.Texto("Esta accion exige confirmar que conoces tus responsabilidades."),
        "aprobacion_local_requerida" => this.Texto("En modo estricto la aprobacion se hace en el PC de casa, no desde la web ni el movil."),
        "invitacion_caducada" => this.Texto("La invitacion ha caducado."),
        "invitacion_agotada" => this.Texto("La invitacion ya se uso todas las veces permitidas."),
        "invitacion_revocada" => this.Texto("La invitacion fue revocada por el propietario."),
        "ya_es_miembro" => this.Texto("Ya eres miembro de esta estacion."),
        "es_propietario" => this.Texto("Eres el propietario de esta estacion."),
        "corte_activo" => this.Texto("El propietario ha bloqueado las entradas temporalmente."),
        "no_habilitada" => this.Texto("Activa el uso compartido antes de invitar."),
        "invitacion_invalida" => this.Texto("Los datos de la invitacion no son validos."),
        "plantilla_no_encontrada" => this.Texto("La plantilla no existe."),
        "reserva_solapada" => this.Texto("La franja se solapa con otra reserva."),
        "reserva_invalida" => this.Texto("La franja de la reserva no es valida."),
        "oyentes_fuera_de_rango" => this.Texto("El numero de oyentes debe estar entre 0 y 20."),
        "turno_fuera_de_rango" => this.Texto("El tiempo de turno o de inactividad esta fuera de rango."),
        "swr_fuera_de_rango" => this.Texto("El umbral de SWR debe estar entre 1,5 y 10."),
        "zona_invalida" => this.Texto("La zona horaria no existe."),
        "ajuste_invalido" => this.Texto("Alguno de los ajustes no es valido."),
        "nombre_invalido" => this.Texto("El nombre no es valido."),
        "estado_no_valido" => this.Texto("La persona no esta en un estado que permita esa accion."),
        "rol_invalido" => this.Texto("El rol no es valido."),
        "pais_invalido" => this.Texto("El pais debe ser un codigo de dos letras."),
        "no_autorizado" => this.Texto("No autorizado."),
        "no_encontrado" => this.Texto("No encontrado."),
        _ => this.Texto("Peticion no valida.")
    };
}
