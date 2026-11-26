using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Tests.Idiomas;

public sealed class IdiomaControllerTests
{
    private readonly Mock<IRepositorioPreferenciasUi> _repositorio = new();

    private IdiomaController Crear(string? usuarioId = null, string? ifNoneMatch = null)
    {
        IdiomaController controlador = new(IdiomasDisponibles.Registro, _repositorio.Object, NullLogger<IdiomaController>.Instance);
        DefaultHttpContext contexto = new();
        if (usuarioId is not null)
        {
            contexto.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, usuarioId) }, "Prueba"));
        }

        if (ifNoneMatch is not null)
        {
            contexto.Request.Headers.IfNoneMatch = ifNoneMatch;
        }

        controlador.ControllerContext = new ControllerContext { HttpContext = contexto };
        controlador.Url = new Mock<IUrlHelper>().Object;
        return controlador;
    }

    private static IdiomaController CrearConUrlLocal(IdiomaController controlador)
    {
        Mock<IUrlHelper> url = new();
        url.Setup(u => u.IsLocalUrl(It.IsAny<string?>())).Returns((string? destino) => destino is not null && destino.StartsWith('/') && !destino.StartsWith("//", StringComparison.Ordinal));
        controlador.Url = url.Object;
        return controlador;
    }

    [Fact]
    public async Task Establecer_IdiomaValido_EscribeLaCookieYRedirigeALaUrlLocal()
    {
        // Arrange
        IdiomaController controlador = CrearConUrlLocal(Crear());

        // Act
        IActionResult resultado = await controlador.Establecer("en", "/Logbook?pagina=2", CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<LocalRedirectResult>().Which.Url.Should().Be("/Logbook?pagina=2");
        controlador.Response.Headers.SetCookie.ToString().Should().Contain(".AspNetCore.Culture=c%3Den%7Cuic%3Den");
    }

    [Fact]
    public async Task Establecer_UrlExterna_RedirigeALaRaiz()
    {
        // Arrange
        IdiomaController controlador = CrearConUrlLocal(Crear());

        // Act
        IActionResult resultado = await controlador.Establecer("en", "https://malo.example/robo", CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<LocalRedirectResult>().Which.Url.Should().Be("/");
    }

    [Fact]
    public async Task Establecer_IdiomaNoRegistrado_UsaEspanol()
    {
        // Arrange
        IdiomaController controlador = CrearConUrlLocal(Crear());

        // Act
        await controlador.Establecer("fr", "/", CancellationToken.None);

        // Assert
        controlador.Response.Headers.SetCookie.ToString().Should().Contain("c%3Des%7Cuic%3Des");
    }

    [Fact]
    public async Task Establecer_ConSesion_GuardaElIdiomaEnElPerfilConservandoElResto()
    {
        // Arrange
        _repositorio.Setup(r => r.ObtenerJsonAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync("{\"tema\":\"oscuro\"}");
        _repositorio.Setup(r => r.GuardarJsonAsync("u1", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        IdiomaController controlador = CrearConUrlLocal(Crear("u1"));

        // Act
        await controlador.Establecer("en", "/", CancellationToken.None);

        // Assert
        _repositorio.Verify(r => r.GuardarJsonAsync("u1", It.Is<string>(j => j.Contains("\"idioma\":\"en\"") && j.Contains("\"tema\":\"oscuro\"")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Establecer_SinSesion_NoTocaElPerfil()
    {
        // Arrange
        IdiomaController controlador = CrearConUrlLocal(Crear());

        // Act
        await controlador.Establecer("en", "/", CancellationToken.None);

        // Assert
        _repositorio.Verify(r => r.GuardarJsonAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Establecer_FallaElPerfil_ElIdiomaSigueFuncionandoPorCookie()
    {
        // Arrange
        _repositorio.Setup(r => r.ObtenerJsonAsync("u1", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("BD caida"));
        IdiomaController controlador = CrearConUrlLocal(Crear("u1"));

        // Act
        IActionResult resultado = await controlador.Establecer("en", "/", CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<LocalRedirectResult>();
        controlador.Response.Headers.SetCookie.ToString().Should().Contain("c%3Den%7Cuic%3Den");
    }

    [Fact]
    public void Establecer_LlevaProteccionAntiforgery()
    {
        // Act
        object[] atributos = typeof(IdiomaController).GetMethod(nameof(IdiomaController.Establecer))!
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.ValidateAntiForgeryTokenAttribute), false);

        // Assert
        atributos.Should().HaveCount(1);
    }

    [Fact]
    public void DiccionarioJson_Espanol_DevuelveSoloClavesJsConEtag()
    {
        // Arrange
        IdiomaController controlador = Crear();

        // Act
        IActionResult resultado = controlador.DiccionarioJson("es");

        // Assert
        ContentResult contenido = resultado.Should().BeOfType<ContentResult>().Subject;
        using JsonDocument json = JsonDocument.Parse(contenido.Content!);
        json.RootElement.GetProperty("cultura").GetString().Should().Be("es");
        JsonElement textos = json.RootElement.GetProperty("textos");
        textos.EnumerateObject().Should().NotBeEmpty();
        textos.EnumerateObject().Should().OnlyContain(p => p.Name.StartsWith("js.", StringComparison.Ordinal));
        textos.GetProperty("js.mapa.sinContactos").GetString().Should().Contain("localizador");
        controlador.Response.Headers.ETag.ToString().Should().StartWith("\"").And.EndWith("\"");
        controlador.Response.Headers.CacheControl.ToString().Should().Be("no-cache");
    }

    [Fact]
    public void DiccionarioJson_Ingles_DevuelveLosTextosEnIngles()
    {
        // Act
        ContentResult contenido = (ContentResult)Crear().DiccionarioJson("en");

        // Assert
        using JsonDocument json = JsonDocument.Parse(contenido.Content!);
        json.RootElement.GetProperty("textos").GetProperty("js.mapa.sinContactos").GetString().Should().Contain("locator").And.Contain("There are no contacts");
    }

    [Fact]
    public void DiccionarioJson_IdiomaRegistradoSinTextos_CaeAlEspanolCompleto()
    {
        // Arrange
        ContentResult es = (ContentResult)Crear().DiccionarioJson("es");
        ContentResult pt = (ContentResult)Crear().DiccionarioJson("pt");

        // Act
        using JsonDocument jsonEs = JsonDocument.Parse(es.Content!);
        using JsonDocument jsonPt = JsonDocument.Parse(pt.Content!);

        // Assert
        jsonPt.RootElement.GetProperty("cultura").GetString().Should().Be("pt");
        jsonPt.RootElement.GetProperty("textos").EnumerateObject().Select(p => p.Value.GetString())
            .Should().Equal(jsonEs.RootElement.GetProperty("textos").EnumerateObject().Select(p => p.Value.GetString()));
    }

    [Fact]
    public void DiccionarioJson_IdiomaInexistente_Devuelve404()
    {
        // Act
        IActionResult resultado = Crear().DiccionarioJson("xx");

        // Assert
        NotFoundObjectResult noEncontrado = resultado.Should().BeOfType<NotFoundObjectResult>().Subject;
        JsonSerializer.Serialize(noEncontrado.Value).Should().Contain("Idioma no disponible");
    }

    [Fact]
    public void DiccionarioJson_ConVersionVigente_Devuelve304SinCuerpo()
    {
        // Arrange
        IdiomaController primera = Crear();
        primera.DiccionarioJson("es");
        string etag = primera.Response.Headers.ETag.ToString();
        IdiomaController segunda = Crear(ifNoneMatch: etag);

        // Act
        IActionResult resultado = segunda.DiccionarioJson("es");

        // Assert
        resultado.Should().BeOfType<StatusCodeResult>().Which.StatusCode.Should().Be(StatusCodes.Status304NotModified);
    }

    [Fact]
    public void DiccionarioScript_AsignaWindowRaI18nYNoPuedeCerrarElScript()
    {
        // Act
        ContentResult contenido = (ContentResult)Crear().DiccionarioScript("es");

        // Assert
        contenido.Content.Should().StartWith("window.RA_I18N=");
        contenido.Content.Should().NotContain("</script>");
        contenido.ContentType.Should().StartWith("text/javascript");
    }

    [Fact]
    public void ScriptI18n_DevuelveLaLibreriaCompartida()
    {
        // Act
        ContentResult contenido = (ContentResult)Crear().ScriptI18n();

        // Assert
        contenido.Content.Should().Contain("RA.i18n").And.Contain("plural");
    }
}
