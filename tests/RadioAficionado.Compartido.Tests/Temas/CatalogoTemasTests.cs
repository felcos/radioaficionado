using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests del catalogo de temas: estructura, contraste AA/AAA, temas suaves y daltonismo.
/// Estos tests son la puerta de calidad de los colores: si un tema incumple, falla la bateria.
/// </summary>
public class CatalogoTemasTests
{
    public static IEnumerable<object[]> IdsDeTemas()
    {
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            yield return new object[] { tema.Id };
        }
    }

    [Fact]
    public void Todos_Catalogo_TieneOchoTemasBaseMasTresEspeciales()
    {
        // Assert
        CatalogoTemas.Todos.Select(t => t.Id).Should().Equal(
            "azul-claro", "oscuro", "suave-oscuro", "suave-calido",
            "contraste-claro", "contraste-oscuro", "daltonismo-claro", "daltonismo-oscuro",
            "sala-nocturna", "proyector", "eter");
    }

    [Fact]
    public void TemaPorDefecto_Catalogo_EsAzulClaro()
    {
        // Assert
        CatalogoTemas.TemaPorDefecto.Id.Should().Be("azul-claro");
        CatalogoTemas.TemaPorDefecto.Esquema.Should().Be(EsquemaColor.Claro);
    }

    [Fact]
    public void Todos_Catalogo_IdentificadoresUnicos()
    {
        // Assert
        CatalogoTemas.Todos.Select(t => t.Id).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [MemberData(nameof(IdsDeTemas))]
    public void Tokens_CadaTema_DefineTodosLosTokensConColorValido(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;

        // Act
        string[] faltan = NombresToken.Todos.Where(t => !tema.Tokens.ContainsKey(t)).ToArray();
        string[] invalidos = tema.Tokens.Where(p => !ValidadorColor.EsHexadecimalEstricto(p.Value)).Select(p => p.Key).ToArray();

        // Assert
        faltan.Should().BeEmpty();
        invalidos.Should().BeEmpty();
        tema.Tokens.Count.Should().Be(NombresToken.Todos.Count);
    }

    [Theory]
    [MemberData(nameof(IdsDeTemas))]
    public void Pares_CadaTema_CumplenElContrasteExigido(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;

        // Act
        List<string> fallos = new();
        foreach (ParContraste par in tema.Pares)
        {
            double razon = CalculadorContraste.Razon(tema.Tokens[par.PrimerPlano], tema.Tokens[par.Fondo]);
            if (razon < par.RazonMinima)
            {
                fallos.Add($"{par} -> {razon:0.00}");
            }
        }

        // Assert
        fallos.Should().BeEmpty($"el tema '{id}' debe cumplir todos sus pares declarados");
    }

    [Theory]
    [MemberData(nameof(IdsDeTemas))]
    public void Pares_CadaTema_ExigenAlMenosAaEnTextoYTresEnBordes(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;

        // Assert
        tema.Pares.Where(p => p.PrimerPlano == NombresToken.Texto).Should().OnlyContain(p => p.RazonMinima >= 4.5);
        tema.Pares.Where(p => p.PrimerPlano == NombresToken.Borde).Should().OnlyContain(p => p.RazonMinima >= 3.0);
        tema.Pares.Should().Contain(p => p.PrimerPlano == NombresToken.Texto && p.Fondo == NombresToken.Fondo);
    }

    [Theory]
    [InlineData("contraste-claro")]
    [InlineData("contraste-oscuro")]
    public void Pares_AltoContraste_ExigenAaaEnTodoElTexto(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;

        // Act
        IEnumerable<ParContraste> paresDeTexto = tema.Pares.Where(p => p.RazonMinima > 3.0);

        // Assert
        tema.AltoContraste.Should().BeTrue();
        paresDeTexto.Should().NotBeEmpty();
        paresDeTexto.Should().OnlyContain(p => p.RazonMinima >= 7.0);
    }

    [Theory]
    [InlineData("contraste-claro")]
    [InlineData("contraste-oscuro")]
    public void Tokens_AltoContraste_TextoPrincipalAlcanzaSieteAUno(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;

        // Act
        double razon = CalculadorContraste.Razon(tema.Tokens[NombresToken.Texto], tema.Tokens[NombresToken.Fondo]);

        // Assert
        razon.Should().BeGreaterThanOrEqualTo(7.0);
    }

    [Theory]
    [InlineData("suave-oscuro")]
    [InlineData("suave-calido")]
    public void Tokens_TemaSuave_SinBlancoNiNegroPuroYSaturacionContenida(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;
        string[] superficiesYTexto =
        [
            NombresToken.Fondo, NombresToken.FondoElevado, NombresToken.FondoHundido, NombresToken.FondoHover,
            NombresToken.Texto, NombresToken.TextoTenue
        ];

        // Act
        string[] puros = superficiesYTexto.Where(t => CalculadorContraste.EsBlancoONegroPuro(tema.Tokens[t])).ToArray();
        string[] saturadas = new[]
        {
            NombresToken.Fondo, NombresToken.FondoElevado, NombresToken.FondoHundido, NombresToken.FondoHover
        }.Where(t => CalculadorContraste.SaturacionHsv(tema.Tokens[t]) > 0.35).ToArray();

        // Assert
        tema.Suave.Should().BeTrue();
        puros.Should().BeEmpty();
        saturadas.Should().BeEmpty();
    }

    [Fact]
    public void Tokens_TemasSuaves_SonUnoOscuroYUnoClaro()
    {
        // Act
        DefinicionTema[] suaves = CatalogoTemas.Todos.Where(t => t.Suave).ToArray();

        // Assert
        suaves.Should().HaveCount(2);
        suaves.Select(t => t.Esquema).Should().BeEquivalentTo(new[] { EsquemaColor.Oscuro, EsquemaColor.Claro });
    }

    [Theory]
    [InlineData("daltonismo-claro")]
    [InlineData("daltonismo-oscuro")]
    public void Tokens_Daltonismo_CorrectoYErrorSeDistinguenPorLuminosidad(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;

        // Act
        double razon = CalculadorContraste.Razon(tema.Tokens[NombresToken.Correcto], tema.Tokens[NombresToken.Error]);

        // Assert
        tema.Daltonismo.Should().BeTrue();
        razon.Should().BeGreaterThanOrEqualTo(3.0);
    }

    [Theory]
    [InlineData("daltonismo-claro")]
    [InlineData("daltonismo-oscuro")]
    public void Datos_Daltonismo_RampaDelWaterfallEsMonotonaEnLuminosidad(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;
        double[] luminancias = tema.Datos.Waterfall.Select(CalculadorContraste.LuminanciaRelativa).ToArray();

        // Act
        bool creciente = luminancias.Zip(luminancias.Skip(1), (a, b) => b > a).All(x => x);
        bool decreciente = luminancias.Zip(luminancias.Skip(1), (a, b) => b < a).All(x => x);

        // Assert
        (tema.Esquema == EsquemaColor.Oscuro ? creciente : decreciente).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(IdsDeTemas))]
    public void Datos_CadaTema_PaletaCompletaYValida(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;

        // Assert
        tema.Datos.Series.Should().HaveCount(PaletaDatos.NumeroDeSeries);
        tema.Datos.Series.Should().OnlyContain(c => ValidadorColor.EsHexadecimalEstricto(c));
        tema.Datos.Series.Should().OnlyHaveUniqueItems();
        tema.Datos.Waterfall.Count.Should().BeInRange(PaletaDatos.MinimoParadasWaterfall, PaletaDatos.MaximoParadasWaterfall);
        tema.Datos.Waterfall.Should().OnlyContain(c => ValidadorColor.EsHexadecimalEstricto(c));
        tema.Datos.FiltroTeselas.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [MemberData(nameof(IdsDeTemas))]
    public void Datos_CadaTema_SeriesAlcanzanTresAUnoContraLosFondos(string id)
    {
        // Arrange
        DefinicionTema tema = CatalogoTemas.ObtenerPorId(id)!;
        string[] fondos = [NombresToken.Fondo, NombresToken.FondoElevado, NombresToken.FondoHundido];

        // Act
        List<string> fallos = new();
        foreach (string serie in tema.Datos.Series)
        {
            foreach (string fondo in fondos)
            {
                double razon = CalculadorContraste.Razon(serie, tema.Tokens[fondo]);
                if (razon < 3.0)
                {
                    fallos.Add($"{serie} sobre {fondo}: {razon:0.00}");
                }
            }
        }

        // Assert
        fallos.Should().BeEmpty();
    }

    [Theory]
    [InlineData("azul-claro", true)]
    [InlineData("AZUL-CLARO", true)]
    [InlineData("automatico", true)]
    [InlineData("inexistente", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void EsPreferenciaValida_Id_DevuelveEsperado(string? id, bool esperado)
    {
        // Act
        bool resultado = CatalogoTemas.EsPreferenciaValida(id);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Theory]
    [InlineData("tema-que-ya-no-existe")]
    [InlineData(null)]
    [InlineData("automatico")]
    public void Resolver_TemaDesconocido_VuelveAAzulClaro(string? id)
    {
        // Act
        DefinicionTema tema = CatalogoTemas.Resolver(id);

        // Assert
        tema.Id.Should().Be("azul-claro");
    }

    [Fact]
    public void Valor_TokenAusenteOInvalido_UsaElDeAzulClaro()
    {
        // Arrange
        Dictionary<string, string> tokens = new(CatalogoTemas.TemaPorDefecto.Tokens)
        {
            [NombresToken.Texto] = "no-es-un-color"
        };
        tokens.Remove(NombresToken.Fondo);
        DefinicionTema roto = CatalogoTemas.TemaPorDefecto with { Id = "roto", Tokens = tokens };

        // Act
        string texto = roto.Valor(NombresToken.Texto);
        string fondo = roto.Valor(NombresToken.Fondo);

        // Assert
        texto.Should().Be(CatalogoTemas.TemaPorDefecto.Tokens[NombresToken.Texto]);
        fondo.Should().Be(CatalogoTemas.TemaPorDefecto.Tokens[NombresToken.Fondo]);
    }

    [Fact]
    public void Pares_TemaConContrasteInsuficiente_LaComprobacionLoDetecta()
    {
        // Arrange
        Dictionary<string, string> tokens = new(CatalogoTemas.TemaPorDefecto.Tokens)
        {
            [NombresToken.Texto] = "#cccccc"
        };
        DefinicionTema malo = CatalogoTemas.TemaPorDefecto with { Id = "malo", Tokens = tokens };

        // Act
        int fallos = malo.Pares.Count(p => CalculadorContraste.Razon(malo.Tokens[p.PrimerPlano], malo.Tokens[p.Fondo]) < p.RazonMinima);

        // Assert
        fallos.Should().BeGreaterThan(0);
    }
}
