using System.Xml.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Servicio.Plataforma;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Plataforma;

/// <summary>
/// La interfaz local debe estar documentada: cada punto de acceso <c>/api/*</c> necesita un resumen en los comentarios XML de su accion. Los que ya
/// estaban sin documentar al crear esta regla figuran en <c>docs/api/sin-documentar-baseline.txt</c>, que solo puede bajar: un punto de acceso nuevo sin
/// documentar hace fallar la bateria, y uno documentado debe salir de la lista.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DocumentacionApiTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly string _datos = Path.Combine(Path.GetTempPath(), "ra-doc-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly GeneradorOpenApi _generador;

    public DocumentacionApiTests(WebApplicationFactory<Program> fabrica)
    {
        Directory.CreateDirectory(_datos);
        _generador = PlataformaFabrica.Crear(fabrica, _datos).Services.GetRequiredService<GeneradorOpenApi>();
    }

    public void Dispose()
    {
        if (Directory.Exists(_datos))
        {
            Directory.Delete(_datos, recursive: true);
        }
    }

    internal static string Raiz()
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

    private static HashSet<string> Baseline() =>
        File.ReadAllLines(Path.Combine(Raiz(), "docs", "api", "sin-documentar-baseline.txt"))
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void ElXmlDeComentariosDelServicioExisteJuntoAlEnsamblado()
    {
        File.Exists(Path.Combine(AppContext.BaseDirectory, "RadioAficionado.Servicio.xml")).Should().BeTrue("la descripcion de la interfaz se genera de los comentarios XML");
    }

    [Fact]
    public void TodoPuntoDeAccesoApiEstaDocumentado_SalvoLaLineaBase()
    {
        HashSet<string> baseline = Baseline();

        List<string> sinDocumentar = _generador.ObtenerSinDocumentar().Select(p => p.Metodo + " " + p.Ruta).Distinct().ToList();

        sinDocumentar.Where(p => !baseline.Contains(p)).Should().BeEmpty("cada punto de acceso nuevo debe llevar un <summary> en su accion (o anotarse en la linea base solo si ya existia)");
    }

    [Fact]
    public void LaLineaBaseSoloPuedeBajar_NoDebeTenerEntradasYaDocumentadasOInexistentes()
    {
        HashSet<string> baseline = Baseline();
        HashSet<string> sinDocumentar = _generador.ObtenerSinDocumentar().Select(p => p.Metodo + " " + p.Ruta).ToHashSet(StringComparer.Ordinal);

        baseline.Where(b => !sinDocumentar.Contains(b)).Should().BeEmpty("hay entradas en la linea base que ya estan documentadas o ya no existen: quitalas");
    }

    [Fact]
    public void LosPuntosDeAccesoDeLaPlataformaYDeLaDocumentacionNuncaEstanEnLaLineaBase()
    {
        Baseline().Where(b => b.Contains("/api/plataforma", StringComparison.Ordinal) || b.Contains("/api/docs", StringComparison.Ordinal)).Should().BeEmpty();
        _generador.ObtenerPuntos().Where(p => p.Ruta.StartsWith("/api/plataforma", StringComparison.Ordinal)).Should().HaveCountGreaterThan(30);
    }

    [Fact]
    public void ElGeneradorLeeLosResumenesDeControladoresQueNoSonDeLaPlataforma()
    {
        IReadOnlyList<PuntoDeAcceso> puntos = _generador.ObtenerPuntos();

        puntos.Count.Should().BeGreaterThan(100, "la interfaz local tiene muchos puntos de acceso");
        puntos.Where(p => p.Ruta.StartsWith("/api/logbook", StringComparison.Ordinal)).Should().OnlyContain(p => p.Resumen.Length > 10);
    }

    [Fact]
    public void ElDocumentoTieneUnaOperacionPorCadaPuntoDeAcceso()
    {
        int puntos = _generador.ObtenerPuntos().Count;

        int operaciones = _generador.Generar("1.0.0")["paths"]!.AsObject().Sum(c => c.Value!.AsObject().Count);

        operaciones.Should().Be(puntos);
    }
}

/// <summary>i18n es/en de la pantalla de plataforma (paridad de claves y de marcadores) y reglas de su script.</summary>
public sealed class PlataformaRecursosTests
{
    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = Path.Combine(DocumentacionApiTests.Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoPlataforma.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
    }

    [Fact]
    public void Claves_EnEspanolEIngles_SonLasMismasYNoEstanVacias()
    {
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        es.Keys.OrderBy(k => k, StringComparer.Ordinal).Should().Equal(en.Keys.OrderBy(k => k, StringComparer.Ordinal));
        es.Values.Should().OnlyContain(v => v.Length > 0);
        en.Values.Should().OnlyContain(v => v.Length > 0);
    }

    [Fact]
    public void ClavesPlataforma_CoincidenConLasDelRecurso()
    {
        ClavesPlataforma.Todas.Should().BeEquivalentTo(Recursos("es").Keys);
    }

    [Fact]
    public void Marcadores_SonLosMismosEnEspanolEIngles()
    {
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        foreach (string clave in es.Keys)
        {
            string[] marcasEs = System.Text.RegularExpressions.Regex.Matches(es[clave], "\\{\\d+\\}").Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            string[] marcasEn = System.Text.RegularExpressions.Regex.Matches(en[clave], "\\{\\d+\\}").Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            marcasEn.Should().Equal(marcasEs, "los marcadores de {0} deben coincidir en es y en", clave);
        }
    }

    [Fact]
    public void ElScriptYLaVista_SoloUsanClavesQueExisten()
    {
        string js = File.ReadAllText(Path.Combine(DocumentacionApiTests.Raiz(), "src", "RadioAficionado.Servicio", "wwwroot", "js", "plataforma.js"));
        string vista = File.ReadAllText(Path.Combine(DocumentacionApiTests.Raiz(), "src", "RadioAficionado.Servicio", "Views", "Plataforma", "Index.cshtml"));
        HashSet<string> existentes = Recursos("es").Keys.ToHashSet(StringComparer.Ordinal);

        List<string> usadas = System.Text.RegularExpressions.Regex.Matches(js, "t\\('(Plat_[A-Za-z_-]+)'").Select(m => m.Groups[1].Value)
            .Concat(System.Text.RegularExpressions.Regex.Matches(vista, "LPlat\\[\"(Plat_[A-Za-z_-]+)\"\\]").Select(m => m.Groups[1].Value))
            .Distinct().ToList();

        // Los prefijos que el script completa en ejecucion (terminan en guion bajo) se comprueban aparte.
        usadas.Where(u => !u.EndsWith('_') && !existentes.Contains(u)).Should().BeEmpty();
    }

    [Fact]
    public void ElScriptEmpiezaConUseStrictYNoUsaVarNiJQuery()
    {
        string js = File.ReadAllText(Path.Combine(DocumentacionApiTests.Raiz(), "src", "RadioAficionado.Servicio", "wwwroot", "js", "plataforma.js"));

        js.TrimStart().Should().StartWith("'use strict';");
        System.Text.RegularExpressions.Regex.IsMatch(js, "\\bvar\\s").Should().BeFalse();
        js.Should().NotContain("$(").And.NotContain("jQuery");
    }
}
