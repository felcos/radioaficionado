using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Tests de que el logbook local muestra la confirmación real (RegistroConfirmacion) y no el indicador "sincronizado".
/// </summary>
public sealed class LogbookApiControllerConfirmacionesTests
{
    private readonly Mock<IRepositorioQso> _repositorio = new();
    private readonly Mock<IServicioPanelConfirmaciones> _panel = new();

    private static Qso CrearQso(string contacto = "W1AW")
    {
        return Qso.Crear(
            new Indicativo("EA4ABC"),
            new Indicativo(contacto),
            new DateTimeOffset(2025, 6, 1, 12, 0, 0, TimeSpan.Zero),
            Frecuencia.DesdeMHz(14.074),
            ModoOperacion.FT8,
            "59");
    }

    private LogbookApiController CrearControlador(bool conPanel = true)
    {
        return new LogbookApiController(
            _repositorio.Object,
            new Mock<IUnidadDeTrabajo>().Object,
            NullLogger<LogbookApiController>.Instance,
            conPanel ? _panel.Object : null);
    }

    private static string Json(IActionResult resultado)
    {
        return JsonSerializer.Serialize(resultado.Should().BeOfType<OkObjectResult>().Subject.Value);
    }

    [Fact]
    public async Task ObtenerQsos_ConContactoSincronizadoSinConfirmacion_NoLoMarcaComoConfirmado()
    {
        // Arrange
        Qso qso = CrearQso();
        qso.MarcarComoSincronizado();
        _panel.Setup(p => p.ListarContactosAsync(It.IsAny<FiltroConfirmacionesContactos>(), 1, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginaContactosConfirmaciones(new[] { new ContactoConConfirmaciones(qso, Array.Empty<EstadoContactoServicio>(), false) }, 1));

        // Act
        IActionResult resultado = await CrearControlador().ObtenerQsos();

        // Assert
        Json(resultado).Should().Contain("\"confirmado\":false");
    }

    [Fact]
    public async Task ObtenerQsos_ConConfirmacionRealEnLoTW_LoMarcaComoConfirmadoYListaSuEstado()
    {
        // Arrange
        Qso qso = CrearQso();
        EstadoContactoServicio estado = new(ServicioExterno.LoTW, EstadoConfirmacion.Confirmado, null, DateTimeOffset.UtcNow, null);
        _panel.Setup(p => p.ListarContactosAsync(It.IsAny<FiltroConfirmacionesContactos>(), 1, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginaContactosConfirmaciones(new[] { new ContactoConConfirmaciones(qso, new[] { estado }, true) }, 1));

        // Act
        IActionResult resultado = await CrearControlador().ObtenerQsos();

        // Assert
        string json = Json(resultado);
        json.Should().Contain("\"confirmado\":true").And.Contain("\"servicio\":\"LoTW\"").And.Contain("\"estado\":\"Confirmado\"");
    }

    [Fact]
    public async Task ObtenerQsos_SinServicioDeConfirmaciones_NuncaUsaSincronizadoComoConfirmado()
    {
        // Arrange
        Qso qso = CrearQso();
        qso.MarcarComoSincronizado();
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoPaginado<Qso>(new[] { qso }, 1));

        // Act
        IActionResult resultado = await CrearControlador(conPanel: false).ObtenerQsos();

        // Assert
        Json(resultado).Should().Contain("\"confirmado\":false");
    }

    [Fact]
    public async Task ObtenerQsos_ConFiltroDeServicioYEstado_LoPasaAlServicioDeConfirmaciones()
    {
        // Arrange
        FiltroConfirmacionesContactos? recibido = null;
        _panel.Setup(p => p.ListarContactosAsync(It.IsAny<FiltroConfirmacionesContactos>(), 2, 25, It.IsAny<CancellationToken>()))
            .Callback((FiltroConfirmacionesContactos f, int _, int _, CancellationToken _) => recibido = f)
            .ReturnsAsync(new PaginaContactosConfirmaciones(Array.Empty<ContactoConConfirmaciones>(), 0));

        // Act
        await CrearControlador().ObtenerQsos(pagina: 2, porPagina: 25, servicio: "LoTW", estado: "Confirmado");

        // Assert
        recibido!.Servicio.Should().Be(ServicioExterno.LoTW);
        recibido.Estado.Should().Be(EstadoConfirmacion.Confirmado);
    }

    [Fact]
    public async Task ObtenerQsos_ConEstadoInvalido_Devuelve400()
    {
        // Act
        IActionResult resultado = await CrearControlador().ObtenerQsos(estado: "Inventado");

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }
}
