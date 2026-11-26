using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>Reloj controlable: el tiempo solo avanza cuando la prueba lo ordena y los temporizadores no se disparan solos.</summary>
public sealed class TiempoFalsoPtt : TimeProvider
{
    private long _ticks;
    private readonly DateTimeOffset _inicio = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>Avanza el reloj.</summary>
    /// <param name="tiempo">Tiempo a avanzar.</param>
    public void Avanzar(TimeSpan tiempo) => Interlocked.Add(ref _ticks, tiempo.Ticks);

    /// <inheritdoc />
    public override long GetTimestamp() => Interlocked.Read(ref _ticks);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _inicio.AddTicks(Interlocked.Read(ref _ticks));

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new TemporizadorInerte();

    private sealed class TemporizadorInerte : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>
/// Pruebas del arbitro y vigilante de PTT (PRP control-rig-hamlib, Fase 4): titular unico, limite de 180 s, latido y desconexion.
/// </summary>
public sealed class CoordinadorPttTests : IDisposable
{
    private readonly TiempoFalsoPtt _reloj = new();
    private readonly ControlRigFalso _radio = new() { Conectado = true };
    private readonly CoordinadorPtt _coordinador;
    private readonly List<LiberacionPtt> _liberaciones = new();

    public CoordinadorPttTests()
    {
        _coordinador = new CoordinadorPtt(_reloj);
        _coordinador.Vincular(_radio);
        _coordinador.PttLiberado += (_, l) => _liberaciones.Add(l);
    }

    public void Dispose() => _coordinador.Dispose();

    [Fact]
    public async Task ActivarAsync_PrimerCliente_ObtieneElPtt()
    {
        // Act
        RespuestaPtt respuesta = await _coordinador.ActivarAsync("web:a");

        // Assert
        respuesta.Resultado.Should().Be(ResultadoPtt.Hecho);
        _coordinador.Titular.Should().Be("web:a");
        _radio.Llamadas.Should().Contain("PTT 1");
    }

    [Fact]
    public async Task ActivarAsync_SegundoClienteMientrasTransmite_RecibeRechazoExplicado()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:a");

        // Act
        RespuestaPtt segundo = await _coordinador.ActivarAsync("movil:b");

        // Assert
        segundo.Resultado.Should().Be(ResultadoPtt.OcupadoPorOtro);
        segundo.CodigoHttp.Should().Be(409);
        segundo.Motivo.Should().Contain("otro cliente");
        _coordinador.Titular.Should().Be("web:a");
        _radio.Llamadas.Count(l => l == "PTT 1").Should().Be(1);
    }

    [Fact]
    public async Task ActivarAsync_ElMismoClienteDosVeces_NoAmpliaElLimiteDeTiempo()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:a");
        _reloj.Avanzar(TimeSpan.FromSeconds(100));

        // Act
        RespuestaPtt repetida = await _coordinador.ActivarAsync("web:a");
        _reloj.Avanzar(TimeSpan.FromSeconds(81));
        bool liberado = await _coordinador.VigilarAsync();

        // Assert
        repetida.Resultado.Should().Be(ResultadoPtt.YaEsTitular);
        liberado.Should().BeTrue("el contador sigue desde la primera pulsacion: 181 s en total");
    }

    [Fact]
    public async Task VigilarAsync_ConMasDe180SegundosTransmitiendo_LiberaElPtt()
    {
        // Arrange
        await _coordinador.ActivarAsync("local:pantalla");
        _reloj.Avanzar(TimeSpan.FromSeconds(181));

        // Act
        bool liberado = await _coordinador.VigilarAsync();

        // Assert
        liberado.Should().BeTrue();
        _coordinador.Titular.Should().BeNull();
        _radio.Llamadas.Last().Should().Be("PTT 0");
        _liberaciones.Should().ContainSingle(l => l.Motivo == MotivoLiberacionPtt.LimiteDeTiempo && l.Cliente == "local:pantalla");
    }

    [Fact]
    public async Task VigilarAsync_Con179Segundos_NoLibera()
    {
        // Arrange
        await _coordinador.ActivarAsync("local:pantalla");
        _reloj.Avanzar(TimeSpan.FromSeconds(179));

        // Act
        bool liberado = await _coordinador.VigilarAsync();

        // Assert
        liberado.Should().BeFalse();
        _coordinador.Titular.Should().Be("local:pantalla");
    }

    [Fact]
    public void LimiteTransmision_PorDefecto_Es180Segundos()
    {
        _coordinador.LimiteTransmision.Should().Be(TimeSpan.FromSeconds(180));
    }

    [Fact]
    public async Task ClienteDesconectadoAsync_ElTitular_LiberaYOtroClientePuedePedirlo()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:a");

        // Act
        await _coordinador.ClienteDesconectadoAsync("web:a");
        RespuestaPtt otro = await _coordinador.ActivarAsync("movil:b");

        // Assert
        _liberaciones.Should().ContainSingle(l => l.Motivo == MotivoLiberacionPtt.TitularDesconectado);
        otro.Resultado.Should().Be(ResultadoPtt.Hecho);
        _coordinador.Titular.Should().Be("movil:b");
    }

    [Fact]
    public async Task ClienteDesconectadoAsync_UnClienteQueNoEsTitular_NoTocaElPtt()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:a");

        // Act
        await _coordinador.ClienteDesconectadoAsync("movil:b");

        // Assert
        _coordinador.Titular.Should().Be("web:a");
    }

    [Fact]
    public async Task VigilarAsync_ClienteRemotoSinLatidoMasDe2Segundos_LiberaElPtt()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:a", exigirLatido: true);
        _reloj.Avanzar(TimeSpan.FromMilliseconds(2100));

        // Act
        bool liberado = await _coordinador.VigilarAsync();

        // Assert
        liberado.Should().BeTrue();
        _liberaciones.Should().ContainSingle(l => l.Motivo == MotivoLiberacionPtt.SinLatido);
    }

    [Fact]
    public async Task VigilarAsync_ClienteRemotoQueDaLatidos_MantieneElPtt()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:a", exigirLatido: true);

        // Act
        for (int i = 0; i < 6; i++)
        {
            _reloj.Avanzar(TimeSpan.FromMilliseconds(500));
            _coordinador.RegistrarLatido("web:a");
            await _coordinador.VigilarAsync();
        }

        // Assert
        _coordinador.Titular.Should().Be("web:a");
    }

    [Fact]
    public async Task VigilarAsync_ClienteLocalSinLatido_NoSeLibera()
    {
        // Arrange
        await _coordinador.ActivarAsync("local:pantalla", exigirLatido: false);
        _reloj.Avanzar(TimeSpan.FromSeconds(30));

        // Act
        bool liberado = await _coordinador.VigilarAsync();

        // Assert
        liberado.Should().BeFalse();
    }

    [Fact]
    public async Task LiberarRemotosAsync_ConRemotoTransmitiendo_LoLibera()
    {
        // Arrange
        await _coordinador.ActivarAsync("movil:a");

        // Act
        await _coordinador.LiberarRemotosAsync(MotivoLiberacionPtt.ConexionPerdida);

        // Assert
        _coordinador.Titular.Should().BeNull();
        _liberaciones.Should().ContainSingle(l => l.Motivo == MotivoLiberacionPtt.ConexionPerdida);
    }

    [Fact]
    public async Task LiberarRemotosAsync_ConTitularLocal_NoLoLibera()
    {
        // Arrange
        await _coordinador.ActivarAsync("local:pantalla");

        // Act
        await _coordinador.LiberarRemotosAsync(MotivoLiberacionPtt.ConexionPerdida);

        // Assert
        _coordinador.Titular.Should().Be("local:pantalla");
    }

    [Fact]
    public async Task LiberarAsync_ClienteQueNoEsTitular_SeRechazaPeroForzarLoLibera()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:a");

        // Act
        RespuestaPtt rechazada = await _coordinador.LiberarAsync("movil:b");
        RespuestaPtt forzada = await _coordinador.LiberarAsync("web:limite-de-tiempo", forzar: true);

        // Assert
        rechazada.Resultado.Should().Be(ResultadoPtt.OcupadoPorOtro);
        forzada.Exito.Should().BeTrue();
        _coordinador.Titular.Should().BeNull();
        _liberaciones.Should().ContainSingle(l => l.Motivo == MotivoLiberacionPtt.Forzada);
    }

    [Fact]
    public async Task LiberarAsync_SinTitular_EnviaIgualmenteLaOrdenDeSoltar()
    {
        // Act
        RespuestaPtt respuesta = await _coordinador.LiberarAsync("web:a");

        // Assert
        respuesta.Exito.Should().BeTrue();
        _radio.Llamadas.Should().Contain("PTT 0");
    }

    [Fact]
    public async Task ActivarAsync_SinRadioVinculado_DevuelveSinRadio()
    {
        // Arrange
        _coordinador.Vincular(null);

        // Act
        RespuestaPtt respuesta = await _coordinador.ActivarAsync("web:a");

        // Assert
        respuesta.Resultado.Should().Be(ResultadoPtt.SinRadio);
        respuesta.CodigoHttp.Should().Be(503);
    }

    [Fact]
    public async Task ActivarAsync_ElRadioFallaAlTransmitir_NoQuedaTitularYSeIntentaSoltar()
    {
        // Arrange
        _radio.Fallos["PTT"] = new InvalidOperationException("fallo de CAT");

        // Act
        RespuestaPtt respuesta = await _coordinador.ActivarAsync("web:a");

        // Assert
        respuesta.Resultado.Should().Be(ResultadoPtt.Error);
        _coordinador.Titular.Should().BeNull();
        _radio.Llamadas.Should().Contain("PTT 0");
    }

    [Fact]
    public async Task Vincular_ConUnTitular_LoDescartaYAvisa()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:a");

        // Act
        _coordinador.Vincular(null);

        // Assert
        _coordinador.Titular.Should().BeNull();
        _liberaciones.Should().ContainSingle(l => l.Motivo == MotivoLiberacionPtt.RadioDesconectado);
    }

    [Fact]
    public async Task Vigilante_ConTemporizadorReal_LiberaSoloAlSuperarElLimite()
    {
        // Arrange: limite de 300 ms y vigilancia cada 50 ms con el reloj del sistema.
        using CoordinadorPtt real = new(null, null, new OpcionesCoordinadorPtt(
            TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2)));
        ControlRigFalso radio = new() { Conectado = true };
        real.Vincular(radio);
        TaskCompletionSource<LiberacionPtt> liberado = new(TaskCreationOptions.RunContinuationsAsynchronously);
        real.PttLiberado += (_, l) => liberado.TrySetResult(l);

        // Act
        await real.ActivarAsync("local:pantalla");
        LiberacionPtt resultado = await liberado.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        resultado.Motivo.Should().Be(MotivoLiberacionPtt.LimiteDeTiempo);
        real.Titular.Should().BeNull();
        radio.Llamadas.Last().Should().Be("PTT 0");
    }

    [Fact]
    public async Task ControlRigConCoordinadorPtt_EnviaElPttPorElCoordinador()
    {
        // Arrange
        ControlRigConCoordinadorPtt decorado = new(_radio, _coordinador);
        await _coordinador.ActivarAsync("web:a");

        // Act
        Func<Task> pedirDesdeServicioInterno = async () => await decorado.CambiarPttAsync(true);

        // Assert
        await pedirDesdeServicioInterno.Should().ThrowAsync<InvalidOperationException>().WithMessage("*otro cliente*");
    }
}
