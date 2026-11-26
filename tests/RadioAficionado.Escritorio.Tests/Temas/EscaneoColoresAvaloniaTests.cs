using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Escritorio.Tests.Temas;

/// <summary>
/// Test de escaneo del PRP de temas (Fase 4, Riesgo 2): las vistas de Escritorio y Movil no pueden llevar
/// colores fijos; todo color sale de los recursos de tema (<c>{DynamicResource Tema...}</c>) generados desde el catalogo.
/// Senala fichero y linea. Tambien comprueba que cada recurso usado existe de verdad.
/// </summary>
public class EscaneoColoresAvaloniaTests
{
    // Valor de atributo con color hexadecimal (#rgb, #argb, #rrggbb, #aarrggbb), p. ej. Background="#1a1a2e" o Value="#33e94560".
    private static readonly Regex _hexadecimalEnAtributo = new(
        "=\"#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6}|[0-9a-fA-F]{3,4})\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Colores con nombre fijados a propiedades de color (Transparent esta permitido: no es un color de tema).
    private static readonly Regex _nombreFijo = new(
        "(?:Foreground|Background|BorderBrush|Fill|Stroke|RowBackground)=\"(?:White|Black|Red|Green|Blue|Gray|Grey|Yellow|Orange|Silver|Gold|Cyan)\"|Property=\"(?:Foreground|Background|BorderBrush|Fill|Stroke)\"\\s+Value=\"(?:White|Black|Red|Green|Blue|Gray|Grey|Yellow|Orange|Silver|Gold|Cyan)\"",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _literalHexEnCodigo = new(
        "\"#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6}|[0-9a-fA-F]{3,4})\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Colores fijos en codigo de dibujo: Brushes.X o Colors.X (salvo Transparent). SKColors.Black solo como reserva inicial.
    private static readonly Regex _colorFijoEnCodigo = new(
        @"\b(?:Brushes|Colors)\.(?!Transparent\b)[A-Z][A-Za-z]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _recursoDinamico = new(
        @"\{DynamicResource\s+([A-Za-z0-9_.]+)\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _recursoEstatico = new(
        @"\{StaticResource\s+([A-Za-z0-9_.]+)\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static string RaizDelRepositorio()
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

        throw new InvalidOperationException("No se encontro la raiz del repositorio (RadioAficionado.slnx).");
    }

    private static IEnumerable<string> Ficheros(string patron, params string[] subcarpetas)
    {
        string raiz = RaizDelRepositorio();
        foreach (string proyecto in new[] { "RadioAficionado.Escritorio", "RadioAficionado.Mobile" })
        {
            string baseProyecto = Path.Combine(raiz, "src", proyecto);
            IEnumerable<string> candidatos = subcarpetas.Length == 0
                ? Directory.GetFiles(baseProyecto, patron, SearchOption.AllDirectories)
                : subcarpetas.Where(s => Directory.Exists(Path.Combine(baseProyecto, s)))
                    .SelectMany(s => Directory.GetFiles(Path.Combine(baseProyecto, s), patron, SearchOption.AllDirectories));
            foreach (string fichero in candidatos)
            {
                string normal = fichero.Replace('\\', '/');
                if (!normal.Contains("/obj/", StringComparison.Ordinal) && !normal.Contains("/bin/", StringComparison.Ordinal))
                {
                    yield return fichero;
                }
            }
        }
    }

    private static IEnumerable<string> BuscarEnVista(string fichero)
    {
        string[] lineas = File.ReadAllLines(fichero);
        for (int i = 0; i < lineas.Length; i++)
        {
            if (_hexadecimalEnAtributo.IsMatch(lineas[i]) || _nombreFijo.IsMatch(lineas[i]))
            {
                yield return $"{Path.GetFileName(fichero)}:{i + 1}: color fijo -> {lineas[i].Trim()}";
            }
        }
    }

    private static IEnumerable<string> BuscarEnCodigo(string fichero)
    {
        string[] lineas = File.ReadAllLines(fichero);
        for (int i = 0; i < lineas.Length; i++)
        {
            string linea = lineas[i];
            if (linea.TrimStart().StartsWith("//", StringComparison.Ordinal) || linea.TrimStart().StartsWith("///", StringComparison.Ordinal))
            {
                continue;
            }

            if (_literalHexEnCodigo.IsMatch(linea) || _colorFijoEnCodigo.IsMatch(linea))
            {
                yield return $"{Path.GetFileName(fichero)}:{i + 1}: color fijo en codigo -> {linea.Trim()}";
            }
        }
    }

    [Fact]
    public void Vistas_EscritorioYMovil_NoContienenColoresFijos()
    {
        // Act
        List<string> hallazgos = Ficheros("*.axaml").SelectMany(BuscarEnVista).ToList();

        // Assert
        hallazgos.Should().BeEmpty("los colores solo pueden salir de los recursos de tema ({DynamicResource Tema...})");
    }

    [Fact]
    public void ViewModels_EscritorioYMovil_NoDevuelvenHexadecimalesSinoNombresDeTema()
    {
        // Act
        List<string> hallazgos = Ficheros("*.cs", "ViewModels").SelectMany(BuscarEnCodigo).ToList();

        // Assert
        hallazgos.Should().BeEmpty("los ViewModels devuelven nombres de color de tema (correcto, error, serie-3...), no valores fijos");
    }

    [Fact]
    public void CodigoDeVistasYControles_EscritorioYMovil_NoUsaColoresFijos()
    {
        // Act
        List<string> hallazgos = Ficheros("*.cs", "Vistas", "Controles").SelectMany(BuscarEnCodigo).ToList();

        // Assert
        hallazgos.Should().BeEmpty("los controles propios leen la paleta del tema (Brushes.X o Colors.X estan prohibidos)");
    }

    [Fact]
    public void Escaneo_Detector_EncuentraHexadecimalesYNombresFijos()
    {
        // Arrange
        string temporal = Path.Combine(Path.GetTempPath(), $"escaneo-{Guid.NewGuid():N}.axaml");
        File.WriteAllText(temporal,
            "<Border Background=\"#1a1a2e\" />\n<TextBlock Foreground=\"{DynamicResource TemaTexto}\" />\n<Setter Property=\"Foreground\" Value=\"White\" />\n<Border Background=\"Transparent\" />\n");

        try
        {
            // Act
            List<string> hallazgos = BuscarEnVista(temporal).ToList();

            // Assert
            hallazgos.Should().HaveCount(2);
        }
        finally
        {
            File.Delete(temporal);
        }
    }

    [Fact]
    public void Escaneo_Detector_EncuentraColoresFijosEnCodigoEIgnoraTransparente()
    {
        // Arrange
        string temporal = Path.Combine(Path.GetTempPath(), $"escaneo-{Guid.NewGuid():N}.cs");
        File.WriteAllText(temporal, "string a = \"#ff0000\";\nIBrush b = Brushes.Black;\nIBrush c = Brushes.Transparent;\n// \"#ffffff\"\nstring d = \"correcto\";\n");

        try
        {
            // Act
            List<string> hallazgos = BuscarEnCodigo(temporal).ToList();

            // Assert
            hallazgos.Should().HaveCount(2);
        }
        finally
        {
            File.Delete(temporal);
        }
    }

    [Fact]
    public void Vistas_RecursosDeTemaUsados_ExistenEnLaExportacionDelCatalogo()
    {
        // Arrange
        HashSet<string> validos = CatalogoTemas.Todos
            .SelectMany(t => ExportadorTemaAvalonia.Exportar(t))
            .SelectMany(r => r.ClaveColor is null ? new[] { r.ClaveBrush } : new[] { r.ClaveBrush, r.ClaveColor })
            .ToHashSet(StringComparer.Ordinal);

        // Act
        List<string> inexistentes = new();
        foreach (string fichero in Ficheros("*.axaml"))
        {
            string[] lineas = File.ReadAllLines(fichero);
            for (int i = 0; i < lineas.Length; i++)
            {
                foreach (Match coincidencia in _recursoDinamico.Matches(lineas[i]))
                {
                    string clave = coincidencia.Groups[1].Value;
                    if (clave.StartsWith(ExportadorTemaAvalonia.Prefijo, StringComparison.Ordinal) && !validos.Contains(clave))
                    {
                        inexistentes.Add($"{Path.GetFileName(fichero)}:{i + 1}: {clave}");
                    }
                }
            }
        }

        // Assert
        inexistentes.Should().BeEmpty("un recurso mal escrito deja el color sin valor (texto invisible)");
    }

    [Fact]
    public void Vistas_ClavesHeredadas_NoSeUsanComoRecursoEstatico()
    {
        // Act
        List<string> estaticos = new();
        foreach (string fichero in Ficheros("*.axaml"))
        {
            string[] lineas = File.ReadAllLines(fichero);
            for (int i = 0; i < lineas.Length; i++)
            {
                foreach (Match coincidencia in _recursoEstatico.Matches(lineas[i]))
                {
                    string clave = coincidencia.Groups[1].Value;
                    if (ExportadorTemaAvalonia.AliasHeredadosEscritorio.ContainsKey(clave) || clave.StartsWith(ExportadorTemaAvalonia.Prefijo, StringComparison.Ordinal))
                    {
                        estaticos.Add($"{Path.GetFileName(fichero)}:{i + 1}: {clave}");
                    }
                }
            }
        }

        // Assert
        estaticos.Should().BeEmpty("un recurso estatico no sigue el cambio de tema en caliente");
    }

    [Fact]
    public void Vistas_AplicacionesAvalonia_NoFijanLaVarianteOscura()
    {
        // Arrange
        string raiz = RaizDelRepositorio();
        string escritorio = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Escritorio", "App.axaml"));
        string movil = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Mobile", "App.axaml"));

        // Assert (el tema por defecto es azul claro; el aplicador fija la variante segun el tema)
        escritorio.Should().NotContain("RequestedThemeVariant=\"Dark\"");
        movil.Should().NotContain("RequestedThemeVariant=\"Dark\"");
    }

    [Fact]
    public void Movil_AppAxaml_DeclaraZonasTactilesDe44Pixeles()
    {
        // Arrange
        string movil = File.ReadAllText(Path.Combine(RaizDelRepositorio(), "src", "RadioAficionado.Mobile", "App.axaml"));

        // Assert
        movil.Should().Contain("Property=\"MinHeight\" Value=\"44\"");
    }

    [Fact]
    public void Aplicaciones_EscritorioYMovil_EnlazanElAdaptadorDeTemasDeCompartido()
    {
        // Arrange
        string raiz = RaizDelRepositorio();
        string escritorio = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Escritorio", "RadioAficionado.Escritorio.csproj"));
        string movil = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Mobile", "RadioAficionado.Mobile.csproj"));

        // Assert (un unico origen del adaptador, compilado contra la version de Avalonia de cada proyecto)
        escritorio.Should().Contain("TemasAvalonia");
        movil.Should().Contain("TemasAvalonia");
    }
}
