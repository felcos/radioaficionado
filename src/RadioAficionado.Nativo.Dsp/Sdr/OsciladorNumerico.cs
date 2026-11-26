namespace RadioAficionado.Nativo.Dsp.Sdr;

/// <summary>
/// Oscilador numerico (NCO) con mezclador complejo: desplaza una senal IQ en frecuencia multiplicandola por un fasor rotatorio. Se usa
/// para llevar la frecuencia del receptor virtual a 0 Hz (banda base).
/// </summary>
public sealed class OsciladorNumerico
{
    private double _cr = 1.0;
    private double _ci;
    private double _wr = 1.0;
    private double _wi;

    /// <summary>Frecuencia de mezcla actual en Hz (signo: positivo baja una senal situada en +f hasta 0 Hz).</summary>
    public double FrecuenciaHz { get; private set; }

    /// <summary>Fija la frecuencia a eliminar; la fase se conserva (sin saltos).</summary>
    /// <param name="frecuenciaHz">Desplazamiento de la senal respecto al centro, en Hz.</param>
    /// <param name="tasaHz">Tasa de muestreo IQ.</param>
    public void Establecer(double frecuenciaHz, double tasaHz)
    {
        if (tasaHz <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(tasaHz));
        }

        FrecuenciaHz = frecuenciaHz;
        double paso = -2.0 * Math.PI * frecuenciaHz / tasaHz;
        _wr = Math.Cos(paso);
        _wi = Math.Sin(paso);
    }

    /// <summary>Mezcla el bloque en el sitio (muestras entrelazadas I/Q).</summary>
    /// <param name="iq">Bloque entrelazado.</param>
    public void Mezclar(Span<float> iq)
    {
        double cr = _cr;
        double ci = _ci;
        double wr = _wr;
        double wi = _wi;
        for (int k = 0; k + 1 < iq.Length; k += 2)
        {
            double xr = iq[k];
            double xi = iq[k + 1];
            iq[k] = (float)((xr * cr) - (xi * ci));
            iq[k + 1] = (float)((xr * ci) + (xi * cr));
            double nr = (cr * wr) - (ci * wi);
            ci = (cr * wi) + (ci * wr);
            cr = nr;
        }

        double norma = Math.Sqrt((cr * cr) + (ci * ci));
        _cr = cr / norma;
        _ci = ci / norma;
    }
}
