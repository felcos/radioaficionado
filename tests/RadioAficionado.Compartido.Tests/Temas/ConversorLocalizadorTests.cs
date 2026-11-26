using FluentAssertions;
using RadioAficionado.Compartido.Temas;
using Xunit;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests del conversor de localizador Maidenhead a coordenadas.
/// </summary>
public sealed class ConversorLocalizadorTests
{
    [Fact]
    public void TryConvertir_CuatroCaracteres_DaElCentroDelCuadro()
    {
        // Act
        bool ok = ConversorLocalizador.TryConvertir("IN80", out double lat, out double lon);

        // Assert
        ok.Should().BeTrue();
        lat.Should().BeApproximately(40.5, 0.001);
        lon.Should().BeApproximately(-3.0, 0.001);
    }

    [Fact]
    public void TryConvertir_SeisCaracteres_AfinaLaPosicion()
    {
        // Act
        bool ok = ConversorLocalizador.TryConvertir("IN80dk", out double lat, out double lon);

        // Assert
        ok.Should().BeTrue();
        lat.Should().BeInRange(40.0, 41.0);
        lon.Should().BeInRange(-4.0, -3.0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("IN8")]
    [InlineData("ZZ80")]
    [InlineData("IN8a")]
    [InlineData("IN80zz")]
    [InlineData("IN80abc")]
    public void TryConvertir_Invalido_DevuelveFalse(string? localizador)
    {
        // Act
        bool ok = ConversorLocalizador.TryConvertir(localizador, out double _, out double _);

        // Assert
        ok.Should().BeFalse();
    }
}
