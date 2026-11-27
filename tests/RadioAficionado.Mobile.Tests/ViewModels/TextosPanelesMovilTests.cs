using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Tests.ViewModels;

/// <summary>
/// i18n de las vistas de Movil (PRP i18n-web, Fase 7): las vistas no llevan texto visible fijo, toda clave que usan existe en
/// es y en, y los paneles de Logbook, Mapa y Propagacion comparten los textos (e idioma) de la ventana principal.
/// </summary>
public sealed partial class TextosPanelesMovilTests
{
    /// <summary>Literales que se dejan fijos a proposito (unidades y siglas con minusculas).</summary>
    private static readonly IReadOnlySet<string> FijosAprobados = new HashSet<string>(StringComparer.Ordinal) { "QSOs", "DXCC" };

    [GeneratedRegex(@"\s(?:Text|Content|Header|Watermark|Title|ToolTip\.Tip|AutomationProperties\.Name|AutomationProperties\.HelpText|Label|PlaceholderText|Description)=""([^""{][^""]*)""")]
    private static partial Regex AtributoLiteral();

    [GeneratedRegex(@"Textos\[([A-Za-z0-9_.]+)\]")]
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
        Directory.EnumerateFiles(Path.Combine(Raiz(), "src", "RadioAficionado.Mobile", "Vistas"), "*.axaml");

    [Fact]
    public void Vistas_SinTextoVisibleFijo_TodoSaleDeTextosMovil()
    {
        // Act
        List<string> literales = new();
        foreach (string ruta in Vistas())
        {
            foreach (System.Text.RegularExpressions.Match m in AtributoLiteral().Matches(File.ReadAllText(ruta)))
            {
                string valor = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
                if (Regex.IsMatch(valor, @"[A-Za-zÁ-ú]{3,}") && valor.Any(char.IsLower) && !FijosAprobados.Contains(valor))
                {
                    literales.Add($"{Path.GetFileName(ruta)}: {valor}");
                }
            }
        }

        // Assert
        literales.Should().BeEmpty("todo texto visible sale de TextosMovil; literales:{0}{1}", Environment.NewLine, string.Join(Environment.NewLine, literales));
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
                if (TextosMovil.De(clave, "es") is null || TextosMovil.De(clave, "en") is null)
                {
                    faltan.Add($"{Path.GetFileName(ruta)}:{clave}");
                }
            }
        }

        // Assert
        faltan.Should().BeEmpty("una clave sin texto mostraria la clave tecnica");
    }

    [Theory]
    [InlineData("logbook.registrar", "Registrar QSO", "Log QSO")]
    [InlineData("mapa.porRegion", "Contactos por Región", "Contacts by region")]
    [InlineData("prop.hora", "Hora:", "Time:")]
    public void Textos_NuevosDeLosPaneles_TienenEspanolEIngles(string clave, string es, string en)
    {
        // Assert
        TextosMovil.De(clave, "es").Should().Be(es);
        TextosMovil.De(clave, "en").Should().Be(en);
    }

    [Fact]
    public void PanelesDeLogbookMapaYPropagacion_ComparteLosTextosDeLaVentanaPrincipal()
    {
        // Arrange
        TextosMovil textos = new();
        PanelLogbookMobileViewModel logbook = new(new Mock<IRepositorioQso>().Object, new Mock<IServicioConfiguracion>().Object, NullLogger<PanelLogbookMobileViewModel>.Instance);
        PanelMapaMobileViewModel mapa = new(new Mock<IRepositorioQso>().Object, NullLogger<PanelMapaMobileViewModel>.Instance);
        PanelPropagacionMobileViewModel propagacion = new(new Mock<IServicioPropagacion>().Object, NullLogger<PanelPropagacionMobileViewModel>.Instance);

        // Act
        logbook.Textos = textos;
        mapa.Textos = textos;
        propagacion.Textos = textos;
        textos.Idioma = "en";

        // Assert
        logbook.Textos["logbook.buscar"].Should().Be("Search");
        mapa.Textos["mapa.bandas"].Should().Be("Bands");
        propagacion.Textos["prop.regiones"].Should().Be("Regions:");
    }

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex Marcador();

    [GeneratedRegex(@"Textos(?:\.Formato)?\(?\[?""([A-Za-z0-9_.]+)""")]
    private static partial Regex ClaveEnViewModel();

    [Fact]
    public void TextosMovil_TodasLasClaves_TienenEspanolEInglesConLosMismosMarcadores()
    {
        // Act
        List<string> problemas = new();
        foreach (string clave in TextosMovil.Claves)
        {
            string? es = TextosMovil.De(clave, "es");
            string? en = TextosMovil.De(clave, "en");
            if (string.IsNullOrWhiteSpace(es) || string.IsNullOrWhiteSpace(en))
            {
                problemas.Add(clave + " (vacia)");
                continue;
            }

            string marcadoresEs = string.Join(",", Marcador().Matches(es).Select(m => m.Value).Distinct().OrderBy(x => x, StringComparer.Ordinal));
            string marcadoresEn = string.Join(",", Marcador().Matches(en).Select(m => m.Value).Distinct().OrderBy(x => x, StringComparer.Ordinal));
            if (marcadoresEs != marcadoresEn)
            {
                problemas.Add(clave + " (marcadores distintos)");
            }
        }

        // Assert
        problemas.Should().BeEmpty();
    }

    [Fact]
    public void ViewModels_ClavesDeTextosUsadas_ExistenEnEspanolEIngles()
    {
        // Arrange
        string carpeta = Path.Combine(Raiz(), "src", "RadioAficionado.Mobile", "ViewModels");
        List<string> faltantes = new();

        // Act
        foreach (string ruta in Directory.EnumerateFiles(carpeta, "*.cs"))
        {
            foreach (string clave in ClaveEnViewModel().Matches(File.ReadAllText(ruta)).Select(m => m.Groups[1].Value).Where(k => !k.EndsWith('.')).Distinct())
            {
                if (TextosMovil.De(clave, "es") is null || TextosMovil.De(clave, "en") is null)
                {
                    faltantes.Add(Path.GetFileName(ruta) + ":" + clave);
                }
            }
        }

        // Assert
        faltantes.Should().BeEmpty();
    }

    [Fact]
    public void ViewModels_NoMuestranBandasConObtenerNombre_SiempreEnEspanol()
    {
        // Arrange: ObtenerNombre() devuelve siempre espanol; para mostrar se usa NombresRadio.Banda con el idioma actual.
        string carpeta = Path.Combine(Raiz(), "src", "RadioAficionado.Mobile", "ViewModels");

        // Act
        List<string> usos = Directory.EnumerateFiles(carpeta, "*.cs")
            .Where(r => File.ReadAllText(r).Contains("Value.ObtenerNombre()", StringComparison.Ordinal) && !File.ReadAllText(r).Contains("clave de conteo", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .Select(n => n!)
            .ToList();

        // Assert
        usos.Should().BeEmpty();
    }

    [Fact]
    public void QsoMobileVm_DesdeEntidad_BandaSeMuestraEnElIdiomaPedido()
    {
        // Arrange
        Qso qso = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("W1AW"), DateTimeOffset.UtcNow, Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "59");

        // Act
        QsoMobileVm espanol = QsoMobileVm.DesdeEntidad(qso);
        QsoMobileVm ingles = QsoMobileVm.DesdeEntidad(qso, "en");

        // Assert
        (espanol.Banda, ingles.Banda).Should().Be(("20 metros", "20 meters"));
    }

    [Fact]
    public void ServiciosLinea_BandaDe_RespetaElIdioma()
    {
        // Act
        string ingles = PanelServiciosLineaMobileViewModel.BandaDe(7_100_000, "en");

        // Assert
        ingles.Should().Be("40 meters");
    }
}
