using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Interoperabilidad;

/// <summary>i18n de las pantallas de interoperabilidad: paridad es/en y que cada clave usada en vistas y JavaScript existe.</summary>
public sealed class InteroperabilidadRecursosTests
{
    private static string Raiz()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
            {
                return directorio.FullName;
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoCompartido.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);
    }

    private static string Leer(params string[] partes)
    {
        return File.ReadAllText(Path.Combine(new[] { Raiz(), "src", "RadioAficionado.Servicio" }.Concat(partes).ToArray()));
    }

    private static bool EsDeInterop(string clave)
    {
        return clave.StartsWith("Int_", StringComparison.Ordinal) || clave is "Nav_Roster" or "Nav_MapaVivo" or "Nav_Interop" or "Titulo_Roster" or "Titulo_MapaVivo" or "Titulo_Interop";
    }

    [Fact]
    public void Recursos_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Act
        HashSet<string> es = Recursos("es").Keys.Where(EsDeInterop).ToHashSet();
        HashSet<string> en = Recursos("en").Keys.Where(EsDeInterop).ToHashSet();

        // Assert
        es.Should().HaveCountGreaterThan(150);
        en.Should().BeEquivalentTo(es);
    }

    [Fact]
    public void ClavesInteroperabilidad_CoincidenConLasClavesIntDeLosRecursos()
    {
        // Act
        HashSet<string> enRecursos = Recursos("es").Keys.Where(k => k.StartsWith("Int_", StringComparison.Ordinal)).ToHashSet();

        // Assert
        ClavesInteroperabilidad.Todas.Should().BeEquivalentTo(enRecursos);
    }

    [Fact]
    public void Textos_NingunoEstaVacioYLasFrasesSeTraducen()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Act
        List<string> vacios = es.Where(p => EsDeInterop(p.Key) && string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key).ToList();
        List<string> sinTraducir = es
            .Where(p => EsDeInterop(p.Key) && p.Key != "Int_Mapa_Popup" && p.Value.Split(' ').Length >= 5 && en[p.Key] == p.Value)
            .Select(p => p.Key)
            .ToList();

        // Assert
        vacios.Should().BeEmpty();
        sinTraducir.Should().BeEmpty();
    }

    [Fact]
    public void JavaScript_TodasLasClavesLiteralesYDinamicasExistenEnLosRecursos()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        string[] ficheros = { "interopComun.js", "roster.js", "mapaVivo.js", "interoperabilidad.js" };
        Regex literal = new(@"'(Int_[A-Za-z0-9_]+)'", RegexOptions.CultureInvariant);
        List<string> usadas = new();
        foreach (string fichero in ficheros)
        {
            usadas.AddRange(literal.Matches(Leer("wwwroot", "js", fichero)).Select(m => m.Groups[1].Value));
        }

        string[] categorias = { "EntidadNueva", "EntidadNuevaEnBanda", "EntidadNuevaEnModo", "ZonaCqNueva", "CuadriculaNueva", "CuadriculaNuevaEnBanda", "ContinenteNuevo", "YaTrabajado", "YaConfirmado" };
        usadas.AddRange(categorias.Select(c => "Int_Cat_" + c));
        usadas.AddRange(new[] { "Dx", "Pota", "Sota", "Test", "Region" }.Select(c => "Int_Cq_" + c));
        usadas.AddRange(new[] { "correcto", "aviso", "error", "desactivado" }.Select(c => "Int_Estado_" + c));

        // Act
        List<string> faltan = usadas.Where(k => !k.EndsWith('_') && !claves.Contains(k)).Distinct().ToList();

        // Assert
        usadas.Should().NotBeEmpty();
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void Vistas_TodasLasClavesUsadasExistenEnLosRecursos()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        Regex uso = new(@"L\[""([A-Za-z0-9_]+)""", RegexOptions.CultureInvariant);
        List<string> usadas = new();
        foreach (string vista in new[] { "Roster.cshtml", "MapaVivo.cshtml", "Interoperabilidad.cshtml" })
        {
            usadas.AddRange(uso.Matches(Leer("Views", "Operacion", vista)).Select(m => m.Groups[1].Value));
        }

        usadas.AddRange(uso.Matches(Leer("Views", "Shared", "_LayoutApp.cshtml")).Select(m => m.Groups[1].Value).Where(k => k.StartsWith("Nav_Roster") || k.StartsWith("Nav_MapaVivo") || k.StartsWith("Nav_Interop")));

        // Act
        List<string> faltan = usadas.Where(k => !k.EndsWith('_') && !claves.Contains(k)).Distinct().ToList();

        // Assert
        usadas.Should().NotBeEmpty();
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void Vistas_LosEstadosVacioCargaYErrorEstanEnCadaPantalla()
    {
        // Act / Assert
        foreach (string vista in new[] { "Roster.cshtml", "MapaVivo.cshtml", "Interoperabilidad.cshtml" })
        {
            string html = Leer("Views", "Operacion", vista);
            html.Should().Contain("int-estado-carga", vista).And.Contain("int-estado-error", vista).And.Contain("role=\"alert\"", vista).And.Contain("role=\"status\"", vista);
        }

        Leer("Views", "Operacion", "Roster.cshtml").Should().Contain("int-estado-vacio");
        Leer("Views", "Operacion", "MapaVivo.cshtml").Should().Contain("int-estado-vacio");
    }

    [Fact]
    public void JavaScript_ElEstadoNuncaDependeSoloDelColor_CadaEtiquetaLlevaIconoYTexto()
    {
        // Arrange
        string comun = Leer("wwwroot", "js", "interopComun.js");
        string roster = Leer("wwwroot", "js", "roster.js");

        // Assert
        comun.Should().Contain("ra-nec-icono").And.Contain("aria-hidden");
        roster.Should().Contain("ra-nec-icono");
        Leer("wwwroot", "css", "interoperabilidad.css").Should().Contain(".ra-nec--entidad-nueva").And.Contain("border");
    }

    [Fact]
    public void Js_UsaUnUnicoModuloDeConexionConReconexionAutomatica()
    {
        // Assert
        Leer("wwwroot", "js", "interopComun.js").Should().Contain("withAutomaticReconnect");
        Leer("wwwroot", "js", "roster.js").Should().Contain("conectarHub('/hubs/roster'");
        Leer("wwwroot", "js", "mapaVivo.js").Should().Contain("conectarHub('/hubs/roster'");
    }

    [Fact]
    public void MapaVivo_ElFondoEsLocalYLasTeselasSoloSonUnaOpcionExplicita()
    {
        // Arrange
        string js = Leer("wwwroot", "js", "mapaVivo.js");

        // Assert
        js.Should().Contain("/lib/mapa-base/paises-110m.geojson");
        File.Exists(Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "wwwroot", "lib", "mapa-base", "paises-110m.geojson")).Should().BeTrue();
        js.Should().Contain("if (ajustes.teselasEnLinea)");
    }

    [Fact]
    public void MapaVivo_ElFondoLocalEsUnGeoJsonValidoDeVariosPaises()
    {
        // Act
        string json = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "wwwroot", "lib", "mapa-base", "paises-110m.geojson"));
        using System.Text.Json.JsonDocument documento = System.Text.Json.JsonDocument.Parse(json);

        // Assert
        documento.RootElement.GetProperty("type").GetString().Should().Be("FeatureCollection");
        documento.RootElement.GetProperty("features").GetArrayLength().Should().BeGreaterThan(150);
    }
}
