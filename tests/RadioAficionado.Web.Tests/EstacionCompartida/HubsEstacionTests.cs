using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Servicios;
using Xunit;

namespace RadioAficionado.Web.Tests.Estaciones;

/// <summary>Cliente de relay que anota cada llamada con su destino.</summary>
public sealed class ClienteRelayGrabador : IClienteHubRelay
{
    public ClienteRelayGrabador(string destino, List<(string Destino, string Metodo, object? Dato)> bitacora)
    {
        Destino = destino;
        Bitacora = bitacora;
    }

    public string Destino { get; }

    public List<(string Destino, string Metodo, object? Dato)> Bitacora { get; }

    private Task Anotar(string metodo, object? dato)
    {
        lock (Bitacora)
        {
            Bitacora.Add((Destino, metodo, dato));
        }

        return Task.CompletedTask;
    }

    public Task RecibirEstadoRig(EstadoRigRemotoDto estado) => Anotar(nameof(RecibirEstadoRig), estado);

    public Task RecibirRespuestaComando(RespuestaRemotoRig respuesta) => Anotar(nameof(RecibirRespuestaComando), respuesta);

    public Task RecibirConexionServicio(bool conectado) => Anotar(nameof(RecibirConexionServicio), conectado);

    public Task RecibirLineaEspectro(LineaEspectroRemotaDto linea) => Anotar(nameof(RecibirLineaEspectro), linea);

    public Task RecibirMensajeDecodificado(MensajeDecodificadoRemotoDto mensaje) => Anotar(nameof(RecibirMensajeDecodificado), mensaje);

    public Task RecibirSpotDx(SpotDxRemotoDto spot) => Anotar(nameof(RecibirSpotDx), spot);

    public Task RecibirSenalizacion(SenalizacionWebRtc senalizacion) => Anotar(nameof(RecibirSenalizacion), senalizacion);

    public Task RecibirEstadoSeguimiento(EstadoSeguimientoRemotoDto estado) => Anotar(nameof(RecibirEstadoSeguimiento), estado);

    public Task RecibirAvisoEstacion(AvisoEstacionDto aviso) => Anotar(nameof(RecibirAvisoEstacion), aviso);

    public Task RecibirEstadoEstacion(EstadoEstacionDto estado) => Anotar(nameof(RecibirEstadoEstacion), estado);

    public Task RecibirExpulsion(string codigo) => Anotar(nameof(RecibirExpulsion), codigo);

    public Task RecibirSenalizacionEstacion(SenalizacionEstacionDto senalizacion) => Anotar(nameof(RecibirSenalizacionEstacion), senalizacion);
}

/// <summary>Hubs de pruebas: contextos del relay y del tunel que anotan lo que reciben.</summary>
public sealed class EntornoHubs
{
    public List<(string Destino, string Metodo, object? Dato)> Relay { get; } = new();

    public List<(string Conexion, ComandoRemotoRig Comando)> EnviadoAServicio { get; } = new();

    public List<(string Conexion, SenalizacionEstacionDto Senal)> SenalesAServicio { get; } = new();

    public List<string> GruposAnadidos { get; } = new();

    public List<string> GruposQuitados { get; } = new();

    public RegistroServiciosConectados Servicios { get; } = new();

    public RegistroEstacionesConectadas Estaciones { get; } = new();

    public RegistroPresenciaPropietario Presencia { get; } = new();

    public Mock<IHubContext<HubTunelServicio, IClienteHubTunel>> ContextoTunel { get; } = new();

    public Mock<IHubContext<HubRelayRig, IClienteHubRelay>> ContextoRelay { get; } = new();

    public EntornoHubs(params string[] propietariosConServicio)
    {
        Mock<IHubClients<IClienteHubTunel>> tunel = new();
        foreach (string p in propietariosConServicio)
        {
            string conexion = "svc-" + p;
            Servicios.Registrar(p, conexion);
            Mock<IClienteHubTunel> cliente = new();
            cliente.Setup(c => c.EjecutarComandoRig(It.IsAny<ComandoRemotoRig>())).Callback<ComandoRemotoRig>(c => { lock (EnviadoAServicio) { EnviadoAServicio.Add((conexion, c)); } }).Returns(Task.CompletedTask);
            cliente.Setup(c => c.RecibirSenalizacionEstacion(It.IsAny<SenalizacionEstacionDto>())).Callback<SenalizacionEstacionDto>(s => { lock (SenalesAServicio) { SenalesAServicio.Add((conexion, s)); } }).Returns(Task.CompletedTask);
            tunel.Setup(c => c.Client(conexion)).Returns(cliente.Object);
        }

        ContextoTunel.SetupGet(c => c.Clients).Returns(tunel.Object);

        Mock<IHubClients<IClienteHubRelay>> relay = new();
        relay.Setup(c => c.User(It.IsAny<string>())).Returns<string>(u => new ClienteRelayGrabador("user:" + u, Relay));
        relay.Setup(c => c.Group(It.IsAny<string>())).Returns<string>(g => new ClienteRelayGrabador("group:" + g, Relay));
        relay.Setup(c => c.Client(It.IsAny<string>())).Returns<string>(c => new ClienteRelayGrabador("conn:" + c, Relay));
        relay.Setup(c => c.Clients(It.IsAny<IReadOnlyList<string>>())).Returns<IReadOnlyList<string>>(l => new ClienteRelayGrabador("conns:" + string.Join(",", l), Relay));
        ContextoRelay.SetupGet(c => c.Clients).Returns(relay.Object);
        Mock<IGroupManager> grupos = new();
        grupos.Setup(g => g.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Callback<string, string, CancellationToken>((c, g, _) => { lock (GruposAnadidos) { GruposAnadidos.Add(c + "|" + g); } }).Returns(Task.CompletedTask);
        grupos.Setup(g => g.RemoveFromGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Callback<string, string, CancellationToken>((c, g, _) => { lock (GruposQuitados) { GruposQuitados.Add(c + "|" + g); } }).Returns(Task.CompletedTask);
        ContextoRelay.SetupGet(c => c.Groups).Returns(grupos.Object);
        Grupos = grupos.Object;
    }

    public IGroupManager Grupos { get; }

    private static HubCallerContext Contexto(string usuario, string conexion)
    {
        Mock<HubCallerContext> c = new();
        c.SetupGet(x => x.User).Returns(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, usuario)], "prueba")));
        c.SetupGet(x => x.ConnectionId).Returns(conexion);
        return c.Object;
    }

    public HubRelayRig HubRelay(string usuario, string conexion, ServicioEstacionCompartida? servicio)
    {
        HubRelayRig hub = new(Servicios, ContextoTunel.Object, NullLogger<HubRelayRig>.Instance, _estaciones: Estaciones, _servicioEstacion: servicio, _presencia: Presencia)
        {
            Context = Contexto(usuario, conexion),
            Groups = Grupos
        };
        Mock<IHubCallerClients<IClienteHubRelay>> clientes = new();
        clientes.SetupGet(c => c.Caller).Returns(new ClienteRelayGrabador("caller:" + conexion, Relay));
        hub.Clients = clientes.Object;
        return hub;
    }

    public HubTunelServicio HubTunel(string propietario, string conexion, ServicioEstacionCompartida? servicio, ServicioRegistroActividad? registro)
    {
        HubTunelServicio hub = new(Servicios, ContextoRelay.Object, NullLogger<HubTunelServicio>.Instance, _estaciones: Estaciones, _servicioEstacion: servicio, _registroActividad: registro)
        {
            Context = Contexto(propietario, conexion)
        };
        return hub;
    }
}

public sealed class HubRelayEstacionTests : IAsyncDisposable
{
    private readonly EscenarioEstacionWeb _e = new();
    private readonly EntornoHubs _h = new("dueno", "otrodueno");

    public ValueTask DisposeAsync() => _e.DisposeAsync();

    private static ComandoRemotoRig Orden(TipoComandoRig tipo, string usuario = "dueno", params (string Clave, string Valor)[] datos)
        => new(Guid.NewGuid(), tipo, usuario, datos.ToDictionary(d => d.Clave, d => d.Valor), DateTime.UtcNow);

    private async Task PrepararAsync()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await _e.MiembroAsync("dueno", "oyente", RolEstacion.SoloEscucha);
        await _e.MiembroAsync("dueno", "pendiente", RolEstacion.Invitado, aprobadoEnCasa: false);
    }

    // ---------------------------------------------------------------- unirse

    [Fact]
    public async Task Unirse_UnInvitadoAprobado_EntraEnLosGruposQueSusPermisosPermiten()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);

        ResultadoUnirseEstacionDto r = await hub.UnirseEstacion("dueno");

        r.Rol.Should().Be("Invitado");
        _h.GruposAnadidos.Should().Contain(g => g.StartsWith("c-ana|estacion:dueno:estado"));
        _h.GruposAnadidos.Should().Contain(g => g.StartsWith("c-ana|estacion:dueno:espectro"));
        _h.GruposAnadidos.Should().Contain(g => g.StartsWith("c-ana|estacion:dueno:decodificaciones"));
        _h.GruposAnadidos.Should().Contain(g => g.StartsWith("c-ana|estacion:dueno:audio"));
        _h.Estaciones.EsDe("c-ana", "dueno").Should().BeTrue();
        _h.EnviadoAServicio.Should().ContainSingle(x => x.Comando.Tipo == TipoComandoRig.ObtenerEstadoEstacion && x.Comando.ActorId == "ana" && x.Comando.UsuarioId == "dueno");
    }

    [Fact]
    public async Task Unirse_UnoQueNoEsMiembro_RecibeElMismoNoEncontradoQueSiNoExistiera()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("intruso", "c-x", _e.Servicio);

        Func<Task> existente = () => hub.UnirseEstacion("dueno");
        Func<Task> inexistente = () => hub.UnirseEstacion("nadie");

        (await existente.Should().ThrowAsync<HubException>()).Which.Message.Should().Contain("No encontrado");
        (await inexistente.Should().ThrowAsync<HubException>()).Which.Message.Should().Contain("No encontrado");
        _h.GruposAnadidos.Should().BeEmpty();
        _h.Estaciones.EsDe("c-x", "dueno").Should().BeFalse();
    }

    [Fact]
    public async Task Unirse_UnPendienteDeAprobacion_NoEntraEnNingunGrupo()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("pendiente", "c-p", _e.Servicio);

        ResultadoUnirseEstacionDto r = await hub.UnirseEstacion("dueno");

        r.Estado.Should().Be("Pendiente");
        r.Permisos.Should().BeEmpty();
        _h.GruposAnadidos.Should().BeEmpty();
    }

    [Fact]
    public async Task Unirse_ConLaEstacionNoCompartida_SeRechaza()
    {
        await PrepararAsync();
        await _e.Servicio.DeshabilitarAsync("dueno");
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);

        Func<Task> f = () => hub.UnirseEstacion("dueno");

        await f.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task Unirse_ConElCorteActivo_SeRechaza()
    {
        await PrepararAsync();
        await _e.Servicio.CorteGeneralAsync("dueno", true);
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);

        Func<Task> f = () => hub.UnirseEstacion("dueno");

        await f.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task Unirse_ElPropietarioEnSuPropiaEstacion_NoUsaEsteCanal()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("dueno", "c-d", _e.Servicio);

        Func<Task> f = () => hub.UnirseEstacion("dueno");

        await f.Should().ThrowAsync<HubException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Unirse_PropietarioVacio_SeRechaza(string propietario)
    {
        HubRelayRig hub = _h.HubRelay("ana", "c", _e.Servicio);

        Func<Task> f = () => hub.UnirseEstacion(propietario);

        await f.Should().ThrowAsync<HubException>();
    }

    [Fact]
    public async Task Unirse_PropietarioConIdentificadorGigante_SeRechaza()
    {
        HubRelayRig hub = _h.HubRelay("ana", "c", _e.Servicio);

        Func<Task> f = () => hub.UnirseEstacion(new string('x', 1000));

        await f.Should().ThrowAsync<HubException>();
    }

    // ---------------------------------------------------------------- ordenes

    [Fact]
    public async Task EnviarComandoEstacion_SinHaberEntrado_SeRechaza()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);

        Func<Task> f = () => hub.EnviarComandoEstacion("dueno", Orden(TipoComandoRig.PedirTurno));

        await f.Should().ThrowAsync<HubException>();
        _h.EnviadoAServicio.Should().BeEmpty();
    }

    [Fact]
    public async Task EnviarComandoEstacion_FijaElActorConLaSesionYIgnoraLoQueDigaElCliente()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);
        await hub.UnirseEstacion("dueno");
        _h.EnviadoAServicio.Clear();
        ComandoRemotoRig suplantador = Orden(TipoComandoRig.CambiarPtt, "otro", ("valor", "true"), ("clienteId", "local:suplantado"), ("forzar", "true")) with { ActorId = "dueno" };

        await hub.EnviarComandoEstacion("dueno", suplantador);

        ComandoRemotoRig enviado = _h.EnviadoAServicio.Single().Comando;
        enviado.ActorId.Should().Be("ana");
        enviado.UsuarioId.Should().Be("dueno");
        enviado.Payload["clienteId"].Should().Be("web:ana");
        enviado.Payload.Should().NotContainKey("forzar");
        enviado.EstacionId.Should().NotBeNull();
        _h.Estaciones.TomarComando(enviado.Id, out string destino).Should().BeTrue();
        destino.Should().Be("c-ana");
    }

    [Fact]
    public async Task EnviarComandoEstacion_ElSoloEscuchaNoEnviaNingunaOrdenDeOperacion()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("oyente", "c-o", _e.Servicio);
        await hub.UnirseEstacion("dueno");
        _h.EnviadoAServicio.Clear();
        int rechazados = 0;

        foreach (TipoComandoRig tipo in Enum.GetValues<TipoComandoRig>())
        {
            if (tipo is TipoComandoRig.ObtenerEstado or TipoComandoRig.ObtenerEstadoEstacion)
            {
                continue;
            }

            try
            {
                await hub.EnviarComandoEstacion("dueno", Orden(tipo, datos: ("valor", "7048000")));
            }
            catch (HubException)
            {
                rechazados++;
            }
        }

        _h.EnviadoAServicio.Should().BeEmpty("el solo escucha recibe 0 mensajes de control y no puede enviar ninguna orden");
        rechazados.Should().Be(Enum.GetValues<TipoComandoRig>().Length - 2);
    }

    [Theory]
    [InlineData(TipoComandoRig.SincronizarPolitica)]
    [InlineData(TipoComandoRig.CorteGeneral)]
    [InlineData(TipoComandoRig.ExpulsarMiembro)]
    [InlineData(TipoComandoRig.PresenciaPropietario)]
    [InlineData(TipoComandoRig.GuardarPerfil)]
    [InlineData(TipoComandoRig.ActivarPerfil)]
    [InlineData(TipoComandoRig.Conectar)]
    public async Task EnviarComandoEstacion_UnOperadorNuncaEnviaOrdenesDelPropietario(TipoComandoRig tipo)
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "op", RolEstacion.Operador);
        HubRelayRig hub = _h.HubRelay("op", "c-op", _e.Servicio);
        await hub.UnirseEstacion("dueno");
        _h.EnviadoAServicio.Clear();

        Func<Task> f = () => hub.EnviarComandoEstacion("dueno", Orden(tipo));

        await f.Should().ThrowAsync<HubException>();
        _h.EnviadoAServicio.Should().BeEmpty();
    }

    [Fact]
    public async Task EnviarComandoEstacion_UnInvitadoPuedePedirTurnoYCambiarFrecuencia()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);
        await hub.UnirseEstacion("dueno");
        _h.EnviadoAServicio.Clear();

        await hub.EnviarComandoEstacion("dueno", Orden(TipoComandoRig.PedirTurno));
        await hub.EnviarComandoEstacion("dueno", Orden(TipoComandoRig.CambiarFrecuencia, datos: ("valor", "7048000")));

        _h.EnviadoAServicio.Select(x => x.Comando.Tipo).Should().Equal(TipoComandoRig.PedirTurno, TipoComandoRig.CambiarFrecuencia);
        _h.EnviadoAServicio.Should().OnlyContain(x => x.Conexion == "svc-dueno");
    }

    [Fact]
    public async Task EnviarComandoEstacion_NoPuedeLlegarALaEstacionDeOtroPropietario()
    {
        await PrepararAsync();
        await _e.HabilitadaAsync("otrodueno");
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);
        await hub.UnirseEstacion("dueno");
        _h.EnviadoAServicio.Clear();

        Func<Task> f = () => hub.EnviarComandoEstacion("otrodueno", Orden(TipoComandoRig.PedirTurno, "otrodueno"));

        await f.Should().ThrowAsync<HubException>();
        _h.EnviadoAServicio.Should().BeEmpty();
    }

    [Fact]
    public async Task EnviarComandoEstacion_TrasLaRevocacion_YaNoPuedeEnviarNada()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);
        await hub.UnirseEstacion("dueno");
        MiembroEstacion m = (await _e.Repositorio.ObtenerMiembroAsync((await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id, "ana"))!;
        await _e.Servicio.RevocarMiembroAsync("dueno", m.Id);
        _h.EnviadoAServicio.Clear();

        Func<Task> f = () => hub.EnviarComandoEstacion("dueno", Orden(TipoComandoRig.PedirTurno));

        await f.Should().ThrowAsync<HubException>();
        _h.EnviadoAServicio.Should().BeEmpty();
    }

    [Fact]
    public async Task EnviarComandoEstacion_ConLaEstacionDeCasaDesconectada_Falla()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);
        await hub.UnirseEstacion("dueno");
        _h.Servicios.Eliminar("dueno");

        Func<Task> f = () => hub.EnviarComandoEstacion("dueno", Orden(TipoComandoRig.PedirTurno));

        await f.Should().ThrowAsync<HubException>();
    }

    // ---------------------------------------------------------------- el propietario por el canal de siempre

    [Theory]
    [InlineData(TipoComandoRig.SincronizarPolitica)]
    [InlineData(TipoComandoRig.CorteGeneral)]
    [InlineData(TipoComandoRig.ExpulsarMiembro)]
    [InlineData(TipoComandoRig.PresenciaPropietario)]
    public async Task EnviarComando_UnNavegadorNoPuedeEnviarOrdenesSoloDelServidor(TipoComandoRig tipo)
    {
        HubRelayRig hub = _h.HubRelay("dueno", "c-d", _e.Servicio);

        Func<Task> f = () => hub.EnviarComando(Orden(tipo));

        await f.Should().ThrowAsync<HubException>();
        _h.EnviadoAServicio.Should().BeEmpty();
    }

    [Fact]
    public async Task EnviarComando_ElActorQuePongaElNavegadorDelPropietarioSeBorra()
    {
        HubRelayRig hub = _h.HubRelay("dueno", "c-d", _e.Servicio);

        await hub.EnviarComando(Orden(TipoComandoRig.ObtenerEstado) with { ActorId = "ana", EstacionId = Guid.NewGuid() });

        ComandoRemotoRig enviado = _h.EnviadoAServicio.Single().Comando;
        enviado.ActorId.Should().BeNull();
        enviado.EstacionId.Should().BeNull();
        enviado.EsDeTercero.Should().BeFalse();
    }

    [Fact]
    public void Sanear_QuitaActorYEstacion()
    {
        ComandoRemotoRig c = Orden(TipoComandoRig.CambiarPtt, "u1", ("valor", "true")) with { ActorId = "x", EstacionId = Guid.NewGuid() };

        ComandoRemotoRig s = HubRelayRig.Sanear(c, "u1", "conn");

        s.ActorId.Should().BeNull();
        s.EstacionId.Should().BeNull();
    }

    [Fact]
    public async Task EnviarComando_UnUsuarioNoPuedeUsarElIdentificadorDelPropietarioAjeno()
    {
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);

        Func<Task> f = () => hub.EnviarComando(Orden(TipoComandoRig.CambiarFrecuencia, "dueno", ("valor", "7048000")));

        await f.Should().ThrowAsync<HubException>();
        _h.EnviadoAServicio.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- salida y presencia

    [Fact]
    public async Task Desconexion_LaUltimaConexionDelMiembroAvisaAlaEstacion_LaPrimeraDeDosNo()
    {
        await PrepararAsync();
        HubRelayRig hub1 = _h.HubRelay("ana", "c1", _e.Servicio);
        HubRelayRig hub2 = _h.HubRelay("ana", "c2", _e.Servicio);
        await hub1.UnirseEstacion("dueno");
        await hub2.UnirseEstacion("dueno");
        _h.EnviadoAServicio.Clear();

        await hub1.OnDisconnectedAsync(null);
        int trasLaPrimera = _h.EnviadoAServicio.Count(x => x.Comando.Tipo == TipoComandoRig.ClienteDesconectado);
        await hub2.OnDisconnectedAsync(null);

        trasLaPrimera.Should().Be(0);
        _h.EnviadoAServicio.Should().ContainSingle(x => x.Comando.Tipo == TipoComandoRig.ClienteDesconectado && x.Comando.ActorId == "ana" && x.Comando.UsuarioId == "dueno");
    }

    [Fact]
    public async Task SalirEstacion_QuitaDeLosGruposYAvisa()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("ana", "c1", _e.Servicio);
        await hub.UnirseEstacion("dueno");
        _h.EnviadoAServicio.Clear();

        await hub.SalirEstacion("dueno");

        _h.Estaciones.EsDe("c1", "dueno").Should().BeFalse();
        _h.GruposQuitados.Should().Contain(g => g.StartsWith("c1|estacion:dueno:audio"));
        _h.EnviadoAServicio.Should().ContainSingle(x => x.Comando.Tipo == TipoComandoRig.ClienteDesconectado);
    }

    [Fact]
    public async Task Presencia_ElPropietarioConectadoQuedaRegistradoYAlDesconectarseSeQuita()
    {
        HubRelayRig hub = _h.HubRelay("dueno", "c-d", _e.Servicio);

        await hub.OnConnectedAsync();
        _h.Presencia.Conectados().Should().Contain("dueno");
        await hub.OnDisconnectedAsync(null);

        _h.Presencia.Conectados().Should().BeEmpty();
    }

    // ---------------------------------------------------------------- audio y corte

    [Fact]
    public async Task Senalizacion_SoloConPermisoDeEscucharAudio_YElActorLoFijaLaSesion()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);
        await hub.UnirseEstacion("dueno");

        await hub.EnviarSenalizacionEstacion("dueno", new SenalizacionWebRtc(TipoSenalizacion.Oferta, "sdp", null, null, null));

        SenalizacionEstacionDto dto = _h.SenalesAServicio.Single().Senal;
        dto.ActorId.Should().Be("ana");
        dto.ConexionId.Should().Be("c-ana");
    }

    [Fact]
    public async Task Senalizacion_SinHaberEntradoOSinPermiso_SeRechaza()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "custom", RolEstacion.SoloEscucha);
        HubRelayRig noEntro = _h.HubRelay("custom", "c1", _e.Servicio);

        Func<Task> f = () => noEntro.EnviarSenalizacionEstacion("dueno", new SenalizacionWebRtc(TipoSenalizacion.Oferta, "sdp", null, null, null));

        await f.Should().ThrowAsync<HubException>();
        _h.SenalesAServicio.Should().BeEmpty();
    }

    [Fact]
    public async Task CortarAcceso_ElPropietarioCortaYLevanta()
    {
        await _e.HabilitadaAsync();
        HubRelayRig hub = _h.HubRelay("dueno", "c-d", _e.Servicio);

        await hub.CortarAcceso(true);
        (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.CorteActivo.Should().BeTrue();
        await hub.CortarAcceso(false);

        (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.CorteActivo.Should().BeFalse();
        _e.Notificador.Cortes.Should().Equal(true, false);
    }

    [Fact]
    public async Task CortarAcceso_UnMiembroNoPuedeCortarLaEstacionDelPropietario()
    {
        await PrepararAsync();
        HubRelayRig hub = _h.HubRelay("ana", "c-ana", _e.Servicio);

        await hub.CortarAcceso(true);

        (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.CorteActivo.Should().BeFalse();
    }
}

public sealed class HubTunelEstacionTests : IAsyncDisposable
{
    private readonly EscenarioEstacionWeb _e = new();
    private readonly EntornoHubs _h = new("dueno", "otrodueno");

    public ValueTask DisposeAsync() => _e.DisposeAsync();

    private HubTunelServicio Tunel(string propietario = "dueno") => _h.HubTunel(propietario, "svc-" + propietario, _e.Servicio, _e.Registro);

    private async Task PrepararAsync()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        _h.Estaciones.Registrar("c-ana", "dueno", "ana");
    }

    [Fact]
    public async Task Respuesta_DeLaOrdenDeUnTercero_VaSoloASuConexionNuncaAlPropietario()
    {
        await PrepararAsync();
        Guid id = Guid.NewGuid();
        _h.Estaciones.RegistrarComando(id, "c-ana", DateTimeOffset.UtcNow);

        await Tunel().ReportarRespuesta(RespuestaRemotoRig.Exito(id));

        _h.Relay.Should().ContainSingle(x => x.Destino == "conn:c-ana" && x.Metodo == "RecibirRespuestaComando");
        _h.Relay.Should().NotContain(x => x.Destino == "user:dueno");
    }

    [Fact]
    public async Task Respuesta_DeUnaOrdenInterna_SeDescarta()
    {
        await PrepararAsync();
        Guid id = Guid.NewGuid();
        _h.Estaciones.RegistrarComando(id, RegistroEstacionesConectadas.SinDestino, DateTimeOffset.UtcNow);

        await Tunel().ReportarRespuesta(RespuestaRemotoRig.Exito(id));

        _h.Relay.Should().BeEmpty();
    }

    [Fact]
    public async Task Respuesta_DeLaOrdenDelPropietario_SigueYendoAlPropietario()
    {
        await PrepararAsync();

        await Tunel().ReportarRespuesta(RespuestaRemotoRig.Exito(Guid.NewGuid()));

        _h.Relay.Should().ContainSingle(x => x.Destino == "user:dueno");
    }

    [Fact]
    public async Task Respuesta_UnaConexionDeOtraEstacionNuncaLaRecibe()
    {
        await PrepararAsync();
        _h.Estaciones.Registrar("c-x", "otrodueno", "zeta");
        Guid id = Guid.NewGuid();
        _h.Estaciones.RegistrarComando(id, "c-x", DateTimeOffset.UtcNow);

        await Tunel().ReportarRespuesta(RespuestaRemotoRig.Exito(id));

        _h.Relay.Should().BeEmpty();
    }

    [Fact]
    public async Task Estado_SeReparteAlPropietarioYAlGrupoDeEstadoDeSuEstacionSolamente()
    {
        await PrepararAsync();

        await Tunel().ReportarEstadoRig(new EstadoRigRemotoDto(7_048_000, "7.048", "FT8", "40m", 3, false, 'A', 10, false, true, 1.2, 0));

        _h.Relay.Select(x => x.Destino).Should().BeEquivalentTo("user:dueno", "group:estacion:dueno:estado");
    }

    [Fact]
    public async Task Decodificaciones_VanAlGrupoDeDecodificacionesDeSuEstacion()
    {
        await PrepararAsync();

        await Tunel().ReportarMensajeDecodificado(new MensajeDecodificadoRemotoDto(DateTime.UtcNow, 1000, -5, 0.1, "FT8", "CQ", null, null, null, null, "#fff"));

        _h.Relay.Should().Contain(x => x.Destino == "group:estacion:dueno:decodificaciones");
        _h.Relay.Should().NotContain(x => x.Destino.Contains("otrodueno"));
    }

    [Fact]
    public async Task SpotDx_VaSoloAlPropietario()
    {
        await PrepararAsync();

        await Tunel().ReportarSpotDx(new SpotDxRemotoDto("EA1XYZ", "K1ABC", 14_074_000, "FT8", DateTime.UtcNow));

        _h.Relay.Select(x => x.Destino).Should().BeEquivalentTo("user:dueno");
    }

    [Fact]
    public async Task SpotDx_ConDatosFueraDeRango_SeDescarta()
    {
        await PrepararAsync();

        await Tunel().ReportarSpotDx(new SpotDxRemotoDto("EA1XYZ", new string('X', 50), 14_074_000, "FT8", DateTime.UtcNow));
        await Tunel().ReportarSpotDx(new SpotDxRemotoDto("EA1XYZ", "K1ABC", 0, "FT8", DateTime.UtcNow));

        _h.Relay.Should().NotContain(x => x.Metodo == "RecibirSpotDx");
    }

    [Fact]
    public async Task Eventos_SeAnotanEnElRegistroDeLaEstacionDelTunel()
    {
        await PrepararAsync();
        EventoEstacionDto e = new("TurnoConcedido", "ana", DateTimeOffset.UtcNow, null, null, null, null, null, null);

        await Tunel().ReportarEventosEstacion(new LoteEventosEstacionDto([e]));

        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        (await _e.Repositorio.ListarRegistroAsync(id, "ana", null, null, null)).Should().Contain(x => x.Tipo == TipoEventoEstacion.TurnoConcedido);
        (await _e.Registro.VerificarIntegridadAsync(id)).Integra.Should().BeTrue();
    }

    [Fact]
    public async Task Eventos_UnTipoInventadoOUnActorGigante_SeIgnora()
    {
        await PrepararAsync();
        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        int antes = (await _e.Repositorio.ListarRegistroAsync(id, null, null, null, null)).Count;

        await Tunel().ReportarEventosEstacion(new LoteEventosEstacionDto([
            new EventoEstacionDto("NoExiste", "ana", DateTimeOffset.UtcNow, null, null, null, null, null, null),
            new EventoEstacionDto("TurnoConcedido", new string('x', 100), DateTimeOffset.UtcNow, null, null, null, null, null, null)]));

        (await _e.Repositorio.ListarRegistroAsync(id, null, null, null, null)).Count.Should().Be(antes);
    }

    [Fact]
    public async Task Eventos_UnLoteDeMasDe500_SeIgnoraEntero()
    {
        await PrepararAsync();
        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        int antes = (await _e.Repositorio.ListarRegistroAsync(id, null, null, null, null)).Count;
        List<EventoEstacionDto> lote = Enumerable.Range(0, 501).Select(_ => new EventoEstacionDto("TurnoConcedido", "ana", DateTimeOffset.UtcNow, null, null, null, null, null, null)).ToList();

        await Tunel().ReportarEventosEstacion(new LoteEventosEstacionDto(lote));

        (await _e.Repositorio.ListarRegistroAsync(id, null, null, null, null)).Count.Should().Be(antes);
    }

    [Fact]
    public async Task Eventos_UnTunelSinEstacion_NoAnotaNada()
    {
        await _e.Servicio.ObtenerOCrearAsync("dueno");
        HubTunelServicio hub = _h.HubTunel("otrodueno", "svc-otrodueno", _e.Servicio, _e.Registro);

        await hub.ReportarEventosEstacion(new LoteEventosEstacionDto([new EventoEstacionDto("TurnoConcedido", "ana", DateTimeOffset.UtcNow, null, null, null, null, null, null)]));

        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        (await _e.Repositorio.ListarRegistroAsync(id, null, null, null, null)).Should().NotContain(x => x.Tipo == TipoEventoEstacion.TurnoConcedido);
    }

    [Fact]
    public async Task Aviso_AUnMiembro_LlegaSoloASusConexionesDeEsaEstacion()
    {
        await PrepararAsync();
        _h.Estaciones.Registrar("c-x", "otrodueno", "ana");

        await Tunel().ReportarAvisoEstacion(new AvisoEstacionDto("ana", "turno_concedido", null));

        _h.Relay.Should().ContainSingle(x => x.Destino == "conns:c-ana");
    }

    [Fact]
    public async Task Aviso_AlPropietario_VaPorSuUsuario()
    {
        await PrepararAsync();

        await Tunel().ReportarAvisoEstacion(new AvisoEstacionDto("dueno", "cuota_agotada", null));

        _h.Relay.Should().ContainSingle(x => x.Destino == "user:dueno");
    }

    [Fact]
    public async Task Aviso_ParaAlguienQueNoEstaConectado_NoVaANingunaParte()
    {
        await PrepararAsync();

        await Tunel().ReportarAvisoEstacion(new AvisoEstacionDto("fantasma", "turno_concedido", null));

        _h.Relay.Should().BeEmpty();
    }

    [Fact]
    public async Task AprobacionLocal_ActivaAlMiembroPendiente()
    {
        await _e.HabilitadaAsync();
        MiembroEstacion m = await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado, aprobadoEnCasa: false);

        await Tunel().ReportarAprobacionLocal("ana");

        (await _e.Servicio.AutorizarAsync("dueno", "ana"))!.Estado.Should().Be(EstadoMiembro.Activo);
        _ = m;
    }

    [Fact]
    public async Task AprobacionLocal_DeAlguienDeOtraEstacion_NoHaceNada()
    {
        await _e.HabilitadaAsync();
        await _e.HabilitadaAsync("otrodueno");
        MiembroEstacion deOtro = await _e.MiembroAsync("otrodueno", "zeta", RolEstacion.Invitado, aprobadoEnCasa: false);

        await Tunel().ReportarAprobacionLocal("zeta");

        deOtro.Estado.Should().Be(EstadoMiembro.Pendiente);
    }

    [Fact]
    public async Task CorteLocal_SeSincronizaConLaWeb()
    {
        await _e.HabilitadaAsync();

        await Tunel().ReportarCorteLocal(true);

        (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.CorteActivo.Should().BeTrue();
        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        (await _e.Repositorio.ListarRegistroAsync(id, null, null, null, null)).Should().Contain(x => x.Tipo == TipoEventoEstacion.CorteGeneral && x.Detalle.Contains("local"));
    }

    [Fact]
    public async Task Senalizacion_SoloALaConexionDeUnaPersonaDeSuEstacion()
    {
        await PrepararAsync();
        _h.Estaciones.Registrar("c-x", "otrodueno", "zeta");
        SenalizacionEstacionDto aLaBuena = new("ana", "c-ana", new SenalizacionWebRtc(TipoSenalizacion.Respuesta, "sdp", null, null, null));
        SenalizacionEstacionDto aLaAjena = new("zeta", "c-x", new SenalizacionWebRtc(TipoSenalizacion.Respuesta, "sdp", null, null, null));

        await Tunel().ReportarSenalizacionEstacion(aLaBuena);
        await Tunel().ReportarSenalizacionEstacion(aLaAjena);

        _h.Relay.Should().ContainSingle(x => x.Destino == "conn:c-ana" && x.Metodo == "RecibirSenalizacionEstacion");
    }

    [Fact]
    public async Task EstadoDeLaEstacion_VaAlPropietarioYAlGrupoDeEstado()
    {
        await PrepararAsync();

        await Tunel().ReportarEstadoEstacion(new EstadoEstacionDto("ana", [], false, null, false, true, true, []));

        _h.Relay.Select(x => x.Destino).Should().BeEquivalentTo("user:dueno", "group:estacion:dueno:estado");
    }
}

public sealed class NotificadorEstacionHubTests : IAsyncDisposable
{
    private readonly EscenarioEstacionWeb _e = new();
    private readonly EntornoHubs _h = new("dueno");
    private readonly NotificadorEstacionHub _n;

    public NotificadorEstacionHubTests()
    {
        ServiceCollection servicios = new();
        servicios.AddScoped(_ => _e.Servicio);
        _n = new NotificadorEstacionHub(_h.ContextoTunel.Object, _h.ContextoRelay.Object, _h.Servicios, _h.Estaciones, servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _e.Reloj, NullLogger<NotificadorEstacionHub>.Instance);
    }

    public ValueTask DisposeAsync() => _e.DisposeAsync();

    [Fact]
    public async Task Expulsar_QuitaDeLosGruposAvisaYManda_ExpulsarMiembro_ALaEstacion()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        _h.Estaciones.Registrar("c-ana", "dueno", "ana");

        await _n.ExpulsarAsync("dueno", "ana", "revocado");

        _h.GruposQuitados.Should().Contain(g => g.StartsWith("c-ana|estacion:dueno:estado"));
        _h.Relay.Should().Contain(x => x.Destino == "conn:c-ana" && x.Metodo == "RecibirExpulsion" && (string?)x.Dato == "revocado");
        _h.EnviadoAServicio.Should().ContainSingle(x => x.Comando.Tipo == TipoComandoRig.ExpulsarMiembro && x.Comando.Payload["miembroId"] == "ana");
        _h.Estaciones.EsDe("c-ana", "dueno").Should().BeFalse();
    }

    [Fact]
    public async Task Corte_ExpulsaATodosLosMiembrosConectadosYManda_CorteGeneral()
    {
        await _e.HabilitadaAsync();
        _h.Estaciones.Registrar("c1", "dueno", "ana");
        _h.Estaciones.Registrar("c2", "dueno", "beto");

        await _n.CorteAsync("dueno", true);

        _h.Relay.Where(x => x.Metodo == "RecibirExpulsion").Select(x => x.Destino).Should().BeEquivalentTo("conn:c1", "conn:c2");
        _h.EnviadoAServicio.Should().ContainSingle(x => x.Comando.Tipo == TipoComandoRig.CorteGeneral && x.Comando.Payload["activo"] == "true");
        _h.Estaciones.ConexionesDeEstacion("dueno").Should().BeEmpty();
    }

    [Fact]
    public async Task Corte_LevantarNoExpulsaANadie()
    {
        await _e.HabilitadaAsync();
        _h.Estaciones.Registrar("c1", "dueno", "ana");

        await _n.CorteAsync("dueno", false);

        _h.Relay.Should().BeEmpty();
        _h.Estaciones.EsDe("c1", "dueno").Should().BeTrue();
    }

    [Fact]
    public async Task PoliticaCambiada_SeEntregaALaEstacionComoCadenaYSoloCuandoEstaConectada()
    {
        await _e.HabilitadaAsync();
        PoliticaEstacionDto politica = (await _e.Servicio.ConstruirPoliticaAsync("dueno"))!;

        await _n.PoliticaCambiadaAsync("dueno", politica);

        ComandoRemotoRig c = _h.EnviadoAServicio.Single().Comando;
        c.Tipo.Should().Be(TipoComandoRig.SincronizarPolitica);
        c.Payload["politica"].Should().Contain("dueno");
        _h.Servicios.Eliminar("dueno");
        _h.EnviadoAServicio.Clear();

        Func<Task> f = () => _n.PoliticaCambiadaAsync("dueno", politica);

        await f.Should().NotThrowAsync();
        _h.EnviadoAServicio.Should().BeEmpty();
    }

    [Fact]
    public async Task ReordenarGrupos_UnMiembroSuspendidoPierdeTodosLosGrupos()
    {
        await _e.HabilitadaAsync();
        MiembroEstacion m = await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        _h.Estaciones.Registrar("c-ana", "dueno", "ana");
        await _e.Servicio.SuspenderAsync("dueno", m.Id);
        _h.GruposAnadidos.Clear();
        _h.GruposQuitados.Clear();

        await _n.ReordenarGruposAsync("dueno");

        _h.GruposQuitados.Should().HaveCount(4);
        _h.GruposAnadidos.Should().BeEmpty();
    }

    [Fact]
    public async Task ReordenarGrupos_UnMiembroActivoConservaSusGrupos()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        _h.Estaciones.Registrar("c-ana", "dueno", "ana");

        await _n.ReordenarGruposAsync("dueno");

        _h.GruposAnadidos.Should().HaveCount(4);
    }

    [Fact]
    public async Task ReordenarGrupos_ConUnFalloDeLaBaseDeDatos_RetiraATodosPorSeguridad()
    {
        _h.Estaciones.Registrar("c-ana", "dueno", "ana");
        NotificadorEstacionHub roto = new(_h.ContextoTunel.Object, _h.ContextoRelay.Object, _h.Servicios, _h.Estaciones, new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _e.Reloj, NullLogger<NotificadorEstacionHub>.Instance);

        await roto.ReordenarGruposAsync("dueno");

        _h.GruposQuitados.Should().HaveCount(4);
        _h.GruposAnadidos.Should().BeEmpty();
    }

    [Fact]
    public async Task Presencia_SoloSeEnviaSiLaEstacionEstaCompartida()
    {
        await _e.HabilitadaAsync();
        _h.Presencia.Conectar("dueno", "c-d");
        ServiceCollection servicios = new();
        servicios.AddScoped(_ => _e.Servicio);
        ServicioPresenciaPropietario presencia = new(_h.Presencia, _n, servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<ServicioPresenciaPropietario>.Instance);

        int enviadas = await presencia.EjecutarCicloAsync();
        await _e.Servicio.DeshabilitarAsync("dueno");
        _h.EnviadoAServicio.Clear();
        int tras = await presencia.EjecutarCicloAsync();

        enviadas.Should().Be(1);
        tras.Should().Be(0);
        _h.EnviadoAServicio.Should().BeEmpty();
    }

    [Fact]
    public async Task Presencia_SinPropietariosConectados_NoEnviaNada()
    {
        await _e.HabilitadaAsync();
        ServiceCollection servicios = new();
        servicios.AddScoped(_ => _e.Servicio);
        ServicioPresenciaPropietario presencia = new(_h.Presencia, _n, servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<ServicioPresenciaPropietario>.Instance);

        (await presencia.EjecutarCicloAsync()).Should().Be(0);
    }
}
