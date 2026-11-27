using System.ComponentModel;
using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Textos de las vistas de Escritorio (PRP i18n-web, Fase 7): paridad es/en, cambio de idioma en caliente, respaldo y la
/// puerta de escaneo que impide volver a fijar texto visible en un AXAML.
/// </summary>
public sealed partial class TextosEscritorioTests
{
    /// <summary>Literales que se dejan fijos a proposito: anfitriones y ejemplos tecnicos que no se traducen.</summary>
    private static readonly IReadOnlySet<string> FijosAprobados = new HashSet<string>(StringComparer.Ordinal)
    {
        "rotate.aprs2.net", "localhost", "dxc.ve7cc.net", "EA4ABC", "rigctld TCP"
    };

    [GeneratedRegex(@"\s(?:Text|Content|Header|Watermark|Title|ToolTip\.Tip|AutomationProperties\.Name|AutomationProperties\.HelpText|Label|PlaceholderText|Description|OnContent|OffContent)=""([^""{][^""]*)""")]
    private static partial Regex AtributoLiteral();

    [GeneratedRegex(@"\[(Esc_[A-Za-z0-9_]+)\],\s*Source=\{x:Static txt:TextosEscritorio\.Instancia\}")]
    private static partial Regex ClaveUsada();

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

    private static IEnumerable<string> Vistas() =>
        Directory.EnumerateFiles(Path.Combine(Raiz(), "src", "RadioAficionado.Escritorio"), "*.axaml", SearchOption.AllDirectories)
            .Where(r => !r.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !r.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal));

    [Fact]
    public void EspanolEIngles_TienenLasMismasClaves()
    {
        // Arrange
        HashSet<string> es = TextosEscritorio.Claves.ToHashSet();

        // Act
        List<string> faltanEnIngles = es.Where(k => TextosEscritorio.De(k, "en") is null).ToList();

        // Assert
        es.Should().HaveCountGreaterThan(200);
        faltanEnIngles.Should().BeEmpty();
    }

    [Fact]
    public void Textos_NoEstanVaciosYLosMarcadoresCoinciden()
    {
        // Act
        List<string> vacios = TextosEscritorio.Claves.Where(k => string.IsNullOrWhiteSpace(TextosEscritorio.De(k, "es")) || string.IsNullOrWhiteSpace(TextosEscritorio.De(k, "en"))).ToList();
        List<string> marcadores = TextosEscritorio.Claves.Where(k => !ValidadorMarcadores.Coinciden(TextosEscritorio.De(k, "es")!, TextosEscritorio.De(k, "en")!)).ToList();

        // Assert
        vacios.Should().BeEmpty();
        marcadores.Should().BeEmpty();
    }

    [Fact]
    public void Ingles_NoDejaFrasesLargasEnEspanol()
    {
        // Act
        List<string> iguales = TextosEscritorio.Claves
            .Where(k => TextosEscritorio.De(k, "es")!.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 5
                && TextosEscritorio.De(k, "es") == TextosEscritorio.De(k, "en"))
            .ToList();

        // Assert
        iguales.Should().BeEmpty();
    }

    [Fact]
    public void ClavesUsadasEnLasVistas_ExistenEnEspanolEIngles()
    {
        // Act
        List<string> faltan = new();
        foreach (string ruta in Vistas())
        {
            foreach (string clave in ClaveUsada().Matches(File.ReadAllText(ruta)).Select(m => m.Groups[1].Value).Distinct())
            {
                if (TextosEscritorio.De(clave, "es") is null || TextosEscritorio.De(clave, "en") is null)
                {
                    faltan.Add($"{Path.GetFileName(ruta)}:{clave}");
                }
            }
        }

        // Assert
        faltan.Should().BeEmpty("una clave sin texto mostraria la clave tecnica");
    }

    [Fact]
    public void TodaClaveDelFichero_SeUsaEnAlgunaVista()
    {
        // Arrange
        HashSet<string> usadas = Vistas().SelectMany(r => ClaveUsada().Matches(File.ReadAllText(r)).Select(m => m.Groups[1].Value)).ToHashSet();

        // Act
        HashSet<string> usadasEnCodigo = ClavesMensajeEnViewModels();
        List<string> huerfanas = TextosEscritorio.Claves.Where(k => !usadas.Contains(k) && !(k.StartsWith("Esc_Msg_", StringComparison.Ordinal) && usadasEnCodigo.Contains(k))).ToList();

        // Assert
        huerfanas.Should().BeEmpty("las claves sin uso se quedan sin traducir y sin mantener");
    }

    [Fact]
    public void Vistas_SinTextoVisibleFijo_TodoSaleDeLosTextos()
    {
        // Act
        List<string> literales = new();
        foreach (string ruta in Vistas())
        {
            foreach (Match m in AtributoLiteral().Matches(File.ReadAllText(ruta)))
            {
                string valor = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
                bool tieneLetras = Regex.IsMatch(valor, @"[A-Za-zÁ-ú]{3,}");
                bool tieneMinusculas = valor.Any(char.IsLower);
                if (tieneLetras && tieneMinusculas && !FijosAprobados.Contains(valor))
                {
                    literales.Add($"{Path.GetFileName(ruta)}: {valor}");
                }
            }
        }

        // Assert
        literales.Should().BeEmpty("todo texto visible o nombre accesible sale de TextosEscritorio; literales:{0}{1}", Environment.NewLine, string.Join(Environment.NewLine, literales));
    }

    [Fact]
    public void EstablecerIdioma_Ingles_CambiaLosTextosYAvisaALosEnlaces()
    {
        // Arrange
        TextosEscritorio textos = new();
        List<string?> avisos = new();
        ((INotifyPropertyChanged)textos).PropertyChanged += (_, e) => avisos.Add(e.PropertyName);

        // Act
        string antes = textos["Esc_Guardar"];
        textos.EstablecerIdioma("en");

        // Assert
        antes.Should().Be("Guardar");
        textos["Esc_Guardar"].Should().Be("Save");
        avisos.Should().Contain("Item[]");
    }

    [Theory]
    [InlineData("pt")]
    [InlineData("ca")]
    [InlineData("klingon")]
    [InlineData(null)]
    public void EstablecerIdioma_SinFicheroOInexistente_CaeAlEspanol(string? idioma)
    {
        // Arrange
        TextosEscritorio textos = new();

        // Act
        textos.EstablecerIdioma(idioma);

        // Assert
        textos["Esc_Guardar"].Should().Be("Guardar");
    }

    [Fact]
    public void ClaveInexistente_DevuelveLaPropiaClave()
    {
        // Act
        string texto = new TextosEscritorio()["Esc_NoExiste"];

        // Assert
        texto.Should().Be("Esc_NoExiste");
    }

    [Fact]
    public void Formatear_SustituyeLosMarcadores()
    {
        // Arrange
        TextosEscritorio textos = new();

        // Act
        string resultado = textos.Formatear("Esc_Guardar");

        // Assert
        resultado.Should().Be("Guardar");
    }

    private static HashSet<string> ClavesMensajeEnViewModels()
    {
        string carpeta = Path.Combine(Raiz(), "src", "RadioAficionado.Escritorio", "ViewModels");
        return Directory.EnumerateFiles(carpeta, "*.cs")
            .SelectMany(r => Regex.Matches(File.ReadAllText(r), "\"(Esc_Msg_[A-Za-z0-9_]+)\"").Select(m => m.Groups[1].Value))
            .ToHashSet();
    }

    [Fact]
    public void MensajesDeViewModels_ClavesUsadasEnElCodigo_ExistenEnEspanolEIngles()
    {
        // Act
        List<string> faltan = ClavesMensajeEnViewModels()
            .Where(k => TextosEscritorio.De(k, "es") is null || TextosEscritorio.De(k, "en") is null)
            .ToList();

        // Assert
        ClavesMensajeEnViewModels().Should().HaveCountGreaterThan(20);
        faltan.Should().BeEmpty("los mensajes de los ViewModels salen de TextosEscritorio y no pueden mostrar la clave tecnica");
    }

    [Fact]
    public void MensajeDeViewModel_EnIngles_LlevaLosMarcadoresDeSusArgumentos()
    {
        // Act
        string? ingles = TextosEscritorio.De("Esc_Msg_DxccCargado", "en");

        // Assert
        ingles.Should().Be("Data loaded: {0}/{1} worked");
    }
}
