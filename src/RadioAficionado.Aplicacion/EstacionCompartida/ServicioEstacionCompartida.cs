using System.Globalization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Estaciones;

/// <summary>
/// Casos de uso de la estacion compartida del lado de la web (fuente de verdad de miembros e invitaciones): activar el uso compartido,
/// invitaciones, miembros, aprobaciones, corte y politica. La estacion de casa es la que aplica turnos, limites y cortes.
/// </summary>
public sealed class ServicioEstacionCompartida
{
    private readonly IRepositorioEstacionCompartida _repositorio;
    private readonly IRegistroActividadEstacion _registro;
    private readonly INotificadorEstacion _notificador;
    private readonly IProveedorDatosUsuarioEstacion _usuarios;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioEstacionCompartida>? _logger;
    private static readonly SemaphoreSlim _bloqueoInvitaciones = new(1, 1);

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="registro">Registro de actividad encadenado.</param>
    /// <param name="notificador">Notificador (politica a la estacion, expulsiones, avisos).</param>
    /// <param name="usuarios">Datos de usuario.</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    /// <param name="logger">Registro tecnico (opcional).</param>
    public ServicioEstacionCompartida(
        IRepositorioEstacionCompartida repositorio,
        IRegistroActividadEstacion registro,
        INotificadorEstacion notificador,
        IProveedorDatosUsuarioEstacion usuarios,
        TimeProvider? reloj = null,
        ILogger<ServicioEstacionCompartida>? logger = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _notificador = notificador ?? throw new ArgumentNullException(nameof(notificador));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    // ================================================================
    // Estacion
    // ================================================================

    /// <summary>Estacion del propietario; la crea (deshabilitada y en modo estricto) si no existe.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estacion.</returns>
    public async Task<EstacionCompartida> ObtenerOCrearAsync(string propietarioId, CancellationToken ct = default)
    {
        ValidarUsuario(propietarioId);
        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        if (estacion is not null)
        {
            return estacion;
        }

        estacion = new EstacionCompartida { PropietarioId = propietarioId, CreadaEn = _reloj.GetUtcNow() };
        await _repositorio.AgregarEstacionAsync(estacion, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return estacion;
    }

    /// <summary>Activa el uso compartido. La primera vez exige aceptar el aviso legal (queda la version y la fecha).</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="aceptaAvisoLegal">True si acepta el aviso legal.</param>
    /// <param name="versionAviso">Version del aviso que vio.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> HabilitarAsync(string propietarioId, bool aceptaAvisoLegal, string versionAviso, CancellationToken ct = default)
    {
        EstacionCompartida estacion = await ObtenerOCrearAsync(propietarioId, ct).ConfigureAwait(false);
        DateTimeOffset ahora = _reloj.GetUtcNow();
        if (estacion.TextoLegalVersion is null || estacion.TextoLegalVersion != AvisosLegales.VersionActual)
        {
            if (!aceptaAvisoLegal || versionAviso != AvisosLegales.VersionActual)
            {
                return ResultadoEstacion.Fallo(400, "aviso_legal_obligatorio", "Hay que aceptar el aviso legal vigente.");
            }

            estacion.TextoLegalVersion = AvisosLegales.VersionActual;
            estacion.TextoLegalAceptadoEn = ahora;
            await Anotar(estacion, TipoEventoEstacion.AvisoLegalAceptado, propietarioId, new Dictionary<string, string> { ["version"] = AvisosLegales.VersionActual }, ct).ConfigureAwait(false);
        }

        estacion.Habilitada = true;
        await Anotar(estacion, TipoEventoEstacion.EstacionHabilitada, propietarioId, null, ct).ConfigureAwait(false);
        await GuardarYSincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>Desactiva el uso compartido: toda orden de un tercero se rechaza y los terceros ven "estacion no compartida".</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> DeshabilitarAsync(string propietarioId, CancellationToken ct = default)
    {
        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        if (estacion is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        estacion.Habilitada = false;
        await Anotar(estacion, TipoEventoEstacion.EstacionDeshabilitada, propietarioId, null, ct).ConfigureAwait(false);
        await GuardarYSincronizarAsync(estacion, ct).ConfigureAwait(false);
        await _notificador.CorteAsync(propietarioId, true, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>Cambia el modo estricto. Desactivarlo exige confirmar que se recuerdan las responsabilidades, y queda registrado.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="estricto">Nuevo valor.</param>
    /// <param name="confirmado">Confirmacion de responsabilidades (necesaria al desactivar).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> EstablecerModoEstrictoAsync(string propietarioId, bool estricto, bool confirmado, CancellationToken ct = default)
    {
        EstacionCompartida estacion = await ObtenerOCrearAsync(propietarioId, ct).ConfigureAwait(false);
        if (!estricto && !confirmado)
        {
            return ResultadoEstacion.Fallo(409, "confirmacion_requerida", "Desactivar el modo estricto exige confirmar tus responsabilidades.");
        }

        if (estacion.ModoEstricto == estricto)
        {
            return ResultadoEstacion.Ok;
        }

        estacion.ModoEstricto = estricto;
        await Anotar(estacion, TipoEventoEstacion.ModoEstrictoCambiado, propietarioId, new Dictionary<string, string> { ["estricto"] = estricto ? "true" : "false" }, ct).ConfigureAwait(false);
        await GuardarYSincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>Cambia los ajustes de la estacion (valida rangos).</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ajustes">Ajustes (null = no cambiar).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> ActualizarAjustesAsync(string propietarioId, AjustesEstacion ajustes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        EstacionCompartida estacion = await ObtenerOCrearAsync(propietarioId, ct).ConfigureAwait(false);
        if (ajustes.MaxOyentesAudio is < 0 or > 20)
        {
            return ResultadoEstacion.Fallo(400, "oyentes_fuera_de_rango", "max_oyentes_audio");
        }

        if (ajustes.TurnoMaximoSegundos is < 30 or > 3600 || ajustes.InactividadMaximaSegundos is < 10 or > 600)
        {
            return ResultadoEstacion.Fallo(400, "turno_fuera_de_rango", "turno");
        }

        if (ajustes.UmbralSwr is < 1.5 or > 10 || (ajustes.UmbralSwr is { } s && double.IsNaN(s)))
        {
            return ResultadoEstacion.Fallo(400, "swr_fuera_de_rango", "umbral_swr");
        }

        if (ajustes.RetencionDias is < 30 or > 3650 || ajustes.ReglasDeLaCasa is { Length: > 4000 })
        {
            return ResultadoEstacion.Fallo(400, "ajuste_invalido", "retencion_o_reglas");
        }

        if (ajustes.ZonaHoraria is not null && !ZonaHorariaEstacion.EsValida(ajustes.ZonaHoraria))
        {
            return ResultadoEstacion.Fallo(400, "zona_invalida", "zona_horaria");
        }

        estacion.MaxOyentesAudio = ajustes.MaxOyentesAudio ?? estacion.MaxOyentesAudio;
        estacion.ZonaHoraria = ajustes.ZonaHoraria ?? estacion.ZonaHoraria;
        estacion.TurnoMaximoSegundos = ajustes.TurnoMaximoSegundos ?? estacion.TurnoMaximoSegundos;
        estacion.InactividadMaximaSegundos = ajustes.InactividadMaximaSegundos ?? estacion.InactividadMaximaSegundos;
        estacion.UmbralSwr = ajustes.UmbralSwr ?? estacion.UmbralSwr;
        estacion.ReglasDeLaCasa = ajustes.ReglasDeLaCasa ?? estacion.ReglasDeLaCasa;
        estacion.RetencionDias = ajustes.RetencionDias ?? estacion.RetencionDias;
        estacion.PermiteSinLicenciaComprobada = ajustes.PermiteSinLicenciaComprobada ?? estacion.PermiteSinLicenciaComprobada;
        await GuardarYSincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>
    /// Corte general: libera el PTT, expulsa a todos los terceros y bloquea las entradas hasta levantarlo. Cortar se puede ordenar desde cualquier
    /// cliente del propietario; el corte local en el PC de casa se sincroniza aqui al recuperar la conexion (<paramref name="origenLocal"/>).
    /// </summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="activo">True para cortar, false para levantar.</param>
    /// <param name="origenLocal">True si la orden viene de la estacion de casa.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> CorteGeneralAsync(string propietarioId, bool activo, bool origenLocal = false, CancellationToken ct = default)
    {
        EstacionCompartida estacion = await ObtenerOCrearAsync(propietarioId, ct).ConfigureAwait(false);
        if (estacion.CorteActivo == activo)
        {
            return ResultadoEstacion.Ok;
        }

        estacion.CorteActivo = activo;
        await Anotar(estacion, activo ? TipoEventoEstacion.CorteGeneral : TipoEventoEstacion.CorteLevantado, propietarioId, new Dictionary<string, string> { ["origen"] = origenLocal ? "local" : "remoto" }, ct).ConfigureAwait(false);
        await GuardarYSincronizarAsync(estacion, ct).ConfigureAwait(false);
        await _notificador.CorteAsync(propietarioId, activo, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    // ================================================================
    // Plantillas
    // ================================================================

    /// <summary>Crea una plantilla de rol propia.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="nombre">Nombre (1 a 60 caracteres).</param>
    /// <param name="permisos">Permisos.</param>
    /// <param name="limites">Limites.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Plantilla creada.</returns>
    public async Task<ResultadoEstacion<PlantillaRol>> CrearPlantillaAsync(string propietarioId, string nombre, IEnumerable<PermisoEstacion> permisos, LimitesOperador limites, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(permisos);
        ArgumentNullException.ThrowIfNull(limites);
        if (string.IsNullOrWhiteSpace(nombre) || nombre.Length > 60)
        {
            return ResultadoEstacion<PlantillaRol>.Fallo(400, "nombre_invalido", "nombre");
        }

        EstacionCompartida estacion = await ObtenerOCrearAsync(propietarioId, ct).ConfigureAwait(false);
        PlantillaRol plantilla = new() { EstacionId = estacion.Id, Nombre = nombre.Trim(), LimitesJson = SerializadorLimites.Serializar(limites) };
        plantilla.EstablecerPermisos(permisos);
        await _repositorio.AgregarPlantillaAsync(plantilla, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion<PlantillaRol>.Ok(plantilla);
    }

    /// <summary>Edita una plantilla: el cambio se aplica a las siguientes ordenes de los miembros que la usan.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="plantillaId">Plantilla.</param>
    /// <param name="permisos">Permisos nuevos.</param>
    /// <param name="limites">Limites nuevos.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> EditarPlantillaAsync(string propietarioId, Guid plantillaId, IEnumerable<PermisoEstacion> permisos, LimitesOperador limites, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(permisos);
        ArgumentNullException.ThrowIfNull(limites);
        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        if (estacion is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        PlantillaRol? plantilla = (await _repositorio.ListarPlantillasAsync(estacion.Id, ct).ConfigureAwait(false)).FirstOrDefault(p => p.Id == plantillaId);
        if (plantilla is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        plantilla.EstablecerPermisos(permisos);
        plantilla.LimitesJson = SerializadorLimites.Serializar(limites);
        await Anotar(estacion, TipoEventoEstacion.MiembroRolCambiado, propietarioId, new Dictionary<string, string> { ["plantilla"] = plantilla.Id.ToString("N") }, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    // ================================================================
    // Invitaciones
    // ================================================================

    /// <summary>Crea una invitacion. El codigo en claro solo se entrega aqui: se guarda su hash con sal y el prefijo.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="solicitud">Peticion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Invitacion y codigo.</returns>
    public async Task<ResultadoEstacion<InvitacionCreada>> CrearInvitacionAsync(string propietarioId, SolicitudInvitacion solicitud, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        EstacionCompartida estacion = await ObtenerOCrearAsync(propietarioId, ct).ConfigureAwait(false);
        if (!estacion.Habilitada)
        {
            return ResultadoEstacion<InvitacionCreada>.Fallo(503, "no_habilitada", "Activa el uso compartido antes de invitar.");
        }

        SolicitudInvitacion s = solicitud.Emergencia
            ? solicitud with { Rol = RolEstacion.Operador, PlantillaId = null, Caducidad = InvitacionEstacion.CaducidadEmergencia, Usos = 1, Limites = solicitud.Limites ?? LimitesOperador.SinRestricciones, Etiqueta = string.IsNullOrWhiteSpace(solicitud.Etiqueta) ? "emergencia" : solicitud.Etiqueta }
            : solicitud;

        TimeSpan caducidad = s.Caducidad ?? InvitacionEstacion.CaducidadPorDefecto;
        if (s.Rol == RolEstacion.Propietario || !Enum.IsDefined(s.Rol) || caducidad < TimeSpan.FromMinutes(1) || caducidad > TimeSpan.FromDays(30)
            || s.Usos is < 1 or > 100 || s.Mensaje.Length > 2000 || s.Etiqueta.Length > 60)
        {
            return ResultadoEstacion<InvitacionCreada>.Fallo(400, "invitacion_invalida");
        }

        LimitesOperador limites = s.Limites ?? (s.Rol == RolEstacion.Invitado ? LimitesOperador.PorDefectoInvitado : LimitesOperador.SinRestricciones);
        if (limites.PotenciaMaximaVatios is { } p && (double.IsNaN(p) || p < 0 || p > 5000))
        {
            return ResultadoEstacion<InvitacionCreada>.Fallo(400, "invitacion_invalida", "potencia");
        }

        if (s.Rol == RolEstacion.Personalizado)
        {
            PlantillaRol? plantilla = s.PlantillaId is null ? null : (await _repositorio.ListarPlantillasAsync(estacion.Id, ct).ConfigureAwait(false)).FirstOrDefault(x => x.Id == s.PlantillaId);
            if (plantilla is null)
            {
                return ResultadoEstacion<InvitacionCreada>.Fallo(400, "plantilla_no_encontrada");
            }
        }

        (string codigo, string prefijo, string salt, string hash) = GeneradorCodigoInvitacion.Generar();
        InvitacionEstacion invitacion = new()
        {
            EstacionId = estacion.Id,
            HashCodigo = hash,
            Salt = salt,
            Prefijo = prefijo,
            Rol = s.Rol,
            PlantillaId = s.Rol == RolEstacion.Personalizado ? s.PlantillaId : null,
            LimitesJson = SerializadorLimites.Serializar(limites),
            MensajeBienvenida = s.Mensaje,
            UsosMaximos = s.Usos,
            CreadaEn = _reloj.GetUtcNow(),
            CaducaEn = _reloj.GetUtcNow() + caducidad,
            Emergencia = s.Emergencia,
            Etiqueta = s.Etiqueta.Trim()
        };

        await _repositorio.AgregarInvitacionAsync(invitacion, ct).ConfigureAwait(false);
        await Anotar(estacion, TipoEventoEstacion.InvitacionCreada, propietarioId, new Dictionary<string, string> { ["invitacion"] = invitacion.Id.ToString("N"), ["rol"] = s.Rol.ToString(), ["emergencia"] = s.Emergencia ? "true" : "false" }, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion<InvitacionCreada>.Ok(new InvitacionCreada(invitacion, codigo));
    }

    /// <summary>Revoca una invitacion: deja de funcionar al instante, sin afectar a los miembros que ya entraron con ella.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="invitacionId">Invitacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> RevocarInvitacionAsync(string propietarioId, Guid invitacionId, CancellationToken ct = default)
    {
        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        if (estacion is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        await _bloqueoInvitaciones.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            InvitacionEstacion? invitacion = (await _repositorio.ListarInvitacionesAsync(estacion.Id, ct).ConfigureAwait(false)).FirstOrDefault(i => i.Id == invitacionId);
            if (invitacion is null)
            {
                return ResultadoEstacion.Fallo(404, "no_encontrado");
            }

            invitacion.Revocada = true;
            await Anotar(estacion, TipoEventoEstacion.InvitacionRevocada, propietarioId, new Dictionary<string, string> { ["invitacion"] = invitacion.Id.ToString("N") }, ct).ConfigureAwait(false);
            await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _bloqueoInvitaciones.Release();
        }

        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>Muestra lo que vera la persona antes de aceptar (propietario, rol, mensaje, reglas y aviso legal) SIN consumir la invitacion.</summary>
    /// <param name="codigo">Codigo de la invitacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Vista previa o el motivo de rechazo (404 generico si no existe; 410 con motivo si caduco, se agoto o se revoco).</returns>
    public async Task<ResultadoEstacion<VistaPreviaInvitacion>> VerInvitacionAsync(string codigo, CancellationToken ct = default)
    {
        (InvitacionEstacion? invitacion, EstacionCompartida? estacion) = await LocalizarAsync(codigo, ct).ConfigureAwait(false);
        if (invitacion is null || estacion is null || !estacion.Habilitada)
        {
            return ResultadoEstacion<VistaPreviaInvitacion>.Fallo(404, "no_encontrado");
        }

        EstadoInvitacion estado = invitacion.Estado(_reloj.GetUtcNow());
        if (estado != EstadoInvitacion.Vigente)
        {
            return ResultadoEstacion<VistaPreviaInvitacion>.Fallo(410, CodigoEstado(estado));
        }

        DatosUsuarioEstacion? propietario = await _usuarios.ObtenerAsync(estacion.PropietarioId, ct).ConfigureAwait(false);
        return ResultadoEstacion<VistaPreviaInvitacion>.Ok(new VistaPreviaInvitacion(
            propietario?.Indicativo ?? string.Empty,
            invitacion.Rol,
            invitacion.MensajeBienvenida,
            estacion.ReglasDeLaCasa,
            AvisosLegales.VersionActual,
            AvisosLegales.CodigoGeneral,
            estacion.ModoEstricto));
    }

    /// <summary>
    /// Acepta una invitacion: la persona pasa a ser miembro con el rol y los limites de la invitacion. En modo estricto, quien puede operar la
    /// radio queda "Pendiente" hasta que el propietario lo apruebe en el PC de casa.
    /// </summary>
    /// <param name="usuarioId">Persona autenticada.</param>
    /// <param name="codigo">Codigo.</param>
    /// <param name="declaracion">Declaracion de pais, licencia y aceptaciones.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Miembro creado o los motivos de rechazo del contrato de errores.</returns>
    public async Task<ResultadoEstacion<MiembroEstacion>> AceptarInvitacionAsync(string usuarioId, string codigo, DeclaracionMiembro declaracion, CancellationToken ct = default)
    {
        ValidarUsuario(usuarioId);
        ArgumentNullException.ThrowIfNull(declaracion);
        DateTimeOffset ahora = _reloj.GetUtcNow();

        await _bloqueoInvitaciones.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            (InvitacionEstacion? invitacion, EstacionCompartida? estacion) = await LocalizarAsync(codigo, ct).ConfigureAwait(false);
            if (invitacion is null || estacion is null)
            {
                return ResultadoEstacion<MiembroEstacion>.Fallo(404, "no_encontrado");
            }

            if (!estacion.Habilitada)
            {
                await Anotar(estacion, TipoEventoEstacion.InvitacionRechazada, usuarioId, new Dictionary<string, string> { ["motivo"] = "no_compartida" }, ct).ConfigureAwait(false);
                return ResultadoEstacion<MiembroEstacion>.Fallo(404, "no_encontrado");
            }

            if (estacion.CorteActivo)
            {
                return ResultadoEstacion<MiembroEstacion>.Fallo(503, "corte_activo", "Las entradas estan bloqueadas por el propietario.");
            }

            if (string.Equals(estacion.PropietarioId, usuarioId, StringComparison.Ordinal))
            {
                return ResultadoEstacion<MiembroEstacion>.Fallo(409, "es_propietario");
            }

            if (!declaracion.AceptaAvisoLegal || !declaracion.AceptaReglas || declaracion.VersionAvisoLegal != AvisosLegales.VersionActual)
            {
                return ResultadoEstacion<MiembroEstacion>.Fallo(400, "aviso_legal_obligatorio");
            }

            if (declaracion.Pais is { Length: > 0 } pais && (pais.Length != 2 || !pais.All(char.IsAsciiLetter)))
            {
                return ResultadoEstacion<MiembroEstacion>.Fallo(400, "pais_invalido", "pais");
            }

            MiembroEstacion? existente = await _repositorio.ObtenerMiembroAsync(estacion.Id, usuarioId, ct).ConfigureAwait(false);
            if (existente is not null && existente.Estado != EstadoMiembro.Revocado && existente.Estado != EstadoMiembro.Caducado)
            {
                return ResultadoEstacion<MiembroEstacion>.Fallo(409, "ya_es_miembro");
            }

            if (existente is { Estado: EstadoMiembro.Revocado } && existente.InvitacionId == invitacion.Id)
            {
                await Anotar(estacion, TipoEventoEstacion.InvitacionRechazada, usuarioId, new Dictionary<string, string> { ["motivo"] = "revocado_con_esta_invitacion" }, ct).ConfigureAwait(false);
                return ResultadoEstacion<MiembroEstacion>.Fallo(403, "no_autorizado");
            }

            EstadoInvitacion uso = invitacion.Usar(codigo, ahora);
            if (uso != EstadoInvitacion.Vigente)
            {
                await Anotar(estacion, TipoEventoEstacion.InvitacionRechazada, usuarioId, new Dictionary<string, string> { ["motivo"] = CodigoEstado(uso), ["invitacion"] = invitacion.Id.ToString("N") }, ct).ConfigureAwait(false);
                await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
                return uso == EstadoInvitacion.CodigoInvalido
                    ? ResultadoEstacion<MiembroEstacion>.Fallo(404, "no_encontrado")
                    : ResultadoEstacion<MiembroEstacion>.Fallo(410, CodigoEstado(uso));
            }

            IReadOnlyList<PlantillaRol> plantillas = await _repositorio.ListarPlantillasAsync(estacion.Id, ct).ConfigureAwait(false);
            DatosUsuarioEstacion? datos = await _usuarios.ObtenerAsync(usuarioId, ct).ConfigureAwait(false);
            MiembroEstacion miembro = existente ?? new MiembroEstacion { EstacionId = estacion.Id, UsuarioId = usuarioId };
            miembro.Indicativo = datos?.Indicativo ?? string.Empty;
            miembro.Rol = invitacion.Rol;
            miembro.PlantillaId = invitacion.PlantillaId;
            miembro.InvitacionId = invitacion.Id;
            miembro.LimitesJson = invitacion.LimitesJson;
            miembro.NivelLicenciaDeclarado = declaracion.Nivel;
            miembro.PaisDeclarado = declaracion.Pais?.ToUpperInvariant();
            miembro.LicenciaCaducaEn = declaracion.LicenciaCaducaEn;
            miembro.LicenciaComprobadaEn = null;
            miembro.TextoLegalVersion = declaracion.VersionAvisoLegal;
            miembro.ReglasAceptadasEn = ahora;
            miembro.AltaEn = ahora;
            miembro.RevocadoEn = null;
            miembro.CaducaEn = null;

            IReadOnlySet<PermisoEstacion> permisos = ResolutorPermisos.Resolver(miembro, plantillas).Permisos;
            miembro.Estado = estacion.ModoEstricto && MatrizPermisos.PuedeOperarLaRadio(permisos) ? EstadoMiembro.Pendiente : EstadoMiembro.Activo;

            if (existente is null)
            {
                await _repositorio.AgregarMiembroAsync(miembro, ct).ConfigureAwait(false);
            }

            await Anotar(estacion, TipoEventoEstacion.InvitacionUsada, usuarioId, new Dictionary<string, string> { ["invitacion"] = invitacion.Id.ToString("N") }, ct).ConfigureAwait(false);
            await Anotar(estacion, TipoEventoEstacion.MiembroAlta, usuarioId, new Dictionary<string, string> { ["rol"] = miembro.Rol.ToString(), ["estado"] = miembro.Estado.ToString() }, ct).ConfigureAwait(false);
            await Anotar(estacion, TipoEventoEstacion.AvisoLegalAceptado, usuarioId, new Dictionary<string, string> { ["version"] = declaracion.VersionAvisoLegal }, ct).ConfigureAwait(false);
            await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
            await SincronizarAsync(estacion, ct).ConfigureAwait(false);
            await _notificador.AvisarPropietarioAsync(estacion.PropietarioId, miembro.Estado == EstadoMiembro.Pendiente ? "aprobacion_pendiente" : "miembro_nuevo", new Dictionary<string, string> { ["usuario"] = usuarioId, ["indicativo"] = miembro.Indicativo }, ct).ConfigureAwait(false);
            return ResultadoEstacion<MiembroEstacion>.Ok(miembro);
        }
        finally
        {
            _bloqueoInvitaciones.Release();
        }
    }

    // ================================================================
    // Miembros
    // ================================================================

    /// <summary>
    /// Aprueba a un miembro pendiente. En modo estricto SOLO se admite con origen local (el aviso de que el propietario lo aprobo en el PC
    /// de casa); desde la web o el movil se rechaza y se registra.
    /// </summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="miembroId">Miembro.</param>
    /// <param name="origenLocal">True si la aprobacion viene de la estacion de casa.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> AprobarMiembroAsync(string propietarioId, Guid miembroId, bool origenLocal, CancellationToken ct = default)
    {
        (EstacionCompartida? estacion, MiembroEstacion? miembro) = await ObtenerParAsync(propietarioId, miembroId, ct).ConfigureAwait(false);
        if (estacion is null || miembro is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        if (estacion.ModoEstricto && !origenLocal)
        {
            await Anotar(estacion, TipoEventoEstacion.AprobacionRechazadaRemota, propietarioId, new Dictionary<string, string> { ["miembro"] = miembro.Id.ToString("N") }, ct).ConfigureAwait(false);
            await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return ResultadoEstacion.Fallo(403, "aprobacion_local_requerida", "En modo estricto la aprobacion se hace en el PC de casa.");
        }

        if (miembro.Estado is EstadoMiembro.Revocado or EstadoMiembro.Caducado)
        {
            return ResultadoEstacion.Fallo(409, "estado_no_valido");
        }

        miembro.Estado = EstadoMiembro.Activo;
        await Anotar(estacion, TipoEventoEstacion.MiembroAprobado, propietarioId, new Dictionary<string, string> { ["miembro"] = miembro.Id.ToString("N"), ["origen"] = origenLocal ? "local" : "remoto" }, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>
    /// El propietario aprobo a una persona en el PC de casa: el aviso llega por el tunel de la estacion (autenticado con la clave de API del
    /// propietario), nunca por la web ni el movil. Es la UNICA via de aprobacion en modo estricto.
    /// </summary>
    /// <param name="propietarioId">Propietario del tunel.</param>
    /// <param name="usuarioId">Persona aprobada.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> AprobarMiembroLocalAsync(string propietarioId, string usuarioId, CancellationToken ct = default)
    {
        EstacionCompartida? estacion = string.IsNullOrWhiteSpace(propietarioId) ? null : await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        MiembroEstacion? miembro = estacion is null || string.IsNullOrWhiteSpace(usuarioId) ? null : await _repositorio.ObtenerMiembroAsync(estacion.Id, usuarioId, ct).ConfigureAwait(false);
        return miembro is null ? ResultadoEstacion.Fallo(404, "no_encontrado") : await AprobarMiembroAsync(propietarioId, miembro.Id, origenLocal: true, ct).ConfigureAwait(false);
    }

    /// <summary>Identificador de la estacion de un propietario (null si no existe).</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Identificador o null.</returns>
    public async Task<Guid?> ObtenerEstacionIdAsync(string propietarioId, CancellationToken ct = default)
        => (await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false))?.Id;

    /// <summary>True si el propietario tiene el uso compartido activo (para decidir si envia la senal de presencia).</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si esta habilitada.</returns>
    public async Task<bool> EstaHabilitadaAsync(string propietarioId, CancellationToken ct = default)
        => (await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false))?.Habilitada ?? false;

    /// <summary>Suspende a un miembro: pierde el turno, es expulsado de la sesion y no puede transmitir.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="miembroId">Miembro.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public Task<ResultadoEstacion> SuspenderAsync(string propietarioId, Guid miembroId, CancellationToken ct = default)
        => CambiarEstadoAsync(propietarioId, miembroId, EstadoMiembro.Suspendido, TipoEventoEstacion.MiembroSuspendido, expulsar: true, ct);

    /// <summary>Revoca a un miembro: se libera su PTT, se cierra su sesion y no puede volver a entrar con la misma invitacion.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="miembroId">Miembro.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public Task<ResultadoEstacion> RevocarMiembroAsync(string propietarioId, Guid miembroId, CancellationToken ct = default)
        => CambiarEstadoAsync(propietarioId, miembroId, EstadoMiembro.Revocado, TipoEventoEstacion.MiembroRevocado, expulsar: true, ct);

    /// <summary>
    /// Reanuda a un miembro suspendido. En modo estricto, si puede operar la radio vuelve a "Pendiente" (hay que reaprobarlo en el PC de casa)
    /// salvo que la orden venga de la estacion de casa.
    /// </summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="miembroId">Miembro.</param>
    /// <param name="origenLocal">True si viene de la estacion de casa.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> ReanudarAsync(string propietarioId, Guid miembroId, bool origenLocal = false, CancellationToken ct = default)
    {
        (EstacionCompartida? estacion, MiembroEstacion? miembro) = await ObtenerParAsync(propietarioId, miembroId, ct).ConfigureAwait(false);
        if (estacion is null || miembro is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        if (miembro.Estado != EstadoMiembro.Suspendido)
        {
            return ResultadoEstacion.Fallo(409, "estado_no_valido");
        }

        IReadOnlyList<PlantillaRol> plantillas = await _repositorio.ListarPlantillasAsync(estacion.Id, ct).ConfigureAwait(false);
        bool opera = MatrizPermisos.PuedeOperarLaRadio(ResolutorPermisos.Resolver(miembro, plantillas).Permisos);
        miembro.Estado = estacion.ModoEstricto && opera && !origenLocal ? EstadoMiembro.Pendiente : EstadoMiembro.Activo;
        await Anotar(estacion, TipoEventoEstacion.MiembroReanudado, propietarioId, new Dictionary<string, string> { ["miembro"] = miembro.Id.ToString("N"), ["estado"] = miembro.Estado.ToString() }, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>
    /// Cambia el rol y los limites de un miembro. Si en modo estricto el cambio AMPLIA sus privilegios y no viene de la estacion de casa, el
    /// miembro vuelve a "Pendiente" hasta reaprobarlo localmente.
    /// </summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="miembroId">Miembro.</param>
    /// <param name="rol">Rol nuevo (no propietario).</param>
    /// <param name="plantillaId">Plantilla (rol personalizado).</param>
    /// <param name="limites">Limites nuevos (null = no cambiar).</param>
    /// <param name="origenLocal">True si viene de la estacion de casa.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> CambiarRolAsync(string propietarioId, Guid miembroId, RolEstacion rol, Guid? plantillaId, LimitesOperador? limites, bool origenLocal = false, CancellationToken ct = default)
    {
        (EstacionCompartida? estacion, MiembroEstacion? miembro) = await ObtenerParAsync(propietarioId, miembroId, ct).ConfigureAwait(false);
        if (estacion is null || miembro is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        if (rol == RolEstacion.Propietario || !Enum.IsDefined(rol))
        {
            return ResultadoEstacion.Fallo(400, "rol_invalido");
        }

        IReadOnlyList<PlantillaRol> plantillas = await _repositorio.ListarPlantillasAsync(estacion.Id, ct).ConfigureAwait(false);
        if (rol == RolEstacion.Personalizado && plantillas.All(p => p.Id != plantillaId))
        {
            return ResultadoEstacion.Fallo(400, "plantilla_no_encontrada");
        }

        IReadOnlySet<PermisoEstacion> antes = ResolutorPermisos.Resolver(miembro, plantillas).Permisos;
        miembro.Rol = rol;
        miembro.PlantillaId = rol == RolEstacion.Personalizado ? plantillaId : null;
        if (limites is not null)
        {
            miembro.LimitesJson = SerializadorLimites.Serializar(limites);
        }

        IReadOnlySet<PermisoEstacion> despues = ResolutorPermisos.Resolver(miembro, plantillas).Permisos;
        bool amplia = despues.Any(p => !antes.Contains(p) && p is PermisoEstacion.Transmitir or PermisoEstacion.EnviarAudio or PermisoEstacion.CambiarFrecuencia or PermisoEstacion.CambiarModo);
        if (estacion.ModoEstricto && amplia && !origenLocal && miembro.Estado == EstadoMiembro.Activo)
        {
            miembro.Estado = EstadoMiembro.Pendiente;
        }

        await Anotar(estacion, TipoEventoEstacion.MiembroRolCambiado, propietarioId, new Dictionary<string, string> { ["miembro"] = miembro.Id.ToString("N"), ["rol"] = rol.ToString(), ["estado"] = miembro.Estado.ToString() }, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>El propietario confirma haber comprobado la licencia declarada de un miembro.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="miembroId">Miembro.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> ConfirmarLicenciaAsync(string propietarioId, Guid miembroId, CancellationToken ct = default)
    {
        (EstacionCompartida? estacion, MiembroEstacion? miembro) = await ObtenerParAsync(propietarioId, miembroId, ct).ConfigureAwait(false);
        if (estacion is null || miembro is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        miembro.LicenciaComprobadaEn = _reloj.GetUtcNow();
        await Anotar(estacion, TipoEventoEstacion.LicenciaComprobada, propietarioId, new Dictionary<string, string> { ["miembro"] = miembro.Id.ToString("N") }, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>
    /// Un miembro vuelve a aceptar el aviso legal tras un cambio de version (necesario antes de volver a transmitir).
    /// </summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="version">Version que acepta.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoEstacion> AceptarAvisoLegalAsync(string usuarioId, Guid estacionId, string version, CancellationToken ct = default)
    {
        EstacionCompartida? estacion = await _repositorio.ObtenerAsync(estacionId, ct).ConfigureAwait(false);
        MiembroEstacion? miembro = estacion is null ? null : await _repositorio.ObtenerMiembroAsync(estacionId, usuarioId, ct).ConfigureAwait(false);
        if (estacion is null || miembro is null || version != AvisosLegales.VersionActual)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        miembro.TextoLegalVersion = version;
        miembro.ReglasAceptadasEn = _reloj.GetUtcNow();
        await Anotar(estacion, TipoEventoEstacion.AvisoLegalAceptado, usuarioId, new Dictionary<string, string> { ["version"] = version }, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        return ResultadoEstacion.Ok;
    }

    /// <summary>
    /// Procesa caducidades: miembros con licencia declarada caducada pasan a "Suspendido", accesos caducados a "Caducado", y avisa al propietario
    /// de invitaciones o licencias que caducan en menos de 24 horas. Pensado para una tarea periodica.
    /// </summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Numero de miembros cuyo estado cambio.</returns>
    public async Task<int> ProcesarCaducidadesAsync(string propietarioId, CancellationToken ct = default)
    {
        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        if (estacion is null)
        {
            return 0;
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        DateOnly hoy = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, ZonaHorariaEstacion.Resolver(estacion.ZonaHoraria)).DateTime);
        int cambios = 0;
        foreach (MiembroEstacion miembro in await _repositorio.ListarMiembrosAsync(estacion.Id, ct).ConfigureAwait(false))
        {
            if (miembro.Estado is EstadoMiembro.Activo or EstadoMiembro.Pendiente)
            {
                if (miembro.CaducaEn is { } c && c <= ahora)
                {
                    miembro.Estado = EstadoMiembro.Caducado;
                    cambios++;
                    await _notificador.ExpulsarAsync(propietarioId, miembro.UsuarioId, "acceso_caducado", ct).ConfigureAwait(false);
                }
                else if (miembro.LicenciaCaducada(hoy))
                {
                    miembro.Estado = EstadoMiembro.Suspendido;
                    cambios++;
                    await Anotar(estacion, TipoEventoEstacion.LicenciaCaducada, miembro.UsuarioId, null, ct).ConfigureAwait(false);
                    await _notificador.ExpulsarAsync(propietarioId, miembro.UsuarioId, "licencia_caducada", ct).ConfigureAwait(false);
                    await _notificador.AvisarPropietarioAsync(propietarioId, "licencia_caducada", new Dictionary<string, string> { ["usuario"] = miembro.UsuarioId }, ct).ConfigureAwait(false);
                }
                else if (miembro.LicenciaCaducaEn is { } l && l.ToDateTime(TimeOnly.MinValue) <= hoy.AddDays(1).ToDateTime(TimeOnly.MinValue))
                {
                    await _notificador.AvisarPropietarioAsync(propietarioId, "licencia_caduca_pronto", new Dictionary<string, string> { ["usuario"] = miembro.UsuarioId }, ct).ConfigureAwait(false);
                }
            }
        }

        foreach (InvitacionEstacion invitacion in await _repositorio.ListarInvitacionesAsync(estacion.Id, ct).ConfigureAwait(false))
        {
            if (!invitacion.Revocada && invitacion.CaducaEn > ahora && invitacion.CaducaEn - ahora < TimeSpan.FromHours(24) && invitacion.UsosRealizados < invitacion.UsosMaximos)
            {
                await _notificador.AvisarPropietarioAsync(propietarioId, "invitacion_caduca_pronto", new Dictionary<string, string> { ["invitacion"] = invitacion.Id.ToString("N") }, ct).ConfigureAwait(false);
            }
        }

        if (cambios > 0)
        {
            await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
            await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        }

        return cambios;
    }

    // ================================================================
    // Autorizacion y politica
    // ================================================================

    /// <summary>
    /// Resuelve lo que una persona puede hacer en la estacion de un propietario. Devuelve null si la estacion no existe o la persona no es
    /// miembro (para no revelar si la estacion existe: 404).
    /// </summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Autorizacion o null.</returns>
    public async Task<AutorizacionEstacion?> AutorizarAsync(string propietarioId, string usuarioId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(propietarioId) || string.IsNullOrWhiteSpace(usuarioId))
        {
            return null;
        }

        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        if (estacion is null)
        {
            return null;
        }

        bool disponible = estacion.Habilitada && !estacion.CorteActivo;
        if (string.Equals(propietarioId, usuarioId, StringComparison.Ordinal))
        {
            return new AutorizacionEstacion(estacion.Id, propietarioId, usuarioId, true, RolEstacion.Propietario, EstadoMiembro.Activo, MatrizPermisos.PermisosBase(RolEstacion.Propietario), LimitesOperador.SinRestricciones, true, null);
        }

        MiembroEstacion? miembro = await _repositorio.ObtenerMiembroAsync(estacion.Id, usuarioId, ct).ConfigureAwait(false);
        if (miembro is null)
        {
            return null;
        }

        IReadOnlyList<PlantillaRol> plantillas = await _repositorio.ListarPlantillasAsync(estacion.Id, ct).ConfigureAwait(false);
        (IReadOnlySet<PermisoEstacion> permisos, LimitesOperador limites) = ResolutorPermisos.Resolver(miembro, plantillas);
        bool activo = miembro.EstaActivo(_reloj.GetUtcNow());
        return new AutorizacionEstacion(estacion.Id, propietarioId, usuarioId, false, miembro.Rol, miembro.Estado, activo ? permisos : new HashSet<PermisoEstacion>(), limites, disponible, miembro.Id);
    }

    /// <summary>Estaciones en las que una persona es miembro no revocado (para su panel de invitado).</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Autorizaciones.</returns>
    public async Task<IReadOnlyList<AutorizacionEstacion>> EstacionesDelMiembroAsync(string usuarioId, CancellationToken ct = default)
    {
        List<AutorizacionEstacion> lista = new();
        foreach ((EstacionCompartida estacion, MiembroEstacion miembro) in await _repositorio.EstacionesDeMiembroAsync(usuarioId, ct).ConfigureAwait(false))
        {
            AutorizacionEstacion? a = await AutorizarAsync(estacion.PropietarioId, usuarioId, ct).ConfigureAwait(false);
            if (a is not null && miembro.Estado != EstadoMiembro.Revocado)
            {
                lista.Add(a);
            }
        }

        return lista;
    }

    /// <summary>Construye la politica que la web entrega a la estacion de casa (miembros con permisos resueltos, invitaciones solo con hash y reservas).</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Politica o null si no hay estacion.</returns>
    public async Task<PoliticaEstacionDto?> ConstruirPoliticaAsync(string propietarioId, CancellationToken ct = default)
    {
        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        return estacion is null ? null : await ConstruirPoliticaAsync(estacion, ct).ConfigureAwait(false);
    }

    /// <summary>Entrega la politica actual a la estacion de casa (por ejemplo al conectarse el tunel o tras cambiar reservas).</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task SincronizarPoliticaAsync(string propietarioId, CancellationToken ct = default)
    {
        EstacionCompartida? estacion = await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        if (estacion is not null)
        {
            await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        }
    }

    private async Task<PoliticaEstacionDto> ConstruirPoliticaAsync(EstacionCompartida estacion, CancellationToken ct)
    {
        IReadOnlyList<PlantillaRol> plantillas = await _repositorio.ListarPlantillasAsync(estacion.Id, ct).ConfigureAwait(false);
        List<MiembroPoliticaDto> miembros = new();
        foreach (MiembroEstacion m in await _repositorio.ListarMiembrosAsync(estacion.Id, ct).ConfigureAwait(false))
        {
            (IReadOnlySet<PermisoEstacion> permisos, LimitesOperador limites) = ResolutorPermisos.Resolver(m, plantillas);
            miembros.Add(new MiembroPoliticaDto(
                m.Id, m.UsuarioId, m.Indicativo, m.Rol.ToString(), m.Estado.ToString(),
                permisos.Select(p => p.ToString()).OrderBy(p => p, StringComparer.Ordinal).ToList(),
                SerializadorLimites.Serializar(limites), m.NivelLicenciaDeclarado?.ToString(), m.PaisDeclarado,
                m.LicenciaCaducaEn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), m.LicenciaComprobadaEn is not null, m.CaducaEn, m.TextoLegalVersion == AvisosLegales.VersionActual));
        }

        List<InvitacionPoliticaDto> invitaciones = new();
        foreach (InvitacionEstacion i in await _repositorio.ListarInvitacionesAsync(estacion.Id, ct).ConfigureAwait(false))
        {
            PlantillaRol? plantilla = plantillas.FirstOrDefault(p => p.Id == i.PlantillaId);
            IReadOnlySet<PermisoEstacion> permisos = plantilla?.ObtenerPermisos() ?? MatrizPermisos.PermisosBase(i.Rol);
            invitaciones.Add(new InvitacionPoliticaDto(
                i.Id, i.Prefijo, i.HashCodigo, i.Salt, i.Rol.ToString(),
                permisos.Select(p => p.ToString()).OrderBy(p => p, StringComparer.Ordinal).ToList(),
                plantilla?.LimitesJson ?? i.LimitesJson, i.UsosMaximos, i.UsosRealizados, i.CaducaEn, i.Revocada, i.Etiqueta, i.CreadaEn));
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        IReadOnlyList<ReservaEstacion> reservas = await _repositorio.ListarReservasAsync(estacion.Id, ahora.AddHours(-1), ahora.AddDays(14), ct).ConfigureAwait(false);
        DatosUsuarioEstacion? propietario = await _usuarios.ObtenerAsync(estacion.PropietarioId, ct).ConfigureAwait(false);
        return new PoliticaEstacionDto(
            estacion.Id, estacion.PropietarioId, estacion.Habilitada, estacion.ModoEstricto, estacion.CorteActivo, estacion.ZonaHoraria,
            estacion.MaxOyentesAudio, estacion.TurnoMaximoSegundos, estacion.InactividadMaximaSegundos, estacion.UmbralSwr,
            estacion.PermiteSinLicenciaComprobada, propietario?.RegionItu ?? 1, ahora.UtcTicks, ahora, miembros, invitaciones,
            reservas.Select(r => new ReservaPoliticaDto(r.UsuarioId, r.Inicio, r.Fin)).ToList());
    }

    // ================================================================
    // Privado
    // ================================================================

    private async Task<ResultadoEstacion> CambiarEstadoAsync(string propietarioId, Guid miembroId, EstadoMiembro estado, TipoEventoEstacion evento, bool expulsar, CancellationToken ct)
    {
        (EstacionCompartida? estacion, MiembroEstacion? miembro) = await ObtenerParAsync(propietarioId, miembroId, ct).ConfigureAwait(false);
        if (estacion is null || miembro is null)
        {
            return ResultadoEstacion.Fallo(404, "no_encontrado");
        }

        miembro.Estado = estado;
        if (estado == EstadoMiembro.Revocado)
        {
            miembro.RevocadoEn = _reloj.GetUtcNow();
        }

        await Anotar(estacion, evento, propietarioId, new Dictionary<string, string> { ["miembro"] = miembro.Id.ToString("N") }, ct).ConfigureAwait(false);
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
        if (expulsar)
        {
            await Anotar(estacion, TipoEventoEstacion.Expulsion, miembro.UsuarioId, new Dictionary<string, string> { ["motivo"] = estado.ToString() }, ct).ConfigureAwait(false);
            await _notificador.ExpulsarAsync(propietarioId, miembro.UsuarioId, estado == EstadoMiembro.Revocado ? "revocado" : "suspendido", ct).ConfigureAwait(false);
        }

        return ResultadoEstacion.Ok;
    }

    private async Task<(EstacionCompartida?, MiembroEstacion?)> ObtenerParAsync(string propietarioId, Guid miembroId, CancellationToken ct)
    {
        EstacionCompartida? estacion = string.IsNullOrWhiteSpace(propietarioId) ? null : await _repositorio.ObtenerPorPropietarioAsync(propietarioId, ct).ConfigureAwait(false);
        if (estacion is null)
        {
            return (null, null);
        }

        // Aislamiento: el miembro se busca SIEMPRE dentro de la estacion del propietario que llama.
        return (estacion, await _repositorio.ObtenerMiembroPorIdAsync(estacion.Id, miembroId, ct).ConfigureAwait(false));
    }

    private async Task<(InvitacionEstacion?, EstacionCompartida?)> LocalizarAsync(string codigo, CancellationToken ct)
    {
        string prefijo = GeneradorCodigoInvitacion.Prefijo(codigo);
        if (prefijo.Length == 0 || codigo.Length > 128)
        {
            return (null, null);
        }

        foreach (InvitacionEstacion candidata in await _repositorio.BuscarInvitacionesPorPrefijoAsync(prefijo, ct).ConfigureAwait(false))
        {
            if (GeneradorCodigoInvitacion.Verificar(codigo, candidata.Salt, candidata.HashCodigo))
            {
                return (candidata, await _repositorio.ObtenerAsync(candidata.EstacionId, ct).ConfigureAwait(false));
            }
        }

        return (null, null);
    }

    private Task Anotar(EstacionCompartida estacion, TipoEventoEstacion tipo, string? usuarioId, IReadOnlyDictionary<string, string>? detalle, CancellationToken ct)
        => _registro.AnotarAsync(estacion.Id, new EventoActividad(tipo, usuarioId, _reloj.GetUtcNow(), Detalle: detalle), ct);

    private async Task GuardarYSincronizarAsync(EstacionCompartida estacion, CancellationToken ct)
    {
        await _repositorio.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await SincronizarAsync(estacion, ct).ConfigureAwait(false);
    }

    private async Task SincronizarAsync(EstacionCompartida estacion, CancellationToken ct)
    {
        try
        {
            PoliticaEstacionDto politica = await ConstruirPoliticaAsync(estacion, ct).ConfigureAwait(false);
            await _notificador.PoliticaCambiadaAsync(estacion.PropietarioId, politica, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // La estacion de casa se pondra al dia al reconectar (la web reenvia la politica al conectarse el tunel).
            _logger?.LogWarning(ex, "No se pudo entregar la politica de la estacion {EstacionId}", estacion.Id);
        }
    }

    private static string CodigoEstado(EstadoInvitacion estado) => estado switch
    {
        EstadoInvitacion.Caducada => "invitacion_caducada",
        EstadoInvitacion.Agotada => "invitacion_agotada",
        EstadoInvitacion.Revocada => "invitacion_revocada",
        _ => "no_encontrado"
    };

    private static void ValidarUsuario(string usuarioId)
    {
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            throw new ArgumentException("El usuario no puede estar vacio.", nameof(usuarioId));
        }
    }
}

/// <summary>Resuelve los permisos y limites efectivos de un miembro (rol base o plantilla propia).</summary>
public static class ResolutorPermisos
{
    /// <summary>Resuelve permisos y limites: con plantilla, los de la plantilla (si cambia, se aplica a las siguientes ordenes); sin plantilla, los del rol y los del miembro.</summary>
    /// <param name="miembro">Miembro.</param>
    /// <param name="plantillas">Plantillas de la estacion.</param>
    /// <returns>Permisos y limites.</returns>
    public static (IReadOnlySet<PermisoEstacion> Permisos, LimitesOperador Limites) Resolver(MiembroEstacion miembro, IReadOnlyList<PlantillaRol> plantillas)
    {
        ArgumentNullException.ThrowIfNull(miembro);
        ArgumentNullException.ThrowIfNull(plantillas);
        PlantillaRol? plantilla = miembro.PlantillaId is null ? null : plantillas.FirstOrDefault(p => p.Id == miembro.PlantillaId);
        if (miembro.Rol == RolEstacion.Personalizado)
        {
            return plantilla is null
                ? (new HashSet<PermisoEstacion>(), LimitesOperador.Bloqueados)
                : (plantilla.ObtenerPermisos(), SerializadorLimites.Deserializar(plantilla.LimitesJson));
        }

        return (MatrizPermisos.PermisosBase(miembro.Rol), SerializadorLimites.Deserializar(miembro.LimitesJson));
    }
}

/// <summary>Resolucion de la zona horaria de la estacion con respaldo UTC.</summary>
public static class ZonaHorariaEstacion
{
    /// <summary>True si el identificador existe en el sistema.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>True si es valido.</returns>
    public static bool EsValida(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 64)
        {
            return false;
        }

        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }

    /// <summary>Resuelve la zona; si no existe, UTC.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>Zona.</returns>
    public static TimeZoneInfo Resolver(string? id)
    {
        try
        {
            return string.IsNullOrWhiteSpace(id) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
