using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>Utilidades de medida para las pruebas de SDR (SINAD, frecuencia, potencia) y una fuente IQ controlada a mano.</summary>
internal static class AnalisisSenal
{
    /// <summary>SINAD en dB de un tono de frecuencia conocida por ajuste de minimos cuadrados (continua, seno y coseno).</summary>
    public static double SinadDb(IReadOnlyList<float> x, double tasaHz, double frecuenciaHz, int descartar)
    {
        int n = x.Count - descartar;
        double w = 2.0 * Math.PI * frecuenciaHz / tasaHz;
        double[,] m = new double[3, 4];
        for (int i = 0; i < n; i++)
        {
            double[] b = { 1.0, Math.Cos(w * i), Math.Sin(w * i) };
            double v = x[i + descartar];
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    m[r, c] += b[r] * b[c];
                }

                m[r, 3] += b[r] * v;
            }
        }

        for (int col = 0; col < 3; col++)
        {
            int piv = col;
            for (int r = col + 1; r < 3; r++)
            {
                if (Math.Abs(m[r, col]) > Math.Abs(m[piv, col]))
                {
                    piv = r;
                }
            }

            for (int c = 0; c < 4; c++)
            {
                (m[col, c], m[piv, c]) = (m[piv, c], m[col, c]);
            }

            for (int r = 0; r < 3; r++)
            {
                if (r == col)
                {
                    continue;
                }

                double f = m[r, col] / m[col, col];
                for (int c = col; c < 4; c++)
                {
                    m[r, c] -= f * m[col, c];
                }
            }
        }

        double dc = m[0, 3] / m[0, 0];
        double a = m[1, 3] / m[1, 1];
        double bb = m[2, 3] / m[2, 2];
        double potenciaTono = ((a * a) + (bb * bb)) / 2.0;
        double residuo = 0.0;
        for (int i = 0; i < n; i++)
        {
            double ajuste = dc + (a * Math.Cos(w * i)) + (bb * Math.Sin(w * i));
            double e = x[i + descartar] - ajuste;
            residuo += e * e;
        }

        residuo = Math.Max(residuo / n, 1e-18);
        return 10.0 * Math.Log10(potenciaTono / residuo);
    }

    /// <summary>Potencia media del audio tras descartar un tramo inicial.</summary>
    public static double PotenciaDb(IReadOnlyList<float> x, int descartar)
    {
        double suma = 0.0;
        for (int i = descartar; i < x.Count; i++)
        {
            suma += x[i] * (double)x[i];
        }

        return 10.0 * Math.Log10(Math.Max(suma / (x.Count - descartar), 1e-18));
    }

    /// <summary>Amplitud del tono (ajuste por minimos cuadrados).</summary>
    public static double Amplitud(IReadOnlyList<float> x, double tasaHz, double frecuenciaHz, int descartar)
    {
        int n = x.Count - descartar;
        double re = 0.0;
        double im = 0.0;
        double w = 2.0 * Math.PI * frecuenciaHz / tasaHz;
        for (int i = 0; i < n; i++)
        {
            double v = x[i + descartar];
            re += v * Math.Cos(w * i);
            im += v * Math.Sin(w * i);
        }

        return 2.0 * Math.Sqrt((re * re) + (im * im)) / n;
    }

    /// <summary>Estimacion fina de la frecuencia de un tono (busqueda del maximo de la DTFT con seccion aurea).</summary>
    public static double EstimarFrecuenciaHz(IReadOnlyList<float> x, double tasaHz, double centroHz, double rangoHz, int descartar)
    {
        // Barrido grueso (la DTFT tiene lobulos laterales) y refinamiento por seccion aurea alrededor del maximo.
        double mejor = centroHz;
        double mejorValor = double.MinValue;
        for (double f = centroHz - rangoHz; f <= centroHz + rangoHz; f += 0.1)
        {
            double valor = Magnitud(x, tasaHz, f, descartar);
            if (valor > mejorValor)
            {
                mejorValor = valor;
                mejor = f;
            }
        }

        double bajo = mejor - 0.15;
        double alto = mejor + 0.15;
        double fi = (Math.Sqrt(5.0) - 1.0) / 2.0;
        double c = alto - (fi * (alto - bajo));
        double d = bajo + (fi * (alto - bajo));
        for (int it = 0; it < 60; it++)
        {
            if (Magnitud(x, tasaHz, c, descartar) > Magnitud(x, tasaHz, d, descartar))
            {
                alto = d;
            }
            else
            {
                bajo = c;
            }

            c = alto - (fi * (alto - bajo));
            d = bajo + (fi * (alto - bajo));
        }

        return (bajo + alto) / 2.0;
    }

    private static double Magnitud(IReadOnlyList<float> x, double tasaHz, double f, int descartar)
    {
        double re = 0.0;
        double im = 0.0;
        double w = 2.0 * Math.PI * f / tasaHz;
        for (int i = descartar; i < x.Count; i++)
        {
            int k = i - descartar;
            re += x[i] * Math.Cos(w * k);
            im += x[i] * Math.Sin(w * k);
        }

        return (re * re) + (im * im);
    }
}

/// <summary>Fuente IQ controlada a mano para las pruebas (emite los bloques que se le pidan, con secuencia a eleccion).</summary>
internal sealed class FuenteIqFalsa : IFuenteIq
{
    public string Nombre => "falsa";

    public EstadoFuenteIq Estado { get; set; } = EstadoFuenteIq.Activa;

    public string? UltimoMotivo => null;

    public double TasaHz { get; set; } = 240_000;

    public double FrecuenciaCentralHz { get; set; } = 7_100_000;

    public bool AdmiteCambiarFrecuencia => true;

    public event Action<BloqueIq>? BloqueRecibido;

    public event Action<CambioEstadoFuenteIq>? EstadoCambiado;

    public Task IniciarAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task DetenerAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task CambiarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct = default)
    {
        FrecuenciaCentralHz = frecuenciaHz;
        return Task.CompletedTask;
    }

    public Task CambiarGananciaAsync(double gananciaDb, CancellationToken ct = default) => Task.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public void Emitir(float[] datos, long secuencia)
        => BloqueRecibido?.Invoke(new BloqueIq(datos, FrecuenciaCentralHz, TasaHz, secuencia, DateTimeOffset.UtcNow));

    public void Cambiar(EstadoFuenteIq estado, string? motivo)
    {
        Estado = estado;
        EstadoCambiado?.Invoke(new CambioEstadoFuenteIq(estado, motivo));
    }
}
