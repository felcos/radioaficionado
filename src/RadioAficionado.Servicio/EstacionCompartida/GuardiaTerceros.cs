using System.Globalization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.EstacionCompartida;

/// <summary>Estado de la radio que necesita la guardia (frecuencia, modo, potencia y SWR actuales).</summary>
/// <param name="FrecuenciaHz">Frecuencia.</param>
/// <param name="Modo">Modo (texto del radio o del enumerado).</param>
/// <param name="PotenciaVatios">Potencia de salida.</param>
/// <param name="Swr">SWR (0 = no disponible).</param>
/// <param name="Transmitiendo">PTT activo.</param>
public sealed record EstadoRadioActual(long FrecuenciaHz, string Modo, double PotenciaVatios, double Swr, bool Transmitiendo);

/// <summary>Resultado de la guardia: o una respuesta definitiva (rechazo o atendido) o el comando saneado que debe ejecutarse.</summary>
/// <param name="Respuesta">Respuesta definitiva (si no es null, el comando no se ejecuta mas).</param>
/// <param name="Comando">Comando saneado que se ejecuta (identidad de PTT fijada por la estacion, potencia recortada...).</param>
public sealed record ResultadoGuardia(RespuestaRemotoRig? Respuesta, ComandoRemotoRig? Comando);

/// <summary>Guardia de las ordenes de terceros y del propietario sobre la estacion compartida.</summary>
public interface IGuardiaTerceros
{
    /// <summary>
    /// Autoriza una orden de una persona distinta del propietario: politica firmada, permiso del rol, turno, limites de licencia, cuotas y
    /// limite de ordenes por segundo. Un actor desconocido se rechaza siempre.
    /// </summary>
    /// <param name="comando">Comando recibido del relay.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoGuardia> AutorizarAsync(ComandoRemotoRig comando, CancellationToken ct = default);

    /// <summary>Atiende los comandos de turno del propietario (pedir, liberar y ceder) y le da prioridad cuando opera la radio.</summary>
    /// <param name="comando">Comando del propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Respuesta si el comando es de turno o de presencia; null si debe seguir su camino normal.</returns>
    Task<RespuestaRemotoRig?> AtenderPropietarioAsync(ComandoRemotoRig comando, CancellationToken ct = default);

    /// <summary>Se perdio el tunel con la web: todos los terceros pierden el turno.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AlPerderElTunelAsync(CancellationToken ct = default);
}

/// <summary>Elegibilidad de turno de la estacion: rol, licencia, cuotas, franja, aviso legal, corte y presencia del propietario.</summary>
public sealed class ElegibilidadTurnoEstacion : IElegibilidadTurno
{
    private readonly PoliticaEstacionLocal _politica;
    private readonly ContadoresCuotaEstacion _contadores;

    /// <summary>Crea la elegibilidad.</summary>
    /// <param name="politica">Politica local.</param>
    /// <param name="contadores">Contadores de cuota.</param>
    public ElegibilidadTurnoEstacion(PoliticaEstacionLocal politica, ContadoresCuotaEstacion contadores)
    {
        _politica = politica ?? throw new ArgumentNullException(nameof(politica));
        _contadores = contadores ?? throw new ArgumentNullException(nameof(contadores));
    }

    /// <inheritdoc />
    public ElegibilidadTurno Evaluar(string actorId, DateTimeOffset ahora)
    {
        if (!_politica.Habilitada)
        {
            return ElegibilidadTurno.No("estacion_no_disponible");
        }

        if (_politica.CorteActivo)
        {
            return ElegibilidadTurno.No("corte_activo");
        }

        if (!_politica.PropietarioPresente(ahora))
        {
            return ElegibilidadTurno.No("propietario_ausente");
        }

        MiembroEfectivo? m = _politica.ObtenerMiembro(actorId);
        if (m is null)
        {
            return ElegibilidadTurno.No("no_autorizado");
        }

        if (!m.Permisos.Contains(PermisoEstacion.Transmitir))
        {
            return ElegibilidadTurno.No(m.PendienteAprobacionLocal ? "aprobacion_pendiente" : "sin_permiso");
        }

        if (!m.AvisoLegalVigente)
        {
            return ElegibilidadTurno.No("aviso_legal_pendiente");
        }

        TimeZoneInfo zona = _politica.Zona;
        DateTime local = TimeZoneInfo.ConvertTime(ahora, zona).DateTime;
        if (m.Nivel is null)
        {
            return ElegibilidadTurno.No("sin_licencia");
        }

        if (m.LicenciaCaducaEn is { } caduca && caduca < DateOnly.FromDateTime(local))
        {
            return ElegibilidadTurno.No("licencia_caducada");
        }

        if (!m.LicenciaComprobada && !(_politica.Politica?.PermiteSinLicenciaComprobada ?? false))
        {
            return ElegibilidadTurno.No("licencia_no_comprobada");
        }

        if (m.Limites.Franjas.Count > 0 && !m.Limites.Franjas.Any(f => f.Contiene(local)))
        {
            return ElegibilidadTurno.No("fuera_de_franja");
        }

        if (_contadores.PrimeraAgotada(actorId, m.Limites.Cuotas, zona) is not null)
        {
            return ElegibilidadTurno.No("cuota_agotada");
        }

        return ElegibilidadTurno.Si;
    }

    /// <inheritdoc />
    public string? TitularDeReservaVigente(DateTimeOffset ahora) => _politica.TitularDeReservaVigente(ahora);

    /// <inheritdoc />
    public bool PropietarioPresente(DateTimeOffset ahora) => _politica.PropietarioPresente(ahora);
}

/// <summary>
/// Hace cumplir EN LA ESTACION DE CASA todo lo que un tercero puede o no puede hacer, sin confiar en la web: un actor que no este en la
/// politica firmada se rechaza aunque la web lo envie, y cada orden se valida contra el rol, el turno, la licencia y las cuotas.
/// </summary>
public sealed class GuardiaTerceros : IGuardiaTerceros
{
    private readonly PoliticaEstacionLocal _politica;
    private readonly IArbitroTurnos _arbitro;
    private readonly ContadoresCuotaEstacion _contadores;
    private readonly CalculadorLimitesEfectivos _calculador;
    private readonly Func<EstadoRadioActual?> _estadoRadio;
    private readonly LimitadorComandosRemotos _limitador;
    private readonly IAuditoriaRemota _auditoria;
    private readonly IRegistroActividadEstacion _registro;
    private readonly ICoordinadorPtt _coordinador;
    private readonly IElegibilidadTurno _elegibilidad;
    private readonly Func<string?> _propietario;
    private readonly TimeProvider _reloj;
    private readonly ILogger? _logger;
    private readonly HashSet<string> _conectados = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _conectadosDesde = new(StringComparer.Ordinal);

    /// <summary>Crea la guardia.</summary>
    /// <param name="politica">Politica local firmada.</param>
    /// <param name="arbitro">Arbitro de turnos.</param>
    /// <param name="elegibilidad">Elegibilidad.</param>
    /// <param name="contadores">Contadores de cuota.</param>
    /// <param name="calculador">Calculador de limites efectivos.</param>
    /// <param name="estadoRadio">Estado actual de la radio.</param>
    /// <param name="limitador">Limitador de ordenes por segundo (por persona).</param>
    /// <param name="auditoria">Auditoria de comandos remotos.</param>
    /// <param name="registro">Registro de actividad (cola hacia la web).</param>
    /// <param name="coordinador">Coordinador de PTT.</param>
    /// <param name="propietario">Identificador del propietario.</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    /// <param name="logger">Registro tecnico.</param>
    public GuardiaTerceros(
        PoliticaEstacionLocal politica,
        IArbitroTurnos arbitro,
        IElegibilidadTurno elegibilidad,
        ContadoresCuotaEstacion contadores,
        CalculadorLimitesEfectivos calculador,
        Func<EstadoRadioActual?> estadoRadio,
        LimitadorComandosRemotos limitador,
        IAuditoriaRemota auditoria,
        IRegistroActividadEstacion registro,
        ICoordinadorPtt coordinador,
        Func<string?> propietario,
        TimeProvider? reloj = null,
        ILogger? logger = null)
    {
        _politica = politica ?? throw new ArgumentNullException(nameof(politica));
        _arbitro = arbitro ?? throw new ArgumentNullException(nameof(arbitro));
        _elegibilidad = elegibilidad ?? throw new ArgumentNullException(nameof(elegibilidad));
        _contadores = contadores ?? throw new ArgumentNullException(nameof(contadores));
        _calculador = calculador ?? throw new ArgumentNullException(nameof(calculador));
        _estadoRadio = estadoRadio ?? throw new ArgumentNullException(nameof(estadoRadio));
        _limitador = limitador ?? throw new ArgumentNullException(nameof(limitador));
        _auditoria = auditoria ?? throw new ArgumentNullException(nameof(auditoria));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _propietario = propietario ?? throw new ArgumentNullException(nameof(propietario));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
        _coordinador.PttConcedido += AlConcederseElPtt;
    }

    /// <summary>
    /// El coordinador concedio el PTT de verdad: si es un tercero, empieza a consumir su cuota de transmision y se anota el inicio.
    /// </summary>
    /// <param name="remitente">Coordinador.</param>
    /// <param name="concesion">Cliente al que se concedio.</param>
    public void AlConcederseElPtt(object? remitente, ConcesionPtt concesion)
    {
        if (!concesion.Cliente.StartsWith(PrefijoClientePtt, StringComparison.Ordinal))
        {
            return;
        }

        string actor = concesion.Cliente[PrefijoClientePtt.Length..];
        if (string.IsNullOrWhiteSpace(actor)
            || string.Equals(actor, _propietario(), StringComparison.Ordinal)
            || string.Equals(actor, _politica.Politica?.PropietarioId, StringComparison.Ordinal))
        {
            return;
        }

        _contadores.IniciarTransmision(actor);
        _ = AnotarInicioSinFallarAsync(actor);
    }

    private async Task AnotarInicioSinFallarAsync(string actor)
    {
        try
        {
            await AnotarAsync(TipoEventoEstacion.TransmisionInicio, actor, _estadoRadio(), null, _reloj.GetUtcNow()).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo anotar el inicio de la transmision de {Actor}.", actor);
        }
    }

    /// <summary>Gestor de pares WebRTC (opcional): al expulsar, cortar o perder el tunel se cierra el audio de las personas afectadas.</summary>
    public GestorParesWebRtc? Pares { get; set; }

    /// <summary>Personas con la pantalla de la estacion abierta (para el tiempo conectado y las sesiones).</summary>
    /// <returns>Identificadores.</returns>
    public IReadOnlyList<string> Conectados()
    {
        lock (_conectados)
        {
            return _conectados.ToList();
        }
    }

    /// <summary>Suma el tiempo conectado de las personas en pantalla (se llama una vez por segundo).</summary>
    /// <param name="intervalo">Tiempo transcurrido.</param>
    public void AcumularConexion(TimeSpan intervalo)
    {
        string[] lista;
        lock (_conectados)
        {
            lista = _conectados.ToArray();
        }

        foreach (string actor in lista)
        {
            _contadores.SumarConexion(actor, intervalo, _politica.Zona);
        }
    }

    /// <inheritdoc />
    public async Task<ResultadoGuardia> AutorizarAsync(ComandoRemotoRig comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        string actor = comando.ActorId ?? string.Empty;
        string accion = Enum.IsDefined(comando.Tipo) ? comando.Tipo.ToString() : "Desconocido";
        DateTimeOffset ahora = _reloj.GetUtcNow();

        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 64)
        {
            return await RechazarAsync(comando, actor, accion, 403, "no_autorizado", "actor no valido", ahora).ConfigureAwait(false);
        }

        if (!_politica.Habilitada)
        {
            return await RechazarAsync(comando, actor, accion, 503, "estacion_no_compartida", "uso compartido desactivado", ahora).ConfigureAwait(false);
        }

        MiembroEfectivo? m = _politica.ObtenerMiembro(actor);
        if (m is null)
        {
            // Actor desconocido, bloqueado, suspendido o caducado: se rechaza aunque la web lo envie.
            return await RechazarAsync(comando, actor, accion, 403, "no_autorizado", "actor fuera de la politica", ahora).ConfigureAwait(false);
        }

        ClaseOrdenEstacion clase = MatrizPermisos.Clasificar(comando.Tipo);
        PermisoEstacion? permiso = MatrizPermisos.PermisoNecesario(clase);
        if (permiso is null)
        {
            return await RechazarAsync(comando, actor, accion, 403, "solo_propietario", "orden reservada al propietario", ahora).ConfigureAwait(false);
        }

        if (!m.Permisos.Contains(permiso.Value))
        {
            string motivo = m.PendienteAprobacionLocal ? "aprobacion_pendiente" : "sin_permiso";
            return await RechazarAsync(comando, actor, accion, 403, motivo, "permiso del rol insuficiente", ahora).ConfigureAwait(false);
        }

        if (_politica.CorteActivo)
        {
            return await RechazarAsync(comando, actor, accion, 503, "corte_activo", "corte general", ahora).ConfigureAwait(false);
        }

        if (clase != ClaseOrdenEstacion.Estado && !_politica.PropietarioPresente(ahora))
        {
            return await RechazarAsync(comando, actor, accion, 503, "propietario_ausente", "propietario ausente en modo estricto", ahora).ConfigureAwait(false);
        }

        if (comando.Tipo != TipoComandoRig.LatidoPtt && !_limitador.Permitir("estacion:" + actor))
        {
            return await RechazarAsync(comando, actor, accion, 429, "demasiados_comandos", "limite de ordenes por segundo", ahora).ConfigureAwait(false);
        }

        // ---- Estado y conexion ----
        if (comando.Tipo is TipoComandoRig.ObtenerEstado or TipoComandoRig.ObtenerEstadoEstacion)
        {
            await MarcarConectadoAsync(actor, ahora).ConfigureAwait(false);
            return Final(comando, RespuestaRemotoRig.Exito(comando.Id));
        }

        // ---- Turnos ----
        if (clase == ClaseOrdenEstacion.Turno)
        {
            return await AtenderTurnoAsync(comando, actor, accion, m, ahora, ct).ConfigureAwait(false);
        }

        // ---- Ordenes sobre la radio: solo el titular del turno ----
        if (!_arbitro.EsTitular(actor))
        {
            return await RechazarAsync(comando, actor, accion, 409, "no_es_titular", "orden sin turno", ahora).ConfigureAwait(false);
        }

        EstadoRadioActual? radio = _estadoRadio();
        return clase switch
        {
            ClaseOrdenEstacion.Frecuencia => await ValidarFrecuenciaAsync(comando, actor, accion, m, radio, ahora).ConfigureAwait(false),
            ClaseOrdenEstacion.Modo => await ValidarModoAsync(comando, actor, accion, m, radio, ahora).ConfigureAwait(false),
            ClaseOrdenEstacion.Potencia => await ValidarPotenciaAsync(comando, actor, accion, m, radio, ahora).ConfigureAwait(false),
            ClaseOrdenEstacion.Ptt => await ValidarPttAsync(comando, actor, accion, m, radio, ahora).ConfigureAwait(false),
            _ => await RechazarAsync(comando, actor, accion, 403, "solo_propietario", "orden no permitida", ahora).ConfigureAwait(false)
        };
    }

    /// <inheritdoc />
    public async Task<RespuestaRemotoRig?> AtenderPropietarioAsync(ComandoRemotoRig comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        string propietario = comando.UsuarioId;
        switch (comando.Tipo)
        {
            case TipoComandoRig.PresenciaPropietario:
                _politica.RegistrarPresencia();
                return RespuestaRemotoRig.Exito(comando.Id);

            case TipoComandoRig.PedirTurno:
            {
                RespuestaTurno r = await _arbitro.PedirAsync(propietario, ct).ConfigureAwait(false);
                return RespuestaTurnoADto(comando.Id, r);
            }

            case TipoComandoRig.LiberarTurno:
            {
                RespuestaTurno r = await _arbitro.LiberarAsync(propietario, ct).ConfigureAwait(false);
                return RespuestaTurnoADto(comando.Id, r);
            }

            case TipoComandoRig.CederTurno:
            {
                string destino = comando.Payload.TryGetValue("destinoId", out string? d) ? d : string.Empty;
                RespuestaTurno r = await _arbitro.CederAsync(propietario, destino, ct).ConfigureAwait(false);
                return RespuestaTurnoADto(comando.Id, r);
            }

            case TipoComandoRig.CorteGeneral:
            {
                // El corte de la web llega tambien por la politica; este comando lo hace efectivo al instante. El corte LOCAL solo lo
                // pone o quita la API local del PC de casa.
                bool activo = comando.Payload.TryGetValue("activo", out string? a) && string.Equals(a, "true", StringComparison.OrdinalIgnoreCase);
                if (activo)
                {
                    await CortarTodoAsync(ct).ConfigureAwait(false);
                }

                return RespuestaRemotoRig.Exito(comando.Id);
            }

            case TipoComandoRig.ExpulsarMiembro:
            {
                string miembro = comando.Payload.TryGetValue("miembroId", out string? mi) ? mi : string.Empty;
                if (string.IsNullOrWhiteSpace(miembro) || miembro.Length > 64)
                {
                    return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, "Miembro no valido.", "peticion_invalida");
                }

                await ExpulsarAsync(miembro, ct).ConfigureAwait(false);
                return RespuestaRemotoRig.Exito(comando.Id);
            }

            case TipoComandoRig.SincronizarPolitica:
            {
                if (!comando.Payload.TryGetValue("politica", out string? json) || json.Length > 512 * 1024)
                {
                    return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, "Politica no valida.", "peticion_invalida");
                }

                PoliticaEstacionDto? politica;
                try
                {
                    politica = System.Text.Json.JsonSerializer.Deserialize<PoliticaEstacionDto>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
                }
                catch (System.Text.Json.JsonException)
                {
                    return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, "Politica no valida.", "peticion_invalida");
                }

                if (politica is null || !_politica.AplicarPolitica(politica))
                {
                    return RespuestaRemotoRig.ErrorConCodigo(comando.Id, 409, "Politica rechazada.", "politica_rechazada");
                }

                // Si la politica ya no admite a alguien (o hay corte), se le quita el turno al instante.
                await RevalidarTurnosAsync(ct).ConfigureAwait(false);
                return RespuestaRemotoRig.Exito(comando.Id);
            }

            case TipoComandoRig.CambiarFrecuencia:
            case TipoComandoRig.CambiarBanda:
            case TipoComandoRig.CambiarModo:
            case TipoComandoRig.CambiarPotencia:
                // El propietario tiene prioridad absoluta: si un tercero tiene el turno, se lo quita (aviso "el propietario ha tomado la radio").
                if (_arbitro is ArbitroTurnosEstacion arbitro && arbitro.HayTerceros)
                {
                    await arbitro.PropietarioTomaLaRadioAsync(ct).ConfigureAwait(false);
                }

                return null;

            case TipoComandoRig.CambiarPtt:
                if (_arbitro is ArbitroTurnosEstacion a2 && a2.HayTerceros
                    && comando.Payload.TryGetValue(comando.Payload.ContainsKey("valor") ? "valor" : "Activar", out string? v)
                    && bool.TryParse(v, out bool activar) && activar)
                {
                    await a2.PropietarioTomaLaRadioAsync(ct).ConfigureAwait(false);
                }

                return null;

            default:
                return null;
        }
    }

    /// <inheritdoc />
    public async Task AlPerderElTunelAsync(CancellationToken ct = default)
    {
        await _arbitro.ExpulsarATodosAsync(MotivoFinTurno.ConexionPerdida, ct).ConfigureAwait(false);
        if (Pares is not null)
        {
            await Pares.CerrarInvitadosAsync().ConfigureAwait(false);
        }

        lock (_conectados)
        {
            _conectados.Clear();
            _conectadosDesde.Clear();
        }
    }

    /// <summary>Corta todo: libera el PTT y expulsa a todos los terceros (corte general).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task CortarTodoAsync(CancellationToken ct = default)
    {
        await _arbitro.ExpulsarATodosAsync(MotivoFinTurno.Corte, ct).ConfigureAwait(false);
        await _coordinador.LiberarRemotosAsync(MotivoLiberacionPtt.Forzada, ct).ConfigureAwait(false);
        if (Pares is not null)
        {
            await Pares.CerrarInvitadosAsync().ConfigureAwait(false);
        }

        await AnotarAsync(TipoEventoEstacion.CorteGeneral, _propietario(), null, null, ahora: _reloj.GetUtcNow()).ConfigureAwait(false);
    }

    /// <summary>Expulsa a una persona (revocacion, suspension o bloqueo): pierde el turno y se suelta su PTT.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task ExpulsarAsync(string usuarioId, CancellationToken ct = default)
    {
        await _arbitro.ExpulsarAsync(usuarioId, MotivoFinTurno.Expulsado, ct).ConfigureAwait(false);
        await _coordinador.LiberarAsync(ClientePtt(usuarioId), forzar: true, ct).ConfigureAwait(false);
        if (Pares is not null)
        {
            await Pares.CerrarDePersonaAsync(usuarioId).ConfigureAwait(false);
        }

        lock (_conectados)
        {
            _conectados.Remove(usuarioId);
            _conectadosDesde.Remove(usuarioId);
        }

        await AnotarAsync(TipoEventoEstacion.Expulsion, usuarioId, null, null, ahora: _reloj.GetUtcNow()).ConfigureAwait(false);
    }

    /// <summary>Revalida el turno del titular y de la cola tras un cambio de politica (limites nuevos, miembro revocado o corte).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task RevalidarTurnosAsync(CancellationToken ct = default)
    {
        if (_arbitro is ArbitroTurnosEstacion a)
        {
            await a.ProcesarTemporizadoresAsync(ct).ConfigureAwait(false);
        }

        EstadoTurno estado = _arbitro.Estado;
        if (estado.Titular is { } titular && titular != _propietario())
        {
            // Si el nuevo limite ya esta infringido (banda ya no permitida), se libera el PTT y se avisa.
            EstadoRadioActual? radio = _estadoRadio();
            MiembroEfectivo? m = _politica.ObtenerMiembro(titular);
            if (m is not null && radio is not null && radio.Transmitiendo)
            {
                ResultadoValidacionOrden r = ValidarEstado(m, radio, null, _reloj.GetUtcNow());
                if (!r.Permitida)
                {
                    await _arbitro.ExpulsarAsync(titular, MotivoFinTurno.LimiteInfringido, ct).ConfigureAwait(false);
                    await AnotarAsync(TipoEventoEstacion.OrdenDenegada, titular, radio, null, ahora: _reloj.GetUtcNow(), detalle: new Dictionary<string, string> { ["motivo"] = Codigo(r.Motivo) }).ConfigureAwait(false);
                }
            }
        }
    }

    // ---------------- turnos ----------------

    private async Task<ResultadoGuardia> AtenderTurnoAsync(ComandoRemotoRig comando, string actor, string accion, MiembroEfectivo m, DateTimeOffset ahora, CancellationToken ct)
    {
        switch (comando.Tipo)
        {
            case TipoComandoRig.PedirTurno:
            {
                await AnotarAsync(TipoEventoEstacion.TurnoPedido, actor, null, null, ahora: ahora).ConfigureAwait(false);
                await MarcarConectadoAsync(actor, ahora).ConfigureAwait(false);
                RespuestaTurno r = await _arbitro.PedirAsync(actor, ct).ConfigureAwait(false);
                _auditoria.Registrar(actor, accion, r.CodigoHttp == 200 ? "ok" : "rechazado", r.CodigoHttp, r.Motivo);
                return Final(comando, RespuestaTurnoADto(comando.Id, r));
            }

            case TipoComandoRig.LiberarTurno:
            {
                RespuestaTurno r = await _arbitro.LiberarAsync(actor, ct).ConfigureAwait(false);
                _auditoria.Registrar(actor, accion, "ok", 200, string.Empty);
                return Final(comando, RespuestaTurnoADto(comando.Id, r));
            }

            case TipoComandoRig.CederTurno:
            {
                string destino = comando.Payload.TryGetValue("destinoId", out string? d) ? d : string.Empty;
                if (string.IsNullOrWhiteSpace(destino) || destino.Length > 64)
                {
                    return Final(comando, RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, "Destino no valido.", "peticion_invalida"));
                }

                RespuestaTurno r = await _arbitro.CederAsync(actor, destino, ct).ConfigureAwait(false);
                if (r.Resultado == ResultadoTurno.Concedido)
                {
                    await AnotarAsync(TipoEventoEstacion.TurnoConcedido, destino, null, null, ahora: ahora, detalle: new Dictionary<string, string> { ["cedido_por"] = actor }).ConfigureAwait(false);
                }

                _auditoria.Registrar(actor, accion, r.CodigoHttp == 200 ? "ok" : "rechazado", r.CodigoHttp, r.Motivo);
                return Final(comando, RespuestaTurnoADto(comando.Id, r));
            }

            case TipoComandoRig.ClienteDesconectado:
            {
                lock (_conectados)
                {
                    if (_conectadosDesde.Remove(actor, out DateTimeOffset desde))
                    {
                        _contadores.SumarConexion(actor, ahora - desde, _politica.Zona);
                    }

                    _conectados.Remove(actor);
                }

                await _arbitro.ExpulsarAsync(actor, MotivoFinTurno.ConexionPerdida, ct).ConfigureAwait(false);
                await _coordinador.ClienteDesconectadoAsync(ClientePtt(actor), ct).ConfigureAwait(false);
                await AnotarAsync(TipoEventoEstacion.SesionSalida, actor, null, null, ahora: ahora).ConfigureAwait(false);
                return Final(comando, RespuestaRemotoRig.Exito(comando.Id));
            }

            case TipoComandoRig.LatidoPtt:
                if (!_arbitro.EsTitular(actor))
                {
                    return Final(comando, RespuestaRemotoRig.ErrorConCodigo(comando.Id, 409, "Sin turno.", "no_es_titular"));
                }

                _coordinador.RegistrarLatido(ClientePtt(actor));
                return Final(comando, RespuestaRemotoRig.Exito(comando.Id));

            default:
                return Final(comando, RespuestaRemotoRig.ErrorConCodigo(comando.Id, 400, "Tipo de comando no soportado.", "comando_no_soportado"));
        }
    }

    private async Task MarcarConectadoAsync(string actor, DateTimeOffset ahora)
    {
        bool nuevo;
        lock (_conectados)
        {
            nuevo = _conectados.Add(actor);
            if (nuevo)
            {
                _conectadosDesde[actor] = ahora;
            }
        }

        if (nuevo)
        {
            _contadores.RegistrarSesion(actor, _politica.Zona);
            await AnotarAsync(TipoEventoEstacion.SesionEntrada, actor, null, null, ahora: ahora).ConfigureAwait(false);
        }
    }

    // ---------------- validaciones de ordenes ----------------

    private async Task<ResultadoGuardia> ValidarFrecuenciaAsync(ComandoRemotoRig comando, string actor, string accion, MiembroEfectivo m, EstadoRadioActual? radio, DateTimeOffset ahora)
    {
        if (!TryLeerLong(comando, "valor", out long hz) || hz <= 0 || hz > 100_000_000_000L)
        {
            return await RechazarAsync(comando, actor, accion, 400, "peticion_invalida", "frecuencia no valida", ahora).ConfigureAwait(false);
        }

        string modoActual = radio?.Modo ?? string.Empty;
        ResultadoValidacionOrden r = ValidarOrden(m, hz, modoActual, null, ahora);
        if (!r.Permitida)
        {
            return await RechazarAsync(comando, actor, accion, 403, Codigo(r.Motivo), r.Detalle, ahora, radio, hz).ConfigureAwait(false);
        }

        return await AceptarAsync(comando, actor, accion, ahora, radio, hz, null, null).ConfigureAwait(false);
    }

    private async Task<ResultadoGuardia> ValidarModoAsync(ComandoRemotoRig comando, string actor, string accion, MiembroEfectivo m, EstadoRadioActual? radio, DateTimeOffset ahora)
    {
        string modo = comando.Payload.TryGetValue("valor", out string? v) ? v : string.Empty;
        if (modo.Length is 0 or > 12 || !modo.All(char.IsLetterOrDigit))
        {
            return await RechazarAsync(comando, actor, accion, 400, "peticion_invalida", "modo no valido", ahora).ConfigureAwait(false);
        }

        long hz = radio?.FrecuenciaHz ?? 0;
        ResultadoValidacionOrden r = ValidarOrden(m, hz, modo, null, ahora);
        if (!r.Permitida)
        {
            return await RechazarAsync(comando, actor, accion, 403, Codigo(r.Motivo), r.Detalle, ahora, radio, null, modo).ConfigureAwait(false);
        }

        return await AceptarAsync(comando, actor, accion, ahora, radio, null, modo, null).ConfigureAwait(false);
    }

    private async Task<ResultadoGuardia> ValidarPotenciaAsync(ComandoRemotoRig comando, string actor, string accion, MiembroEfectivo m, EstadoRadioActual? radio, DateTimeOffset ahora)
    {
        if (!TryLeerDouble(comando, "valor", out double vatios))
        {
            return await RechazarAsync(comando, actor, accion, 400, "peticion_invalida", "potencia no valida", ahora).ConfigureAwait(false);
        }

        ResultadoValidacionOrden r = ValidarOrden(m, radio?.FrecuenciaHz ?? 0, radio?.Modo ?? string.Empty, vatios, ahora);
        if (!r.Permitida)
        {
            return await RechazarAsync(comando, actor, accion, 403, Codigo(r.Motivo), r.Detalle, ahora, radio, null, null, vatios).ConfigureAwait(false);
        }

        // Si el propietario eligio recortar, la orden se ejecuta con el maximo permitido.
        double efectiva = r.PotenciaAjustada ?? vatios;
        Dictionary<string, string> payload = new(comando.Payload, StringComparer.Ordinal) { ["valor"] = efectiva.ToString("0.###", CultureInfo.InvariantCulture) };
        return await AceptarAsync(comando with { Payload = payload }, actor, accion, ahora, radio, null, null, efectiva).ConfigureAwait(false);
    }

    private async Task<ResultadoGuardia> ValidarPttAsync(ComandoRemotoRig comando, string actor, string accion, MiembroEfectivo m, EstadoRadioActual? radio, DateTimeOffset ahora)
    {
        string clave = comando.Payload.ContainsKey("valor") ? "valor" : "Activar";
        bool activar = comando.Payload.TryGetValue(clave, out string? v) && bool.TryParse(v, out bool b) && b;
        Dictionary<string, string> payload = new(comando.Payload, StringComparer.Ordinal);
        payload["clienteId"] = ClientePtt(actor);
        payload.Remove("forzar");
        ComandoRemotoRig saneado = comando with { Payload = payload };
        if (!activar)
        {
            // Soltar el PTT es siempre seguro.
            return await AceptarAsync(saneado, actor, accion, ahora, radio, null, null, null, registrar: false).ConfigureAwait(false);
        }

        if (radio is null)
        {
            return await RechazarAsync(comando, actor, accion, 503, "radio_no_disponible", "sin estado de la radio", ahora).ConfigureAwait(false);
        }

        ResultadoValidacionOrden r = ValidarEstado(m, radio, radio.PotenciaVatios > 0 ? radio.PotenciaVatios : null, ahora);
        if (!r.Permitida)
        {
            return await RechazarAsync(comando, actor, accion, 403, Codigo(r.Motivo), r.Detalle, ahora, radio).ConfigureAwait(false);
        }

        if (_contadores.PrimeraAgotada(actor, m.Limites.Cuotas, _politica.Zona) is not null)
        {
            return await RechazarAsync(comando, actor, accion, 429, "cuota_agotada", "cuota agotada", ahora, radio).ConfigureAwait(false);
        }

        // El contador de cuota y el registro de inicio de transmision NO se activan aqui: la orden solo esta aceptada, el PTT aun puede
        // denegarse (OcupadoPorOtro, SinRadio, Bloqueado, Error). Se activan en AlConcederseElPtt, cuando el coordinador lo concede de verdad.
        return await AceptarAsync(saneado, actor, accion, ahora, radio, null, null, null, registrar: false).ConfigureAwait(false);
    }

    private ResultadoValidacionOrden ValidarOrden(MiembroEfectivo m, long frecuenciaHz, string modoTexto, double? potencia, DateTimeOffset ahora)
    {
        if (frecuenciaHz <= 0)
        {
            // Sin frecuencia conocida no se puede comprobar la licencia: se rechaza (nunca se abre por defecto).
            return ResultadoValidacionOrden.No(MotivoDenegacion.FueraDeBanda, "estado de la radio desconocido");
        }

        if (!TryModo(modoTexto, out ModoOperacion modo))
        {
            return ResultadoValidacionOrden.No(MotivoDenegacion.ModoNoPermitido, "modo desconocido");
        }

        if (string.IsNullOrWhiteSpace(m.Indicativo) && !(_politica.Politica?.PermiteSinLicenciaComprobada ?? false))
        {
            // Sin indicativo no se puede saber el pais ni la licencia: se falla cerrado (antes se validaba con un indicativo ficticio de Espana).
            return ResultadoValidacionOrden.No(MotivoDenegacion.LicenciaNoComprobada, "miembro sin indicativo");
        }

        return _calculador.Validar(
            new DatosOperador(string.IsNullOrWhiteSpace(m.Indicativo) ? "EA0AAA" : m.Indicativo, m.Pais, m.Nivel, RegionDeLaEstacion(), m.LicenciaCaducaEn, m.LicenciaComprobada),
            m.Limites,
            null,
            Frecuencia.DesdeHz(frecuenciaHz),
            modo,
            potencia,
            ahora,
            _politica.Zona,
            _politica.Politica?.PermiteSinLicenciaComprobada ?? false);
    }

    private ResultadoValidacionOrden ValidarEstado(MiembroEfectivo m, EstadoRadioActual radio, double? potencia, DateTimeOffset ahora)
        => ValidarOrden(m, radio.FrecuenciaHz, radio.Modo, potencia, ahora);

    private RegionItu RegionDeLaEstacion()
        => (_politica.Politica?.RegionItu ?? 1) switch
        {
            2 => RegionItu.Region2,
            3 => RegionItu.Region3,
            _ => RegionItu.Region1
        };

    // ---------------- respuestas y registro ----------------

    private async Task<ResultadoGuardia> RechazarAsync(ComandoRemotoRig comando, string actor, string accion, int http, string codigo, string detalle, DateTimeOffset ahora, EstadoRadioActual? radio = null, long? frecuenciaHz = null, string? modo = null, double? potencia = null)
    {
        _auditoria.Registrar(string.IsNullOrWhiteSpace(actor) ? "(desconocido)" : actor, accion, "rechazado", http, codigo);
        if (_politica.Politica is { } p && !string.IsNullOrWhiteSpace(actor) && actor.Length <= 64)
        {
            long? hz = frecuenciaHz ?? radio?.FrecuenciaHz;
            await _registro.AnotarAsync(p.EstacionId, new EventoActividad(TipoEventoEstacion.OrdenDenegada, actor, ahora,
                Banda: hz is { } f && f > 0 ? Frecuencia.DesdeHz(f).ObtenerBanda()?.ToString() : null,
                Modo: modo ?? radio?.Modo,
                FrecuenciaHz: hz,
                PotenciaW: potencia is { } w ? (decimal)w : null,
                Detalle: new Dictionary<string, string> { ["orden"] = accion, ["motivo"] = codigo })).ConfigureAwait(false);
        }

        string mensaje = http == 403 ? "No autorizado." : http == 429 ? "Limite alcanzado." : http == 503 ? "Estacion no disponible." : "Orden rechazada.";
        return Final(comando, RespuestaRemotoRig.ErrorConCodigo(comando.Id, http, mensaje, codigo));
    }

    private async Task<ResultadoGuardia> AceptarAsync(ComandoRemotoRig comando, string actor, string accion, DateTimeOffset ahora, EstadoRadioActual? radio, long? hz, string? modo, double? potencia, bool registrar = true)
    {
        _arbitro.RegistrarActividad(actor);
        if (registrar && _politica.Politica is { } p)
        {
            long? f = hz ?? radio?.FrecuenciaHz;
            await _registro.AnotarAsync(p.EstacionId, new EventoActividad(TipoEventoEstacion.OrdenAceptada, actor, ahora,
                Banda: f is { } x && x > 0 ? Frecuencia.DesdeHz(x).ObtenerBanda()?.ToString() : null,
                Modo: modo ?? radio?.Modo,
                FrecuenciaHz: f,
                PotenciaW: potencia is { } w ? (decimal)w : null,
                Detalle: new Dictionary<string, string> { ["orden"] = accion })).ConfigureAwait(false);
        }

        return new ResultadoGuardia(null, comando);
    }

    private Task AnotarAsync(TipoEventoEstacion tipo, string? actor, EstadoRadioActual? radio, string? modo, DateTimeOffset ahora, Dictionary<string, string>? detalle = null)
    {
        if (_politica.Politica is not { } p)
        {
            return Task.CompletedTask;
        }

        long? hz = radio?.FrecuenciaHz;
        return _registro.AnotarAsync(p.EstacionId, new EventoActividad(tipo, actor, ahora,
            Banda: hz is { } f && f > 0 ? Frecuencia.DesdeHz(f).ObtenerBanda()?.ToString() : null,
            Modo: radio?.Modo,
            FrecuenciaHz: hz,
            PotenciaW: radio is { PotenciaVatios: > 0 } ? (decimal)radio.PotenciaVatios : null,
            Detalle: detalle));
    }

    private static ResultadoGuardia Final(ComandoRemotoRig comando, RespuestaRemotoRig respuesta) => new(respuesta, comando);

    /// <summary>Convierte la respuesta del arbitro en la respuesta del contrato de errores.</summary>
    /// <param name="comandoId">Comando.</param>
    /// <param name="r">Respuesta del arbitro.</param>
    /// <returns>Respuesta del relay.</returns>
    public static RespuestaRemotoRig RespuestaTurnoADto(Guid comandoId, RespuestaTurno r)
    {
        Dictionary<string, string> datos = new()
        {
            ["resultado"] = r.Resultado.ToString(),
            ["posicion"] = r.Posicion.ToString(CultureInfo.InvariantCulture),
            ["titular"] = r.Titular ?? string.Empty,
            ["turnoMaximoSegundos"] = r.TiempoMaximoSegundos.ToString(CultureInfo.InvariantCulture)
        };
        return r.Resultado is ResultadoTurno.Concedido or ResultadoTurno.YaEsTitular
            ? RespuestaRemotoRig.Exito(comandoId, datos)
            : new RespuestaRemotoRig(comandoId, false, r.Motivo, datos, DateTime.UtcNow, r.CodigoHttp, r.Motivo);
    }

    /// <summary>Identidad del PTT de una persona ante el coordinador (la fija la estacion, no la web).</summary>
    /// <param name="actorId">Persona.</param>
    /// <returns>Identificador de cliente de PTT.</returns>
    public static string ClientePtt(string actorId) => PrefijoClientePtt + actorId;

    private const string PrefijoClientePtt = "web:";

    private static string Codigo(MotivoDenegacion motivo) => motivo switch
    {
        MotivoDenegacion.SinLicenciaDeclarada => "sin_licencia",
        MotivoDenegacion.LicenciaCaducada => "licencia_caducada",
        MotivoDenegacion.LicenciaNoComprobada => "licencia_no_comprobada",
        MotivoDenegacion.FueraDeBanda => "fuera_de_banda",
        MotivoDenegacion.ModoNoPermitido => "modo_no_permitido",
        MotivoDenegacion.PotenciaExcedida => "potencia_excedida",
        MotivoDenegacion.FueraDeFranja => "fuera_de_franja",
        MotivoDenegacion.LicenciaInsuficiente => "licencia_insuficiente",
        MotivoDenegacion.LicenciaNoValida => "licencia_no_valida",
        _ => "no_autorizado"
    };

    private static bool TryModo(string texto, out ModoOperacion modo)
    {
        modo = default;
        if (string.IsNullOrWhiteSpace(texto) || texto.Length > 12)
        {
            return false;
        }

        if (Enum.TryParse(texto, ignoreCase: true, out ModoOperacion directo) && Enum.IsDefined(directo))
        {
            modo = directo;
            return true;
        }

        try
        {
            modo = Nativo.Rig.MapeadorModos.DesdeRigctld(texto).Modo;
            return Enum.IsDefined(modo);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return false;
        }
    }

    private static bool TryLeerLong(ComandoRemotoRig c, string clave, out long valor)
    {
        valor = 0;
        return c.Payload.TryGetValue(clave, out string? t) && long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out valor);
    }

    private static bool TryLeerDouble(ComandoRemotoRig c, string clave, out double valor)
    {
        valor = 0;
        return c.Payload.TryGetValue(clave, out string? t) && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out valor)
            && !double.IsNaN(valor) && !double.IsInfinity(valor);
    }
}
