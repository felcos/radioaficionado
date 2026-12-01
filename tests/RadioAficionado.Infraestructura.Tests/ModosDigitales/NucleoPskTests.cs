using System.Text;
using FluentAssertions;
using RadioAficionado.Nativo.ModosDigitales.Psk;

namespace RadioAficionado.Infraestructura.Tests.ModosDigitales;

/// <summary>Demodulador BPSK comun: sincronismo de simbolo, AFC y extraccion Varicode con el modulador de referencia.</summary>
public class NucleoPskTests
{
    private const int Tasa = 12_000;

    private static string Decodificar(short[] audio, double portadoraHz, double baudios, double umbral = 0.02)
    {
        DemoduladorBpsk demodulador = new(Tasa, portadoraHz, baudios, umbral);
        ExtractorVaricode extractor = new();
        List<bool> bits = new();
        const int bloque = 1000;
        StringBuilder texto = new();
        for (int i = 0; i < audio.Length; i += bloque)
        {
            bits.Clear();
            demodulador.Procesar(audio.AsSpan(i, Math.Min(bloque, audio.Length - i)), bits);
            foreach (bool bit in bits)
            {
                char? c = extractor.Procesar(bit);
                if (c.HasValue)
                {
                    texto.Append(c.Value);
                }
            }
        }

        return texto.ToString();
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
    public void Extractor_ReposoYCaracteres_DecodificaSinRestos()
    {
        // Arrange: ceros de reposo, "e" (11), separador, "t" (101), separador.
        ExtractorVaricode extractor = new();
        bool[] bits = { false, false, false, true, true, false, false, true, false, true, false, false };
        StringBuilder texto = new();

        // Act
        foreach (bool bit in bits)
        {
            char? c = extractor.Procesar(bit);
            if (c.HasValue)
            {
                texto.Append(c.Value);
            }
        }

        // Assert
        texto.ToString().Should().Be("et");
    }

    [Fact]
    public void Psk31_SenalLimpiaAlineada_DecodificaElTexto()
    {
        // Arrange
        short[] audio = CodificadorBpsk.Modular("CQ CQ DE EA1XYZ", Tasa, 1000.0, 31.25);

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
    public void Psk31_ConCualquierDesfaseDeReloj_DecodificaElTexto(int retraso)
    {
        // Arrange: el comienzo de la senal cae en un punto arbitrario del reloj del receptor.
        short[] audio = CodificadorBpsk.Modular("CQ DE EA1XYZ K", Tasa, 1000.0, 31.25, retrasoMuestras: retraso);

        // Act
        string texto = Decodificar(audio, 1000.0, 31.25);

        // Assert
        texto.Should().Contain("CQ DE EA1XYZ K");
    }

    [Theory]
    [InlineData(-5.0)]
    [InlineData(-2.0)]
    [InlineData(3.0)]
    [InlineData(6.0)]
    public void Psk31_ConErrorDeFrecuencia_ElAfcLoCorrige(double error)
    {
        // Arrange: la emisora esta desviada respecto a la portadora configurada (el limite del AFC es baud/4 = 7,8 Hz).
        short[] audio = CodificadorBpsk.Modular("PSK31 CON AFC", Tasa, 1000.0 + error, 31.25, simbolosDeReposo: 80, retrasoMuestras: 55);

        // Act
        string texto = Decodificar(audio, 1000.0, 31.25);

        // Assert
        texto.Should().Contain("PSK31 CON AFC");
    }

    [Theory]
    [InlineData(62.5)]
    [InlineData(125.0)]
    [InlineData(250.0)]
    public void Psk63_125_250_DecodificanElTexto(double baudios)
    {
        // Arrange
        short[] audio = CodificadorBpsk.Modular("73 DE EA1XYZ", Tasa, 1500.0 + 4.0, baudios, simbolosDeReposo: 120, retrasoMuestras: 17);

        // Act
        string texto = Decodificar(audio, 1500.0, baudios);

        // Assert
        texto.Should().Contain("73 DE EA1XYZ");
    }

    [Fact]
    public void Psk31_ConRuidoModerado_DecodificaElTexto()
    {
        // Arrange: amplitud de senal 0,4 con ruido uniforme de 0,08 (relacion senal/ruido holgada).
        short[] audio = CodificadorBpsk.Modular("QRZ DE EA1XYZ", Tasa, 1000.0, 31.25, amplitud: 0.4, retrasoMuestras: 120);
        SumarRuido(audio, 0.08, 7);

        // Act
        string texto = Decodificar(audio, 1000.0, 31.25);

        // Assert
        texto.Should().Contain("QRZ DE EA1XYZ");
    }

    [Fact]
    public void Silencio_NoProduceBits()
    {
        // Arrange
        short[] audio = new short[Tasa * 3];
        DemoduladorBpsk demodulador = new(Tasa, 1000.0, 31.25);
        List<bool> bits = new();

        // Act
        demodulador.Procesar(audio, bits);

        // Assert
        bits.Should().BeEmpty();
        demodulador.PortadoraPresente.Should().BeFalse();
    }

    [Fact]
    public void RuidoMuyBajo_BajoElUmbral_NoProduceBits()
    {
        // Arrange: ruido de 0,005 (por debajo del umbral de 0,02).
        short[] audio = new short[Tasa * 3];
        SumarRuido(audio, 0.005, 3);
        DemoduladorBpsk demodulador = new(Tasa, 1000.0, 31.25);
        List<bool> bits = new();

        // Act
        demodulador.Procesar(audio, bits);

        // Assert
        bits.Should().BeEmpty();
    }

    [Fact]
    public void PortadoraPresente_SeActivaConLaSenalYSeApagaAlCesar()
    {
        // Arrange
        short[] senal = CodificadorBpsk.Modular("CQ", Tasa, 1000.0, 31.25, simbolosDeReposo: 60);
        short[] audio = new short[senal.Length + (Tasa * 3)];
        Array.Copy(senal, audio, senal.Length);
        DemoduladorBpsk demodulador = new(Tasa, 1000.0, 31.25);
        List<bool> bits = new();

        // Act
        demodulador.Procesar(audio.AsSpan(0, senal.Length - 800), bits);
        bool duranteLaSenal = demodulador.PortadoraPresente;
        demodulador.Procesar(audio.AsSpan(senal.Length - 800), bits);

        // Assert
        duranteLaSenal.Should().BeTrue();
        demodulador.PortadoraPresente.Should().BeFalse();
    }

    [Fact]
    public void Constructor_BaudiosFueraDeRango_Lanza()
    {
        // Act
        Action accion = () => new DemoduladorBpsk(Tasa, 1000.0, 5000.0);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }
}
