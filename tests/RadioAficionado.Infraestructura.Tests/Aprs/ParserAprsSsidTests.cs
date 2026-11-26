using FluentAssertions;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Infraestructura.Aprs;

namespace RadioAficionado.Infraestructura.Tests.Aprs;

/// <summary>
/// El origen APRS real lleva SSID (<c>EA4ABC-9</c>): no se debe descartar el paquete y el SSID se conserva aparte.
/// </summary>
public sealed class ParserAprsSsidTests
{
    [Fact]
    public void ParsearPaquete_OrigenConSsid_NoDescartaElPaquete()
    {
        // Arrange
        string linea = "EA4ABC-9>APRS,WIDE1-1:=4041.00N/00342.00W-PHG2360/RadioAficionado";

        // Act
        PaqueteAprs? resultado = ParserAprs.ParsearPaquete(linea);

        // Assert
        resultado.Should().NotBeNull();
        resultado!.Origen.Valor.Should().Be("EA4ABC");
    }

    [Fact]
    public void ParsearPaquete_OrigenConSsid_ConservaElSsid()
    {
        // Arrange
        string linea = "EA4ABC-9>APRS:>Estado";

        // Act
        PaqueteAprs? resultado = ParserAprs.ParsearPaquete(linea);

        // Assert
        resultado!.Ssid.Should().Be(9);
    }

    [Fact]
    public void ParsearPaquete_OrigenSinSsid_SsidEsNulo()
    {
        // Arrange
        string linea = "EA4ABC>APRS:>Estado";

        // Act
        PaqueteAprs? resultado = ParserAprs.ParsearPaquete(linea);

        // Assert
        resultado!.Ssid.Should().BeNull();
    }

    [Theory]
    [InlineData("EA4ABC-16")]
    [InlineData("EA4ABC-")]
    [InlineData("EA4ABC-X")]
    public void ParsearPaquete_SsidInvalido_DescartaElPaquete(string origen)
    {
        // Arrange
        string linea = $"{origen}>APRS:>Estado";

        // Act
        PaqueteAprs? resultado = ParserAprs.ParsearPaquete(linea);

        // Assert
        resultado.Should().BeNull();
    }
}
