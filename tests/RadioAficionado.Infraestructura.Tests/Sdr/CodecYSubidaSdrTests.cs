using FluentAssertions;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Infraestructura.Sdr;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>Codec de respaldo del audio de invitados (G.711 mu-law) y calculo de invitados que admite la subida.</summary>
public sealed class CodecYSubidaSdrTests
{
    [Fact]
    public void Pcmu_UnTonoDeVozSobrevivealViajeDeIdaYVuelta_ConSinadMayorDe30Db()
    {
        // Arrange: tono de 1 kHz a 8 kHz de muestreo y amplitud 0,5.
        float[] audio = new float[8000];
        for (int i = 0; i < audio.Length; i++)
        {
            audio[i] = (float)(0.5 * Math.Sin(2 * Math.PI * 1000 * i / 8000.0));
        }

        byte[] codificado = new byte[audio.Length];
        float[] vuelta = new float[audio.Length];

        // Act
        CodecPcmu.Codificar(audio, codificado);
        CodecPcmu.Decodificar(codificado, vuelta);

        // Assert
        AnalisisSenal.SinadDb(vuelta, 8000, 1000, 100).Should().BeGreaterThan(30.0);
        codificado.Length.Should().Be(8000);
    }

    [Fact]
    public void Pcmu_ConSilencioYSaturacion_NoDesborda()
    {
        // Arrange
        float[] audio = { 0f, 1f, -1f, 2f, -2f, 0.001f };
        byte[] codificado = new byte[audio.Length];
        float[] vuelta = new float[audio.Length];

        // Act
        CodecPcmu.Codificar(audio, codificado);
        CodecPcmu.Decodificar(codificado, vuelta);

        // Assert
        vuelta[0].Should().BeApproximately(0f, 0.001f);
        vuelta[1].Should().BeGreaterThan(0.9f);
        vuelta[2].Should().BeLessThan(-0.9f);
        vuelta[3].Should().BeGreaterThan(0.9f);
    }

    [Theory]
    [InlineData(512, 64, 3, 3)]
    [InlineData(128, 64, 3, 2)]
    [InlineData(32, 64, 3, 1)]
    [InlineData(2048, 64, 3, 3)]
    [InlineData(512, 32, 10, 10)]
    public void MaximoOyentesPorSubida_RecalculaElLimiteConLaTasaDelCodec(int subidaKbps, int kbpsPorOyente, int configurado, int esperado)
    {
        // Act
        int maximo = PoliticaComparticionSdr.MaximoOyentesPorSubida(subidaKbps, kbpsPorOyente, configurado);

        // Assert
        maximo.Should().Be(esperado);
    }
}
