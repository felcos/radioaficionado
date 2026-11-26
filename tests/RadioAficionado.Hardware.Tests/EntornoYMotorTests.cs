using FluentAssertions;
using Moq;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Nativo.Rig.Hamlib;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Entorno;
using RadioAficionado.PruebasHardware.Informe;
using RadioAficionado.PruebasHardware.Medicion;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Pruebas;
using RadioAficionado.PruebasHardware.Simulacion;

namespace RadioAficionado.Hardware.Tests;

public class VerificadorEntornoTests
{
    private sealed class SondasVacias : ISondasEntorno
    {
        public InstalacionHamlib? Hamlib() => null;

        public IReadOnlyList<string> PuertosSerie() => Array.Empty<string>();

        public bool SoapyDisponible() => false;

        public IReadOnlyList<string> DispositivosSdr() => Array.Empty<string>();

        public string? RutaAdb() => null;

        public string? RutaEmulador() => null;

        public bool? Virtualizacion() => false;
    }

    private sealed class SondasCompletas : ISondasEntorno
    {
        public InstalacionHamlib? Hamlib() => new("/usr/bin/rigctld", null, "PATH");

        public IReadOnlyList<string> PuertosSerie() => new[] { "COM3 - Silicon Labs" };

        public bool SoapyDisponible() => true;

        public IReadOnlyList<string> DispositivosSdr() => new[] { "RTL-SDR" };

        public string? RutaAdb() => "/sdk/platform-tools/adb";

        public string? RutaEmulador() => "/sdk/emulator/emulator";

        public bool? Virtualizacion() => true;
    }

    private sealed class SondasQueSeCuelgan : ISondasEntorno
    {
        public InstalacionHamlib? Hamlib()
        {
            Thread.Sleep(3000);
            return null;
        }

        public IReadOnlyList<string> PuertosSerie() => Array.Empty<string>();

        public bool SoapyDisponible() => false;

        public IReadOnlyList<string> DispositivosSdr() => Array.Empty<string>();

        public string? RutaAdb() => null;

        public string? RutaEmulador() => null;

        public bool? Virtualizacion() => null;
    }

    [Theory]
    [InlineData("windows")]
    [InlineData("linux")]
    [InlineData("macos")]
    public async Task Verificar_ConTodoAusente_CadaElementoExplicaComoInstalarloEnSuSistema(string familia)
    {
        VerificadorEntorno v = new(new SondasVacias(), new Traductor("es"), familia);

        IReadOnlyList<ElementoEntorno> e = await v.VerificarAsync(CancellationToken.None);

        List<ElementoEntorno> pruebas = e.Where(x => x.Id.StartsWith("HW-ENT-", StringComparison.Ordinal)).ToList();
        pruebas.Should().HaveCount(5);
        pruebas.Should().OnlyContain(x => x.Estado == EstadoElemento.Ausente);
        pruebas.Should().OnlyContain(x => !string.IsNullOrWhiteSpace(x.ComoInstalar) && !x.ComoInstalar!.StartsWith("inst.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Verificar_ConTodoPresente_NoPideInstalarNada()
    {
        VerificadorEntorno v = new(new SondasCompletas(), new Traductor("es"), "linux");

        IReadOnlyList<ElementoEntorno> e = await v.VerificarAsync(CancellationToken.None);

        e.Where(x => x.Id.StartsWith("HW-ENT-", StringComparison.Ordinal)).Should().OnlyContain(x => x.Estado == EstadoElemento.Presente && x.ComoInstalar == null);
    }

    [Fact]
    public async Task Verificar_ConVirtualizacionNoVerificable_NoLaDaPorBuena()
    {
        VerificadorEntorno v = new(new SondasQueSeCuelgan(), new Traductor("es"), "windows", TimeSpan.FromMilliseconds(300));

        IReadOnlyList<ElementoEntorno> e = await v.VerificarAsync(CancellationToken.None);

        e.Single(x => x.Id == "HW-ENT-05").Estado.Should().Be(EstadoElemento.NoVerificable);
        e.Single(x => x.Id == "HW-ENT-05").ComoInstalar.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Verificar_SiUnaSondaSeCuelga_TerminaATiempoYLaMarcaNoVerificable()
    {
        VerificadorEntorno v = new(new SondasQueSeCuelgan(), new Traductor("es"), "linux", TimeSpan.FromMilliseconds(300));
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

        IReadOnlyList<ElementoEntorno> e = await v.VerificarAsync(CancellationToken.None);

        sw.Elapsed.TotalSeconds.Should().BeLessThan(2.5);
        e.Single(x => x.Id == "HW-ENT-01").Estado.Should().Be(EstadoElemento.NoVerificable);
    }

    [Fact]
    public async Task Verificar_ConLasSondasRealesDeEstaMaquina_RespondeEnMenosDeDiezSegundosYNuncaLanza()
    {
        VerificadorEntorno v = new(new SondasEntornoSistema(), new Traductor("es"));
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

        IReadOnlyList<ElementoEntorno> e = await v.VerificarAsync(CancellationToken.None);

        sw.Elapsed.TotalSeconds.Should().BeLessThan(10.5);
        e.Where(x => x.Id.StartsWith("HW-ENT-", StringComparison.Ordinal)).Should().HaveCount(5);
        e.Where(x => x.Estado is EstadoElemento.Ausente or EstadoElemento.NoVerificable).Should().OnlyContain(x => !string.IsNullOrWhiteSpace(x.ComoInstalar));
    }

    [Fact]
    public async Task VerificadorSimulado_MarcaTodoComoSimuladoYNingunoComoPresente()
    {
        IReadOnlyList<ElementoEntorno> e = await new VerificadorEntornoSimulado(new Traductor("es")).VerificarAsync(CancellationToken.None);

        e.Where(x => x.Id.StartsWith("HW-ENT-", StringComparison.Ordinal)).Should().OnlyContain(x => x.Estado == EstadoElemento.Simulado);
    }

    [Fact]
    public void Buscar_EncuentraEnElPathYEnCarpetasExtra()
    {
        HashSet<string> existentes = new(StringComparer.Ordinal) { Path.Combine("/b", "adb.exe"), Path.Combine("/extra", "emulator") };

        string? enPath = BuscadorEjecutables.Buscar("adb", n => n == "PATH" ? "/a;/b" : null, existentes.Contains, true);
        string? enExtra = BuscadorEjecutables.Buscar("emulator", _ => null, existentes.Contains, false, new[] { "/extra" });

        enPath.Should().Be(Path.Combine("/b", "adb.exe"));
        enExtra.Should().Be(Path.Combine("/extra", "emulator"));
        BuscadorEjecutables.Buscar("nada", _ => "/a", existentes.Contains, false).Should().BeNull();
    }
}

public class MotorPruebasTests
{
    private static IReadOnlyList<DefinicionPrueba> Escenario(EscenarioPrueba e) => CatalogoPruebas.DeEscenario(e);

    [Fact]
    public async Task Ejecutar_EscenarioRigSimuladoConTransmision_SuperaTodas()
    {
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(Escenario(EscenarioPrueba.Rig), ctx, null, CancellationToken.None);

        r.Where(x => x.Estado != EstadoPrueba.Superada).Select(x => $"{x.Id}:{x.Estado}:{x.Nota}").Should().BeEmpty();
        r.Should().OnlyContain(x => x.Simulado);
        sim.Rig.PttActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_EscenarioPttSimulado_SuperaTodasYDejaElPttLiberado()
    {
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim, interactor: new InteractorSimulado());

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(Escenario(EscenarioPrueba.Ptt), ctx, null, CancellationToken.None);

        r.Where(x => x.Estado != EstadoPrueba.Superada).Select(x => $"{x.Id}:{x.Estado}:{x.Nota}").Should().BeEmpty();
        sim.Coordinadores.Should().OnlyContain(c => !c.Transmitiendo);
        sim.Rig.PttActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_PttSinOrdenTransmitir_NingunaTransmiteYTodasQuedanNoProbadas()
    {
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim, transmitir: false);
        IReadOnlyList<DefinicionPrueba> defs = CatalogoPruebas.Todas.Where(d => d.Transmite).ToList();

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(defs, ctx, null, CancellationToken.None);

        sim.Rig.VecesPttActivado.Should().Be(0);
        r.Should().OnlyContain(x => x.Estado == EstadoPrueba.NoProbada);
        r.Should().HaveCount(defs.Count);
    }

    [Fact]
    public async Task Ejecutar_SinConfirmacionEscrita_CanceladaYNoTransmite()
    {
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim, interactor: new InteractorGuionizado("no", "no", "no", "no", "no", "no", "no", "no", "no", "no", "no", "no"));
        IReadOnlyList<DefinicionPrueba> defs = CatalogoPruebas.Todas.Where(d => d.Transmite).Take(4).ToList();

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(defs, ctx, null, CancellationToken.None);

        sim.Rig.VecesPttActivado.Should().Be(0);
        r.Should().OnlyContain(x => x.Estado == EstadoPrueba.Cancelada);
        ResumenFinal.Calcular(r).CodigoSalida.Should().Be(CodigosSalida.Seguridad);
    }

    [Fact]
    public async Task Ejecutar_EnSoloLectura_OmiteLasQueTransmiten()
    {
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim, soloLectura: true);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(Escenario(EscenarioPrueba.Rig), ctx, null, CancellationToken.None);

        sim.Rig.VecesPttActivado.Should().Be(0);
        r.Single(x => x.Id == "HW-RIG-04").Estado.Should().Be(EstadoPrueba.NoProbada);
        r.Single(x => x.Id == "HW-RIG-04").Nota.Should().Contain("solo lectura");
        r.Single(x => x.Id == "HW-RIG-01").Estado.Should().Be(EstadoPrueba.Superada);
    }

    [Fact]
    public async Task Ejecutar_Ptt06_BajaElLimiteA10sYLoRestauraAlTerminar()
    {
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-PTT-06")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Superada, r[0].Nota);
        r[0].Medidas.Single(m => m.Nombre == "liberacion_automatica").Valor.Should().BeInRange(9, 12);
        sim.Coordinadores.Single().LimiteTransmision.TotalSeconds.Should().Be(180);
        sim.Rig.PttActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_Ptt06_ExigeLaSegundaConfirmacion()
    {
        InteractorGuionizado i = new("TRANSMITIR", "equivocada");
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim, interactor: i);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-PTT-06")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Cancelada);
        sim.Rig.VecesPttActivado.Should().Be(0);
    }

    [Fact]
    public async Task Ejecutar_SinHardware_NingunaFallaYTodasSonNoProbadas()
    {
        Mock<IProveedorDispositivos> sinNada = new();
        sinNada.Setup(p => p.ObtenerRigAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Disponibilidad<IControlRig>.No("sin radio"));
        sinNada.Setup(p => p.ObtenerCoordinadorAsync(It.IsAny<MetodoSalida>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Disponibilidad<ICoordinadorPtt>.No("sin PTT"));
        sinNada.Setup(p => p.ObtenerSdrAsync(It.IsAny<OpcionesEjecucion>(), It.IsAny<CancellationToken>())).ReturnsAsync(Disponibilidad<IReceptorSdr>.No("sin SDR"));
        sinNada.Setup(p => p.ObtenerTncAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Disponibilidad<ITncKiss>.No("sin TNC"));
        ContextoPruebas baseCtx = Fabrica.Sim(out _);
        ContextoPruebas ctx = new()
        {
            Simulado = false,
            OrdenTransmitir = true,
            Interactor = new InteractorSimulado(),
            Traductor = baseCtx.Traductor,
            Reloj = baseCtx.Reloj,
            Dispositivos = sinNada.Object,
            Fallos = baseCtx.Fallos,
            VerificadorEntorno = baseCtx.VerificadorEntorno,
            LeerEntorno = n => n == "RA_HW_PERMITIR_TX" ? "SI" : null,
            Opciones = baseCtx.Opciones
        };
        IReadOnlyList<DefinicionPrueba> defs = new[] { EscenarioPrueba.Rig, EscenarioPrueba.Ptt, EscenarioPrueba.Sdr, EscenarioPrueba.Tnc }
            .SelectMany(CatalogoPruebas.DeEscenario).Where(d => d.Tipo == TipoPrueba.Automatica || d.Tipo == TipoPrueba.FalloGuiado).ToList();

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(defs, ctx, null, CancellationToken.None);

        r.Where(x => x.Estado == EstadoPrueba.Fallada).Select(x => x.Id).Should().BeEmpty();
        r.Where(x => x.Estado == EstadoPrueba.NoProbada).Should().NotBeEmpty();
        ResumenFinal resumen = ResumenFinal.Calcular(r, defs.Select(d => d.Id).ToHashSet());
        resumen.CodigoSalida.Should().Be(CodigosSalida.Incompleto);
        resumen.PorcentajeConfirmado.Should().BeLessThan(100);
    }

    [Fact]
    public async Task Ejecutar_SiElUsuarioInterrumpe_GuardaLoObtenidoYMarcaElRestoNoProbado()
    {
        InteractorGuionizado i = new("s", "", "s", "", null);
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: i);
        IReadOnlyList<DefinicionPrueba> defs = Escenario(EscenarioPrueba.Movil).Where(d => d.Tipo == TipoPrueba.Manual).ToList();
        List<ResultadoPrueba> guardados = new();

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(defs, ctx, guardados.Add, CancellationToken.None);

        r.Should().HaveCount(defs.Count);
        guardados.Should().HaveCount(defs.Count);
        r[0].Estado.Should().Be(EstadoPrueba.Superada);
        r[1].Estado.Should().Be(EstadoPrueba.Superada);
        r.Skip(2).Should().OnlyContain(x => x.Estado == EstadoPrueba.NoProbada);
        r[2].Nota.Should().Contain("Sin respuesta");
    }

    [Fact]
    public async Task Ejecutar_ConRespuestaNoSe_QuedaNoProbadaConLaNota()
    {
        InteractorGuionizado i = new("no se", "no tengo telefono");
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: i);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-MOV-08")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.NoProbada);
        r[0].Nota.Should().Contain("no tengo telefono");
    }

    [Fact]
    public async Task Ejecutar_ConRespuestaNo_Fallada()
    {
        InteractorGuionizado i = new("n", "se ve cortado");
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: i);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-MOV-07")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Fallada);
        r[0].Nota.Should().Be("se ve cortado");
    }

    [Fact]
    public async Task Ejecutar_ConCancelacion_MarcaElRestoNoProbado()
    {
        using CancellationTokenSource cts = new();
        cts.Cancel();
        ContextoPruebas ctx = Fabrica.Sim(out _);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(Escenario(EscenarioPrueba.Rig), ctx, null, cts.Token);

        r.Should().OnlyContain(x => x.Estado == EstadoPrueba.NoProbada);
    }

    [Fact]
    public async Task Ejecutar_Rig02_MideLatenciaYCompruebaUmbral()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-RIG-02")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Superada, r[0].Nota);
        r[0].Medidas.Single(m => m.Nombre == "frecuencia_muestras_validas").Valor.Should().BeGreaterThanOrEqualTo(50);
        r[0].Medidas.Should().Contain(m => m.Nombre == "frecuencia_p95");
    }

    [Fact]
    public async Task Ejecutar_Rig02_ConMenosMuestrasDeLasNecesarias_NoEsConcluyente()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _, opciones: new OpcionesEjecucion { Muestras = 20 });

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-RIG-02")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.NoProbada);
        r[0].Nota.Should().Contain("No concluyente");
    }

    [Fact]
    public async Task Ejecutar_Rig02_ConRegresionRespectoALaUltimaMedicion_AvisaConAmbosValores()
    {
        HistorialMedidas h = new(Path.Combine(Fabrica.CarpetaTemporal(), "h.json"));
        h.Guardar("rig-frecuencia-p95", 0.0001);
        ContextoPruebas baseCtx = Fabrica.Sim(out EntornoSimulado sim);
        ContextoPruebas ctx = new()
        {
            Simulado = true,
            OrdenTransmitir = true,
            Interactor = baseCtx.Interactor,
            Traductor = baseCtx.Traductor,
            Reloj = baseCtx.Reloj,
            Dispositivos = sim,
            Fallos = sim,
            VerificadorEntorno = baseCtx.VerificadorEntorno,
            Historial = h,
            Opciones = baseCtx.Opciones
        };

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-RIG-02")! }, ctx, null, CancellationToken.None);

        r[0].Nota.Should().Contain("REGRESIÓN");
        h.Anterior("rig-frecuencia-p95").Should().NotBe(0.0001, "tras medir se guarda el valor nuevo");
    }

    [Theory]
    [InlineData("HW-RIG-06")]
    [InlineData("HW-RIG-07")]
    [InlineData("HW-RIG-08")]
    public async Task Ejecutar_FallosGuiadosDeLaRadio_DetectanElFalloYMidenLaRecuperacion(string id)
    {
        ContextoPruebas ctx = Fabrica.Sim(out _);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar(id)! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Superada, r[0].Nota);
        r[0].Medidas.Should().Contain(m => m.Nombre == "recuperacion");
    }

    [Fact]
    public async Task Ejecutar_Rig08_ElMotorSeReinicia_TardaMenosDe10s()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-RIG-08")! }, ctx, null, CancellationToken.None);

        r[0].Medidas.Single(m => m.Nombre == "recuperacion").Valor.Should().BeInRange(2, 10);
    }

    [Fact]
    public async Task Ejecutar_SdrSimulado_SuperaTodasConMedidas()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _, opciones: new OpcionesEjecucion { TasaSdrHz = 1_000_000, DuracionCapturaSegundos = 1, ReferenciaHz = 145_500_000 });

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(Escenario(EscenarioPrueba.Sdr), ctx, null, CancellationToken.None);

        r.Where(x => x.Estado != EstadoPrueba.Superada).Select(x => $"{x.Id}:{x.Estado}:{x.Nota}").Should().BeEmpty();
        r.Single(x => x.Id == "HW-SDR-04").Medidas.Single(m => m.Nombre == "desviacion").Valor.Should().BeApproximately(7.5, 0.5);
        r.Single(x => x.Id == "HW-SDR-02").Medidas.Should().Contain(m => m.Nombre == "muestras_perdidas_estimadas");
    }

    [Fact]
    public async Task Ejecutar_Sdr04SinReferencia_NoProbada()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-SDR-04")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.NoProbada);
        r[0].Nota.Should().Contain("--referencia-hz");
    }

    [Fact]
    public async Task Ejecutar_Sdr02ConGrabacion_GuardaLaCapturaParaRepetirLaPrueba()
    {
        string carpeta = Fabrica.CarpetaTemporal();
        ContextoPruebas ctx = Fabrica.Sim(out _, opciones: new OpcionesEjecucion { TasaSdrHz = 1_000_000, DuracionCapturaSegundos = 1, CarpetaGrabacion = carpeta });

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-SDR-02")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Superada);
        Directory.GetFiles(carpeta, "*.iq").Should().HaveCount(1);
        Directory.GetFiles(carpeta, "*.json").Should().HaveCount(1);
        r[0].Ajustes.Should().ContainKey("captura_grabada");
    }

    [Fact]
    public async Task Ejecutar_E2eSimulado_CorteDeRedLiberaElPttEnMenosDe2s()
    {
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(
            new[] { CatalogoPruebas.Buscar("HW-E2E-05")!, CatalogoPruebas.Buscar("HW-MOV-05")! }, ctx, null, CancellationToken.None);

        r.Should().OnlyContain(x => x.Estado == EstadoPrueba.Superada, string.Join("; ", r.Select(x => x.Nota)));
        r.SelectMany(x => x.Medidas).Should().OnlyContain(m => m.Valor <= 2.5);
        sim.Rig.PttActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_E2eConWebNoDisponible_NoProbadaConElMotivo()
    {
        ContextoPruebas baseCtx = Fabrica.Sim(out EntornoSimulado sim);
        ContextoPruebas ctx = new()
        {
            Simulado = true,
            OrdenTransmitir = true,
            Interactor = baseCtx.Interactor,
            Traductor = baseCtx.Traductor,
            Reloj = baseCtx.Reloj,
            Dispositivos = sim,
            Fallos = sim,
            VerificadorEntorno = baseCtx.VerificadorEntorno,
            Web = new ComprobadorWebSimulado(false)
        };

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-E2E-01")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.NoProbada);
        r[0].Nota.Should().Contain("web no está disponible");
    }

    [Fact]
    public async Task Ejecutar_E2e01_ConFrecuenciasQueNoCoinciden_Fallada()
    {
        InteractorGuionizado i = new("14100,000");
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: i);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-E2E-01")! }, ctx, null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Fallada);
    }

    [Fact]
    public async Task Ejecutar_Tnc_BucleYEscuchaSimulados()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(Escenario(EscenarioPrueba.Tnc), ctx, null, CancellationToken.None);

        r.Should().OnlyContain(x => x.Estado == EstadoPrueba.Superada);
    }

    [Fact]
    public async Task Ejecutar_Entorno_SimuladoNuncaCuentaComoPresente()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(Escenario(EscenarioPrueba.Entorno), ctx, null, CancellationToken.None);

        r.Should().OnlyContain(x => x.Simulado);
        ResumenFinal.Calcular(r).PorcentajeConfirmado.Should().Be(0);
    }

    [Fact]
    public async Task Ejecutar_PruebaLarga_RegistraReconexionesYMemoria()
    {
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim, opciones: new OpcionesEjecucion { HorasLarga = 0.01, TasaSdrHz = 1_000_000 }, escala: 0.02);

        ParcialPrueba p = await PruebaLarga.EjecutarAsync(ctx, CancellationToken.None);

        p.Estado.Should().Be(EstadoPrueba.Superada, p.Nota);
        p.Medidas.Should().Contain(m => m.Nombre == "reconexiones").And.Contain(m => m.Nombre == "memoria_herramienta_maxima");
        sim.Rig.VecesPttActivado.Should().Be(0, "la prueba larga nunca transmite");
    }

    [Fact]
    public async Task Ejecutar_PruebaLarga_ConUnCorteDeLaRadio_ReconectaYLoCuenta()
    {
        ContextoPruebas ctx = Fabrica.Sim(out EntornoSimulado sim, opciones: new OpcionesEjecucion { HorasLarga = 0.02, TasaSdrHz = 1_000_000 }, escala: 0.02);
        _ = Task.Run(async () =>
        {
            await Task.Delay(150);
            sim.Rig.FalloHasta = ctx.Reloj.Transcurrido + TimeSpan.FromSeconds(8);
        });

        ParcialPrueba p = await PruebaLarga.EjecutarAsync(ctx, CancellationToken.None);

        p.Medidas.Single(m => m.Nombre == "errores").Valor.Should().BeGreaterThan(0);
        p.Medidas.Single(m => m.Nombre == "reconexiones").Valor.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Ejecutar_PruebaLarga_Interrumpida_GuardaLoMedido()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _, opciones: new OpcionesEjecucion { HorasLarga = 1, TasaSdrHz = 1_000_000 }, escala: 0.02);
        using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(300));

        ParcialPrueba p = await PruebaLarga.EjecutarAsync(ctx, cts.Token);

        p.Estado.Should().Be(EstadoPrueba.NoProbada);
        p.Nota.Should().Contain("Interrumpida");
        p.Medidas.Should().Contain(m => m.Nombre == "lecturas");
    }
}
