using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Moq;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Hubs;
using RadioAficionado.Servicio.Seguridad;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Pruebas de la Fase 4 en el hub local: el PTT de las pantallas locales pasa por el arbitro, y la aprobacion de perfiles exige
/// conexion de loopback Y token de sesion local.
/// </summary>
public sealed class HubRigPttYAprobacionLocalTests : IAsyncDisposable
{
    private readonly TiempoFalsoPtt _reloj = new();
    private readonly CoordinadorPtt _coordinador;
    private readonly EntornoConexionRig _entorno;
    private readonly ServicioEstadoOperacion _estado;
    private readonly ServicioTokenSesionLocal _token = new();

    public HubRigPttYAprobacionLocalTests()
    {
        _coordinador = new CoordinadorPtt(_reloj);
        _entorno = new EntornoConexionRig(_coordinador);
        _estado = new ServicioEstadoOperacion(
            new Mock<IAudioPipeline>().Object,
            new Mock<IServicioWaterfall>().Object,
            new Mock<ILogger<ServicioEstadoOperacion>>().Object,
            _entorno.Servicio);
    }

    public async ValueTask DisposeAsync()
    {
        _coordinador.Dispose();
        await _entorno.DisposeAsync();
    }

    private HubRig CrearHub(string connectionId, IPAddress? origen = null, bool conValidador = true)
    {
        HubRig hub = new(_estado, conValidador ? _token : null);

        DefaultHttpContext http = new();
        http.Connection.RemoteIpAddress = origen ?? IPAddress.Loopback;
        FeatureCollection caracteristicas = new();
        caracteristicas.Set<IHttpContextFeature>(new FeatureHttpContext(http));

        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.Features).Returns(caracteristicas);
        contexto.SetupGet(c => c.ConnectionAborted).Returns(CancellationToken.None);
        contexto.SetupGet(c => c.ConnectionId).Returns(connectionId);
        hub.Context = contexto.Object;

        Mock<IClienteHubRig> cliente = new();
        Mock<IHubCallerClients<IClienteHubRig>> clientes = new();
        clientes.SetupGet(c => c.All).Returns(cliente.Object);
        clientes.SetupGet(c => c.Caller).Returns(cliente.Object);
        hub.Clients = clientes.Object;
        return hub;
    }

    private sealed class FeatureHttpContext : IHttpContextFeature
    {
        public FeatureHttpContext(HttpContext contexto) => HttpContext = contexto;

        public HttpContext HttpContext { get; set; }
    }

    private async Task ConectarRadioAsync()
    {
        PerfilRadio perfil = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("HF"));
        (await _estado.ActivarPerfilAsync(perfil.Id)).Exito.Should().BeTrue();
    }

    // ---------------------------------------------------------------- PTT por el arbitro

    [Fact]
    public async Task CambiarPtt_PantallaLocal_PasaPorElCoordinadorConSuConexionComoCliente()
    {
        // Arrange
        await ConectarRadioAsync();
        HubRig hub = CrearHub("conexion-a");

        // Act
        await hub.CambiarPtt(true);

        // Assert
        _coordinador.Titular.Should().Be("local:conexion-a");
    }

    [Fact]
    public async Task CambiarPtt_SegundaPantallaMientrasOtraTransmite_RecibeRechazoExplicado()
    {
        // Arrange
        await ConectarRadioAsync();
        HubRig primera = CrearHub("conexion-a");
        HubRig segunda = CrearHub("conexion-b");
        await primera.CambiarPtt(true);

        // Act
        Func<Task> pedir = async () => await segunda.CambiarPtt(true);

        // Assert
        await pedir.Should().ThrowAsync<HubException>().WithMessage("*otro cliente*");
        _coordinador.Titular.Should().Be("local:conexion-a");
    }

    [Fact]
    public async Task CambiarPtt_ConUnClienteRemotoTransmitiendo_LaPantallaLocalNoPuedeQuitarloNiPonerlo()
    {
        // Arrange
        await ConectarRadioAsync();
        await _coordinador.ActivarAsync("web:nav-1", true);
        HubRig local = CrearHub("conexion-a");

        // Act
        Func<Task> pedir = async () => await local.CambiarPtt(true);
        Func<Task> soltar = async () => await local.CambiarPtt(false);

        // Assert
        await pedir.Should().ThrowAsync<HubException>();
        await soltar.Should().ThrowAsync<HubException>();
        _coordinador.Titular.Should().Be("web:nav-1");
    }

    [Fact]
    public async Task OnDisconnectedAsync_LaPantallaQueTransmitia_LiberaElPtt()
    {
        // Arrange
        await ConectarRadioAsync();
        HubRig hub = CrearHub("conexion-a");
        await hub.CambiarPtt(true);

        // Act
        await hub.OnDisconnectedAsync(null);

        // Assert
        _coordinador.Titular.Should().BeNull();
        _estado.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task OnDisconnectedAsync_PantallaQueNoTransmitiaMientrasUnRemotoTransmite_NoMarcaRecepcion()
    {
        // Arrange (hallazgo de seguridad: cerrar una pagina local no debe borrar el estado "transmitiendo" de otro cliente)
        await ConectarRadioAsync();
        await _coordinador.ActivarAsync("web:nav-1", true);
        HubRig local = CrearHub("conexion-a");

        // Act
        await local.OnDisconnectedAsync(null);

        // Assert
        _coordinador.Titular.Should().Be("web:nav-1");
        _estado.Transmitiendo.Should().BeTrue();
    }

    [Fact]
    public async Task CambiarPtt_PantallaLocal_RespetaElLimiteDe180Segundos()
    {
        // Arrange
        await ConectarRadioAsync();
        HubRig hub = CrearHub("conexion-a");
        await hub.CambiarPtt(true);

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(181));
        await _coordinador.VigilarAsync();

        // Assert
        _coordinador.Titular.Should().BeNull();
    }

    // ---------------------------------------------------------------- modo con banda lateral (clientes Escritorio y web)

    [Theory]
    [InlineData("USB")]
    [InlineData("LSB")]
    [InlineData("usb")]
    public async Task CambiarModo_ConBandaLateral_LlegaAlRadioComoSsb(string modo)
    {
        // Arrange
        await ConectarRadioAsync();

        // Act
        await _estado.CambiarModoAsync(modo);

        // Assert
        _entorno.Fabrica.Creados.First().Control.Llamadas.Should().Contain("MODO SSB");
    }

    [Fact]
    public async Task CambiarModo_ModoDesconocido_NoLlegaAlRadio()
    {
        // Arrange
        await ConectarRadioAsync();

        // Act
        await _estado.CambiarModoAsync("INVENTADO");

        // Assert
        _entorno.Fabrica.Creados.First().Control.Llamadas.Should().NotContain(l => l.StartsWith("MODO"));
    }

    // ---------------------------------------------------------------- aprobacion local con token

    [Fact]
    public async Task AprobarPerfil_SinToken_SeRechazaYElPerfilSigueSiendoPendiente()
    {
        // Arrange
        HubRig hub = CrearHub("c");
        PerfilRadio pendiente = (await _entorno.Servicio.GuardarPerfilAsync(EntornoConexionRig.PerfilHamlib(), esLocal: false)).Perfil!;

        // Act
        Func<Task> sinToken = async () => await hub.AprobarPerfil(pendiente.Id);
        Func<Task> tokenVacio = async () => await hub.AprobarPerfil(pendiente.Id, "");
        Func<Task> tokenFalso = async () => await hub.AprobarPerfil(pendiente.Id, "token-inventado");

        // Assert
        await sinToken.Should().ThrowAsync<HubException>().WithMessage("*token*");
        await tokenVacio.Should().ThrowAsync<HubException>();
        await tokenFalso.Should().ThrowAsync<HubException>();
        (await _entorno.Repositorio.ObtenerAsync(pendiente.Id))!.EsActivable.Should().BeFalse();
    }

    [Fact]
    public async Task AprobarPerfil_ConTokenValidoPeroDesdeFueraDelEquipo_SeRechaza()
    {
        // Arrange
        HubRig hub = CrearHub("c", IPAddress.Parse("203.0.113.9"));
        PerfilRadio pendiente = (await _entorno.Servicio.GuardarPerfilAsync(EntornoConexionRig.PerfilHamlib(), esLocal: false)).Perfil!;

        // Act
        Func<Task> aprobar = async () => await hub.AprobarPerfil(pendiente.Id, _token.Token);

        // Assert
        await aprobar.Should().ThrowAsync<HubException>().WithMessage("*propio equipo*");
        (await _entorno.Repositorio.ObtenerAsync(pendiente.Id))!.EsActivable.Should().BeFalse();
    }

    [Fact]
    public async Task AprobarPerfil_ConTokenValidoEnLoopback_LoDejaActivable()
    {
        // Arrange
        HubRig hub = CrearHub("c");
        PerfilRadio pendiente = (await _entorno.Servicio.GuardarPerfilAsync(EntornoConexionRig.PerfilHamlib(), esLocal: false)).Perfil!;

        // Act
        string resultado = await hub.AprobarPerfil(pendiente.Id, _token.Token);

        // Assert
        resultado.Should().Be("Hecho");
        (await _entorno.Repositorio.ObtenerAsync(pendiente.Id))!.EsActivable.Should().BeTrue();
    }

    [Fact]
    public async Task AprobarPerfil_SinValidadorConfigurado_SeRechazaSiempre()
    {
        // Arrange
        HubRig hub = CrearHub("c", conValidador: false);
        PerfilRadio pendiente = (await _entorno.Servicio.GuardarPerfilAsync(EntornoConexionRig.PerfilHamlib(), esLocal: false)).Perfil!;

        // Act
        Func<Task> aprobar = async () => await hub.AprobarPerfil(pendiente.Id, _token.Token);

        // Assert
        await aprobar.Should().ThrowAsync<HubException>();
    }

    // ---------------------------------------------------------------- token de sesion

    [Fact]
    public void ServicioTokenSesionLocal_GeneraTokensDistintosYDeAlMenos43Caracteres()
    {
        // Act
        ServicioTokenSesionLocal a = new();
        ServicioTokenSesionLocal b = new();

        // Assert
        a.Token.Should().NotBe(b.Token);
        a.Token.Length.Should().BeGreaterThanOrEqualTo(43, "32 bytes en base64 sin relleno");
        a.Token.Should().MatchRegex("^[A-Za-z0-9_-]+$");
    }

    [Theory]
    [InlineData(null, "control", false)]
    [InlineData("", "control", false)]
    [InlineData("otro", "control", false)]
    public void Validar_TokenIncorrecto_NoConcedeNada(string? token, string permiso, bool esperado)
    {
        new ServicioTokenSesionLocal().Validar(token, permiso).Should().Be(esperado);
    }

    [Fact]
    public void Validar_TokenCorrectoPeroOtroPermiso_NoConcede()
    {
        // Arrange
        ServicioTokenSesionLocal servicio = new();

        // Assert
        servicio.Validar(servicio.Token, "control").Should().BeTrue();
        servicio.Validar(servicio.Token, "emergencias").Should().BeFalse();
        servicio.Validar(servicio.Token, "").Should().BeFalse();
    }
}
