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
/// Tests de caracterizacion (Fase 0 del PRP de temas): fijan el comportamiento ACTUAL de los
/// endpoints de preferencias antes de ampliarlos con la apariencia (Art. 5 y 7).
/// </summary>
public sealed class ConfiguracionApiControllerCaracterizacionTests
{
    private readonly Mock<IServicioConfiguracion> _mockConfiguracion = new();
    private readonly Mock<IServicioBackup> _mockBackup = new();
    private readonly ConfiguracionCompleta _configuracion = new();
    private readonly ConfiguracionApiController _controlador;

    public ConfiguracionApiControllerCaracterizacionTests()
    {
        _mockConfiguracion
            .Setup(c => c.CargarAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(_configuracion);
        _controlador = new ConfiguracionApiController(
            _mockConfiguracion.Object,
            _mockBackup.Object,
            NullLogger<ConfiguracionApiController>.Instance);
    }

    private static JsonElement Serializar(object valor)
    {
        string json = JsonSerializer.Serialize(valor, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return JsonDocument.Parse(json).RootElement;
    }

    [Fact]
    public async Task ObtenerPreferencias_ConfiguracionPorDefecto_DevuelveLosCuatroCamposActuales()
    {
        // Act
        IActionResult resultado = await _controlador.ObtenerPreferencias(CancellationToken.None);

        // Assert
        OkObjectResult ok = resultado.Should().BeOfType<OkObjectResult>().Subject;
        JsonElement datos = Serializar(ok.Value!);
        datos.GetProperty("formatoFecha").GetString().Should().Be("dd/MM/yyyy");
        datos.GetProperty("backupAutomatico").GetBoolean().Should().BeTrue();
        datos.GetProperty("maxBackups").GetInt32().Should().Be(10);
        datos.TryGetProperty("notasEstacion", out _).Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerPreferencias_Siempre_ConservaLosCamposAntiguos()
    {
        // Act
        IActionResult resultado = await _controlador.ObtenerPreferencias(CancellationToken.None);

        // Assert: los campos antiguos siguen presentes (los nuevos solo se anaden, nunca sustituyen)
        OkObjectResult ok = resultado.Should().BeOfType<OkObjectResult>().Subject;
        JsonElement datos = Serializar(ok.Value!);
        datos.TryGetProperty("formatoFecha", out _).Should().BeTrue();
        datos.TryGetProperty("maxBackups", out _).Should().BeTrue();
    }

    [Fact]
    public async Task GuardarPreferencias_CuerpoNulo_DevuelveBadRequest()
    {
        // Act
        IActionResult resultado = await _controlador.GuardarPreferencias(null!, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Theory]
    [InlineData("dd/MM/yyyy")]
    [InlineData("MM/dd/yyyy")]
    [InlineData("yyyy-MM-dd")]
    public async Task GuardarPreferencias_FormatoFechaValido_LoGuardaYDevuelveOk(string formato)
    {
        // Arrange
        PreferenciasDto dto = new(formato, null, null);

        // Act
        IActionResult resultado = await _controlador.GuardarPreferencias(dto, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        _configuracion.General.FormatoFecha.Should().Be(formato);
        _mockConfiguracion.Verify(c => c.GuardarAsync(_configuracion, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GuardarPreferencias_FormatoFechaInvalido_DevuelveBadRequestYNoGuarda()
    {
        // Arrange
        PreferenciasDto dto = new("31-12-2026", null, null);

        // Act
        IActionResult resultado = await _controlador.GuardarPreferencias(dto, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
        _mockConfiguracion.Verify(c => c.GuardarAsync(It.IsAny<ConfiguracionCompleta>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GuardarPreferencias_NotasYBackup_SeGuardanRecortandoLasNotas()
    {
        // Arrange
        PreferenciasDto dto = new(null, "  Antena dipolo  ", false);

        // Act
        await _controlador.GuardarPreferencias(dto, CancellationToken.None);

        // Assert
        _configuracion.Estacion.NotasEstacion.Should().Be("Antena dipolo");
        _configuracion.General.BackupAutomatico.Should().BeFalse();
    }

    [Fact]
    public async Task GuardarPreferencias_SoloCamposNulos_NoCambiaNada()
    {
        // Arrange
        PreferenciasDto dto = new(null, null, null);

        // Act
        IActionResult resultado = await _controlador.GuardarPreferencias(dto, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        _configuracion.General.FormatoFecha.Should().Be("dd/MM/yyyy");
        _configuracion.General.BackupAutomatico.Should().BeTrue();
    }

    [Fact]
    public async Task CrearBackup_Exitoso_LimpiaLasCopiasAntiguasSegunElMaximoConfigurado()
    {
        // Arrange
        _configuracion.General.MaxBackups = 7;
        _mockBackup.Setup(b => b.CrearBackupAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoBackup(true, "x.zip", "ok"));
        _mockBackup.Setup(b => b.LimpiarBackupsAntiguosAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(2);

        // Act
        IActionResult resultado = await _controlador.CrearBackup(CancellationToken.None);

        // Assert
        _mockBackup.Verify(b => b.LimpiarBackupsAntiguosAsync(7, It.IsAny<CancellationToken>()), Times.Once);
        resultado.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task CrearBackup_Fallido_NoLimpiaNada()
    {
        // Arrange
        _mockBackup.Setup(b => b.CrearBackupAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoBackup(false, string.Empty, "sin espacio"));

        // Act
        await _controlador.CrearBackup(CancellationToken.None);

        // Assert
        _mockBackup.Verify(b => b.LimpiarBackupsAntiguosAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void IServicioBackup_SoloOfreceCrearLimpiarYListar_SinRestaurar()
    {
        // Act: carencia conocida (spec configuracion-copias): no hay operacion de restauracion.
        string[] metodos = typeof(IServicioBackup).GetMethods().Select(m => m.Name).OrderBy(n => n).ToArray();

        // Assert
        metodos.Should().Equal("CrearBackupAsync", "LimpiarBackupsAntiguosAsync", "ObtenerBackupsDisponibles");
    }
}
