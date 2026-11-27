using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests de los colores de marca ETER por tema: contraste legible en todos los temas, alto contraste intacto y tema Eter solo de datos.
/// </summary>
public class ColoresMarcaTests
{
    public static IEnumerable<object[]> IdsDeTemas()
    {
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            yield return new object[] { tema.Id };
        }
    }

    [Theory]
    [MemberData(nameof(IdsDeTemas))]
    public void Para_CadaTema_TextoYAcentoSobreFondoSuperanAA(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;

        // Act
        IReadOnlyList<string> marca = ColoresMarca.Para(tema);
        double textoSobreFondo = CalculadorContraste.Razon(marca[2], marca[0]);
        double tenueSobreFondo = CalculadorContraste.Razon(marca[3], marca[0]);
        double acentoSobreFondo = CalculadorContraste.Razon(marca[4], marca[0]);
        double textoSobreElevado = CalculadorContraste.Razon(marca[2], marca[1]);
        double hoverSobreFondo = CalculadorContraste.Razon(marca[5], marca[0]);

        // Assert
        textoSobreFondo.Should().BeGreaterThanOrEqualTo(4.5);
        tenueSobreFondo.Should().BeGreaterThanOrEqualTo(4.5);
        acentoSobreFondo.Should().BeGreaterThanOrEqualTo(4.5);
        textoSobreElevado.Should().BeGreaterThanOrEqualTo(4.5);
        hoverSobreFondo.Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Theory]
    [MemberData(nameof(IdsDeTemas))]
    public void Para_TemaDeAltoContraste_SuperaAAAConSusPropiosTokens(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;
        if (!tema.AltoContraste)
        {
            return;
        }

        // Act
        IReadOnlyList<string> marca = ColoresMarca.Para(tema);

        // Assert
        ColoresMarca.UsaMarca(tema).Should().BeFalse();
        CalculadorContraste.Razon(marca[2], marca[0]).Should().BeGreaterThanOrEqualTo(7.0);
        CalculadorContraste.Razon(marca[4], marca[0]).Should().BeGreaterThanOrEqualTo(7.0);
    }

    [Fact]
    public void Para_TemaPorDefecto_UsaMarinoDoradoYCrema()
    {
        // Act
        IReadOnlyList<string> marca = ColoresMarca.Para(CatalogoTemas.TemaPorDefecto);

        // Assert
        marca[0].Should().Be(ColoresMarca.Marino);
        marca[2].Should().Be(ColoresMarca.Crema);
        marca[4].Should().Be(ColoresMarca.Dorado);
    }

    [Fact]
    public void Para_SalaNocturna_NoIntroduceTonosQueNoSeanRojos()
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(CatalogoTemas.IdSalaNocturna)!;

        // Act
        IReadOnlyList<string> marca = ColoresMarca.Para(tema);

        // Assert
        ColoresMarca.UsaMarca(tema).Should().BeFalse();
        marca[4].Should().Be(tema.Tokens[NombresToken.Acento]);
    }

    [Fact]
    public void TemaEter_Catalogo_NoCambiaElDefectoYEsSoloDatos()
    {
        // Act
        DefinicionTema? eter = CatalogoTemas.ObtenerPorId(CatalogoTemas.IdEter);

        // Assert
        eter.Should().NotBeNull();
        eter!.Esquema.Should().Be(EsquemaColor.Oscuro);
        eter.Tokens[NombresToken.Fondo].Should().Be(ColoresMarca.Marino);
        eter.Tokens[NombresToken.Acento].Should().Be(ColoresMarca.Dorado);
        CatalogoTemas.TemaPorDefecto.Id.Should().Be("azul-claro");
    }

    [Fact]
    public void HojaDelCatalogo_Catalogo_EmiteLasVariablesDeMarcaDeCadaTema()
    {
        // Act
        string css = ExportadorTemaCss.HojaDelCatalogo;

        // Assert
        foreach (string nombre in ColoresMarca.Nombres)
        {
            css.Should().Contain($"--marca-{nombre}:");
        }

        css.Split("--marca-fondo:").Length.Should().Be(CatalogoTemas.Todos.Count + 1);
    }
}
