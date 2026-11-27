using System.Diagnostics;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Tests.Servicios;

/// <summary>El relay de SDR solo enruta: valida longitudes, limita comandos y aisla a los invitados de cada propietario.</summary>
public sealed class RelaySdrInvitadosTests
{
    private readonly RegistroServiciosConectados _registro = new();
    private readonly RegistroInvitadosSdr _invitados = new();
    private readonly Mock<IClienteHubTunel> _servicio = new();
    private readonly Mock<IHubContext<HubTunelServicio, IClienteHubTunel>> _contextoTunel = new();
    private readonly Mock<IClienteHubRelaySdr> _navegador = new();

    public RelaySdrInvitadosTests()
    {
        Mock<IHubClients<IClienteHubTunel>> clientes = new();
        clientes.Setup(c => c.Client("svc-dueno")).Returns(_servicio.Object);
        _contextoTunel.SetupGet(c => c.Clients).Returns(clientes.Object);
        _registro.Registrar("dueno", "svc-dueno");
    }

    private HubRelaySdr CrearHub(string conexion)
    {
        HubRelaySdr hub = new(_invitados, _registro, _contextoTunel.Object, NullLogger<HubRelaySdr>.Instance);
        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.User).Returns(new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "invitado") }, "prueba")));
        contexto.SetupGet(c => c.ConnectionId).Returns(conexion);
        hub.Context = contexto.Object;
        Mock<IHubCallerClients<IClienteHubRelaySdr>> clientes = new();
        clientes.SetupGet(c => c.Caller).Returns(_navegador.Object);
        hub.Clients = clientes.Object;
        return hub;
    }

    [Fact]
    public async Task Unirse_ConDatosValidos_ReenviaLaUnionAlServicioDelPropietario()
    {
        // Arrange
        HubRelaySdr hub = CrearHub("nav-1");

        // Act
        await hub.Unirse("dueno", "token-abc", true);

        // Assert
        _servicio.Verify(s => s.UnirseSdr(It.Is<UnirseSdrDto>(u => u.IdConexion == "nav-1" && u.Token == "token-abc" && u.BajaTasa)), Times.Once);
        _invitados.PropietarioDe("nav-1").Should().Be("dueno");
    }

    [Theory]
    [InlineData("", "t")]
    [InlineData("dueno", "")]
    public async Task Unirse_ConDatosVacios_Da400SinTocarElServicio(string propietario, string token)
    {
        // Arrange
        HubRelaySdr hub = CrearHub("nav-1");

        // Act
        await hub.Unirse(propietario, token);

        // Assert
        _navegador.Verify(n => n.Resultado(It.Is<ResultadoSdrDto>(r => r.Codigo == 400)), Times.Once);
        _servicio.Verify(s => s.UnirseSdr(It.IsAny<UnirseSdrDto>()), Times.Never);
    }

    [Fact]
    public async Task Unirse_ConUnTokenDemasiadoLargo_Da400()
    {
        // Arrange
        HubRelaySdr hub = CrearHub("nav-1");

        // Act
        await hub.Unirse("dueno", new string('x', HubRelaySdr.LongitudMaximaToken + 1));

        // Assert
        _navegador.Verify(n => n.Resultado(It.Is<ResultadoSdrDto>(r => r.Codigo == 400)), Times.Once);
    }

    [Fact]
    public async Task Unirse_SinEstacionConectada_Da503EstacionNoDisponible()
    {
        // Arrange
        HubRelaySdr hub = CrearHub("nav-1");

        // Act
        await hub.Unirse("otro-dueno-sin-servicio", "token");

        // Assert
        _navegador.Verify(n => n.Resultado(It.Is<ResultadoSdrDto>(r => r.Codigo == 503 && r.Mensaje.Contains("no disponible"))), Times.Once);
    }

    [Fact]
    public async Task EnviarComando_SinHaberseUnido_Da401()
    {
        // Arrange
        HubRelaySdr hub = CrearHub("nav-9");

        // Act
        await hub.EnviarComando("s1", "volumen", 0);

        // Assert
        _navegador.Verify(n => n.Resultado(It.Is<ResultadoSdrDto>(r => r.Codigo == 401)), Times.Once);
        _servicio.Verify(s => s.ComandoSdr(It.IsAny<ComandoSdrDto>()), Times.Never);
    }

    [Fact]
    public async Task EnviarComando_ReenviaAlServicio_YLimitaMasDe20PorSegundo()
    {
        // Arrange
        HubRelaySdr hub = CrearHub("nav-1");
        await hub.Unirse("dueno", "token");

        // Act
        for (int i = 0; i < 25; i++)
        {
            await hub.EnviarComando("s1", "volumen", 0);
        }

        // Assert
        _servicio.Verify(s => s.ComandoSdr(It.Is<ComandoSdrDto>(c => c.IdConexion == "nav-1" && c.Comando == "volumen")), Times.Exactly(20));
        _navegador.Verify(n => n.Resultado(It.Is<ResultadoSdrDto>(r => r.Codigo == 429)), Times.Exactly(5));
    }

    [Fact]
    public async Task EnviarComando_ConComandoLargoOSesionVacia_Da400()
    {
        // Arrange
        HubRelaySdr hub = CrearHub("nav-1");
        await hub.Unirse("dueno", "token");

        // Act
        await hub.EnviarComando("s1", new string('c', HubRelaySdr.LongitudMaximaComando + 1));
        await hub.EnviarComando(string.Empty, "volumen");

        // Assert
        _navegador.Verify(n => n.Resultado(It.Is<ResultadoSdrDto>(r => r.Codigo == 400)), Times.Exactly(2));
        _servicio.Verify(s => s.ComandoSdr(It.IsAny<ComandoSdrDto>()), Times.Never);
    }

    [Fact]
    public async Task Unirse_AOtroPropietario_AvisaDeLaSalidaAlAnterior()
    {
        // Arrange
        Mock<IClienteHubTunel> otroServicio = new();
        Mock<IHubClients<IClienteHubTunel>> clientes = new();
        clientes.Setup(c => c.Client("svc-dueno")).Returns(_servicio.Object);
        clientes.Setup(c => c.Client("svc-otro")).Returns(otroServicio.Object);
        _contextoTunel.SetupGet(c => c.Clients).Returns(clientes.Object);
        _registro.Registrar("otro", "svc-otro");
        HubRelaySdr hub = CrearHub("nav-1");
        await hub.Unirse("dueno", "token-a");

        // Act
        await hub.Unirse("otro", "token-b");

        // Assert
        _servicio.Verify(s => s.SalirSdr("nav-1"), Times.Once);
        otroServicio.Verify(s => s.UnirseSdr(It.Is<UnirseSdrDto>(u => u.IdConexion == "nav-1" && u.Token == "token-b")), Times.Once);
    }

    [Fact]
    public async Task Salir_AvisaAlServicioYOlvidaLaConexion()
    {
        // Arrange
        HubRelaySdr hub = CrearHub("nav-1");
        await hub.Unirse("dueno", "token");

        // Act
        await hub.Salir();

        // Assert
        _servicio.Verify(s => s.SalirSdr("nav-1"), Times.Once);
        _invitados.PropietarioDe("nav-1").Should().BeNull();
    }

    [Fact]
    public void Registro_SoloReconoceComoPropiosALosInvitadosDeCadaPropietario()
    {
        // Arrange
        _invitados.Registrar("nav-1", "dueno");
        _invitados.Registrar("nav-2", "otro");

        // Act / Assert
        _invitados.EsDe("nav-1", "dueno").Should().BeTrue();
        _invitados.EsDe("nav-2", "dueno").Should().BeFalse();
        _invitados.EsDe("nav-desconocido", "dueno").Should().BeFalse();
    }

    [Fact]
    public void Registro_AdmitirComando_CuentaPorVentanaDeUnSegundo()
    {
        // Arrange
        _invitados.Registrar("nav-1", "dueno");
        long t = Stopwatch.GetTimestamp();

        // Act
        int admitidos = Enumerable.Range(0, 30).Count(_ => _invitados.AdmitirComando("nav-1", 20, t));
        bool pasado = _invitados.AdmitirComando("nav-1", 20, t + Stopwatch.Frequency + 1);

        // Assert
        admitidos.Should().Be(20);
        pasado.Should().BeTrue();
    }
}
