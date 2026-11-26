using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas de <see cref="ParserCatalogoHamlib"/> sobre una captura real de <c>rigctl -l</c> (Hamlib 4.6.1).
/// Si una version nueva de Hamlib cambia el formato, estas pruebas fallan.
/// </summary>
public sealed class ParserCatalogoHamlibTests
{
    private static readonly ResultadoParseoCatalogo _resultado = ParserCatalogoHamlib.Parsear(CapturasHamlib.ListadoModelos);

    [Fact]
    public void Parsear_CapturaReal_LeeAlMenos300Modelos()
    {
        // Assert
        _resultado.Modelos.Count.Should().BeGreaterThanOrEqualTo(300);
    }

    [Fact]
    public void Parsear_CapturaReal_Lee304ModelosSinLineasIgnoradas()
    {
        // Assert
        _resultado.Modelos.Should().HaveCount(304);
        _resultado.LineasIgnoradas.Should().Be(0);
    }

    [Fact]
    public void Parsear_CapturaReal_LosIdentificadoresSonUnicosYPositivos()
    {
        // Act
        List<int> ids = _resultado.Modelos.Select(m => m.IdHamlib).ToList();

        // Assert
        ids.Should().OnlyHaveUniqueItems();
        ids.Should().OnlyContain(id => id > 0);
    }

    [Fact]
    public void Parsear_CapturaReal_LeeElModeloDummy()
    {
        // Act
        ModeloCatalogo dummy = _resultado.Modelos.Single(m => m.IdHamlib == 1);

        // Assert
        dummy.Fabricante.Should().Be("Hamlib");
        dummy.Nombre.Should().Be("Dummy");
        dummy.Estabilidad.Should().Be(EstabilidadModelo.Estable);
        dummy.Macro.Should().Be("RIG_MODEL_DUMMY");
    }

    [Fact]
    public void Parsear_CapturaReal_LeeElFt891DeYaesu()
    {
        // Act
        ModeloCatalogo ft891 = _resultado.Modelos.Single(m => m.IdHamlib == 1036);

        // Assert
        ft891.Fabricante.Should().Be("Yaesu");
        ft891.Nombre.Should().Be("FT-891");
        ft891.VersionBackend.Should().StartWith("2024");
    }

    [Fact]
    public void Parsear_CapturaReal_ModeloConNombreVacioConservaElFabricante()
    {
        // Act
        ModeloCatalogo flrig = _resultado.Modelos.Single(m => m.IdHamlib == 4);

        // Assert
        flrig.Fabricante.Should().Be("FLRig");
        flrig.Nombre.Should().BeEmpty();
        flrig.NombreCompleto.Should().Be("FLRig");
    }

    [Fact]
    public void Parsear_CapturaReal_ReparteLasEstabilidades()
    {
        // Act
        Dictionary<EstabilidadModelo, int> cuentas = _resultado.Modelos
            .GroupBy(m => m.Estabilidad).ToDictionary(g => g.Key, g => g.Count());

        // Assert
        cuentas[EstabilidadModelo.Estable].Should().Be(251);
        cuentas[EstabilidadModelo.Beta].Should().Be(49);
        cuentas[EstabilidadModelo.Alfa].Should().Be(4);
    }

    [Fact]
    public void Parsear_CapturaReal_NombresConEspaciosSeConservanCompletos()
    {
        // Act
        ModeloCatalogo marcaV = _resultado.Modelos.Single(m => m.IdHamlib == 1025);

        // Assert
        marcaV.Nombre.Should().Be("MARK-V Field FT-1000MP");
    }

    [Fact]
    public void Parsear_TerminadoresLfEnVezDeCrLf_DaElMismoResultado()
    {
        // Arrange
        string conLf = CapturasHamlib.ListadoModelos.Replace("\r\n", "\n", StringComparison.Ordinal);

        // Act
        ResultadoParseoCatalogo resultado = ParserCatalogoHamlib.Parsear(conLf);

        // Assert
        resultado.Modelos.Should().HaveCount(304);
    }

    [Fact]
    public void Parsear_LineaConNombreMasLargoQueLaColumna_UsaElRespaldoPorExpresion()
    {
        // Arrange: el nombre desborda su columna y la linea ya no cuadra con la cabecera.
        string texto =
            " Rig #  Mfg                    Model                   Version         Status      Macro\n" +
            "  9999  Acme Radio Co          SuperTransceiver-9000-Extended Edition  20250101.0      Stable      RIG_MODEL_ACME\n";

        // Act
        ResultadoParseoCatalogo resultado = ParserCatalogoHamlib.Parsear(texto);

        // Assert
        resultado.Modelos.Should().ContainSingle();
        resultado.Modelos[0].IdHamlib.Should().Be(9999);
        resultado.Modelos[0].Fabricante.Should().Be("Acme Radio Co");
        resultado.Modelos[0].Nombre.Should().StartWith("SuperTransceiver-9000");
    }

    [Fact]
    public void Parsear_EstadoDesconocido_QuedaComoDesconocida()
    {
        // Arrange
        string texto =
            " Rig #  Mfg                    Model                   Version         Status      Macro\n" +
            "    77  Acme                   X1                      20250101.0      Unknown     RIG_MODEL_X1\n";

        // Act
        ResultadoParseoCatalogo resultado = ParserCatalogoHamlib.Parsear(texto);

        // Assert
        resultado.Modelos[0].Estabilidad.Should().Be(EstabilidadModelo.Desconocida);
    }

    [Fact]
    public void Parsear_LineaBasura_SeCuentaComoIgnorada()
    {
        // Arrange
        string texto = CapturasHamlib.ListadoModelos + "esto no es una linea de modelo\r\n";

        // Act
        ResultadoParseoCatalogo resultado = ParserCatalogoHamlib.Parsear(texto);

        // Assert
        resultado.LineasIgnoradas.Should().Be(1);
        resultado.Modelos.Should().HaveCount(304);
    }

    [Fact]
    public void Parsear_SinCabecera_LanzaFormatoInesperado()
    {
        // Act
        Action accion = () => ParserCatalogoHamlib.Parsear("Hamlib 4.7.0\nlista de modelos: 1 Dummy\n");

        // Assert
        accion.Should().Throw<FormatoHamlibInesperadoException>();
    }

    [Fact]
    public void Parsear_TextoVacio_LanzaFormatoInesperado()
    {
        // Act
        Action accion = () => ParserCatalogoHamlib.Parsear("  ");

        // Assert
        accion.Should().Throw<FormatoHamlibInesperadoException>();
    }

    [Fact]
    public void Parsear_SoloCabecera_LanzaFormatoInesperado()
    {
        // Act
        Action accion = () => ParserCatalogoHamlib.Parsear(" Rig #  Mfg                    Model                   Version         Status      Macro\n");

        // Assert
        accion.Should().Throw<FormatoHamlibInesperadoException>();
    }

    [Fact]
    public void Parsear_FormatoNuevoConColumnasRenombradas_LanzaFormatoInesperado()
    {
        // Arrange: simula una version futura que cambia las cabeceras.
        string texto = "ID  Maker  Name  Rev  State\n1  Hamlib  Dummy  1.0  Stable\n";

        // Act
        Action accion = () => ParserCatalogoHamlib.Parsear(texto);

        // Assert
        accion.Should().Throw<FormatoHamlibInesperadoException>();
    }

    [Theory]
    [InlineData("Stable", EstabilidadModelo.Estable)]
    [InlineData("Beta", EstabilidadModelo.Beta)]
    [InlineData("Alpha", EstabilidadModelo.Alfa)]
    [InlineData("Untested", EstabilidadModelo.SinProbar)]
    [InlineData("loquesea", EstabilidadModelo.Desconocida)]
    public void ConvertirEstado_Texto_DevuelveElEstadoEsperado(string texto, EstabilidadModelo esperado)
    {
        // Act
        EstabilidadModelo estado = ParserCatalogoHamlib.ConvertirEstado(texto);

        // Assert
        estado.Should().Be(esperado);
    }

    [Fact]
    public void CatalogoRadios_Agrupacion_DevuelveFabricantesYModelosOrdenados()
    {
        // Arrange
        CatalogoRadios catalogo = new(_resultado.Modelos, OrigenCatalogo.Motor, "Hamlib 4.6.1", null);

        // Act
        IReadOnlyList<string> fabricantes = catalogo.Fabricantes;
        IReadOnlyList<ModeloCatalogo> yaesu = catalogo.ModelosDe("yaesu");

        // Assert
        fabricantes.Should().Contain(new[] { "Yaesu", "Icom", "Kenwood", "Elecraft" });
        yaesu.Should().NotBeEmpty();
        yaesu.Select(m => m.Nombre).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        catalogo.Buscar(1036)!.Nombre.Should().Be("FT-891");
        catalogo.Buscar(0).Should().BeNull();
    }
}
