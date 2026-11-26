namespace RadioAficionado.Nativo.Dsp.Sdr;

/// <summary>
/// Diseno de filtros FIR de fase lineal con ventana de Kaiser (tecnica de dominio publico). Sirve para los filtros de canal y de
/// diezmado de los receptores virtuales.
/// </summary>
public static class DisenoFir
{
    /// <summary>
    /// Disena un filtro pasa bajos. Las frecuencias son normalizadas (ciclos por muestra, entre 0 y 0,5).
    /// </summary>
    /// <param name="corte">Frecuencia de corte (centro de la banda de transicion).</param>
    /// <param name="transicion">Ancho de la banda de transicion.</param>
    /// <param name="atenuacionDb">Atenuacion en la banda de rechazo en dB.</param>
    /// <param name="maximoTaps">Limite de coeficientes.</param>
    /// <returns>Coeficientes (longitud impar, ganancia 1 en continua).</returns>
    public static float[] PasaBajos(double corte, double transicion, double atenuacionDb = 60.0, int maximoTaps = 4095)
    {
        if (corte <= 0.0 || corte > 0.5)
        {
            throw new ArgumentOutOfRangeException(nameof(corte), corte, "El corte normalizado debe estar entre 0 y 0,5.");
        }

        if (transicion <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(transicion), transicion, "La transicion debe ser positiva.");
        }

        int n = (int)Math.Ceiling((atenuacionDb - 7.95) / (14.36 * transicion)) + 1;
        n = Math.Clamp(n, 3, maximoTaps);
        if ((n & 1) == 0)
        {
            n++;
            if (n > maximoTaps)
            {
                n -= 2;
            }
        }

        double beta = BetaKaiser(atenuacionDb);
        double denominador = Bessel0(beta);
        double mitad = (n - 1) / 2.0;
        double[] h = new double[n];
        double suma = 0.0;
        for (int i = 0; i < n; i++)
        {
            double m = i - mitad;
            double sinc = Math.Abs(m) < 1e-12 ? 2.0 * corte : Math.Sin(2.0 * Math.PI * corte * m) / (Math.PI * m);
            double r = m / (mitad == 0 ? 1.0 : mitad);
            double ventana = Bessel0(beta * Math.Sqrt(Math.Max(0.0, 1.0 - r * r))) / denominador;
            h[i] = sinc * ventana;
            suma += h[i];
        }

        float[] resultado = new float[n];
        for (int i = 0; i < n; i++)
        {
            resultado[i] = (float)(h[i] / suma);
        }

        return resultado;
    }

    /// <summary>
    /// Desplaza en frecuencia un filtro pasa bajos para obtener un filtro paso banda de coeficientes complejos centrado en
    /// <paramref name="centro"/>. La ganancia en el centro sigue siendo 1.
    /// </summary>
    /// <param name="pasaBajos">Coeficientes reales del pasa bajos.</param>
    /// <param name="centro">Centro normalizado (ciclos por muestra, positivo o negativo).</param>
    /// <returns>Parte real e imaginaria de los coeficientes.</returns>
    public static (float[] Real, float[] Imaginaria) Desplazar(float[] pasaBajos, double centro)
    {
        ArgumentNullException.ThrowIfNull(pasaBajos);
        int n = pasaBajos.Length;
        double mitad = (n - 1) / 2.0;
        float[] re = new float[n];
        float[] im = new float[n];
        for (int i = 0; i < n; i++)
        {
            double fase = 2.0 * Math.PI * centro * (i - mitad);
            re[i] = (float)(pasaBajos[i] * Math.Cos(fase));
            im[i] = (float)(pasaBajos[i] * Math.Sin(fase));
        }

        return (re, im);
    }

    /// <summary>Parametro beta de la ventana de Kaiser para una atenuacion dada.</summary>
    /// <param name="atenuacionDb">Atenuacion en dB.</param>
    /// <returns>Beta.</returns>
    public static double BetaKaiser(double atenuacionDb)
    {
        if (atenuacionDb > 50.0)
        {
            return 0.1102 * (atenuacionDb - 8.7);
        }

        if (atenuacionDb >= 21.0)
        {
            return (0.5842 * Math.Pow(atenuacionDb - 21.0, 0.4)) + (0.07886 * (atenuacionDb - 21.0));
        }

        return 0.0;
    }

    /// <summary>Funcion de Bessel modificada de orden 0 (serie).</summary>
    /// <param name="x">Argumento.</param>
    /// <returns>I0(x).</returns>
    public static double Bessel0(double x)
    {
        double suma = 1.0;
        double termino = 1.0;
        double cuarto = x * x / 4.0;
        for (int k = 1; k < 60; k++)
        {
            termino *= cuarto / ((double)k * k);
            suma += termino;
            if (termino < suma * 1e-16)
            {
                break;
            }
        }

        return suma;
    }
}
