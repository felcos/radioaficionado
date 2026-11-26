using FluentAssertions;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Demo;

namespace RadioAficionado.Infraestructura.Tests.Demo;

/// <summary>Reloj manual cuyos temporizadores se disparan al instante y que anota las esperas pedidas (sin esperas reales en las pruebas).</summary>
internal sealed class RelojDemoManual : TimeProvider
{
    private readonly object _bloqueo = new();
    private DateTimeOffset _ahora;

    public RelojDemoManual(DateTimeOffset inicio) => _ahora = inicio;

    public List<TimeSpan> Esperas { get; } = new();

    public void Avanzar(TimeSpan tiempo)
    {
        lock (_bloqueo)
        {
            _ahora += tiempo;
        }
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (_bloqueo)
        {
            return _ahora;
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (_bloqueo)
        {
            Esperas.Add(dueTime);
        }

        return base.CreateTimer(callback, state, TimeSpan.FromMilliseconds(1), Timeout.InfiniteTimeSpan);
    }
}

/// <summary>Radio simulada: estado, PTT, fallos inyectados y ausencia total de hardware.</summary>
public sealed class ControlRigSimuladoTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private static async Task<ControlRigSimulado> Conectada(RelojDemoManual? reloj = null)
    {
        ControlRigSimulado rig = new(14_074_000, 25, reloj ?? new RelojDemoManual(Inicio));
        await rig.ConectarAsync("host-que-no-existe.invalido", 1);
        return rig;
    }

    [Fact]
    public async Task ConectarAsync_IgnoraHostYPuerto_NoAbreNingunaConexion()
    {
        // Act
        ControlRigSimulado rig = await Conectada();

        // Assert
        rig.EstaConectado.Should().BeTrue();
        rig.ModeloRadio.Should().Contain("simulada");
    }

    [Fact]
    public async Task CambiarFrecuenciaModoYPotencia_ElEstadoResponde()
    {
        // Arrange
        ControlRigSimulado rig = await Conectada();

        // Act
        await rig.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(7_074_000));
        await rig.CambiarModoAsync(ModoOperacion.CW);
        await rig.CambiarPotenciaAsync(50);
        EstadoRig estado = await rig.ObtenerEstadoAsync();

        // Assert
        estado.Frecuencia.Hz.Should().Be(7_074_000);
        estado.Modo.Should().Be(ModoOperacion.CW);
        estado.PotenciaVatios.Should().Be(50);
    }

    [Fact]
    public async Task VfoSplitYVfoB_SeMantienen()
    {
        // Arrange
        ControlRigSimulado rig = await Conectada();

        // Act
        await rig.CambiarVfoAsync('b');
        await rig.ActivarSplitAsync(true);
        await rig.CambiarFrecuenciaVfoBAsync(Frecuencia.DesdeHz(14_075_000));
        EstadoRig estado = await rig.ObtenerEstadoAsync();

        // Assert
        estado.VfoActivo.Should().Be('B');
        estado.SplitActivo.Should().BeTrue();
        estado.FrecuenciaVfoB!.Value.Hz.Should().Be(14_075_000);
    }

    [Fact]
    public async Task CambiarPttAsync_ActivaYSueltaYAvisaDelCambio()
    {
        // Arrange
        ControlRigSimulado rig = await Conectada();
        List<bool> avisos = new();
        rig.EstadoCambiado += (_, e) => avisos.Add(e.Transmitiendo);

        // Act
        await rig.CambiarPttAsync(true);
        await rig.CambiarPttAsync(false);

        // Assert
        avisos.Should().Equal(true, false);
    }

    [Fact]
    public async Task Fallo_Desconexion_LasOrdenesLanzanYEstaConectadoEsFalso()
    {
        // Arrange
        ControlRigSimulado rig = await Conectada();
        rig.FijarFallo(FalloRadioDemo.Desconexion);

        // Act
        Func<Task> orden = () => rig.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(7_000_000));

        // Assert
        await orden.Should().ThrowAsync<InvalidOperationException>();
        rig.EstaConectado.Should().BeFalse();
    }

    [Fact]
    public async Task Fallo_RetardoControl_CadaOrdenEsperaElRetardoPedido()
    {
        // Arrange
        RelojDemoManual reloj = new(Inicio);
        ControlRigSimulado rig = await Conectada(reloj);
        rig.FijarFallo(FalloRadioDemo.RetardoControl);

        // Act
        await rig.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(7_000_000));

        // Assert
        reloj.Esperas.Should().Contain(ControlRigSimulado.RetardoDeFallo);
    }

    [Fact]
    public async Task Fallo_TransmisionAtascada_LaOrdenDeSoltarNoSurteEfectoHastaRetirarElFallo()
    {
        // Arrange
        ControlRigSimulado rig = await Conectada();
        rig.FijarFallo(FalloRadioDemo.TransmisionAtascada);
        await rig.CambiarPttAsync(true);

        // Act
        await rig.CambiarPttAsync(false);
        bool atascado = (await rig.ObtenerEstadoAsync()).Transmitiendo;
        rig.FijarFallo(FalloRadioDemo.Ninguno);
        bool despues = (await rig.ObtenerEstadoAsync()).Transmitiendo;

        // Assert
        atascado.Should().BeTrue();
        despues.Should().BeFalse();
    }

    [Fact]
    public async Task DisposeAsync_SueltaElPttYNoDejaLaTransmisionActiva()
    {
        // Arrange
        ControlRigSimulado rig = await Conectada();
        await rig.CambiarPttAsync(true);

        // Act
        await rig.DisposeAsync();

        // Assert
        rig.EstaConectado.Should().BeFalse();
        Func<Task> orden = () => rig.ObtenerEstadoAsync();
        await orden.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task SinConectar_LasOrdenesLanzan()
    {
        // Arrange
        ControlRigSimulado rig = new();

        // Act
        Func<Task> orden = () => rig.CambiarPttAsync(true);

        // Assert
        await orden.Should().ThrowAsync<InvalidOperationException>();
    }
}

/// <summary>Medidores plausibles del decorador: S-metro, ROE, ALC y potencia.</summary>
public sealed class DecoradorMedidoresDemoTests
{
    private static async Task<(ControlRigSimulado Rig, DecoradorMedidoresDemo Decorador, int[] Snr)> Crear()
    {
        ControlRigSimulado rig = new(14_074_000, 40);
        int[] snr = { -10 };
        DecoradorMedidoresDemo decorador = new(rig, PerfilMedidoresDemo.PorDefecto, () => snr[0]);
        await decorador.ConectarAsync();
        return (rig, decorador, snr);
    }

    [Theory]
    [InlineData(-30, 0)]
    [InlineData(-10, 5)]
    [InlineData(10, 9)]
    [InlineData(50, 9)]
    public void NivelS_SigueALaSenalMasFuerteYSeLimitaA9(int snr, int esperado)
    {
        // Assert
        DecoradorMedidoresDemo.NivelS(snr).Should().Be(esperado);
    }

    [Fact]
    public async Task EnRecepcion_ElSMetroSigueALaSenalYNoHayRoeNiAlc()
    {
        // Arrange
        (_, DecoradorMedidoresDemo decorador, int[] snr) = await Crear();
        snr[0] = 8;

        // Act
        EstadoRig estado = await decorador.ObtenerEstadoAsync();

        // Assert
        estado.NivelSenal.Should().Be(9);
        estado.Swr.Should().Be(0);
        estado.Alc.Should().Be(0);
    }

    [Fact]
    public async Task AlTransmitir_RoeEntre11Y15PotenciaProporcionalYAlcPositivo()
    {
        // Arrange
        (_, DecoradorMedidoresDemo decorador, _) = await Crear();

        // Act
        await decorador.CambiarPttAsync(true);
        EstadoRig estado = await decorador.ObtenerEstadoAsync();

        // Assert
        estado.Swr.Should().BeInRange(1.1, 1.5);
        estado.PotenciaVatios.Should().BeApproximately(40 * PerfilMedidoresDemo.PorDefecto.EficienciaPotencia, 0.1);
        estado.Alc.Should().BeGreaterThan(0);
        estado.NivelSenal.Should().Be(0);
    }

    [Fact]
    public async Task RoeElevada_MuestraLaRoeDeFalloParaProbarLaProteccion()
    {
        // Arrange
        (_, DecoradorMedidoresDemo decorador, _) = await Crear();
        decorador.RoeElevada = true;

        // Act
        await decorador.CambiarPttAsync(true);
        EstadoRig estado = await decorador.ObtenerEstadoAsync();

        // Assert
        estado.Swr.Should().Be(PerfilMedidoresDemo.PorDefecto.RoeFallo);
    }

    [Fact]
    public async Task EstadoCambiado_LlevaLosMedidoresDecorados()
    {
        // Arrange
        (_, DecoradorMedidoresDemo decorador, _) = await Crear();
        EstadoRig? ultimo = null;
        decorador.EstadoCambiado += (_, e) => ultimo = e;

        // Act
        await decorador.CambiarPttAsync(true);

        // Assert
        ultimo!.Swr.Should().BeGreaterThan(0);
    }
}

/// <summary>Fuente de audio simulada: sin dispositivos, con sumidero de transmision propio.</summary>
public sealed class PipelineAudioSimuladoTests
{
    [Fact]
    public async Task IniciarCapturaAsync_IgnoraElDispositivoYNoNecesitaTarjetaDeSonido()
    {
        // Arrange
        PipelineAudioSimulado audio = new();

        // Act
        await audio.IniciarCapturaAsync("dispositivo-real-que-no-existe", 12000);

        // Assert
        audio.EstaActivo.Should().BeTrue();
        (await audio.ObtenerDispositivosAsync()).Should().ContainSingle(d => d.Id == PipelineAudioSimulado.IdDispositivo);
    }

    [Fact]
    public async Task Publicar_EntregaBloquesDe01SegundoALosConsumidores()
    {
        // Arrange
        PipelineAudioSimulado audio = new();
        await audio.IniciarCapturaAsync("x");
        List<int> tamanos = new();
        audio.Suscribir(m => tamanos.Add(m.Datos.Length));

        // Act
        int entregados = audio.Publicar(new short[PipelineAudioSimulado.MuestrasPorBloque * 3 + 100]);

        // Assert
        entregados.Should().Be(4);
        tamanos.Should().Equal(1200, 1200, 1200, 100);
    }

    [Fact]
    public void Publicar_SinCapturaActivaONadieSuscrito_NoEntregaNada()
    {
        // Arrange
        PipelineAudioSimulado audio = new();

        // Act
        int entregados = audio.Publicar(new short[2400]);

        // Assert
        entregados.Should().Be(0);
    }

    [Fact]
    public async Task Desuscribir_DejaDeRecibir()
    {
        // Arrange
        PipelineAudioSimulado audio = new();
        await audio.IniciarCapturaAsync("x");
        int recibidos = 0;
        Guid id = audio.Suscribir(_ => recibidos++);
        audio.Publicar(new short[1200]);

        // Act
        audio.Desuscribir(id);
        audio.Publicar(new short[1200]);

        // Assert
        recibidos.Should().Be(1);
    }

    [Fact]
    public async Task TransmitirAudioAsync_VaAlSumideroYNuncaAUnDispositivo()
    {
        // Arrange
        PipelineAudioSimulado audio = new();
        int avisos = 0;
        audio.AudioTransmitido += (_, _) => avisos++;

        // Act
        await audio.TransmitirAudioAsync(new short[1000]);
        await audio.TransmitirAudioAsync(new short[500]);

        // Assert
        audio.MuestrasTransmitidas.Should().Be(1500);
        avisos.Should().Be(2);
    }

    [Fact]
    public async Task FraccionPerdidas_SimulaHuecosDeFormaDeterminista()
    {
        // Arrange
        PipelineAudioSimulado audio = new() { FraccionPerdidas = 0.5 };
        await audio.IniciarCapturaAsync("x");
        audio.Suscribir(_ => { });

        // Act
        int a = audio.Publicar(new short[1200 * 100], 7);
        int b = audio.Publicar(new short[1200 * 100], 7);

        // Assert
        a.Should().Be(b);
        a.Should().BeInRange(30, 70);
    }

    [Fact]
    public async Task ConsumidorQueFalla_NoTumbaALosDemas()
    {
        // Arrange
        PipelineAudioSimulado audio = new();
        await audio.IniciarCapturaAsync("x");
        int recibidos = 0;
        audio.Suscribir(_ => throw new InvalidOperationException("fallo del consumidor"));
        audio.Suscribir(_ => recibidos++);

        // Act
        audio.Publicar(new short[1200]);

        // Assert
        recibidos.Should().Be(1);
    }
}

/// <summary>Libro de practica en memoria: separado del real y sin cambios de esquema.</summary>
public sealed class RepositorioQsoDemoTests
{
    private static Qso Contacto(string indicativo, DateTimeOffset inicio, long hz = 14_074_000) =>
        Qso.Crear(new Indicativo("EA4TST"), new Indicativo(indicativo), inicio, Frecuencia.DesdeHz(hz), ModoOperacion.FT8, "-10", 25, new Localizador("FN42"), "Practica");

    [Fact]
    public async Task AgregarYObtenerTodos_DevuelveLosMasRecientesPrimero()
    {
        // Arrange
        RepositorioQsoDemo repo = new();
        DateTimeOffset ahora = DateTimeOffset.UtcNow.AddMinutes(-10);

        // Act
        await repo.AgregarAsync(Contacto("K1ABC", ahora), default);
        await repo.AgregarAsync(Contacto("W9XYZ", ahora.AddMinutes(5)), default);
        IReadOnlyList<Qso> todos = await repo.ObtenerTodosAsync(default);

        // Assert
        todos.Select(q => q.IndicativoContacto.Valor).Should().Equal("W9XYZ", "K1ABC");
        (await repo.ContarAsync(default)).Should().Be(2);
    }

    [Fact]
    public async Task ObtenerPaginado_ConFiltroPorIndicativoYPagina()
    {
        // Arrange
        RepositorioQsoDemo repo = new();
        DateTimeOffset ahora = DateTimeOffset.UtcNow.AddHours(-1);
        for (int i = 0; i < 5; i++)
        {
            await repo.AgregarAsync(Contacto("K" + (i + 1) + "ABC", ahora.AddMinutes(i)), default);
        }

        // Act
        ResultadoPaginado<Qso> pagina = await repo.ObtenerPaginadoAsync(2, 2, null, default);
        ResultadoPaginado<Qso> filtrado = await repo.ObtenerPaginadoAsync(1, 10, new FiltroQso(Indicativo: "K3"), default);

        // Assert
        pagina.Elementos.Should().HaveCount(2);
        pagina.TotalElementos.Should().Be(5);
        filtrado.Elementos.Should().ContainSingle();
    }

    [Fact]
    public async Task ExisteDuplicadoAsync_DetectaElMismoContacto()
    {
        // Arrange
        RepositorioQsoDemo repo = new();
        DateTimeOffset inicio = DateTimeOffset.UtcNow.AddMinutes(-3);
        await repo.AgregarAsync(Contacto("K1ABC", inicio), default);

        // Act
        bool igual = await repo.ExisteDuplicadoAsync(new Indicativo("K1ABC"), inicio, Frecuencia.DesdeHz(14_074_000), ModoOperacion.FT8, default);
        bool otro = await repo.ExisteDuplicadoAsync(new Indicativo("K1ABC"), inicio, Frecuencia.DesdeHz(7_074_000), ModoOperacion.FT8, default);

        // Assert
        igual.Should().BeTrue();
        otro.Should().BeFalse();
    }

    [Fact]
    public async Task Vaciar_BorraElLibroDePractica()
    {
        // Arrange
        RepositorioQsoDemo repo = new();
        await repo.AgregarAsync(Contacto("K1ABC", DateTimeOffset.UtcNow.AddMinutes(-3)), default);

        // Act
        repo.Vaciar();

        // Assert
        (await repo.ContarAsync(default)).Should().Be(0);
    }

    [Fact]
    public async Task EliminarYBuscarPorId()
    {
        // Arrange
        RepositorioQsoDemo repo = new();
        Qso qso = Contacto("K1ABC", DateTimeOffset.UtcNow.AddMinutes(-3));
        await repo.AgregarAsync(qso, default);

        // Act
        Qso? encontrado = await repo.ObtenerPorIdAsync(qso.Id, default);
        await repo.EliminarAsync(qso, default);

        // Assert
        encontrado.Should().BeSameAs(qso);
        (await repo.ObtenerPorIdAsync(qso.Id, default)).Should().BeNull();
    }
}
