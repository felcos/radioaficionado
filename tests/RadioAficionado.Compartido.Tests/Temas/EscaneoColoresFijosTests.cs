using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Compartido.Temas;

namespace RadioAficionado.Compartido.Tests.Temas;

/// <summary>
/// Test de escaneo (Riesgo 2 del PRP de temas): falla si aparecen colores fijos (hexadecimales, rgb/rgba/hsl)
/// en las hojas de estilo, scripts y vistas web migrados, fuera de los alias permitidos. Los colores solo pueden
/// salir del catalogo (variables <c>--tema-*</c>). Senala fichero y linea.
/// </summary>
public class EscaneoColoresFijosTests
{
    private static readonly Regex _hexadecimal = new(
        @"(?<![&\w#])#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6}|[0-9a-fA-F]{3,4})(?![0-9a-zA-Z_-])", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _funcionColor = new(
        @"\b(?:rgba?|hsla?)\(", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _sombraNeutra = new(
        @"(?:box-shadow|text-shadow)\s*:[^;]*rgba\(\s*0\s*,\s*0\s*,\s*0\s*,", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _usoDeToken = new(
        @"--tema-([a-z0-9-]+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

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

    private static IReadOnlyList<string> FicherosMigrados()
    {
        string raiz = RaizDelRepositorio();
        string src = Path.Combine(raiz, "src");
        List<string> ficheros = new();

        ficheros.AddRange(Directory.GetFiles(Path.Combine(src, "RadioAficionado.Servicio", "wwwroot", "css"), "*.css"));
        ficheros.AddRange(Directory.GetFiles(Path.Combine(src, "RadioAficionado.Servicio", "wwwroot", "js"), "*.js"));
        ficheros.AddRange(Directory.GetFiles(Path.Combine(src, "RadioAficionado.Servicio", "Views"), "*.cshtml", SearchOption.AllDirectories));
        ficheros.AddRange(Directory.GetFiles(Path.Combine(src, "RadioAficionado.Web", "wwwroot", "css"), "*.css"));
        ficheros.AddRange(Directory.GetFiles(Path.Combine(src, "RadioAficionado.Web", "wwwroot", "js"), "*.js"));
        ficheros.AddRange(Directory.GetFiles(Path.Combine(src, "RadioAficionado.Web", "Views"), "*.cshtml", SearchOption.AllDirectories));
        ficheros.AddRange(Directory.GetFiles(Path.Combine(src, "RadioAficionado.Web", "Views", "Shared"), "*.css"));
        ficheros.AddRange(Directory.GetFiles(Path.Combine(src, "RadioAficionado.Compartido", "Temas", "Recursos")));
        return ficheros;
    }

    private static IEnumerable<string> BuscarColoresFijos(string fichero)
    {
        string[] lineas = File.ReadAllLines(fichero);
        for (int i = 0; i < lineas.Length; i++)
        {
            string linea = lineas[i];
            if (_hexadecimal.IsMatch(linea))
            {
                yield return $"{Path.GetFileName(fichero)}:{i + 1}: color hexadecimal fijo -> {linea.Trim()}";
            }

            if (_funcionColor.IsMatch(linea) && !_sombraNeutra.IsMatch(linea))
            {
                yield return $"{Path.GetFileName(fichero)}:{i + 1}: color rgb/hsl fijo -> {linea.Trim()}";
            }
        }
    }

    [Fact]
    public void Ficheros_Migrados_NoContienenColoresFijos()
    {
        // Act
        List<string> hallazgos = FicherosMigrados().SelectMany(BuscarColoresFijos).ToList();

        // Assert
        hallazgos.Should().BeEmpty("los colores solo pueden salir del catalogo de temas (--tema-*); alias permitidos: ninguno con valor fijo");
    }

    [Fact]
    public void Escaneo_Detector_EncuentraUnColorHexadecimalNuevo()
    {
        // Arrange
        string temporal = Path.Combine(Path.GetTempPath(), $"escaneo-{Guid.NewGuid():N}.css");
        File.WriteAllText(temporal, ".a { color: #ff0000; }\n.b { color: var(--tema-texto); }\n.c { background: rgba(1, 2, 3, 0.5); }\n");

        try
        {
            // Act
            List<string> hallazgos = BuscarColoresFijos(temporal).ToList();

            // Assert
            hallazgos.Should().HaveCount(2);
            hallazgos[0].Should().Contain(":1:");
            hallazgos[1].Should().Contain(":3:");
        }
        finally
        {
            File.Delete(temporal);
        }
    }

    [Fact]
    public void Escaneo_Detector_IgnoraEntidadesHtmlYSombrasNeutras()
    {
        // Arrange
        string temporal = Path.Combine(Path.GetTempPath(), $"escaneo-{Guid.NewGuid():N}.cshtml");
        File.WriteAllText(temporal, "<span>&#9881; &#128225;</span>\n.s { box-shadow: 0 1px 2px rgba(0, 0, 0, .05); }\n");

        try
        {
            // Act
            List<string> hallazgos = BuscarColoresFijos(temporal).ToList();

            // Assert
            hallazgos.Should().BeEmpty();
        }
        finally
        {
            File.Delete(temporal);
        }
    }

    [Fact]
    public void Ficheros_Migrados_SoloUsanTokensQueExistenEnElCatalogo()
    {
        // Arrange
        HashSet<string> validos = new(StringComparer.Ordinal);
        foreach (string token in NombresToken.Todos)
        {
            validos.Add(token);
            validos.Add(token + "-rgb");
        }

        for (int i = 1; i <= PaletaDatos.NumeroDeSeries; i++)
        {
            validos.Add("dato-" + i);
        }

        for (int i = 0; i < PaletaDatos.MaximoParadasWaterfall; i++)
        {
            validos.Add("wf-" + i);
        }

        validos.Add("wf-paradas");
        validos.Add("mapa-filtro");

        // Prefijos que el codigo completa con un indice en tiempo de ejecucion (por ejemplo 'var(--tema-dato-' + n).
        validos.Add("dato");
        validos.Add("wf");

        // Act
        List<string> desconocidos = new();
        foreach (string fichero in FicherosMigrados())
        {
            string[] lineas = File.ReadAllLines(fichero);
            for (int i = 0; i < lineas.Length; i++)
            {
                foreach (Match coincidencia in _usoDeToken.Matches(lineas[i]))
                {
                    string nombre = coincidencia.Groups[1].Value.TrimEnd('-');
                    if (!validos.Contains(nombre))
                    {
                        desconocidos.Add($"{Path.GetFileName(fichero)}:{i + 1}: --tema-{nombre}");
                    }
                }
            }
        }

        // Assert
        desconocidos.Should().BeEmpty("un token mal escrito deja el color sin valor (texto ilegible)");
    }

    [Fact]
    public void AliasAntiguos_HojasDeEstilo_SeConservanApuntandoAlToken()
    {
        // Arrange
        string raiz = RaizDelRepositorio();
        string servicio = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Servicio", "wwwroot", "css", "sitio.css"));
        string web = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Web", "wwwroot", "css", "sitio.css"));
        string[] aliasServicio =
        [
            "--color-fondo", "--color-fondo-panel", "--color-fondo-input", "--color-borde", "--color-texto", "--color-texto-tenue",
            "--color-acento", "--color-peligro", "--color-advertencia", "--color-info", "--color-tx", "--color-rx", "--color-cq",
            "--color-nuevo-dxcc", "--color-sin-confirmar", "--color-dirigido", "--color-nueva-banda", "--color-trabajado"
        ];
        string[] aliasWeb =
        [
            "--ra-fondo", "--ra-fondo-secundario", "--ra-tarjeta", "--ra-borde", "--ra-acento", "--ra-acento-hover",
            "--ra-texto", "--ra-texto-suave", "--ra-input", "--ra-modo-bg", "--ra-exito", "--ra-advertencia"
        ];

        // Assert (Art. 5: ningun nombre antiguo desaparece; ahora son alias del token nuevo)
        foreach (string alias in aliasServicio)
        {
            Regex.IsMatch(servicio, Regex.Escape(alias) + @":\s*var\(--tema-").Should().BeTrue($"{alias} debe seguir definido como alias");
        }

        foreach (string alias in aliasWeb)
        {
            Regex.IsMatch(web, Regex.Escape(alias) + @":\s*var\(--tema-").Should().BeTrue($"{alias} debe seguir definido como alias");
        }
    }

    [Fact]
    public void Layouts_Web_NoFijanElTemaOscuro()
    {
        // Arrange
        string raiz = RaizDelRepositorio();
        string servicio = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Servicio", "Views", "Shared", "_LayoutApp.cshtml"));
        string web = File.ReadAllText(Path.Combine(raiz, "src", "RadioAficionado.Web", "Views", "Shared", "_Layout.cshtml"));

        // Assert (Gotchas del PRP: bg-dark text-light en body y data-bs-theme="dark" fijo impedian los temas claros)
        servicio.Should().NotContain("<body class=\"bg-dark text-light\">");
        web.Should().NotContain("data-bs-theme=\"dark\">");
        servicio.Should().Contain("RecursosTemas.ScriptArranque");
        web.Should().Contain("RecursosTemas.ScriptArranque");
    }
}
