using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Tests de la API local de sincronización del estado de confirmaciones con la Web (Fase 7): validación de ajustes y exigencia de cabecera.
/// </summary>
public sealed class SincronizacionWebConfirmacionesApiControllerTests
{
    private readonly Mock<IServicioConfiguracion> _configuracion = new();
    private readonly Mock<ISincronizadorConfirmaciones> _sincronizador = new();
    private readonly Mock<IPuertaConfirmacionesWeb> _puerta = new();
    private readonly ConfiguracionCompleta _actual = new();
    private readonly EstadoSincronizacionConfirmaciones _estado = new();

    public SincronizacionWebConfirmacionesApiControllerTests()
    {
        _configuracion.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_actual);
        _puerta.Setup(p => p.EstaConfiguradaAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);
    }

    private SincronizacionWebConfirmacionesApiController Crear()
        => new(_configuracion.Object, _sincronizador.Object, _estado, _puerta.Object);

    [Fact]
    public async Task GuardarAjustes_ConHttpsValido_LosGuarda()
    {
        // Act
        IActionResult resultado = await Crear().GuardarAjustes(new AjustesSincronizacionWebDto(true, "https://ham.felcos.es", 30), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        _configuracion.Verify(c => c.GuardarAsync(It.Is<ConfiguracionCompleta>(x => x.Confirmaciones.SincronizacionWeb.Activada && x.Confirmaciones.SincronizacionWeb.UrlServidor == "https://ham.felcos.es"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GuardarAjustes_ActivandoConHttpNoLocal_Devuelve400YNoGuarda()
    {
        // Act
        IActionResult resultado = await Crear().GuardarAjustes(new AjustesSincronizacionWebDto(true, "http://ham.felcos.es", 30), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
        _configuracion.Verify(c => c.GuardarAsync(It.IsAny<ConfiguracionCompleta>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GuardarAjustes_ConIntervaloMenorDeCincoMinutos_Devuelve400()
    {
        // Act
        IActionResult resultado = await Crear().GuardarAjustes(new AjustesSincronizacionWebDto(false, string.Empty, 1), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task GuardarAjustes_ConCuerpoNulo_Devuelve400()
    {
        // Act
        IActionResult resultado = await Crear().GuardarAjustes(null, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task GuardarAjustes_DesactivandoSinDireccion_LoPermite()
    {
        // Act
        IActionResult resultado = await Crear().GuardarAjustes(new AjustesSincronizacionWebDto(false, null, 30), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Sincronizar_PasaElIndicadorForzarAlSincronizador()
    {
        // Arrange
        _sincronizador.Setup(s => s.SincronizarAsync(true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoSincronizacionConfirmaciones(false, 3, 3, 0, "ok"));

        // Act
        IActionResult resultado = await Crear().Sincronizar(true, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        _sincronizador.Verify(s => s.SincronizarAsync(true, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ObtenerEstado_PorDefecto_ApareceDesactivadaYNoExponeNingunSecreto()
    {
        // Act
        OkObjectResult resultado = (OkObjectResult)await Crear().ObtenerEstado(CancellationToken.None);

        // Assert
        string texto = System.Text.Json.JsonSerializer.Serialize(resultado.Value);
        texto.Should().Contain("\"activada\":false").And.NotContain("password").And.NotContain("apikey");
    }

    [Theory]
    [InlineData(nameof(SincronizacionWebConfirmacionesApiController.GuardarAjustes))]
    [InlineData(nameof(SincronizacionWebConfirmacionesApiController.Sincronizar))]
    public void Acciones_QueCambianEstado_ExigenLaCabeceraDelPanel(string accion)
    {
        // Act
        object[] atributos = typeof(SincronizacionWebConfirmacionesApiController).GetMethod(accion)!.GetCustomAttributes(typeof(RequiereCabeceraPanelAttribute), false);

        // Assert
        atributos.Should().HaveCount(1);
    }
}
