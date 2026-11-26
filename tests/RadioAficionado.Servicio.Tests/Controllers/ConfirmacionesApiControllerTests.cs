using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Tests de la API local de confirmaciones: contrato de errores, credenciales que nunca se devuelven y protección de operaciones.
/// </summary>
public sealed class ConfirmacionesApiControllerTests
{
    private readonly Mock<IServicioPanelConfirmaciones> _panel = new();
    private readonly Mock<IServicioQslPapel> _papel = new();
    private readonly ConfirmacionesApiController _controlador;

    public ConfirmacionesApiControllerTests()
    {
        _controlador = new ConfirmacionesApiController(_panel.Object, _papel.Object, NullLogger<ConfirmacionesApiController>.Instance);
    }

    private static ResumenEnvio Resumen(int enviados, int rechazados, int pendientes, bool pausado = false, bool enCurso = false)
    {
        return new ResumenEnvio(ServicioExterno.LoTW, enviados, rechazados, pendientes, pausado, enCurso, "msg", Array.Empty<IncidenciaEnvio>());
    }

    private static int Estado(IActionResult resultado)
    {
        return resultado switch
        {
            ObjectResult o => o.StatusCode ?? 200,
            StatusCodeResult s => s.StatusCode,
            FileResult => 200,
            _ => 0
        };
    }

    [Fact]
    public async Task Enviar_ConEnvioEnCurso_Devuelve409()
    {
        // Arrange
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ReturnsAsync(Resumen(0, 0, 0, enCurso: true));

        // Act
        IActionResult resultado = await _controlador.Enviar("LoTW", CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status409Conflict);
    }

    [Fact]
    public async Task Enviar_ConDisyuntorAbierto_Devuelve503()
    {
        // Arrange
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ReturnsAsync(Resumen(0, 0, 5, pausado: true));

        // Act
        IActionResult resultado = await _controlador.Enviar("LoTW", CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status503ServiceUnavailable);
    }

    [Fact]
    public async Task Enviar_SinEnviarNadaPorUnProblemaLocalOExterno_Devuelve503ConElMensaje()
    {
        // Arrange
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>())).ReturnsAsync(Resumen(0, 0, 3));

        // Act
        IActionResult resultado = await _controlador.Enviar("LoTW", CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status503ServiceUnavailable);
        JsonSerializer.Serialize(((ObjectResult)resultado).Value).Should().Contain("msg");
    }

    [Fact]
    public async Task Enviar_ConEnviados_Devuelve200ConElResumen()
    {
        // Arrange
        _panel.Setup(p => p.EnviarAsync(ServicioExterno.EQsl, It.IsAny<CancellationToken>())).ReturnsAsync(Resumen(4, 1, 0));

        // Act
        IActionResult resultado = await _controlador.Enviar("EQsl", CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status200OK);
        JsonSerializer.Serialize(((OkObjectResult)resultado).Value).Should().Contain("\"enviados\":4");
    }

    [Theory]
    [InlineData("QslPapel")]
    [InlineData("nada")]
    [InlineData("7")]
    [InlineData("")]
    public async Task Enviar_ConServicioNoEnLinea_Devuelve404(string servicio)
    {
        // Act
        IActionResult resultado = await _controlador.Enviar(servicio, CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status404NotFound);
        _panel.Verify(p => p.EnviarAsync(It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Descargar_ConClubLog_Devuelve404PorqueNoDevuelveConfirmaciones()
    {
        // Act
        IActionResult resultado = await _controlador.Descargar("ClubLog", CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task Descargar_ConLoTW_Devuelve200ConElResumen()
    {
        // Arrange
        _panel.Setup(p => p.DescargarAsync(ServicioExterno.LoTW, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDescarga(ServicioExterno.LoTW, 10, Array.Empty<ConfirmacionQso>(), 3, 2, 4, 1, 0, "ok"));

        // Act
        IActionResult resultado = await _controlador.Descargar("LoTW", CancellationToken.None);

        // Assert
        JsonSerializer.Serialize(((OkObjectResult)resultado).Value).Should().Contain("\"nuevasConfirmadas\":3").And.Contain("\"ignoradas\":4");
    }

    [Fact]
    public async Task GuardarCredencial_ConArgumentoInvalido_Devuelve400SinEcoDelSecreto()
    {
        // Arrange
        _panel.Setup(p => p.GuardarSecretoAsync(ServicioExterno.LoTW, "password", "S3creto", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("usuario: guarda primero el usuario."));

        // Act
        IActionResult resultado = await _controlador.GuardarCredencial("LoTW", new GuardarCredencialDto("password", "S3creto"), CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status400BadRequest);
        JsonSerializer.Serialize(((ObjectResult)resultado).Value).Should().NotContain("S3creto");
    }

    [Fact]
    public async Task GuardarCredencial_Correcta_NoDevuelveElSecreto()
    {
        // Act
        IActionResult resultado = await _controlador.GuardarCredencial("LoTW", new GuardarCredencialDto("password", "S3creto"), CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status200OK);
        JsonSerializer.Serialize(((ObjectResult)resultado).Value).Should().NotContain("S3creto");
    }

    [Fact]
    public async Task GuardarCredencial_ConServicioDesconocido_Devuelve404()
    {
        // Act
        IActionResult resultado = await _controlador.GuardarCredencial("Otro", new GuardarCredencialDto("password", "x"), CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task GuardarAjustes_ConValorInvalido_Devuelve400ConCampoYMotivo()
    {
        // Arrange
        _panel.Setup(p => p.GuardarAjustesAsync(It.IsAny<ConfiguracionConfirmacionesGuardada>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("ClubLogEmail: no parece un correo válido."));

        // Act
        IActionResult resultado = await _controlador.GuardarAjustes(new ConfiguracionConfirmacionesGuardada(), CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status400BadRequest);
        JsonSerializer.Serialize(((ObjectResult)resultado).Value).Should().Contain("ClubLogEmail:");
    }

    [Fact]
    public async Task GuardarAjustes_ConCuerpoNulo_Devuelve400()
    {
        // Act
        IActionResult resultado = await _controlador.GuardarAjustes(null, CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task ObtenerAjustes_NoIncluyeNingunaContrasenaSoloSiExiste()
    {
        // Arrange
        ConfiguracionConfirmacionesGuardada ajustes = new() { LoTWUsuario = "EA4ABC" };
        _panel.Setup(p => p.ObtenerAjustesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new AjustesPanelConfirmaciones(
            ajustes,
            new EstadoTqsl(false, null, "falta"),
            new Dictionary<ServicioExterno, bool> { [ServicioExterno.LoTW] = true },
            true));

        // Act
        IActionResult resultado = await _controlador.ObtenerAjustes(CancellationToken.None);

        // Assert
        string json = JsonSerializer.Serialize(((OkObjectResult)resultado).Value);
        json.Should().Contain("\"tieneContrasena\":{\"LoTW\":true}").And.Contain("\"tieneClaveApi\":true");
        json.ToLowerInvariant().Should().NotContain("\"password\"").And.NotContain("\"secreto\"");
    }

    [Fact]
    public async Task ObtenerResumen_ConUnaExcepcionInterna_Devuelve500GenericoSinElMensajeOriginal()
    {
        // Arrange
        _panel.Setup(p => p.ObtenerResumenAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("clave=SECRETA en la cadena"));

        // Act
        IActionResult resultado = await _controlador.ObtenerResumen(CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status500InternalServerError);
        JsonSerializer.Serialize(((ObjectResult)resultado).Value).Should().NotContain("SECRETA");
    }

    [Theory]
    [InlineData("servicio", "Nada")]
    [InlineData("estado", "Raro")]
    [InlineData("envioDesde", "ayer")]
    [InlineData("envioHasta", "2025-13-45")]
    public async Task ListarContactos_ConFiltroInvalido_Devuelve400(string parametro, string valor)
    {
        // Act
        IActionResult resultado = await _controlador.ListarContactos(
            servicio: parametro == "servicio" ? valor : null,
            estado: parametro == "estado" ? valor : null,
            envioDesde: parametro == "envioDesde" ? valor : null,
            envioHasta: parametro == "envioHasta" ? valor : null);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task ListarContactos_ConFiltrosValidos_LosPasaALaFachada()
    {
        // Arrange
        FiltroConfirmacionesContactos? recibido = null;
        _panel.Setup(p => p.ListarContactosAsync(It.IsAny<FiltroConfirmacionesContactos>(), 1, 50, It.IsAny<CancellationToken>()))
            .Callback((FiltroConfirmacionesContactos f, int _, int _, CancellationToken _) => recibido = f)
            .ReturnsAsync(new PaginaContactosConfirmaciones(Array.Empty<ContactoConConfirmaciones>(), 0));

        // Act
        await _controlador.ListarContactos(busqueda: "w1aw", servicio: "lotw", estado: "confirmado", envioDesde: "2025-06-01", envioHasta: "2025-06-30");

        // Assert
        recibido.Should().NotBeNull();
        recibido!.Servicio.Should().Be(ServicioExterno.LoTW);
        recibido.Estado.Should().Be(EstadoConfirmacion.Confirmado);
        recibido.Basico!.Indicativo.Should().Be("W1AW");
        recibido.UltimoEnvioDesde!.Value.Date.Should().Be(new DateTime(2025, 6, 1));
        recibido.UltimoEnvioHasta!.Value.Date.Should().Be(new DateTime(2025, 6, 30));
    }

    [Fact]
    public async Task ListarContactos_ConContactos_IncluyeEstadosPorServicioConIconoLegibleEnElJson()
    {
        // Arrange
        Qso qso = Qso.Crear(new Indicativo("EA4ABC"), new Indicativo("W1AW"), new DateTimeOffset(2025, 6, 1, 12, 0, 0, TimeSpan.Zero), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "59");
        ContactoConConfirmaciones contacto = new(
            qso,
            new[] { new EstadoContactoServicio(ServicioExterno.LoTW, EstadoConfirmacion.Confirmado, null, new DateTimeOffset(2025, 6, 2, 0, 0, 0, TimeSpan.Zero), null) },
            true);
        _panel.Setup(p => p.ListarContactosAsync(It.IsAny<FiltroConfirmacionesContactos>(), 1, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginaContactosConfirmaciones(new[] { contacto }, 1));

        // Act
        IActionResult resultado = await _controlador.ListarContactos();

        // Assert
        string json = JsonSerializer.Serialize(((OkObjectResult)resultado).Value);
        json.Should().Contain("\"banda\":\"20m\"").And.Contain("\"estado\":\"Confirmado\"").And.Contain("\"confirmado\":true");
    }

    [Fact]
    public async Task ExportarPendientes_DevuelveUnCsvConMarcaBomYCabecera()
    {
        // Arrange
        _panel.Setup(p => p.ExportarPendientesCsvAsync(It.IsAny<CancellationToken>())).ReturnsAsync("servicio,situacion\r\n");

        // Act
        IActionResult resultado = await _controlador.ExportarPendientes(CancellationToken.None);

        // Assert
        FileContentResult archivo = resultado.Should().BeOfType<FileContentResult>().Subject;
        archivo.ContentType.Should().StartWith("text/csv");
        archivo.FileContents.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        archivo.FileDownloadName.Should().EndWith(".csv");
    }

    [Fact]
    public async Task PapelEnviada_ConContactoInexistenteOYaMarcado_Devuelve404()
    {
        // Arrange
        _papel.Setup(p => p.RegistrarEnviadaAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        IActionResult resultado = await _controlador.PapelEnviada(Guid.NewGuid(), CancellationToken.None);

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task PapelRecibida_ConFechaFutura_Devuelve400()
    {
        // Act
        IActionResult resultado = await _controlador.PapelRecibida(Guid.NewGuid(), "2999-01-01");

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status400BadRequest);
        _papel.Verify(p => p.RegistrarRecibidaAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PapelRecibida_ConFechaValida_LaRegistraConEsaFecha()
    {
        // Arrange
        DateTimeOffset? recibida = null;
        _papel.Setup(p => p.RegistrarRecibidaAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .Callback((Guid _, DateTimeOffset? f, CancellationToken _) => recibida = f)
            .ReturnsAsync(true);

        // Act
        IActionResult resultado = await _controlador.PapelRecibida(Guid.NewGuid(), "2025-05-20");

        // Assert
        Estado(resultado).Should().Be(StatusCodes.Status200OK);
        recibida!.Value.Date.Should().Be(new DateTime(2025, 5, 20));
    }

    [Fact]
    public async Task ObtenerAvisos_DevuelveLosAvisosConNivelYServicio()
    {
        // Arrange
        _panel.Setup(p => p.ObtenerAvisos()).Returns(new[] { new AvisoAutomatizacion(DateTimeOffset.UtcNow, NivelAviso.Advertencia, ServicioExterno.EQsl, "ojo") });

        // Act
        IActionResult resultado = _controlador.ObtenerAvisos();

        // Assert
        JsonSerializer.Serialize(((OkObjectResult)resultado).Value).Should().Contain("\"nivel\":\"Advertencia\"").And.Contain("\"servicio\":\"EQsl\"");
    }

    [Fact]
    public void RequiereCabeceraPanel_SinLaCabecera_RespondeConForbidden()
    {
        // Arrange
        ActionExecutingContext contexto = CrearContextoDeAccion(null);

        // Act
        new RequiereCabeceraPanelAttribute().OnActionExecuting(contexto);

        // Assert
        contexto.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public void RequiereCabeceraPanel_ConLaCabecera_DejaPasarLaPeticion()
    {
        // Arrange
        ActionExecutingContext contexto = CrearContextoDeAccion("1");

        // Act
        new RequiereCabeceraPanelAttribute().OnActionExecuting(contexto);

        // Assert
        contexto.Result.Should().BeNull();
    }

    [Theory]
    [InlineData(nameof(ConfirmacionesApiController.GuardarAjustes))]
    [InlineData(nameof(ConfirmacionesApiController.GuardarCredencial))]
    [InlineData(nameof(ConfirmacionesApiController.EliminarCredenciales))]
    [InlineData(nameof(ConfirmacionesApiController.Probar))]
    [InlineData(nameof(ConfirmacionesApiController.Enviar))]
    [InlineData(nameof(ConfirmacionesApiController.Descargar))]
    [InlineData(nameof(ConfirmacionesApiController.PapelEnviada))]
    [InlineData(nameof(ConfirmacionesApiController.PapelRecibida))]
    [InlineData(nameof(ConfirmacionesApiController.MarcarAvisosLeidos))]
    public void OperacionesQueCambianEstado_EstanProtegidasPorLaCabeceraDelPanel(string metodo)
    {
        // Act
        object[] atributos = typeof(ConfirmacionesApiController).GetMethod(metodo)!.GetCustomAttributes(typeof(RequiereCabeceraPanelAttribute), false);

        // Assert
        atributos.Should().HaveCount(1);
    }

    private static ActionExecutingContext CrearContextoDeAccion(string? valorCabecera)
    {
        DefaultHttpContext http = new();
        if (valorCabecera is not null)
        {
            http.Request.Headers[RequiereCabeceraPanelAttribute.NombreCabecera] = valorCabecera;
        }

        ActionContext accion = new(http, new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(accion, new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());
    }
}
