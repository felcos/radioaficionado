using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales.Psk;
using RadioAficionado.Nativo.ModosDigitales.Qpsk125;
using RadioAficionado.Nativo.ModosDigitales.Qpsk31;
using RadioAficionado.Nativo.ModosDigitales.Qpsk63;

namespace RadioAficionado.Infraestructura.Tests.ModosDigitales;

/// <summary>
/// QPSK31/63/125 sobre el nucleo PSK comun: codigo convolucional K = 5, Viterbi y demodulador de orden 4. Solo se verifica contra el
/// modulador propio (los polinomios y el mapa de fases estan sin contrastar con una senal real).
/// </summary>
public class NucleoQpskTests
{
    private const int Tasa = 12_000;

    private static string Decodificar(short[] audio, double portadoraHz, double baudios)
    {
        DemoduladorQpsk demodulador = new(Tasa, portadoraHz, baudios);
        ExtractorVaricode extractor = new();
        List<bool> bits = new();
        StringBuilder texto = new();
        const int bloque = 1000;
        for (int i = 0; i < audio.Length; i += bloque)
        {
            bits.Clear();
            demodulador.Procesar(audio.AsSpan(i, Math.Min(bloque, audio.Length - i)), bits);
            Alimentar(extractor, bits, texto);
        }

        bits.Clear();
        demodulador.Vaciar(bits);
        Alimentar(extractor, bits, texto);
        return texto.ToString();
    }

    private static void Alimentar(ExtractorVaricode extractor, List<bool> bits, StringBuilder texto)
    {
        foreach (bool bit in bits)
        {
            char? c = extractor.Procesar(bit);
            if (c.HasValue)
            {
                texto.Append(c.Value);
            }
        }
    }

    private static void SumarRuido(short[] audio, double amplitud, int semilla)
    {
        Random azar = new(semilla);
        for (int i = 0; i < audio.Length; i++)
        {
            double ruido = ((azar.NextDouble() * 2.0) - 1.0) * amplitud * 32767.0;
            audio[i] = (short)Math.Clamp(audio[i] + ruido, short.MinValue, short.MaxValue);
        }
    }

    [Fact]
    public void Codigo_DibitDeCeroConRegistroACero_EsCero()
    {
        // Act
        IReadOnlyList<int> dibits = CodigoConvolucionalPsk.Codificar(new[] { false, false, false });

        // Assert
        dibits.Should().Equal(0, 0, 0);
    }

    [Fact]
    public void Codigo_UnUnoSeguidoDeCeros_ProduceLaRespuestaAlImpulso()
    {
        // Act: la respuesta al impulso de cada polinomio, bit a bit (0x19 = 11001 y 0x17 = 10111).
        IReadOnlyList<int> dibits = CodigoConvolucionalPsk.Codificar(new[] { true, false, false, false, false });

        // Assert
        dibits.Should().Equal(3, 1, 1, 2, 3);
    }

    [Fact]
    public void MapaDeFases_DibitYSaltoSonInversos()
    {
        // Assert
        Enumerable.Range(0, 4).Select(d => CodigoConvolucionalPsk.DibitPorSalto[CodigoConvolucionalPsk.SaltoDeDibit(d)]).Should().Equal(0, 1, 2, 3);
    }

    [Fact]
    public void Viterbi_SinErrores_RecuperaLosBitsTrasLaVentana()
    {
        // Arrange
        bool[] original = Enumerable.Range(0, 200).Select(i => (i * 7 + i / 3) % 5 < 3).ToArray();
        ViterbiPsk viterbi = new();
        List<bool> salida = new();

        // Act
        foreach (int dibit in CodigoConvolucionalPsk.Codificar(original))
        {
            viterbi.Alimentar(dibit, salida);
        }

        viterbi.Vaciar(salida);

        // Assert
        salida.Should().Equal(original);
    }

    [Fact]
    public void Viterbi_ConErroresDispersos_LosCorrige()
    {
        // Arrange: un dibit alterado cada 25 (errores aislados que el codigo de distancia libre 7 debe corregir).
        bool[] original = Enumerable.Range(0, 300).Select(i => (i * 11 + i / 2) % 7 < 4).ToArray();
        List<int> dibits = CodigoConvolucionalPsk.Codificar(original).ToList();
        for (int i = 20; i < dibits.Count - 20; i += 25)
        {
            dibits[i] ^= 1;
        }

        ViterbiPsk viterbi = new();
        List<bool> salida = new();

        // Act
        foreach (int dibit in dibits)
        {
            viterbi.Alimentar(dibit, salida);
        }

        viterbi.Vaciar(salida);

        // Assert
        salida.Should().Equal(original);
    }

    [Fact]
    public void Qpsk31_SenalLimpia_DecodificaElTexto()
    {
        // Arrange
        short[] audio = CodificadorQpsk.Modular("CQ CQ DE EA1XYZ", Tasa, 1000.0, 31.25);

        // Act
        string texto = Decodificar(audio, 1000.0, 31.25);

        // Assert
        texto.Should().Contain("CQ CQ DE EA1XYZ");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(97)]
    [InlineData(191)]
    [InlineData(300)]
    [InlineData(383)]
    public void Qpsk31_ConCualquierDesfaseDeReloj_DecodificaElTexto(int retraso)
    {
        // Arrange
        short[] audio = CodificadorQpsk.Modular("CQ DE EA1XYZ K", Tasa, 1000.0, 31.25, retrasoMuestras: retraso);

        // Act
        string texto = Decodificar(audio, 1000.0, 31.25);

        // Assert
        texto.Should().Contain("CQ DE EA1XYZ K");
    }

    [Theory]
    [InlineData(-3.0)]
    [InlineData(-1.0)]
    [InlineData(2.0)]
    [InlineData(3.0)]
    public void Qpsk31_ConErrorDeFrecuencia_ElAfcLoCorrige(double error)
    {
        // Arrange: el limite del AFC cuaternario es baud/8 = 3,9 Hz.
        short[] audio = CodificadorQpsk.Modular("QPSK CON AFC", Tasa, 1000.0 + error, 31.25, simbolosDeReposo: 120, retrasoMuestras: 55);

        // Act
        string texto = Decodificar(audio, 1000.0, 31.25);

        // Assert
        texto.Should().Contain("QPSK CON AFC");
    }

    [Theory]
    [InlineData(62.5)]
    [InlineData(125.0)]
    public void Qpsk63_125_DecodificanElTexto(double baudios)
    {
        // Arrange
        short[] audio = CodificadorQpsk.Modular("73 DE EA1XYZ", Tasa, 1500.0 + 2.0, baudios, simbolosDeReposo: 120, retrasoMuestras: 17);

        // Act
        string texto = Decodificar(audio, 1500.0, baudios);

        // Assert
        texto.Should().Contain("73 DE EA1XYZ");
    }

    [Fact]
    public void Qpsk31_ConRuidoModerado_DecodificaElTexto()
    {
        // Arrange
        short[] audio = CodificadorQpsk.Modular("QRZ DE EA1XYZ", Tasa, 1000.0, 31.25, amplitud: 0.4, retrasoMuestras: 120);
        SumarRuido(audio, 0.06, 11);

        // Act
        string texto = Decodificar(audio, 1000.0, 31.25);

        // Assert
        texto.Should().Contain("QRZ DE EA1XYZ");
    }

    [Fact]
    public void Qpsk_Silencio_NoProduceBits()
    {
        // Arrange
        DemoduladorQpsk demodulador = new(Tasa, 1000.0, 31.25);
        List<bool> bits = new();

        // Act
        demodulador.Procesar(new short[Tasa * 3], bits);

        // Assert
        bits.Should().BeEmpty();
    }

    [Fact]
    public void Demodulador_OrdenInvalido_Lanza()
    {
        // Act
        Action accion = () => new DemoduladorBpsk(Tasa, 1000.0, 31.25, 0.02, 3);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Demodulador_Bpsk_NoAdmiteProcesarCuadrantes()
    {
        // Arrange
        DemoduladorBpsk demodulador = new(Tasa, 1000.0, 31.25);

        // Act
        Action accion = () => demodulador.ProcesarCuadrantes(new short[100], new List<int>());

        // Assert
        accion.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(SubModoOperacion.QPSK31, 31.25)]
    [InlineData(SubModoOperacion.QPSK63, 62.5)]
    [InlineData(SubModoOperacion.QPSK125, 125.0)]
    public async Task Decodificadores_PorSubModo_DecodificanYSeEmitenAlDetener(SubModoOperacion subModo, double baudios)
    {
        // Arrange
        using IDecodificadorDigital decodificador = subModo switch
        {
            SubModoOperacion.QPSK31 => new DecodificadorQpsk31(),
            SubModoOperacion.QPSK63 => new DecodificadorQpsk63(),
            _ => new DecodificadorQpsk125()
        };
        List<MensajeDecodificado> recibidos = new();
        decodificador.MensajeDecodificadoRecibido += (_, m) => recibidos.Add(m);
        await decodificador.IniciarAsync();
        short[] audio = CodificadorQpsk.Modular("CQ DE EA1XYZ", Tasa, 1000.0, baudios, retrasoMuestras: 33);

        // Act
        for (int i = 0; i < audio.Length; i += 1200)
        {
            short[] bloque = audio.AsSpan(i, Math.Min(1200, audio.Length - i)).ToArray();
            await decodificador.ProcesarAudioAsync(new MuestraAudio(bloque, Tasa, DateTimeOffset.UtcNow));
        }

        await decodificador.DetenerAsync();

        // Assert
        string.Join(' ', recibidos.Select(m => m.Texto)).Should().Contain("CQ DE EA1XYZ");
    }
}
