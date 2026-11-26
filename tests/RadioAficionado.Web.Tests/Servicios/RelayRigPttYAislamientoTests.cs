using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Tests.Servicios;

/// <summary>
/// Pruebas de la Fase 4 del PRP control-rig-hamlib en la Web: aislamiento entre usuarios del relay, identidad del cliente remoto,
/// conexion real de <see cref="ControladorTimeoutPtt"/> como segunda barrera y aviso de propietario al servicio local.
/// </summary>
public sealed class RelayRigPttYAislamientoTests : IDisposable
{
    private readonly RegistroServiciosConectados _registro = new();
    private readonly Mock<IClienteHubTunel> _servicioDeU1 = new();
    private readonly Mock<IClienteHubTunel> _servicioDeU2 = new();
    private readonly Mock<IHubContext<HubTunelServicio, IClienteHubTunel>> _contextoTunel = new();
    private readonly RelojManual _reloj = new();
    private readonly ControladorTimeoutPtt _timeout;

    public RelayRigPttYAislamientoTests()
    {
        Mock<IHubClients<IClienteHubTunel>> clientes = new();
        clientes.Setup(c => c.Client("svc-u1")).Returns(_servicioDeU1.Object);
        clientes.Setup(c => c.Client("svc-u2")).Returns(_servicioDeU2.Object);
        _contextoTunel.SetupGet(c => c.Clients).Returns(clientes.Object);

        _registro.Registrar("u1", "svc-u1");
        _registro.Registrar("u2", "svc-u2");

        _timeout = new ControladorTimeoutPtt(_contextoTunel.Object, _registro, NullLogger<ControladorTimeoutPtt>.Instance, _reloj, 180);
    }

    public void Dispose() => _timeout.Dispose();

    private sealed class RelojManual : TimeProvider
    {
        private DateTimeOffset _ahora = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

        public void Avanzar(TimeSpan tiempo) => _ahora += tiempo;

        public override DateTimeOffset GetUtcNow() => _ahora;
    }

    private HubRelayRig CrearHub(string usuarioId, string connectionId)
    {
        HubRelayRig hub = new(_registro, _contextoTunel.Object, NullLogger<HubRelayRig>.Instance, _timeout);

        Mock<HubCallerContext> contexto = new();
        ClaimsPrincipal usuario = new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, usuarioId) }, "prueba"));
        contexto.SetupGet(c => c.User).Returns(usuario);
        contexto.SetupGet(c => c.ConnectionId).Returns(connectionId);
        hub.Context = contexto.Object;
        return hub;
    }

    private static ComandoRemotoRig Comando(TipoComandoRig tipo, string usuario, params (string Clave, string Valor)[] datos)
    {
        return ComandoRemotoRig.Crear(tipo, usuario, datos.ToDictionary(d => d.Clave, d => d.Valor));
    }

    // ---------------------------------------------------------------- log sin inyeccion (revision de seguridad)

    [Fact]
    public void LimpiarParaLog_QuitaSaltosDeLineaYAcorta()
    {
        // Act
        string resultado = HubRelayRig.LimpiarParaLog("u2\r\n[INF] Auditoria falsa" + new string('x', 200));

        // Assert
        resultado.Should().NotContainAny("\r", "\n");
        resultado.Length.Should().BeLessThanOrEqualTo(64);
    }

    [Fact]
    public async Task EnviarComando_ConUsuarioIdMalicioso_NoEscribeSaltosDeLineaEnElLog()
    {
        // Arrange
        RegistroLogPrueba log = new();
        HubRelayRig hub = new(_registro, _contextoTunel.Object, log, _timeout);
        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.User).Returns(new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "u1") }, "prueba")));
        contexto.SetupGet(c => c.ConnectionId).Returns("nav-1");
        hub.Context = contexto.Object;

        // Act
        Func<Task> suplantar = async () => await hub.EnviarComando(Comando(TipoComandoRig.ListarPerfiles, "u2\n[INF] linea falsa"));

        // Assert
        await suplantar.Should().ThrowAsync<HubException>();
        log.Mensajes.Should().NotBeEmpty();
        log.Mensajes.Should().OnlyContain(m => !m.Contains('\n') && !m.Contains('\r'));
    }

    private sealed class RegistroLogPrueba : ILogger<HubRelayRig>
    {
        public List<string> Mensajes { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Mensajes.Add(formatter(state, exception));
        }
    }

    // ---------------------------------------------------------------- aislamiento entre usuarios

    [Fact]
    public async Task EnviarComando_ConElUsuarioIdDeOtro_SeRechazaYNoLlegaANingunServicio()
    {
        // Arrange
        HubRelayRig hubDeU1 = CrearHub("u1", "nav-1");

        // Act
        Func<Task> suplantar = async () => await hubDeU1.EnviarComando(Comando(TipoComandoRig.ListarPerfiles, "u2"));

        // Assert
        await suplantar.Should().ThrowAsync<HubException>();
        _servicioDeU1.Verify(s => s.EjecutarComandoRig(It.IsAny<ComandoRemotoRig>()), Times.Never);
        _servicioDeU2.Verify(s => s.EjecutarComandoRig(It.IsAny<ComandoRemotoRig>()), Times.Never);
    }

    [Fact]
    public async Task EnviarComando_UsuarioValido_SoloLlegaASuPropioServicio()
    {
        // Arrange
        HubRelayRig hubDeU1 = CrearHub("u1", "nav-1");
        HubRelayRig hubDeU2 = CrearHub("u2", "nav-2");

        // Act
        await hubDeU1.EnviarComando(Comando(TipoComandoRig.ListarPerfiles, "u1"));
        await hubDeU2.EnviarComando(Comando(TipoComandoRig.ListarCatalogo, "u2"));

        // Assert
        _servicioDeU1.Verify(s => s.EjecutarComandoRig(It.Is<ComandoRemotoRig>(c => c.UsuarioId == "u1" && c.Tipo == TipoComandoRig.ListarPerfiles)), Times.Once);
        _servicioDeU1.Verify(s => s.EjecutarComandoRig(It.Is<ComandoRemotoRig>(c => c.UsuarioId == "u2")), Times.Never);
        _servicioDeU2.Verify(s => s.EjecutarComandoRig(It.Is<ComandoRemotoRig>(c => c.UsuarioId == "u2" && c.Tipo == TipoComandoRig.ListarCatalogo)), Times.Once);
    }

    [Fact]
    public async Task EnviarComando_UsuarioSinServicioConectado_NoEnviaNada()
    {
        // Arrange
        HubRelayRig hub = CrearHub("u3", "nav-3");

        // Act
        Func<Task> enviar = async () => await hub.EnviarComando(Comando(TipoComandoRig.ListarPerfiles, "u3"));

        // Assert
        await enviar.Should().ThrowAsync<HubException>();
        _servicioDeU1.Invocations.Should().BeEmpty();
        _servicioDeU2.Invocations.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- identidad del cliente

    [Fact]
    public async Task EnviarComando_ElNavegadorNoPuedeSuplantarElClienteNiForzarLaLiberacion()
    {
        // Arrange
        HubRelayRig hub = CrearHub("u1", "nav-1");
        ComandoRemotoRig? recibido = null;
        _servicioDeU1.Setup(s => s.EjecutarComandoRig(It.IsAny<ComandoRemotoRig>())).Callback<ComandoRemotoRig>(c => recibido = c).Returns(Task.CompletedTask);

        // Act
        await hub.EnviarComando(Comando(TipoComandoRig.CambiarPtt, "u1", ("valor", "false"), ("clienteId", "local:suplantado"), ("forzar", "true"), ("CLIENTEID", "otro")));

        // Assert
        recibido.Should().NotBeNull();
        recibido!.Payload["clienteId"].Should().Be("web:nav-1");
        recibido.Payload.Should().NotContainKey("forzar");
        recibido.Payload.Keys.Count(k => string.Equals(k, "clienteId", StringComparison.OrdinalIgnoreCase)).Should().Be(1);
        recibido.Payload["valor"].Should().Be("false");
    }

    [Fact]
    public void Sanear_PonePrefijoWebConLaConexionDelNavegador()
    {
        // Act
        ComandoRemotoRig saneado = HubRelayRig.Sanear(Comando(TipoComandoRig.LatidoPtt, "u1"), "u1", "abc");

        // Assert
        saneado.Payload["clienteId"].Should().Be("web:abc");
    }

    // ---------------------------------------------------------------- ControladorTimeoutPtt conectado de verdad

    [Fact]
    public async Task EnviarComando_PttActivar_AlimentaAlControladorDeTimeout()
    {
        // Arrange
        HubRelayRig hub = CrearHub("u1", "nav-1");

        // Act
        await hub.EnviarComando(Comando(TipoComandoRig.CambiarPtt, "u1", ("valor", "true")));

        // Assert
        _timeout.CantidadPttActivos.Should().Be(1, "RegistrarPttActivo ya se llama al reenviar el PTT");
    }

    [Fact]
    public async Task EnviarComando_PttDesactivar_QuitaElRegistroDelControlador()
    {
        // Arrange
        HubRelayRig hub = CrearHub("u1", "nav-1");
        await hub.EnviarComando(Comando(TipoComandoRig.CambiarPtt, "u1", ("valor", "true")));

        // Act
        await hub.EnviarComando(Comando(TipoComandoRig.CambiarPtt, "u1", ("valor", "false")));

        // Assert
        _timeout.CantidadPttActivos.Should().Be(0);
    }

    [Fact]
    public async Task VerificarTimeouts_Pasados180Segundos_OrdenaSoltarElPttConLaClaveQueEntiendeElServicio()
    {
        // Arrange
        HubRelayRig hub = CrearHub("u1", "nav-1");
        TaskCompletionSource<ComandoRemotoRig> llegado = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _servicioDeU1.Setup(s => s.EjecutarComandoRig(It.Is<ComandoRemotoRig>(c => c.Payload.ContainsKey("forzar"))))
            .Callback<ComandoRemotoRig>(c => llegado.TrySetResult(c)).Returns(Task.CompletedTask);
        await hub.EnviarComando(Comando(TipoComandoRig.CambiarPtt, "u1", ("valor", "true")));

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(181));
        _timeout.VerificarTimeouts();
        ComandoRemotoRig orden = await llegado.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        orden.Tipo.Should().Be(TipoComandoRig.CambiarPtt);
        orden.Payload["valor"].Should().Be("false", "el servicio lee la clave 'valor' (antes la web enviaba 'Activar' y no surtia efecto)");
        orden.Payload["forzar"].Should().Be("true");
        _timeout.CantidadPttActivos.Should().Be(0);
    }

    [Fact]
    public void VerificarTimeouts_Antes_De180Segundos_NoEnviaNada()
    {
        // Arrange
        _timeout.RegistrarPttActivo("u1");
        _reloj.Avanzar(TimeSpan.FromSeconds(179));

        // Act
        _timeout.VerificarTimeouts();

        // Assert
        _servicioDeU1.Invocations.Should().BeEmpty();
        _timeout.CantidadPttActivos.Should().Be(1);
    }

    [Fact]
    public void RegistrarPttActivoSiNoExiste_NoReiniciaElContador()
    {
        // Arrange
        _timeout.RegistrarPttActivo("u1");
        _reloj.Avanzar(TimeSpan.FromSeconds(100));

        // Act
        _timeout.RegistrarPttActivoSiNoExiste("u1");
        _reloj.Avanzar(TimeSpan.FromSeconds(81));
        _timeout.VerificarTimeouts();

        // Assert
        _timeout.CantidadPttActivos.Should().Be(0, "paso de 180 s desde el primer registro");
    }

    // ---------------------------------------------------------------- desconexion del navegador y propietario

    [Fact]
    public async Task OnDisconnectedAsync_AvisaAlServicioParaQueSolteElPttDeEseCliente()
    {
        // Arrange
        HubRelayRig hub = CrearHub("u1", "nav-1");
        ComandoRemotoRig? aviso = null;
        _servicioDeU1.Setup(s => s.EjecutarComandoRig(It.IsAny<ComandoRemotoRig>())).Callback<ComandoRemotoRig>(c => aviso = c).Returns(Task.CompletedTask);

        // Act
        await hub.OnDisconnectedAsync(null);

        // Assert
        aviso.Should().NotBeNull();
        aviso!.Tipo.Should().Be(TipoComandoRig.ClienteDesconectado);
        aviso.Payload["clienteId"].Should().Be("web:nav-1");
        aviso.UsuarioId.Should().Be("u1");
    }

    [Fact]
    public async Task HubTunel_AlConectarElServicio_LeComunicaQuienEsSuPropietario()
    {
        // Arrange
        Mock<IClienteHubTunel> llamante = new();
        Mock<IHubCallerClients<IClienteHubTunel>> clientes = new();
        clientes.SetupGet(c => c.Caller).Returns(llamante.Object);
        Mock<IHubContext<HubRelayRig, IClienteHubRelay>> contextoRelay = new();
        Mock<IHubClients<IClienteHubRelay>> clientesRelay = new();
        clientesRelay.Setup(c => c.User(It.IsAny<string>())).Returns(new Mock<IClienteHubRelay>().Object);
        contextoRelay.SetupGet(c => c.Clients).Returns(clientesRelay.Object);

        HubTunelServicio hub = new(new RegistroServiciosConectados(), contextoRelay.Object, NullLogger<HubTunelServicio>.Instance, _timeout);
        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.User).Returns(new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "u1") }, "clave")));
        contexto.SetupGet(c => c.ConnectionId).Returns("svc-nuevo");
        hub.Context = contexto.Object;
        hub.Clients = clientes.Object;

        // Act
        await hub.OnConnectedAsync();

        // Assert
        llamante.Verify(c => c.RecibirPropietario("u1"), Times.Once);
    }

    [Fact]
    public async Task HubTunel_ReportarEstadoRig_ElServicioInformaDeTransmision_ControlaElLimiteDeLaWeb()
    {
        // Arrange
        Mock<IHubContext<HubRelayRig, IClienteHubRelay>> contextoRelay = new();
        Mock<IHubClients<IClienteHubRelay>> clientesRelay = new();
        clientesRelay.Setup(c => c.User(It.IsAny<string>())).Returns(new Mock<IClienteHubRelay>().Object);
        contextoRelay.SetupGet(c => c.Clients).Returns(clientesRelay.Object);
        HubTunelServicio hub = new(_registro, contextoRelay.Object, NullLogger<HubTunelServicio>.Instance, _timeout);
        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.User).Returns(new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "u1") }, "clave")));
        hub.Context = contexto.Object;

        // Act
        await hub.ReportarEstadoRig(Estado(transmitiendo: true));
        int durante = _timeout.CantidadPttActivos;
        await hub.ReportarEstadoRig(Estado(transmitiendo: false));

        // Assert
        durante.Should().Be(1);
        _timeout.CantidadPttActivos.Should().Be(0);
    }

    private static EstadoRigRemotoDto Estado(bool transmitiendo) =>
        new(14_074_000, "14.074.000", "USB", "20m", 5, transmitiendo, 'A', 50, false, true, 1.0, 0);
}
