namespace RadioAficionado.Nativo.Dsp.Sdr;

/// <summary>Demodulador que convierte banda base compleja (I/Q entrelazadas) en audio real.</summary>
public interface IDemodulador
{
    /// <summary>Demodula un bloque.</summary>
    /// <param name="iq">Banda base compleja entrelazada.</param>
    /// <param name="audio">Destino (al menos <c>iq.Length / 2</c> muestras).</param>
    /// <returns>Muestras de audio escritas.</returns>
    int Procesar(ReadOnlySpan<float> iq, Span<float> audio);

    /// <summary>Reinicia el estado interno.</summary>
    void Reiniciar();
}

/// <summary>
/// Demodulador de AM por envolvente: calcula la magnitud y le quita la continua con un seguidor lento de la portadora. La salida esta
/// normalizada: una modulacion del 100 % da amplitud 1.
/// </summary>
public sealed class DemoduladorAm : IDemodulador
{
    private readonly double _alfa;
    private readonly long _muestrasRapidas;
    private double _media = -1.0;
    private long _contador;

    /// <summary>Crea el demodulador.</summary>
    /// <param name="tasaHz">Tasa de la banda base.</param>
    /// <param name="constanteTiempoS">Constante de tiempo del seguidor de portadora (el corte inferior del audio es 1/(2 pi tau)).</param>
    public DemoduladorAm(double tasaHz, double constanteTiempoS = 0.05)
    {
        _alfa = 1.0 - Math.Exp(-1.0 / (tasaHz * constanteTiempoS));
        _muestrasRapidas = (long)(tasaHz * 0.1);
    }

    /// <inheritdoc />
    public int Procesar(ReadOnlySpan<float> iq, Span<float> audio)
    {
        int n = iq.Length / 2;
        for (int k = 0; k < n; k++)
        {
            double magnitud = Math.Sqrt((iq[2 * k] * (double)iq[2 * k]) + (iq[(2 * k) + 1] * (double)iq[(2 * k) + 1]));
            if (_media < 0.0)
            {
                _media = magnitud;
            }
            else
            {
                // Los primeros 100 ms el seguidor es rapido para engancharse a la portadora tras el arranque de los filtros.
                double alfa = _contador < _muestrasRapidas ? Math.Max(_alfa, 0.05) : _alfa;
                _media += alfa * (magnitud - _media);
            }

            _contador++;
            audio[k] = _media < 1e-6 ? 0f : (float)Math.Clamp((magnitud / _media) - 1.0, -1.0, 3.0);
        }

        return n;
    }

    /// <inheritdoc />
    public void Reiniciar()
    {
        _media = -1.0;
        _contador = 0;
    }
}

/// <summary>
/// Demodulador de FM por discriminador de cuadratura (fase de z[n] x conj(z[n-1])). La salida vale 1 con la desviacion maxima
/// configurada. Admite desenfasis (50 us en Europa, 75 us en America) para FM de banda ancha.
/// </summary>
public sealed class DemoduladorFm : IDemodulador
{
    private readonly float _escala;
    private readonly float _alfaDesenfasis;
    private float _anteriorRe = 1f;
    private float _anteriorIm;
    private float _estadoDesenfasis;

    /// <summary>Crea el demodulador.</summary>
    /// <param name="tasaHz">Tasa de la banda base.</param>
    /// <param name="desviacionMaximaHz">Desviacion que corresponde a salida 1 (5 kHz estrecha, 75 kHz ancha).</param>
    /// <param name="desenfasisS">Constante de desenfasis en segundos (0 = sin desenfasis).</param>
    public DemoduladorFm(double tasaHz, double desviacionMaximaHz, double desenfasisS = 0.0)
    {
        _escala = (float)(tasaHz / (2.0 * Math.PI * desviacionMaximaHz));
        _alfaDesenfasis = desenfasisS > 0.0 ? (float)(1.0 - Math.Exp(-1.0 / (tasaHz * desenfasisS))) : 1f;
    }

    /// <inheritdoc />
    public int Procesar(ReadOnlySpan<float> iq, Span<float> audio)
    {
        int n = iq.Length / 2;
        for (int k = 0; k < n; k++)
        {
            float re = iq[2 * k];
            float im = iq[(2 * k) + 1];
            float cruzado = (im * _anteriorRe) - (re * _anteriorIm);
            float punto = (re * _anteriorRe) + (im * _anteriorIm);
            _anteriorRe = re;
            _anteriorIm = im;
            float x = MathF.Atan2(cruzado, punto) * _escala;
            _estadoDesenfasis += _alfaDesenfasis * (x - _estadoDesenfasis);
            audio[k] = _estadoDesenfasis;
        }

        return n;
    }

    /// <inheritdoc />
    public void Reiniciar()
    {
        _anteriorRe = 1f;
        _anteriorIm = 0f;
        _estadoDesenfasis = 0f;
    }
}

/// <summary>
/// Demodulador de banda lateral: toma la parte real de la senal compleja ya filtrada con un filtro de paso banda asimetrico (el filtro
/// de canal elige la banda lateral superior o inferior). El audio queda en su frecuencia correcta.
/// </summary>
public sealed class DemoduladorBandaLateral : IDemodulador
{
    /// <summary>True para banda lateral superior.</summary>
    public bool EsSuperior { get; }

    /// <summary>Crea el demodulador.</summary>
    /// <param name="esSuperior">True para USB, false para LSB.</param>
    public DemoduladorBandaLateral(bool esSuperior)
    {
        EsSuperior = esSuperior;
    }

    /// <inheritdoc />
    public int Procesar(ReadOnlySpan<float> iq, Span<float> audio)
    {
        int n = iq.Length / 2;
        for (int k = 0; k < n; k++)
        {
            audio[k] = iq[2 * k];
        }

        return n;
    }

    /// <inheritdoc />
    public void Reiniciar()
    {
    }
}

/// <summary>
/// Demodulador de CW: igual que una banda lateral superior con el filtro centrado en el tono de escucha, de modo que la portadora
/// (0 Hz) se oye como un tono de <see cref="TonoHz"/> con el filtro estrecho activo.
/// </summary>
public sealed class DemoduladorCw : IDemodulador
{
    /// <summary>Tono de escucha en Hz.</summary>
    public double TonoHz { get; }

    /// <summary>Crea el demodulador.</summary>
    /// <param name="tonoHz">Tono de escucha.</param>
    public DemoduladorCw(double tonoHz)
    {
        TonoHz = tonoHz;
    }

    /// <inheritdoc />
    public int Procesar(ReadOnlySpan<float> iq, Span<float> audio)
    {
        int n = iq.Length / 2;
        for (int k = 0; k < n; k++)
        {
            audio[k] = iq[2 * k];
        }

        return n;
    }

    /// <inheritdoc />
    public void Reiniciar()
    {
    }
}
