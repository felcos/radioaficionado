using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Calidad;

namespace RadioAficionado.Infraestructura.Tests.Calidad;

/// <summary>Ejecutor de procesos falso: registra las llamadas y devuelve lo que se le configure (el "ejecutable falso" de las pruebas).</summary>
internal sealed class EjecutorFalso : IEjecutorProcesos
{
    public List<(string Ruta, IReadOnlyList<string> Argumentos, string Carpeta)> Llamadas { get; } = new();

    public Func<string, IReadOnlyList<string>, ResultadoProceso> Respuesta { get; set; } = (_, _) => new ResultadoProceso(0, "<DecodeFinished>   0   0        0\n", string.Empty, false, false, 0.2);

    public List<bool> CarpetaExistiaDurante { get; } = new();

    public Task<ResultadoProceso> EjecutarAsync(string ruta, IReadOnlyList<string> argumentos, string carpetaTrabajo, TimeSpan tiempoMaximo, CancellationToken ct)
    {
        Llamadas.Add((ruta, argumentos, carpetaTrabajo));
        CarpetaExistiaDurante.Add(Directory.Exists(carpetaTrabajo));
        return Task.FromResult(Respuesta(ruta, argumentos));
    }
}

/// <summary>Motor externo de WSJT-X: validacion de rutas, deteccion, argumentos sin shell, fallos controlados y limpieza.</summary>
public sealed class MotorExternoTests : IDisposable
{
    private const string SalidaJt9Real = "173645  -6  0.0 1502 ~  IU4TBF IZ3EAW JN55                      \n"
        + "173645   8  0.1  387 ~  CQ IK4LZH JN54                          \n"
        + "173645 -12  0.2  716 ~  BG5JGG F1SYH JN25                       \n"
        + "173645 -12  0.0  527 ~  CQ PD2MAC JO22                        a1\n"
        + "<DecodeFinished>   0  27        0\n";

    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-motor-" + Guid.NewGuid().ToString("N"));
    private readonly string _base;

    public MotorExternoTests()
    {
        Directory.CreateDirectory(_carpeta);
        _base = Path.Combine(_carpeta, "tmp");
        Directory.CreateDirectory(_base);
    }

    public void Dispose() => Directory.Delete(_carpeta, true);

    private string FicheroWsjtx(string nombre)
    {
        string ruta = Path.Combine(_carpeta, "bin", nombre + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(ruta, "falso");
        return ruta;
    }

    private InstalacionWsjtx Instalacion(bool wsprd = true) =>
        new(Path.Combine(_carpeta, "bin"), FicheroWsjtx("jt9"), wsprd ? FicheroWsjtx("wsprd") : null, FicheroWsjtx("ft8code"), "2.7.0");

    private string Wav(string nombre = "251012_173645")
    {
        string ruta = Path.Combine(_carpeta, nombre + ".wav");
        FormatoWav.Escribir(ruta, new short[1200], 12000);
        return ruta;
    }

    // ---------------------------------------------------------------- parser

    [Fact]
    public void ParsearJt9_SalidaReal_ExtraeMensajesYQuitaMarcasDeInformacionPrevia()
    {
        // Act
        ParserSalidaWsjtx.Resultado r = ParserSalidaWsjtx.ParsearJt9(SalidaJt9Real, "251012_173645", ModoOperacion.FT8);

        // Assert
        r.Terminado.Should().BeTrue();
        r.Mensajes.Should().HaveCount(4);
        r.Mensajes[1].Texto.Should().Be("CQ IK4LZH JN54");
        r.Mensajes[1].FrecuenciaHz.Should().Be(387);
        r.Mensajes[1].Snr.Should().Be(8);
        r.Mensajes[1].DeltaTiempo.Should().Be(0.1);
        r.Mensajes[3].Texto.Should().Be("CQ PD2MAC JO22");
        r.Mensajes.Should().OnlyContain(m => m.Origen == "jt9");
    }

    [Fact]
    public void ParsearJt9_LineaDeOtraHora_NoSeAcepta()
    {
        // Act
        ParserSalidaWsjtx.Resultado r = ParserSalidaWsjtx.ParsearJt9(SalidaJt9Real, "251012_999999", ModoOperacion.FT8);

        // Assert
        r.Mensajes.Should().BeEmpty();
        r.LineasNoReconocidas.Should().Be(4);
    }

    [Fact]
    public void ParsearJt9_SinMarcaDeFin_NoEstaTerminado()
    {
        // Act
        ParserSalidaWsjtx.Resultado r = ParserSalidaWsjtx.ParsearJt9("173645  -6  0.0 1502 ~  IU4TBF IZ3EAW JN55\n", "251012_173645", ModoOperacion.FT8);

        // Assert
        r.Terminado.Should().BeFalse();
    }

    [Fact]
    public void ParsearWsprd_FormatoDocumentado_ExtraeLosCampos()
    {
        // Act
        ParserSalidaWsjtx.Resultado r = ParserSalidaWsjtx.ParsearWsprd("2106 -24  0.5  14.097020  0  K1ABC FN42 37\n<DecodeFinished>\n", "251009_210600", 14.0956);

        // Assert
        r.Mensajes.Should().ContainSingle();
        r.Mensajes[0].Texto.Should().Be("K1ABC FN42 37");
        r.Mensajes[0].Snr.Should().Be(-24);
        r.Mensajes[0].FrecuenciaHz.Should().Be(1500 + 1420);
        r.Terminado.Should().BeTrue();
    }

    // ---------------------------------------------------------------- validacion de rutas

    [Fact]
    public void ValidarRuta_Valida_Disponible()
    {
        // Act & Assert
        ValidadorRutaMotor.Validar(FicheroWsjtx("jt9"), "jt9").Disponible.Should().BeTrue();
    }

    [Theory]
    [InlineData("", "ruta_vacia")]
    [InlineData(@"\\servidor\recurso\jt9.exe", "ruta_de_red_no_permitida")]
    [InlineData("//servidor/recurso/jt9", "ruta_de_red_no_permitida")]
    [InlineData("jt9.exe", "ruta_no_absoluta")]
    [InlineData(@"..\jt9.exe", "ruta_no_absoluta")]
    public void ValidarRuta_NoValida_DaElMotivo(string ruta, string motivo)
    {
        // Act
        EstadoDisponibilidad e = ValidadorRutaMotor.Validar(ruta, "jt9");

        // Assert
        e.Disponible.Should().BeFalse();
        e.Motivo.Should().Be(motivo);
    }

    [Fact]
    public void ValidarRuta_NombreDistinto_NoEsValido()
    {
        // Arrange
        string otro = FicheroWsjtx("notepad");

        // Act
        EstadoDisponibilidad e = ValidadorRutaMotor.Validar(otro, "jt9");

        // Assert
        e.Motivo.Should().Be("nombre_de_fichero_no_valido");
    }

    [Fact]
    public void ValidarRuta_NoExiste_NoEsValido()
    {
        // Act
        EstadoDisponibilidad e = ValidadorRutaMotor.Validar(Path.Combine(_carpeta, "nada", OperatingSystem.IsWindows() ? "jt9.exe" : "jt9"), "jt9");

        // Assert
        e.Motivo.Should().Be("no_existe");
    }

    [Theory]
    [InlineData("WSJT-X 2.7.0", "2.7.0")]
    [InlineData("WSJT-X 2.6.1-rc2\r\n", "2.6.1-rc2")]
    [InlineData("otra cosa", null)]
    [InlineData("", null)]
    public void ParsearVersion_SalidaDeWsjtxAppVersion(string salida, string? esperado)
    {
        // Act & Assert
        DetectorInstalacionWsjtx.ParsearVersion(salida).Should().Be(esperado);
    }

    [Fact]
    public async Task Detector_CarpetaConfiguradaConJt9_DetectaYLeeLaVersion()
    {
        // Arrange
        InstalacionWsjtx instalacion = Instalacion();
        File.WriteAllText(Path.Combine(instalacion.Carpeta, "wsjtx_app_version" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty)), "falso");
        EjecutorFalso ejecutor = new() { Respuesta = (_, args) => new ResultadoProceso(0, args.Contains("-v") ? "WSJT-X 2.7.0\n" : string.Empty, string.Empty, false, false, 0.01) };
        DetectorInstalacionWsjtx detector = new(ejecutor, () => instalacion.Carpeta, incluirHabituales: false);

        // Act
        InstalacionWsjtx? r = await detector.DetectarAsync();

        // Assert
        r.Should().NotBeNull();
        r!.Version.Should().Be("2.7.0");
        r.Wsprd.Should().NotBeNull();
        r.Ft8code.Should().NotBeNull();
    }

    [Fact]
    public async Task Detector_SinInstalacion_DevuelveNulo()
    {
        // Arrange
        DetectorInstalacionWsjtx detector = new(new EjecutorFalso(), () => Path.Combine(_carpeta, "vacia"), incluirHabituales: false);

        // Act & Assert
        (await detector.DetectarAsync()).Should().BeNull();
    }

    // ---------------------------------------------------------------- motor

    [Fact]
    public async Task Decodificar_FicheroCorrecto_LlamaSinShellConArgumentosSeparadosYDevuelveLosMensajes()
    {
        // Arrange
        EjecutorFalso ejecutor = new() { Respuesta = (_, _) => new ResultadoProceso(0, SalidaJt9Real, string.Empty, false, false, 1.5) };
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);

        // Act
        ResultadoMotorExterno r = await motor.DecodificarAsync(Wav(), ModoOperacion.FT8, 3);

        // Assert
        r.Fallo.Should().BeFalse();
        r.Mensajes.Should().HaveCount(4);
        r.SegundosDuracion.Should().Be(1.5);
        IReadOnlyList<string> args = ejecutor.Llamadas.Single().Argumentos;
        args.Should().ContainInOrder("-8", "-p", "15", "-d", "3");
        args.Should().Contain("-a").And.Contain("-t");
        args.Last().Should().EndWith("251012_173645.wav");
        args.Should().NotContain(a => a.Contains(" ", StringComparison.Ordinal) && a.StartsWith("-", StringComparison.Ordinal));
        ejecutor.Llamadas.Single().Ruta.Should().Be(Instalacion().Jt9);
    }

    [Fact]
    public async Task Decodificar_SiempreBorraLaCarpetaTemporalPropia()
    {
        // Arrange
        EjecutorFalso ejecutor = new();
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);

        // Act
        await motor.DecodificarAsync(Wav(), ModoOperacion.FT8, 2);

        // Assert
        ejecutor.CarpetaExistiaDurante.Should().Equal(true);
        Directory.GetDirectories(_base).Should().BeEmpty();
    }

    [Fact]
    public async Task Decodificar_CarpetaTemporalSeBorraTambienSiElProcesoFalla()
    {
        // Arrange
        EjecutorFalso ejecutor = new() { Respuesta = (_, _) => new ResultadoProceso(1, string.Empty, "error", false, false, 0.1) };
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);

        // Act
        ResultadoMotorExterno r = await motor.DecodificarAsync(Wav(), ModoOperacion.FT8, 2);

        // Assert
        r.Fallo.Should().BeTrue();
        Directory.GetDirectories(_base).Should().BeEmpty();
    }

    [Theory]
    [InlineData(1, "codigo_de_salida_1")]
    [InlineData(-1, "tiempo_agotado")]
    public async Task Decodificar_FalloOCuelgue_DevuelveFalloSinExcepcion(int codigo, string motivoEsperado)
    {
        // Arrange
        bool agotado = codigo == -1;
        EjecutorFalso ejecutor = new() { Respuesta = (_, _) => new ResultadoProceso(codigo, string.Empty, string.Empty, agotado, false, 90) };
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);

        // Act
        ResultadoMotorExterno r = await motor.DecodificarAsync(Wav(), ModoOperacion.FT8, 3);

        // Assert
        r.Fallo.Should().BeTrue();
        r.Motivo.Should().Be(motivoEsperado);
        r.Mensajes.Should().BeEmpty();
    }

    [Fact]
    public async Task Decodificar_SalidaNoValida_SinMarcaDeFin_EsFallo()
    {
        // Arrange
        EjecutorFalso ejecutor = new() { Respuesta = (_, _) => new ResultadoProceso(0, "basura aleatoria\nmas basura\n", string.Empty, false, false, 0.1) };
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);

        // Act
        ResultadoMotorExterno r = await motor.DecodificarAsync(Wav(), ModoOperacion.FT8, 3);

        // Assert
        r.Fallo.Should().BeTrue();
        r.Motivo.Should().Be("salida_no_valida");
    }

    [Fact]
    public async Task Decodificar_NoSePudoLanzar_EsFallo()
    {
        // Arrange
        EjecutorFalso ejecutor = new() { Respuesta = (_, _) => new ResultadoProceso(-1, string.Empty, "no existe", false, true, 0) };
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);

        // Act
        ResultadoMotorExterno r = await motor.DecodificarAsync(Wav(), ModoOperacion.FT8, 3);

        // Assert
        r.Motivo.Should().Be("no_se_pudo_lanzar");
    }

    [Fact]
    public async Task Decodificar_SinInstalacion_NoDisponibleSinLlamarANada()
    {
        // Arrange
        EjecutorFalso ejecutor = new();
        using MotorExternoWsjtx motor = new(ejecutor, null, null, 2, _base);

        // Act
        ResultadoMotorExterno r = await motor.DecodificarAsync(Wav(), ModoOperacion.FT8, 3);

        // Assert
        motor.Disponibilidad.Disponible.Should().BeFalse();
        motor.Disponibilidad.Motivo.Should().Be("wsjtx_no_instalado");
        r.Motivo.Should().Be("wsjtx_no_instalado");
        ejecutor.Llamadas.Should().BeEmpty();
        motor.ModosSoportados.Should().BeEmpty();
    }

    [Theory]
    [InlineData("cualquier.wav")]
    [InlineData("251012_1736.wav")]
    [InlineData("25101_173645.wav")]
    public async Task Decodificar_NombreQueNoSigueElPatronDeFecha_EsFallo(string nombre)
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, nombre);
        FormatoWav.Escribir(ruta, new short[100], 12000);
        EjecutorFalso ejecutor = new();
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);

        // Act
        ResultadoMotorExterno r = await motor.DecodificarAsync(ruta, ModoOperacion.FT8, 3);

        // Assert
        if (nombre == "251012_1736.wav")
        {
            // Con cuatro digitos de hora (formato WSPR) el nombre es valido: se normaliza.
            r.Motivo.Should().NotBe("nombre_de_fichero_no_valido");
        }
        else
        {
            r.Motivo.Should().Be("nombre_de_fichero_no_valido");
            ejecutor.Llamadas.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Decodificar_ModoSinOpcionEnJt9_EsModoNoSoportado()
    {
        // Arrange
        EjecutorFalso ejecutor = new();
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);

        // Act
        ResultadoMotorExterno r = await motor.DecodificarAsync(Wav(), ModoOperacion.PSK, 3);

        // Assert
        r.Motivo.Should().Be("modo_no_soportado");
    }

    [Fact]
    public async Task Decodificar_Wsprd_UsaWsprdYParseaSuFormato()
    {
        // Arrange
        EjecutorFalso ejecutor = new() { Respuesta = (_, _) => new ResultadoProceso(0, "0600 -20  0.3  0.001500  0  K1ABC FN42 37\n<DecodeFinished>\n", string.Empty, false, false, 0.5) };
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);
        string c2 = Path.Combine(_carpeta, "251009_2106.c2");
        File.WriteAllBytes(c2, new byte[100]);

        // Act
        ResultadoMotorExterno r = await motor.DecodificarAsync(c2, ModoOperacion.WSPR, 3);

        // Assert
        r.Fallo.Should().BeFalse();
        r.Mensajes.Should().ContainSingle().Which.Texto.Should().Be("K1ABC FN42 37");
        ejecutor.Llamadas.Single().Ruta.Should().EndWith(OperatingSystem.IsWindows() ? "wsprd.exe" : "wsprd");
        ejecutor.Llamadas.Single().Argumentos.Should().Contain("-d");
    }

    [Fact]
    public async Task Decodificar_VariasALaVez_NoSuperaElLimiteDeProcesosSimultaneos()
    {
        // Arrange
        int simultaneos = 0;
        int maximo = 0;
        object bloqueo = new();
        LimiteEjecutor ejecutor = new(() =>
        {
            lock (bloqueo)
            {
                simultaneos++;
                maximo = Math.Max(maximo, simultaneos);
            }

            Thread.Sleep(60);
            lock (bloqueo)
            {
                simultaneos--;
            }
        });
        using MotorExternoWsjtx motor = new(ejecutor, Instalacion(), null, 2, _base);
        string wav = Wav();

        // Act
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => motor.DecodificarAsync(wav, ModoOperacion.FT8, 3)));

        // Assert
        maximo.Should().BeLessThanOrEqualTo(2);
    }

    private sealed class LimiteEjecutor : IEjecutorProcesos
    {
        private readonly Action _trabajo;

        public LimiteEjecutor(Action trabajo) => _trabajo = trabajo;

        public Task<ResultadoProceso> EjecutarAsync(string ruta, IReadOnlyList<string> argumentos, string carpetaTrabajo, TimeSpan tiempoMaximo, CancellationToken ct) =>
            Task.Run(() =>
            {
                _trabajo();
                return new ResultadoProceso(0, "<DecodeFinished>   0   0        0\n", string.Empty, false, false, 0.06);
            }, ct);
    }

    // ---------------------------------------------------------------- ft8code

    [Fact]
    public void ParsearTonos_SalidaReal_DevuelveLos79Tonos()
    {
        // Arrange
        const string salida = " Message                               Decoded                             Err i3.n3\n"
            + "----------------------------------------------------------------------------------------------------\n"
            + " 1. CQ DX LZ5UY KN22                      CQ DX LZ5UY KN22                         1.  Standard msg                \n"
            + "\n"
            + "Source-encoded message, 77 bits: \n"
            + "00000000000000000100011011110101000010101000010001111000100100101101111010001\n"
            + "\n"
            + "Channel symbols (79 tones):\n"
            + "  Sync               Data               Sync               Data               Sync\n"
            + "3140652 00000104763063052411122453775 3140652 70273343221717426261074005133 3140652\n";

        // Act
        IReadOnlyList<int>? tonos = CodificadorTonosFt8Externo.ParsearTonos(salida, "CQ DX LZ5UY KN22");

        // Assert
        tonos.Should().NotBeNull();
        tonos!.Should().HaveCount(79);
        tonos.Take(7).Should().Equal(3, 1, 4, 0, 6, 5, 2);
    }

    [Fact]
    public void ParsearTonos_MensajeNoDecodificadoIgual_DevuelveNulo()
    {
        // Arrange
        const string salida = " 1. NOPE NOPE NOPE                       CQ OTRA COSA                             1.  Standard msg\n\nChannel symbols (79 tones):\n  Sync\n3140652 00000104763063052411122453775 3140652 70273343221717426261074005133 3140652\n";

        // Act & Assert
        CodificadorTonosFt8Externo.ParsearTonos(salida, "NOPE NOPE NOPE").Should().BeNull();
    }

    [Fact]
    public async Task CodificadorFt8_SinInstalacion_NoDisponible()
    {
        // Arrange
        CodificadorTonosFt8Externo c = new(new EjecutorFalso(), null);

        // Act & Assert
        c.Disponibilidad.Disponible.Should().BeFalse();
        (await c.CodificarAsync(ModoOperacion.FT8, "CQ K1ABC FN42")).Should().BeNull();
    }

    // ---------------------------------------------------------------- procesos reales: sin huerfanos

    private static (string Ruta, string[] Argumentos, string ProcesoNombre) ProgramaLargo() =>
        OperatingSystem.IsWindows()
            ? (Path.Combine(Environment.SystemDirectory, "PING.EXE"), new[] { "-n", "40", "127.0.0.1" }, "PING")
            : ("/bin/sleep", new[] { "40" }, "sleep");

    [Fact]
    public async Task Ejecutor_ProcesoQueSeCuelga_SeTerminaAlAgotarElTiempoYNoQuedaHuerfano()
    {
        // Arrange
        (string ruta, string[] argumentos, string nombre) = ProgramaLargo();
        if (!File.Exists(ruta))
        {
            return;
        }

        int antes = Process.GetProcessesByName(nombre).Length;
        using EjecutorProcesos ejecutor = new();

        // Act
        ResultadoProceso r = await ejecutor.EjecutarAsync(ruta, argumentos, _carpeta, TimeSpan.FromMilliseconds(600), CancellationToken.None);

        // Assert
        r.TiempoAgotado.Should().BeTrue();
        r.Segundos.Should().BeLessThan(20);
        ejecutor.ProcesosVivos.Should().Be(0);
        Process.GetProcessesByName(nombre).Length.Should().BeLessThanOrEqualTo(antes);
    }

    [Fact]
    public async Task Ejecutor_AlLiberarse_TerminaLosProcesosEnCurso()
    {
        // Arrange
        (string ruta, string[] argumentos, string nombre) = ProgramaLargo();
        if (!File.Exists(ruta))
        {
            return;
        }

        int antes = Process.GetProcessesByName(nombre).Length;
        EjecutorProcesos ejecutor = new();
        Task<ResultadoProceso> tarea = ejecutor.EjecutarAsync(ruta, argumentos, _carpeta, TimeSpan.FromSeconds(60), CancellationToken.None);
        await Task.Delay(500);

        // Act
        ejecutor.Dispose();
        ResultadoProceso r = await tarea.WaitAsync(TimeSpan.FromSeconds(15));

        // Assert
        ejecutor.ProcesosVivos.Should().Be(0);
        r.CodigoSalida.Should().NotBe(0);
        Process.GetProcessesByName(nombre).Length.Should().BeLessThanOrEqualTo(antes);
    }

    [Fact]
    public async Task Ejecutor_ProgramaInexistente_NoSePudoLanzarSinExcepcion()
    {
        // Arrange
        using EjecutorProcesos ejecutor = new();

        // Act
        ResultadoProceso r = await ejecutor.EjecutarAsync(Path.Combine(_carpeta, "no-existe.exe"), Array.Empty<string>(), _carpeta, TimeSpan.FromSeconds(5), CancellationToken.None);

        // Assert
        r.NoSePudoLanzar.Should().BeTrue();
    }

    [Fact]
    public async Task Ejecutor_CancelacionDelUsuario_TerminaElProceso()
    {
        // Arrange
        (string ruta, string[] argumentos, string nombre) = ProgramaLargo();
        if (!File.Exists(ruta))
        {
            return;
        }

        using EjecutorProcesos ejecutor = new();
        using CancellationTokenSource cts = new();
        Task<ResultadoProceso> tarea = ejecutor.EjecutarAsync(ruta, argumentos, _carpeta, TimeSpan.FromSeconds(60), cts.Token);
        await Task.Delay(400);

        // Act
        await cts.CancelAsync();
        Func<Task> esperar = () => tarea;

        // Assert
        await esperar.Should().ThrowAsync<OperationCanceledException>();
        ejecutor.ProcesosVivos.Should().Be(0);
    }
}
