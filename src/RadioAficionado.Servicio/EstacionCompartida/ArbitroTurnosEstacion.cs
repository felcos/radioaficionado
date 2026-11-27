using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Estaciones;

namespace RadioAficionado.Servicio.EstacionCompartida;

/// <summary>
/// Arbitro de turnos de transmision de la estacion: UN titular a la vez, cola de espera, tiempo maximo por turno, liberacion por inactividad,
/// reservas con prioridad y prioridad absoluta del propietario. Decide el turno; la ejecucion y la vigilancia del PTT (180 s) siguen siendo
/// de <c>ICoordinadorPtt</c>, a quien este arbitro ordena soltar el PTT cada vez que un turno termina.
/// </summary>
/// <remarks>
/// <para>Toda transicion se hace bajo un candado asincrono: ningun numero de peticiones simultaneas puede dejar a dos titulares. Los eventos
/// se emiten despues de soltar el candado (los manejadores pueden volver a llamar al arbitro).</para>
/// <para>Convencion: el propietario se identifica con su <c>UsuarioId</c>; no tiene tiempo maximo ni inactividad y su turno suspende a cualquier
/// tercero, que queda el primero de la cola.</para>
/// </remarks>
public sealed class ArbitroTurnosEstacion : IArbitroTurnos
{
    private static readonly string[] _motivosTransitorios = ["estacion_no_disponible", "corte_activo", "propietario_ausente"];

    /// <summary>Tiempo que se espera al titular de una reserva antes de dar su franja libre al siguiente de la cola.</summary>
    public static readonly TimeSpan GraciaDeReserva = TimeSpan.FromSeconds(120);

    private readonly Func<string?> _propietario;
    private readonly IElegibilidadTurno _elegibilidad;
    private readonly Func<string, CancellationToken, Task> _liberarPtt;
    private readonly Func<(TimeSpan TurnoMaximo, TimeSpan Inactividad)> _tiempos;
    private readonly TimeProvider _reloj;
    private readonly ILogger? _logger;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private readonly List<string> _cola = new();
    private string? _titular;
    private DateTimeOffset? _titularDesde;
    private long _ultimaActividadTicks;
    private string? _reservaActual;
    private DateTimeOffset _reservaVistaDesde;

    /// <inheritdoc />
    public event EventHandler<CambioTurno>? TurnoCambiado;

    /// <summary>Crea el arbitro.</summary>
    /// <param name="propietario">Identificador del propietario de la estacion (null si aun no se conoce).</param>
    /// <param name="elegibilidad">Reglas de elegibilidad y reservas.</param>
    /// <param name="liberarPtt">Suelta el PTT de una persona (ordena a <c>ICoordinadorPtt</c>).</param>
    /// <param name="tiempos">Tiempo maximo de turno e inactividad (de la politica).</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    /// <param name="logger">Registro tecnico.</param>
    public ArbitroTurnosEstacion(
        Func<string?> propietario,
        IElegibilidadTurno elegibilidad,
        Func<string, CancellationToken, Task> liberarPtt,
        Func<(TimeSpan TurnoMaximo, TimeSpan Inactividad)> tiempos,
        TimeProvider? reloj = null,
        ILogger? logger = null)
    {
        _propietario = propietario ?? throw new ArgumentNullException(nameof(propietario));
        _elegibilidad = elegibilidad ?? throw new ArgumentNullException(nameof(elegibilidad));
        _liberarPtt = liberarPtt ?? throw new ArgumentNullException(nameof(liberarPtt));
        _tiempos = tiempos ?? throw new ArgumentNullException(nameof(tiempos));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    /// <inheritdoc />
    public EstadoTurno Estado
    {
        get
        {
            lock (_cola)
            {
                (TimeSpan max, _) = _tiempos();
                string? titular = Volatile.Read(ref _titular);
                bool propietarioTitular = titular is not null && titular == _propietario();
                DateTimeOffset? desde = _titularDesde;
                return new EstadoTurno(titular, desde, desde is null || propietarioTitular ? null : desde + max, _cola.ToList(), propietarioTitular);
            }
        }
    }

    /// <inheritdoc />
    public bool EsTitular(string actorId)
        => !string.IsNullOrWhiteSpace(actorId) && string.Equals(Volatile.Read(ref _titular), actorId, StringComparison.Ordinal);

    /// <inheritdoc />
    public void RegistrarActividad(string actorId)
    {
        if (EsTitular(actorId))
        {
            Interlocked.Exchange(ref _ultimaActividadTicks, _reloj.GetUtcNow().UtcTicks);
        }
    }

    /// <inheritdoc />
    public Task<RespuestaTurno> PedirAsync(string actorId, CancellationToken ct = default)
    {
        ValidarActor(actorId);
        return ConCandadoAsync(async salida =>
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            if (string.Equals(actorId, _propietario(), StringComparison.Ordinal))
            {
                return await PropietarioTomaAsync(actorId, ahora, salida).ConfigureAwait(false);
            }

            ElegibilidadTurno e = _elegibilidad.Evaluar(actorId, ahora);
            if (!e.Permitido)
            {
                return new RespuestaTurno(_motivosTransitorios.Contains(e.Motivo) ? ResultadoTurno.NoDisponible : ResultadoTurno.Rechazado, 0, _titular, e.Motivo);
            }

            if (string.Equals(_titular, actorId, StringComparison.Ordinal))
            {
                return new RespuestaTurno(ResultadoTurno.YaEsTitular, 0, _titular, string.Empty, (int)_tiempos().TurnoMaximo.TotalSeconds);
            }

            int posicion = _cola.IndexOf(actorId);
            if (posicion >= 0)
            {
                return new RespuestaTurno(ResultadoTurno.EnCola, posicion + 1, _titular, "en_cola");
            }

            await PromoverAsync(ahora, salida).ConfigureAwait(false);
            if (_titular is null && !EsReservadoAOtro(actorId, ahora))
            {
                Conceder(actorId, ahora, salida);
                return new RespuestaTurno(ResultadoTurno.Concedido, 0, actorId, string.Empty, (int)_tiempos().TurnoMaximo.TotalSeconds);
            }

            lock (_cola)
            {
                _cola.Add(actorId);
            }

            string motivo = _titular is null ? "reservado" : string.Equals(_titular, _propietario(), StringComparison.Ordinal) ? "propietario_en_control" : "turno_ocupado";
            return new RespuestaTurno(ResultadoTurno.EnCola, _cola.Count, _titular, motivo);
        }, ct);
    }

    /// <inheritdoc />
    public Task<RespuestaTurno> LiberarAsync(string actorId, CancellationToken ct = default)
    {
        ValidarActor(actorId);
        return ConCandadoAsync(async salida =>
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            lock (_cola)
            {
                _cola.Remove(actorId);
            }

            if (string.Equals(_titular, actorId, StringComparison.Ordinal))
            {
                await TerminarAsync(MotivoFinTurno.Voluntario, ahora, salida, ct).ConfigureAwait(false);
                await PromoverAsync(ahora, salida).ConfigureAwait(false);
            }

            return new RespuestaTurno(ResultadoTurno.Concedido, 0, _titular, string.Empty);
        }, ct);
    }

    /// <inheritdoc />
    public Task<RespuestaTurno> CederAsync(string titularId, string destinoId, CancellationToken ct = default)
    {
        ValidarActor(titularId);
        ValidarActor(destinoId);
        return ConCandadoAsync(async salida =>
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            if (!string.Equals(_titular, titularId, StringComparison.Ordinal))
            {
                return new RespuestaTurno(ResultadoTurno.Rechazado, 0, _titular, "no_es_titular");
            }

            if (string.Equals(titularId, destinoId, StringComparison.Ordinal))
            {
                return new RespuestaTurno(ResultadoTurno.YaEsTitular, 0, _titular, string.Empty);
            }

            if (string.Equals(destinoId, _propietario(), StringComparison.Ordinal))
            {
                return new RespuestaTurno(ResultadoTurno.Rechazado, 0, _titular, "destino_invalido");
            }

            ElegibilidadTurno e = _elegibilidad.Evaluar(destinoId, ahora);
            if (!e.Permitido)
            {
                return new RespuestaTurno(ResultadoTurno.Rechazado, 0, _titular, e.Motivo);
            }

            lock (_cola)
            {
                _cola.Remove(destinoId);
            }

            await TerminarAsync(MotivoFinTurno.Cedido, ahora, salida, ct).ConfigureAwait(false);
            Conceder(destinoId, ahora, salida);
            return new RespuestaTurno(ResultadoTurno.Concedido, 0, destinoId, string.Empty, (int)_tiempos().TurnoMaximo.TotalSeconds);
        }, ct);
    }

    /// <inheritdoc />
    public async Task ExpulsarAsync(string actorId, MotivoFinTurno motivo, CancellationToken ct = default)
    {
        ValidarActor(actorId);
        await ConCandadoAsync<bool>(async salida =>
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            lock (_cola)
            {
                _cola.Remove(actorId);
            }

            if (string.Equals(_titular, actorId, StringComparison.Ordinal))
            {
                await TerminarAsync(motivo, ahora, salida, ct).ConfigureAwait(false);
                await PromoverAsync(ahora, salida).ConfigureAwait(false);
            }

            return true;
        }, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task ExpulsarATodosAsync(MotivoFinTurno motivo, CancellationToken ct = default)
    {
        await ConCandadoAsync<bool>(async salida =>
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            lock (_cola)
            {
                _cola.Clear();
            }

            if (_titular is not null && !string.Equals(_titular, _propietario(), StringComparison.Ordinal))
            {
                await TerminarAsync(motivo, ahora, salida, ct).ConfigureAwait(false);
            }

            return true;
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// El propietario toma la radio (PTT local, orden propia o boton): suspende al titular, que recibe el aviso "el propietario ha tomado la
    /// radio" y queda el primero de la cola. El propietario libera el turno cuando devuelve la radio.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Respuesta.</returns>
    public Task<RespuestaTurno> PropietarioTomaLaRadioAsync(CancellationToken ct = default)
    {
        string? propietario = _propietario();
        return string.IsNullOrWhiteSpace(propietario)
            ? Task.FromResult(new RespuestaTurno(ResultadoTurno.Rechazado, 0, null, "propietario_desconocido"))
            : PedirAsync(propietario, ct);
    }

    /// <summary>True si un tercero tiene el turno o espera en la cola (el propietario solo necesita tomar la radio entonces).</summary>
    public bool HayTerceros
    {
        get
        {
            lock (_cola)
            {
                string? t = Volatile.Read(ref _titular);
                return _cola.Count > 0 || (t is not null && t != _propietario());
            }
        }
    }

    /// <summary>
    /// Procesa los temporizadores: tiempo maximo del turno, inactividad, perdida de elegibilidad (cuota, franja, licencia, presencia, corte) y
    /// promocion del siguiente de la cola. Se llama varias veces por segundo.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task ProcesarTemporizadoresAsync(CancellationToken ct = default)
    {
        await ConCandadoAsync<bool>(async salida =>
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            string? titular = _titular;
            string? propietario = _propietario();
            if (titular is not null && !string.Equals(titular, propietario, StringComparison.Ordinal))
            {
                (TimeSpan maximo, TimeSpan inactividad) = _tiempos();
                DateTimeOffset desde = _titularDesde ?? ahora;
                DateTimeOffset ultima = new(Interlocked.Read(ref _ultimaActividadTicks), TimeSpan.Zero);
                ElegibilidadTurno e = _elegibilidad.Evaluar(titular, ahora);
                MotivoFinTurno? fin = null;
                if (!e.Permitido)
                {
                    fin = e.Motivo switch
                    {
                        "cuota_agotada" => MotivoFinTurno.CuotaAgotada,
                        "propietario_ausente" => MotivoFinTurno.PropietarioAusente,
                        "corte_activo" or "estacion_no_disponible" => MotivoFinTurno.Corte,
                        "no_autorizado" or "sin_permiso" => MotivoFinTurno.Expulsado,
                        _ => MotivoFinTurno.LimiteInfringido
                    };
                }
                else if (ahora - desde >= maximo)
                {
                    fin = MotivoFinTurno.TiempoMaximo;
                }
                else if (ahora - ultima >= inactividad)
                {
                    fin = MotivoFinTurno.Inactividad;
                }

                if (fin is { } f)
                {
                    await TerminarAsync(f, ahora, salida, ct).ConfigureAwait(false);
                }
            }

            // Los que esperan y dejan de ser elegibles de forma permanente salen de la cola; los transitorios esperan.
            string[] enCola;
            lock (_cola)
            {
                enCola = _cola.ToArray();
            }

            foreach (string c in enCola)
            {
                ElegibilidadTurno e = _elegibilidad.Evaluar(c, ahora);
                if (!e.Permitido && !_motivosTransitorios.Contains(e.Motivo))
                {
                    lock (_cola)
                    {
                        _cola.Remove(c);
                    }
                }
            }

            await PromoverAsync(ahora, salida).ConfigureAwait(false);
            return true;
        }, ct).ConfigureAwait(false);
    }

    // ---------------- interno (siempre bajo el candado) ----------------

    private async Task<RespuestaTurno> PropietarioTomaAsync(string propietario, DateTimeOffset ahora, List<CambioTurno> salida)
    {
        if (string.Equals(_titular, propietario, StringComparison.Ordinal))
        {
            return new RespuestaTurno(ResultadoTurno.YaEsTitular, 0, propietario, string.Empty);
        }

        string? desplazado = _titular;
        if (desplazado is not null)
        {
            await TerminarAsync(MotivoFinTurno.PropietarioTomaRadio, ahora, salida, CancellationToken.None).ConfigureAwait(false);
            lock (_cola)
            {
                _cola.Remove(desplazado);
                _cola.Insert(0, desplazado);
            }
        }

        lock (_cola)
        {
            _cola.Remove(propietario);
        }

        Conceder(propietario, ahora, salida);
        return new RespuestaTurno(ResultadoTurno.Concedido, 0, propietario, string.Empty);
    }

    private void Conceder(string actorId, DateTimeOffset ahora, List<CambioTurno> salida)
    {
        lock (_cola)
        {
            Volatile.Write(ref _titular, actorId);
            _titularDesde = ahora;
            Interlocked.Exchange(ref _ultimaActividadTicks, ahora.UtcTicks);
        }

        salida.Add(new CambioTurno(actorId, true, null, TimeSpan.Zero));
    }

    private async Task TerminarAsync(MotivoFinTurno motivo, DateTimeOffset ahora, List<CambioTurno> salida, CancellationToken ct)
    {
        string? titular = _titular;
        if (titular is null)
        {
            return;
        }

        TimeSpan duracion = ahora - (_titularDesde ?? ahora);
        lock (_cola)
        {
            Volatile.Write(ref _titular, null);
            _titularDesde = null;
        }

        if (!string.Equals(titular, _propietario(), StringComparison.Ordinal))
        {
            try
            {
                await _liberarPtt(titular, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // El llamante cancelo con el turno ya cerrado (titular a null): el turno terminado SE NOTIFICA igualmente (si no, nadie
                // sabria que acabo ni se finalizaria su contador) y la orden de soltar se repite sin el token cancelado (el coordinador
                // la acota con su propio limite).
                await SoltarSinCancelacionAsync(titular, motivo).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Si fallase la orden de soltar, el vigilante de PTT (180 s y latido) sigue siendo la red de seguridad.
                _logger?.LogError(ex, "No se pudo soltar el PTT al terminar el turno ({Motivo})", motivo);
            }
        }

        salida.Add(new CambioTurno(titular, false, motivo, duracion));
    }

    private async Task SoltarSinCancelacionAsync(string titular, MotivoFinTurno motivo)
    {
        try
        {
            await _liberarPtt(titular, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "No se pudo soltar el PTT al terminar el turno tras una cancelacion ({Motivo})", motivo);
        }
    }

    private async Task PromoverAsync(DateTimeOffset ahora, List<CambioTurno> salida)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        if (_titular is not null)
        {
            return;
        }

        ActualizarReserva(ahora);
        string[] candidatos;
        lock (_cola)
        {
            candidatos = _cola.ToArray();
        }

        string? elegido = null;
        if (_reservaActual is not null && candidatos.Contains(_reservaActual) && _elegibilidad.Evaluar(_reservaActual, ahora).Permitido)
        {
            elegido = _reservaActual;
        }
        else if (_reservaActual is null || ahora - _reservaVistaDesde >= GraciaDeReserva)
        {
            elegido = candidatos.FirstOrDefault(c => _elegibilidad.Evaluar(c, ahora).Permitido);
        }

        if (elegido is null)
        {
            return;
        }

        lock (_cola)
        {
            _cola.Remove(elegido);
        }

        Conceder(elegido, ahora, salida);
    }

    private bool EsReservadoAOtro(string actorId, DateTimeOffset ahora)
    {
        ActualizarReserva(ahora);
        bool enCola;
        lock (_cola)
        {
            enCola = _reservaActual is not null && _cola.Contains(_reservaActual);
        }

        return _reservaActual is not null
            && !string.Equals(_reservaActual, actorId, StringComparison.Ordinal)
            && (enCola || ahora - _reservaVistaDesde < GraciaDeReserva);
    }

    private void ActualizarReserva(DateTimeOffset ahora)
    {
        string? r = _elegibilidad.TitularDeReservaVigente(ahora);
        if (!string.Equals(r, _reservaActual, StringComparison.Ordinal))
        {
            _reservaActual = r;
            _reservaVistaDesde = ahora;
        }
    }

    private async Task<T> ConCandadoAsync<T>(Func<List<CambioTurno>, Task<T>> trabajo, CancellationToken ct)
    {
        List<CambioTurno> salida = new();
        T resultado;
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            resultado = await trabajo(salida).ConfigureAwait(false);
        }
        finally
        {
            _candado.Release();
        }

        foreach (CambioTurno cambio in salida)
        {
            try
            {
                TurnoCambiado?.Invoke(this, cambio);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Un manejador de cambio de turno fallo");
            }
        }

        return resultado;
    }

    private static void ValidarActor(string actorId)
    {
        if (string.IsNullOrWhiteSpace(actorId))
        {
            throw new ArgumentException("La persona es obligatoria.", nameof(actorId));
        }
    }
}
