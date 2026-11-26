using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Apariencia;

/// <summary>i18n es/en de la apariencia y del recorrido (paridad, marcadores, claves), y reglas de los scripts y estilos propios.</summary>
public sealed class AparienciaRecursosTests
{
    private static string Raiz()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
            {
                return d.FullName;
            }

            d = d.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoApariencia.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
    }

    private static string Leer(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz(), "src", "RadioAficionado.Servicio" }.Concat(partes).ToArray()));

    [Fact]
    public void Claves_EnEspanolEIngles_SonLasMismasYNoEstanVacias()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Assert
        es.Keys.OrderBy(k => k).Should().Equal(en.Keys.OrderBy(k => k));
        es.Values.Should().OnlyContain(v => v.Length > 0);
        en.Values.Should().OnlyContain(v => v.Length > 0);
    }

    [Fact]
    public void ClavesApariencia_CoincidenConLasDelRecurso()
    {
        // Assert
        ClavesApariencia.Todas.Should().BeEquivalentTo(Recursos("es").Keys);
    }

    [Fact]
    public void Marcadores_EnEspanolEIngles_SonLosMismosEnCadaTexto()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");
        Regex marcador = new(@"\{\d+\}");

        // Act
        List<string> desajustadas = es.Keys
            .Where(k => !marcador.Matches(es[k]).Select(m => m.Value).OrderBy(v => v).SequenceEqual(marcador.Matches(en[k]).Select(m => m.Value).OrderBy(v => v)))
            .ToList();

        // Assert
        desajustadas.Should().BeEmpty();
    }

    [Fact]
    public void ElIngles_NoEsUnaCopiaDelEspanol()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Act
        int iguales = es.Keys.Count(k => es[k] == en[k]);

        // Assert
        iguales.Should().BeLessThan(es.Count / 10);
    }

    [Fact]
    public void ClavesUsadasEnLasVistas_ExistenEnElRecurso()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        string[] fuentes =
        {
            Leer("Views", "Apariencia", "Index.cshtml"),
            Leer("Views", "Apariencia", "Muestrario.cshtml"),
            Leer("Views", "Shared", "_Recorrido.cshtml")
        };

        // Act
        List<string> inexistentes = fuentes
            .SelectMany(f => Regex.Matches(f, "LAp\\[\"([A-Za-z_]+)\"\\]").Select(m => m.Groups[1].Value))
            .Where(k => !claves.Contains(k))
            .Distinct()
            .ToList();

        // Assert
        inexistentes.Should().BeEmpty();
    }

    [Fact]
    public void ClavesDePasosDelRecorrido_ExistenLosCuatroPasos()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");

        // Assert
        for (int i = 1; i <= 4; i++)
        {
            es.Should().ContainKey("Rec_Titulo_" + i).And.ContainKey("Rec_Texto_" + i);
        }
    }

    [Theory]
    [InlineData("wwwroot", "js", "aparienciaPagina.js")]
    [InlineData("wwwroot", "js", "recorrido.js")]
    [InlineData("wwwroot", "js", "muestrario.js")]
    public void Scripts_Nuevos_UsanStrictNoUsanInnerHtmlNiColoresFijos(params string[] ruta)
    {
        // Arrange
        string js = Leer(ruta);

        // Assert
        js.TrimStart().Should().StartWith("'use strict';");
        js.Should().NotContain("innerHTML");
        Regex.IsMatch(js, @"#[0-9a-fA-F]{6}\b|\brgba?\(").Should().BeFalse();
        js.Should().NotContain("var ");
    }

    [Fact]
    public void Estilos_Apariencia_SoloUsanTokens()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "apariencia.css");

        // Assert
        Regex.IsMatch(css, @"#[0-9a-fA-F]{3,8}\b|\brgba?\(").Should().BeFalse();
    }

    [Fact]
    public void Recorrido_Script_GuardaElEstadoPorLaApiDePreferenciasExistente()
    {
        // Arrange
        string js = Leer("wwwroot", "js", "recorrido.js");

        // Assert
        js.Should().Contain("/api/configuracion/preferencias").And.Contain("onboardingCompletado");
    }
}
