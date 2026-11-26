using FluentAssertions;
using RadioAficionado.Nativo.Dsp.Sdr;
using Xunit.Abstractions;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>Pruebas de los bloques DSP del SDR con senales sinteticas y precision medida.</summary>
public sealed class BloquesDspSdrTests(ITestOutputHelper salida)
{
    private static float[] Tono(double f, double fs, int n, double amplitud = 0.5)
    {
        float[] x = new float[n];
        for (int i = 0; i < n; i++)
        {
            x[i] = (float)(amplitud * Math.Sin(2.0 * Math.PI * f * i / fs));
        }

        return x;
    }

    [Fact]
    public void PasaBajos_Kaiser_TieneGananciaUnidadYRechazaLaBandaDeRechazo()
    {
        // Arrange
        float[] h = DisenoFir.PasaBajos(0.1, 0.05, 60.0);

        // Act
        double continua = h.Sum(v => (double)v);
        double rechazo = 0.0;
        for (double f = 0.15; f < 0.5; f += 0.005)
        {
            double re = 0.0;
            double im = 0.0;
            for (int i = 0; i < h.Length; i++)
            {
                re += h[i] * Math.Cos(2 * Math.PI * f * i);
                im += h[i] * Math.Sin(2 * Math.PI * f * i);
            }

            rechazo = Math.Max(rechazo, Math.Sqrt((re * re) + (im * im)));
        }

        // Assert
        continua.Should().BeApproximately(1.0, 1e-5);
        (20 * Math.Log10(rechazo)).Should().BeLessThan(-55.0);
    }

    [Fact]
    public void Diezmador_ConTonoEnBanda_ConservaLaFrecuenciaYAmplitud()
    {
        // Arrange: tono complejo a 1 kHz con tasa de 240 kHz, diezmado por 5 -> 48 kHz.
        double fs = 240_000;
        int n = 48_000;
        float[] iq = new float[2 * n];
        for (int i = 0; i < n; i++)
        {
            iq[2 * i] = (float)Math.Cos(2 * Math.PI * 1000 * i / fs);
            iq[(2 * i) + 1] = (float)Math.Sin(2 * Math.PI * 1000 * i / fs);
        }

        float[] h = DisenoFir.PasaBajos(0.5 * 10_000 / fs * 1.0 + 0.04, 0.05, 60.0, 511);
        FiltroDiezmadorComplejo filtro = new(5, h.Length);
        filtro.EstablecerCoeficientes(h);
        float[] salidaIq = new float[2 * filtro.MaximoSalida(n)];

        // Act
        int m = filtro.Procesar(iq, salidaIq);
        float[] parteReal = new float[m];
        for (int i = 0; i < m; i++)
        {
            parteReal[i] = salidaIq[2 * i];
        }

        // Assert
        m.Should().BeInRange((n / 5) - 2, (n / 5) + 2);
        AnalisisSenal.SinadDb(parteReal, 48_000, 1000, 600).Should().BeGreaterThan(60.0);
        AnalisisSenal.Amplitud(parteReal, 48_000, 1000, 600).Should().BeApproximately(1.0, 0.01);
    }

    [Fact]
    public void Diezmador_EnBloquesPequenos_DaLoMismoQueEnUnSoloBloque()
    {
        // Arrange
        double fs = 100_000;
        int n = 20_000;
        float[] iq = new float[2 * n];
        Random azar = new(7);
        for (int i = 0; i < iq.Length; i++)
        {
            iq[i] = (float)(azar.NextDouble() - 0.5);
        }

        float[] h = DisenoFir.PasaBajos(0.05, 0.05, 50.0, 255);
        FiltroDiezmadorComplejo entero = new(4, h.Length);
        FiltroDiezmadorComplejo troceado = new(4, h.Length);
        entero.EstablecerCoeficientes(h);
        troceado.EstablecerCoeficientes(h);
        float[] a = new float[2 * entero.MaximoSalida(n)];
        int na = entero.Procesar(iq, a);

        // Act
        List<float> b = new();
        float[] tramo = new float[2 * troceado.MaximoSalida(1000)];
        for (int i = 0; i < n; i += 1000)
        {
            int m = troceado.Procesar(iq.AsSpan(2 * i, 2000), tramo);
            b.AddRange(tramo.Take(2 * m));
        }

        // Assert
        b.Count.Should().Be(2 * na);
        for (int i = 0; i < b.Count; i++)
        {
            b[i].Should().BeApproximately(a[i], 1e-5f);
        }

        _ = fs;
    }

    [Fact]
    public void Oscilador_MueveElToneAlaFrecuenciaCero()
    {
        // Arrange: tono a +25 kHz con tasa 240 kHz.
        double fs = 240_000;
        int n = 24_000;
        float[] iq = new float[2 * n];
        for (int i = 0; i < n; i++)
        {
            iq[2 * i] = (float)Math.Cos(2 * Math.PI * 25_000 * i / fs);
            iq[(2 * i) + 1] = (float)Math.Sin(2 * Math.PI * 25_000 * i / fs);
        }

        OsciladorNumerico nco = new();
        nco.Establecer(25_000, fs);

        // Act
        nco.Mezclar(iq);

        // Assert: tras mezclar queda continua (I = 1, Q = 0).
        for (int i = 0; i < n; i += 997)
        {
            iq[2 * i].Should().BeApproximately(1f, 1e-3f);
            iq[(2 * i) + 1].Should().BeApproximately(0f, 1e-3f);
        }
    }

    [Theory]
    [InlineData(44_100.0, 48_000.0)]
    [InlineData(12_000.0, 48_000.0)]
    [InlineData(480_000.0, 48_000.0)]
    public void Remuestreador_ConservaUnTonoDeAudio(double entradaHz, double salidaHz)
    {
        // Arrange
        int n = (int)entradaHz;
        float[] x = Tono(1000, entradaHz, n);
        Remuestreador r = new(entradaHz, salidaHz, 0.0);
        float[] y = new float[r.MaximoSalida(n)];

        // Act
        int m = r.Procesar(x, y);
        float[] y2 = y.Take(m).ToArray();

        // Assert
        double sinad = AnalisisSenal.SinadDb(y2, salidaHz, 1000, 2000);
        salida.WriteLine($"Remuestreador {entradaHz}->{salidaHz}: SINAD {sinad:F1} dB, salidas {m}");
        sinad.Should().BeGreaterThan(60.0);
        m.Should().BeInRange((int)salidaHz - 100, (int)salidaHz + 3);
    }

    [Fact]
    public void Agc_NivelaUnaSenalDebilYUnaFuerteAlMismoNivel()
    {
        // Arrange
        double fs = 48_000;
        ControlAutomaticoGanancia agc1 = new(fs);
        ControlAutomaticoGanancia agc2 = new(fs);
        float[] debil = Tono(1000, fs, 96_000, 0.005);
        float[] fuerte = Tono(1000, fs, 96_000, 0.8);

        // Act
        agc1.Procesar(debil);
        agc2.Procesar(fuerte);

        // Assert: tras 1 s los picos son parecidos.
        float pico1 = debil.Skip(60_000).Max(Math.Abs);
        float pico2 = fuerte.Skip(60_000).Max(Math.Abs);
        pico1.Should().BeInRange(0.2f, 0.45f);
        pico2.Should().BeInRange(0.2f, 0.45f);
    }

    [Fact]
    public void Notch_AtenuaElToneConfiguradoYDejaPasarOtro_YEsReversible()
    {
        // Arrange
        double fs = 48_000;
        float[] a = Tono(1000, fs, 48_000);
        float[] b = Tono(2000, fs, 48_000);
        FiltroNotch notch = new();
        notch.Configurar(1000, fs);

        // Act
        notch.Procesar(a);
        FiltroNotch otro = new();
        otro.Configurar(1000, fs);
        otro.Procesar(b);
        notch.Configurar(0, fs);
        float[] c = Tono(1000, fs, 4800);
        notch.Procesar(c);

        // Assert
        double atenuacionDb = 20 * Math.Log10(a.Skip(24_000).Max(Math.Abs) / 0.5);
        double pasoDb = 20 * Math.Log10(b.Skip(24_000).Max(Math.Abs) / 0.5);
        salida.WriteLine($"Notch: 1 kHz {atenuacionDb:F1} dB, 2 kHz {pasoDb:F2} dB");
        atenuacionDb.Should().BeLessThan(-30.0);
        pasoDb.Should().BeGreaterThan(-0.5);
        c.Max(Math.Abs).Should().BeApproximately(0.5f, 1e-3f);
        notch.Activo.Should().BeFalse();
    }

    [Fact]
    public void ReductorRuido_MejoraLaRelacionSenalRuidoDeUnTonoEnRuido()
    {
        // Arrange: tono 800 Hz con ruido blanco gaussiano, SNR de entrada medida.
        double fs = 48_000;
        int n = 96_000;
        Random azar = new(3);
        float[] x = new float[n];
        for (int i = 0; i < n; i++)
        {
            double ruido = 0.35 * Gauss(azar);
            x[i] = (float)((0.3 * Math.Sin(2 * Math.PI * 800 * i / fs)) + ruido);
        }

        double entrada = AnalisisSenal.SinadDb(x, fs, 800, 24_000);
        ReductorRuido nr = new();

        // Act
        nr.Procesar(x);
        double salidaDb = AnalisisSenal.SinadDb(x, fs, 800, 24_000);

        // Assert
        salida.WriteLine($"NR: SINAD entrada {entrada:F1} dB -> salida {salidaDb:F1} dB (mejora {salidaDb - entrada:F1} dB)");
        (salidaDb - entrada).Should().BeGreaterThan(3.0);
    }

    [Fact]
    public void SupresorImpulsos_ReduceLosImpulsosSobreUnaPortadora()
    {
        // Arrange: portadora compleja de amplitud 0.1 con impulsos de amplitud 5 cada 1000 muestras.
        double fs = 48_000;
        int n = 48_000;
        float[] iq = new float[2 * n];
        for (int i = 0; i < n; i++)
        {
            double fase = 2 * Math.PI * 500 * i / fs;
            double amp = (i % 1000) < 2 && i > 2000 ? 5.0 : 0.1;
            iq[2 * i] = (float)(amp * Math.Cos(fase));
            iq[(2 * i) + 1] = (float)(amp * Math.Sin(fase));
        }

        float[] sinNb = (float[])iq.Clone();
        SupresorImpulsos nb = new(fs);

        // Act
        nb.Procesar(iq);

        // Assert
        float picoAntes = sinNb.Skip(8000).Max(Math.Abs);
        float picoDespues = iq.Skip(8000).Max(Math.Abs);
        salida.WriteLine($"NB: pico {picoAntes:F2} -> {picoDespues:F2}; suprimidas {nb.MuestrasSuprimidas}");
        picoAntes.Should().BeGreaterThan(4f);
        picoDespues.Should().BeLessThan(0.2f);
        nb.MuestrasSuprimidas.Should().BeGreaterThan(40);
    }

    [Fact]
    public void Silenciador_AbreConSenalFuerteYCierraConDebil_ConHisteresis()
    {
        // Arrange
        double fs = 48_000;
        Silenciador sq = new(-30.0, 3.0, 50.0);
        float[] fuerte = ConstanteIq(0.2f, 4800);
        float[] debil = ConstanteIq(0.005f, 4800);

        // Act
        sq.Actualizar(fuerte, fs);
        bool abiertoConFuerte = sq.Abierto;
        for (int i = 0; i < 30; i++)
        {
            sq.Actualizar(debil, fs);
        }

        bool abiertoConDebil = sq.Abierto;
        sq.Actualizar(fuerte, fs);

        // Assert
        abiertoConFuerte.Should().BeTrue();
        abiertoConDebil.Should().BeFalse();
        sq.Abierto.Should().BeTrue();
        sq.NivelDbfs.Should().BeGreaterThan(-40.0);
    }

    private static float[] ConstanteIq(float amplitud, int n)
    {
        float[] iq = new float[2 * n];
        for (int i = 0; i < n; i++)
        {
            iq[2 * i] = amplitud;
        }

        return iq;
    }

    private static double Gauss(Random azar)
    {
        double u1 = 1.0 - azar.NextDouble();
        double u2 = azar.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
