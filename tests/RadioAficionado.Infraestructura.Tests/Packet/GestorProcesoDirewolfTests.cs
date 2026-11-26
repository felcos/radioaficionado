using FluentAssertions;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Nativo.Packet;

namespace RadioAficionado.Infraestructura.Tests.Packet;

/// <summary>
/// Gestion opcional de Direwolf como proceso externo: ruta valida, configuracion generada, vigilancia, cierre limpio y disyuntor de reinicios.
/// Con una fabrica simulada: NUNCA se ejecuta Direwolf ni ningun otro programa.
/// </summary>
public sealed class GestorProcesoDirewolfTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-dw-" + Guid.NewGuid().ToString("N"));
    private readonly string _ejecutable;

    public GestorProcesoDirewolfTests()
    {
        Directory.CreateDirectory(_carpeta);
        _ejecutable = Path.Combine(_carpeta, OperatingSystem.IsWindows() ? "direwolf.exe" : "direwolf");
        File.WriteAllText(_ejecutable, "no es un programa de verdad");
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private sealed class ProcesoFalso : IProcesoTnc
    {
        private static int _siguiente = 1000;

        public int Id { get; } = Interlocked.Increment(ref _siguiente);

        public bool HaTerminado { get; private set; }

        public bool Terminado1 { get; private set; }

        public event Action<string>? LineaSalida;

        public event Action<int>? Terminado;

        public void Terminar()
        {
            Terminado1 = true;
            HaTerminado = true;
        }

        public void Dispose() => Terminar();

        public void Emitir(string linea) => LineaSalida?.Invoke(linea);

        public void Caer(int codigo)
        {
            HaTerminado = true;
            Terminado?.Invoke(codigo);
        }
    }

    private sealed class FabricaFalsa : IFabricaProcesoTnc
    {
        public List<ProcesoFalso> Procesos { get; } = new();

        public List<(string Ejecutable, IReadOnlyList<string> Argumentos)> Llamadas { get; } = new();

        public IProcesoTnc Iniciar(string ejecutable, IReadOnlyList<string> argumentos)
        {
            Llamadas.Add((ejecutable, argumentos));
            ProcesoFalso proceso = new();
            Procesos.Add(proceso);
            return proceso;
        }
    }

    private GestorProcesoDirewolf Crear(FabricaFalsa fabrica)
    {
        return new GestorProcesoDirewolf(_carpeta, fabrica, null, (t, ct) => Task.CompletedTask, null, () => Array.Empty<System.Net.IPEndPoint>());
    }

    [Fact]
    public void Generar_SinUsarAgw_PoneAgwPortACero()
    {
        // Act
        string texto = GeneradorConfiguracionDirewolf.Generar(new ConfiguracionDirewolf(), "EA4ABC");

        // Assert
        texto.Should().Contain("AGWPORT 0").And.Contain("KISSPORT 8001");
    }

    [Fact]
    public void Generar_UsandoAgw_UsaElPuertoConfigurado()
    {
        // Act
        string texto = GeneradorConfiguracionDirewolf.Generar(new ConfiguracionDirewolf { UsarAgw = true, PuertoAgw = 8010 }, "EA4ABC");

        // Assert
        texto.Should().Contain("AGWPORT 8010");
    }

    [Fact]
    public void PuertosExpuestos_ListenerEnTodasLasInterfaces_LoDetectaYLoopbackNo()
    {
        // Arrange
        System.Net.IPEndPoint[] listeners =
        {
            new(System.Net.IPAddress.Any, 8001),
            new(System.Net.IPAddress.Loopback, 8000),
            new(System.Net.IPAddress.IPv6Loopback, 8002),
            new(System.Net.IPAddress.Any, 9999)
        };

        // Act
        IReadOnlyList<int> expuestos = GestorProcesoDirewolf.PuertosExpuestos(listeners, new[] { 8000, 8001, 8002 });

        // Assert
        expuestos.Should().Equal(8001);
    }

    [Fact]
    public async Task VerificarExposicionAsync_PuertoKissExpuesto_AvisaYConservaElProceso()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = new(_carpeta, fabrica, null, (t, ct) => Task.CompletedTask, null,
            () => new[] { new System.Net.IPEndPoint(System.Net.IPAddress.Any, 8001) });
        await gestor.IniciarAsync(Config(), "EA4ABC");
        string? aviso = null;
        gestor.PuertosExpuestosDetectados += a => aviso = a;

        // Act
        bool expuesto = await gestor.VerificarExposicionAsync();

        // Assert
        expuesto.Should().BeTrue();
        aviso.Should().Contain("8001");
        gestor.AvisoExposicion.Should().NotBeNull();
        gestor.Estado.Should().Be(EstadoProcesoTnc.EnMarcha);
    }

    [Fact]
    public async Task VerificarExposicionAsync_ConAbortarActivado_DetieneDirewolf()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = new(_carpeta, fabrica, null, (t, ct) => Task.CompletedTask, null,
            () => new[] { new System.Net.IPEndPoint(System.Net.IPAddress.Any, 8001) });
        await gestor.IniciarAsync(Config(c => c.AbortarSiPuertosExpuestos = true), "EA4ABC");

        // Act
        await gestor.VerificarExposicionAsync();

        // Assert
        gestor.Estado.Should().Be(EstadoProcesoTnc.Detenido);
    }

    [Fact]
    public async Task VerificarExposicionAsync_SoloLoopback_NoAvisa()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = new(_carpeta, fabrica, null, (t, ct) => Task.CompletedTask, null,
            () => new[] { new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 8001) });
        await gestor.IniciarAsync(Config(), "EA4ABC");

        // Act
        bool expuesto = await gestor.VerificarExposicionAsync();

        // Assert
        expuesto.Should().BeFalse();
        gestor.AvisoExposicion.Should().BeNull();
    }

    private ConfiguracionDirewolf Config(Action<ConfiguracionDirewolf>? ajustar = null)
    {
        ConfiguracionDirewolf c = new() { Ruta = _ejecutable, MaximoReinicios = 2 };
        ajustar?.Invoke(c);
        return c;
    }

    [Theory]
    [InlineData("", "ruta_vacia")]
    [InlineData("   ", "ruta_vacia")]
    [InlineData("direwolf.exe", "ruta_inexistente")]
    [InlineData("C:\\no\\existe\\direwolf.exe", "ruta_inexistente")]
    [InlineData("C:\\a\\b|c\\direwolf.exe", "ruta_no_ejecutable")]
    public void ValidarRuta_ConRutasNoValidas_ExplicaElMotivo(string ruta, string codigo)
    {
        // Act / Assert
        GestorProcesoDirewolf.ValidarRuta(ruta).Should().Be(codigo);
    }

    [Fact]
    public void ValidarRuta_ConUnFicheroQueNoEsDeDirewolf_LoRechaza()
    {
        // Arrange
        string otro = Path.Combine(_carpeta, OperatingSystem.IsWindows() ? "otro.exe" : "otro");
        File.WriteAllText(otro, "x");

        // Act / Assert
        GestorProcesoDirewolf.ValidarRuta(otro).Should().Be("ruta_no_ejecutable");
        GestorProcesoDirewolf.ValidarRuta(_ejecutable).Should().Be("ok");
    }

    [Fact]
    public async Task IniciarAsync_ConUnaRutaNoValida_ExplicaYNoLanzaNada()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = Crear(fabrica);

        // Act
        ResultadoProcesoTnc r = await gestor.IniciarAsync(new ConfiguracionDirewolf { Ruta = "C:\\no\\existe\\direwolf.exe" }, "EA4ABC");

        // Assert
        r.Estado.Should().Be(EstadoProcesoTnc.RutaInvalida);
        r.Codigo.Should().Be("ruta_inexistente");
        fabrica.Llamadas.Should().BeEmpty();
    }

    [Fact]
    public async Task IniciarAsync_ConUnaRutaValida_LanzaConLosArgumentosComoListaYLaConfiguracionGenerada()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = Crear(fabrica);

        // Act
        ResultadoProcesoTnc r = await gestor.IniciarAsync(Config(), "EA4ABC");

        // Assert
        r.Estado.Should().Be(EstadoProcesoTnc.EnMarcha);
        gestor.Estado.Should().Be(EstadoProcesoTnc.EnMarcha);
        fabrica.Llamadas.Should().ContainSingle();
        fabrica.Llamadas[0].Ejecutable.Should().Be(_ejecutable);
        fabrica.Llamadas[0].Argumentos.Should().Equal("-c", gestor.RutaConfiguracion, "-t", "0");
        File.ReadAllText(gestor.RutaConfiguracion).Should().Contain("MYCALL EA4ABC").And.Contain("KISSPORT 8001").And.Contain("AGWPORT 0");
        File.ReadAllText(gestor.RutaArchivoPid).Should().Be(fabrica.Procesos[0].Id.ToString());
    }

    [Fact]
    public async Task IniciarAsync_ConElProcesoYaEnMarcha_NoLanzaOtro()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = Crear(fabrica);
        await gestor.IniciarAsync(Config(), "EA4ABC");

        // Act
        ResultadoProcesoTnc r = await gestor.IniciarAsync(Config(), "EA4ABC");

        // Assert
        r.Codigo.Should().Be("ya_en_marcha");
        fabrica.Llamadas.Should().HaveCount(1);
    }

    [Fact]
    public async Task Salida_MuestraLasLineasDelProcesoSinControlesYConTope()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = Crear(fabrica);
        await gestor.IniciarAsync(Config(), "EA4ABC");

        // Act
        fabrica.Procesos[0].Emitir("Audio device for both receive and transmit: default\u001b[31m");
        for (int i = 0; i < 300; i++)
        {
            fabrica.Procesos[0].Emitir("linea " + i);
        }

        // Assert
        gestor.SalidaReciente.Should().HaveCount(200);
        gestor.SalidaReciente.Should().OnlyContain(l => !l.Contains('\u001b'));
        gestor.SalidaReciente[^1].Should().Be("linea 299");
    }

    [Fact]
    public async Task DetenerAsync_TerminaElProcesoYBorraElArchivoDePid()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = Crear(fabrica);
        await gestor.IniciarAsync(Config(), "EA4ABC");

        // Act
        await gestor.DetenerAsync();

        // Assert
        fabrica.Procesos[0].Terminado1.Should().BeTrue();
        gestor.Estado.Should().Be(EstadoProcesoTnc.Detenido);
        File.Exists(gestor.RutaArchivoPid).Should().BeFalse();
    }

    [Fact]
    public async Task DisposeAsync_AlCerrarLaAplicacion_ElProcesoTerminaConElla()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        GestorProcesoDirewolf gestor = Crear(fabrica);
        await gestor.IniciarAsync(Config(), "EA4ABC");

        // Act
        await gestor.DisposeAsync();

        // Assert
        fabrica.Procesos[0].HaTerminado.Should().BeTrue();
    }

    [Fact]
    public async Task Caida_ElProcesoCaeUnaVez_SeReiniciaSolo()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = Crear(fabrica);
        await gestor.IniciarAsync(Config(), "EA4ABC");

        // Act
        fabrica.Procesos[0].Caer(1);
        await EsperarAsync(() => fabrica.Procesos.Count == 2);

        // Assert
        fabrica.Procesos.Should().HaveCount(2);
        gestor.Estado.Should().Be(EstadoProcesoTnc.EnMarcha);
    }

    [Fact]
    public async Task Caida_EnBucle_CortaLosReiniciosTrasElLimiteYAvisa()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = Crear(fabrica);
        await gestor.IniciarAsync(Config(c => c.MaximoReinicios = 2), "EA4ABC");

        // Act
        for (int i = 0; i < 6 && gestor.Estado != EstadoProcesoTnc.DetenidoPorBucle; i++)
        {
            int antes = fabrica.Procesos.Count;
            fabrica.Procesos[^1].Caer(1);
            await EsperarAsync(() => fabrica.Procesos.Count > antes || gestor.Estado == EstadoProcesoTnc.DetenidoPorBucle);
        }

        // Assert
        gestor.Estado.Should().Be(EstadoProcesoTnc.DetenidoPorBucle);
        fabrica.Procesos.Should().HaveCount(3);
        gestor.SalidaReciente.Should().Contain(l => l.Contains("reinicios"));
    }

    [Fact]
    public async Task Caida_TrasDetenerPorElUsuario_NoReinicia()
    {
        // Arrange
        FabricaFalsa fabrica = new();
        await using GestorProcesoDirewolf gestor = Crear(fabrica);
        await gestor.IniciarAsync(Config(), "EA4ABC");
        ProcesoFalso proceso = fabrica.Procesos[0];

        // Act
        await gestor.DetenerAsync();
        proceso.Caer(0);
        await Task.Delay(100);

        // Assert
        fabrica.Procesos.Should().HaveCount(1);
        gestor.Estado.Should().Be(EstadoProcesoTnc.Detenido);
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        DateTime limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicion() && DateTime.UtcNow < limite)
        {
            await Task.Delay(10);
        }
    }

    // ---------------------------------------------------------------- configuracion generada

    [Fact]
    public void Generar_ConLosAjustesPorDefecto_ProduceLaConfiguracionBasica()
    {
        // Act
        string texto = GeneradorConfiguracionDirewolf.Generar(new ConfiguracionDirewolf(), "EA4ABC-9");

        // Assert
        texto.Should().Contain("ACHANNELS 1").And.Contain("CHANNEL 0").And.Contain("MYCALL EA4ABC-9").And.Contain("MODEM 1200");
        texto.Should().NotContain("PTT");
        texto.Should().NotContain("ADEVICE");
    }

    [Fact]
    public void Generar_ConDispositivosConEspacios_LosEntrecomilla()
    {
        // Act
        string texto = GeneradorConfiguracionDirewolf.Generar(new ConfiguracionDirewolf { DispositivoEntrada = "Microphone (USB Audio)", DispositivoSalida = "Speakers" }, "EA4ABC");

        // Assert
        texto.Should().Contain("ADEVICE \"Microphone (USB Audio)\" Speakers");
    }

    [Theory]
    [InlineData("Serie", "COM4", "PTT COM4 RTS")]
    [InlineData("Rigctld", "", "PTT RIG 2 127.0.0.1:4532")]
    public void Generar_ConPtt_AnadeLaLineaCorrespondiente(string metodo, string puerto, string linea)
    {
        // Act
        string texto = GeneradorConfiguracionDirewolf.Generar(new ConfiguracionDirewolf { MetodoPtt = metodo, PuertoPtt = puerto }, "EA4ABC");

        // Assert
        texto.Should().Contain(linea);
    }

    [Fact]
    public void Generar_ConUnIndicativoConSaltosDeLinea_NoPermiteInyectarOtrasOrdenes()
    {
        // Act
        string texto = GeneradorConfiguracionDirewolf.Generar(new ConfiguracionDirewolf(), "EA4ABC\r\nPTT COM1 RTS");

        // Assert
        texto.Split('\n').Count(l => l.StartsWith("PTT", StringComparison.Ordinal)).Should().Be(0);
        texto.Should().Contain("MYCALL EA4ABCPTTCOM1RTS");
    }
}
