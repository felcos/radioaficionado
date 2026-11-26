using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Nativo.Rotador;

namespace RadioAficionado.Infraestructura.Tests.Rotador;

/// <summary>Servidor TCP que imita a rotctld (modelo simulado): responde a p, P, S, K y _ y registra las ordenes.</summary>
internal sealed class RotctldFalso : IAsyncDisposable
{
    private readonly TcpListener _escucha;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _tarea;
    private readonly List<string> _ordenes = new();
    private readonly object _bloqueo = new();

    public RotctldFalso()
    {
        _escucha = new TcpListener(IPAddress.Loopback, 0);
        _escucha.Start();
        Puerto = ((IPEndPoint)_escucha.LocalEndpoint).Port;
        _tarea = Task.Run(AceptarAsync);
    }

    public int Puerto { get; }

    public double Azimut { get; set; } = 10.0;

    public double Elevacion { get; set; } = 5.0;

    /// <summary>Si es true, cada lectura de posicion devuelve un valor distinto (el rotor sigue moviendose).</summary>
    public bool Moviendose { get; set; }

    public IReadOnlyList<string> Ordenes
    {
        get
        {
            lock (_bloqueo)
            {
                return _ordenes.ToList();
            }
        }
    }

    private async Task AceptarAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient cliente = await _escucha.AcceptTcpClientAsync(_cts.Token);
                _ = Task.Run(() => AtenderAsync(cliente));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
        {
        }
    }

    private async Task AtenderAsync(TcpClient cliente)
    {
        using (cliente)
        {
            using StreamReader lector = new(cliente.GetStream(), Encoding.ASCII);
            using StreamWriter escritor = new(cliente.GetStream(), Encoding.ASCII) { AutoFlush = true };
            try
            {
                while (await lector.ReadLineAsync(_cts.Token) is string linea)
                {
                    lock (_bloqueo)
                    {
                        _ordenes.Add(linea);
                    }

                    if (linea == "p")
                    {
                        if (Moviendose)
                        {
                            Azimut += 1.0;
                        }

                        await escritor.WriteAsync(string.Create(CultureInfo.InvariantCulture, $"{Azimut:F6}\n{Elevacion:F6}\n"));
                    }
                    else if (linea.StartsWith("P ", StringComparison.Ordinal))
                    {
                        string[] partes = linea.Split(' ');
                        Azimut = double.Parse(partes[1], CultureInfo.InvariantCulture);
                        Elevacion = double.Parse(partes[2], CultureInfo.InvariantCulture);
                        await escritor.WriteAsync("RPRT 0\n");
                    }
                    else if (linea == "_")
                    {
                        await escritor.WriteAsync("Dummy rotator EL AZ\n");
                    }
                    else
                    {
                        await escritor.WriteAsync("RPRT 0\n");
                    }
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
            {
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        _escucha.Stop();
        try
        {
            await _tarea;
        }
        catch (OperationCanceledException)
        {
        }
    }
}

/// <summary>Cliente de rotctld contra un servidor falso: recorridos extendidos, parada confirmada y limites del programa.</summary>
public sealed class RotorSeguimientoTests
{
    private static ConfiguracionRotador Rapida() => new() { IntervaloPollingMs = 60000, TimeoutMs = 2000 };

    [Fact]
    public async Task MoverAObjetivo_ConAzimutDeRecorridoExtendido_EnviaElValorSinRecortarlo()
    {
        // Arrange
        await using RotctldFalso servidor = new();
        await using ClienteRotctld cliente = new(Rapida());
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        await cliente.MoverAObjetivoAsync(new ObjetivoRotor(400.0, 20.0));

        // Assert
        servidor.Ordenes.Should().Contain("P 400.0 20.0");
    }

    [Fact]
    public async Task MoverAObjetivo_ConElevacionDeFlip_EnviaMasDe90Grados()
    {
        // Arrange
        await using RotctldFalso servidor = new();
        await using ClienteRotctld cliente = new(Rapida());
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        await cliente.MoverAObjetivoAsync(new ObjetivoRotor(190.0, 100.0));

        // Assert
        servidor.Ordenes.Should().Contain("P 190.0 100.0");
    }

    [Theory]
    [InlineData(451.0, 10.0)]
    [InlineData(-1.0, 10.0)]
    [InlineData(100.0, 181.0)]
    [InlineData(double.NaN, 10.0)]
    public async Task MoverAObjetivo_FueraDelRecorridoAdmitido_Lanza(double azimut, double elevacion)
    {
        // Arrange
        await using RotctldFalso servidor = new();
        await using ClienteRotctld cliente = new(Rapida());
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        Func<Task> accion = () => cliente.MoverAObjetivoAsync(new ObjetivoRotor(azimut, elevacion));

        // Assert
        await accion.Should().ThrowAsync<ArgumentOutOfRangeException>();
        servidor.Ordenes.Should().NotContain(o => o.StartsWith("P ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ObtenerObjetivoActual_ConRotorPasadoDe360_NoLanza()
    {
        // Arrange
        await using RotctldFalso servidor = new() { Azimut = 420.0, Elevacion = 120.0 };
        await using ClienteRotctld cliente = new(Rapida());
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        ObjetivoRotor posicion = await cliente.ObtenerObjetivoActualAsync();
        PosicionRotador estandar = await cliente.ObtenerPosicionAsync();

        // Assert
        posicion.Azimut.Should().BeApproximately(420.0, 1e-3);
        estandar.Azimut.Should().BeApproximately(60.0, 1e-3);
        estandar.Elevacion.Should().BeApproximately(60.0, 1e-3);
    }

    [Fact]
    public async Task DetenerConfirmado_ConElRotorQuieto_DevuelveVerdaderoYEnviaLaParada()
    {
        // Arrange
        await using RotctldFalso servidor = new();
        await using ClienteRotctld cliente = new(Rapida());
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        bool confirmada = await cliente.DetenerConfirmadoAsync();

        // Assert
        confirmada.Should().BeTrue();
        servidor.Ordenes.Should().Contain("S");
    }

    [Fact]
    public async Task DetenerConfirmado_ConElRotorQueSigueMoviendose_DevuelveFalso()
    {
        // Arrange
        await using RotctldFalso servidor = new() { Moviendose = true };
        await using ClienteRotctld cliente = new(Rapida());
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        bool confirmada = await cliente.DetenerConfirmadoAsync();

        // Assert
        confirmada.Should().BeFalse();
    }

    [Fact]
    public async Task ConectarAsync_ConRotctldQueNoTerminaElInfo_NoEsperaElTiempoMaximoCompleto()
    {
        // Arrange
        await using RotctldFalso servidor = new();
        await using ClienteRotctld cliente = new(new ConfiguracionRotador { IntervaloPollingMs = 60000, TimeoutMs = 5000 });
        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();

        // Act
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Assert
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(3));
    }
}

/// <summary>Argumentos y gestion del proceso <c>rotctld</c>: solo loopback, sin shell y degradacion si falta el ejecutable.</summary>
public sealed class GestorProcesoRotctldTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-rotctld-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private static PerfilRotor Perfil(int puerto = 4533) => new() { ModeloHamlib = 1, PuertoTcp = puerto, Activado = true };

    private string FalsoEjecutable()
    {
        Directory.CreateDirectory(_carpeta);
        string ruta = Path.Combine(_carpeta, "rotctld-falso.exe");
        File.WriteAllText(ruta, "no es un ejecutable real");
        return ruta;
    }

    [Fact]
    public void Construir_SiempreEscuchaSoloEn127001()
    {
        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRotctld.Construir(Perfil(4600));

        // Assert
        int i = args.ToList().IndexOf("-T");
        i.Should().BeGreaterThanOrEqualTo(0);
        args[i + 1].Should().Be("127.0.0.1");
        args.Count(a => a == "-T").Should().Be(1);
        args.Should().ContainInOrder("-t", "4600");
    }

    [Fact]
    public void Construir_ConPuertoSerieMalicioso_NoLoPasaComoArgumento()
    {
        // Arrange
        PerfilRotor perfil = Perfil();
        perfil.PuertoSerie = "COM3 -T 0.0.0.0";

        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRotctld.Construir(perfil);

        // Assert
        args.Should().NotContain("-r");
        args.Should().NotContain(a => a.Contains("0.0.0.0"));
    }

    [Theory]
    [InlineData("COM7", true)]
    [InlineData("/dev/ttyUSB0", true)]
    [InlineData("/dev/serial/by-id/usb-rot", true)]
    [InlineData("-m", false)]
    [InlineData("COM3;calc", true)]
    [InlineData("", false)]
    [InlineData("/etc/passwd", false)]
    public void EsPuertoSerieSeguro_ValidaElFormato(string puerto, bool esperado)
    {
        // Act
        bool ok = ConstructorArgumentosRotctld.EsPuertoSerieSeguro(puerto);

        // Assert (COM3;calc empieza por COM: los argumentos van en ArgumentList, sin shell, asi que el punto y coma no se interpreta)
        ok.Should().Be(esperado);
    }

    [Fact]
    public void Construir_ConBaudios_LosAnade()
    {
        // Arrange
        PerfilRotor perfil = Perfil();
        perfil.PuertoSerie = "COM5";
        perfil.Baudios = 9600;

        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRotctld.Construir(perfil);

        // Assert
        args.Should().ContainInOrder("-r", "COM5");
        args.Should().ContainInOrder("-s", "9600");
    }

    [Fact]
    public async Task Iniciar_SinEjecutable_QuedaNoDisponibleConUnCodigoDeMensaje()
    {
        // Arrange
        GestorProcesoRotctld gestor = new(new FabricaFalsa(), () => Array.Empty<string>());

        // Act
        ResultadoMotorRotor r = await gestor.IniciarAsync(Perfil());

        // Assert
        r.Estado.Should().Be(EstadoMotorRotor.NoDisponible);
        r.Codigo.Should().Be("rotctld_no_encontrado");
        gestor.Estado.Should().Be(EstadoMotorRotor.NoDisponible);
    }

    [Fact]
    public async Task Iniciar_ConPerfilSinModelo_Falla()
    {
        // Arrange
        GestorProcesoRotctld gestor = new(new FabricaFalsa(), () => new[] { FalsoEjecutable() });
        PerfilRotor perfil = Perfil();
        perfil.ModeloHamlib = 0;

        // Act
        ResultadoMotorRotor r = await gestor.IniciarAsync(perfil);

        // Assert
        r.Estado.Should().Be(EstadoMotorRotor.Fallo);
        r.Codigo.Should().Be("perfil_incompleto");
    }

    [Fact]
    public async Task Iniciar_ConProcesoQueAbreElPuerto_QuedaActivoYDetenerLoTermina()
    {
        // Arrange
        await using RotctldFalso escucha = new();
        FabricaFalsa fabrica = new();
        string pid = Path.Combine(_carpeta, "rotctld.pid");
        GestorProcesoRotctld gestor = new(fabrica, () => new[] { FalsoEjecutable() }, pid);

        // Act
        ResultadoMotorRotor r = await gestor.IniciarAsync(Perfil(escucha.Puerto));
        bool pidEscrito = File.Exists(pid);
        await gestor.DetenerAsync();

        // Assert
        r.Activo.Should().BeTrue();
        pidEscrito.Should().BeTrue();
        fabrica.Argumentos.Should().ContainInOrder("-T", "127.0.0.1");
        fabrica.Proceso!.Terminado.Should().BeTrue();
        File.Exists(pid).Should().BeFalse();
        gestor.Estado.Should().Be(EstadoMotorRotor.Detenido);
    }

    [Fact]
    public async Task Iniciar_ConProcesoQueTerminaAlMomento_FallaSinEsperarElTiempoMaximo()
    {
        // Arrange
        FabricaFalsa fabrica = new() { TerminaAlInstante = true };
        GestorProcesoRotctld gestor = new(fabrica, () => new[] { FalsoEjecutable() });
        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();

        // Act
        ResultadoMotorRotor r = await gestor.IniciarAsync(Perfil(59981));

        // Assert
        r.Estado.Should().Be(EstadoMotorRotor.Fallo);
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Iniciar_SiLaFabricaLanza_DevuelveFalloSinPropagarLaExcepcion()
    {
        // Arrange
        FabricaFalsa fabrica = new() { Lanza = true };
        GestorProcesoRotctld gestor = new(fabrica, () => new[] { FalsoEjecutable() });

        // Act
        ResultadoMotorRotor r = await gestor.IniciarAsync(Perfil());

        // Assert
        r.Estado.Should().Be(EstadoMotorRotor.Fallo);
        r.Codigo.Should().Be("arranque_fallido");
    }

    [Fact]
    public async Task Iniciar_ConRutaDelPerfil_LaPrefiereALasHabituales()
    {
        // Arrange
        await using RotctldFalso escucha = new();
        FabricaFalsa fabrica = new();
        string propia = FalsoEjecutable();
        GestorProcesoRotctld gestor = new(fabrica, () => new[] { "no-existe.exe" });
        PerfilRotor perfil = Perfil(escucha.Puerto);
        perfil.RutaEjecutable = propia;

        // Act
        ResultadoMotorRotor r = await gestor.IniciarAsync(perfil);
        await gestor.DetenerAsync();

        // Assert
        r.Activo.Should().BeTrue();
        fabrica.Ejecutable.Should().Be(propia);
    }

    private sealed class FabricaFalsa : IFabricaProcesoRotctld
    {
        public bool TerminaAlInstante { get; set; }

        public bool Lanza { get; set; }

        public string? Ejecutable { get; private set; }

        public IReadOnlyList<string> Argumentos { get; private set; } = Array.Empty<string>();

        public ProcesoFalso? Proceso { get; private set; }

        public IProcesoRotctld Iniciar(string ejecutable, IReadOnlyList<string> argumentos)
        {
            if (Lanza)
            {
                throw new InvalidOperationException("no se pudo arrancar");
            }

            Ejecutable = ejecutable;
            Argumentos = argumentos;
            Proceso = new ProcesoFalso { Terminado = TerminaAlInstante };
            return Proceso;
        }
    }

    private sealed class ProcesoFalso : IProcesoRotctld
    {
        public int Id => 424242;

        public bool Terminado { get; set; }

        public bool HaTerminado => Terminado;

        public void Terminar()
        {
            Terminado = true;
        }

        public void Dispose()
        {
        }
    }
}
