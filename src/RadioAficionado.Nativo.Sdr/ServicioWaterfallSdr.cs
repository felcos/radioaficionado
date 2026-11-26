using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Nativo.Dsp;

namespace RadioAficionado.Nativo.Sdr;

/// <summary>
/// Servicio de waterfall especializado para fuentes SDR.
/// Se suscribe a las muestras IQ de un <see cref="IReceptorSdr"/>,
/// las convierte a audio mono mediante <see cref="IConvertidorIqAAudio"/>
/// y genera líneas de espectro para el waterfall en tiempo real.
/// Usa buffer con solapamiento del 50% (mismo patrón que <see cref="ServicioWaterfall"/>).
/// </summary>
public sealed class ServicioWaterfallSdr : IServicioWaterfallSdr
{
    private readonly IConvertidorIqAAudio _convertidor;
    private readonly ILogger<ServicioWaterfallSdr> _logger;
    private readonly object _bloqueo = new();

    private IReceptorSdr? _receptor;
    private ProcesadorEspectroIq? _procesador;
    private double[]? _bufferI;
    private double[]? _bufferQ;
    private int _posicionBuffer;
    private bool _descartado;

    /// <inheritdoc />
    public bool EstaActivo { get; private set; }

    /// <inheritdoc />
    public int TamanoFft { get; private set; } = 1024;

    /// <inheritdoc />
    public int TasaDeMuestreoHz { get; private set; }

    /// <inheritdoc />
    public FuenteDeDatosWaterfall FuenteDeDatos { get; private set; } = FuenteDeDatosWaterfall.Ninguna;

    /// <inheritdoc />
    public event EventHandler<LineaEspectroEventArgs>? LineaEspectroGenerada;

    /// <summary>
    /// Crea una nueva instancia del servicio de waterfall SDR.
    /// </summary>
    /// <param name="convertidor">Convertidor de muestras IQ a audio mono.</param>
    /// <param name="logger">Logger para diagnóstico.</param>
    public ServicioWaterfallSdr(
        IConvertidorIqAAudio convertidor,
        ILogger<ServicioWaterfallSdr> logger)
    {
        _convertidor = convertidor ?? throw new ArgumentNullException(nameof(convertidor));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public Task IniciarConSdrAsync(IReceptorSdr receptor, int tamanoFft = 2048, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_descartado, this);
        ArgumentNullException.ThrowIfNull(receptor, nameof(receptor));

        if (EstaActivo)
        {
            _logger.LogWarning("El waterfall SDR ya está activo. Deteniéndolo primero.");
            DetenerInterno();
        }

        TamanoFft = tamanoFft;
        // Usar la tasa de muestreo del SDR (convertir de double a int)
        TasaDeMuestreoHz = (int)receptor.TasaDeMuestreoHz;
        _procesador = new ProcesadorEspectroIq(TasaDeMuestreoHz, tamanoFft);
        _bufferI = new double[tamanoFft];
        _bufferQ = new double[tamanoFft];
        _posicionBuffer = 0;

        _receptor = receptor;
        _receptor.MuestrasRecibidas += AlRecibirMuestrasIq;

        EstaActivo = true;
        FuenteDeDatos = FuenteDeDatosWaterfall.Sdr;

        _logger.LogInformation(
            "Waterfall SDR iniciado. FFT: {TamanoFft}, Tasa: {TasaMuestreo} Hz.",
            tamanoFft, TasaDeMuestreoHz);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DetenerAsync(CancellationToken ct = default)
    {
        DetenerInterno();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void ConfigurarConvertidor(double gananciaDigital)
    {
        _convertidor.GananciaDigital = gananciaDigital;

        _logger.LogDebug("Ganancia digital del convertidor IQ configurada a {Ganancia}.", gananciaDigital);
    }

    /// <summary>
    /// Maneja las muestras IQ recibidas del receptor SDR.
    /// Convierte las muestras IQ a audio mono, las acumula en el buffer
    /// y genera líneas de espectro cuando el buffer está lleno.
    /// </summary>
    private void AlRecibirMuestrasIq(object? sender, MuestrasSdrEventArgs e)
    {
        if (!EstaActivo || _procesador is null || _bufferI is null || _bufferQ is null)
        {
            return;
        }

        try
        {
            // La FFT se calcula sobre la senal IQ COMPLEJA (no sobre la magnitud): asi se distinguen las frecuencias
            // positivas de las negativas y no aparecen imagenes falsas. La ganancia digital escala la amplitud IQ.
            double ganancia = _convertidor.GananciaDigital;
            int total = Math.Min(e.MuestrasI.Length, e.MuestrasQ.Length);
            int posicionDatos = 0;

            while (posicionDatos < total)
            {
                int espacioDisponible = TamanoFft - _posicionBuffer;
                int muestrasACopiar = Math.Min(espacioDisponible, total - posicionDatos);

                lock (_bloqueo)
                {
                    for (int i = 0; i < muestrasACopiar; i++)
                    {
                        _bufferI[_posicionBuffer + i] = e.MuestrasI[posicionDatos + i] * ganancia;
                        _bufferQ[_posicionBuffer + i] = e.MuestrasQ[posicionDatos + i] * ganancia;
                    }

                    _posicionBuffer += muestrasACopiar;
                }

                posicionDatos += muestrasACopiar;

                if (_posicionBuffer >= TamanoFft)
                {
                    GenerarLineaEspectro(e.FrecuenciaCentralHz);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al procesar muestras IQ para el waterfall.");
        }
    }

    /// <summary>
    /// Genera una línea de espectro a partir del buffer acumulado
    /// y dispara el evento para que el waterfall se actualice.
    /// Mantiene 50% de solapamiento copiando la segunda mitad al inicio.
    /// </summary>
    /// <param name="frecuenciaCentralHz">Frecuencia central del SDR en Hz.</param>
    private void GenerarLineaEspectro(double frecuenciaCentralHz)
    {
        if (_procesador is null || _bufferI is null || _bufferQ is null)
        {
            return;
        }

        LineaEspectro linea;

        lock (_bloqueo)
        {
            linea = _procesador.Procesar(_bufferI.AsSpan(0, TamanoFft), _bufferQ.AsSpan(0, TamanoFft));

            // Mantener 50% de solapamiento: copiar segunda mitad al inicio
            int mitad = TamanoFft / 2;
            Array.Copy(_bufferI, mitad, _bufferI, 0, mitad);
            Array.Copy(_bufferQ, mitad, _bufferQ, 0, mitad);
            _posicionBuffer = mitad;
        }

        // Calcular frecuencias basadas en la frecuencia central del SDR
        // Las frecuencias de la linea son relativas a la portadora (-fs/2 .. +fs/2): se desplazan a la frecuencia central.
        double frecuenciaMinHz = frecuenciaCentralHz + linea.FrecuenciaMinHz;
        double frecuenciaMaxHz = frecuenciaCentralHz + linea.FrecuenciaMaxHz;

        LineaEspectroEventArgs args = new()
        {
            MarcaDeTiempo = linea.MarcaDeTiempo,
            MagnitudesDb = linea.MagnitudesDb,
            ResolucionHz = linea.ResolucionHz,
            FrecuenciaMinHz = frecuenciaMinHz,
            FrecuenciaMaxHz = frecuenciaMaxHz
        };

        LineaEspectroGenerada?.Invoke(this, args);
    }

    /// <summary>
    /// Detiene el procesamiento de waterfall y libera los recursos internos.
    /// </summary>
    private void DetenerInterno()
    {
        if (!EstaActivo)
        {
            return;
        }

        if (_receptor is not null)
        {
            _receptor.MuestrasRecibidas -= AlRecibirMuestrasIq;
            _receptor = null;
        }

        _procesador?.Dispose();
        _procesador = null;
        _bufferI = null;
        _bufferQ = null;
        _posicionBuffer = 0;
        EstaActivo = false;
        FuenteDeDatos = FuenteDeDatosWaterfall.Ninguna;

        _logger.LogInformation("Waterfall SDR detenido.");
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (!_descartado)
        {
            _descartado = true;
            await DetenerAsync();
        }
    }
}
