using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests del calculador de contraste WCAG 2.x y del validador de colores.
/// </summary>
public class CalculadorContrasteTests
{
    [Fact]
    public void Razon_NegroSobreBlanco_Es21()
    {
        // Act
        double razon = CalculadorContraste.Razon("#000000", "#ffffff");

        // Assert
        razon.Should().BeApproximately(21.0, 0.001);
    }

    [Fact]
    public void Razon_MismoColor_Es1()
    {
        // Act
        double razon = CalculadorContraste.Razon("#336699", "#336699");

        // Assert
        razon.Should().BeApproximately(1.0, 0.0001);
    }

    [Fact]
    public void Razon_OrdenInvertido_DaElMismoResultado()
    {
        // Act
        double directa = CalculadorContraste.Razon("#0a58ca", "#f2f6fb");
        double inversa = CalculadorContraste.Razon("#f2f6fb", "#0a58ca");

        // Assert
        inversa.Should().BeApproximately(directa, 0.0001);
    }

    [Fact]
    public void Razon_GrisSobreBlanco_CoincideConValorWcagConocido()
    {
        // Act (#767676 sobre blanco es el gris minimo que alcanza AA: 4.54:1)
        double razon = CalculadorContraste.Razon("#767676", "#ffffff");

        // Assert
        razon.Should().BeApproximately(4.54, 0.01);
    }

    [Fact]
    public void LuminanciaRelativa_Blanco_Es1YNegro_Es0()
    {
        // Act
        double blanco = CalculadorContraste.LuminanciaRelativa("#ffffff");
        double negro = CalculadorContraste.LuminanciaRelativa("#000000");

        // Assert
        blanco.Should().BeApproximately(1.0, 0.0001);
        negro.Should().Be(0.0);
    }

    [Fact]
    public void SaturacionHsv_GrisNeutro_Es0()
    {
        // Act
        double saturacion = CalculadorContraste.SaturacionHsv("#808080");

        // Assert
        saturacion.Should().Be(0.0);
    }

    [Fact]
    public void SaturacionHsv_RojoPuro_Es1()
    {
        // Act
        double saturacion = CalculadorContraste.SaturacionHsv("#ff0000");

        // Assert
        saturacion.Should().Be(1.0);
    }

    [Theory]
    [InlineData("#ffffff", true)]
    [InlineData("#000000", true)]
    [InlineData("#fefefe", false)]
    [InlineData("#010101", false)]
    public void EsBlancoONegroPuro_Color_DevuelveEsperado(string color, bool esperado)
    {
        // Act
        bool resultado = CalculadorContraste.EsBlancoONegroPuro(color);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Theory]
    [InlineData("#abc")]
    [InlineData("rojo")]
    [InlineData("")]
    public void LuminanciaRelativa_ColorInvalido_LanzaArgumentException(string color)
    {
        // Act
        Action accion = () => CalculadorContraste.LuminanciaRelativa(color);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("#a1b2c3", true)]
    [InlineData("#A1B2C3", true)]
    [InlineData("#a1b2c", false)]
    [InlineData("#a1b2c3d4", false)]
    [InlineData("a1b2c3", false)]
    [InlineData("#a1b2cg", false)]
    [InlineData("red", false)]
    [InlineData("rgb(0,0,0)", false)]
    [InlineData("#000000;}body{display:none", false)]
    [InlineData("url(javascript:alert(1))", false)]
    [InlineData(" #a1b2c3", false)]
    [InlineData(null, false)]
    public void EsHexadecimalEstricto_Valor_SoloAceptaSeisDigitos(string? valor, bool esperado)
    {
        // Act
        bool resultado = ValidadorColor.EsHexadecimalEstricto(valor);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Fact]
    public void TamanoMaximoTemaBytes_Es64Kb()
    {
        // Assert
        ValidadorColor.TamanoMaximoTemaBytes.Should().Be(65536);
    }
}
