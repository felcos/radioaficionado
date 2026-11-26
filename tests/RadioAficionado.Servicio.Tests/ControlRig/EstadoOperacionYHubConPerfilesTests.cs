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
using RadioAficionado.Servicio.Dtos;
using RadioAficionado.Servicio.Hubs;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Pruebas de <see cref="ServicioEstadoOperacion"/> y <see cref="HubRig"/> con el control de radio por perfiles (Fase 2 del PRP).
/// </summary>
public sealed class EstadoOperacionYHubConPerfilesTests : IAsyncDisposable
{
    private readonly EntornoConexionRig _entorno = new();
    private readonly ServicioEstadoOperacion _estado;

    public EstadoOperacionYHubConPerfilesTests()
    {
        _estado = new ServicioEstadoOperacion(
            new Mock<IAudioPipeline>().Object,
            new Mock<IServicioWaterfall>().Object,
            new Mock<ILogger<ServicioEstadoOperacion>>().Object,
            _entorno.Servicio);
    }

    private static ConfiguracionConexionDto Dto(string puerto = "COM3", string modelo = "Automatico") => new(
        UsarCatSerial: true, Puerto: puerto, Baudios: 38400, Modelo: modelo, BitsDeDatos: 8, BitsDeParada: 1,
        Paridad: "None", RtsEnable: false, DtrEnable: false, MetodoPtt: "CAT", IntervaloPollingMs: 200,
        HostRigctld: "localhost", PuertoRigctld: 4532, DispositivoAudioEntrada: "", TasaDeMuestreoHz: 48000);

    private readonly RadioAficionado.Servicio.Seguridad.ServicioTokenSesionLocal _token = new();

    private HubRig CrearHub(IPAddress? direccionRemota = null)
    {
        HubRig hub = new(_estado, _token);

        DefaultHttpContext http = new();
        http.Connection.RemoteIpAddress = direccionRemota ?? IPAddress.Loopback;
        FeatureCollection caracteristicas = new();
        caracteristicas.Set<IHttpContextFeature>(new FeatureHttpContext(http));

        Mock<HubCallerContext> contexto = new();
        contexto.SetupGet(c => c.Features).Returns(caracteristicas);
        contexto.SetupGet(c => c.ConnectionAborted).Returns(CancellationToken.None);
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

    // ---------------------------------------------------------------- ServicioEstadoOperacion

    [Fact]
    public async Task ConectarAsync_ConPerfiles_CreaElPerfilConexionRapidaYLoActiva()
    {
        // Act
        await _estado.ConectarAsync(Dto());

        // Assert
        _estado.Conectado.Should().BeTrue();
        _estado.ControlRig.Should().NotBeNull();
        IReadOnlyList<PerfilRadio> perfiles = await _entorno.Repositorio.ListarAsync();
        perfiles.Should().ContainSingle(p => p.Nombre == "Conexion rapida");
        _entorno.Servicio.PerfilActivo!.Nombre.Should().Be("Conexion rapida");
        _estado.TipoConexion.Should().Contain("respaldo");
    }

    [Fact]
    public async Task ConectarAsync_ConPerfiles_SinPuertoNoConecta()
    {
        // Act
        await _estado.ConectarAsync(Dto(puerto: ""));

        // Assert
        _estado.Conectado.Should().BeFalse();
        _estado.EstadoConexionDetalle.Should().Contain("puerto");
        _entorno.Fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task ConectarAsync_ConPerfiles_PuertoOcupadoMuestraElMotivoSinReintentar()
    {
        // Arrange
        _entorno.Comprobador.Ocupados["COM3"] = "El puerto COM3 esta ocupado por otro programa.";

        // Act
        await _estado.ConectarAsync(Dto());

        // Assert
        _estado.Conectado.Should().BeFalse();
        _estado.EstadoConexionDetalle.Should().Contain("ocupado");
        _entorno.Comprobador.Comprobados.Should().ContainSingle();
    }

    [Fact]
    public async Task ConectarAsync_ConPerfiles_ReutilizaElMismoPerfilRapidoEnLaSiguienteVez()
    {
        // Arrange
        await _estado.ConectarAsync(Dto());
        await _estado.DesconectarAsync();

        // Act
        await _estado.ConectarAsync(Dto(puerto: "COM4"));

        // Assert
        (await _entorno.Repositorio.ListarAsync()).Should().ContainSingle();
        _entorno.Servicio.PerfilActivo!.Puerto.Should().Be("COM4");
    }

    [Fact]
    public async Task DesconectarAsync_ConPerfiles_LiberaElRadio()
    {
        // Arrange
        await _estado.ConectarAsync(Dto());

        // Act
        await _estado.DesconectarAsync();

        // Assert
        _estado.Conectado.Should().BeFalse();
        _estado.ControlRig.Should().BeNull();
        _entorno.Fabrica.Creados[0].Control.Liberado.Should().BeTrue();
    }

    [Fact]
    public async Task CambiarFrecuencia_ConPerfiles_LlegaAlControlActivo()
    {
        // Arrange
        await _estado.ConectarAsync(Dto());

        // Act
        await _estado.CambiarFrecuenciaAsync(7_074_000);

        // Assert
        _entorno.Fabrica.Creados[0].Control.Llamadas.Should().Contain("FREQ 7074000");
    }

    [Fact]
    public async Task ActivarPerfilAsync_ActivaYMarcaElEstadoConectado()
    {
        // Arrange
        PerfilRadio perfil = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());

        // Act
        ResultadoActivacionRig resultado = await _estado.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeTrue();
        _estado.Conectado.Should().BeTrue();
        _estado.TipoConexion.Should().Contain("Hamlib");
    }

    [Fact]
    public async Task ConexionCambiada_ElMotorFalla_ElEstadoDeOperacionPasaADesconectado()
    {
        // Arrange
        PerfilRadio perfil = await _entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await _estado.ActivarPerfilAsync(perfil.Id);
        List<(bool Conectado, string Detalle)> avisos = new();
        _estado.ConexionCambiada += (_, e) => avisos.Add(e);

        // Act
        _entorno.Motor.SimularNoDisponible("fallo 5 veces");

        // Assert
        _estado.Conectado.Should().BeFalse();
        avisos.Should().Contain(a => !a.Conectado && a.Detalle.Contains("fallo 5 veces", StringComparison.Ordinal));
    }

    [Fact]
    public void ControlRig_SinServicioDeConexion_UsaElClienteHeredado()
    {
        // Arrange
        ServicioEstadoOperacion heredado = new(
            new Mock<IAudioPipeline>().Object,
            new Mock<IServicioWaterfall>().Object,
            new Mock<ILogger<ServicioEstadoOperacion>>().Object);

        // Assert
        heredado.Conexion.Should().BeNull();
        heredado.ControlRig.Should().BeNull();
    }

    // ---------------------------------------------------------------- HubRig

    [Fact]
    public async Task Hub_ObtenerCatalogoRadios_DevuelveModelosYOrigen()
    {
        // Arrange
        HubRig hub = CrearHub();

        // Act
        CatalogoRadiosDto catalogo = await hub.ObtenerCatalogoRadios();

        // Assert
        catalogo.Origen.Should().Be("Motor");
        catalogo.Total.Should().Be(5);
        catalogo.Fabricantes.Should().Contain("Yaesu");
        catalogo.Modelos.Single(m => m.IdHamlib == 2041).EsEstable.Should().BeFalse();
        catalogo.Modelos.Single(m => m.IdHamlib == 1036).ModeloNativo.Should().Be("YaesuFt891");
    }

    [Fact]
    public async Task Hub_ListarPuertos_DevuelveElNombreDelDispositivo()
    {
        // Arrange
        HubRig hub = CrearHub();

        // Act
        IReadOnlyList<PuertoDisponible> puertos = await hub.ListarPuertos();

        // Assert
        puertos.First().Etiqueta.Should().Contain("Silicon Labs");
    }

    [Fact]
    public async Task Hub_GuardarYListarPerfiles()
    {
        // Arrange
        HubRig hub = CrearHub();

        // Act
        ResultadoGuardadoPerfilDto guardado = await hub.GuardarPerfil(EntornoConexionRig.PerfilHamlib());
        IReadOnlyList<PerfilRadio> perfiles = await hub.ListarPerfiles();

        // Assert
        guardado.Exito.Should().BeTrue();
        perfiles.Should().ContainSingle();
    }

    [Fact]
    public async Task Hub_GuardarPerfilConNombreRepetido_DevuelveElConflicto()
    {
        // Arrange
        HubRig hub = CrearHub();
        await hub.GuardarPerfil(EntornoConexionRig.PerfilHamlib());

        // Act
        ResultadoGuardadoPerfilDto repetido = await hub.GuardarPerfil(EntornoConexionRig.PerfilHamlib());

        // Assert
        repetido.Exito.Should().BeFalse();
        repetido.NombreDuplicado.Should().BeTrue();
    }

    [Fact]
    public async Task Hub_ActivarPerfil_ConectaYDevuelveElResultado()
    {
        // Arrange
        HubRig hub = CrearHub();
        ResultadoGuardadoPerfilDto guardado = await hub.GuardarPerfil(EntornoConexionRig.PerfilHamlib());

        // Act
        ResultadoActivacionDto resultado = await hub.ActivarPerfil(guardado.Perfil!.Id);

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.CodigoMensaje.Should().Be(TextosControlRig.Codigos.ConectadoHamlib);
        hub.ObtenerEstadoControlRig().Conectado.Should().BeTrue();
        hub.ObtenerEstadoControlRig().PerfilActivoId.Should().Be(guardado.Perfil.Id);
    }

    [Fact]
    public async Task Hub_EliminarPerfil_PideConfirmacionYLuegoElimina()
    {
        // Arrange
        HubRig hub = CrearHub();
        ResultadoGuardadoPerfilDto guardado = await hub.GuardarPerfil(EntornoConexionRig.PerfilHamlib());

        // Act
        string sinConfirmar = await hub.EliminarPerfil(guardado.Perfil!.Id, false);
        string confirmado = await hub.EliminarPerfil(guardado.Perfil.Id, true);

        // Assert
        sinConfirmar.Should().Be("RequiereConfirmacion");
        confirmado.Should().Be("Hecho");
        (await hub.ListarPerfiles()).Should().BeEmpty();
    }

    [Fact]
    public async Task Hub_ProbarPtt_SinElTokenDeSesionLocal_SeRechazaYNoTransmite()
    {
        // Arrange
        HubRig hub = CrearHub();

        // Act
        Func<Task> sinToken = async () => await hub.ProbarPtt(EntornoConexionRig.PerfilHamlib(), 100);
        Func<Task> tokenFalso = async () => await hub.ProbarPtt(EntornoConexionRig.PerfilHamlib(), 100, "token-falso");

        // Assert
        await sinToken.Should().ThrowAsync<HubException>().WithMessage("*token de sesion local*");
        await tokenFalso.Should().ThrowAsync<HubException>().WithMessage("*token de sesion local*");
    }

    [Fact]
    public async Task Hub_ProbarCatYProbarPtt_DevuelvenElResultado()
    {
        // Arrange
        HubRig hub = CrearHub();

        // Act
        ResultadoPruebaCat cat = await hub.ProbarCat(EntornoConexionRig.PerfilHamlib());
        ResultadoPruebaPtt ptt = await hub.ProbarPtt(EntornoConexionRig.PerfilHamlib(), 100, _token.Token);

        // Assert
        cat.Exito.Should().BeTrue();
        ptt.Exito.Should().BeTrue();
        ptt.PttLiberado.Should().BeTrue();
    }

    [Fact]
    public async Task Hub_ExportarEImportar_LosImportadosQuedanPendientes()
    {
        // Arrange
        HubRig hub = CrearHub();
        await hub.GuardarPerfil(EntornoConexionRig.PerfilHamlib("HF"));
        string json = await hub.ExportarPerfiles();

        // Act
        ResultadoImportacionDto importado = await hub.ImportarPerfiles(json);
        IReadOnlyList<PerfilRadio> perfiles = await hub.ListarPerfiles();

        // Assert
        importado.Importados.Should().Be(1);
        perfiles.Should().Contain(p => p.Estado == EstadoAprobacionPerfil.Pendiente && p.Origen == OrigenPerfil.Importado);
    }

    [Fact]
    public async Task Hub_AprobarPerfilPendiente_LoDejaActivable()
    {
        // Arrange
        HubRig hub = CrearHub();
        RadioAficionado.Aplicacion.ControlRig.ResultadoGuardadoPerfil remoto =
            await _entorno.Servicio.GuardarPerfilAsync(EntornoConexionRig.PerfilHamlib(), esLocal: false);

        // Act
        string resultado = await hub.AprobarPerfil(remoto.Perfil!.Id, _token.Token);

        // Assert
        resultado.Should().Be("Hecho");
        (await hub.ListarPerfiles()).Single().EsActivable.Should().BeTrue();
    }

    [Fact]
    public async Task Hub_OrdenesQueCambianLaConfiguracion_SeRechazanSiNoVienenDelPropioEquipo()
    {
        // Arrange
        HubRig hub = CrearHub(IPAddress.Parse("203.0.113.9"));

        // Act
        Func<Task> guardar = async () => await hub.GuardarPerfil(EntornoConexionRig.PerfilHamlib());
        Func<Task> activar = async () => await hub.ActivarPerfil(Guid.NewGuid());
        Func<Task> aprobar = async () => await hub.AprobarPerfil(Guid.NewGuid());
        Func<Task> probarPtt = async () => await hub.ProbarPtt(EntornoConexionRig.PerfilHamlib());

        // Assert
        await guardar.Should().ThrowAsync<HubException>().WithMessage("*No autorizado*");
        await activar.Should().ThrowAsync<HubException>();
        await aprobar.Should().ThrowAsync<HubException>();
        await probarPtt.Should().ThrowAsync<HubException>();
        (await _entorno.Repositorio.ListarAsync()).Should().BeEmpty();
        _entorno.Fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task Hub_Diagnostico_DevuelveLosIntercambiosComoListaYComoTexto()
    {
        // Arrange
        HubRig hub = CrearHub();
        ResultadoGuardadoPerfilDto guardado = await hub.GuardarPerfil(EntornoConexionRig.PerfilHamlib());
        await hub.ActivarPerfil(guardado.Perfil!.Id);
        _entorno.Fabrica.Creados[0].Control.EmitirIntercambio("f", "14074000");

        // Act
        IReadOnlyList<IntercambioCat> lista = hub.ObtenerDiagnosticoCat(10);
        string texto = hub.ObtenerDiagnosticoCatTexto(10);

        // Assert
        lista.Should().ContainSingle(i => i.Orden == "f");
        texto.Should().Contain("falso > f < 14074000");
    }

    [Fact]
    public async Task Hub_ActivarRespaldo_TrasFallarElMotor()
    {
        // Arrange
        HubRig hub = CrearHub();
        ResultadoGuardadoPerfilDto guardado = await hub.GuardarPerfil(EntornoConexionRig.PerfilHamlib());
        await hub.ActivarPerfil(guardado.Perfil!.Id);
        _entorno.Motor.SimularNoDisponible("fallo");
        hub.ObtenerEstadoControlRig().RespaldoDisponible.Should().BeTrue();

        // Act
        ResultadoActivacionDto resultado = await hub.ActivarRespaldo();

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.ModoRespaldo.Should().BeTrue();
    }

    [Fact]
    public async Task Hub_SinServicioDeConexion_LasOrdenesNuevasLanzanHubException()
    {
        // Arrange
        ServicioEstadoOperacion heredado = new(
            new Mock<IAudioPipeline>().Object,
            new Mock<IServicioWaterfall>().Object,
            new Mock<ILogger<ServicioEstadoOperacion>>().Object);
        HubRig hub = new(heredado);

        // Act
        Func<Task> accion = async () => await hub.ObtenerCatalogoRadios();

        // Assert
        await accion.Should().ThrowAsync<HubException>();
    }

    public async ValueTask DisposeAsync()
    {
        await _estado.DisposeAsync();
        await _entorno.DisposeAsync();
    }
}
