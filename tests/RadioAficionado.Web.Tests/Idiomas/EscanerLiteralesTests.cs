using FluentAssertions;

namespace RadioAficionado.Web.Tests.Idiomas;

/// <summary>
/// Puerta del PRP i18n-web: ninguna vista ni script puede llevar texto de usuario fijo fuera de las excepciones
/// aprobadas. Las vistas deben estar a 0; los scripts siguen una linea base que solo puede BAJAR (cada migracion
/// la reduce y el test obliga a actualizarla).
/// </summary>
public sealed class EscanerLiteralesTests
{
    /// <summary>Ficheros de script exentos: son el propio diccionario de textos o datos de referencia.</summary>
    private static readonly IReadOnlySet<string> ScriptsExentos = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "radioTextos.js" // diccionario es/en de la pantalla de radio (fuente de textos, no un uso)
    };

    /// <summary>
    /// Linea base de literales de script pendientes de migrar (fichero a cantidad). Ver DEUDA.md
    /// "i18n: textos de scripts pendientes". Solo puede bajar.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, int> LineaBaseScripts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        // Tablas de datos de referencia (descripciones del espectro y de los satelites): pasan a ficheros de datos
        // es/en en un PRP de contenido (DEUDA.md, "Datos de referencia en un solo idioma").
        { "Web/espectroRadio.js", 142 },
        { "Servicio/espectroRadio.js", 148 },
        { "Web/satelites.js", 29 }
    };

    /// <summary>Textos aprobados que no se traducen (atribuciones de licencia de mapas).</summary>
    private static readonly IReadOnlySet<string> TextosAprobados = new HashSet<string>(StringComparer.Ordinal)
    {
        "&copy; OpenStreetMap contributors &copy; CARTO"
    };

    private static IReadOnlyList<LiteralEncontrado> EscanearVistas(string carpetaRelativa)
    {
        string raiz = RutasRepositorio.De(carpetaRelativa);
        List<LiteralEncontrado> resultado = new();
        foreach (string ruta in Directory.EnumerateFiles(raiz, "*.cshtml", SearchOption.AllDirectories))
        {
            string nombre = Path.GetFileName(ruta);
            if (nombre.StartsWith("_ViewImports", StringComparison.Ordinal) || nombre.StartsWith("_ViewStart", StringComparison.Ordinal))
            {
                continue;
            }

            resultado.AddRange(ExtractorLiterales.BuscarEnVista(File.ReadAllText(ruta), Path.GetRelativePath(RutasRepositorio.Raiz, ruta)));
        }

        return resultado;
    }

    private static IReadOnlyDictionary<string, List<LiteralEncontrado>> EscanearScripts()
    {
        Dictionary<string, List<LiteralEncontrado>> resultado = new(StringComparer.OrdinalIgnoreCase);
        foreach (string proyecto in new[] { "RadioAficionado.Web", "RadioAficionado.Servicio" })
        {
            string carpeta = RutasRepositorio.De("src", proyecto, "wwwroot", "js");
            foreach (string ruta in Directory.EnumerateFiles(carpeta, "*.js"))
            {
                string nombre = Path.GetFileName(ruta);
                if (ScriptsExentos.Contains(nombre))
                {
                    continue;
                }

                string clave = proyecto.Replace("RadioAficionado.", string.Empty, StringComparison.Ordinal) + "/" + nombre;
                resultado[clave] = ExtractorLiterales.BuscarEnScript(File.ReadAllText(ruta), clave)
                    .Where(l => !TextosAprobados.Contains(l.Texto))
                    .ToList();
            }
        }

        return resultado;
    }

    private static string Describir(IEnumerable<LiteralEncontrado> literales)
    {
        return string.Join(Environment.NewLine, literales.Select(l => $"  {l.Fichero}:{l.Linea}: {l.Texto}"));
    }

    [Fact]
    public void VistasDeLaWeb_SinTextoFijo_TodoSaleDeRecursos()
    {
        // Act
        IReadOnlyList<LiteralEncontrado> literales = EscanearVistas(Path.Combine("src", "RadioAficionado.Web", "Views"));

        // Assert
        literales.Should().BeEmpty("todo texto visible de la Web sale de RecursoWeb; literales:{0}{1}", Environment.NewLine, Describir(literales));
    }

    [Fact]
    public void VistasDelServicio_SinTextoFijo_TodoSaleDeRecursos()
    {
        // Act
        IReadOnlyList<LiteralEncontrado> literales = EscanearVistas(Path.Combine("src", "RadioAficionado.Servicio", "Views"));

        // Assert
        literales.Should().BeEmpty("todo texto visible del Servicio sale de RecursoCompartido; literales:{0}{1}", Environment.NewLine, Describir(literales));
    }

    [Fact]
    public void Scripts_LiteralesFijos_NoSuperanLaLineaBase()
    {
        // Arrange
        IReadOnlyDictionary<string, List<LiteralEncontrado>> encontrados = EscanearScripts();

        // Act
        List<string> superan = encontrados
            .Where(par => par.Value.Count > LineaBaseScripts.GetValueOrDefault(par.Key, 0))
            .Select(par => $"{par.Key}: {par.Value.Count} (base {LineaBaseScripts.GetValueOrDefault(par.Key, 0)})")
            .ToList();

        // Assert
        superan.Should().BeEmpty("un script nuevo o ampliado no puede fijar textos de usuario: usa RA.i18n.t. Detalle:{0}{1}",
            Environment.NewLine, Describir(encontrados.Where(p => superan.Any(s => s.StartsWith(p.Key + ":", StringComparison.Ordinal))).SelectMany(p => p.Value)));
    }

    [Fact]
    public void Scripts_LineaBase_NoGuardaHolguraSinUsar()
    {
        // Arrange
        IReadOnlyDictionary<string, List<LiteralEncontrado>> encontrados = EscanearScripts();

        // Act
        List<string> holgura = LineaBaseScripts
            .Where(par => encontrados.TryGetValue(par.Key, out List<LiteralEncontrado>? lista) && lista.Count < par.Value)
            .Select(par => $"{par.Key}: base {par.Value}, ahora {encontrados[par.Key].Count}")
            .ToList();

        // Assert
        holgura.Should().BeEmpty("la linea base solo puede bajar: actualiza LineaBaseScripts");
    }

    [Fact]
    public void Scripts_LineaBase_ReferenciaFicherosExistentes()
    {
        // Arrange
        IReadOnlyDictionary<string, List<LiteralEncontrado>> encontrados = EscanearScripts();

        // Act
        List<string> inexistentes = LineaBaseScripts.Keys.Where(k => !encontrados.ContainsKey(k)).ToList();

        // Assert
        inexistentes.Should().BeEmpty();
    }

    [Fact]
    public void BuscarEnVista_TextoFijo_LoDetectaConLinea()
    {
        // Arrange
        string vista = "<div>\n  <p>Hola mundo</p>\n</div>";

        // Act
        IReadOnlyList<LiteralEncontrado> literales = ExtractorLiterales.BuscarEnVista(vista, "x.cshtml");

        // Assert
        literales.Should().ContainSingle().Which.Linea.Should().Be(2);
    }

    [Fact]
    public void BuscarEnVista_TextoDeRecursoYCodigo_NoCuenta()
    {
        // Arrange
        string vista = "@{ ViewData[\"x\"] = \"Texto fijo en codigo\"; }\n<p>@L[\"Clave\"]</p>\n<script>var a = 'Texto en script';</script>\n<!-- comentario fijo -->\n<span>USB</span>";

        // Act
        IReadOnlyList<LiteralEncontrado> literales = ExtractorLiterales.BuscarEnVista(vista, "x.cshtml");

        // Assert
        literales.Should().BeEmpty();
    }

    [Fact]
    public void BuscarEnVista_AtributoPlaceholderFijo_LoDetecta()
    {
        // Arrange
        string vista = "<input placeholder=\"Buscar indicativo...\" />";

        // Act
        IReadOnlyList<LiteralEncontrado> literales = ExtractorLiterales.BuscarEnVista(vista, "x.cshtml");

        // Assert
        literales.Should().ContainSingle().Which.Texto.Should().Be("Buscar indicativo...");
    }

    [Theory]
    [InlineData("Importando...", true)]
    [InlineData("Error: ", true)]
    [InlineData("CambiarPtt", false)]
    [InlineData("Rig_RadioNoDisponible", false)]
    [InlineData("No hay datos disponibles", true)]
    [InlineData("alert alert-warning mt-2", false)]
    [InlineData("application/json", false)]
    [InlineData("<td class=\"", false)]
    [InlineData("#panel-logbook", false)]
    [InlineData("Conexión perdida", true)]
    public void EsTextoDeUsuario_Cadenas_ClasificaBien(string cadena, bool esperado)
    {
        // Act
        bool resultado = ExtractorLiterales.EsTextoDeUsuario(cadena);

        // Assert
        resultado.Should().Be(esperado);
    }
}
