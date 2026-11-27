using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Escritorio.Rig;
using RadioAficionado.Escritorio.ViewModels;
using RadioAficionado.Nativo.Rig;

namespace RadioAficionado.Escritorio.Tests.Rig;

/// <summary>
/// Pruebas del panel de radio en modo "cliente del Servicio" (PRP control-rig-hamlib, Fase 6) y de la composicion de DI de Escritorio.
/// </summary>
[Collection("IdiomaEscritorio")]
public sealed class PanelRigViewModelServicioTests
{
    private readonly ConexionHubFalsa _hub = new();
    private readonly ClienteRigServicio _cliente;
    private readonly Mock<IAudioPipeline> _audio = new();
    private readonly Mock<IServicioWaterfall> _waterfall = new();
    private readonly LocalizadorFalso _localizador = new();

    public PanelRigViewModelServicioTests()
    {
        _audio.Setup(a => a.ObtenerDispositivosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<DispositivoAudio>());
        _cliente = new ClienteRigServicio(_hub, _localizador);
        _hub.Responder("ObtenerEstadoControlRig", _ => new EstadoControlRigServicioDto("Desconectado", false, false, "Detenido", false, null, "", ""));
    }

    private void ConPerfiles(params PerfilRadio[] perfiles)
    {
        _hub.Responder("ListarPerfiles", _ => (IReadOnlyList<PerfilRadio>)perfiles.ToList());
    }

    private PanelRigViewModel Crear() => new(_audio.Object, _waterfall.Object, NullLogger<PanelRigViewModel>.Instance, _cliente, _cliente);

    private static ResultadoActivacionServicioDto Activacion(bool exito, string resultado = "Hecho", string mensaje = "Conectado", bool respaldo = false) =>
        new(exito, resultado, "codigo", mensaje, respaldo);

    [Fact]
    public async Task Constructor_CargaLosPerfilesDelServicioYSeleccionaElPrimeroActivable()
    {
        // Arrange
        ConPerfiles(PerfilesDePrueba.Pendiente("A pendiente"), PerfilesDePrueba.Aprobado("B aprobado"));

        // Act
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Assert
        panel.ModoServicio.Should().BeTrue();
        panel.PerfilesDisponibles.Should().HaveCount(2);
        panel.PerfilSeleccionado!.Texto.Should().StartWith("B aprobado");
        panel.PerfilesDisponibles.First().Texto.Should().Contain("pendiente de aprobar");
        panel.MostrarEstadoVacio.Should().BeFalse();
        panel.CargandoPerfiles.Should().BeFalse();
    }

    [Fact]
    public async Task Constructor_SinPerfiles_MuestraElEstadoVacioConLaDireccionDeLaPantallaDeRadio()
    {
        // Arrange
        ConPerfiles();

        // Act
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Assert
        panel.MostrarEstadoVacio.Should().BeTrue();
        panel.TextoSinPerfiles.Should().Contain("http://localhost:5200/es/Operacion/Radio");
        panel.TextoAyudaRadio.Should().Contain("http://localhost:5200/es/Operacion/Radio");
    }

    [Fact]
    public async Task Constructor_ElServicioNoEstaDisponible_MuestraElErrorExplicativoYNoHayEstadoVacio()
    {
        // Arrange
        _localizador.Resultado = new ResultadoLocalizacionServicio(false, false, "servicio_no_encontrado", "Inicia el Servicio a mano.");

        // Act
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Assert
        panel.ErrorServicio.Should().Contain("Inicia el Servicio a mano.");
        panel.EstadoConexionDetalle.Should().Contain("Inicia el Servicio a mano.");
        panel.MostrarEstadoVacio.Should().BeFalse("el problema es el Servicio, no la falta de perfiles");
        panel.Conectado.Should().BeFalse();
    }

    [Fact]
    public async Task Conectar_ActivaElPerfilSeleccionadoEnElServicio()
    {
        // Arrange
        PerfilRadio perfil = PerfilesDePrueba.Aprobado("HF");
        ConPerfiles(perfil);
        _hub.Responder("ActivarPerfil", _ => Activacion(true));
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Act
        await panel.ConectarCommand.ExecuteAsync(null);

        // Assert
        panel.Conectado.Should().BeTrue();
        panel.ModoRespaldo.Should().BeFalse();
        panel.TipoConexion.Should().Contain("HF");
        _hub.Llamadas.Should().Contain(l => l.Metodo == "ActivarPerfil" && (Guid)l.Argumentos[0]! == perfil.Id);
        panel.Dispose();
    }

    [Fact]
    public async Task Conectar_ElServicioUsaElRespaldo_LaPantallaIndicaModoRespaldo()
    {
        // Arrange
        ConPerfiles(PerfilesDePrueba.Aprobado("HF"));
        _hub.Responder("ActivarPerfil", _ => Activacion(true, mensaje: "Modo respaldo", respaldo: true));
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Act
        await panel.ConectarCommand.ExecuteAsync(null);

        // Assert
        panel.ModoRespaldo.Should().BeTrue();
        panel.TextoModoRespaldo.Should().Contain("RESPALDO");
        panel.Dispose();
    }

    [Fact]
    public async Task Conectar_SinPerfilSeleccionado_PideElegirUnoYNoLlamaAlServicio()
    {
        // Arrange
        ConPerfiles();
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Act
        await panel.ConectarCommand.ExecuteAsync(null);

        // Assert
        panel.Conectado.Should().BeFalse();
        panel.EstadoConexionDetalle.Should().Contain("Elige un perfil");
        _hub.Llamadas.Should().NotContain(l => l.Metodo == "ActivarPerfil");
    }

    [Fact]
    public async Task Conectar_PerfilPendienteDeAprobacion_ExplicaQueHayQueAprobarloEnElPcDeCasa()
    {
        // Arrange
        ConPerfiles(PerfilesDePrueba.Pendiente());
        _hub.Responder("ActivarPerfil", _ => Activacion(false, "Pendiente", "pendiente"));
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Act
        await panel.ConectarCommand.ExecuteAsync(null);

        // Assert
        panel.Conectado.Should().BeFalse();
        panel.EstadoConexionDetalle.Should().Contain("aprobación");
    }

    [Fact]
    public async Task Conectar_ElRadioEstaTransmitiendo_PideConfirmarYAlSegundoIntentoLaEnvia()
    {
        // Arrange
        PerfilRadio perfil = PerfilesDePrueba.Aprobado("HF");
        ConPerfiles(perfil);
        int intento = 0;
        _hub.Responder("ActivarPerfil", argumentos =>
        {
            intento++;
            return intento == 1 ? Activacion(false, "RequiereConfirmacion", "confirmar") : Activacion(true);
        });
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Act
        await panel.ConectarCommand.ExecuteAsync(null);
        string trasPrimero = panel.EstadoConexionDetalle;
        await panel.ConectarCommand.ExecuteAsync(null);

        // Assert
        trasPrimero.Should().Contain("transmitiendo");
        panel.Conectado.Should().BeTrue();
        _hub.Llamadas.Where(l => l.Metodo == "ActivarPerfil").Select(l => (bool)l.Argumentos[1]!).Should().Equal(false, true);
        panel.Dispose();
    }

    [Fact]
    public async Task Conectar_ElServicioFalla_MuestraElErrorYNoQuedaConectado()
    {
        // Arrange
        ConPerfiles(PerfilesDePrueba.Aprobado("HF"));
        _hub.Responder("ActivarPerfil", _ => throw new InvalidOperationException("conexion perdida con el Servicio"));
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Act
        await panel.ConectarCommand.ExecuteAsync(null);

        // Assert
        panel.Conectado.Should().BeFalse();
        panel.ErrorServicio.Should().Contain("conexion perdida con el Servicio");
        panel.Conectando.Should().BeFalse();
    }

    [Fact]
    public async Task Conectar_YDespuesDesconectar_DesconectaElRadioDelServicio()
    {
        // Arrange
        ConPerfiles(PerfilesDePrueba.Aprobado("HF"));
        _hub.Responder("ActivarPerfil", _ => Activacion(true));
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;
        await panel.ConectarCommand.ExecuteAsync(null);

        // Act
        await panel.ConectarCommand.ExecuteAsync(null);

        // Assert
        panel.Conectado.Should().BeFalse();
        _hub.Llamadas.Should().Contain(l => l.Metodo == "DesconectarRig");
        panel.Dispose();
    }

    [Fact]
    public async Task CambiarPtt_ElServicioLoRechazaPorOtroCliente_MuestraElMotivoExplicado()
    {
        // Arrange
        ConPerfiles(PerfilesDePrueba.Aprobado("HF"));
        _hub.Responder("ActivarPerfil", _ => Activacion(true));
        _hub.Responder("CambiarPtt", _ => throw new InvalidOperationException("El PTT lo mantiene otro cliente (web)."));
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;
        await panel.ConectarCommand.ExecuteAsync(null);

        // Act
        await panel.CambiarPttCommand.ExecuteAsync(null);

        // Assert
        panel.EstadoConexionDetalle.Should().Contain("otro cliente");
        panel.Transmitiendo.Should().BeFalse();
        panel.Dispose();
    }

    [Fact]
    public async Task AlDesconectarElRadioOtroCliente_ElPanelPasaADesconectado()
    {
        // Arrange
        ConPerfiles(PerfilesDePrueba.Aprobado("HF"));
        _hub.Responder("ActivarPerfil", _ => Activacion(true));
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;
        await panel.ConectarCommand.ExecuteAsync(null);

        // Act
        _hub.EmitirRadio(false, "Desconectado desde la web");

        // Assert
        panel.Conectado.Should().BeFalse();
        panel.EstadoConexionDetalle.Should().Be("Desconectado desde la web");
        panel.Dispose();
    }

    [Fact]
    public async Task ElPanelEnModoServicio_NoCreaClientesDeHardware()
    {
        // Arrange
        ConPerfiles(PerfilesDePrueba.Aprobado("HF"));
        _hub.Responder("ActivarPerfil", _ => Activacion(true));
        PanelRigViewModel panel = Crear();
        await panel.TareaInicial;

        // Act
        await panel.ConectarCommand.ExecuteAsync(null);
        await panel.TestConexionCommand.ExecuteAsync(null);

        // Assert: todo el camino de control es el cliente del Servicio; el modo antiguo (CAT directo) no tiene entrada.
        _cliente.Should().BeAssignableTo<IControlRig>();
        _cliente.GetType().Should().NotBe(typeof(ClienteCatSerial)).And.NotBe(typeof(ClienteRigctld));
        typeof(ClienteRigServicio).Assembly.GetTypes()
            .Where(t => t.Namespace == "RadioAficionado.Escritorio.Rig")
            .SelectMany(t => t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
            .Select(f => f.FieldType)
            .Should().NotContain(new[] { typeof(ClienteCatSerial), typeof(ClienteRigctld) });
        panel.Dispose();
    }

    // ---------------------------------------------------------------- composicion de DI

    [Fact]
    public async Task ConfiguracionRigEscritorio_IControlRigResuelveAClienteRigServicioSinClientesDeHardware()
    {
        // Arrange
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AgregarControlRigEscritorio();

        // Act
        await using ServiceProvider proveedor = servicios.BuildServiceProvider();
        IControlRig control = proveedor.GetRequiredService<IControlRig>();

        // Assert
        control.Should().BeOfType<ClienteRigServicio>();
        proveedor.GetRequiredService<IClientePerfilesRig>().Should().BeSameAs(control);
        proveedor.GetRequiredService<ILocalizadorServicioLocal>().Should().BeOfType<LocalizadorServicioLocal>();
        servicios.Select(d => d.ServiceType).Concat(servicios.Select(d => d.ImplementationType).OfType<Type>())
            .Should().NotContain(new[] { typeof(ClienteCatSerial), typeof(ClienteRigctld) });
    }

    [Fact]
    public async Task ConfiguracionRigEscritorio_ElPanelDeRadioSeConstruyeConElConstructorDeServicio()
    {
        // Arrange
        ServiceCollection servicios = new();
        servicios.AddLogging();
        servicios.AgregarControlRigEscritorio();
        servicios.AddSingleton(_audio.Object);
        servicios.AddSingleton(_waterfall.Object);
        servicios.AddTransient<PanelRigViewModel>();

        // Act
        await using ServiceProvider proveedor = servicios.BuildServiceProvider();
        PanelRigViewModel panel = proveedor.GetRequiredService<PanelRigViewModel>();

        // Assert
        panel.ModoServicio.Should().BeTrue("la inyeccion de dependencias elige el constructor de cliente del Servicio");
        panel.Dispose();
    }

    [Fact]
    public void PanelRigViewModel_ConstructorAntiguo_SigueExistentePeroSinModoServicio()
    {
        // Act
        PanelRigViewModel antiguo = new(_audio.Object, _waterfall.Object, NullLogger<PanelRigViewModel>.Instance);

        // Assert
        antiguo.ModoServicio.Should().BeFalse();
        antiguo.Dispose();
    }

    [Fact]
    public async Task PanelDxCluster_SintonizarSpot_UsaElControlDelServicioSiHayRadio()
    {
        // Arrange
        Mock<IControlRig> control = new();
        control.SetupGet(c => c.EstaConectado).Returns(true);
        Mock<IDxCluster> cluster = new();
        PanelDxClusterViewModel panel = new(cluster.Object, NullLogger<PanelDxClusterViewModel>.Instance, control.Object);
        SpotDxVm spot = new() { IndicativoDx = "EA1XYZ", FrecuenciaDisplay = "14.074 MHz", FrecuenciaOriginal = Frecuencia.DesdeHz(14_074_000) };

        // Act
        await panel.SintonizarSpotCommand.ExecuteAsync(spot);

        // Assert
        control.Verify(c => c.CambiarFrecuenciaAsync(It.Is<Frecuencia>(f => f.Hz == 14_074_000), It.IsAny<CancellationToken>()), Times.Once);
        panel.TextoEstado.Should().Contain("Sintonizado");
    }

    [Fact]
    public async Task PanelDxCluster_SintonizarSpot_SinRadioSoloInforma()
    {
        // Arrange
        Mock<IControlRig> control = new();
        control.SetupGet(c => c.EstaConectado).Returns(false);
        PanelDxClusterViewModel conControl = new(new Mock<IDxCluster>().Object, NullLogger<PanelDxClusterViewModel>.Instance, control.Object);
        PanelDxClusterViewModel sinControl = new(new Mock<IDxCluster>().Object, NullLogger<PanelDxClusterViewModel>.Instance);
        SpotDxVm spot = new() { IndicativoDx = "EA1XYZ", FrecuenciaDisplay = "14.074 MHz", FrecuenciaOriginal = Frecuencia.DesdeHz(14_074_000) };

        // Act
        await conControl.SintonizarSpotCommand.ExecuteAsync(spot);
        await sinControl.SintonizarSpotCommand.ExecuteAsync(spot);

        // Assert
        control.Verify(c => c.CambiarFrecuenciaAsync(It.IsAny<Frecuencia>(), It.IsAny<CancellationToken>()), Times.Never);
        conControl.TextoEstado.Should().Contain("no hay radio conectado");
        sinControl.TextoEstado.Should().Contain("no hay radio conectado");
    }

    [Fact]
    public async Task PanelDxCluster_SintonizarSpot_ElServicioFalla_MuestraElMotivoSinLanzar()
    {
        // Arrange
        Mock<IControlRig> control = new();
        control.SetupGet(c => c.EstaConectado).Returns(true);
        control.Setup(c => c.CambiarFrecuenciaAsync(It.IsAny<Frecuencia>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("sin conexion"));
        PanelDxClusterViewModel panel = new(new Mock<IDxCluster>().Object, NullLogger<PanelDxClusterViewModel>.Instance, control.Object);
        SpotDxVm spot = new() { IndicativoDx = "EA1XYZ", FrecuenciaDisplay = "14.074 MHz", FrecuenciaOriginal = Frecuencia.DesdeHz(14_074_000) };

        // Act
        await panel.SintonizarSpotCommand.ExecuteAsync(spot);

        // Assert
        panel.TextoEstado.Should().Contain("sin conexion");
    }
}
