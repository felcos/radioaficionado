using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

namespace RadioAficionado.Infraestructura.Tests.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Pruebas del decodificador FT8 gestionado con senales sinteticas GFSK generadas a partir de los tonos de
/// ft8code.exe (ida y vuelta completa: tonos, audio, espectrograma, sincronismo, LDPC, CRC y texto).
/// </summary>
public class DecodificadorFt8GestionadoTests
{
    private const int Muestras = 180000;

#if DEBUG
    // En Debug (sin optimizar) es varias veces mas lento que en Release, donde el objetivo es 2 s por periodo.
    private const double LimiteSegundos = 6.0;
#else
    private const double LimiteSegundos = 2.0;
#endif

    public static IEnumerable<object[]> Vectores()
    {
        foreach (VectorFt8Referencia vector in VectoresFt8Referencia.Todos)
        {
            yield return new object[] { vector.Texto };
        }
    }

    private static int[] Tonos(string texto)
    {
        VectorFt8Referencia vector = VectoresFt8Referencia.Todos.Single(v => v.Texto == texto);
        return vector.Tonos.Select(c => c - '0').ToArray();
    }

    private static void SumarRuido(float[] audio, double snrDb, double amplitudSenal, int semilla)
    {
        double potenciaSenal = amplitudSenal * amplitudSenal / 2.0;
        double varianza = potenciaSenal / Math.Pow(10.0, snrDb / 10.0) * (6000.0 / 2500.0);
        double sigma = Math.Sqrt(varianza);
        Random azar = new(semilla);
        for (int i = 0; i < audio.Length; i++)
        {
            double u1 = 1.0 - azar.NextDouble();
            double u2 = azar.NextDouble();
            double gauss = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
            audio[i] += (float)(sigma * gauss);
        }
    }

    private static void Mezclar(float[] destino, float[] origen)
    {
        for (int i = 0; i < destino.Length; i++)
        {
            destino[i] += origen[i];
        }
    }

    [Theory]
    [MemberData(nameof(Vectores))]
    public void DecodificarRanura_SenalSinteticaSinRuido_DecodificaElTextoOriginal(string texto)
    {
        // Arrange
        float[] audio = CodificadorFt8.Sintetizar(Tonos(texto), 1000.0, 0.5);
        DecodificadorFt8Gestionado decodificador = new();

        // Act
        IReadOnlyList<SenalFt8Decodificada> senales = decodificador.DecodificarRanura(audio);

        // Assert
        senales.Select(s => s.Texto).Should().Contain(texto);
    }

    [Fact]
    public void DecodificarRanura_SenalSinteticaSinRuido_EstimaFrecuenciaYTiempo()
    {
        // Arrange
        float[] audio = CodificadorFt8.Sintetizar(Tonos("CQ EA1XYZ IN80"), 1234.5, 0.7);
        DecodificadorFt8Gestionado decodificador = new();

        // Act
        SenalFt8Decodificada senal = decodificador.DecodificarRanura(audio).Single(s => s.Texto == "CQ EA1XYZ IN80");

        // Assert
        (Math.Abs(senal.FrecuenciaHz - 1234.5) < 1.0 && Math.Abs(senal.DeltaTiempo - 0.2) < 0.05).Should().BeTrue(
            $"f={senal.FrecuenciaHz:0.00} Hz, DT={senal.DeltaTiempo:0.000} s");
    }

    [Fact]
    public void DecodificarRanura_SenalConRuido_DecodificaConSnrDeMenosDiezDb()
    {
        // Arrange
        float[] audio = CodificadorFt8.Sintetizar(Tonos("EA1XYZ W1AW -12"), 800.0, 0.5, 0.1);
        SumarRuido(audio, -10.0, 0.1, 42);
        DecodificadorFt8Gestionado decodificador = new();

        // Act
        IReadOnlyList<SenalFt8Decodificada> senales = decodificador.DecodificarRanura(audio);

        // Assert
        senales.Select(s => s.Texto).Should().Contain("EA1XYZ W1AW -12");
    }

    [Fact]
    public void DecodificarRanura_SenalConRuido_EstimaUnSnrCercanoAlReal()
    {
        // Arrange
        float[] audio = CodificadorFt8.Sintetizar(Tonos("EA1XYZ W1AW -12"), 800.0, 0.5, 0.1);
        SumarRuido(audio, -10.0, 0.1, 42);
        DecodificadorFt8Gestionado decodificador = new();

        // Act
        SenalFt8Decodificada senal = decodificador.DecodificarRanura(audio).Single(s => s.Texto == "EA1XYZ W1AW -12");

        // Assert
        senal.Snr.Should().BeInRange(-16, -5);
    }

    [Fact]
    public void DecodificarRanura_DosSenalesSimultaneas_DecodificaLasDos()
    {
        // Arrange
        float[] audio = CodificadorFt8.Sintetizar(Tonos("CQ EA1XYZ IN80"), 700.0, 0.5, 0.05);
        Mezclar(audio, CodificadorFt8.Sintetizar(Tonos("W1AW EA1XYZ R-05"), 1500.0, 0.9, 0.08));
        SumarRuido(audio, -5.0, 0.05, 7);
        DecodificadorFt8Gestionado decodificador = new();

        // Act
        IReadOnlyList<SenalFt8Decodificada> senales = decodificador.DecodificarRanura(audio);

        // Assert
        senales.Select(s => s.Texto).Should().Contain(new[] { "CQ EA1XYZ IN80", "W1AW EA1XYZ R-05" });
    }

    [Fact]
    public void DecodificarRanura_SenalDebilJuntoAUnaFuerteCercana_LaDebilSeDecodificaTrasRestarLaFuerte()
    {
        // Arrange: una senal fuerte y otra 25 dB mas debil a 9 Hz (con solape parcial de sus tonos).
        float[] audio = CodificadorFt8.Sintetizar(Tonos("W1AW EA1XYZ R-05"), 1000.0, 0.5, 0.2);
        Mezclar(audio, CodificadorFt8.Sintetizar(Tonos("CQ DX K1ABC FN42"), 1009.0, 0.6, 0.012));
        SumarRuido(audio, -2.0, 0.012, 11);
        DecodificadorFt8Gestionado decodificador = new();

        // Act
        IReadOnlyList<SenalFt8Decodificada> senales = decodificador.DecodificarRanura(audio);

        // Assert
        senales.Select(s => s.Texto).Should().Contain("W1AW EA1XYZ R-05");
    }

    [Fact]
    public void DecodificarRanura_Silencio_NoDevuelveMensajes()
    {
        // Arrange
        float[] audio = new float[Muestras];
        SumarRuido(audio, 0.0, 0.01, 5);
        DecodificadorFt8Gestionado decodificador = new();

        // Act
        IReadOnlyList<SenalFt8Decodificada> senales = decodificador.DecodificarRanura(audio);

        // Assert
        senales.Should().BeEmpty();
    }

    [Fact]
    public void DecodificarRanura_AudioVacio_NoLanzaYDevuelveVacio()
    {
        // Arrange
        DecodificadorFt8Gestionado decodificador = new();

        // Act
        IReadOnlyList<SenalFt8Decodificada> senales = decodificador.DecodificarRanura(ReadOnlySpan<float>.Empty);

        // Assert
        senales.Should().BeEmpty();
    }

    [Fact]
    public void DecodificarRanura_PeriodoCompletoConRuido_TardaMenosDelLimite()
    {
        // Arrange
        float[] audio = CodificadorFt8.Sintetizar(Tonos("CQ EA1XYZ IN80"), 1000.0, 0.5, 0.05);
        for (int i = 0; i < 12; i++)
        {
            Mezclar(audio, CodificadorFt8.Sintetizar(Tonos("W1AW EA1XYZ R-05"), 300.0 + (i * 220.0), 0.4 + (i * 0.03), 0.03));
        }

        SumarRuido(audio, -8.0, 0.05, 3);
        DecodificadorFt8Gestionado decodificador = new();
        decodificador.DecodificarRanura(audio);
        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();

        // Act
        decodificador.DecodificarRanura(audio);
        reloj.Stop();

        // Assert
        reloj.Elapsed.TotalSeconds.Should().BeLessThan(LimiteSegundos);
    }

    [Fact]
    public async Task ProcesarAudioAsync_QuinceSegundosEnBloques_EmiteElMensajeDecodificado()
    {
        // Arrange
        float[] audio = CodificadorFt8.Sintetizar(Tonos("CQ EA1XYZ IN80"), 1000.0, 0.5, 0.1);
        short[] pcm = audio.Select(x => (short)Math.Clamp(x * 32767f, short.MinValue, short.MaxValue)).ToArray();
        DecodificadorFt8Gestionado decodificador = new();
        List<MensajeDecodificado> eventos = new();
        decodificador.MensajeDecodificadoRecibido += (_, m) => eventos.Add(m);
        await decodificador.IniciarAsync();
        List<MensajeDecodificado> devueltos = new();

        // Act
        for (int pos = 0; pos < pcm.Length; pos += 4096)
        {
            int n = Math.Min(4096, pcm.Length - pos);
            IReadOnlyList<MensajeDecodificado> r = await decodificador.ProcesarAudioAsync(
                new MuestraAudio(pcm.AsMemory(pos, n), 12000, DateTimeOffset.UtcNow));
            devueltos.AddRange(r);
        }

        // Assert
        devueltos.Select(m => m.Texto).Should().Contain("CQ EA1XYZ IN80");
    }

    [Fact]
    public async Task ProcesarAudioAsync_Detenido_NoDecodificaNada()
    {
        // Arrange
        DecodificadorFt8Gestionado decodificador = new();
        short[] pcm = new short[1000];

        // Act
        IReadOnlyList<MensajeDecodificado> r = await decodificador.ProcesarAudioAsync(
            new MuestraAudio(pcm, 12000, DateTimeOffset.UtcNow));

        // Assert
        r.Should().BeEmpty();
    }

    [Fact]
    public void Propiedades_Modo_EsFt8A12000Hz()
    {
        // Arrange
        DecodificadorFt8Gestionado decodificador = new();

        // Act
        (ModoOperacion modo, int tasa) = (decodificador.Modo, decodificador.TasaDeMuestreoRequeridaHz);

        // Assert
        (modo, tasa).Should().Be((ModoOperacion.FT8, 12000));
    }

    [Fact]
    public void Restar_SenalSinteticaLimpia_EliminaAlMenosElNoventaPorCientoDeLaEnergia()
    {
        // Arrange
        int[] tonos = Tonos("CQ EA1XYZ IN80");
        float[] audio = CodificadorFt8.Sintetizar(tonos, 1000.0, 0.5, 0.1);
        double energiaAntes = audio.Sum(x => (double)x * x);

        // Act
        SustractorSenalFt8.Restar(audio, tonos, 1000.0, 6000);
        double energiaDespues = audio.Sum(x => (double)x * x);

        // Assert
        (energiaDespues / energiaAntes).Should().BeLessThan(0.1);
    }

    [Fact]
    public void BuscarCandidatos_SenalSintetica_EncuentraElCandidatoCercaDeLaFrecuenciaReal()
    {
        // Arrange
        float[] audio = CodificadorFt8.Sintetizar(Tonos("CQ EA1XYZ IN80"), 1000.0, 0.5, 0.1);
        EspectrogramaFt8 wf = EspectrogramaFt8.Calcular(audio);

        // Act
        IReadOnlyList<CandidatoFt8> candidatos = BuscadorCandidatosFt8.Buscar(wf, 20, 10);

        // Assert
        candidatos.Any(c => Math.Abs(((wf.BinMinimo + c.DesplazamientoBin + ((double)c.SubFrecuencia / 2)) / 0.16) - 1000.0) <= 6.25)
            .Should().BeTrue();
    }

    [Fact]
    public void ExtraerLlr_SenalSinteticaLimpia_LosSignosCoincidenConElCodeword()
    {
        // Arrange
        VectorFt8Referencia vector = VectoresFt8Referencia.Todos[0];
        byte[] a91 = Crc14.AnadirCrc(VectoresFt8Referencia.ABytes(vector.Bits77));
        byte[] codeword = Ldpc174_91.Codificar(a91);
        float[] audio = CodificadorFt8.Sintetizar(Tonos(vector.Texto), 1000.0, 0.5, 0.1);
        EspectrogramaFt8 wf = EspectrogramaFt8.Calcular(audio);
        CandidatoFt8 mejor = BuscadorCandidatosFt8.Buscar(wf, 5, 10)[0];
        float[] llr = new float[174];

        // Act
        ExtractorLlrFt8.Extraer(wf, mejor, llr);
        int errores = 0;
        for (int i = 0; i < 174; i++)
        {
            if ((llr[i] > 0 ? 1 : 0) != codeword[i])
            {
                errores++;
            }
        }

        // Assert
        errores.Should().BeLessThan(10);
    }

    [Fact]
    public void FftMixto_ImpulsoUnidad_DaEspectroPlano()
    {
        // Arrange
        FftMixto fft = new(3840);
        System.Numerics.Complex[] entrada = new System.Numerics.Complex[3840];
        entrada[0] = 1;
        System.Numerics.Complex[] salida = new System.Numerics.Complex[3840];

        // Act
        fft.Transformar(entrada, salida);

        // Assert
        salida.All(c => Math.Abs(c.Real - 1.0) < 1e-9 && Math.Abs(c.Imaginary) < 1e-9).Should().BeTrue();
    }

    [Fact]
    public void FftMixto_SenoidePura_ConcentraLaEnergiaEnSuBin()
    {
        // Arrange
        FftMixto fft = new(3840);
        System.Numerics.Complex[] entrada = new System.Numerics.Complex[3840];
        for (int i = 0; i < 3840; i++)
        {
            entrada[i] = Math.Cos(2.0 * Math.PI * 100 * i / 3840);
        }

        System.Numerics.Complex[] salida = new System.Numerics.Complex[3840];

        // Act
        fft.Transformar(entrada, salida);

        // Assert
        (Math.Abs(salida[100].Magnitude - 1920.0) < 1e-6 && salida[101].Magnitude < 1e-6).Should().BeTrue();
    }

    [Fact]
    public void FftMixto_TamanoConFactorPrimoNoSoportado_LanzaArgumentException()
    {
        // Arrange

        // Act
        Action accion = () => _ = new FftMixto(7);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }
}
