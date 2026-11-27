using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;

namespace RadioAficionado.Servicio.Tests.Apariencia;

/// <summary>
/// Tests del rediseno de marca ETER del Servicio local (ADR-037): assets y fuentes locales presentes, layout con
/// marca en la barra lateral, hojas sin colores fijos ni CDN, estados vacio/carga/error y textos es/en con paridad.
/// </summary>
public sealed class DisenoMarcaServicioTests
{
    private static string RaizServicio()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
            {
                return Path.Combine(directorio.FullName, "src", "RadioAficionado.Servicio");
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    [Theory]
    [InlineData("wwwroot/img/logo-eter.png")]
    [InlineData("wwwroot/img/insignia.png")]
    [InlineData("wwwroot/img/insignia-256.png")]
    [InlineData("wwwroot/img/isotipo-eter.svg")]
    [InlineData("wwwroot/img/favicon-32.png")]
    [InlineData("wwwroot/img/apple-touch-icon.png")]
    [InlineData("wwwroot/favicon.svg")]
    [InlineData("wwwroot/lib/fonts/OFL-Oswald.txt")]
    [InlineData("wwwroot/lib/fonts/OFL-Inter.txt")]
    public void Assets_DeMarca_ExistenYNoEstanVacios(string ruta)
    {
        // Arrange
        string completa = Path.Combine(RaizServicio(), ruta);

        // Act
        bool existe = File.Exists(completa);

        // Assert
        existe.Should().BeTrue();
        new FileInfo(completa).Length.Should().BeGreaterThan(100);
    }

    [Fact]
    public void HojaMarca_Fuentes_ApuntanAFicherosLocalesExistentes()
    {
        // Arrange
        string css = File.ReadAllText(Path.Combine(RaizServicio(), "wwwroot", "css", "marca.css"));

        // Act
        List<string> rutas = Regex.Matches(css, @"url\(""\.\./(lib/fonts/[^""]+)""\)").Select(m => m.Groups[1].Value).ToList();

        // Assert
        rutas.Should().HaveCount(4);
        rutas.Should().OnlyContain(r => File.Exists(Path.Combine(RaizServicio(), "wwwroot", r)));
    }

    [Theory]
    [InlineData("marca.css")]
    [InlineData("diseno.css")]
    public void HojasDeDiseno_Estilos_NoUsanColoresFijosNiCdn(string hoja)
    {
        // Arrange
        string css = File.ReadAllText(Path.Combine(RaizServicio(), "wwwroot", "css", hoja));
        Regex color = new(@"#[0-9a-fA-F]{3,8}\b|\brgba?\(|\bhsla?\(", RegexOptions.CultureInvariant);

        // Assert
        color.IsMatch(css).Should().BeFalse();
        css.Should().NotContain("http");
    }

    [Fact]
    public void Layout_BarraLateral_UsaMarcaInsigniaYCargaLasHojasEnOrden()
    {
        // Arrange
        string layout = File.ReadAllText(Path.Combine(RaizServicio(), "Views", "Shared", "_LayoutApp.cshtml"));

        // Assert
        layout.Should().Contain("sidebar-marca");
        layout.Should().Contain("_Isotipo");
        layout.Should().Contain("sidebar-pie__insignia");
        layout.IndexOf("css/marca.css", StringComparison.Ordinal).Should().BeLessThan(layout.IndexOf("css/operacion.css", StringComparison.Ordinal));
        layout.IndexOf("css/diseno.css", StringComparison.Ordinal).Should().BeGreaterThan(layout.IndexOf("css/paneles.css", StringComparison.Ordinal));
    }

    [Fact]
    public void HojaDiseno_Contiene_EstadosVacioCargaErrorYRespetaMovimientoReducido()
    {
        // Arrange
        string css = File.ReadAllText(Path.Combine(RaizServicio(), "wwwroot", "css", "diseno.css"));

        // Assert
        css.Should().Contain(".ra-vacio");
        css.Should().Contain(".ra-cargando");
        css.Should().Contain(".ra-error");
        css.Should().Contain("prefers-reduced-motion");
        css.Should().Contain(":focus-visible");
        css.Should().Contain("--tema-dato-1");
    }

    [Fact]
    public void Recursos_Marca_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Arrange
        string[] claves = ["Marca_Nombre", "Marca_Lema", "Marca_InsigniaAlt", "Marca_Indicativo"];

        // Act
        Dictionary<string, string> es = Cargar("es");
        Dictionary<string, string> en = Cargar("en");

        // Assert
        claves.Should().OnlyContain(c => es.ContainsKey(c) && en.ContainsKey(c) && es[c].Length > 0 && en[c].Length > 0);
        en["Marca_Lema"].Should().NotBe(es["Marca_Lema"]);
    }

    private static Dictionary<string, string> Cargar(string cultura)
    {
        string ruta = Path.Combine(RaizServicio(), "Resources", $"RecursoCompartido.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
    }
}
