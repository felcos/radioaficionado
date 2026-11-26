using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Dtos;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Defectos de saneamiento tecnico del logbook local: indicativo propio fijo y boton "Exportar ADIF" sin endpoint.
/// </summary>
public sealed class LogbookApiControllerSaneamientoTests
{
    private readonly Mock<IRepositorioQso> _repositorio = new();
    private readonly Mock<IUnidadDeTrabajo> _unidad = new();
    private readonly Mock<IServicioConfiguracion> _configuracion = new();

    private LogbookApiController CrearControlador(bool conConfiguracion)
    {
        return new LogbookApiController(
            _repositorio.Object,
            _unidad.Object,
            NullLogger<LogbookApiController>.Instance,
            configuracion: conConfiguracion ? _configuracion.Object : null);
    }

    [Fact]
    public async Task RegistrarQso_ConIndicativoPropioConfigurado_LoUsaEnElContacto()
    {
        // Arrange
        ConfiguracionCompleta completa = new();
        completa.Estacion.IndicativoPropio = "EA4XYZ";
        _configuracion.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(completa);
        Qso? guardado = null;
        _repositorio.Setup(r => r.AgregarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>()))
            .Callback<Qso, CancellationToken>((q, _) => guardado = q)
            .Returns(Task.CompletedTask);
        LogbookApiController controlador = CrearControlador(true);

        // Act
        await controlador.RegistrarQso(new RegistroQsoDto("W1AW", 14074000, "FT8", "-10", "-12", null, null, null), CancellationToken.None);

        // Assert
        guardado.Should().NotBeNull();
        guardado!.IndicativoPropio.Valor.Should().Be("EA4XYZ");
    }

    [Fact]
    public async Task RegistrarQso_SinIndicativoPropioConfigurado_UsaElMarcadorDeCompatibilidad()
    {
        // Arrange
        _configuracion.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ConfiguracionCompleta());
        Qso? guardado = null;
        _repositorio.Setup(r => r.AgregarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>()))
            .Callback<Qso, CancellationToken>((q, _) => guardado = q)
            .Returns(Task.CompletedTask);
        LogbookApiController controlador = CrearControlador(true);

        // Act
        await controlador.RegistrarQso(new RegistroQsoDto("W1AW", 14074000, "FT8", "-10", "-12", null, null, null), CancellationToken.None);

        // Assert
        guardado!.IndicativoPropio.Valor.Should().Be("MI0AAA");
    }

    [Fact]
    public async Task ExportarAdif_ConContactos_DevuelveFicheroAdifDescargable()
    {
        // Arrange
        Qso qso = Qso.Crear(new Indicativo("EA4ABC"), new Indicativo("W1AW"), DateTimeOffset.UtcNow.AddHours(-1),
            Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "59");
        _repositorio.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso> { qso });
        LogbookApiController controlador = CrearControlador(false);

        // Act
        IActionResult resultado = await controlador.ExportarAdif(CancellationToken.None);

        // Assert
        FileContentResult fichero = resultado.Should().BeOfType<FileContentResult>().Subject;
        fichero.FileDownloadName.Should().EndWith(".adi");
        string texto = Encoding.UTF8.GetString(fichero.FileContents);
        texto.Should().Contain("W1AW");
        texto.Should().Contain("<EOH>", Exactly.Once());
    }

    [Fact]
    public async Task ExportarAdif_SinContactos_DevuelveFicheroConSoloCabecera()
    {
        // Arrange
        _repositorio.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso>());
        LogbookApiController controlador = CrearControlador(false);

        // Act
        IActionResult resultado = await controlador.ExportarAdif(CancellationToken.None);

        // Assert
        FileContentResult fichero = resultado.Should().BeOfType<FileContentResult>().Subject;
        Encoding.UTF8.GetString(fichero.FileContents).Should().Contain("<EOH>").And.NotContain("<EOR>");
    }
}
