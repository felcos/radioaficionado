using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Compartido.Idiomas;

namespace RadioAficionado.Web.Tests.Idiomas;

/// <summary>
/// Puerta de paridad extendida (PRP i18n-web, cierre): cubre TODOS los recursos propios (RecursoCorreo,
/// RecursoEmergencias, RecursoDemo, RecursoHerramientasExtra, RecursoAccesibilidad, RecursoApariencia,
/// RecursoPlataforma, RecursoServiciosLinea, RecursoCalculadorasWeb...) y no solo RecursoCompartido y RecursoWeb.
/// Descubre los ficheros por patron: un recurso nuevo entra en la puerta sin tocar este test.
/// </summary>
public sealed partial class ParidadRecursosPropiosTests
{
    private static readonly string[] Proyectos = { "RadioAficionado.Servicio", "RadioAficionado.Web" };

    /// <summary>Recursos ya cubiertos con mas detalle por <see cref="ParidadIdiomasTests"/>.</summary>
    private static readonly IReadOnlySet<string> CubiertosAparte = new HashSet<string>(StringComparer.Ordinal)
    {
        "RecursoCompartido", "RecursoWeb"
    };

    /// <summary>Claves (formato "Recurso:clave") cuyo ingles coincide a proposito con el espanol (siglas, marcas, formatos).</summary>
    private static readonly IReadOnlySet<string> IgualesAprobados = new HashSet<string>(StringComparer.Ordinal);

    private static IReadOnlyList<(string Proyecto, string Recurso)> Descubrir()
    {
        List<(string, string)> resultado = new();
        foreach (string proyecto in Proyectos)
        {
            string carpeta = RutasRepositorio.De("src", proyecto, "Resources");
            foreach (string ruta in Directory.EnumerateFiles(carpeta, "Recurso*.es.resx"))
            {
                string nombre = Path.GetFileName(ruta);
                string recurso = nombre[..nombre.IndexOf(".es.resx", StringComparison.Ordinal)];
                if (!CubiertosAparte.Contains(recurso))
                {
                    resultado.Add((proyecto, recurso));
                }
            }
        }

        return resultado;
    }

    /// <summary>Recursos propios descubiertos, para los casos de las pruebas.</summary>
    public static IEnumerable<object[]> RecursosPropios() => Descubrir().Select(r => new object[] { r.Proyecto, r.Recurso });

    private static IReadOnlyDictionary<string, string> Leer(string proyecto, string recurso, string idioma)
    {
        string ruta = RutasRepositorio.De("src", proyecto, "Resources", $"{recurso}.{idioma}.resx");
        return XDocument.Load(ruta).Root!.Elements("data")
            .ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")?.Value ?? string.Empty, StringComparer.Ordinal);
    }

    /// <summary>
    /// Quita los ejemplos literales <c>{{campo}}</c> (sintaxis de plantillas de correo, que se escribe con llaves dobles
    /// y cuyo nombre de ejemplo si se traduce): no son marcadores de formato.
    /// </summary>
    private static string SinLlavesLiterales(string texto) => LlavesDobles().Replace(texto, string.Empty);

    [GeneratedRegex(@"\{\{[^}]*\}\}")]
    private static partial Regex LlavesDobles();

    [Fact]
    public void RecursosPropios_SeDescubren_ConLosEsperados()
    {
        // Act
        List<string> nombres = Descubrir().Select(r => r.Recurso).ToList();

        // Assert
        nombres.Should().Contain(new[]
        {
            "RecursoCorreo", "RecursoEmergencias", "RecursoDemo", "RecursoHerramientasExtra", "RecursoAccesibilidad",
            "RecursoApariencia", "RecursoPlataforma", "RecursoServiciosLinea", "RecursoCalculadorasWeb"
        });
    }

    [Theory]
    [MemberData(nameof(RecursosPropios))]
    public void RecursoPropio_TieneIngles(string proyecto, string recurso)
    {
        // Act
        bool existe = File.Exists(RutasRepositorio.De("src", proyecto, "Resources", $"{recurso}.en.resx"));

        // Assert
        existe.Should().BeTrue($"{recurso} necesita su fichero en ingles");
    }

    [Theory]
    [MemberData(nameof(RecursosPropios))]
    public void RecursoPropio_EspanolEIngles_TienenLasMismasClaves(string proyecto, string recurso)
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer(proyecto, recurso, "es");
        IReadOnlyDictionary<string, string> en = Leer(proyecto, recurso, "en");

        // Act
        List<string> faltan = es.Keys.Except(en.Keys).OrderBy(k => k).ToList();
        List<string> sobran = en.Keys.Except(es.Keys).OrderBy(k => k).ToList();

        // Assert
        faltan.Should().BeEmpty($"faltan claves en ingles en {recurso}");
        sobran.Should().BeEmpty($"sobran claves en ingles en {recurso}");
    }

    [Theory]
    [MemberData(nameof(RecursosPropios))]
    public void RecursoPropio_TieneLosMismosMarcadoresYNingunTextoVacio(string proyecto, string recurso)
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer(proyecto, recurso, "es");
        IReadOnlyDictionary<string, string> en = Leer(proyecto, recurso, "en");

        // Act
        List<string> desajustadas = es.Keys.Intersect(en.Keys).Where(k => !ValidadorMarcadores.Coinciden(SinLlavesLiterales(es[k]), SinLlavesLiterales(en[k]))).OrderBy(k => k).ToList();
        List<string> vacios = es.Concat(en).Where(p => string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key).Distinct().ToList();

        // Assert
        desajustadas.Should().BeEmpty($"marcadores distintos en {recurso}");
        vacios.Should().BeEmpty($"textos vacios en {recurso}");
    }

    [Theory]
    [MemberData(nameof(RecursosPropios))]
    public void RecursoPropio_NoRepiteClavesSinDistinguirMayusculas(string proyecto, string recurso)
    {
        // Arrange
        XDocument documento = XDocument.Load(RutasRepositorio.De("src", proyecto, "Resources", $"{recurso}.es.resx"));

        // Act
        List<string> repetidas = documento.Root!.Elements("data").Select(d => d.Attribute("name")!.Value)
            .GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => string.Join("/", g)).ToList();

        // Assert
        repetidas.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(RecursosPropios))]
    public void RecursoPropio_FrasesLargas_NoQuedanSinTraducirEnIngles(string proyecto, string recurso)
    {
        // Arrange
        IReadOnlyDictionary<string, string> es = Leer(proyecto, recurso, "es");
        IReadOnlyDictionary<string, string> en = Leer(proyecto, recurso, "en");

        // Act
        List<string> iguales = es.Where(p => p.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 6
                && en.TryGetValue(p.Key, out string? valorEn) && valorEn == p.Value
                && !IgualesAprobados.Contains($"{recurso}:{p.Key}"))
            .Select(p => p.Key).ToList();

        // Assert
        iguales.Should().BeEmpty($"frases de 6 o mas palabras iguales en es y en ({recurso}): parecen sin traducir");
    }

    [Fact]
    public void ClavesUsadasEnVistas_ExistenEnSuRecursoPropio_EnEspanolEIngles()
    {
        // Arrange: cada vista declara "@inject IStringLocalizer<RecursoX> NOMBRE" y usa NOMBRE["clave"].
        Dictionary<string, IReadOnlyDictionary<string, string>> es = new();
        Dictionary<string, IReadOnlyDictionary<string, string>> en = new();
        List<string> faltantes = new();
        int usos = 0;

        foreach (string proyecto in Proyectos)
        {
            string carpeta = RutasRepositorio.De("src", proyecto, "Views");
            foreach (string ruta in Directory.EnumerateFiles(carpeta, "*.cshtml", SearchOption.AllDirectories))
            {
                string contenido = Regex.Replace(File.ReadAllText(ruta), @"@\*.*?\*@", string.Empty, RegexOptions.Singleline);
                foreach (Match inyeccion in Inyeccion().Matches(contenido))
                {
                    string recurso = inyeccion.Groups[1].Value;
                    string nombre = inyeccion.Groups[2].Value;
                    if (!File.Exists(RutasRepositorio.De("src", proyecto, "Resources", $"{recurso}.es.resx")))
                    {
                        continue;
                    }

                    string llave = proyecto + "/" + recurso;
                    if (!es.ContainsKey(llave))
                    {
                        es[llave] = Leer(proyecto, recurso, "es");
                        en[llave] = Leer(proyecto, recurso, "en");
                    }

                    usos++;
                    foreach (string clave in Regex.Matches(contenido, @"\b" + Regex.Escape(nombre) + @"\[""([^""]+)""").Select(m => m.Groups[1].Value).Distinct())
                    {
                        if (clave.EndsWith('_') || (es[llave].ContainsKey(clave) && en[llave].ContainsKey(clave)))
                        {
                            continue;
                        }

                        faltantes.Add($"{Path.GetFileName(ruta)}:{recurso}:{clave}");
                    }
                }
            }
        }

        // Assert
        usos.Should().BeGreaterThan(5);
        faltantes.Should().BeEmpty("una clave sin texto mostraria la clave tecnica al usuario");
    }

    [GeneratedRegex(@"@inject\s+IStringLocalizer<(Recurso\w+)>\s+(\w+)")]
    private static partial Regex Inyeccion();
}
