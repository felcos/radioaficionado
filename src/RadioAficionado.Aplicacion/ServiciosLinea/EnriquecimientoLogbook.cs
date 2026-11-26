using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.ServiciosLinea;

/// <summary>Origen y destino del enriquecimiento masivo del logbook propio.</summary>
public interface IOrigenEnriquecimiento
{
    /// <summary>Indicativos distintos del logbook que aun no tienen datos del corresponsal.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Indicativos pendientes.</returns>
    Task<IReadOnlyList<string>> ObtenerPendientesAsync(CancellationToken ct = default);

    /// <summary>Aplica los datos a los contactos del indicativo (solo campos vacios).</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="datos">Datos.</param>
    /// <param name="ct">Cancelacion.</param>
    Task AplicarAsync(string indicativo, DatosIndicativo datos, CancellationToken ct = default);

    /// <summary>Quita los datos enriquecidos de un corresponsal (peticion de borrado).</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="ct">Cancelacion.</param>
    Task LimpiarAsync(string indicativo, CancellationToken ct = default);
}

/// <summary>Estado del enriquecimiento masivo.</summary>
public enum EstadoEnriquecimiento
{
    /// <summary>No se ha iniciado.</summary>
    Inactivo,

    /// <summary>En curso.</summary>
    EnCurso,

    /// <summary>Pausado por el usuario.</summary>
    Pausado,

    /// <summary>Pausado por el tope diario.</summary>
    PausadoPorTope,

    /// <summary>Cancelado por el usuario.</summary>
    Cancelado,

    /// <summary>Terminado.</summary>
    Completado
}

/// <summary>Resultado de intentar iniciar el enriquecimiento.</summary>
public enum ResultadoInicioEnriquecimiento
{
    /// <summary>Iniciado.</summary>
    Iniciado,

    /// <summary>Falta aceptar el aviso de terminos del servicio.</summary>
    FaltaConfirmacion,

    /// <summary>Ya hay un proceso en curso.</summary>
    YaEnCurso
}

/// <summary>Progreso del enriquecimiento.</summary>
/// <param name="Estado">Estado.</param>
/// <param name="Total">Pendientes al empezar.</param>
/// <param name="Procesados">Consultados.</param>
/// <param name="Enriquecidos">Con datos de un servicio aplicados.</param>
/// <param name="SinDatos">Sin datos de servicio.</param>
/// <param name="ReinicioEn">Hora en que continua si paro por tope.</param>
public sealed record ProgresoEnriquecimiento(EstadoEnriquecimiento Estado, int Total, int Procesados, int Enriquecidos, int SinDatos, DateTimeOffset? ReinicioEn);

/// <summary>
/// Enriquecimiento masivo opcional del logbook propio: desactivado por defecto, con aviso de terminos, ritmo y tope diario respetados
/// (todo por la consulta de indicativos), pausa y cancelacion.
/// </summary>
public sealed class ServicioEnriquecimientoLogbook
{
    private readonly IOrigenEnriquecimiento _origen;
    private readonly IConsultaIndicativos _consulta;
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();
    private CancellationTokenSource? _cts;
    private Task? _tarea;
    private volatile bool _pausa;
    private EstadoEnriquecimiento _estado = EstadoEnriquecimiento.Inactivo;
    private int _total;
    private int _procesados;
    private int _enriquecidos;
    private int _sinDatos;
    private DateTimeOffset? _reinicio;

    /// <summary>Crea el servicio.</summary>
    /// <param name="origen">Origen y destino.</param>
    /// <param name="consulta">Consulta de indicativos.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="reloj">Reloj.</param>
    public ServicioEnriquecimientoLogbook(IOrigenEnriquecimiento origen, IConsultaIndicativos consulta, IConfiguracionServiciosLinea configuracion, TimeProvider reloj)
    {
        _origen = origen ?? throw new ArgumentNullException(nameof(origen));
        _consulta = consulta ?? throw new ArgumentNullException(nameof(consulta));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Progreso actual.</summary>
    /// <returns>Progreso.</returns>
    public ProgresoEnriquecimiento Progreso()
    {
        lock (_bloqueo)
        {
            return new ProgresoEnriquecimiento(_estado, _total, _procesados, _enriquecidos, _sinDatos, _reinicio);
        }
    }

    /// <summary>Inicia el proceso en segundo plano (exige haber aceptado el aviso de terminos).</summary>
    /// <param name="avisoAceptado">true si el usuario confirmo el aviso.</param>
    /// <param name="ct">Cancelacion de la peticion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoInicioEnriquecimiento> IniciarAsync(bool avisoAceptado, CancellationToken ct = default)
    {
        if (!avisoAceptado)
        {
            return ResultadoInicioEnriquecimiento.FaltaConfirmacion;
        }

        lock (_bloqueo)
        {
            if (_estado is EstadoEnriquecimiento.EnCurso or EstadoEnriquecimiento.Pausado)
            {
                return ResultadoInicioEnriquecimiento.YaEnCurso;
            }

            _estado = EstadoEnriquecimiento.EnCurso;
            _procesados = 0;
            _enriquecidos = 0;
            _sinDatos = 0;
            _reinicio = null;
            _pausa = false;
        }

        IReadOnlyList<string> pendientes = await _origen.ObtenerPendientesAsync(ct).ConfigureAwait(false);
        lock (_bloqueo)
        {
            _total = pendientes.Count;
            _cts = new CancellationTokenSource();
        }

        CancellationToken token = _cts.Token;
        _tarea = Task.Run(() => EjecutarAsync(pendientes, token), CancellationToken.None);
        return ResultadoInicioEnriquecimiento.Iniciado;
    }

    /// <summary>Espera a que termine el proceso en segundo plano (pruebas y cierre).</summary>
    /// <returns>Tarea.</returns>
    public Task EsperarAsync() => _tarea ?? Task.CompletedTask;

    /// <summary>Pausa el proceso.</summary>
    public void Pausar()
    {
        lock (_bloqueo)
        {
            if (_estado == EstadoEnriquecimiento.EnCurso)
            {
                _pausa = true;
                _estado = EstadoEnriquecimiento.Pausado;
            }
        }
    }

    /// <summary>Reanuda el proceso.</summary>
    public void Reanudar()
    {
        lock (_bloqueo)
        {
            if (_estado == EstadoEnriquecimiento.Pausado)
            {
                _pausa = false;
                _estado = EstadoEnriquecimiento.EnCurso;
            }
        }
    }

    /// <summary>Cancela el proceso: los contactos ya enriquecidos conservan sus datos y el resto queda intacto.</summary>
    public void Cancelar()
    {
        lock (_bloqueo)
        {
            if (_estado is EstadoEnriquecimiento.EnCurso or EstadoEnriquecimiento.Pausado or EstadoEnriquecimiento.PausadoPorTope)
            {
                _estado = EstadoEnriquecimiento.Cancelado;
                _cts?.Cancel();
            }
        }
    }

    private async Task EjecutarAsync(IReadOnlyList<string> pendientes, CancellationToken ct)
    {
        try
        {
            foreach (string indicativo in pendientes)
            {
                while (_pausa && !ct.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(50), ct).ConfigureAwait(false);
                }

                ct.ThrowIfCancellationRequested();
                ResultadoConsultaIndicativo r = await _consulta.ConsultarAsync(indicativo, false, ct).ConfigureAwait(false);
                if (r.Motivo == MotivoDegradacion.LimiteAlcanzado)
                {
                    lock (_bloqueo)
                    {
                        _estado = EstadoEnriquecimiento.PausadoPorTope;
                        _reinicio = r.ReinicioEn;
                    }

                    if (!_configuracion.Actual.EnriquecimientoContinuaAlDiaSiguiente || r.ReinicioEn is null)
                    {
                        return;
                    }

                    TimeSpan espera = r.ReinicioEn.Value - _reloj.GetUtcNow();
                    if (espera > TimeSpan.Zero)
                    {
                        await Task.Delay(espera, _reloj, ct).ConfigureAwait(false);
                    }

                    lock (_bloqueo)
                    {
                        _estado = EstadoEnriquecimiento.EnCurso;
                        _reinicio = null;
                    }

                    r = await _consulta.ConsultarAsync(indicativo, false, ct).ConfigureAwait(false);
                }

                if (r.Estado == EstadoConsultaIndicativo.Encontrado && r.Datos is not null)
                {
                    await _origen.AplicarAsync(indicativo, r.Datos, ct).ConfigureAwait(false);
                    lock (_bloqueo)
                    {
                        _enriquecidos++;
                        _procesados++;
                    }
                }
                else
                {
                    lock (_bloqueo)
                    {
                        _sinDatos++;
                        _procesados++;
                    }
                }
            }

            lock (_bloqueo)
            {
                if (_estado == EstadoEnriquecimiento.EnCurso)
                {
                    _estado = EstadoEnriquecimiento.Completado;
                }
            }
        }
        catch (OperationCanceledException)
        {
            lock (_bloqueo)
            {
                _estado = EstadoEnriquecimiento.Cancelado;
            }
        }
    }
}
