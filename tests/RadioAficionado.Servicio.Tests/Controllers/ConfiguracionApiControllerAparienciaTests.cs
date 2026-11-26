using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Tests de las preferencias de apariencia (tema, tamano de texto, densidad, movimiento) del endpoint
/// de preferencias de la app de casa (Fase 2 del PRP de temas).
/// </summary>
public sealed class ConfiguracionApiControllerAparienciaTests
{
    private readonly Mock<IServicioConfiguracion> _mockConfiguracion = new();
    private readonly Mock<IServicioBackup> _mockBackup = new();
    private readonly ConfiguracionCompleta _configuracion = new();
    private readonly ConfiguracionApiController _controlador;

    public ConfiguracionApiControllerAparienciaTests()
    {
        _mockConfiguracion
            .Setup(c => c.CargarAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(_configuracion);
        _controlador = new ConfiguracionApiController(
            _mockConfiguracion.Object,
            _mockBackup.Object,
            NullLogger<ConfiguracionApiController>.Instance);
    }

    private static PreferenciasDto Dto(string? tema = null, int? tamano = null, string? densidad = null, string? movimiento = null)
    {
        return new PreferenciasDto(null, null, null, tema, tamano, densidad, movimiento);
    }

    [Fact]
    public async Task ObtenerPreferencias_ConfiguracionPorDefecto_DevuelveAzulClaroSinElegir()
    {
        // Act
        IActionResult resultado = await _controlador.ObtenerPreferencias(CancellationToken.None);

        // Assert
        OkObjectResult ok = resultado.Should().BeOfType<OkObjectResult>().Subject;
        JsonElement datos = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })).RootElement;
        datos.GetProperty("tema").GetString().Should().Be("azul-claro");
        datos.GetProperty("temaElegido").GetBoolean().Should().BeFalse();
        datos.GetProperty("tamanoTexto").GetInt32().Should().Be(100);
        datos.GetProperty("densidad").GetString().Should().Be("comoda");
        datos.GetProperty("movimiento").GetString().Should().Be("sistema");
    }

    [Theory]
    [InlineData("oscuro")]
    [InlineData("contraste-claro")]
    [InlineData("daltonismo-oscuro")]
    [InlineData("automatico")]
    public async Task GuardarPreferencias_TemaValido_LoGuardaComoElegido(string tema)
    {
        // Act
        IActionResult resultado = await _controlador.GuardarPreferencias(Dto(tema: tema), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        _configuracion.General.Tema.Should().Be(tema);
        _configuracion.General.TemaElegidoPorUsuario.Should().BeTrue();
    }

    [Fact]
    public async Task GuardarPreferencias_TemaVacio_VuelveASinElegirYAzulClaro()
    {
        // Arrange
        _configuracion.General.Tema = "oscuro";
        _configuracion.General.TemaElegidoPorUsuario = true;

        // Act
        await _controlador.GuardarPreferencias(Dto(tema: string.Empty), CancellationToken.None);

        // Assert
        _configuracion.General.Tema.Should().Be("azul-claro");
        _configuracion.General.TemaElegidoPorUsuario.Should().BeFalse();
    }

    [Fact]
    public async Task GuardarPreferencias_TemaMayusculas_SeNormalizaAMinusculas()
    {
        // Act
        await _controlador.GuardarPreferencias(Dto(tema: "Suave-Oscuro"), CancellationToken.None);

        // Assert
        _configuracion.General.Tema.Should().Be("suave-oscuro");
    }

    [Theory]
    [InlineData("rosa-fucsia", null, null, null, "tema")]
    [InlineData(null, 99, null, null, "tamanoTexto")]
    [InlineData(null, 201, null, null, "tamanoTexto")]
    [InlineData(null, null, "enorme", null, "densidad")]
    [InlineData(null, null, null, "siempre", "movimiento")]
    public async Task GuardarPreferencias_ValorInvalido_DevuelveBadRequestConCampoYNoGuarda(
        string? tema, int? tamano, string? densidad, string? movimiento, string campoEsperado)
    {
        // Act
        IActionResult resultado = await _controlador.GuardarPreferencias(Dto(tema, tamano, densidad, movimiento), CancellationToken.None);

        // Assert
        BadRequestObjectResult mala = resultado.Should().BeOfType<BadRequestObjectResult>().Subject;
        mala.Value!.ToString().Should().Contain(campoEsperado + ":");
        _mockConfiguracion.Verify(c => c.GuardarAsync(It.IsAny<ConfiguracionCompleta>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GuardarPreferencias_TamanoDensidadYMovimientoValidos_SeGuardan()
    {
        // Act
        IActionResult resultado = await _controlador.GuardarPreferencias(Dto(tamano: 150, densidad: "compacta", movimiento: "reducir"), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        _configuracion.General.TamanoTexto.Should().Be(150);
        _configuracion.General.Densidad.Should().Be("compacta");
        _configuracion.General.ReducirMovimiento.Should().Be("reducir");
    }

    [Fact]
    public async Task GuardarPreferencias_SinCamposDeApariencia_NoTocaLaApariencia()
    {
        // Arrange
        _configuracion.General.Tema = "oscuro";
        _configuracion.General.TemaElegidoPorUsuario = true;

        // Act
        await _controlador.GuardarPreferencias(new PreferenciasDto("yyyy-MM-dd", null, null), CancellationToken.None);

        // Assert
        _configuracion.General.Tema.Should().Be("oscuro");
        _configuracion.General.TemaElegidoPorUsuario.Should().BeTrue();
        _configuracion.General.FormatoFecha.Should().Be("yyyy-MM-dd");
    }
}
