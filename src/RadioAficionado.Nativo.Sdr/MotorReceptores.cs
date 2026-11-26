using System.Buffers;
using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Nativo.Dsp;

namespace RadioAficionado.Nativo.Sdr;

/// <summary>Opciones del motor de receptores virtuales.</summary>
/// <param name="MaximoCanales">Tope de canales simultaneos.</param>
/// <param name="UmbralCargaReducirEspectro">Carga (1,0 = tiempo real) a partir de la cual se reduce la resolucion del espectro.</param>
/// <param name="UmbralCargaRechazo">Carga estimada con un canal mas a partir de la cual se rechaza crearlo.</param>
/// <param name="TamanoFft">Tamano de la FFT del espectro (potencia de 2).</param>
/// <param name="LineasPorSegundo">Lineas de espectro por segundo.</param>
/// <param name="CapacidadCola">Bloques que caben en la cola entre la fuente y el procesado.</param>
/// <param name="ProcesarEnHilo">True para procesar en un hilo propio con cola acotada (la fuente nunca se bloquea).</param>
public sealed record OpcionesMotorReceptores(
    int MaximoCanales = 8,
    double UmbralCargaReducirEspectro = 0.6,
    double UmbralCargaRechazo = 0.85,
    int TamanoFft = 2048,
    double LineasPorSegundo = 20.0,
    int CapacidadCola = 16,
    bool ProcesarEnHilo = true);

/// <summary>
/// Motor de receptores virtuales: varios canales simultaneos sobre un mismo flujo IQ. Calcula el espectro de la senal compleja con
/// frecuencias absolutas, vigila la carga (reduce la resolucion del espectro antes de rechazar canales) y cuenta las muestras perdidas.
/// </summary>
/// <remarks>
/// Cómo se usa: <see cref="AsignarFuente"/>, <see cref="CrearCanal"/> y suscribirse a <see cref="AudioProducido"/> (se invoca desde
/// hilos del motor: el consumidor debe ser seguro entre hilos). La fuente entrega bloques por evento: se copian a una cola acotada y se
/// procesan en un hilo propio; si la cola se llena se cuenta la perdida y se avisa. Para pruebas deterministas se puede llamar a
/// <see cref="ProcesarBloque"/> directamente.
/// </remarks>
public sealed class MotorReceptores : IMotorReceptores
{
    private readonly record struct BloqueEnCola(float[] Buffer, int Longitud, double FrecuenciaCentralHz, double TasaHz, long Secuencia);

    private readonly OpcionesMotorReceptores _opciones;
    private readonly ILogger<MotorReceptores>? _logger;
    private readonly object _bloqueo = new();
    private readonly Channel<BloqueEnCola> _cola;
    private readonly CancellationTokenSource _parada = new();
    private readonly Task? _tarea;
    private volatile CanalReceptorDsp[] _canales = Array.Empty<CanalReceptorDsp>();
    private IFuenteIq? _fuente;
    private int _siguienteId = 1;
    private long _procesadas;
    private long _perdidas;
    private long _ultimaSecuencia = -1;
    private long _ultimoAvisoPerdidasTicks;
    private double _carga;
    private int _enProceso;
    private bool _espectroReducido;
    private bool _descartado;

    private ProcesadorEspectroIq? _procesadorEspectro;
    private int _tamanoFftActual;
    private double _tasaEspectro;
    private float[] _ventanaEspectro = Array.Empty<float>();
    private int _llenadoEspectro;
    private double _desdeUltimaLinea;
    private double[] _espectroI = Array.Empty<double>();
    private double[] _espectroQ = Array.Empty<double>();

    /// <inheritdoc />
    public IFuenteIq? Fuente => _fuente;

    /// <inheritdoc />
    public IReadOnlyList<ICanalReceptor> Canales => _canales;

    /// <inheritdoc />
    public event Action<AudioCanalSdr>? AudioProducido;

    /// <inheritdoc />
    public event EventHandler<LineaEspectroEventArgs>? EspectroGenerado;

    /// <inheritdoc />
    public event Action<string>? Aviso;

    /// <summary>Crea el motor.</summary>
    /// <param name="opciones">Opciones (null = valores por defecto).</param>
    /// <param name="logger">Logger opcional.</param>
    public MotorReceptores(OpcionesMotorReceptores? opciones = null, ILogger<MotorReceptores>? logger = null)
    {
        _opciones = opciones ?? new OpcionesMotorReceptores();
        _logger = logger;
        _cola = Channel.CreateBounded<BloqueEnCola>(new BoundedChannelOptions(_opciones.CapacidadCola)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true
        });
        if (_opciones.ProcesarEnHilo)
        {
            _tarea = Task.Factory.StartNew(BucleProcesado, _parada.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
    }

    /// <inheritdoc />
    public void AsignarFuente(IFuenteIq fuente)
    {
        ArgumentNullException.ThrowIfNull(fuente);
        lock (_bloqueo)
        {
            if (_fuente is not null)
            {
                _fuente.BloqueRecibido -= AlRecibirBloque;
            }

            _fuente = fuente;
            _ultimaSecuencia = -1;
            _llenadoEspectro = 0;
            fuente.BloqueRecibido += AlRecibirBloque;
        }
    }

    /// <inheritdoc />
    public ICanalReceptor CrearCanal(ConfiguracionCanalReceptor configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        string? motivo = configuracion.Validar();
        if (motivo is not null)
        {
            throw new MotorSdrException(motivo);
        }

        lock (_bloqueo)
        {
            ComprobarDentroDelAncho(configuracion);
            int actuales = _canales.Length;
            if (actuales >= _opciones.MaximoCanales)
            {
                throw new MotorSdrException($"Limite de receptores alcanzado ({_opciones.MaximoCanales}).", true);
            }

            if (actuales > 0 && _carga > 0.0)
            {
                double porCanal = _carga / actuales;
                double estimada = porCanal * (actuales + 1);
                if (_carga >= _opciones.UmbralCargaReducirEspectro && !_espectroReducido)
                {
                    _espectroReducido = true;
                    Aviso?.Invoke("Carga alta: se reduce la resolucion del espectro.");
                }

                if (estimada > _opciones.UmbralCargaRechazo)
                {
                    throw new MotorSdrException($"Carga insuficiente para un receptor mas (estimada {estimada:P0}); los demas no pierden muestras.", true);
                }
            }

            int id = configuracion.Id > 0 && !_canales.Any(c => c.Id == configuracion.Id) ? configuracion.Id : _siguienteId;
            _siguienteId = Math.Max(_siguienteId, id) + 1;
            CanalReceptorDsp canal = new(id, configuracion);
            _canales = _canales.Append(canal).ToArray();
            return canal;
        }
    }

    /// <inheritdoc />
    public void ActualizarCanal(int id, ConfiguracionCanalReceptor configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        string? motivo = configuracion.Validar();
        if (motivo is not null)
        {
            throw new MotorSdrException(motivo);
        }

        CanalReceptorDsp canal = _canales.FirstOrDefault(c => c.Id == id)
            ?? throw new KeyNotFoundException($"Receptor {id} no encontrado.");
        ComprobarDentroDelAncho(configuracion);
        canal.Configurar(configuracion);
    }

    /// <inheritdoc />
    public bool EliminarCanal(int id)
    {
        lock (_bloqueo)
        {
            CanalReceptorDsp? canal = _canales.FirstOrDefault(c => c.Id == id);
            if (canal is null)
            {
                return false;
            }

            _canales = _canales.Where(c => c.Id != id).ToArray();
            return true;
        }
    }

    /// <inheritdoc />
    public EstadisticasMotorSdr Estadisticas()
    {
        int n = _canales.Length;
        int limite = _opciones.MaximoCanales;
        if (n > 0 && _carga > 0.0)
        {
            double porCanal = _carga / n;
            limite = Math.Clamp((int)Math.Floor(_opciones.UmbralCargaRechazo / porCanal), n, _opciones.MaximoCanales);
        }

        return new EstadisticasMotorSdr(Interlocked.Read(ref _procesadas), Interlocked.Read(ref _perdidas), _carga, n, limite, _espectroReducido);
    }

    /// <summary>Espera a que la cola de bloques se vacie y el procesado termine (para pruebas y para cerrar grabaciones).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea completada cuando no queda nada pendiente.</returns>
    public async Task EsperarVaciadoAsync(CancellationToken ct = default)
    {
        while (_cola.Reader.Count > 0 || Volatile.Read(ref _enProceso) != 0)
        {
            await Task.Delay(2, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Procesa un bloque de forma sincrona (misma ruta que el hilo del motor).</summary>
    /// <param name="bloque">Bloque IQ.</param>
    public void ProcesarBloque(BloqueIq bloque)
    {
        if (_descartado)
        {
            return;
        }

        Stopwatch reloj = Stopwatch.StartNew();
        ReadOnlySpan<float> datos = bloque.Datos.Span;
        int muestras = datos.Length / 2;

        CanalReceptorDsp[] canales = _canales;
        if (canales.Length == 1)
        {
            ProcesarCanal(canales[0], bloque);
        }
        else if (canales.Length > 1)
        {
            float[] copia = ArrayPool<float>.Shared.Rent(datos.Length);
            try
            {
                datos.CopyTo(copia);
                ReadOnlyMemory<float> compartido = copia.AsMemory(0, datos.Length);
                BloqueIq bloqueCopia = bloque with { Datos = compartido };
                Parallel.For(0, canales.Length, i => ProcesarCanal(canales[i], bloqueCopia));
            }
            finally
            {
                ArrayPool<float>.Shared.Return(copia);
            }
        }

        GenerarEspectro(datos, bloque);

        Interlocked.Add(ref _procesadas, muestras);
        double reales = muestras / bloque.TasaHz;
        if (reales > 0.0)
        {
            double instantanea = reloj.Elapsed.TotalSeconds / reales;
            _carga = _carga <= 0.0 ? instantanea : _carga + (0.1 * (instantanea - _carga));
            if (!_espectroReducido && _carga >= _opciones.UmbralCargaReducirEspectro)
            {
                _espectroReducido = true;
                Aviso?.Invoke("Carga alta: se reduce la resolucion del espectro antes de rechazar receptores.");
            }
            else if (_espectroReducido && _carga < _opciones.UmbralCargaReducirEspectro * 0.6)
            {
                _espectroReducido = false;
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_descartado)
        {
            return;
        }

        _descartado = true;
        lock (_bloqueo)
        {
            if (_fuente is not null)
            {
                _fuente.BloqueRecibido -= AlRecibirBloque;
            }
        }

        _cola.Writer.TryComplete();
        await _parada.CancelAsync().ConfigureAwait(false);
        if (_tarea is not null)
        {
            try
            {
                await _tarea.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Parada normal.
            }
        }

        _parada.Dispose();
        _procesadorEspectro?.Dispose();
    }

    private void ComprobarDentroDelAncho(ConfiguracionCanalReceptor configuracion)
    {
        IFuenteIq? fuente = _fuente;
        if (fuente is null || fuente.TasaHz <= 0.0)
        {
            return;
        }

        double desplazamiento = Math.Abs(configuracion.FrecuenciaHz - fuente.FrecuenciaCentralHz);
        double borde = CanalReceptorDsp.BordeBanda(configuracion);
        if (desplazamiento + borde > 0.47 * fuente.TasaHz)
        {
            throw new MotorSdrException(
                $"La frecuencia {configuracion.FrecuenciaHz / 1e6:F4} MHz queda fuera del ancho capturado ({fuente.TasaHz / 1e3:F0} kHz alrededor de {fuente.FrecuenciaCentralHz / 1e6:F4} MHz): recentre la fuente.");
        }
    }

    private void ProcesarCanal(CanalReceptorDsp canal, BloqueIq bloque)
    {
        try
        {
            canal.Procesar(bloque.Datos.Span, bloque.TasaHz, bloque.FrecuenciaCentralHz, EmitirAudio);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error procesando el receptor {Id}.", canal.Id);
        }
    }

    private void EmitirAudio(AudioCanalSdr audio) => AudioProducido?.Invoke(audio);

    private void AlRecibirBloque(BloqueIq bloque)
    {
        if (_descartado)
        {
            return;
        }

        long ultima = _ultimaSecuencia;
        if (ultima >= 0 && bloque.Secuencia > ultima + 1)
        {
            Interlocked.Add(ref _perdidas, (bloque.Secuencia - ultima - 1) * bloque.Muestras);
        }

        _ultimaSecuencia = bloque.Secuencia;

        if (!_opciones.ProcesarEnHilo)
        {
            ProcesarBloque(bloque);
            return;
        }

        ReadOnlySpan<float> datos = bloque.Datos.Span;
        float[] buffer = ArrayPool<float>.Shared.Rent(datos.Length);
        datos.CopyTo(buffer);
        BloqueEnCola elemento = new(buffer, datos.Length, bloque.FrecuenciaCentralHz, bloque.TasaHz, bloque.Secuencia);
        if (!_cola.Writer.TryWrite(elemento))
        {
            ArrayPool<float>.Shared.Return(buffer);
            Interlocked.Add(ref _perdidas, bloque.Muestras);
            AvisarPerdidas();
        }
    }

    private void AvisarPerdidas()
    {
        long ahora = Environment.TickCount64;
        if (ahora - _ultimoAvisoPerdidasTicks > 1000)
        {
            _ultimoAvisoPerdidasTicks = ahora;
            Aviso?.Invoke($"Se estan perdiendo muestras IQ ({Interlocked.Read(ref _perdidas)} hasta ahora): el equipo no da abasto.");
        }
    }

    private void BucleProcesado()
    {
        ChannelReader<BloqueEnCola> lector = _cola.Reader;
        try
        {
            while (lector.WaitToReadAsync(_parada.Token).AsTask().GetAwaiter().GetResult())
            {
                while (lector.TryRead(out BloqueEnCola elemento))
                {
                    Volatile.Write(ref _enProceso, 1);
                    try
                    {
                        BloqueIq bloque = new(elemento.Buffer.AsMemory(0, elemento.Longitud), elemento.FrecuenciaCentralHz, elemento.TasaHz, elemento.Secuencia, DateTimeOffset.UtcNow);
                        ProcesarBloque(bloque);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogError(ex, "Error procesando un bloque IQ.");
                    }
                    finally
                    {
                        ArrayPool<float>.Shared.Return(elemento.Buffer);
                        Volatile.Write(ref _enProceso, 0);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }
    }

    private void GenerarEspectro(ReadOnlySpan<float> datos, BloqueIq bloque)
    {
        int tamano = _opciones.TamanoFft;
        double lineas = _opciones.LineasPorSegundo;
        if (_espectroReducido)
        {
            tamano = Math.Max(512, tamano / 2);
            lineas = Math.Max(2.0, lineas / 4.0);
        }

        if (_procesadorEspectro is null || _tamanoFftActual != tamano || Math.Abs(_tasaEspectro - bloque.TasaHz) > 0.5)
        {
            _procesadorEspectro?.Dispose();
            _procesadorEspectro = new ProcesadorEspectroIq(bloque.TasaHz, tamano);
            _tamanoFftActual = tamano;
            _tasaEspectro = bloque.TasaHz;
            _ventanaEspectro = new float[2 * tamano];
            _espectroI = new double[tamano];
            _espectroQ = new double[tamano];
            _llenadoEspectro = 0;
        }

        int muestras = datos.Length / 2;
        int copiar = Math.Min(muestras, tamano);
        int ventana = _ventanaEspectro.Length;
        if (copiar >= tamano)
        {
            datos.Slice(datos.Length - ventana).CopyTo(_ventanaEspectro);
        }
        else
        {
            Array.Copy(_ventanaEspectro, 2 * copiar, _ventanaEspectro, 0, ventana - (2 * copiar));
            datos.Slice(datos.Length - (2 * copiar)).CopyTo(_ventanaEspectro.AsSpan(ventana - (2 * copiar)));
        }

        _llenadoEspectro = Math.Min(tamano, _llenadoEspectro + muestras);
        _desdeUltimaLinea += muestras;
        double salto = bloque.TasaHz / lineas;
        if (_llenadoEspectro < tamano || _desdeUltimaLinea < salto)
        {
            return;
        }

        _desdeUltimaLinea = 0.0;
        for (int k = 0; k < tamano; k++)
        {
            _espectroI[k] = _ventanaEspectro[2 * k];
            _espectroQ[k] = _ventanaEspectro[(2 * k) + 1];
        }

        LineaEspectro linea = _procesadorEspectro.Procesar(_espectroI, _espectroQ);
        EventHandler<LineaEspectroEventArgs>? manejador = EspectroGenerado;
        manejador?.Invoke(this, new LineaEspectroEventArgs
        {
            MarcaDeTiempo = linea.MarcaDeTiempo,
            MagnitudesDb = linea.MagnitudesDb,
            ResolucionHz = linea.ResolucionHz,
            FrecuenciaMinHz = bloque.FrecuenciaCentralHz + linea.FrecuenciaMinHz,
            FrecuenciaMaxHz = bloque.FrecuenciaCentralHz + linea.FrecuenciaMaxHz
        });
    }
}
