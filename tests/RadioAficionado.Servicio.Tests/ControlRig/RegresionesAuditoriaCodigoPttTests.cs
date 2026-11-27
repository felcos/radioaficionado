using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Regresiones de la auditoria de codigo 2026-11-26: evento "PTT concedido" (M-1), aviso <see cref="TipoAvisoPtt.LiberacionPendiente"/>
/// y liberacion del radio anterior al vincular otro (M-5). Radio simulado, sin hardware.
/// </summary>
public sealed class RegresionesAuditoriaCodigoPttTests : IDisposable
{
    private readonly TiempoFalsoPtt _reloj = new();
    private readonly ControlRigFalso _radio = new() { Conectado = true };
    private readonly CoordinadorPtt _coordinador;
    private readonly List<ConcesionPtt> _concesiones = [];
    private readonly List<AvisoPtt> _avisos = [];

    public RegresionesAuditoriaCodigoPttTests()
    {
        _coordinador = new CoordinadorPtt(_reloj);
        _coordinador.Vincular(_radio);
        _coordinador.PttConcedido += (_, c) => _concesiones.Add(c);
        _coordinador.AvisoEmitido += (_, a) => _avisos.Add(a);
    }

    public void Dispose() => _coordinador.Dispose();

    // ------------------------------------------------------------------ PttConcedido

    [Fact]
    public async Task ActivarAsync_ConcedeElPtt_DisparaPttConcedidoUnaVezConElCliente()
    {
        // Act
        RespuestaPtt r = await _coordinador.ActivarAsync("web:ana");

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.Hecho);
        _concesiones.Should().ContainSingle().Which.Cliente.Should().Be("web:ana");
    }

    [Fact]
    public async Task ActivarAsync_YaEsTitular_NoVuelveADispararPttConcedido()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:ana");

        // Act
        RespuestaPtt r = await _coordinador.ActivarAsync("web:ana");

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.YaEsTitular);
        _concesiones.Should().HaveCount(1);
    }

    [Fact]
    public async Task ActivarAsync_OcupadoPorOtro_NoDisparaPttConcedido()
    {
        // Arrange
        await _coordinador.ActivarAsync("local:dueno");
        _concesiones.Clear();

        // Act
        RespuestaPtt r = await _coordinador.ActivarAsync("web:ana");

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.OcupadoPorOtro);
        _concesiones.Should().BeEmpty();
    }

    [Fact]
    public async Task ActivarAsync_ConBloqueo_NoDisparaPttConcedido()
    {
        // Arrange
        await _coordinador.EstablecerBloqueoAsync(true, "local");

        // Act
        RespuestaPtt r = await _coordinador.ActivarAsync("web:ana");

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.Bloqueado);
        _concesiones.Should().BeEmpty();
    }

    [Fact]
    public async Task ActivarAsync_SinRadio_NoDisparaPttConcedido()
    {
        // Arrange
        _radio.Conectado = false;

        // Act
        RespuestaPtt r = await _coordinador.ActivarAsync("web:ana");

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.SinRadio);
        _concesiones.Should().BeEmpty();
    }

    [Fact]
    public async Task ActivarAsync_LaOrdenFallaEnElRadio_NoDisparaPttConcedido()
    {
        // Arrange
        _radio.Fallos["PTT"] = new IOException("sin respuesta");

        // Act
        RespuestaPtt r = await _coordinador.ActivarAsync("web:ana");

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.Error);
        _concesiones.Should().BeEmpty();
    }

    [Fact]
    public async Task ActivarAsync_UnSuscriptorDePttConcedidoLanzaUnaExcepcion_NoRompeLaConcesion()
    {
        // Arrange
        _coordinador.PttConcedido += (_, _) => throw new InvalidOperationException("suscriptor roto");

        // Act
        RespuestaPtt r = await _coordinador.ActivarAsync("web:ana");

        // Assert
        r.Resultado.Should().Be(ResultadoPtt.Hecho);
        _coordinador.Titular.Should().Be("web:ana");
    }

    // ------------------------------------------------------------------ LiberacionPendiente

    [Fact]
    public async Task LiberarAsync_LaOrdenFalla_EmiteUnAvisoLiberacionPendienteYNoLoRepiteEnCadaTick()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:ana");
        _radio.Fallos["PTTOFF"] = new IOException("el radio no responde");

        // Act
        await _coordinador.LiberarAsync("web:ana");
        await _coordinador.VigilarAsync();
        await _coordinador.VigilarAsync();

        // Assert
        _coordinador.LiberacionPendiente.Should().BeTrue();
        _avisos.Where(a => a.Tipo == TipoAvisoPtt.LiberacionPendiente).Should().ContainSingle().Which.Cliente.Should().Be("web:ana");
    }

    [Fact]
    public async Task LiberarAsync_TrasConfirmarseYVolverAFallar_VuelveAAvisar()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:ana");
        _radio.Fallos["PTTOFF"] = new IOException("el radio no responde");
        await _coordinador.LiberarAsync("web:ana");
        _radio.Fallos.Remove("PTTOFF");
        await _coordinador.VigilarAsync();
        await _coordinador.ActivarAsync("web:beto");
        _radio.Fallos["PTTOFF"] = new IOException("el radio no responde");

        // Act
        await _coordinador.LiberarAsync("web:beto");

        // Assert
        _avisos.Count(a => a.Tipo == TipoAvisoPtt.LiberacionPendiente).Should().Be(2);
    }

    // ------------------------------------------------------------------ Vincular (M-5)

    [Fact]
    public async Task Vincular_ConUnTitular_SueltaElPttDelRadioAnterior()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:ana");
        ControlRigFalso nuevo = new() { Conectado = true };

        // Act
        _coordinador.Vincular(nuevo);
        await _coordinador.LiberacionDelRadioAnterior;

        // Assert
        _radio.Llamadas.Should().EndWith("PTT 0");
        nuevo.Llamadas.Should().NotContain(l => l.StartsWith("PTT", StringComparison.Ordinal));
        _coordinador.Titular.Should().BeNull();
    }

    [Fact]
    public async Task Vincular_SinTitular_NoEnviaNingunaOrdenAlRadioAnterior()
    {
        // Arrange
        ControlRigFalso nuevo = new() { Conectado = true };

        // Act
        _coordinador.Vincular(nuevo);
        await _coordinador.LiberacionDelRadioAnterior;

        // Assert
        _radio.Llamadas.Should().NotContain(l => l.StartsWith("PTT", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Vincular_ConUnTitularYElRadioAnteriorNoSuelta_AvisaDeLiberacionPendiente()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:ana");
        _radio.Fallos["PTTOFF"] = new IOException("el radio no responde");

        // Act
        _coordinador.Vincular(new ControlRigFalso { Conectado = true });
        await _coordinador.LiberacionDelRadioAnterior;

        // Assert
        _avisos.Should().Contain(a => a.Tipo == TipoAvisoPtt.LiberacionPendiente);
    }

    [Fact]
    public async Task Vincular_ConLiberacionPendiente_SueltaElRadioAnteriorYLimpiaElEstado()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:ana");
        _radio.Fallos["PTTOFF"] = new IOException("el radio no responde");
        await _coordinador.LiberarAsync("web:ana");
        _radio.Fallos.Remove("PTTOFF");
        int antes = _radio.Llamadas.Count(l => l == "PTT 0");

        // Act
        _coordinador.Vincular(new ControlRigFalso { Conectado = true });
        await _coordinador.LiberacionDelRadioAnterior;

        // Assert
        _radio.Llamadas.Count(l => l == "PTT 0").Should().BeGreaterThan(antes);
        _coordinador.LiberacionPendiente.Should().BeFalse();
    }
}
