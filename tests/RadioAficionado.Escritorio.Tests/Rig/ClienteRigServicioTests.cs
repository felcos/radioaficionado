using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Escritorio.Rig;

namespace RadioAficionado.Escritorio.Tests.Rig;

/// <summary>Pruebas de <see cref="ClienteRigServicio"/> con una conexion de hub simulada (sin SignalR ni Servicio real).</summary>
[Collection("IdiomaEscritorio")]
public sealed class ClienteRigServicioTests
{
    private readonly ConexionHubFalsa _hub = new();
    private readonly LocalizadorFalso _localizador = new();
    private readonly ClienteRigServicio _cliente;

    public ClienteRigServicioTests()
    {
        _cliente = new ClienteRigServicio(_hub, _localizador);
    }

    private static EstadoRigServicioDto Estado(string modo = "USB", bool transmitiendo = false) =>
        new(14_074_000, "14.074.000", modo, "20m", 7, 50.0, transmitiendo, 'B', 40.0, true, 1.5, 12.0);

    private static EstadoControlRigServicioDto Control(bool conectado, bool respaldo = false, Guid? perfil = null) =>
        new(conectado ? "Conectado" : "Desconectado", conectado, respaldo, "Funcionando", false, perfil, "codigo", "mensaje");

    // ---------------------------------------------------------------- estado

    [Fact]
    public async Task ObtenerEstadoAsync_ConvierteElEstadoDelHubAlDelDominio()
    {
        // Arrange
        _hub.Conectada = true;
        _hub.Responder("ObtenerEstado", _ => Estado("USB", transmitiendo: true));

        // Act
        EstadoRig estado = await _cliente.ObtenerEstadoAsync();

        // Assert
        estado.Frecuencia.Hz.Should().Be(14_074_000);
        estado.Modo.Should().Be(ModoOperacion.SSB);
        estado.SubModo.Should().Be(SubModoOperacion.USB);
        estado.Transmitiendo.Should().BeTrue();
        estado.VfoActivo.Should().Be('B');
        estado.NivelSenal.Should().Be(7);
        estado.PotenciaVatios.Should().Be(40.0);
        estado.SplitActivo.Should().BeTrue();
        estado.Swr.Should().Be(1.5);
        estado.Alc.Should().Be(12.0);
    }

    [Theory]
    [InlineData("USB", ModoOperacion.SSB, SubModoOperacion.USB)]
    [InlineData("LSB", ModoOperacion.SSB, SubModoOperacion.LSB)]
    [InlineData("FT8", ModoOperacion.FT8, null)]
    [InlineData("CW", ModoOperacion.CW, null)]
    [InlineData("", ModoOperacion.SSB, SubModoOperacion.USB)]
    [InlineData("7", ModoOperacion.SSB, SubModoOperacion.USB)]
    public void ConvertirModo_TextoDelServicio_DevuelveModoYSubmodo(string texto, ModoOperacion modo, SubModoOperacion? subModo)
    {
        // Act
        (ModoOperacion resultadoModo, SubModoOperacion? resultadoSub) = ClienteRigServicio.ConvertirModo(texto);

        // Assert
        resultadoModo.Should().Be(modo);
        resultadoSub.Should().Be(subModo);
    }

    [Fact]
    public void EstadoRecibido_DelHub_DisparaEstadoCambiado()
    {
        // Arrange
        EstadoRig? recibido = null;
        _cliente.EstadoCambiado += (_, e) => recibido = e;

        // Act
        _hub.EmitirEstado(Estado("FT8"));

        // Assert
        recibido.Should().NotBeNull();
        recibido!.Modo.Should().Be(ModoOperacion.FT8);
    }

    [Fact]
    public void EstadoRecibido_SiUnSuscriptorFalla_NoSePropaga()
    {
        // Arrange
        _cliente.EstadoCambiado += (_, _) => throw new InvalidOperationException("fallo del suscriptor");

        // Act
        Action emitir = () => _hub.EmitirEstado(Estado());

        // Assert
        emitir.Should().NotThrow();
    }

    // ---------------------------------------------------------------- ordenes

    [Fact]
    public async Task CambiarFrecuenciaYModo_EnvianLasOrdenesDelHub()
    {
        // Act
        await _cliente.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(7_074_000));
        await _cliente.CambiarModoAsync(ModoOperacion.FT8);
        await _cliente.CambiarVfoAsync('B');

        // Assert
        _hub.Llamadas.Should().Contain(l => l.Metodo == "CambiarFrecuencia" && (long)l.Argumentos[0]! == 7_074_000);
        _hub.Llamadas.Should().Contain(l => l.Metodo == "CambiarModo" && (string)l.Argumentos[0]! == "FT8");
        _hub.Llamadas.Should().Contain(l => l.Metodo == "CambiarVfo");
    }

    [Fact]
    public async Task CambiarPttAsync_ElServicioLoRechazaPorOtroCliente_LanzaConElMotivoExplicado()
    {
        // Arrange
        _hub.Responder("CambiarPtt", _ => throw new InvalidOperationException("El PTT lo mantiene otro cliente (web). Espere a que lo suelte."));

        // Act
        Func<Task> pedir = async () => await _cliente.CambiarPttAsync(true);

        // Assert
        await pedir.Should().ThrowAsync<InvalidOperationException>().WithMessage("*otro cliente*");
    }

    [Fact]
    public async Task CambiarPttAsync_Concedido_EnviaLaOrden()
    {
        // Act
        await _cliente.CambiarPttAsync(true);

        // Assert
        _hub.Llamadas.Should().ContainSingle(l => l.Metodo == "CambiarPtt" && (bool)l.Argumentos[0]! == true);
    }

    [Fact]
    public async Task OrdenesQueElServicioNoExpone_LanzanNotSupportedConMensajeClaro()
    {
        // Act
        Func<Task> potencia = async () => await _cliente.CambiarPotenciaAsync(50);
        Func<Task> split = async () => await _cliente.ActivarSplitAsync(true);
        Func<Task> vfoB = async () => await _cliente.CambiarFrecuenciaVfoBAsync(Frecuencia.DesdeHz(7_000_000));
        Func<Task> dtr = async () => await _cliente.CambiarPttDtrAsync(true);
        Func<Task> rts = async () => await _cliente.CambiarPttRtsAsync(true);

        // Assert
        await potencia.Should().ThrowAsync<NotSupportedException>();
        await split.Should().ThrowAsync<NotSupportedException>().WithMessage("*perfil*");
        await vfoB.Should().ThrowAsync<NotSupportedException>();
        await dtr.Should().ThrowAsync<NotSupportedException>();
        await rts.Should().ThrowAsync<NotSupportedException>();
        _hub.Llamadas.Should().BeEmpty("no llega nada al Servicio");
    }

    // ---------------------------------------------------------------- conexion

    [Fact]
    public async Task ConectarAsync_ServicioDisponible_AbreElHubYLeeElEstadoDelControl()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        _hub.Responder("ObtenerEstadoControlRig", _ => Control(true, perfil: id));
        _hub.Responder("ListarPerfiles", _ => (IReadOnlyList<PerfilRadio>)new List<PerfilRadio> { PerfilesDePrueba.Aprobado("HF") with { Id = id } });

        // Act
        await _cliente.ConectarAsync();

        // Assert
        _localizador.Llamadas.Should().Be(1);
        _hub.Inicios.Should().Be(1);
        _cliente.EstaConectado.Should().BeTrue();
        _cliente.ModeloRadio.Should().Be("Yaesu FT-891");
    }

    [Fact]
    public async Task ConectarAsync_ElServicioNoEstaDisponible_LanzaConElMensajeQueExplicaComoIniciarloYNoAbreElHub()
    {
        // Arrange
        _localizador.Resultado = new ResultadoLocalizacionServicio(false, false, "servicio_no_encontrado", "Inicia el Servicio a mano.");

        // Act
        Func<Task> conectar = async () => await _cliente.ConectarAsync();

        // Assert
        await conectar.Should().ThrowAsync<InvalidOperationException>().WithMessage("Inicia el Servicio a mano.");
        _hub.Inicios.Should().Be(0);
        _cliente.EstaConectado.Should().BeFalse();
    }

    [Fact]
    public async Task ConectarAsync_ElHubFalla_LanzaInvalidOperationConElMotivo()
    {
        // Arrange
        _hub.FalloAlIniciar = new HttpRequestException("conexion rechazada");

        // Act
        Func<Task> conectar = async () => await _cliente.ConectarAsync();

        // Assert
        await conectar.Should().ThrowAsync<InvalidOperationException>().WithMessage("*conexion rechazada*");
    }

    [Fact]
    public async Task ActivarPerfilAsync_Exito_MarcaElRadioConectadoYElModoRespaldo()
    {
        // Arrange
        Guid id = Guid.NewGuid();
        _hub.Conectada = true;
        _hub.Responder("ActivarPerfil", _ => new ResultadoActivacionServicioDto(true, "Hecho", "conectado_respaldo", "Modo respaldo", true));
        _hub.Responder("ListarPerfiles", _ => (IReadOnlyList<PerfilRadio>)new List<PerfilRadio> { PerfilesDePrueba.Aprobado("Respaldo") with { Id = id } });

        // Act
        ResultadoActivacionServicioDto resultado = await _cliente.ActivarPerfilAsync(id, confirmado: false);

        // Assert
        resultado.Exito.Should().BeTrue();
        _cliente.EstaConectado.Should().BeTrue();
        _cliente.ModoRespaldo.Should().BeTrue();
        _hub.Llamadas.First(l => l.Metodo == "ActivarPerfil").Argumentos.Should().Equal(id, false);
    }

    [Fact]
    public async Task ActivarPerfilAsync_Fallo_NoDejaElRadioConectado()
    {
        // Arrange
        _hub.Conectada = true;
        _hub.Responder("ActivarPerfil", _ => new ResultadoActivacionServicioDto(false, "Pendiente", "perfil_pendiente", "Pendiente", false));

        // Act
        await _cliente.ActivarPerfilAsync(Guid.NewGuid());

        // Assert
        _cliente.EstaConectado.Should().BeFalse();
    }

    [Fact]
    public async Task DesconectarAsync_DesconectaElRadioPeroNoElHub()
    {
        // Arrange
        _hub.Conectada = true;
        _hub.Responder("ActivarPerfil", _ => new ResultadoActivacionServicioDto(true, "Hecho", "ok", "ok", false));
        _hub.Responder("ListarPerfiles", _ => (IReadOnlyList<PerfilRadio>)new List<PerfilRadio>());
        await _cliente.ActivarPerfilAsync(Guid.NewGuid());

        // Act
        await _cliente.DesconectarAsync();

        // Assert
        _hub.Llamadas.Should().Contain(l => l.Metodo == "DesconectarRig");
        _cliente.EstaConectado.Should().BeFalse();
        _hub.Conectada.Should().BeTrue();
    }

    [Fact]
    public async Task RadioCambiado_ElServicioDesconectaElRadio_ElClienteLoRefleja()
    {
        // Arrange
        _hub.Conectada = true;
        _hub.Responder("ActivarPerfil", _ => new ResultadoActivacionServicioDto(true, "Hecho", "ok", "ok", false));
        _hub.Responder("ListarPerfiles", _ => (IReadOnlyList<PerfilRadio>)new List<PerfilRadio>());
        await _cliente.ActivarPerfilAsync(Guid.NewGuid());
        bool? aviso = null;
        _cliente.RadioCambiado += (conectado, _) => aviso = conectado;

        // Act
        _hub.EmitirRadio(false, "Desconectado");

        // Assert
        _cliente.EstaConectado.Should().BeFalse();
        aviso.Should().BeFalse();
    }

    [Fact]
    public async Task HubCambiado_AlRecuperarLaConexion_VuelveALeerElEstadoDelControl()
    {
        // Arrange
        _hub.Conectada = true;
        _hub.Responder("ObtenerEstadoControlRig", _ => Control(true));

        // Act
        _hub.EmitirHub(false);
        _hub.EmitirHub(true);
        for (int i = 0; i < 100 && !_cliente.EstaConectado; i++)
        {
            await Task.Delay(20);
        }

        // Assert
        _cliente.EstaConectado.Should().BeTrue("tras reconectar se vuelve a preguntar al Servicio");
    }

    [Fact]
    public async Task ListarPerfilesAsync_SinRespuesta_DevuelveListaVacia()
    {
        // Arrange
        _hub.Responder("ListarPerfiles", _ => null);

        // Act
        IReadOnlyList<PerfilRadio> perfiles = await _cliente.ListarPerfilesAsync();

        // Assert
        perfiles.Should().BeEmpty();
    }

    [Fact]
    public async Task DisposeAsync_LiberaElHub()
    {
        // Act
        await _cliente.DisposeAsync();

        // Assert
        _hub.Liberada.Should().BeTrue();
    }

    [Theory]
    [InlineData("An unexpected error occurred invoking 'CambiarPtt' on the server. HubException: El PTT esta ocupado.", "El PTT esta ocupado.")]
    [InlineData("Mensaje sin prefijo", "Mensaje sin prefijo")]
    public void LimpiarMensaje_QuitaElPrefijoTecnicoDeSignalR(string original, string esperado)
    {
        ConexionHubRigSignalR.LimpiarMensaje(original).Should().Be(esperado);
    }

    [Fact]
    public async Task ConexionHubRigSignalR_SinServicio_InvocarLanzaInvalidOperationYNoSeCuelga()
    {
        // Arrange
        await using ConexionHubRigSignalR conexion = new("http://127.0.0.1:1/hubs/rig");

        // Act
        Func<Task> invocar = async () => await conexion.InvocarAsync("ObtenerEstado", Array.Empty<object?>());

        // Assert
        await invocar.Should().ThrowAsync<InvalidOperationException>();
        conexion.Conectada.Should().BeFalse();
    }
}
