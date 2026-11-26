using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Pruebas;
using RadioAficionado.PruebasHardware.Seguridad;
using RadioAficionado.PruebasHardware.Simulacion;

namespace RadioAficionado.Hardware.Tests;

public class PermisoTransmisionTests
{
    private static readonly DefinicionPrueba _ptt01 = CatalogoPruebas.Buscar("HW-PTT-01")!;
    private static readonly DefinicionPrueba _ptt06 = CatalogoPruebas.Buscar("HW-PTT-06")!;

    [Fact]
    public void Solicitar_SinOrdenTransmitir_NoProbadaYNoPregunta()
    {
        InteractorGuionizado i = new("TRANSMITIR");
        ContextoPruebas ctx = Fabrica.Sim(out _, transmitir: false, interactor: i);

        DecisionTransmision d = PermisoTransmision.Solicitar(ctx, _ptt01);

        d.Autorizada.Should().BeFalse();
        d.EstadoSiNo.Should().Be(EstadoPrueba.NoProbada);
        i.Preguntas.Should().BeEmpty();
    }

    [Fact]
    public void Solicitar_ConSoloLectura_NoProbada()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _, soloLectura: true);

        PermisoTransmision.Solicitar(ctx, _ptt01).EstadoSiNo.Should().Be(EstadoPrueba.NoProbada);
    }

    [Fact]
    public void Solicitar_EnRealSinVariableDePermiso_Cancelada()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _, simulado: false, entorno: _ => null);

        DecisionTransmision d = PermisoTransmision.Solicitar(ctx, _ptt01);

        d.Autorizada.Should().BeFalse();
        d.EstadoSiNo.Should().Be(EstadoPrueba.Cancelada);
        d.Motivo.Should().Contain("RA_HW_PERMITIR_TX");
    }

    [Fact]
    public void Solicitar_ConConfirmacionEscritaCorrecta_Autoriza()
    {
        InteractorGuionizado i = new("transmitir");
        ContextoPruebas ctx = Fabrica.Sim(out _, simulado: false, interactor: i, entorno: n => n == "RA_HW_PERMITIR_TX" ? "SI" : null);

        PermisoTransmision.Solicitar(ctx, _ptt01).Autorizada.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("si")]
    [InlineData("TRANSMITIR YA")]
    public void Solicitar_ConConfirmacionIncorrecta_CanceladaPorElUsuario(string escrito)
    {
        InteractorGuionizado i = new(escrito);
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: i);

        DecisionTransmision d = PermisoTransmision.Solicitar(ctx, _ptt01);

        d.Autorizada.Should().BeFalse();
        d.EstadoSiNo.Should().Be(EstadoPrueba.Cancelada);
    }

    [Fact]
    public void Solicitar_ConFinDeEntrada_Cancelada()
    {
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: new InteractorGuionizado());

        PermisoTransmision.Solicitar(ctx, _ptt01).EstadoSiNo.Should().Be(EstadoPrueba.Cancelada);
    }

    [Fact]
    public void Solicitar_MuestraAvisoConCargaArtificialYLicencia()
    {
        InteractorGuionizado i = new("TRANSMITIR");
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: i);

        PermisoTransmision.Solicitar(ctx, _ptt01);

        string aviso = string.Join("\n", i.Mostrado);
        aviso.Should().Contain("CARGA ARTIFICIAL").And.Contain("licencia").And.Contain("2 s");
    }

    [Fact]
    public void Solicitar_AvisoEnIngles_MencionaDummyLoadYLicence()
    {
        InteractorGuionizado i = new("TRANSMIT");
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: i, idioma: "en");

        PermisoTransmision.Solicitar(ctx, _ptt01).Autorizada.Should().BeTrue();

        string.Join("\n", i.Mostrado).Should().Contain("DUMMY LOAD").And.Contain("licence");
    }

    [Fact]
    public void Solicitar_ExcepcionDeDuracion_ExigeSegundaConfirmacion()
    {
        InteractorGuionizado i = new("TRANSMITIR", "CONFIRMO");
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: i);

        PermisoTransmision.Solicitar(ctx, _ptt06).Autorizada.Should().BeTrue();

        i.Preguntas.Should().HaveCount(2);
    }

    [Fact]
    public void Solicitar_ExcepcionDeDuracionConSegundaIncorrecta_Cancelada()
    {
        InteractorGuionizado i = new("TRANSMITIR", "no");
        ContextoPruebas ctx = Fabrica.Sim(out _, interactor: i);

        PermisoTransmision.Solicitar(ctx, _ptt06).EstadoSiNo.Should().Be(EstadoPrueba.Cancelada);
    }
}

public class GuardiaTransmisionTests
{
    [Theory]
    [InlineData(5, 2, 2)]
    [InlineData(1, 2, 1)]
    [InlineData(30, 12, 12)]
    [InlineData(30, 100, 12)]
    [InlineData(-3, 2, 0)]
    public void DuracionEfectiva_NuncaSuperaElTope(double pedida, double tope, double esperado)
    {
        GuardiaTransmision.DuracionEfectiva(TimeSpan.FromSeconds(pedida), tope).TotalSeconds.Should().Be(esperado);
    }

    private static (CoordinadorPttDePrueba Ptt, SimuladorRig Rig, RelojReal Reloj) Crear()
    {
        RelojReal reloj = new(0.05);
        SimuladorRig rig = new(reloj);
        rig.ConectarAsync().GetAwaiter().GetResult();
        return (new CoordinadorPttDePrueba(new SalidaPttRig(rig, MetodoPttPerfil.Cat), reloj), rig, reloj);
    }

    [Fact]
    public async Task Ejecutar_TransmiteLoPedidoYLibera()
    {
        (CoordinadorPttDePrueba ptt, SimuladorRig rig, RelojReal reloj) = Crear();

        ResultadoTransmision r = await GuardiaTransmision.EjecutarAsync(ptt, "interno", TimeSpan.FromSeconds(2), 2, reloj, null, CancellationToken.None);

        r.Activada.Should().BeTrue();
        r.Liberada.Should().BeTrue();
        r.Transmitido.TotalSeconds.Should().BeInRange(1.9, 2.6);
        rig.PttActivo.Should().BeFalse();
        ptt.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_SiSePidenMasDe2sConTopeDe2_SeAcota()
    {
        (CoordinadorPttDePrueba ptt, _, RelojReal reloj) = Crear();

        ResultadoTransmision r = await GuardiaTransmision.EjecutarAsync(ptt, "interno", TimeSpan.FromSeconds(9), 2, reloj, null, CancellationToken.None);

        r.Transmitido.TotalSeconds.Should().BeLessThan(2.8);
    }

    [Fact]
    public async Task Ejecutar_SiElTrabajoFalla_LiberaIgualmente()
    {
        (CoordinadorPttDePrueba ptt, SimuladorRig rig, RelojReal reloj) = Crear();

        ResultadoTransmision r = await GuardiaTransmision.EjecutarAsync(
            ptt, "interno", TimeSpan.FromSeconds(2), 2, reloj, _ => throw new InvalidOperationException("fallo de prueba"), CancellationToken.None);

        r.Error.Should().Contain("fallo de prueba");
        r.Liberada.Should().BeTrue();
        rig.PttActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_SiSeCancelaATrozos_LiberaDeInmediato()
    {
        (CoordinadorPttDePrueba ptt, SimuladorRig rig, RelojReal reloj) = Crear();
        using CancellationTokenSource cts = new();
        Task<ResultadoTransmision> tarea = GuardiaTransmision.EjecutarAsync(ptt, "interno", TimeSpan.FromSeconds(2), 2, reloj, null, cts.Token);

        await Task.Delay(20);
        cts.Cancel();
        ResultadoTransmision r = await tarea;

        r.Cancelada.Should().BeTrue();
        r.Liberada.Should().BeTrue();
        rig.PttActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_SiLaRadioNoSueltaElPtt_LoInformaComoNoLiberado()
    {
        (CoordinadorPttDePrueba ptt, SimuladorRig rig, RelojReal reloj) = Crear();
        rig.FallarAlSoltar = true;

        ResultadoTransmision r = await GuardiaTransmision.EjecutarAsync(ptt, "interno", TimeSpan.FromSeconds(1), 2, reloj, null, CancellationToken.None);

        r.Liberada.Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_SiElPrimerIntentoDeSoltarFalla_ReintentaYLibera()
    {
        RelojReal reloj = new(0.05);
        SalidaIntermitente salida = new(fallosAlSoltar: 2);
        CoordinadorPttDePrueba ptt = new(salida, reloj);

        ResultadoTransmision r = await GuardiaTransmision.EjecutarAsync(ptt, "interno", TimeSpan.FromSeconds(1), 2, reloj, null, CancellationToken.None);

        r.Liberada.Should().BeTrue();
        salida.Activa.Should().BeFalse();
    }

    [Fact]
    public async Task Ejecutar_ConElPttOcupadoPorOtro_NoTransmite()
    {
        (CoordinadorPttDePrueba ptt, SimuladorRig rig, RelojReal reloj) = Crear();
        await ptt.ActivarAsync("otro");

        ResultadoTransmision r = await GuardiaTransmision.EjecutarAsync(ptt, "interno", TimeSpan.FromSeconds(1), 2, reloj, null, CancellationToken.None);

        r.Activada.Should().BeFalse();
        rig.VecesPttActivado.Should().Be(1);
        await ptt.LiberarAsync("otro");
    }

    private sealed class SalidaIntermitente : ISalidaPtt
    {
        private int _fallos;

        public SalidaIntermitente(int fallosAlSoltar) => _fallos = fallosAlSoltar;

        public bool Activa { get; private set; }

        public string Metodo => "prueba";

        public Task ActivarAsync(CancellationToken ct)
        {
            Activa = true;
            return Task.CompletedTask;
        }

        public Task LiberarAsync(CancellationToken ct)
        {
            if (_fallos > 0)
            {
                _fallos--;
                throw new IOException("fallo al soltar");
            }

            Activa = false;
            return Task.CompletedTask;
        }
    }
}

public class CoordinadorPttDePruebaTests
{
    private static (CoordinadorPttDePrueba Ptt, SimuladorRig Rig) Crear(double escala = 0.05)
    {
        RelojReal reloj = new(escala);
        SimuladorRig rig = new(reloj);
        rig.ConectarAsync().GetAwaiter().GetResult();
        return (new CoordinadorPttDePrueba(new SalidaPttRig(rig, MetodoPttPerfil.Cat), reloj), rig);
    }

    [Fact]
    public async Task Activar_ConUnSegundoCliente_DevuelveOcupadoPorOtro()
    {
        (CoordinadorPttDePrueba ptt, _) = Crear();
        await ptt.ActivarAsync("a");

        RespuestaPtt r = await ptt.ActivarAsync("b");

        r.Resultado.Should().Be(ResultadoPtt.OcupadoPorOtro);
        await ptt.LiberarAsync("a");
    }

    [Fact]
    public async Task Activar_ElMismoClienteDosVeces_YaEsTitular()
    {
        (CoordinadorPttDePrueba ptt, _) = Crear();
        await ptt.ActivarAsync("a");

        (await ptt.ActivarAsync("a")).Resultado.Should().Be(ResultadoPtt.YaEsTitular);
        await ptt.LiberarAsync("a");
    }

    [Fact]
    public async Task Liberar_DeOtroClienteSinForzar_NoLibera()
    {
        (CoordinadorPttDePrueba ptt, SimuladorRig rig) = Crear();
        await ptt.ActivarAsync("a");

        (await ptt.LiberarAsync("b")).Resultado.Should().Be(ResultadoPtt.OcupadoPorOtro);

        rig.PttActivo.Should().BeTrue();
        await ptt.LiberarAsync("b", forzar: true);
        rig.PttActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Configurar_ConLimiteMinimo_LiberaPorLimiteDeTiempo()
    {
        RelojReal reloj = new(0.02);
        SimuladorRig rig = new(reloj);
        await rig.ConectarAsync();
        CoordinadorPttDePrueba ptt = new(new SalidaPttRig(rig, MetodoPttPerfil.Cat), reloj);
        ptt.Configurar(new ConfiguracionPtt { LimiteSegundos = 10 }, MetodoPttPerfil.Cat);
        LiberacionPtt? liberacion = null;
        ptt.PttLiberado += (_, l) => liberacion = l;
        await ptt.ActivarAsync("a");

        await reloj.EsperarAsync(TimeSpan.FromSeconds(11));
        await Task.Delay(50);

        rig.PttActivo.Should().BeFalse();
        liberacion.Should().NotBeNull();
        liberacion!.Motivo.Should().Be(MotivoLiberacionPtt.LimiteDeTiempo);
    }

    [Fact]
    public void Configurar_NuncaPermiteMenosDeDiezNiMasDeCientoOchentaSegundos()
    {
        (CoordinadorPttDePrueba ptt, _) = Crear();

        ptt.Configurar(new ConfiguracionPtt { LimiteSegundos = 1 }, MetodoPttPerfil.Cat);
        ptt.LimiteTransmision.TotalSeconds.Should().Be(10);
        ptt.Configurar(new ConfiguracionPtt { LimiteSegundos = 999 }, MetodoPttPerfil.Cat);
        ptt.LimiteTransmision.TotalSeconds.Should().Be(180);
    }

    [Fact]
    public async Task Activar_ConLatidoPerdido_LiberaPorFaltaDeLatido()
    {
        RelojReal reloj = new(0.05);
        SimuladorRig rig = new(reloj);
        await rig.ConectarAsync();
        CoordinadorPttDePrueba ptt = new(new SalidaPttRig(rig, MetodoPttPerfil.Cat), reloj);
        LiberacionPtt? liberacion = null;
        ptt.PttLiberado += (_, l) => liberacion = l;

        await ptt.ActivarAsync("movil:1", exigirLatido: true);
        await reloj.EsperarAsync(TimeSpan.FromSeconds(3));
        await Task.Delay(50);

        rig.PttActivo.Should().BeFalse();
        liberacion!.Motivo.Should().Be(MotivoLiberacionPtt.SinLatido);
    }

    [Fact]
    public async Task EstablecerBloqueo_ConPttActivo_LoLiberaYRechazaNuevasPeticiones()
    {
        (CoordinadorPttDePrueba ptt, SimuladorRig rig) = Crear();
        await ptt.ActivarAsync("a");

        await ptt.EstablecerBloqueoAsync(true, "prueba");

        rig.PttActivo.Should().BeFalse();
        (await ptt.ActivarAsync("a")).Resultado.Should().Be(ResultadoPtt.Bloqueado);
    }

    [Fact]
    public async Task Activar_ConError_DevuelveErrorYNoDejaTitular()
    {
        RelojReal reloj = new(0.05);
        SimuladorRig rig = new(reloj) { Fallando = true };
        CoordinadorPttDePrueba ptt = new(new SalidaPttRig(rig, MetodoPttPerfil.Cat), reloj);

        RespuestaPtt r = await ptt.ActivarAsync("a");

        r.Resultado.Should().Be(ResultadoPtt.Error);
        ptt.Titular.Should().BeNull();
    }
}
