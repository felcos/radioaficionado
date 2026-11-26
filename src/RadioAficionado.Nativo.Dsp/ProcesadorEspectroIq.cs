namespace RadioAficionado.Nativo.Dsp;

/// <summary>
/// Calcula el espectro de una señal IQ compleja (de -fs/2 a +fs/2 respecto a la frecuencia central) con una FFT
/// compleja y ventana de Hann. A diferencia de la FFT real sobre la magnitud, distingue las frecuencias positivas de las
/// negativas y no pliega el espectro ni crea imágenes falsas.
/// </summary>
/// <remarks>
/// Cómo se usa: se crea con la tasa de muestreo y el tamaño de la FFT (potencia de 2); cada llamada a
/// <see cref="Procesar"/> recibe exactamente <c>tamano</c> muestras I y Q y devuelve una línea con <c>tamano</c> bins
/// ordenados de menor a mayor frecuencia (el bin 0 es -fs/2 y el bin central es la portadora).
/// </remarks>
public sealed class ProcesadorEspectroIq : IDisposable
{
    private const double PisoMinimoDb = -120.0;

    private readonly int _tamano;
    private readonly double _tasaDeMuestreoHz;
    private readonly double _resolucionHz;
    private readonly int[] _inversionBits;
    private readonly double[] _twiddleReales;
    private readonly double[] _twiddleImaginarios;
    private readonly double[] _ventana;
    private bool _descartado;

    /// <summary>Tamaño de la FFT (número de muestras por línea).</summary>
    public int Tamano => _tamano;

    /// <summary>
    /// Crea el procesador.
    /// </summary>
    /// <param name="tasaDeMuestreoHz">Tasa de muestreo IQ en Hz (mayor que 0).</param>
    /// <param name="tamanoFft">Tamaño de la FFT: potencia de 2 mayor o igual a 2.</param>
    /// <exception cref="ArgumentOutOfRangeException">Si la tasa no es positiva.</exception>
    /// <exception cref="ArgumentException">Si el tamaño no es potencia de 2.</exception>
    public ProcesadorEspectroIq(double tasaDeMuestreoHz, int tamanoFft = 2048)
    {
        if (tasaDeMuestreoHz <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(tasaDeMuestreoHz), tasaDeMuestreoHz, "La tasa de muestreo debe ser mayor que 0.");
        }

        if (tamanoFft < 2 || (tamanoFft & (tamanoFft - 1)) != 0)
        {
            throw new ArgumentException($"El tamaño de la FFT debe ser una potencia de 2 mayor o igual a 2. Valor recibido: {tamanoFft}.", nameof(tamanoFft));
        }

        _tamano = tamanoFft;
        _tasaDeMuestreoHz = tasaDeMuestreoHz;
        _resolucionHz = tasaDeMuestreoHz / tamanoFft;

        int bits = (int)Math.Log2(tamanoFft);
        _inversionBits = new int[tamanoFft];
        for (int i = 0; i < tamanoFft; i++)
        {
            int invertido = 0;
            int valor = i;
            for (int b = 0; b < bits; b++)
            {
                invertido = (invertido << 1) | (valor & 1);
                valor >>= 1;
            }

            _inversionBits[i] = invertido;
        }

        _twiddleReales = new double[tamanoFft / 2];
        _twiddleImaginarios = new double[tamanoFft / 2];
        for (int k = 0; k < tamanoFft / 2; k++)
        {
            double angulo = -2.0 * Math.PI * k / tamanoFft;
            _twiddleReales[k] = Math.Cos(angulo);
            _twiddleImaginarios[k] = Math.Sin(angulo);
        }

        _ventana = new double[tamanoFft];
        for (int i = 0; i < tamanoFft; i++)
        {
            _ventana[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (tamanoFft - 1)));
        }
    }

    /// <summary>
    /// Calcula una línea de espectro a partir de <c>tamano</c> muestras I y Q.
    /// </summary>
    /// <param name="muestrasI">Componente en fase.</param>
    /// <param name="muestrasQ">Componente en cuadratura.</param>
    /// <returns>Línea con <c>tamano</c> bins de -fs/2 a +fs/2 menos una resolución (frecuencias relativas a la portadora).</returns>
    /// <exception cref="ArgumentException">Si alguna entrada no tiene exactamente <c>tamano</c> muestras.</exception>
    public LineaEspectro Procesar(ReadOnlySpan<double> muestrasI, ReadOnlySpan<double> muestrasQ)
    {
        ObjectDisposedException.ThrowIf(_descartado, this);

        if (muestrasI.Length != _tamano || muestrasQ.Length != _tamano)
        {
            throw new ArgumentException($"Se esperaban {_tamano} muestras I y Q pero se recibieron {muestrasI.Length} y {muestrasQ.Length}.");
        }

        double[] re = new double[_tamano];
        double[] im = new double[_tamano];
        for (int i = 0; i < _tamano; i++)
        {
            int destino = _inversionBits[i];
            re[destino] = muestrasI[i] * _ventana[i];
            im[destino] = muestrasQ[i] * _ventana[i];
        }

        for (int tamanoGrupo = 2; tamanoGrupo <= _tamano; tamanoGrupo <<= 1)
        {
            int mitad = tamanoGrupo >> 1;
            int paso = _tamano / tamanoGrupo;
            for (int grupo = 0; grupo < _tamano; grupo += tamanoGrupo)
            {
                for (int k = 0; k < mitad; k++)
                {
                    int par = grupo + k;
                    int impar = par + mitad;
                    double wr = _twiddleReales[k * paso];
                    double wi = _twiddleImaginarios[k * paso];
                    double productoRe = wr * re[impar] - wi * im[impar];
                    double productoIm = wr * im[impar] + wi * re[impar];
                    re[impar] = re[par] - productoRe;
                    im[impar] = im[par] - productoIm;
                    re[par] += productoRe;
                    im[par] += productoIm;
                }
            }
        }

        // fftshift: el bin 0 del resultado es la frecuencia más negativa (-fs/2).
        double[] magnitudesDb = new double[_tamano];
        int desplazamiento = _tamano / 2;
        for (int k = 0; k < _tamano; k++)
        {
            int origen = (k + desplazamiento) % _tamano;
            double magnitud = Math.Sqrt(re[origen] * re[origen] + im[origen] * im[origen]) / _tamano;
            magnitudesDb[k] = magnitud < 1e-12 ? PisoMinimoDb : Math.Max(20.0 * Math.Log10(magnitud), PisoMinimoDb);
        }

        return new LineaEspectro
        {
            MarcaDeTiempo = DateTimeOffset.UtcNow,
            MagnitudesDb = magnitudesDb,
            ResolucionHz = _resolucionHz,
            FrecuenciaMinHz = -_tasaDeMuestreoHz / 2.0,
            FrecuenciaMaxHz = _tasaDeMuestreoHz / 2.0 - _resolucionHz
        };
    }

    /// <summary>Libera el procesador.</summary>
    public void Dispose()
    {
        _descartado = true;
    }
}
