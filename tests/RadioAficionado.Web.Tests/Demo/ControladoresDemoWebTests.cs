using System.Security.Claims;
using System.Text.Json;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.Tests.Idiomas;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Tests.Demo;

/// <summary>Pruebas de los controladores que aplican la regla "anonimo = demo; con sesion = datos propios".</summary>
public sealed class ControladoresDemoWebTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 26, 18, 30, 7, TimeSpan.Zero);

    private readonly Mock<IRepositorioQso> _repositorio = new();
    private readonly ProveedorDatosDemoWeb _demo = new(new RelojFijo(Ahora));
    private readonly Mock<IServicioDatosWeb> _servicioDatos = new();

    private static Mock<UserManager<UsuarioRadio>> CrearGestor()
    {
        return new Mock<UserManager<UsuarioRadio>>(
            new Mock<IUserStore<UsuarioRadio>>().Object,
            new Mock<IOptions<IdentityOptions>>().Object,
            new Mock<IPasswordHasher<UsuarioRadio>>().Object,
            Array.Empty<IUserValidator<UsuarioRadio>>(),
            Array.Empty<IPasswordValidator<UsuarioRadio>>(),
            new Mock<ILookupNormalizer>().Object,
            new Mock<IdentityErrorDescriber>().Object,
            new Mock<IServiceProvider>().Object,
            new Mock<ILogger<UserManager<UsuarioRadio>>>().Object);
    }

    private static ControllerContext Contexto(bool conSesion)
    {
        ClaimsPrincipal usuario = conSesion
            ? new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "ea4abc") }, "Prueba"))
            : new ClaimsPrincipal(new ClaimsIdentity());
        return new ControllerContext { HttpContext = new DefaultHttpContext { User = usuario } };
    }

    private LogbookController CrearLogbook(bool conSesion, ResultadoDatosWeb datos)
    {
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>())).ReturnsAsync(datos);
        return new LogbookController(_repositorio.Object, NullLogger<LogbookController>.Instance, _servicioDatos.Object) { ControllerContext = Contexto(conSesion) };
    }

    private ResultadoDatosWeb DatosDemo() => new(OrigenDatosWeb.Demo, _demo.ObtenerQsos(), _demo.IndicativoDemo);

    [Fact]
    public async Task LogbookIndex_Anonimo_MuestraDemoPaginadaYMarcaElBanner()
    {
        // Arrange
        LogbookController controlador = CrearLogbook(false, DatosDemo());

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        LogbookIndexViewModel modelo = vista.Model.Should().BeOfType<LogbookIndexViewModel>().Subject;
        modelo.EsDemo.Should().BeTrue();
        modelo.Qsos.Should().HaveCount(25);
        modelo.TotalElementos.Should().Be(ProveedorDatosDemoWeb.TotalQsosDemo);
        vista.ViewData["EsDemo"].Should().Be(true);
        _repositorio.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task LogbookIndex_ConSesionSinIndicativo_AvisaYNoMuestraDemo()
    {
        // Arrange
        LogbookController controlador = CrearLogbook(true, new ResultadoDatosWeb(OrigenDatosWeb.SinIndicativo, Array.Empty<Qso>(), null));

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        LogbookIndexViewModel modelo = vista.Model.Should().BeOfType<LogbookIndexViewModel>().Subject;
        modelo.EsDemo.Should().BeFalse();
        modelo.SinIndicativo.Should().BeTrue();
        modelo.Qsos.Should().BeEmpty();
        vista.ViewData["EsDemo"].Should().Be(false);
    }

    [Fact]
    public async Task LogbookDetalle_ContactoQueNoEsDelVisitante_DevuelveNotFound()
    {
        // Arrange
        LogbookController controlador = CrearLogbook(true, new ResultadoDatosWeb(OrigenDatosWeb.Propios, Array.Empty<Qso>(), "EA4ABC"));

        // Act
        IActionResult resultado = await controlador.Detalle(_demo.ObtenerQsos()[0].Id, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<NotFoundResult>();
        _repositorio.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task LogbookDetalle_AnonimoConContactoDeDemo_MuestraDetalleMarcadoComoDemo()
    {
        // Arrange
        LogbookController controlador = CrearLogbook(false, DatosDemo());

        // Act
        IActionResult resultado = await controlador.Detalle(_demo.ObtenerQsos()[3].Id, CancellationToken.None);

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        vista.Model.Should().BeOfType<QsoDetalleViewModel>();
        vista.ViewData["EsDemo"].Should().Be(true);
    }

    [Fact]
    public async Task LogbookMapaDatos_Anonimo_DevuelveMarcadoresDeDemoSinTocarLaBaseDeDatos()
    {
        // Arrange
        LogbookController controlador = CrearLogbook(false, DatosDemo());

        // Act
        IActionResult resultado = await controlador.MapaDatos(CancellationToken.None);

        // Assert
        JsonResult json = resultado.Should().BeOfType<JsonResult>().Subject;
        IReadOnlyList<MapaContactoViewModel> marcadores = json.Value.Should().BeAssignableTo<IReadOnlyList<MapaContactoViewModel>>().Subject;
        marcadores.Should().HaveCount(ProveedorDatosDemoWeb.TotalQsosDemo);
        _repositorio.VerifyNoOtherCalls();
    }

    [Fact]
    public void LogbookMapa_AnonimoMarcaDemoYConSesionNo()
    {
        // Arrange
        LogbookController anonimo = CrearLogbook(false, DatosDemo());
        LogbookController conSesion = CrearLogbook(true, DatosDemo());

        // Act
        ViewResult vistaAnonima = anonimo.Mapa().Should().BeOfType<ViewResult>().Subject;
        ViewResult vistaConSesion = conSesion.Mapa().Should().BeOfType<ViewResult>().Subject;

        // Assert
        vistaAnonima.ViewData["EsDemo"].Should().Be(true);
        vistaConSesion.ViewData["EsDemo"].Should().Be(false);
    }

    [Fact]
    public async Task EstadisticasIndex_Anonimo_CalculaConLosContactosDeDemo()
    {
        // Arrange
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>())).ReturnsAsync(DatosDemo());
        EstadisticasController controlador = new(_repositorio.Object, NullLogger<EstadisticasController>.Instance, _servicioDatos.Object) { ControllerContext = Contexto(false) };

        // Act
        IActionResult resultado = await controlador.Index(CancellationToken.None);

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        EstadisticasViewModel modelo = vista.Model.Should().BeOfType<EstadisticasViewModel>().Subject;
        modelo.TotalQsos.Should().Be(ProveedorDatosDemoWeb.TotalQsosDemo);
        modelo.TotalEntidadesDxcc.Should().BeGreaterThan(0);
        vista.ViewData["EsDemo"].Should().Be(true);
        _repositorio.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EstadisticasDatosBandas_Anonimo_AgrupaLosContactosDeDemo()
    {
        // Arrange
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>())).ReturnsAsync(DatosDemo());
        EstadisticasController controlador = new(_repositorio.Object, NullLogger<EstadisticasController>.Instance, _servicioDatos.Object) { ControllerContext = Contexto(false) };

        // Act
        IActionResult resultado = await controlador.DatosBandas(CancellationToken.None);

        // Assert
        JsonResult json = resultado.Should().BeOfType<JsonResult>().Subject;
        DatosBandasViewModel datos = json.Value.Should().BeOfType<DatosBandasViewModel>().Subject;
        datos.Cantidades.Sum().Should().Be(ProveedorDatosDemoWeb.TotalQsosDemo);
    }

    private OperacionController CrearOperacion(bool conSesion, ResultadoDatosWeb datos)
    {
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(datos);
        Mock<UserManager<UsuarioRadio>> gestor = CrearGestor();
        gestor.Setup(g => g.GetUserId(It.IsAny<ClaimsPrincipal>())).Returns("usuario-1");
        return new OperacionController(_demo, _servicioDatos.Object, new RegistroServiciosConectados(), gestor.Object, new RelojFijo(Ahora))
        {
            ControllerContext = Contexto(conSesion)
        };
    }

    [Fact]
    public async Task OperacionIndex_Anonimo_MuestraLaEstacionDeDemostracion()
    {
        // Arrange
        OperacionController controlador = CrearOperacion(false, DatosDemo());

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        OperacionViewModel modelo = vista.Model.Should().BeOfType<OperacionViewModel>().Subject;
        modelo.EsDemo.Should().BeTrue();
        modelo.DemoExplicita.Should().BeFalse();
        modelo.Escenarios.Should().HaveCount(7);
        modelo.UltimosQsos.Should().BeEmpty();
        vista.ViewData["EsDemo"].Should().Be(true);
    }

    [Fact]
    public async Task OperacionIndex_ConSesion_MuestraSusContactosYNoLaDemo()
    {
        // Arrange
        Qso propio = Qso.Crear(
            new RadioAficionado.Dominio.ObjetosDeValor.Indicativo("EA4ABC"),
            new RadioAficionado.Dominio.ObjetosDeValor.Indicativo("DL1XYZ"),
            DateTimeOffset.UtcNow.AddHours(-3),
            RadioAficionado.Dominio.ObjetosDeValor.Frecuencia.DesdeHz(14_074_000),
            RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion.FT8,
            "-10");
        OperacionController controlador = CrearOperacion(true, new ResultadoDatosWeb(OrigenDatosWeb.Propios, new List<Qso> { propio }, "EA4ABC"));

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        OperacionViewModel modelo = vista.Model.Should().BeOfType<OperacionViewModel>().Subject;
        modelo.EsDemo.Should().BeFalse();
        modelo.Autenticado.Should().BeTrue();
        modelo.UltimosQsos.Should().ContainSingle().Which.IndicativoContacto.Should().Be("DL1XYZ");
        modelo.EstacionConectada.Should().BeFalse();
        vista.ViewData["EsDemo"].Should().Be(false);
    }

    [Fact]
    public async Task OperacionIndex_ConSesionYServicioLocalConectado_LoIndica()
    {
        // Arrange
        RegistroServiciosConectados registro = new();
        registro.Registrar("usuario-1", "conexion-1");
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Propios, Array.Empty<Qso>(), "EA4ABC"));
        Mock<UserManager<UsuarioRadio>> gestor = CrearGestor();
        gestor.Setup(g => g.GetUserId(It.IsAny<ClaimsPrincipal>())).Returns("usuario-1");
        OperacionController controlador = new(_demo, _servicioDatos.Object, registro, gestor.Object, new RelojFijo(Ahora)) { ControllerContext = Contexto(true) };

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        OperacionViewModel modelo = resultado.Should().BeOfType<ViewResult>().Subject.Model.Should().BeOfType<OperacionViewModel>().Subject;
        modelo.EstacionConectada.Should().BeTrue();
    }

    [Fact]
    public async Task OperacionIndex_ConSesionYDemoExplicita_MarcaLaDemostracionComoExplicita()
    {
        // Arrange
        OperacionController controlador = CrearOperacion(true, DatosDemo());

        // Act
        IActionResult resultado = await controlador.Index(demo: true, ct: CancellationToken.None);

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        OperacionViewModel modelo = vista.Model.Should().BeOfType<OperacionViewModel>().Subject;
        modelo.EsDemo.Should().BeTrue();
        modelo.DemoExplicita.Should().BeTrue();
        vista.ViewData["DemoExplicita"].Should().Be(true);
    }

    [Fact]
    public void OperacionDatosDemo_DevuelveJsonSimuladoConRigPeriodosYSpots()
    {
        // Arrange
        OperacionController controlador = CrearOperacion(false, DatosDemo());

        // Act
        IActionResult resultado = controlador.DatosDemo("ft4-concurso", 3);

        // Assert
        JsonResult json = resultado.Should().BeOfType<JsonResult>().Subject;
        JsonElement elemento = JsonSerializer.SerializeToElement(json.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        elemento.GetProperty("simulado").GetBoolean().Should().BeTrue();
        elemento.GetProperty("escenario").GetString().Should().Be("ft4-concurso");
        elemento.GetProperty("modo").GetString().Should().Be("FT4");
        elemento.GetProperty("periodos").GetArrayLength().Should().Be(3);
        elemento.GetProperty("spots").GetArrayLength().Should().Be(15);
        elemento.GetProperty("periodos")[0].GetProperty("senales").ValueKind.Should().Be(JsonValueKind.Array);
    }

    [Fact]
    public void ClavesDemoWebScript_ExistenEnEspanolEIngles()
    {
        // Arrange
        HashSet<string> es = LeerClaves("es");
        HashSet<string> en = LeerClaves("en");

        // Act
        List<string> faltan = ClavesDemoWebScript.Todas.Where(c => !es.Contains(c) || !en.Contains(c)).ToList();

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void RecursoDemoWeb_TieneUnNombreDeEscenarioPorCadaEscenarioDelMotor()
    {
        // Arrange
        HashSet<string> es = LeerClaves("es");

        // Act
        List<string> faltan = _demo.Escenarios.Select(e => e.ClaveNombre).Where(c => !es.Contains(c)).ToList();

        // Assert
        faltan.Should().BeEmpty();
    }

    private static HashSet<string> LeerClaves(string idioma)
    {
        string ruta = RutasRepositorio.De("src", "RadioAficionado.Web", "Resources", $"RecursoDemoWeb.{idioma}.resx");
        return XDocument.Load(ruta).Root!.Elements("data").Select(d => d.Attribute("name")!.Value).ToHashSet(StringComparer.Ordinal);
    }
}
