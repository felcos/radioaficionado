using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Nativo.Sdr;

/// <summary>Componente de la senal sintetica (frecuencias ABSOLUTAS en Hz).</summary>
public abstract record ComponenteSintetico(double FrecuenciaHz, double Amplitud);

/// <summary>Tono puro (portadora sin modular) o CW con manipulacion opcional.</summary>
/// <param name="FrecuenciaHz">Frecuencia absoluta.</param>
/// <param name="Amplitud">Amplitud (1 = fondo de escala).</param>
/// <param name="PeriodoManipulacionMs">Periodo on/off en ms (0 = continuo).</param>
public sealed record TonoSintetico(double FrecuenciaHz, double Amplitud, double PeriodoManipulacionMs = 0) : ComponenteSintetico(FrecuenciaHz, Amplitud);

/// <summary>Portadora de AM con un tono de modulacion.</summary>
/// <param name="FrecuenciaHz">Portadora absoluta.</param>
/// <param name="Amplitud">Amplitud de la portadora.</param>
/// <param name="TonoHz">Tono modulante.</param>
/// <param name="Indice">Indice de modulacion (0 a 1).</param>
public sealed record AmSintetico(double FrecuenciaHz, double Amplitud, double TonoHz, double Indice) : ComponenteSintetico(FrecuenciaHz, Amplitud);

/// <summary>Portadora de FM con un tono de modulacion.</summary>
/// <param name="FrecuenciaHz">Portadora absoluta.</param>
/// <param name="Amplitud">Amplitud.</param>
/// <param name="TonoHz">Tono modulante.</param>
/// <param name="DesviacionHz">Desviacion maxima.</param>
public sealed record FmSintetico(double FrecuenciaHz, double Amplitud, double TonoHz, double DesviacionHz) : ComponenteSintetico(FrecuenciaHz, Amplitud);

/// <summary>Banda lateral unica con portadora suprimida: un tono de audio desplazado de la portadora.</summary>
/// <param name="FrecuenciaHz">Frecuencia de portadora (la del dial).</param>
/// <param name="Amplitud">Amplitud.</param>
/// <param name="TonoHz">Tono de audio.</param>
/// <param name="Superior">True para banda lateral superior.</param>
public sealed record BandaLateralSintetica(double FrecuenciaHz, double Amplitud, double TonoHz, bool Superior) : ComponenteSintetico(FrecuenciaHz, Amplitud);

/// <summary>Impulsos de banda ancha (ruido de ignicion).</summary>
/// <param name="PorSegundo">Impulsos por segundo.</param>
/// <param name="Amplitud">Amplitud del impulso.</param>
/// <param name="Muestras">Duracion en muestras.</param>
public sealed record ImpulsosSinteticos(double PorSegundo, double Amplitud, int Muestras = 2) : ComponenteSintetico(0, Amplitud);

/// <summary>
/// Fuente IQ sintetica y determinista (semilla fija): tonos, AM, FM, banda lateral, CW e impulsos con ruido blanco gaussiano de
/// potencia conocida. Sirve para las pruebas, para el modo demo sin hardware y como fuente de comprobacion de precision.
/// </summary>
/// <remarks>
/// Cómo se usa: se crea con tasa y frecuencia central, se anaden componentes y se llama a <see cref="EmitirBloques"/> (modo manual,
/// determinista) o a <see cref="IniciarAsync"/> (tiempo real con un bloque cada pocos milisegundos).
/// </remarks>
public sealed class FuenteIqSintetica : IFuenteIq
{
    private readonly object _bloqueo = new();
    private readonly List<ComponenteSintetico> _componentes = new();
    private readonly List<double> _fasePortadora = new();
    private readonly List<double> _faseModulante = new();
    private readonly Random _aleatorio;
    private readonly int _muestrasPorBloque;
    private readonly bool _tiempoReal;
    private CancellationTokenSource? _cancelacion;
    private Task? _tarea;
    private long _secuencia;
    private long _muestrasEmitidas;
    private double _frecuenciaCentralHz;
    private bool _hayGauss;
    private double _gaussGuardado;
    private int _impulsoRestante;
    private float[] _buffer;

    /// <inheritdoc />
    public string Nombre => "Generador sintetico";

    /// <inheritdoc />
    public EstadoFuenteIq Estado { get; private set; } = EstadoFuenteIq.Desconectada;

    /// <inheritdoc />
    public string? UltimoMotivo => null;

    /// <inheritdoc />
    public double TasaHz { get; }

    /// <inheritdoc />
    public double FrecuenciaCentralHz => _frecuenciaCentralHz;

    /// <inheritdoc />
    public bool AdmiteCambiarFrecuencia => true;

    /// <summary>Desviacion tipica del ruido por componente (I y Q), con la que se fija la relacion senal a ruido.</summary>
    public double SigmaRuido { get; set; }

    /// <summary>Desvio del oscilador en ppm: el centro REAL es el nominal por (1 + ppm x 10^-6), pero los bloques informan del nominal (simula un receptor sin corregir).</summary>
    public double ErrorOsciladorPpm { get; set; }

    /// <summary>Muestras emitidas desde el inicio.</summary>
    public long MuestrasEmitidas => Interlocked.Read(ref _muestrasEmitidas);

    /// <inheritdoc />
    public event Action<BloqueIq>? BloqueRecibido;

    /// <inheritdoc />
    public event Action<CambioEstadoFuenteIq>? EstadoCambiado;

    /// <summary>Crea el generador.</summary>
    /// <param name="tasaHz">Tasa de muestreo IQ.</param>
    /// <param name="frecuenciaCentralHz">Frecuencia central.</param>
    /// <param name="semilla">Semilla del ruido (determinista).</param>
    /// <param name="muestrasPorBloque">Muestras por bloque emitido.</param>
    /// <param name="tiempoReal">True para emitir al ritmo real al iniciar.</param>
    public FuenteIqSintetica(double tasaHz, double frecuenciaCentralHz, int semilla = 12345, int muestrasPorBloque = 8192, bool tiempoReal = false)
    {
        if (tasaHz <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(tasaHz));
        }

        TasaHz = tasaHz;
        _frecuenciaCentralHz = frecuenciaCentralHz;
        _aleatorio = new Random(semilla);
        _muestrasPorBloque = muestrasPorBloque;
        _tiempoReal = tiempoReal;
        _buffer = new float[2 * muestrasPorBloque];
    }

    /// <summary>Calcula la desviacion tipica del ruido para una SNR en un ancho de banda dado.</summary>
    /// <param name="potenciaSenal">Potencia de la senal (amplitud al cuadrado para una portadora compleja).</param>
    /// <param name="snrDb">Relacion senal a ruido deseada en dB.</param>
    /// <param name="anchoBandaHz">Ancho de banda donde se mide el ruido.</param>
    /// <param name="tasaHz">Tasa de muestreo.</param>
    /// <returns>Sigma por componente I o Q.</returns>
    public static double SigmaParaSnr(double potenciaSenal, double snrDb, double anchoBandaHz, double tasaHz)
    {
        double potenciaRuidoEnBanda = potenciaSenal / Math.Pow(10.0, snrDb / 10.0);
        double potenciaRuidoTotal = potenciaRuidoEnBanda * tasaHz / anchoBandaHz;
        return Math.Sqrt(potenciaRuidoTotal / 2.0);
    }

    /// <summary>Anade un componente.</summary>
    /// <param name="componente">Componente.</param>
    /// <returns>Esta misma fuente.</returns>
    public FuenteIqSintetica Anadir(ComponenteSintetico componente)
    {
        ArgumentNullException.ThrowIfNull(componente);
        lock (_bloqueo)
        {
            _componentes.Add(componente);
            _fasePortadora.Add(0.0);
            _faseModulante.Add(0.0);
        }

        return this;
    }

    /// <summary>Quita un componente (simula que una senal desaparece).</summary>
    /// <param name="componente">Componente anadido antes.</param>
    /// <returns>True si estaba.</returns>
    public bool Quitar(ComponenteSintetico componente)
    {
        lock (_bloqueo)
        {
            int i = _componentes.IndexOf(componente);
            if (i < 0)
            {
                return false;
            }

            _componentes.RemoveAt(i);
            _fasePortadora.RemoveAt(i);
            _faseModulante.RemoveAt(i);
            return true;
        }
    }

    /// <summary>Genera un bloque y lo devuelve sin emitirlo (para pruebas directas).</summary>
    /// <param name="muestras">Muestras complejas.</param>
    /// <returns>Datos entrelazados.</returns>
    public float[] Generar(int muestras)
    {
        float[] destino = new float[2 * muestras];
        lock (_bloqueo)
        {
            GenerarEn(destino, muestras);
        }

        return destino;
    }

    /// <summary>Emite bloques de forma sincrona y determinista (modo manual de las pruebas).</summary>
    /// <param name="bloques">Numero de bloques.</param>
    public void EmitirBloques(int bloques)
    {
        for (int b = 0; b < bloques; b++)
        {
            EmitirUno();
        }
    }

    /// <inheritdoc />
    public Task IniciarAsync(CancellationToken ct = default)
    {
        CambiarEstado(EstadoFuenteIq.Activa, null);
        if (_tiempoReal && _tarea is null)
        {
            _cancelacion = new CancellationTokenSource();
            CancellationToken token = _cancelacion.Token;
            _tarea = Task.Factory.StartNew(() => BucleTiempoReal(token), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task DetenerAsync(CancellationToken ct = default)
    {
        CancellationTokenSource? cancelacion = _cancelacion;
        Task? tarea = _tarea;
        _cancelacion = null;
        _tarea = null;
        if (cancelacion is not null)
        {
            await cancelacion.CancelAsync().ConfigureAwait(false);
        }

        if (tarea is not null)
        {
            try
            {
                await tarea.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Parada normal.
            }
        }

        cancelacion?.Dispose();
        CambiarEstado(EstadoFuenteIq.Desconectada, null);
    }

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            _frecuenciaCentralHz = frecuenciaHz;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarGananciaAsync(double gananciaDb, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await DetenerAsync().ConfigureAwait(false);

    private void BucleTiempoReal(CancellationToken ct)
    {
        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();
        double segundosPorBloque = _muestrasPorBloque / TasaHz;
        long emitidos = 0;
        while (!ct.IsCancellationRequested)
        {
            double debido = emitidos * segundosPorBloque;
            double espera = debido - reloj.Elapsed.TotalSeconds;
            if (espera > 0.001)
            {
                Thread.Sleep(TimeSpan.FromSeconds(Math.Min(espera, 0.05)));
                continue;
            }

            EmitirUno();
            emitidos++;
        }
    }

    private void EmitirUno()
    {
        BloqueIq bloque;
        lock (_bloqueo)
        {
            GenerarEn(_buffer, _muestrasPorBloque);
            bloque = new BloqueIq(_buffer.AsMemory(0, 2 * _muestrasPorBloque), _frecuenciaCentralHz, TasaHz, _secuencia++, DateTimeOffset.UtcNow);
            Interlocked.Add(ref _muestrasEmitidas, _muestrasPorBloque);
        }

        BloqueRecibido?.Invoke(bloque);
    }

    private void GenerarEn(float[] destino, int muestras)
    {
        double dosPi = 2.0 * Math.PI;
        int n = _componentes.Count;
        double[] incrementoPortadora = new double[n];
        double[] incrementoModulante = new double[n];
        for (int c = 0; c < n; c++)
        {
            ComponenteSintetico componente = _componentes[c];
            double frecuencia = componente.FrecuenciaHz;
            switch (componente)
            {
                case AmSintetico am:
                    incrementoModulante[c] = dosPi * am.TonoHz / TasaHz;
                    break;
                case FmSintetico fm:
                    incrementoModulante[c] = dosPi * fm.TonoHz / TasaHz;
                    break;
                case BandaLateralSintetica bl:
                    frecuencia += bl.Superior ? bl.TonoHz : -bl.TonoHz;
                    break;
            }

            incrementoPortadora[c] = dosPi * (frecuencia - (_frecuenciaCentralHz * (1.0 + (ErrorOsciladorPpm * 1e-6)))) / TasaHz;
        }

        for (int k = 0; k < muestras; k++)
        {
            double re = 0.0;
            double im = 0.0;
            for (int c = 0; c < n; c++)
            {
                ComponenteSintetico componente = _componentes[c];
                double fase = _fasePortadora[c];
                double amplitud = componente.Amplitud;
                switch (componente)
                {
                    case TonoSintetico tono:
                        if (tono.PeriodoManipulacionMs > 0.0)
                        {
                            double periodoMuestras = tono.PeriodoManipulacionMs / 1000.0 * TasaHz;
                            long posicion = _muestrasEmitidas + k;
                            amplitud = (posicion % (long)(2 * periodoMuestras)) < periodoMuestras ? amplitud : 0.0;
                        }

                        break;
                    case AmSintetico am:
                        amplitud *= 1.0 + (am.Indice * Math.Cos(_faseModulante[c]));
                        break;
                    case FmSintetico fm:
                        fase += fm.DesviacionHz / fm.TonoHz * Math.Sin(_faseModulante[c]);
                        break;
                    case ImpulsosSinteticos impulsos:
                        amplitud = 0.0;
                        if (_impulsoRestante > 0)
                        {
                            amplitud = impulsos.Amplitud;
                            _impulsoRestante--;
                        }
                        else if (_aleatorio.NextDouble() < impulsos.PorSegundo / TasaHz)
                        {
                            _impulsoRestante = impulsos.Muestras - 1;
                            amplitud = impulsos.Amplitud;
                        }

                        fase = _aleatorio.NextDouble() * dosPi;
                        break;
                }

                re += amplitud * Math.Cos(fase);
                im += amplitud * Math.Sin(fase);

                _fasePortadora[c] += incrementoPortadora[c];
                if (_fasePortadora[c] > Math.PI)
                {
                    _fasePortadora[c] -= dosPi;
                }
                else if (_fasePortadora[c] < -Math.PI)
                {
                    _fasePortadora[c] += dosPi;
                }

                _faseModulante[c] += incrementoModulante[c];
                if (_faseModulante[c] > dosPi)
                {
                    _faseModulante[c] -= dosPi;
                }
            }

            if (SigmaRuido > 0.0)
            {
                re += SigmaRuido * Gaussiano();
                im += SigmaRuido * Gaussiano();
            }

            destino[2 * k] = (float)re;
            destino[(2 * k) + 1] = (float)im;
        }
    }

    private double Gaussiano()
    {
        if (_hayGauss)
        {
            _hayGauss = false;
            return _gaussGuardado;
        }

        double u1 = 1.0 - _aleatorio.NextDouble();
        double u2 = _aleatorio.NextDouble();
        double radio = Math.Sqrt(-2.0 * Math.Log(u1));
        _gaussGuardado = radio * Math.Sin(2.0 * Math.PI * u2);
        _hayGauss = true;
        return radio * Math.Cos(2.0 * Math.PI * u2);
    }

    private void CambiarEstado(EstadoFuenteIq estado, string? motivo)
    {
        Estado = estado;
        EstadoCambiado?.Invoke(new CambioEstadoFuenteIq(estado, motivo));
    }
}
