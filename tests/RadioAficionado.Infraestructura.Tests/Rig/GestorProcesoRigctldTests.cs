using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas de <see cref="GestorProcesoRigctld"/> con procesos simulados: arranque, vigilancia, reinicio,
/// disyuntor y parada limpia. Las pruebas con el motor real (modelo Dummy) estan en <see cref="GestorProcesoRigctldRealTests"/>.
/// </summary>
public sealed class GestorProcesoRigctldTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-gestor-" + Guid.NewGuid().ToString("N"));

    private static PerfilRadio Dummy() => new() { Nombre = "Prueba", Fabricante = "Hamlib", NombreModelo = "Dummy", IdModeloHamlib = 1 };

    private static Task SinEspera(TimeSpan espera, CancellationToken ct) => Task.CompletedTask;

    private static async Task<bool> EsperarAsync(Func<bool> condicion, int milisegundos = 4000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite)
        {
            if (condicion())
            {
                return true;
            }

            await Task.Delay(20);
        }

        return condicion();
    }

    private static bool PuertoAbierto(int puerto)
    {
        try
        {
            using TcpClient cliente = new();
            cliente.Connect(IPAddress.Loopback, puerto);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    [Fact]
    public async Task IniciarAsync_ProcesoArranca_QuedaFuncionandoEnLoopback()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);

        // Act
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());

        // Assert
        resultado.Exito.Should().BeTrue();
        gestor.Estado.Should().Be(EstadoMotorRig.Funcionando);
        gestor.PuertoTcp.Should().Be(resultado.Puerto);
        fabrica.Procesos[0].Argumentos.Should().ContainInOrder("-T", "127.0.0.1");
        fabrica.Rutas[0].Should().Be("C:\\falso\\rigctld.exe");
    }

    [Fact]
    public async Task IniciarAsync_HamlibNoInstalado_FallaYDejaElMotorNoDisponible()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(false), fabrica, esperar: SinEspera);

        // Act
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Motivo.Should().Contain("no esta instalado");
        gestor.Estado.Should().Be(EstadoMotorRig.NoDisponible);
        fabrica.Procesos.Should().BeEmpty();
    }

    [Fact]
    public async Task IniciarAsync_ElProcesoTerminaAlArrancar_DevuelveElMotivoSinReintentarEnBucle()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => false, "rig_open: Access is denied");
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);

        // Act
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy() with { Puerto = "COM3", Baudios = 9600 });
        await Task.Delay(300);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Motivo.Should().Contain("ocupado");
        fabrica.Procesos.Should().HaveCount(1);
        gestor.Estado.Should().Be(EstadoMotorRig.Detenido);
        gestor.UltimoError.Should().Contain("ocupado");
    }

    [Fact]
    public async Task IniciarAsync_ElMotorEscuchaPeroNoPudoAbrirElRadio_FallaConElMotivo()
    {
        // Arrange: rigctld sigue escuchando aunque el puerto no exista; solo lo dice por su salida (verificado con Hamlib 4.6.1).
        FabricaProcesoFalsa fabrica = new(_ => true) { LineaAlArrancar = "serial_open: serial port COM997 does not exist" };
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);

        // Act
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy() with { Puerto = "COM997" });

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Motivo.Should().Contain("COM997");
        gestor.Estado.Should().Be(EstadoMotorRig.Detenido);
        fabrica.Procesos[0].FueMatado.Should().BeTrue();
    }

    [Theory]
    [InlineData("serial_open: serial port COM997 does not exist", true)]
    [InlineData("rig.c(1176):rig_open returning2(-6) IO error", true)]
    [InlineData(" COM997 No such file or directory ", true)]
    [InlineData("serial_open: Access is denied.", true)]
    [InlineData("rig.c(1200):rig_open returning(0) ", false)]
    [InlineData("rig_open: async_data_enable=0, async_data_supported=0", false)]
    [InlineData("**2:newcat.c(522):newcat_init returning(0) ", false)]
    public void DetectarFalloDeApertura_LineasDeHamlib_DistingueFalloYExito(string linea, bool esFallo)
    {
        // Act
        string? resultado = GestorProcesoRigctld.DetectarFalloDeApertura(new[] { linea });

        // Assert
        (resultado is not null).Should().Be(esFallo);
    }

    [Fact]
    public async Task IniciarAsync_PerfilConPuertoMalicioso_NoLlegaAlProceso()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);

        // Act
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy() with { Puerto = "-m" });

        // Assert
        resultado.Exito.Should().BeFalse();
        fabrica.Procesos.Should().BeEmpty();
    }

    [Fact]
    public async Task Supervision_ElMotorCae_SeReiniciaYAvisaParaReconectar()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);
        TaskCompletionSource<int> reiniciado = new(TaskCreationOptions.RunContinuationsAsynchronously);
        gestor.MotorReiniciado += (_, puerto) => reiniciado.TrySetResult(puerto);
        await gestor.IniciarAsync(Dummy());

        // Act
        fabrica.Procesos[0].Caer();
        Task terminada = await Task.WhenAny(reiniciado.Task, Task.Delay(5000));

        // Assert
        terminada.Should().Be(reiniciado.Task);
        fabrica.Procesos.Should().HaveCount(2);
        gestor.Estado.Should().Be(EstadoMotorRig.Funcionando);
        gestor.PuertoTcp.Should().Be(await reiniciado.Task);
    }

    [Fact]
    public async Task Supervision_CincoFallosSeguidos_DejaDeReiniciarYDiceMotorNoDisponible()
    {
        // Arrange: el primer arranque va bien y todos los siguientes fallan.
        FabricaProcesoFalsa fabrica = new(intento => intento == 1, "fallo simulado");
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);
        await gestor.IniciarAsync(Dummy());

        // Act
        fabrica.Procesos[0].Caer();
        bool seAbrio = await EsperarAsync(() => gestor.Estado == EstadoMotorRig.NoDisponible);
        int procesosAlAbrirse = fabrica.Procesos.Count;
        await Task.Delay(300);

        // Assert
        seAbrio.Should().BeTrue();
        gestor.UltimoError.Should().Contain("motor no disponible");
        fabrica.Procesos.Count.Should().Be(procesosAlAbrirse);
        fabrica.Procesos.Count.Should().BeLessThanOrEqualTo(5);
    }

    [Fact]
    public async Task Supervision_ElDisyuntorAbiertoNoReintentaMasAunqueSigaCayendo()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(intento => intento == 1);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, disyuntor: new DisyuntorMotor(), esperar: SinEspera);
        await gestor.IniciarAsync(Dummy());

        // Act
        fabrica.Procesos[0].Caer();
        await EsperarAsync(() => gestor.Estado == EstadoMotorRig.NoDisponible);
        int antes = fabrica.Procesos.Count;
        await Task.Delay(500);

        // Assert
        fabrica.Procesos.Count.Should().Be(antes);
    }

    [Fact]
    public async Task DetenerAsync_MotorEnMarcha_MataElProcesoYLiberaElPuerto()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());

        // Act
        await gestor.DetenerAsync();

        // Assert
        fabrica.Procesos[0].FueMatado.Should().BeTrue();
        gestor.Estado.Should().Be(EstadoMotorRig.Detenido);
        gestor.PuertoTcp.Should().BeNull();
        PuertoAbierto(resultado.Puerto).Should().BeFalse();
    }

    [Fact]
    public async Task DetenerAsync_NoReinicia_AunqueElProcesoSeaMatado()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);
        await gestor.IniciarAsync(Dummy());

        // Act
        await gestor.DetenerAsync();
        await Task.Delay(300);

        // Assert
        fabrica.Procesos.Should().HaveCount(1);
    }

    [Fact]
    public async Task IniciarAsync_ConOtroPerfilConElMotorEnMarcha_DetieneAntesElAnterior()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);
        ResultadoArranqueMotor primero = await gestor.IniciarAsync(Dummy());

        // Act
        ResultadoArranqueMotor segundo = await gestor.IniciarAsync(Dummy() with { Nombre = "Otro" });

        // Assert
        fabrica.Procesos[0].FueMatado.Should().BeTrue();
        segundo.Exito.Should().BeTrue();
        PuertoAbierto(primero.Puerto).Should().BeFalse();
        PuertoAbierto(segundo.Puerto).Should().BeTrue();
    }

    [Fact]
    public async Task DisposeAsync_MotorEnMarcha_NoDejaProcesoNiPuertoOcupado()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => true);
        GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());

        // Act
        await gestor.DisposeAsync();

        // Assert
        fabrica.Procesos[0].HaSalido.Should().BeTrue();
        PuertoAbierto(resultado.Puerto).Should().BeFalse();
    }

    [Fact]
    public async Task IniciarAsync_ArchivoPidDeUnProcesoQueNoEsRigctld_NoLoMataYBorraElArchivo()
    {
        // Arrange: el PID es el de este mismo proceso de pruebas; no se llama rigctld y no debe morir.
        Directory.CreateDirectory(_carpeta);
        string rutaPid = Path.Combine(_carpeta, "rigctld.pid");
        await File.WriteAllTextAsync(rutaPid, Environment.ProcessId.ToString());
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, rutaArchivoPid: rutaPid, esperar: SinEspera);

        // Act
        await gestor.IniciarAsync(Dummy());

        // Assert
        File.Exists(rutaPid).Should().BeFalse();
        Environment.ProcessId.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task IniciarAsync_ArchivoPidInvalido_SeIgnoraYSigue()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        string rutaPid = Path.Combine(_carpeta, "rigctld.pid");
        await File.WriteAllTextAsync(rutaPid, "no es un numero");
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, rutaArchivoPid: rutaPid, esperar: SinEspera);

        // Act
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());

        // Assert
        resultado.Exito.Should().BeTrue();
    }

    [Fact]
    public async Task EstadoCambiado_ArranqueYParada_NotificaLosCambios()
    {
        // Arrange
        FabricaProcesoFalsa fabrica = new(_ => true);
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlibFalso(true), fabrica, esperar: SinEspera);
        List<EstadoMotorRig> estados = new();
        gestor.EstadoCambiado += (_, estado) => estados.Add(estado);

        // Act
        await gestor.IniciarAsync(Dummy());
        await gestor.DetenerAsync();

        // Assert
        estados.Should().ContainInOrder(EstadoMotorRig.Arrancando, EstadoMotorRig.Funcionando, EstadoMotorRig.Detenido);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_carpeta))
            {
                Directory.Delete(_carpeta, true);
            }
        }
        catch (IOException)
        {
            // Limpieza de temporales: no es critico.
        }
    }
}

/// <summary>
/// Pruebas con el motor REAL (modelo Dummy, id 1) cuando Hamlib esta instalado en el equipo (por ejemplo la copia de WSJT-X).
/// Si no se encuentra, las pruebas terminan sin comprobar nada (no hay forma de saltarlas dinamicamente con xUnit 2); en ese caso
/// quedan anotadas en PENDIENTES.md. Nunca se descarga ningun binario.
/// </summary>
[Trait("Category", "Hamlib")]
public sealed class GestorProcesoRigctldRealTests
{
    private static InstalacionHamlib? Instalacion => new LocalizadorHamlib().Localizar();

    private static PerfilRadio Dummy() => new() { Nombre = "Dummy real", Fabricante = "Hamlib", NombreModelo = "Dummy", IdModeloHamlib = 1 };

    [Fact]
    public async Task MotorReal_ModeloDummy_ArrancaYResponde()
    {
        // Arrange
        if (Instalacion is null)
        {
            return;
        }

        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlib(), new FabricaProcesoRigctld());

        // Act
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());
        await using ClienteRigctld cliente = new(new ConfiguracionRig { IntervaloPollingMs = 60_000 });
        await cliente.ConectarAsync("127.0.0.1", resultado.Puerto);
        EstadoRig estado = await cliente.ObtenerEstadoAsync();

        // Assert
        resultado.Exito.Should().BeTrue(resultado.Motivo);
        gestor.Estado.Should().Be(EstadoMotorRig.Funcionando);
        estado.Frecuencia.Hz.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task MotorReal_ModeloDummy_ClienteCambiaFrecuenciaModoPttYSplit()
    {
        // Arrange
        if (Instalacion is null)
        {
            return;
        }

        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlib(), new FabricaProcesoRigctld());
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());
        await using ClienteRigctld cliente = new(new ConfiguracionRig { IntervaloPollingMs = 60_000 });
        await cliente.ConectarAsync("127.0.0.1", resultado.Puerto);

        // Act
        await cliente.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(14_074_000));
        await cliente.CambiarModoAsync(ModoOperacion.SSB, SubModoOperacion.USB);
        await cliente.CambiarPttAsync(true);
        EstadoRig conPtt = await cliente.ObtenerEstadoAsync();
        await cliente.CambiarPttAsync(false);
        EstadoRig sinPtt = await cliente.ObtenerEstadoAsync();

        // Assert
        conPtt.Frecuencia.Hz.Should().Be(14_074_000);
        conPtt.Modo.Should().Be(ModoOperacion.SSB);
        conPtt.Transmitiendo.Should().BeTrue();
        sinPtt.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task MotorReal_NoEscuchaFueraDeLoopback()
    {
        // Arrange
        if (Instalacion is null)
        {
            return;
        }

        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlib(), new FabricaProcesoRigctld());
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());
        resultado.Exito.Should().BeTrue(resultado.Motivo);

        List<IPAddress> externas = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .ToList();

        // Act & Assert: por loopback conecta; por cualquier otra direccion del equipo se rechaza.
        using (TcpClient local = new())
        {
            await local.ConnectAsync(IPAddress.Loopback, resultado.Puerto);
            local.Connected.Should().BeTrue();
        }

        foreach (IPAddress direccion in externas)
        {
            using TcpClient externo = new();
            using CancellationTokenSource corte = new(TimeSpan.FromSeconds(3));
            Func<Task> conectar = async () => await externo.ConnectAsync(direccion, resultado.Puerto, corte.Token);
            await conectar.Should().ThrowAsync<Exception>($"el motor no debe escuchar en {direccion}");
        }
    }

    [Fact]
    public async Task MotorReal_DetenerAsync_LiberaElPuertoYTerminaElProceso()
    {
        // Arrange
        if (Instalacion is null)
        {
            return;
        }

        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlib(), new FabricaProcesoRigctld());
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());
        resultado.Exito.Should().BeTrue(resultado.Motivo);

        // Act
        await gestor.DetenerAsync();

        // Assert
        using TcpClient cliente = new();
        Func<Task> conectar = async () => await cliente.ConnectAsync(IPAddress.Loopback, resultado.Puerto);
        await conectar.Should().ThrowAsync<SocketException>();
        gestor.Estado.Should().Be(EstadoMotorRig.Detenido);
    }

    [Fact]
    public async Task MotorReal_PuertoInexistente_AceptaLosArgumentosPeroNoContestaYLaLecturaDeVerificacionLoDetecta()
    {
        // Arrange: todos los -C, -P y -p que construimos son aceptados por rigctld (el motor arranca y escucha). Con un puerto que no existe
        // rigctld sigue escuchando pero no contesta: por eso ServicioConexionRig verifica con una lectura real antes de dar el perfil por activo.
        if (Instalacion is null)
        {
            return;
        }

        PerfilRadio perfil = new()
        {
            Nombre = "FT-891 sin radio",
            Fabricante = "Yaesu",
            NombreModelo = "FT-891",
            IdModeloHamlib = 1036,
            Puerto = "COM997",
            Baudios = 38400,
            BitsDeParada = 2,
            ControlFlujo = ControlFlujoSerie.Hardware,
            MetodoPtt = MetodoPttPerfil.Rts,
            PuertoPtt = "COM997"
        };
        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlib(), new FabricaProcesoRigctld());
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(perfil);
        await using ClienteRigctld cliente = new(new ConfiguracionRig { IntervaloPollingMs = 60_000, TimeoutMs = 5000 });
        await cliente.ConectarAsync("127.0.0.1", resultado.Puerto);
        using CancellationTokenSource limite = new(TimeSpan.FromSeconds(2));

        // Act
        Func<Task> lectura = async () => await cliente.ObtenerEstadoAsync(limite.Token);

        // Assert
        resultado.Exito.Should().BeTrue("rigctld acepta los argumentos y escucha aunque el puerto no exista");
        await lectura.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task MotorReal_SplitSimulado_DesplazaLaFrecuenciaDuranteElPttYLaRestauraDespues()
    {
        // Arrange
        if (Instalacion is null)
        {
            return;
        }

        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlib(), new FabricaProcesoRigctld());
        ResultadoArranqueMotor resultado = await gestor.IniciarAsync(Dummy());
        resultado.Exito.Should().BeTrue(resultado.Motivo);

        ClienteRigctld clienteControl = new(new ConfiguracionRig { IntervaloPollingMs = 60_000 });
        await clienteControl.ConectarAsync("127.0.0.1", resultado.Puerto);
        await using RadioAficionado.Nativo.Rig.Decoradores.ControlRigConSplit control = new(clienteControl, ModoSplit.Simulado, 1500);
        await using ClienteRigctld observador = new(new ConfiguracionRig { IntervaloPollingMs = 60_000 });
        await observador.ConectarAsync("127.0.0.1", resultado.Puerto);
        await control.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(14_074_000));

        // Act
        await control.CambiarPttAsync(true);
        EstadoRig durante = await observador.ObtenerEstadoAsync();
        await control.CambiarPttAsync(false);
        EstadoRig despues = await observador.ObtenerEstadoAsync();

        // Assert
        durante.Transmitiendo.Should().BeTrue();
        durante.Frecuencia.Hz.Should().Be(14_075_500);
        despues.Transmitiendo.Should().BeFalse();
        despues.Frecuencia.Hz.Should().Be(14_074_000);
    }

    [Fact]
    public async Task MotorReal_MatarElProceso_ElGestorLoReiniciaEnMenosDe10Segundos()
    {
        // Arrange
        if (Instalacion is null)
        {
            return;
        }

        await using GestorProcesoRigctld gestor = new(new LocalizadorHamlib(), new FabricaProcesoRigctld());
        TaskCompletionSource<int> reiniciado = new(TaskCreationOptions.RunContinuationsAsynchronously);
        gestor.MotorReiniciado += (_, puerto) => reiniciado.TrySetResult(puerto);
        ResultadoArranqueMotor primero = await gestor.IniciarAsync(Dummy());
        primero.Exito.Should().BeTrue(primero.Motivo);

        // Act: matar desde fuera el proceso rigctld que lanzo el gestor (solo ese, por su PID).
        gestor.IdProceso.Should().NotBeNull();
        using (System.Diagnostics.Process proceso = System.Diagnostics.Process.GetProcessById(gestor.IdProceso!.Value))
        {
            proceso.Kill();
        }

        DateTime inicio = DateTime.UtcNow;
        Task terminada = await Task.WhenAny(reiniciado.Task, Task.Delay(10_000));

        // Assert
        terminada.Should().Be(reiniciado.Task);
        (DateTime.UtcNow - inicio).Should().BeLessThan(TimeSpan.FromSeconds(10));
        gestor.Estado.Should().Be(EstadoMotorRig.Funcionando);
    }
}
