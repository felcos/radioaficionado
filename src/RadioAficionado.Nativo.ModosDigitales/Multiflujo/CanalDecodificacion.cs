using System.Diagnostics;
using System.Threading.Channels;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Nativo.ModosDigitales.Multiflujo;

/// <summary>Estadisticas de un canal de decodificacion.</summary>
/// <param name="BloquesProcesados">Bloques de audio decodificados.</param>
/// <param name="BloquesSaltados">Bloques descartados porque la cola estaba llena (se perdio audio).</param>
/// <param name="Mensajes">Mensajes entregados.</param>
/// <param name="CargaPorPeriodo">Tiempo de proceso entre duracion del audio procesado (1,0 = justo a tiempo).</param>
/// <param name="Errores">Excepciones del decodificador (el canal sigue vivo).</param>
public sealed record EstadisticasCanal(long BloquesProcesados, long BloquesSaltados, long Mensajes, double CargaPorPeriodo, long Errores);

/// <summary>
/// Canal de decodificacion independiente: su propia cola acotada, su propio decodificador y su propio estado. Varios canales permiten
/// decodificar varios flujos de audio a la vez (varios receptores, varios modos o varias subbandas) sin que uno bloquee a los demas.
/// </summary>
/// <remarks>
/// Si el decodificador no llega a procesar el audio a tiempo, la cola descarta el bloque mas antiguo y lo cuenta en
/// <see cref="EstadisticasCanal.BloquesSaltados"/>: el aviso de periodos saltados nace de ahi. Un fallo del decodificador se cuenta pero no
/// detiene el canal.
/// </remarks>
public sealed class CanalDecodificacion : IAsyncDisposable
{
    private readonly IDecodificadorDigital _decodificador;
    private readonly Channel<MuestraAudio> _cola;
    private readonly CancellationTokenSource _parada = new();
    private readonly Action<int>? _aplicarProfundidad;
    private readonly int? _desdeHz;
    private readonly int? _hastaHz;
    private Task? _tarea;
    private long _procesados;
    private long _saltados;
    private long _mensajes;
    private long _errores;
    private double _segundosProceso;
    private double _segundosAudio;
    private int _profundidad = 2;
    private readonly object _bloqueo = new();

    /// <summary>Crea un canal.</summary>
    /// <param name="id">Identificador del flujo.</param>
    /// <param name="decodificador">Decodificador propio del canal (no se comparte con otros canales).</param>
    /// <param name="prioridad">Prioridad (mayor numero = mas importante).</param>
    /// <param name="capacidadCola">Bloques de audio que caben en la cola.</param>
    /// <param name="aplicarProfundidad">Accion que aplica una profundidad (1 a 3) al decodificador, si la admite.</param>
    /// <param name="desdeHz">Limite inferior de la subbanda de audio (nulo = sin limite).</param>
    /// <param name="hastaHz">Limite superior de la subbanda de audio (nulo = sin limite).</param>
    public CanalDecodificacion(string id, IDecodificadorDigital decodificador, int prioridad, int capacidadCola = 16, Action<int>? aplicarProfundidad = null, int? desdeHz = null, int? hastaHz = null)
    {
        Id = string.IsNullOrWhiteSpace(id) ? throw new ArgumentException("Identificador vacio.", nameof(id)) : id;
        _decodificador = decodificador ?? throw new ArgumentNullException(nameof(decodificador));
        Prioridad = prioridad;
        _aplicarProfundidad = aplicarProfundidad;
        _desdeHz = desdeHz;
        _hastaHz = hastaHz;
        _cola = Channel.CreateBounded<MuestraAudio>(new BoundedChannelOptions(Math.Max(1, capacidadCola))
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        }, _ => Interlocked.Increment(ref _saltados));
    }

    /// <summary>Identificador del flujo.</summary>
    public string Id { get; }

    /// <summary>Prioridad del flujo.</summary>
    public int Prioridad { get; }

    /// <summary>Profundidad de decodificacion actual (1 rapida, 2 normal, 3 profunda).</summary>
    public int Profundidad
    {
        get
        {
            lock (_bloqueo)
            {
                return _profundidad;
            }
        }
    }

    /// <summary>Se dispara por cada mensaje decodificado dentro de la subbanda del canal.</summary>
    public event EventHandler<MensajeDecodificado>? MensajeRecibido;

    /// <summary>Cambia la profundidad del canal (la politica de carga la baja en los flujos menos prioritarios).</summary>
    /// <param name="profundidad">Profundidad de 1 a 3.</param>
    public void EstablecerProfundidad(int profundidad)
    {
        int valor = Math.Clamp(profundidad, 1, 3);
        lock (_bloqueo)
        {
            _profundidad = valor;
        }

        _aplicarProfundidad?.Invoke(valor);
    }

    /// <summary>Estadisticas actuales.</summary>
    /// <returns>Estadisticas.</returns>
    public EstadisticasCanal Estadisticas()
    {
        lock (_bloqueo)
        {
            double carga = _segundosAudio <= 0 ? 0 : _segundosProceso / _segundosAudio;
            return new EstadisticasCanal(Interlocked.Read(ref _procesados), Interlocked.Read(ref _saltados), Interlocked.Read(ref _mensajes), Math.Round(carga, 4), Interlocked.Read(ref _errores));
        }
    }

    /// <summary>Pone a cero los acumulados de carga para medir una ventana nueva (los contadores de bloques no cambian).</summary>
    public void ReiniciarVentanaDeCarga()
    {
        lock (_bloqueo)
        {
            _segundosProceso = 0;
            _segundosAudio = 0;
        }
    }

    /// <summary>Inicia el decodificador y la tarea de proceso del canal.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task IniciarAsync(CancellationToken ct = default)
    {
        if (_tarea is not null)
        {
            return;
        }

        await _decodificador.IniciarAsync(ct).ConfigureAwait(false);
        _tarea = Task.Run(BucleAsync);
    }

    /// <summary>Encola un bloque de audio; si la cola esta llena descarta el mas antiguo (y lo cuenta).</summary>
    /// <param name="muestra">Bloque de audio.</param>
    /// <returns>True si se encolo.</returns>
    public bool Encolar(MuestraAudio muestra)
    {
        ArgumentNullException.ThrowIfNull(muestra);
        return _cola.Writer.TryWrite(muestra);
    }

    private async Task BucleAsync()
    {
        try
        {
            await foreach (MuestraAudio muestra in _cola.Reader.ReadAllAsync(_parada.Token).ConfigureAwait(false))
            {
                Stopwatch reloj = Stopwatch.StartNew();
                try
                {
                    IReadOnlyList<MensajeDecodificado> mensajes = await _decodificador.ProcesarAudioAsync(muestra, _parada.Token).ConfigureAwait(false);
                    foreach (MensajeDecodificado m in mensajes)
                    {
                        if ((_desdeHz is not null && m.FrecuenciaAudioHz < _desdeHz) || (_hastaHz is not null && m.FrecuenciaAudioHz > _hastaHz))
                        {
                            continue;
                        }

                        Interlocked.Increment(ref _mensajes);
                        MensajeRecibido?.Invoke(this, m);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Interlocked.Increment(ref _errores);
                }

                reloj.Stop();
                lock (_bloqueo)
                {
                    _segundosProceso += reloj.Elapsed.TotalSeconds;
                    _segundosAudio += muestra.TasaDeMuestreoHz > 0 ? (double)muestra.Datos.Length / muestra.TasaDeMuestreoHz : 0;
                }

                Interlocked.Increment(ref _procesados);
            }
        }
        catch (OperationCanceledException)
        {
            // Parada solicitada: salida normal.
        }
    }

    /// <summary>Detiene el canal y su decodificador.</summary>
    /// <returns>Tarea.</returns>
    public async ValueTask DisposeAsync()
    {
        _cola.Writer.TryComplete();
        await _parada.CancelAsync().ConfigureAwait(false);
        if (_tarea is not null)
        {
            try
            {
                await _tarea.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                // El decodificador no respondio: se abandona la tarea (ya cancelada).
            }
        }

        await _decodificador.DetenerAsync(CancellationToken.None).ConfigureAwait(false);
        _parada.Dispose();
    }
}
