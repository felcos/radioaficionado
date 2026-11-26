using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Emergencias;

/// <summary>i18n (paridad es/en, claves del script y de las vistas, marcadores) y reglas de la pantalla de emergencias: sin colores fijos, sin HTML inyectado, con ids coherentes y objetivos de 44 px.</summary>
public sealed class EmergenciasRecursosTests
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
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoEmergencias.{cultura}.resx");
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
        es.Should().ContainKeys("Emg_Titulo", "Emg_Nav", "Emg_AvisoOficial_Texto");
    }

    [Fact]
    public void ClavesEmergencias_CoincidenConLasClavesDelRecurso()
    {
        // Arrange
        List<string> enRecursos = Recursos("es").Keys.Where(k => k.StartsWith("Emg_", StringComparison.Ordinal)).ToList();

        // Assert
        ClavesEmergencias.Todas.Should().BeEquivalentTo(enRecursos);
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
        string vista = Leer("Views", "Emergencias", "Index.cshtml");
        string script = Leer("wwwroot", "js", "emergencias.js");

        // Act
        List<string> deLaVista = Regex.Matches(vista, "LC\\[\"(Emg_[A-Za-z0-9_]+)\"\\]").Select(m => m.Groups[1].Value).Distinct().ToList();
        List<string> estaticasDelScript = Regex.Matches(script, "\\bt\\('(Emg_[A-Za-z0-9_]+)'").Select(m => m.Groups[1].Value).Where(c => !c.EndsWith('_')).Distinct().ToList();
        List<string> prefijosDelScript = Regex.Matches(script, "(?:traducir|tiene)\\('(Emg_[A-Za-z0-9_]+)'").Select(m => m.Groups[1].Value).Where(c => c.EndsWith('_')).Distinct().ToList();

        // Assert
        deLaVista.Where(c => !es.ContainsKey(c)).Should().BeEmpty();
        estaticasDelScript.Where(c => !es.ContainsKey(c)).Should().BeEmpty();
        prefijosDelScript.Should().OnlyContain(p => es.Keys.Any(k => k.StartsWith(p, StringComparison.Ordinal)));
    }

    [Fact]
    public void ClavesDinamicasDelScript_TienenTextoParaCadaValorPosible()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        string[] estados = ["Borrador", "Pendiente", "Enviando", "Entregado", "Fallido", "Cancelado", "Recibido", "Ok", "EnEspera", "Prioridad", "Otro"];
        string[] canales = ["fichero", "impresion", "voz", "winlink", "aprs"];
        string[] entregas = ["Aceptada", "Confirmada", "Fallo", "Preparada", "EjercicioConfirmado", "Reinicio"];

        // Assert
        estados.Select(e => "Emg_Estado_" + e).Where(k => !es.ContainsKey(k)).Should().BeEmpty();
        canales.Select(c => "Emg_Canal_" + c).Where(k => !es.ContainsKey(k)).Should().BeEmpty();
        canales.Where(c => c is "fichero" or "impresion" or "voz").Select(c => "Emg_Manual_Preparar_" + c).Where(k => !es.ContainsKey(k)).Should().BeEmpty();
        entregas.Select(e => "Emg_Entrega_" + e).Where(k => !es.ContainsKey(k)).Should().BeEmpty();
    }

    [Fact]
    public void CodigosDeErrorYCausasDeLaApi_TienenTexto()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        string api = Leer("Controllers", "EmergenciasApiController.cs") + Leer("Emergencias", "AccesoEmergenciasMiddleware.cs");
        string aplicacion = string.Join('\n', Directory.GetFiles(Path.Combine(Raiz(), "src", "RadioAficionado.Aplicacion", "Emergencias"), "*.cs").Select(File.ReadAllText))
            + string.Join('\n', Directory.GetFiles(Path.Combine(Raiz(), "src", "RadioAficionado.Infraestructura", "Emergencias"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));

        // Act
        List<string> codigosApi = Regex.Matches(api, "(?:Respuesta\\([0-9]+,|Rechazar\\(contexto, StatusCodes\\.\\w+, )\\s*\"([a-z_]+)\"").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(api + aplicacion, "new ErrorEmergenciasException\\(\\s*\"([a-z_]+)\"").Select(m => m.Groups[1].Value))
            .Distinct().ToList();
        List<string> causas = Regex.Matches(Leer("Emergencias", "ConfiguracionEmergenciasServicio.cs") + string.Join('\n', Directory.GetFiles(Path.Combine(Raiz(), "src", "RadioAficionado.Aplicacion", "Emergencias"), "CanalesYModo.cs").Select(File.ReadAllText)),
            "new DisponibilidadCanal\\(false, \"([a-z_]+)\"(?:, \"([a-z_]+)\")?").SelectMany(m => new[] { "C:" + m.Groups[1].Value, m.Groups[2].Success ? "A:" + m.Groups[2].Value : string.Empty }).Where(x => x.Length > 0).Distinct().ToList();

        // Assert
        codigosApi.Should().NotBeEmpty();
        codigosApi.Where(c => !es.ContainsKey("Emg_Err_" + c)).Should().BeEmpty();
        causas.Where(c => c.StartsWith("C:") && !es.ContainsKey("Emg_Causa_" + c[2..])).Should().BeEmpty();
        causas.Where(c => c.StartsWith("A:") && !es.ContainsKey("Emg_Accion_" + c[2..])).Should().BeEmpty();
    }

    [Fact]
    public void Css_SoloUsaTokensDelTema_SinColoresFijos_YCumpleLosRequisitosDeAccesibilidad()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "emergencias.css");

        // Assert
        Regex.IsMatch(css, "#[0-9a-fA-F]{3,8}\\b").Should().BeFalse("los colores salen de los tokens --tema-*");
        Regex.IsMatch(css, "\\b(rgb|rgba|hsl|hsla)\\(").Should().BeFalse();
        css.Should().Contain("var(--tema-texto)").And.Contain("prefers-reduced-motion").And.Contain("forced-colors").And.Contain("prefers-contrast");
        css.Should().Contain("min-height: 44px", "objetivos tactiles de al menos 44 px");
        css.Should().Contain("data-modo-emergencia");
    }

    [Fact]
    public void Script_NoInyectaHtmlNiUsaCdnNiEval_YSiguePatronesDelProyecto()
    {
        // Arrange
        string script = Leer("wwwroot", "js", "emergencias.js");

        // Assert
        script.Should().StartWith("'use strict';");
        script.Should().NotContain("innerHTML").And.NotContain("insertAdjacentHTML").And.NotContain("eval(").And.NotContain("document.write").And.NotContain("outerHTML");
        script.Should().NotMatchRegex("https?://");
        script.Should().NotMatchRegex("\\bvar\\s");
        script.Should().Contain("X-Panel-Rig").And.Contain("wakeLock");
    }

    [Fact]
    public void Vista_UsaIdsUnicosYTextosDeRecursos()
    {
        // Arrange
        string vista = Leer("Views", "Emergencias", "Index.cshtml");

        // Act
        List<string> ids = Regex.Matches(vista + Leer("Views", "Paneles", "_EmgTextos.cshtml"), "\\bid=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        string script = Leer("wwwroot", "js", "emergencias.js");
        List<string> idsUsados = Regex.Matches(script, "el\\('(emg-[a-z0-9-]+)'\\)").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert
        ids.Should().OnlyHaveUniqueItems();
        idsUsados.Where(i => !ids.Contains(i)).Should().BeEmpty("el script solo toca elementos que existen en la vista");
        vista.Should().NotContain("@Html.Raw").And.NotContain("onclick=");
        vista.Should().Contain("Emg_AvisoOficial_Texto", "el aviso de que no sustituye a los procedimientos oficiales es visible siempre");
    }

    [Fact]
    public void Navegacion_IncluyeElEnlaceAEmergencias()
    {
        // Arrange
        string layout = Leer("Views", "Shared", "_LayoutApp.cshtml");

        // Assert
        layout.Should().Contain("controller = \"Emergencias\"").And.Contain("Emg_Nav");
    }

    [Fact]
    public void ModoEmergencia_NoOfreceVariosTemasSueltos_UsaSoloLosDeAltoContraste()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        string vista = Leer("Views", "Emergencias", "Index.cshtml");

        // Assert
        vista.Should().Contain("contraste-oscuro").And.Contain("contraste-claro");
        es.Should().ContainKeys("Emg_Tema_ContrasteOscuro", "Emg_Tema_ContrasteClaro");
    }
}
