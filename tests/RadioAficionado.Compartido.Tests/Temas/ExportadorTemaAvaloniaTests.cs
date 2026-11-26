using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Tests del exportador de recursos de Avalonia (Escritorio y Movil) generado desde el catalogo unico.
/// </summary>
public class ExportadorTemaAvaloniaTests
{
    [Fact]
    public void Exportar_CadaTema_EmiteUnPincelYUnColorPorToken()
    {
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            // Act
            IReadOnlyList<RecursoColorAvalonia> recursos = ExportadorTemaAvalonia.Exportar(tema);

            // Assert
            foreach (string token in NombresToken.Todos)
            {
                recursos.Should().Contain(
                    r => r.ClaveBrush == ExportadorTemaAvalonia.ClaveBrush(token) && r.ClaveColor == ExportadorTemaAvalonia.ClaveColor(token),
                    $"el tema {tema.Id} debe exportar el token {token}");
            }
        }
    }

    [Fact]
    public void Exportar_AzulClaro_FondoCoincideConElCatalogo()
    {
        // Act
        IReadOnlyList<RecursoColorAvalonia> recursos = ExportadorTemaAvalonia.Exportar(CatalogoTemas.TemaPorDefecto);

        // Assert
        recursos.Single(r => r.ClaveBrush == "TemaFondo").Hex.Should().Be(CatalogoTemas.TemaPorDefecto.Valor(NombresToken.Fondo));
    }

    [Fact]
    public void Exportar_CadaTema_TodosLosValoresSonHexadecimalesValidos()
    {
        // Act
        List<string> invalidos = CatalogoTemas.Todos
            .SelectMany(t => ExportadorTemaAvalonia.Exportar(t))
            .Select(r => r.Hex)
            .Where(h => !Regex.IsMatch(h, "^#[0-9a-f]{6}([0-9a-f]{2})?$"))
            .ToList();

        // Assert
        invalidos.Should().BeEmpty();
    }

    [Fact]
    public void Exportar_CadaTema_ClavesUnicas()
    {
        foreach (DefinicionTema tema in CatalogoTemas.Todos)
        {
            // Act
            List<string> claves = ExportadorTemaAvalonia.Exportar(tema).Select(r => r.ClaveBrush).ToList();

            // Assert
            claves.Should().OnlyHaveUniqueItems();
        }
    }

    [Fact]
    public void Exportar_AzulClaro_IncluyeOchoSeries()
    {
        // Act
        IReadOnlyList<RecursoColorAvalonia> recursos = ExportadorTemaAvalonia.Exportar(CatalogoTemas.TemaPorDefecto);

        // Assert
        recursos.Count(r => r.ClaveBrush.StartsWith("TemaSerie", StringComparison.Ordinal)).Should().Be(PaletaDatos.NumeroDeSeries);
    }

    [Fact]
    public void Exportar_AzulClaro_IncluyeLasParadasDelWaterfall()
    {
        // Act
        IReadOnlyList<RecursoColorAvalonia> recursos = ExportadorTemaAvalonia.Exportar(CatalogoTemas.TemaPorDefecto);

        // Assert
        recursos.Count(r => r.ClaveBrush.StartsWith("TemaWaterfall", StringComparison.Ordinal))
            .Should().Be(CatalogoTemas.TemaPorDefecto.Datos.Waterfall.Count);
    }

    [Fact]
    public void Exportar_AzulClaro_IncluyeLosAliasHeredadosDeEscritorio()
    {
        // Act
        IReadOnlyList<RecursoColorAvalonia> recursos = ExportadorTemaAvalonia.Exportar(CatalogoTemas.TemaPorDefecto);

        // Assert
        recursos.Select(r => r.ClaveBrush).Should().Contain(ExportadorTemaAvalonia.AliasHeredadosEscritorio.Keys);
    }

    [Fact]
    public void Exportar_AzulClaro_VeloDelAcentoLlevaAlfa22()
    {
        // Arrange
        string acento = CatalogoTemas.TemaPorDefecto.Valor(NombresToken.Acento)[1..];

        // Act
        IReadOnlyList<RecursoColorAvalonia> recursos = ExportadorTemaAvalonia.Exportar(CatalogoTemas.TemaPorDefecto);

        // Assert
        recursos.Single(r => r.ClaveBrush == ExportadorTemaAvalonia.ClaveAcentoVelo).Hex.Should().Be("#22" + acento);
    }

    [Fact]
    public void Exportar_AzulClaro_VeloFuerteDelAcentoLlevaAlfa33()
    {
        // Arrange
        string acento = CatalogoTemas.TemaPorDefecto.Valor(NombresToken.Acento)[1..];

        // Act
        IReadOnlyList<RecursoColorAvalonia> recursos = ExportadorTemaAvalonia.Exportar(CatalogoTemas.TemaPorDefecto);

        // Assert
        recursos.Single(r => r.ClaveBrush == ExportadorTemaAvalonia.ClaveAcentoVeloFuerte).Hex.Should().Be("#33" + acento);
    }

    [Fact]
    public void Exportar_TokenConColorInvalido_CaeAlValorDelTemaPorDefecto()
    {
        // Arrange
        Dictionary<string, string> tokens = CatalogoTemas.TemaPorDefecto.Tokens.ToDictionary(p => p.Key, p => p.Value);
        tokens[NombresToken.Acento] = "rgb(0,0,0)";
        DefinicionTema roto = CatalogoTemas.TemaPorDefecto with { Id = "roto", Tokens = tokens };

        // Act
        IReadOnlyList<RecursoColorAvalonia> recursos = ExportadorTemaAvalonia.Exportar(roto);

        // Assert (nunca se emite un color roto: el valor invalido se sustituye)
        recursos.Single(r => r.ClaveBrush == "TemaAcento").Hex.Should().Be(CatalogoTemas.TemaPorDefecto.Valor(NombresToken.Acento));
    }

    [Fact]
    public void Exportar_SerieConColorInvalido_Lanza()
    {
        // Arrange
        PaletaDatos rota = CatalogoTemas.TemaPorDefecto.Datos with { Series = ["#000000", "no-color", "#000000", "#000000", "#000000", "#000000", "#000000", "#000000"] };
        DefinicionTema roto = CatalogoTemas.TemaPorDefecto with { Id = "roto", Datos = rota };

        // Act
        Action accion = () => ExportadorTemaAvalonia.Exportar(roto);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("fondo", "TemaFondo")]
    [InlineData("fondo-elevado", "TemaFondoElevado")]
    [InlineData("sobre-acento", "TemaSobreAcento")]
    [InlineData("Texto-Tenue", "TemaTextoTenue")]
    [InlineData("serie-3", "TemaSerie3")]
    [InlineData("serie-8", "TemaSerie8")]
    [InlineData("wf-0", "TemaWaterfall0")]
    public void ClaveRecurso_NombreValido_DevuelveLaClave(string nombre, string esperada)
    {
        // Act
        string? clave = ExportadorTemaAvalonia.ClaveRecurso(nombre);

        // Assert
        clave.Should().Be(esperada);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("#ff0000")]
    [InlineData("rojo")]
    [InlineData("serie-0")]
    [InlineData("serie-9")]
    [InlineData("serie-x")]
    [InlineData("wf-9")]
    public void ClaveRecurso_NombreNoValido_DevuelveNull(string? nombre)
    {
        // Act
        string? clave = ExportadorTemaAvalonia.ClaveRecurso(nombre);

        // Assert
        clave.Should().BeNull();
    }

    [Fact]
    public void ClaveRecurso_CadaClaveDevueltaExisteEnLaExportacion()
    {
        // Arrange
        HashSet<string> claves = ExportadorTemaAvalonia.Exportar(CatalogoTemas.TemaPorDefecto).Select(r => r.ClaveBrush).ToHashSet();
        List<string> nombres = NombresToken.Todos.Concat(Enumerable.Range(1, 8).Select(i => $"serie-{i}")).ToList();

        // Act
        List<string> sinRecurso = nombres.Where(n => !claves.Contains(ExportadorTemaAvalonia.ClaveRecurso(n)!)).ToList();

        // Assert
        sinRecurso.Should().BeEmpty();
    }

    [Fact]
    public void VarianteFluent_TemaOscuro_DevuelveDark()
    {
        // Act
        string variante = ExportadorTemaAvalonia.VarianteFluent(CatalogoTemas.Resolver("oscuro"));

        // Assert
        variante.Should().Be("Dark");
    }

    [Fact]
    public void VarianteFluent_TemaClaro_DevuelveLight()
    {
        // Act
        string variante = ExportadorTemaAvalonia.VarianteFluent(CatalogoTemas.Resolver("azul-claro"));

        // Assert
        variante.Should().Be("Light");
    }

    [Fact]
    public void ConAlfa_ColorInvalido_Lanza()
    {
        // Act
        Action accion = () => ExportadorTemaAvalonia.ConAlfa("azul", 0x22);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }
}
