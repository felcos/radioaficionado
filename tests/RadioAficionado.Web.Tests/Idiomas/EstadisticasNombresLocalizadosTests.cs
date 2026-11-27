using System.Globalization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Tests.Idiomas;

/// <summary>Las etiquetas de bandas y continentes de las estadisticas salen en el idioma del usuario (PRP i18n-web, Fase 6).</summary>
[Collection("Cultura")]
public sealed class EstadisticasNombresLocalizadosTests
{
    private static EstadisticasController CrearControlador()
    {
        Qso qso = Qso.Crear(
            new Indicativo("EA1AAA"), new Indicativo("DL1ABC"), DateTimeOffset.UtcNow.AddDays(-1),
            Frecuencia.DesdeMHz(7.074), ModoOperacion.FT8, "-10");
        Mock<IRepositorioQso> repositorio = new();
        repositorio.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso> { qso });
        Mock<IServicioDatosWeb> datos = new();
        datos.Setup(d => d.ObtenerQsosAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Propios, new List<Qso> { qso }, "EA1AAA"));
        return new EstadisticasController(repositorio.Object, NullLogger<EstadisticasController>.Instance, datos.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() }
        };
    }

    [Theory]
    [InlineData("es", "40 metros")]
    [InlineData("en", "40 meters")]
    public async Task DatosBandas_EtiquetaLaBandaEnElIdiomaDelUsuario(string cultura, string esperada)
    {
        // Arrange
        EstadisticasController controlador = CrearControlador();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultura);

        // Act
        IActionResult resultado = await controlador.DatosBandas(CancellationToken.None);

        // Assert
        ((DatosBandasViewModel)((JsonResult)resultado).Value!).Etiquetas.Should().ContainSingle().Which.Should().Be(esperada);
    }

    [Theory]
    [InlineData("es", "Europa")]
    [InlineData("en", "Europe")]
    public async Task DatosContinentes_EtiquetaElContinenteEnElIdiomaDelUsuario(string cultura, string esperado)
    {
        // Arrange
        EstadisticasController controlador = CrearControlador();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultura);

        // Act
        IActionResult resultado = await controlador.DatosContinentes(CancellationToken.None);

        // Assert
        ((DatosContinentesViewModel)((JsonResult)resultado).Value!).Etiquetas.Should().ContainSingle().Which.Should().Be(esperado);
    }
}
