using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Nativo.Rig.Cat;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Fase 0 del PRP de control de radio: pruebas de caracterizacion del control de radio ACTUAL
/// (<see cref="ClienteRigctld"/>, deteccion de protocolo del CAT nativo y los 41 modelos), antes de modificar nada.
/// Describen lo que hace hoy el codigo, incluidas sus carencias; si una cambia a proposito hay que actualizar la prueba y la spec.
/// </summary>
[Trait("Category", "Caracterizacion")]
public sealed class ControlRigCaracterizacionTests
{
    private static ClienteRigctld CrearCliente(int intervaloPollingMs = 60_000)
    {
        return new ClienteRigctld(new ConfiguracionRig { IntervaloPollingMs = intervaloPollingMs, TimeoutMs = 2000 });
    }

    [Fact]
    public async Task ObtenerEstado_ServidorRigctld_LeeFrecuenciaModoYPotencia()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente();
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        EstadoRig estado = await cliente.ObtenerEstadoAsync();

        // Assert
        estado.Frecuencia.Hz.Should().Be(14_074_000);
        estado.Modo.Should().Be(ModoOperacion.SSB);
        estado.SubModo.Should().Be(SubModoOperacion.USB);
        estado.AnchoDeBandaHz.Should().Be(2400);
        estado.PotenciaVatios.Should().BeApproximately(50.0, 0.001);
        estado.Transmitiendo.Should().BeFalse();
        estado.VfoActivo.Should().Be('A');
    }

    [Fact]
    public async Task CambiarFrecuencia_Conectado_EnviaOrdenFEnHz()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente();
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        await cliente.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(7_074_000));

        // Assert
        servidor.Comandos.Should().Contain("F 7074000");
    }

    [Fact]
    public async Task CambiarPtt_Activar_EnviaOrdenT1()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente();
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        await cliente.CambiarPttAsync(true);

        // Assert
        servidor.Comandos.Should().Contain("T 1");
    }

    [Fact]
    public async Task CambiarPttDtrYRts_Activar_SoloEnvianLaOrdenTDeCat()
    {
        // Arrange: hallazgo verificado en el PRP: DTR y RTS no manejan las lineas, solo repiten la orden T.
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente();
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        await cliente.CambiarPttDtrAsync(true);
        await cliente.CambiarPttRtsAsync(false);

        // Assert
        servidor.Comandos.Should().Equal("T 1", "T 0");
    }

    [Fact]
    public async Task ModeloRadio_TrasConectar_SigueSiendoNull()
    {
        // Arrange: carencia actual: ClienteRigctld nunca rellena el modelo.
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente();

        // Act
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Assert
        cliente.EstaConectado.Should().BeTrue();
        cliente.ModeloRadio.Should().BeNull();
    }

    [Fact]
    public async Task ActivarSplit_Activar_EnviaSConVfoB()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente();
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        await cliente.ActivarSplitAsync(true);

        // Assert
        servidor.Comandos.Should().Contain("S 1 VFOB");
    }

    [Fact]
    public async Task CambiarFrecuencia_ServidorResponde_RprtNegativo_LanzaInvalidOperation()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        servidor.Respuestas["F 7074000"] = new[] { "RPRT -1" };
        await using ClienteRigctld cliente = CrearCliente();
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        Func<Task> accion = async () => await cliente.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(7_074_000));

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ObtenerEstado_ElMotorCierraLaConexion_LanzaIOException()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente();
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);
        servidor.CerrarAlSiguienteComando = true;

        // Act
        Func<Task> accion = async () => await cliente.ObtenerEstadoAsync();

        // Assert
        await accion.Should().ThrowAsync<IOException>();
    }

    [Fact]
    public async Task Polling_ConectadoYConCambio_DisparaEstadoCambiado()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente(intervaloPollingMs: 40);
        TaskCompletionSource<EstadoRig> recibido = new(TaskCreationOptions.RunContinuationsAsynchronously);
        cliente.EstadoCambiado += (_, estado) => recibido.TrySetResult(estado);

        // Act
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);
        Task completada = await Task.WhenAny(recibido.Task, Task.Delay(3000));

        // Assert
        completada.Should().Be(recibido.Task);
        (await recibido.Task).Frecuencia.Hz.Should().Be(14_074_000);
    }

    [Fact]
    public async Task Polling_ElMotorCae_TerminaEnSilencioSinAvisarAlLlamante()
    {
        // Arrange: carencia actual: si el motor cae durante el polling, el bucle acaba sin evento ni reintento.
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente(intervaloPollingMs: 40);
        int eventos = 0;
        cliente.EstadoCambiado += (_, _) => Interlocked.Increment(ref eventos);
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);
        await servidor.EsperarComandoAsync(c => c == "f");
        int eventosAntes = Volatile.Read(ref eventos);

        // Act
        servidor.CerrarAlSiguienteComando = true;
        await Task.Delay(400);

        // Assert
        Volatile.Read(ref eventos).Should().Be(eventosAntes);
    }

    [Fact]
    public async Task DesconectarAsync_Conectado_DejaDeEstarConectado()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = CrearCliente();
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        await cliente.DesconectarAsync();

        // Assert
        cliente.EstaConectado.Should().BeFalse();
    }

    [Fact]
    public void FabricaProtocoloCat_ModelosConProtocolo_SonExactamente41()
    {
        // Arrange
        IEnumerable<ModeloRadio> modelos = Enum.GetValues<ModeloRadio>().Where(m => m != ModeloRadio.Automatico);

        // Act
        int conProtocolo = modelos.Count(m => FabricaProtocoloCat.Crear(m) is not null);

        // Assert
        conProtocolo.Should().Be(41);
    }

    [Fact]
    public void FabricaProtocoloCat_FlexRadioYAutomatico_NoTienenProtocolo()
    {
        // Act & Assert
        FabricaProtocoloCat.Crear(ModeloRadio.Automatico).Should().BeNull();
        FabricaProtocoloCat.Crear(ModeloRadio.Flex6400).Should().BeNull();
        FabricaProtocoloCat.Crear(ModeloRadio.Flex6600).Should().BeNull();
        FabricaProtocoloCat.Crear(ModeloRadio.Flex6700).Should().BeNull();
    }

    [Fact]
    public async Task Autodeteccion_NingunRadioResponde_DevuelveNull()
    {
        // Arrange: es lo que ocurria en el log del 2026-04-11: la deteccion falla (null) y la conexion seguia "abierta" sin protocolo.
        EnviarYLeerCat sinRespuesta = (_, _, _) => throw new TimeoutException("sin respuesta");

        // Act
        IProtocoloCat? protocolo = await DetectorProtocoloCat.DetectarAsync(sinRespuesta);

        // Assert
        protocolo.Should().BeNull();
    }

    [Fact]
    public async Task Autodeteccion_RespuestaEstiloYaesu_DetectaYaesu()
    {
        // Arrange
        EnviarYLeerCat yaesu = (_, _, _) => Task.FromResult(Encoding.ASCII.GetBytes("FA00014074000;"));

        // Act
        IProtocoloCat? protocolo = await DetectorProtocoloCat.DetectarAsync(yaesu);

        // Assert
        protocolo.Should().BeOfType<ProtocoloYaesu>();
    }

    [Fact]
    public async Task Autodeteccion_RadioKenwood_SeDetectaComoYaesuPorqueUsanLaMismaOrden()
    {
        // Arrange: limitacion conocida: Yaesu y Kenwood responden igual a FA; y Yaesu se prueba primero.
        EnviarYLeerCat kenwood = (_, _, _) => Task.FromResult(Encoding.ASCII.GetBytes("FA00014074000;"));

        // Act
        IProtocoloCat? protocolo = await DetectorProtocoloCat.DetectarAsync(kenwood);

        // Assert
        protocolo.Should().NotBeOfType<ProtocoloKenwood>();
    }

    [Fact]
    public async Task ConectarAsync_PuertoInexistente_NoDejaElClienteConectado()
    {
        // Arrange
        ClienteCatSerial cliente = new(new ConfiguracionPuertoSerie { PuertoSerie = "COM998", Modelo = ModeloRadio.Automatico });

        // Act
        Func<Task> accion = async () => await cliente.ConectarAsync();

        // Assert
        await accion.Should().ThrowAsync<Exception>();
        cliente.EstaConectado.Should().BeFalse();
    }
}
