using System.Text.RegularExpressions;
using FluentAssertions;

namespace RadioAficionado.Web.Tests.Diseno;

/// <summary>
/// Tests del rediseno de marca ETER de la Web: assets locales presentes, fuentes referenciadas existentes,
/// layout con cabecera y pie de marca y textos localizados en espanol e ingles.
/// </summary>
public class DisenoMarcaTests
{
    private static string RaizWeb()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
            {
                return Path.Combine(directorio.FullName, "src", "RadioAficionado.Web");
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
    [InlineData("wwwroot/img/icon-192.png")]
    [InlineData("wwwroot/img/icon-512.png")]
    [InlineData("wwwroot/img/icon-512-maskable.png")]
    [InlineData("wwwroot/img/apple-touch-icon.png")]
    [InlineData("wwwroot/favicon-eter.svg")]
    [InlineData("wwwroot/favicon.svg")]
    [InlineData("wwwroot/manifest.webmanifest")]
    [InlineData("wwwroot/lib/fonts/OFL-Oswald.txt")]
    [InlineData("wwwroot/lib/fonts/OFL-Inter.txt")]
    public void Assets_DeMarca_ExistenYNoEstanVacios(string ruta)
    {
        // Arrange
        string completa = Path.Combine(RaizWeb(), ruta);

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
        string css = File.ReadAllText(Path.Combine(RaizWeb(), "wwwroot", "css", "marca.css"));

        // Act
        List<string> rutas = Regex.Matches(css, @"url\(""\.\./(lib/fonts/[^""]+)""\)").Select(m => m.Groups[1].Value).ToList();

        // Assert
        rutas.Should().HaveCount(4);
        rutas.Should().OnlyContain(r => File.Exists(Path.Combine(RaizWeb(), "wwwroot", r)));
        css.Should().NotContain("http");
    }

    [Fact]
    public void Manifiesto_Pwa_DeclaraIconosExistentes()
    {
        // Arrange
        string json = File.ReadAllText(Path.Combine(RaizWeb(), "wwwroot", "manifest.webmanifest"));

        // Act
        List<string> iconos = Regex.Matches(json, "\"src\": \"/([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

        // Assert
        iconos.Should().HaveCountGreaterThanOrEqualTo(3);
        iconos.Should().OnlyContain(r => File.Exists(Path.Combine(RaizWeb(), "wwwroot", r)));
    }

    [Fact]
    public void Layout_Cabecera_UsaMarcaPieConInsigniaYPuntoDeExtensionDeNavegacion()
    {
        // Arrange
        string layout = File.ReadAllText(Path.Combine(RaizWeb(), "Views", "Shared", "_Layout.cshtml"));

        // Assert
        layout.Should().Contain("ra-cabecera");
        layout.Should().Contain("_Isotipo");
        layout.Should().Contain("ra-pie__insignia");
        layout.Should().Contain("PUNTO DE EXTENSION: SECCIONES DE NAVEGACION");
        layout.Should().Contain("css/marca.css");
        layout.Should().Contain("css/diseno.css");
    }

    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public void Recursos_Marca_TienenLasClavesEnCadaIdioma(string idioma)
    {
        // Arrange
        string resx = File.ReadAllText(Path.Combine(RaizWeb(), "Resources", $"RecursoWeb.{idioma}.resx"));
        string[] claves = ["Marca_Nombre", "Marca_Lema", "Marca_InsigniaAlt", "Marca_Indicativo", "Marca_Hero_ProbarDemo", "Marca_Hero_Sobretitulo", "Tema_Eter", "Tema_Eter_Descripcion"];

        // Act
        string[] faltan = claves.Where(c => !resx.Contains($"name=\"{c}\"")).ToArray();

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void HojasDeDiseno_Estilos_NoUsanColoresFijosNiCdn()
    {
        // Arrange
        string[] hojas = ["marca.css", "diseno.css"];
        Regex color = new(@"#[0-9a-fA-F]{3,8}\b|\brgba?\(|\bhsla?\(", RegexOptions.CultureInvariant);

        // Act
        string[] con = hojas.Where(h => color.IsMatch(File.ReadAllText(Path.Combine(RaizWeb(), "wwwroot", "css", h)))).ToArray();

        // Assert
        con.Should().BeEmpty();
    }
}
