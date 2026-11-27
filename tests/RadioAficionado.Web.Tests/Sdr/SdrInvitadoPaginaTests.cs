using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Tests.Idiomas;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Tests.Sdr;

/// <summary>Pagina de invitado del SDR: controlador, vista, script, recursos y la garantia de que solo escucha.</summary>
public sealed class SdrInvitadoPaginaTests
{
    private static string Web(params string[] partes) => File.ReadAllText(RutasRepositorio.De(new[] { "src", "RadioAficionado.Web" }.Concat(partes).ToArray()));

    private static Dictionary<string, string> Recursos(string idioma)
    {
        string ruta = RutasRepositorio.De("src", "RadioAficionado.Web", "Resources", $"RecursoSdrWeb.{idioma}.resx");
        return XDocument.Load(ruta).Root!.Elements("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);
    }

    private static SdrController CrearControlador()
    {
        SdrController controlador = new();
        controlador.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        return controlador;
    }

    // ---------------------------------------------------------------- controlador

    [Fact]
    public void Invitado_ConPropietarioValido_DevuelveLaVistaConElPropietario()
    {
        // Arrange
        SdrController controlador = CrearControlador();

        // Act
        IActionResult resultado = controlador.Invitado("a1b2-C3_d4", false);

        // Assert
        resultado.Should().BeOfType<ViewResult>().Which.Model.Should().BeOfType<InvitadoSdrViewModel>().Which.PropietarioId.Should().Be("a1b2-C3_d4");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("abc def")]
    [InlineData("a/b")]
    public void Invitado_ConPropietarioNoValido_NoLoPasaALaVista(string? propietario)
    {
        // Arrange
        SdrController controlador = CrearControlador();

        // Act
        IActionResult resultado = controlador.Invitado(propietario);

        // Assert
        resultado.Should().BeOfType<ViewResult>().Which.Model.Should().BeOfType<InvitadoSdrViewModel>().Which.PropietarioId.Should().BeNull();
    }

    [Fact]
    public void Invitado_ConPropietarioDemasiadoLargo_NoLoPasaALaVista()
    {
        // Arrange
        SdrController controlador = CrearControlador();

        // Act
        IActionResult resultado = controlador.Invitado(new string('a', 65));

        // Assert
        resultado.Should().BeOfType<ViewResult>().Which.Model.Should().BeOfType<InvitadoSdrViewModel>().Which.PropietarioId.Should().BeNull();
    }

    [Fact]
    public void Invitado_Siempre_NoGuardaEnCacheNiEnviaReferer()
    {
        // Arrange
        SdrController controlador = CrearControlador();

        // Act
        controlador.Invitado("dueno");

        // Assert
        controlador.Response.Headers.CacheControl.ToString().Should().Contain("no-store");
        controlador.Response.Headers["Referrer-Policy"].ToString().Should().Be("no-referrer");
    }

    [Fact]
    public void Invitado_BajaTasaSolicitada_LlegaAlModelo()
    {
        // Arrange
        SdrController controlador = CrearControlador();

        // Act
        IActionResult resultado = controlador.Invitado("dueno", true);

        // Assert
        resultado.Should().BeOfType<ViewResult>().Which.Model.Should().BeOfType<InvitadoSdrViewModel>().Which.BajaTasa.Should().BeTrue();
    }

    [Fact]
    public void SdrController_ExigeSesion()
    {
        // Act
        bool exige = typeof(SdrController).GetCustomAttribute<AuthorizeAttribute>() is not null;

        // Assert
        exige.Should().BeTrue("el hub del relay tambien exige sesion de Identity");
    }

    // ---------------------------------------------------------------- solo escucha

    [Fact]
    public void HubRelaySdr_SoloExponeUnirseEnviarComandoYSalir()
    {
        // Act
        List<string> publicos = typeof(HubRelaySdr)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName && m.Name != nameof(Microsoft.AspNetCore.SignalR.Hub.OnConnectedAsync) && m.Name != nameof(Microsoft.AspNetCore.SignalR.Hub.OnDisconnectedAsync))
            .Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        // Assert
        publicos.Should().Equal("EnviarComando", "Salir", "Unirse");
    }

    [Fact]
    public void ClienteHubRelaySdr_NoTieneNingunMetodoDeTransmision()
    {
        // Act
        IEnumerable<string> metodos = typeof(IClienteHubRelaySdr).GetMethods().Select(m => m.Name);

        // Assert
        metodos.Should().NotContain(n => n.Contains("Ptt", StringComparison.OrdinalIgnoreCase) || n.Contains("Transmi", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ScriptDeInvitado_SoloProgramaComandosPermitidosParaInvitados()
    {
        // Arrange
        string js = Web("wwwroot", "js", "sdrInvitado.js");

        // Act
        List<string> usados = Regex.Matches(js, @"programar\('([a-z_]+)'").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert
        usados.Should().NotBeEmpty();
        usados.Should().OnlyContain(c => PoliticaComparticionSdr.ComandosPermitidos.Contains(c));
    }

    [Fact]
    public void ScriptsDeInvitado_NoLlevanPttNiTransmision()
    {
        // Arrange
        string[] ficheros = { "sdrInvitado.js", "sdrPanadapter.js" };

        // Act
        List<string> culpables = ficheros
            .Where(f => Regex.IsMatch(Web("wwwroot", "js", f), @"ptt|cambiarPtt|transmit|getUserMedia|latidoPtt", RegexOptions.IgnoreCase))
            .ToList();

        // Assert
        culpables.Should().BeEmpty("la pagina de invitado nunca transmite ni abre el microfono");
    }

    [Fact]
    public void ScriptDeInvitado_SoloInvocaMetodosDelHubDeEscucha()
    {
        // Arrange
        string js = Web("wwwroot", "js", "sdrInvitado.js");

        // Act
        List<string> invocados = Regex.Matches(js, @"invoke\('([A-Za-z]+)'").Select(m => m.Groups[1].Value).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();

        // Assert
        invocados.Should().Equal("EnviarComando", "Salir", "Unirse");
    }

    // ---------------------------------------------------------------- seguridad del script y de la vista

    [Fact]
    public void ScriptDeInvitado_NoInsertaHtmlNiUsaEvalNiVar()
    {
        // Arrange
        string js = Web("wwwroot", "js", "sdrInvitado.js") + Web("wwwroot", "js", "sdrPanadapter.js");

        // Assert
        js.Should().NotContain("innerHTML").And.NotContain("insertAdjacentHTML").And.NotContain("eval(").And.NotContain("document.write");
        Regex.IsMatch(js, @"\bvar\s").Should().BeFalse("el estilo del proyecto es const/let");
        js.Should().Contain("'use strict';");
    }

    [Fact]
    public void ScriptDeInvitado_GuardaElTokenSoloEnSessionStorageYLoQuitaDeLaUrl()
    {
        // Arrange
        string js = Web("wwwroot", "js", "sdrInvitado.js");

        // Assert
        js.Should().Contain("sessionStorage").And.Contain("history.replaceState");
        js.Should().NotContain("localStorage");
        js.Should().NotContain("console.");
    }

    [Fact]
    public void ScriptDeInvitado_LimitaElRitmoDeComandosPorDebajoDelDelHub()
    {
        // Arrange
        string js = Web("wwwroot", "js", "sdrInvitado.js");
        Match intervalo = Regex.Match(js, @"INTERVALO_COMANDOS_MS = (\d+)");

        // Act
        double porSegundo = 1000.0 / int.Parse(intervalo.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

        // Assert
        intervalo.Success.Should().BeTrue();
        porSegundo.Should().BeLessThan(HubRelaySdr.ComandosPorSegundo);
    }

    [Fact]
    public void Vista_NoLlevaScriptEnLineaSinNonce()
    {
        // Arrange
        string vista = Web("Views", "Sdr", "Invitado.cshtml");

        // Act
        List<string> etiquetas = Regex.Matches(vista, @"<script\b[^>]*>").Select(m => m.Value).ToList();

        // Assert
        etiquetas.Should().NotBeEmpty();
        etiquetas.Should().OnlyContain(e => e.Contains("src=", StringComparison.Ordinal) || e.Contains("type=\"application/json\"", StringComparison.Ordinal) || e.Contains("nonce=", StringComparison.Ordinal),
            "un script en linea ejecutable sin nonce lo bloquea la CSP");
    }

    [Fact]
    public void Vista_NoEscribeElTokenEnElHtml()
    {
        // Arrange
        string vista = Web("Views", "Sdr", "Invitado.cshtml");

        // Assert
        vista.Should().NotContain("Model.Token").And.NotContain("Request.Query[\"token\"]");
        vista.Should().Contain("name=\"referrer\" content=\"no-referrer\"");
    }

    [Fact]
    public void Vista_UsaLaMarcaEterYLosCincoEstadosDeLaPagina()
    {
        // Arrange
        string vista = Web("Views", "Sdr", "Invitado.cshtml");

        // Assert
        vista.Should().Contain("ra-pagina-cabecera").And.Contain("ra-pagina-titulo").And.Contain("ra-estado");
        vista.Should().Contain("sdrinv-estado").And.Contain("sdrinv-bloque").And.Contain("sdrinv-espera").And.Contain("sdrinv-union");
        vista.Should().Contain("aria-live=\"polite\"");
    }

    [Fact]
    public void Vista_CargaLosScriptsLocalesSinCdn()
    {
        // Arrange
        string vista = Web("Views", "Sdr", "Invitado.cshtml");

        // Assert
        vista.Should().Contain("~/lib/signalr/signalr.min.js").And.Contain("~/js/sdrPanadapter.js").And.Contain("~/js/sdrInvitado.js");
        vista.Should().NotContain("http://").And.NotContain("https://");
        File.Exists(RutasRepositorio.De("src", "RadioAficionado.Web", "wwwroot", "lib", "signalr", "signalr.min.js")).Should().BeTrue();
    }

    [Fact]
    public void Css_SoloUsaTokensDelTema()
    {
        // Arrange
        string css = Web("wwwroot", "css", "sdrInvitado.css");

        // Assert
        Regex.IsMatch(css, @"#[0-9a-fA-F]{3,8}\b").Should().BeFalse("los colores salen de --tema-*");
        css.Should().NotContain("rgb(").And.NotContain("hsl(");
        css.Should().Contain("prefers-reduced-motion").And.Contain("forced-colors");
    }

    // ---------------------------------------------------------------- recursos i18n

    [Fact]
    public void Recursos_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Act
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Assert
        en.Keys.Should().BeEquivalentTo(es.Keys);
        es.Values.Should().OnlyContain(v => !string.IsNullOrWhiteSpace(v));
        en.Values.Should().OnlyContain(v => !string.IsNullOrWhiteSpace(v));
    }

    [Fact]
    public void ClavesSdrWeb_CoincidenConLasDelRecurso()
    {
        // Act
        Dictionary<string, string> es = Recursos("es");

        // Assert
        ClavesSdrWeb.Todas.Should().BeEquivalentTo(es.Keys);
    }

    [Fact]
    public void Textos_UsadosPorScriptsYVista_Existen()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        string codigo = Web("wwwroot", "js", "sdrInvitado.js") + Web("wwwroot", "js", "sdrPanadapter.js") + Web("Views", "Sdr", "Invitado.cshtml");

        // Act
        List<string> usadas = Regex.Matches(codigo, @"['""\[]((?:SdrWeb|SdrPan)_[A-Za-z_]+)").Select(m => m.Groups[1].Value).Distinct().ToList();
        List<string> faltantes = usadas.Where(k => !claves.Contains(k)).ToList();

        // Assert
        usadas.Should().NotBeEmpty();
        faltantes.Should().BeEmpty("una clave sin texto mostraria la clave tecnica");
    }

    [Fact]
    public void Mensajes_DeEstadoDelScript_TienenTituloYTextoPorCadaPrefijo()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();
        string js = Web("wwwroot", "js", "sdrInvitado.js");

        // Act
        List<string> prefijos = Regex.Matches(js, @"(?:bloque|sesionTerminada)\('([A-Za-z]+)'").Select(m => m.Groups[1].Value).Distinct().ToList();
        List<string> faltantes = prefijos.SelectMany(p => new[] { $"SdrWeb_{p}_Titulo", $"SdrWeb_{p}_Texto" }).Where(k => !claves.Contains(k)).ToList();

        // Assert
        prefijos.Should().Contain(new[] { "Vacio", "Error", "Expirada", "Revocada", "NoDisponible", "Invalida" });
        faltantes.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- copia del componente

    [Fact]
    public void Panadapter_LaCopiaDeLaWebEsIdenticaALaDelServicio()
    {
        // Arrange
        string servicio = File.ReadAllText(RutasRepositorio.De("src", "RadioAficionado.Servicio", "wwwroot", "js", "sdrPanadapter.js")).Replace("\r\n", "\n", StringComparison.Ordinal);
        string web = Web("wwwroot", "js", "sdrPanadapter.js").Replace("\r\n", "\n", StringComparison.Ordinal);

        // Assert
        web.Should().Be(servicio, "es el mismo componente; si se cambia uno, se copia al otro");
    }
}
