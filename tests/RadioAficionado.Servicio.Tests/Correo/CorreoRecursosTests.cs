using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Correo;

/// <summary>i18n (paridad es/en, claves del script y de las vistas, marcadores) y reglas de la pantalla del correo de radio: sin colores fijos, sin HTML inyectado, con ids coherentes.</summary>
public sealed class CorreoRecursosTests
{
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

    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoCorreo.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
    }

    private static string Leer(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz(), "src", "RadioAficionado.Servicio" }.Concat(partes).ToArray()));

    [Fact]
    public void Claves_EnEspanolEIngles_SonLasMismasYNoEstanVacias()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Assert
        es.Keys.OrderBy(k => k).Should().Equal(en.Keys.OrderBy(k => k));
        es.Values.Should().OnlyContain(v => v.Length > 0);
        en.Values.Should().OnlyContain(v => v.Length > 0);
        es.Should().ContainKeys("Cor_Titulo", "Cor_Nav");
    }

    [Fact]
    public void ClavesCorreo_CoincidenConLasClavesDelRecurso()
    {
        // Arrange
        List<string> enRecursos = Recursos("es").Keys.Where(k => k.StartsWith("Cor_", StringComparison.Ordinal)).ToList();

        // Assert
        ClavesCorreo.Todas.Should().BeEquivalentTo(enRecursos);
    }

    [Fact]
    public void Marcadores_EnEspanolEIngles_SonLosMismosEnCadaTexto()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");
        Regex marcador = new(@"\{\d+\}");

        // Act
        List<string> desajustadas = es.Keys
            .Where(k => !marcador.Matches(es[k]).Select(m => m.Value).OrderBy(v => v).SequenceEqual(marcador.Matches(en[k]).Select(m => m.Value).OrderBy(v => v)))
            .ToList();

        // Assert
        desajustadas.Should().BeEmpty();
    }

    [Fact]
    public void Vista_YScript_SoloUsanClavesQueExisten()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        string vista = Leer("Views", "Correo", "Index.cshtml");
        string script = Leer("wwwroot", "js", "correo.js");

        // Act
        List<string> deLaVista = Regex.Matches(vista, "LC\\[\"(Cor_[A-Za-z0-9_]+)\"\\]").Select(m => m.Groups[1].Value).Distinct().ToList();
        List<string> estaticasDelScript = Regex.Matches(script, "\\bt\\('(Cor_[A-Za-z0-9_]+)'").Select(m => m.Groups[1].Value).Where(c => !c.EndsWith('_')).Distinct().ToList();
        List<string> prefijosDelScript = Regex.Matches(script, "traducir\\('(Cor_[A-Za-z0-9_]+_)'").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert
        deLaVista.Where(c => !es.ContainsKey(c)).Should().BeEmpty();
        estaticasDelScript.Where(c => !es.ContainsKey(c)).Should().BeEmpty();
        prefijosDelScript.Should().OnlyContain(p => es.Keys.Any(k => k.StartsWith(p, StringComparison.Ordinal)), "cada prefijo dinamico tiene textos");
    }

    [Fact]
    public void CodigosDeErrorDeLaApi_TienenTextoDeQuePasoYQueHacer()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        string api = Leer("Controllers", "CorreoApiController.cs");
        string dominio = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Infraestructura", "Correo", "PasarelaPat.cs"));
        string aplicacion = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Aplicacion", "Correo", "ServicioBuzon.cs"))
            + File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Aplicacion", "Correo", "ServicioSesionCorreo.cs"));

        // Act
        List<string> codigos = Regex.Matches(api + aplicacion, "(?:Error\\([0-9]+,|new ErrorCorreoException\\()\\s*\"([a-z_]+)\"").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(dominio, "public const string \\w+ = \"([a-z_]+)\";").Select(m => m.Groups[1].Value))
            .Distinct().ToList();

        // Assert
        codigos.Should().NotBeEmpty();
        codigos.Where(c => !es.ContainsKey("Cor_Err_" + c) || !es.ContainsKey("Cor_Accion_" + c)).Should().BeEmpty();
    }

    [Fact]
    public void Css_SoloUsaTokensDelTema_SinColoresFijos()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "correo.css");

        // Assert
        Regex.IsMatch(css, "#[0-9a-fA-F]{3,8}\\b").Should().BeFalse("los colores salen de los tokens --tema-*");
        Regex.IsMatch(css, "\\b(rgb|rgba|hsl|hsla)\\(").Should().BeFalse();
        css.Should().Contain("var(--tema-texto)").And.Contain("prefers-reduced-motion").And.Contain("forced-colors");
    }

    [Fact]
    public void Script_NoInyectaHtmlNiUsaCdnNiEval_YSiguePatronesDelProyecto()
    {
        // Arrange
        string script = Leer("wwwroot", "js", "correo.js");

        // Assert
        script.Should().StartWith("'use strict';");
        script.Should().NotContain("innerHTML").And.NotContain("insertAdjacentHTML").And.NotContain("eval(").And.NotContain("document.write");
        script.Should().NotMatchRegex("https?://");
        script.Should().NotMatchRegex("\\bvar\\s");
        script.Should().Contain("X-Panel-Rig");
    }

    [Fact]
    public void Vista_UsaIdsUnicosYTextosDeRecursos()
    {
        // Arrange
        string vista = Leer("Views", "Correo", "Index.cshtml");

        // Act
        List<string> ids = Regex.Matches(vista + Leer("Views", "Paneles", "_CorTextos.cshtml"), "\\bid=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        string script = Leer("wwwroot", "js", "correo.js");
        List<string> idsUsados = Regex.Matches(script, "el\\('(cor-[a-z0-9-]+)'\\)").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert
        ids.Should().OnlyHaveUniqueItems();
        idsUsados.Where(i => !ids.Contains(i)).Should().BeEmpty("el script solo toca elementos que existen en la vista");
        vista.Should().NotContain("@Html.Raw").And.NotContain("onclick=");
    }

    [Fact]
    public void Navegacion_IncluyeElEnlaceAlCorreo()
    {
        // Arrange
        string layout = Leer("Views", "Shared", "_LayoutApp.cshtml");

        // Assert
        layout.Should().Contain("controller = \"Correo\"").And.Contain("Cor_Nav");
    }
}
