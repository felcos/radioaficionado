using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Api;
using RadioAficionado.Web.ViewComponents;

namespace RadioAficionado.Web.Tests.Api;

/// <summary>
/// Tests del endpoint que recibe de la app de casa el estado de confirmaciones (Fase 7): propiedad del contacto, idempotencia y validación.
/// </summary>
public sealed class ConfirmacionesWebApiControllerTests
{
    private static readonly DateTimeOffset _fecha = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    private readonly Mock<IRepositorioConfirmaciones> _repositorio = new();
    private readonly Mock<IRepositorioQso> _repositorioQso = new();
    private readonly Mock<IUnidadDeTrabajo> _unidad = new();
    private readonly Dictionary<(Guid, ServicioExterno), RegistroConfirmacion> _almacenados = new();

    public ConfirmacionesWebApiControllerTests()
    {
        _repositorio.Setup(r => r.ObtenerAsync(It.IsAny<Guid>(), It.IsAny<ServicioExterno>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid q, ServicioExterno s, CancellationToken _) => _almacenados.GetValueOrDefault((q, s)));
        _repositorio.Setup(r => r.AgregarAsync(It.IsAny<RegistroConfirmacion>(), It.IsAny<CancellationToken>()))
            .Callback((RegistroConfirmacion r, CancellationToken _) => _almacenados[(r.QsoId, r.Servicio)] = r)
            .Returns(Task.CompletedTask);
    }

    private ConfirmacionesWebApiController Crear(string? indicativo = "EA4ABC")
    {
        ConfirmacionesWebApiController controlador = new(_repositorio.Object, _repositorioQso.Object, _unidad.Object, NullLogger<ConfirmacionesWebApiController>.Instance);
        ClaimsIdentity identidad = new(indicativo is null ? Array.Empty<Claim>() : new[] { new Claim(ClaimTypes.Name, indicativo) }, "ApiKey");
        controlador.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identidad) } };
        return controlador;
    }

    private Qso AgregarQso(string propio)
    {
        Qso qso = Qso.Crear(new Indicativo(propio), new Indicativo("W1AW"), _fecha, Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "59");
        _repositorioQso.Setup(r => r.ObtenerPorIdAsync(qso.Id, It.IsAny<CancellationToken>())).ReturnsAsync(qso);
        return qso;
    }

    private static SolicitudConfirmacionesWeb Solicitud(params RegistroConfirmacionRemoto[] registros) => new(registros);

    private static RegistroConfirmacionRemoto Enviado(Guid qsoId, ServicioExterno servicio = ServicioExterno.LoTW)
        => new(qsoId, servicio, EstadoConfirmacion.Enviado, _fecha, null, null);

    private static RespuestaConfirmacionesWeb Cuerpo(IActionResult resultado) => (RespuestaConfirmacionesWeb)((OkObjectResult)resultado).Value!;

    [Fact]
    public async Task Sincronizar_ConContactoPropio_CreaElRegistroYGuarda()
    {
        // Arrange
        Qso qso = AgregarQso("EA4ABC");

        // Act
        IActionResult resultado = await Crear().Sincronizar(Solicitud(Enviado(qso.Id)), CancellationToken.None);

        // Assert
        (Cuerpo(resultado).Aplicados, _almacenados[(qso.Id, ServicioExterno.LoTW)].Estado).Should().Be((1, EstadoConfirmacion.Enviado));
        _unidad.Verify(u => u.GuardarCambiosAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Sincronizar_RepetidoElMismoLote_EsIdempotente()
    {
        // Arrange
        Qso qso = AgregarQso("EA4ABC");
        ConfirmacionesWebApiController controlador = Crear();
        await controlador.Sincronizar(Solicitud(Enviado(qso.Id)), CancellationToken.None);

        // Act
        IActionResult segundo = await controlador.Sincronizar(Solicitud(Enviado(qso.Id)), CancellationToken.None);

        // Assert
        (Cuerpo(segundo).Aplicados, Cuerpo(segundo).SinCambios, _almacenados.Count).Should().Be((0, 1, 1));
    }

    [Fact]
    public async Task Sincronizar_ConEstadoNuevo_ActualizaElRegistroExistente()
    {
        // Arrange
        Qso qso = AgregarQso("EA4ABC");
        ConfirmacionesWebApiController controlador = Crear();
        await controlador.Sincronizar(Solicitud(Enviado(qso.Id)), CancellationToken.None);
        RegistroConfirmacionRemoto confirmado = new(qso.Id, ServicioExterno.LoTW, EstadoConfirmacion.Confirmado, _fecha, _fecha.AddDays(1), null);

        // Act
        await controlador.Sincronizar(Solicitud(confirmado), CancellationToken.None);

        // Assert
        _almacenados[(qso.Id, ServicioExterno.LoTW)].Estado.Should().Be(EstadoConfirmacion.Confirmado);
    }

    [Fact]
    public async Task Sincronizar_ConContactoDeOtroUsuario_NoLoGuardaYLoMarcaSinContacto()
    {
        // Arrange
        Qso ajeno = AgregarQso("EA1XYZ");

        // Act
        IActionResult resultado = await Crear("EA4ABC").Sincronizar(Solicitud(Enviado(ajeno.Id)), CancellationToken.None);

        // Assert
        (Cuerpo(resultado).SinContacto.Single(), _almacenados.Count).Should().Be((ajeno.Id, 0));
        _unidad.Verify(u => u.GuardarCambiosAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Sincronizar_ConContactoInexistente_LoMarcaSinContacto()
    {
        // Arrange
        Guid desconocido = Guid.NewGuid();
        _repositorioQso.Setup(r => r.ObtenerPorIdAsync(desconocido, It.IsAny<CancellationToken>())).ReturnsAsync((Qso?)null);

        // Act
        IActionResult resultado = await Crear().Sincronizar(Solicitud(Enviado(desconocido)), CancellationToken.None);

        // Assert
        Cuerpo(resultado).SinContacto.Should().Equal(desconocido);
    }

    [Fact]
    public async Task Sincronizar_ComparaElIndicativoSinImportarMayusculasNiEspacios()
    {
        // Arrange
        Qso qso = AgregarQso("EA4ABC");

        // Act
        IActionResult resultado = await Crear("  ea4abc ").Sincronizar(Solicitud(Enviado(qso.Id)), CancellationToken.None);

        // Assert
        Cuerpo(resultado).Aplicados.Should().Be(1);
    }

    [Theory]
    [InlineData(ServicioExterno.RelayWeb)]
    [InlineData(ServicioExterno.Winlink)]
    [InlineData(ServicioExterno.Wavelog)]
    public async Task Sincronizar_ConServicioNoSincronizable_LoRechazaConError(ServicioExterno servicio)
    {
        // Arrange
        Qso qso = AgregarQso("EA4ABC");

        // Act
        IActionResult resultado = await Crear().Sincronizar(Solicitud(Enviado(qso.Id, servicio)), CancellationToken.None);

        // Assert
        (Cuerpo(resultado).Errores.Count, _almacenados.Count).Should().Be((1, 0));
    }

    [Fact]
    public async Task Sincronizar_ConEstadoIncoherente_ReportaErrorSinFallarElLote()
    {
        // Arrange
        Qso qso = AgregarQso("EA4ABC");
        RegistroConfirmacionRemoto incoherente = new(qso.Id, ServicioExterno.LoTW, EstadoConfirmacion.Confirmado, null, null, null);
        RegistroConfirmacionRemoto valido = Enviado(qso.Id, ServicioExterno.EQsl);

        // Act
        IActionResult resultado = await Crear().Sincronizar(Solicitud(incoherente, valido), CancellationToken.None);

        // Assert
        (Cuerpo(resultado).Errores.Count, Cuerpo(resultado).Aplicados).Should().Be((1, 1));
    }

    [Fact]
    public async Task Sincronizar_ConLoteVacio_Devuelve400()
    {
        // Act
        IActionResult resultado = await Crear().Sincronizar(Solicitud(), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Sincronizar_ConCuerpoNulo_Devuelve400()
    {
        // Act
        IActionResult resultado = await Crear().Sincronizar(null, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Sincronizar_ConMasDeDoscientosRegistros_Devuelve400()
    {
        // Arrange
        RegistroConfirmacionRemoto[] lote = Enumerable.Range(0, 201).Select(_ => Enviado(Guid.NewGuid())).ToArray();

        // Act
        IActionResult resultado = await Crear().Sincronizar(Solicitud(lote), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Sincronizar_SinIndicativoEnLaClave_Devuelve400()
    {
        // Arrange
        Qso qso = AgregarQso("EA4ABC");

        // Act
        IActionResult resultado = await Crear(indicativo: null).Sincronizar(Solicitud(Enviado(qso.Id)), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public void Controlador_EsAccesibleSoloConClaveDeApi()
    {
        // Act
        object[] atributos = typeof(ConfirmacionesWebApiController).GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true);

        // Assert
        ((Microsoft.AspNetCore.Authorization.AuthorizeAttribute)atributos.Single()).AuthenticationSchemes.Should().Be("ApiKey");
    }

    private static EstadoConfirmacionesViewComponent CrearComponente(IRepositorioConfirmaciones repositorio)
    {
        EstadoConfirmacionesViewComponent componente = new(repositorio, NullLogger<EstadoConfirmacionesViewComponent>.Instance);
        ViewContext vista = new() { HttpContext = new DefaultHttpContext(), ViewData = new ViewDataDictionary(new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), new ModelStateDictionary()) };
        componente.ViewComponentContext = new ViewComponentContext { ViewContext = vista };
        return componente;
    }

    [Fact]
    public async Task ViewComponent_SiLaConsultaFalla_NoRompeElDetalleYDevuelveContenidoVacio()
    {
        // Arrange
        Mock<IRepositorioConfirmaciones> roto = new();
        roto.Setup(r => r.ObtenerPorQsoAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("relation registros_confirmacion does not exist"));

        // Act
        IViewComponentResult resultado = await CrearComponente(roto.Object).InvokeAsync(Guid.NewGuid());

        // Assert
        ((ContentViewComponentResult)resultado).Content.Should().BeEmpty();
    }

    [Fact]
    public async Task ViewComponent_ConEstados_LosOrdenaPorServicioYOmiteLosQueNoSonDeConfirmacion()
    {
        // Arrange
        Guid qsoId = Guid.NewGuid();
        RegistroConfirmacion club = RegistroConfirmacion.Crear(qsoId, ServicioExterno.ClubLog);
        RegistroConfirmacion lotw = RegistroConfirmacion.Crear(qsoId, ServicioExterno.LoTW);
        RegistroConfirmacion otro = RegistroConfirmacion.Crear(qsoId, ServicioExterno.Wavelog);
        Mock<IRepositorioConfirmaciones> repo = new();
        repo.Setup(r => r.ObtenerPorQsoAsync(qsoId, It.IsAny<CancellationToken>())).ReturnsAsync(new[] { club, otro, lotw });

        // Act
        IViewComponentResult resultado = await CrearComponente(repo.Object).InvokeAsync(qsoId);

        // Assert
        ((IReadOnlyList<RegistroConfirmacion>)((ViewViewComponentResult)resultado).ViewData!.Model!).Select(r => r.Servicio)
            .Should().Equal(ServicioExterno.LoTW, ServicioExterno.ClubLog);
    }
}
