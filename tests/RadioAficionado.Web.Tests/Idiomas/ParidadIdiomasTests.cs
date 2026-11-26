using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Compartido.Idiomas;

namespace RadioAficionado.Web.Tests.Idiomas;

/// <summary>
/// Control de calidad de traducciones (PRP i18n-web): espanol e ingles tienen las mismas claves y los mismos
/// marcadores; los idiomas registrados tienen fichero; ninguna clave usada en vistas, controladores o scripts
/// queda sin texto (una clave sin texto mostraria la clave al usuario).
/// </summary>
public sealed partial class ParidadIdiomasTests
{
    private static readonly string[] Recursos = { "Web", "Servicio" };

    private static string RutaResx(string proyecto, string idioma)
    {
        return proyecto == "Web"
            ? RutasRepositorio.De("src", "RadioAficionado.Web", "Resources", $"RecursoWeb.{idioma}.resx")
            : RutasRepositorio.De("src", "RadioAficionado.Servicio", "Resources", $"RecursoCompartido.{idioma}.resx");
    }

    private static IReadOnlyDictionary<string, string> Leer(string proyecto, string idioma)
    {
        XDocument documento = XDocument.Load(RutaResx(proyecto, idioma));
        return documento.Root!.Elements("data")
            .ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")?.Value ?? string.Empty, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("Web")]
    [InlineData("Servicio")]
    public void EspanolEIngles_TienenLasMismasClaves(string proyecto)
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer(proyecto, "es");
        IReadOnlyDictionary<string, string> en = Leer(proyecto, "en");

        // Act
        List<string> faltanEnIngles = es.Keys.Except(en.Keys).OrderBy(k => k).ToList();
        List<string> sobranEnIngles = en.Keys.Except(es.Keys).OrderBy(k => k).ToList();

        // Assert
        faltanEnIngles.Should().BeEmpty("faltan claves en ingles ({0})", proyecto);
        sobranEnIngles.Should().BeEmpty("el ingles tiene claves que no estan en espanol ({0})", proyecto);
    }

    [Theory]
    [InlineData("Web")]
    [InlineData("Servicio")]
    public void EspanolEIngles_TienenLosMismosMarcadores(string proyecto)
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer(proyecto, "es");
        IReadOnlyDictionary<string, string> en = Leer(proyecto, "en");

        // Act
        List<string> desajustadas = es.Keys.Intersect(en.Keys)
            .Where(k => !ValidadorMarcadores.Coinciden(es[k], en[k]))
            .OrderBy(k => k)
            .ToList();

        // Assert
        desajustadas.Should().BeEmpty("la traduccion no puede perder ni inventar marcadores ({0})", proyecto);
    }

    [Theory]
    [InlineData("Web", "es")]
    [InlineData("Servicio", "es")]
    public void Claves_NoSeRepitenSinDistinguirMayusculas(string proyecto, string idioma)
    {
        // Arrange: el compilador de recursos descarta una de dos claves que solo difieren en mayusculas.
        XDocument documento = XDocument.Load(RutaResx(proyecto, idioma));

        // Act
        List<string> repetidas = documento.Root!.Elements("data")
            .Select(d => d.Attribute("name")!.Value)
            .GroupBy(k => k, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => string.Join("/", g))
            .ToList();

        // Assert
        repetidas.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Web", "es")]
    [InlineData("Web", "en")]
    [InlineData("Servicio", "es")]
    [InlineData("Servicio", "en")]
    public void Textos_NoEstanVacios(string proyecto, string idioma)
    {
        // Act
        List<string> vacios = Leer(proyecto, idioma).Where(p => string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key).ToList();

        // Assert
        vacios.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Web")]
    [InlineData("Servicio")]
    public void CadaIdiomaRegistrado_TieneSuFicheroDeTextos(string proyecto)
    {
        // Act
        List<string> sinFichero = IdiomasDisponibles.Registro.Codigos.Where(c => !File.Exists(RutaResx(proyecto, c))).ToList();

        // Assert
        sinFichero.Should().BeEmpty("anadir un idioma es crear su fichero de textos y registrarlo ({0})", proyecto);
    }

    [Theory]
    [InlineData("Web")]
    [InlineData("Servicio")]
    public void IdiomasParciales_NoTienenClavesQueNoExistenEnEspanol(string proyecto)
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer(proyecto, "es");

        // Act
        List<string> sobrantes = IdiomasDisponibles.Registro.Codigos
            .Where(c => c is not ("es" or "en"))
            .SelectMany(c => Leer(proyecto, c).Keys.Except(es.Keys).Select(k => $"{c}:{k}"))
            .ToList();

        // Assert
        sobrantes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Web")]
    [InlineData("Servicio")]
    public void Plurales_CadaFormaOneTieneSuOther(string proyecto)
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer(proyecto, "es");

        // Act
        List<string> incompletos = es.Keys.Where(k => k.EndsWith(".one", StringComparison.Ordinal))
            .Where(k => !es.ContainsKey(k[..^4] + ".other"))
            .ToList();

        // Assert
        incompletos.Should().BeEmpty();
    }

    [GeneratedRegex(@"\bL\[""([^""]+)""")]
    private static partial Regex ClaveEnVista();

    [GeneratedRegex(@"\bL\.Plural\(""([^""]+)""")]
    private static partial Regex PluralEnVista();

    [Fact]
    public void ClavesUsadasEnVistasDeLaWeb_ExistenEnEspanol()
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer("Web", "es");
        string carpeta = RutasRepositorio.De("src", "RadioAficionado.Web", "Views");

        // Act
        List<string> faltantes = new();
        foreach (string ruta in Directory.EnumerateFiles(carpeta, "*.cshtml", SearchOption.AllDirectories))
        {
            string contenido = File.ReadAllText(ruta);
            faltantes.AddRange(ClaveEnVista().Matches(contenido).Select(m => m.Groups[1].Value).Where(k => !es.ContainsKey(k)).Select(k => $"{Path.GetFileName(ruta)}:{k}"));
            faltantes.AddRange(PluralEnVista().Matches(contenido).Select(m => m.Groups[1].Value).Where(k => !es.ContainsKey(k + ".one") || !es.ContainsKey(k + ".other")).Select(k => $"{Path.GetFileName(ruta)}:{k}(.one/.other)"));
        }

        // Assert
        faltantes.Should().BeEmpty("una clave sin texto mostraria la clave tecnica");
    }

    [Fact]
    public void ClavesUsadasEnVistasDelServicio_ExistenEnEspanol()
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer("Servicio", "es");
        string carpeta = RutasRepositorio.De("src", "RadioAficionado.Servicio", "Views");

        // Act
        List<string> faltantes = new();
        foreach (string ruta in Directory.EnumerateFiles(carpeta, "*.cshtml", SearchOption.AllDirectories))
        {
            // Las claves de L[...] dentro de comentarios Razor (@* ... *@) no cuentan.
            string contenido = Regex.Replace(File.ReadAllText(ruta), @"@\*.*?\*@", string.Empty, RegexOptions.Singleline);
            // Las claves que terminan en "_" son prefijos de claves dinamicas (L["Int_Cat_" + x]).
            faltantes.AddRange(ClaveEnVista().Matches(contenido).Select(m => m.Groups[1].Value).Where(k => !k.EndsWith('_') && !es.ContainsKey(k)).Select(k => $"{Path.GetFileName(ruta)}:{k}"));
        }

        // Assert
        faltantes.Should().BeEmpty("una clave sin texto mostraria la clave tecnica");
    }

    [GeneratedRegex(@"RA\.i18n\.(?:t|plural)\(\s*'([^']+)'")]
    private static partial Regex ClaveEnScript();

    [Theory]
    [InlineData("Web")]
    [InlineData("Servicio")]
    public void ClavesUsadasEnScripts_ExistenEnEspanolEIngles(string proyecto)
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer(proyecto, "es");
        IReadOnlyDictionary<string, string> en = Leer(proyecto, "en");
        string carpeta = RutasRepositorio.De("src", $"RadioAficionado.{proyecto}", "wwwroot", "js");

        // Act
        List<string> faltantes = new();
        foreach (string ruta in Directory.EnumerateFiles(carpeta, "*.js"))
        {
            foreach (string clave in ClaveEnScript().Matches(File.ReadAllText(ruta)).Select(m => m.Groups[1].Value).Distinct())
            {
                bool existe(IReadOnlyDictionary<string, string> d) => d.ContainsKey(clave) || (d.ContainsKey(clave + ".one") && d.ContainsKey(clave + ".other"));
                if (!existe(es) || !existe(en))
                {
                    faltantes.Add($"{Path.GetFileName(ruta)}:{clave}");
                }
            }
        }

        // Assert
        faltantes.Should().BeEmpty("el script pediria un texto que no existe");
    }

    [GeneratedRegex(@"(?:this\.Texto|Texto)\(\s*""((?:[^""\\]|\\.)*)""")]
    private static partial Regex TextoEnControlador();

    [Fact]
    public void MensajesDeControladoresYAtributos_ExistenComoClaveEnEspanolEIngles()
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer("Web", "es");
        IReadOnlyDictionary<string, string> en = Leer("Web", "en");
        string baseWeb = RutasRepositorio.De("src", "RadioAficionado.Web");
        List<string> textos = new();
        foreach (string ruta in Directory.EnumerateFiles(Path.Combine(baseWeb, "Controllers"), "*.cs"))
        {
            textos.AddRange(TextoEnControlador().Matches(File.ReadAllText(ruta)).Select(m => Regex.Unescape(m.Groups[1].Value)));
        }

        foreach (string carpeta in new[] { "ViewModels", "Models" })
        {
            foreach (string ruta in Directory.EnumerateFiles(Path.Combine(baseWeb, carpeta), "*.cs"))
            {
                textos.AddRange(Regex.Matches(File.ReadAllText(ruta), @"(?:ErrorMessage|\[Display\(Name)\s*=\s*""((?:[^""\\]|\\.)*)""")
                    .Select(m => Regex.Unescape(m.Groups[1].Value)));
            }
        }

        // Act
        List<string> faltantes = textos.Distinct().Where(t => !es.ContainsKey(t) || !en.ContainsKey(t)).ToList();

        // Assert
        textos.Should().NotBeEmpty();
        faltantes.Should().BeEmpty("los mensajes de validacion y de controladores usan su texto en espanol como clave");
    }
}
