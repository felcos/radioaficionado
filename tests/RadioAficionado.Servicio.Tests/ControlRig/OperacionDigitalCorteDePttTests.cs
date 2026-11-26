using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// El audio de transmision se corta cuando el coordinador libera el PTT por su cuenta (bloqueo, limite, suspension, dispositivo
/// desconectado...) y no cuando lo suelta el propio titular. Con el coordinador real y una radio de prueba: no se emite nada real.
/// </summary>
public sealed class OperacionDigitalCorteDePttTests : IDisposable
{
    private readonly TiempoFalsoPtt _reloj = new();
    private readonly ControlRigFalso _radio = new() { Conectado = true };
    private readonly CoordinadorPtt _coordinador;

    public OperacionDigitalCorteDePttTests()
    {
        _coordinador = new CoordinadorPtt(_reloj);
        _coordinador.Vincular(_radio);
    }

    public void Dispose() => _coordinador.Dispose();

    [Theory]
    [InlineData(MotivoLiberacionPtt.Bloqueo)]
    [InlineData(MotivoLiberacionPtt.Suspension)]
    [InlineData(MotivoLiberacionPtt.DispositivoDesconectado)]
    [InlineData(MotivoLiberacionPtt.CierreAplicacion)]
    public async Task ElAudioSeCancelaSiElCoordinadorLiberaElPttPorSuCuenta(MotivoLiberacionPtt motivo)
    {
        // Arrange
        using CancellationTokenSource corte = new();
        using CorteDeAudioPorPtt vinculo = new(_coordinador, "interno", corte);
        await _coordinador.ActivarAsync("interno");

        // Act
        await _coordinador.LiberarTodoAsync(motivo);

        // Assert
        corte.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task ElAudioSeCancelaAlLlegarAlLimiteDeTiempo()
    {
        // Arrange
        using CancellationTokenSource corte = new();
        using CorteDeAudioPorPtt vinculo = new(_coordinador, "interno", corte);
        _coordinador.Configurar(new ConfiguracionPtt { LimiteSegundos = 15 }, MetodoPttPerfil.TarjetaCm108);
        await _coordinador.ActivarAsync("interno");

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(16));
        await _coordinador.VigilarAsync();

        // Assert
        corte.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task ElAudioSeCancelaSiSeDesconectaElDispositivoTransmitiendo()
    {
        // Arrange
        using CancellationTokenSource corte = new();
        using CorteDeAudioPorPtt vinculo = new(_coordinador, "interno", corte);
        await _coordinador.ActivarAsync("interno");

        // Act
        await _coordinador.DispositivoDesconectadoAsync("tarjeta");

        // Assert
        corte.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task ElAudioNoSeCancelaSiElPropioTitularSueltaElPtt()
    {
        // Arrange
        using CancellationTokenSource corte = new();
        using CorteDeAudioPorPtt vinculo = new(_coordinador, "interno", corte);
        await _coordinador.ActivarAsync("interno");

        // Act
        await _coordinador.LiberarAsync("interno");

        // Assert
        corte.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public async Task ElAudioNoSeCancelaPorElPttDeOtroCliente()
    {
        // Arrange
        using CancellationTokenSource corte = new();
        using CorteDeAudioPorPtt vinculo = new(_coordinador, "interno", corte);
        await _coordinador.ActivarAsync("web:u", exigirLatido: true);

        // Act
        await _coordinador.LiberarTodoAsync(MotivoLiberacionPtt.Bloqueo);

        // Assert
        corte.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public async Task TrasCerrarElVinculo_YaNoSeCancelaNada()
    {
        // Arrange
        using CancellationTokenSource corte = new();
        CorteDeAudioPorPtt vinculo = new(_coordinador, "interno", corte);
        await _coordinador.ActivarAsync("interno");
        vinculo.Dispose();

        // Act
        await _coordinador.LiberarTodoAsync(MotivoLiberacionPtt.Bloqueo);

        // Assert
        corte.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public void SinCoordinador_ElVinculoNoHaceNadaYNoLanza()
    {
        // Arrange
        using CancellationTokenSource corte = new();

        // Act
        Action accion = () => new CorteDeAudioPorPtt(null, "interno", corte).Dispose();

        // Assert
        accion.Should().NotThrow();
    }

    [Fact]
    public async Task UnCorteYaCerradoPorElAudio_NoHaceFallarAlCoordinador()
    {
        // Arrange
        CancellationTokenSource corte = new();
        using CorteDeAudioPorPtt vinculo = new(_coordinador, "interno", corte);
        await _coordinador.ActivarAsync("interno");
        corte.Dispose();

        // Act
        Func<Task> accion = () => _coordinador.LiberarTodoAsync(MotivoLiberacionPtt.Bloqueo);

        // Assert
        await accion.Should().NotThrowAsync();
    }
}
