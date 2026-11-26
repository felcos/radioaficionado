using System.Security.Claims;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Web.Api;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Tests.Api;

/// <summary>
/// Tests del endpoint de preferencias de apariencia de la Web (contrato: 400, 401, 413, 500).
/// </summary>
public sealed class PreferenciasUiApiControllerTests
{
    private readonly Mock<IRepositorioPreferenciasUi> _mockRepositorio = new();

    private PreferenciasUiApiController Crear(string? usuarioId, string? cuerpo = null, long? contentLength = null)
    {
        PreferenciasUiApiController controlador = new(_mockRepositorio.Object, NullLogger<PreferenciasUiApiController>.Instance);
        DefaultHttpContext contexto = new();
        if (usuarioId is not null)
        {
            contexto.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, usuarioId) }, "Prueba"));
        }

        if (cuerpo is not null)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(cuerpo);
            contexto.Request.Body = new MemoryStream(bytes);
            contexto.Request.ContentLength = contentLength ?? bytes.Length;
        }

        controlador.ControllerContext = new ControllerContext { HttpContext = contexto };
        return controlador;
    }

    [Fact]
    public async Task Obtener_SinAutenticar_Devuelve401()
    {
        // Arrange
        PreferenciasUiApiController controlador = Crear(null);

        // Act
        IActionResult resultado = await controlador.Obtener(CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<UnauthorizedObjectResult>();
    }

    [Fact]
    public async Task Obtener_SinPreferenciasGuardadas_DevuelveObjetoVacio()
    {
        // Arrange
        _mockRepositorio.Setup(r => r.ObtenerJsonAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync((string?)null);
        PreferenciasUiApiController controlador = Crear("u1");

        // Act
        IActionResult resultado = await controlador.Obtener(CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<ContentResult>().Which.Content.Should().Be("{}");
    }

    [Fact]
    public async Task Guardar_SinAutenticar_Devuelve401()
    {
        // Arrange
        PreferenciasUiApiController controlador = Crear(null, "{\"tema\":\"oscuro\"}");

        // Act
        IActionResult resultado = await controlador.Guardar(CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<UnauthorizedObjectResult>();
        _mockRepositorio.Verify(r => r.GuardarJsonAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Guardar_TemaValido_FusionaConClavesAjenasYEscribeLaCookie()
    {
        // Arrange
        _mockRepositorio.Setup(r => r.ObtenerJsonAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync("{\"idioma\":\"en\"}");
        _mockRepositorio.Setup(r => r.GuardarJsonAsync("u1", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        PreferenciasUiApiController controlador = Crear("u1", "{\"tema\":\"contraste-oscuro\",\"tamanoTexto\":140}");

        // Act
        IActionResult resultado = await controlador.Guardar(CancellationToken.None);

        // Assert
        string json = resultado.Should().BeOfType<ContentResult>().Subject.Content!;
        json.Should().Contain("\"idioma\":\"en\"").And.Contain("\"tema\":\"contraste-oscuro\"").And.Contain("\"tamanoTexto\":140");
        _mockRepositorio.Verify(r => r.GuardarJsonAsync("u1", json, It.IsAny<CancellationToken>()), Times.Once);
        controlador.Response.Headers.SetCookie.ToString().Should().Contain("ra_tema=contraste-oscuro");
    }

    [Theory]
    [InlineData("{\"tema\":\"rosa\"}", "tema")]
    [InlineData("{\"tamanoTexto\":50}", "tamanoTexto")]
    [InlineData("{\"densidad\":\"x\"}", "densidad")]
    [InlineData("{\"idioma\":\"en\"}", "idioma")]
    public async Task Guardar_ValorInvalido_Devuelve400ConCampoYNoGuarda(string cuerpo, string campo)
    {
        // Arrange
        PreferenciasUiApiController controlador = Crear("u1", cuerpo);

        // Act
        IActionResult resultado = await controlador.Guardar(CancellationToken.None);

        // Assert
        BadRequestObjectResult mala = resultado.Should().BeOfType<BadRequestObjectResult>().Subject;
        System.Text.Json.JsonSerializer.Serialize(mala.Value).Should().Contain(campo);
        _mockRepositorio.Verify(r => r.GuardarJsonAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Guardar_CuerpoMayorDe4Kb_Devuelve413()
    {
        // Arrange
        string grande = "{\"tema\":\"" + new string('a', 5000) + "\"}";
        PreferenciasUiApiController controlador = Crear("u1", grande);

        // Act
        IActionResult resultado = await controlador.Guardar(CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status413PayloadTooLarge);
    }

    [Fact]
    public async Task Guardar_ContentLengthMayorDe4Kb_Devuelve413SinLeerElCuerpo()
    {
        // Arrange
        PreferenciasUiApiController controlador = Crear("u1", "{\"tema\":\"oscuro\"}", contentLength: 10_000);

        // Act
        IActionResult resultado = await controlador.Guardar(CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status413PayloadTooLarge);
    }

    [Fact]
    public async Task Guardar_ColumnaInexistente_Devuelve500GenericoSinRomper()
    {
        // Arrange
        _mockRepositorio.Setup(r => r.ObtenerJsonAsync("u1", It.IsAny<CancellationToken>())).ReturnsAsync((string?)null);
        _mockRepositorio.Setup(r => r.GuardarJsonAsync("u1", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        PreferenciasUiApiController controlador = Crear("u1", "{\"tema\":\"oscuro\"}");

        // Act
        IActionResult resultado = await controlador.Guardar(CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [Fact]
    public async Task Guardar_ErrorDelRepositorio_Devuelve500SinDetalle()
    {
        // Arrange
        _mockRepositorio.Setup(r => r.ObtenerJsonAsync("u1", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("detalle interno"));
        PreferenciasUiApiController controlador = Crear("u1", "{\"tema\":\"oscuro\"}");

        // Act
        IActionResult resultado = await controlador.Guardar(CancellationToken.None);

        // Assert
        ObjectResult error = resultado.Should().BeOfType<ObjectResult>().Subject;
        error.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        System.Text.Json.JsonSerializer.Serialize(error.Value).Should().NotContain("detalle interno");
    }
}
