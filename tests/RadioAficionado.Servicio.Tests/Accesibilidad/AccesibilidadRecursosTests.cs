using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Compartido.Comandos;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Accesibilidad;

/// <summary>i18n es/en de la accesibilidad (paridad, marcadores, claves usadas) y reglas de los scripts y estilos propios.</summary>
public sealed class AccesibilidadRecursosTests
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
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoAccesibilidad.{cultura}.resx");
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
    public void ClavesAccesibilidad_CoincidenConLasDelRecurso()
    {
        // Assert
        ClavesAccesibilidad.Todas.Should().BeEquivalentTo(Recursos("es").Keys);
        ClavesAccesibilidad.TextosDeScript.Should().OnlyContain(k => ClavesAccesibilidad.Todas.Contains(k));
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
        List<string> iguales = es.Keys.Where(k => es[k] == en[k] && es[k].Length > 12).ToList();

        // Assert
        iguales.Should().BeEmpty("los textos largos deben estar traducidos");
    }

    [Fact]
    public void CadaComandoDelCatalogo_TieneNombreEnAmbosIdiomas()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Assert
        CatalogoComandos.Todos.Select(c => c.ClaveNombre).Should().OnlyContain(k => es.ContainsKey(k) && en.ContainsKey(k));
    }

    [Fact]
    public void Vistas_YScripts_SoloUsanClavesQueExisten()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        Regex uso = new(@"LAcc\[""([A-Za-z0-9_]+)""\]");
        string[] fuentes =
        {
            Leer("Views", "Shared", "_LayoutApp.cshtml"),
            Leer("Views", "Accesibilidad", "Index.cshtml"),
            Leer("Views", "Operacion", "Index.cshtml")
        };

        // Act
        List<string> inexistentes = fuentes.SelectMany(f => uso.Matches(f).Select(m => m.Groups[1].Value)).Distinct().Where(k => !claves.Contains(k)).ToList();
        string js = Leer("wwwroot", "js", "accesibilidad.js") + Leer("wwwroot", "js", "accesibilidadPagina.js");
        List<string> deScript = new Regex(@"\bt\('(Acc_[A-Za-z0-9_]+)'").Matches(js).Select(m => m.Groups[1].Value).Distinct().Where(k => !ClavesAccesibilidad.TextosDeScript.Contains(k)).ToList();

        // Assert
        inexistentes.Should().BeEmpty();
        deScript.Should().BeEmpty("todo texto que el script pide con t('Acc_...') debe llegar en TextosDeScript");
    }

    [Fact]
    public void Scripts_UsanStrictYNoLlevanColoresNiBibliotecasExternas()
    {
        // Arrange
        string[] ficheros = { "accesibilidad.js", "accesibilidadPagina.js" };

        // Assert
        foreach (string fichero in ficheros)
        {
            string js = Leer("wwwroot", "js", fichero);
            js.TrimStart().Should().StartWith("'use strict';");
            js.Should().NotMatchRegex(@"['""]#[0-9a-fA-F]{3,8}['""]");
            js.Should().NotMatchRegex(@"\b(rgb|rgba|hsl|hsla)\(");
            js.Should().NotContain("jQuery").And.NotContain("https://");
            js.Should().NotMatchRegex(@"\bvar\s");
        }
    }

    [Fact]
    public void Estilos_SoloUsanTokensDeTema()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "accesibilidad.css");

        // Assert
        css.Should().NotMatchRegex(@"#[0-9a-fA-F]{3,8}\b");
        css.Should().NotMatchRegex(@"\b(rgb|rgba|hsl|hsla)\(");
        css.Should().Contain("var(--tema-foco)");
        css.Should().Contain("forced-colors");
        css.Should().Contain("data-consumo=\"bajo\"");
    }

    [Fact]
    public void ElDisenoComun_TieneSaltoRegionPrincipalYRegionesVivas()
    {
        // Arrange
        string layout = Leer("Views", "Shared", "_LayoutApp.cshtml");

        // Assert
        layout.Should().Contain("href=\"#contenido-principal\"");
        layout.Should().Contain("<main class=\"contenido-principal\" id=\"contenido-principal\" tabindex=\"-1\">");
        layout.Should().Contain("id=\"ra-anuncios\"").And.Contain("aria-live=\"polite\"");
        layout.Should().Contain("id=\"ra-anuncios-urgente\"").And.Contain("role=\"alert\"");
        layout.Should().Contain("/js/accesibilidad.js");
    }

    [Fact]
    public void ElScript_ReplicaLasReglasDelLimitador()
    {
        // Arrange
        string js = Leer("wwwroot", "js", "accesibilidad.js");

        // Assert
        js.Should().Contain("INTERVALO_MINIMO_MS = 1500").And.Contain("MAXIMO_POR_VENTANA = 3").And.Contain("VENTANA_MS = 10000");
    }

    [Fact]
    public void OperacionJs_RespetaLosAtajosReasignables()
    {
        // Arrange
        string js = Leer("wwwroot", "js", "operacion.js");

        // Assert
        js.Should().Contain("window.RaAtajos", "operacion.js cede los atajos al motor reasignable cuando existe");
    }
}
