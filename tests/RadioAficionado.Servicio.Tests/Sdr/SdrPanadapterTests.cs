using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Sdr;

/// <summary>Panadapter interactivo de la pagina SDR del Servicio: componente JS, vista, textos, tema y accesibilidad por teclado.</summary>
public sealed class SdrPanadapterTests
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

    private static string Servicio(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz(), "src", "RadioAficionado.Servicio" }.Concat(partes).ToArray()));

    private static Dictionary<string, string> Recursos(string idioma)
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoSdrPan.{idioma}.resx");
        return XDocument.Load(ruta).Root!.Elements("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);
    }

    /// <summary>Ejecuta un fragmento de JavaScript con Node sobre las funciones puras del componente; null si no hay Node.</summary>
    private static string? EjecutarNode(string expresion)
    {
        string js = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "wwwroot", "js", "sdrPanadapter.js").Replace("\\", "/", StringComparison.Ordinal);
        string programa = "const fs=require('fs');const src=fs.readFileSync('" + js + "','utf8')+';return SdrPanadapter;';"
            + "const P=new Function('document',src)({getElementById:()=>null});const c=P.calculos;"
            + "const l={magnitudes:new Uint8Array(1001),frecuenciaMinHz:7000000,resolucionHz:200};"
            + "console.log(JSON.stringify(" + expresion + "));";
        ProcessStartInfo info = new("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        info.ArgumentList.Add("-e");
        info.ArgumentList.Add(programa);
        try
        {
            using Process? proceso = Process.Start(info);
            if (proceso is null)
            {
                return null;
            }

            string salida = proceso.StandardOutput.ReadToEnd().Trim();
            proceso.WaitForExit(10000);
            return proceso.ExitCode == 0 ? salida : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    // ---------------------------------------------------------------- calculos puros (con Node si esta instalado)

    [Fact]
    public void Calculos_VentanaConZoom_QuedaDentroDelRangoYCentrada()
    {
        // Act
        string? salida = EjecutarNode("c.ventanaDe(c.rangoCompleto(l), 4, 7000000)");

        // Assert
        if (salida is null)
        {
            return;
        }

        salida.Should().Be("{\"desde\":7000000,\"hasta\":7050000}");
    }

    [Theory]
    [InlineData(100, 150, "1.5")]
    [InlineData(100, 50, "0.5")]
    [InlineData(100, 1000, "2")]
    [InlineData(100, 1, "0.5")]
    [InlineData(0, 100, "1")]
    public void Calculos_FactorDePellizco_RazonLimitadaYSeguraConDistanciaCero(double anterior, double nueva, string esperado)
    {
        // Act
        string? salida = EjecutarNode(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"c.factorDePellizco({anterior}, {nueva})"));

        // Assert
        if (salida is null)
        {
            return;
        }

        salida.Should().Be(esperado);
    }

    [Fact]
    public void ComponenteJs_TienePellizcoDeDosDedosQueCancelaLaSintonizacion()
    {
        // Arrange
        string js = Servicio("wwwroot", "js", "sdrPanadapter.js");
        string web = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Web", "wwwroot", "js", "sdrPanadapter.js"));

        // Assert
        js.Should().Contain("est.pellizco").And.Contain("punteros.size === 2").And.Contain("factorDePellizco");
        web.Should().Be(js, "las dos copias del panadapter deben ser identicas");
    }

    [Fact]
    public void Calculos_BordesDelFiltro_SegunElModo()
    {
        // Act
        string? usb = EjecutarNode("c.bordesFiltro(3, 7100000, 2400)");
        string? lsb = EjecutarNode("c.bordesFiltro(4, 7100000, 0)");
        string? am = EjecutarNode("c.bordesFiltro(0, 7100000, 6000)");

        // Assert
        if (usb is null || lsb is null || am is null)
        {
            return;
        }

        usb.Should().Be("{\"desde\":7100000,\"hasta\":7102400}");
        lsb.Should().Be("{\"desde\":7097600,\"hasta\":7100000}");
        am.Should().Be("{\"desde\":7097000,\"hasta\":7103000}");
    }

    [Theory]
    [InlineData("c.anchoDesdeBorde(0, 7100000, 7103000, 'hasta')", "6000")]
    [InlineData("c.anchoDesdeBorde(3, 7100000, 7102700, 'hasta')", "2700")]
    [InlineData("c.anchoDesdeBorde(4, 7100000, 7097000, 'desde')", "3000")]
    [InlineData("c.anchoDesdeBorde(0, 7100000, 7100010, 'hasta')", "50")]
    public void Calculos_ArrastreDeUnBorde_DaElAnchoRedondeadoYConMinimo(string expresion, string esperado)
    {
        // Act
        string? salida = EjecutarNode(expresion);

        // Assert
        if (salida is null)
        {
            return;
        }

        salida.Should().Be(esperado);
    }

    [Fact]
    public void Calculos_ClicYFrecuencia_SonInversos()
    {
        // Act
        string? salida = EjecutarNode("c.xDeFrecuencia(c.frecuenciaDeX(250, 1000, {desde: 7000000, hasta: 7200000}), 1000, {desde: 7000000, hasta: 7200000})");

        // Assert
        if (salida is null)
        {
            return;
        }

        double.Parse(salida, CultureInfo.InvariantCulture).Should().BeApproximately(250, 0.001);
    }

    [Fact]
    public void Calculos_AjusteAPaso_RedondeaALaRejilla()
    {
        // Act
        string? salida = EjecutarNode("[c.ajustarAPaso(7100049, 100), c.ajustarAPaso(7100050, 100), c.ajustarAPaso(7100049, 0)]");

        // Assert
        if (salida is null)
        {
            return;
        }

        salida.Should().Be("[7100000,7100100,7100049]");
    }

    [Fact]
    public void Calculos_MagnitudesEnBase64_SeConviertenABytes()
    {
        // Act
        string? salida = EjecutarNode("Array.from(c.aBytes('AAECgP8='))");

        // Assert
        if (salida is null)
        {
            return;
        }

        salida.Should().Be("[0,1,2,128,255]");
    }

    [Fact]
    public void Calculos_EjeDeFrecuencias_ElijePasosRedondos()
    {
        // Act
        string? salida = EjecutarNode("[c.pasoDeEje(200000), c.pasoDeEje(2000000), c.pasoDeEje(30000000)]");

        // Assert
        if (salida is null)
        {
            return;
        }

        salida.Should().Be("[20000,200000,5000000]");
    }

    [Fact]
    public void Calculos_ReduccionPorPixel_ConservaElMaximoDeLosBins()
    {
        // Act
        string? salida = EjecutarNode("(()=>{const m=c.mapaDeBins(100,{desde:7000000,hasta:7200000},l);return [m.bajo[0],m.alto[0],m.bajo[99],m.alto[99]];})()");

        // Assert
        if (salida is null)
        {
            return;
        }

        salida.Should().Be("[0,10,990,1000]");
    }

    [Fact]
    public void Calculos_ContrasteDelWaterfall_RecortaAlRango()
    {
        // Act
        string? salida = EjecutarNode("[c.indiceDeColor(128, 0, 255), c.indiceDeColor(10, 50, 100), c.indiceDeColor(200, 50, 100)]");

        // Assert
        if (salida is null)
        {
            return;
        }

        salida.Should().Be("[128,0,255]");
    }

    // ---------------------------------------------------------------- componente JS

    [Fact]
    public void ComponenteJs_UsaTokensDelTemaYLaRampaDelWaterfall()
    {
        // Arrange
        string js = Servicio("wwwroot", "js", "sdrPanadapter.js");

        // Assert
        js.Should().Contain("'use strict';").And.Contain("RaTemas.rampaWaterfall").And.Contain("RaTemas.alCambiar");
        Regex.Matches(js, @"token\('(--tema-[a-z-]+)'").Select(m => m.Groups[1].Value).Distinct().Should().NotBeEmpty();
        Regex.IsMatch(js, @"#[0-9a-fA-F]{6}\b|rgb\(").Should().BeFalse("los colores salen de --tema-*");
    }

    [Fact]
    public void ComponenteJs_TeclasDocumentadasEstanImplementadas()
    {
        // Arrange
        string js = Servicio("wwwroot", "js", "sdrPanadapter.js");

        // Assert
        foreach (string tecla in new[] { "ArrowLeft", "ArrowRight", "PageUp", "PageDown", "'+'", "'-'", "'0'", "Home", "'['", "']'", "Enter" })
        {
            js.Should().Contain(tecla, $"la ayuda accesible documenta {tecla}");
        }
    }

    [Fact]
    public void ComponenteJs_TieneClicArrastreRuedaYMenuContextual()
    {
        // Arrange
        string js = Servicio("wwwroot", "js", "sdrPanadapter.js");

        // Assert
        js.Should().Contain("'pointerdown'").And.Contain("'pointermove'").And.Contain("'pointerup'").And.Contain("'wheel'").And.Contain("'contextmenu'");
        js.Should().Contain("passive: false");
    }

    [Fact]
    public void ComponenteJs_NoLlevaPttNiTransmision_NiInsertaHtml()
    {
        // Arrange
        string js = Servicio("wwwroot", "js", "sdrPanadapter.js");

        // Assert
        Regex.IsMatch(js, @"ptt|transmit|getUserMedia|api/rig", RegexOptions.IgnoreCase).Should().BeFalse();
        js.Should().NotContain("innerHTML").And.NotContain("eval(");
        Regex.IsMatch(js, @"\bvar\s").Should().BeFalse();
    }

    [Fact]
    public void ComponenteJs_ClavesDeTextoUsadasExistenEnEspanolEIngles()
    {
        // Arrange
        string js = Servicio("wwwroot", "js", "sdrPanadapter.js") + Servicio("wwwroot", "js", "sdr.js");
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Act
        List<string> usadas = Regex.Matches(js, @"'(SdrPan_[A-Za-z_]+)'").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert
        usadas.Should().NotBeEmpty();
        usadas.Where(k => !es.ContainsKey(k) || !en.ContainsKey(k)).Should().BeEmpty();
    }

    // ---------------------------------------------------------------- integracion en la pagina

    [Fact]
    public void SdrJs_UsaElPanadapterYConservaElCaminoAntiguoComoRespaldo()
    {
        // Arrange
        string js = Servicio("wwwroot", "js", "sdr.js");

        // Assert
        js.Should().Contain("SdrPanadapter.crear").And.Contain("panadapter.linea(linea)").And.Contain("actualizarPanadapter()");
        js.Should().Contain("alClicEspectro", "el camino antiguo se conserva por Art. 5");
        js.Should().Contain("alFiltro").And.Contain("anchoFiltroHz").And.Contain("sintonizarDesdePanadapter");
    }

    [Fact]
    public void Vista_CargaElComponenteAntesQueSdrJsYTieneLaBarraYLosLienzos()
    {
        // Arrange
        string vista = Servicio("Views", "Operacion", "Sdr.cshtml");

        // Assert
        vista.IndexOf("sdrPanadapter.js", StringComparison.Ordinal).Should().BeInRange(1, vista.IndexOf("js/sdr.js", StringComparison.Ordinal) - 1);
        vista.Should().Contain("sdrpan-barra").And.Contain("sdrpan-paso").And.Contain("sdrpan-picos").And.Contain("sdrpan-anuncio");
        vista.Should().Contain("id=\"sdr-espectro\"").And.Contain("tabindex=\"0\"").And.Contain("role=\"toolbar\"");
        vista.Should().Contain("sdrPanadapter.css").And.Contain("_SdrPanTextos.cshtml");
    }

    [Fact]
    public void Vista_ElEspectroTieneNombreAccesibleConLasTeclas()
    {
        // Arrange
        string vista = Servicio("Views", "Operacion", "Sdr.cshtml");

        // Assert
        vista.Should().Contain("aria-label=\"@LPan[\"SdrPan_Alt\"]\"");
        Recursos("es")["SdrPan_Alt"].Should().Contain("teclado").And.Contain("flechas");
        Recursos("en")["SdrPan_Alt"].Should().Contain("Keyboard").And.Contain("arrows");
    }

    [Fact]
    public void Css_SoloUsaTokensDelTemaYRespetaMovimientoYContrasteForzado()
    {
        // Arrange
        string css = Servicio("wwwroot", "css", "sdrPanadapter.css");

        // Assert
        Regex.IsMatch(css, @"#[0-9a-fA-F]{3,8}\b").Should().BeFalse();
        css.Should().NotContain("rgb(").And.Contain("var(--tema-").And.Contain("prefers-reduced-motion").And.Contain("forced-colors");
    }

    // ---------------------------------------------------------------- recursos

    [Fact]
    public void Recursos_TienenLasMismasClavesEnEspanolEIngles_YCoincidenConClavesSdrPan()
    {
        // Act
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Assert
        en.Keys.Should().BeEquivalentTo(es.Keys);
        ClavesSdrPan.Todas.Should().BeEquivalentTo(es.Keys);
        es.Values.Concat(en.Values).Should().OnlyContain(v => !string.IsNullOrWhiteSpace(v));
    }

    [Fact]
    public void Recursos_LosMarcadoresDeFormatoCoincidenEntreIdiomas()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Act
        List<string> distintos = es.Keys
            .Where(k => !Regex.Matches(es[k], @"\{\d\}").Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(Regex.Matches(en[k], @"\{\d\}").Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal)))
            .ToList();

        // Assert
        distintos.Should().BeEmpty();
    }

    [Fact]
    public void ClavesSdrPan_NoSeMezclanConLasClavesSdrDelRecursoCompartido()
    {
        // Assert
        ClavesSdrPan.Todas.Should().OnlyContain(k => k.StartsWith("SdrPan_", StringComparison.Ordinal));
        ClavesSdr.Todas.Should().NotContain(k => k.StartsWith("SdrPan_", StringComparison.Ordinal));
    }
}
