using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig.Decoradores;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas de los decoradores del control de radio: transverter, metodo de PTT y split (ninguno, radio y simulado).
/// </summary>
public sealed class DecoradoresControlRigTests
{
    // ---------------------------------------------------------------- transverter

    [Fact]
    public async Task Transverter_CambiarFrecuencia_EnviaLaFrecuenciaDeFi()
    {
        // Arrange: transverter de 144 MHz con FI de 28 MHz: desplazamiento = 144 - 28 = 116 MHz.
        ControlRigFalso interno = new() { Conectado = true };
        await using ControlRigConTransverter control = new(interno, 116_000_000);

        // Act
        await control.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(144_174_000));

        // Assert
        interno.Llamadas.Should().Contain("FREQ 28174000");
    }

    [Fact]
    public async Task Transverter_ObtenerEstado_MuestraLaFrecuenciaDeLaBandaDeOperacion()
    {
        // Arrange
        ControlRigFalso interno = new() { Conectado = true };
        interno.Estado = new EstadoRig { Frecuencia = Frecuencia.DesdeHz(28_174_000), Modo = ModoOperacion.SSB };
        await using ControlRigConTransverter control = new(interno, 116_000_000);

        // Act
        EstadoRig estado = await control.ObtenerEstadoAsync();

        // Assert
        estado.Frecuencia.Hz.Should().Be(144_174_000);
    }

    [Fact]
    public async Task Transverter_EventoDeEstado_LlegaConLaFrecuenciaDeBanda()
    {
        // Arrange
        ControlRigFalso interno = new() { Conectado = true };
        await using ControlRigConTransverter control = new(interno, 116_000_000);
        EstadoRig? recibido = null;
        control.EstadoCambiado += (_, estado) => recibido = estado;

        // Act
        interno.EmitirEstado(new EstadoRig { Frecuencia = Frecuencia.DesdeHz(28_000_000), Modo = ModoOperacion.CW });

        // Assert
        recibido.Should().NotBeNull();
        recibido!.Frecuencia.Hz.Should().Be(144_000_000);
    }

    [Fact]
    public async Task Transverter_VfoB_TambienSeConvierte()
    {
        // Arrange
        ControlRigFalso interno = new() { Conectado = true };
        await using ControlRigConTransverter control = new(interno, 116_000_000);

        // Act
        await control.CambiarFrecuenciaVfoBAsync(Frecuencia.DesdeHz(144_200_000));

        // Assert
        interno.Llamadas.Should().Contain("VFOB 28200000");
    }

    [Fact]
    public async Task Transverter_DesplazamientoCero_NoCambiaNada()
    {
        // Arrange
        ControlRigFalso interno = new() { Conectado = true };
        await using ControlRigConTransverter control = new(interno, 0);

        // Act
        await control.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(14_074_000));
        EstadoRig estado = await control.ObtenerEstadoAsync();

        // Assert
        interno.Llamadas.Should().Contain("FREQ 14074000");
        estado.Frecuencia.Hz.Should().Be(14_074_000);
    }

    [Fact]
    public async Task Transverter_FrecuenciaQueDejaLaFiNoPositiva_Lanza()
    {
        // Arrange
        ControlRigFalso interno = new() { Conectado = true };
        await using ControlRigConTransverter control = new(interno, 116_000_000);

        // Act
        Func<Task> accion = async () => await control.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(100_000_000));

        // Assert
        await accion.Should().ThrowAsync<ArgumentOutOfRangeException>();
        interno.Llamadas.Should().NotContain(l => l.StartsWith("FREQ", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- metodo de PTT

    [Fact]
    public async Task MetodoPtt_Cat_UsaLaOrdenDePtt()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConMetodoPtt control = new(interno, MetodoPttPerfil.Cat, lineasPorMotor: false);

        // Act
        await control.CambiarPttAsync(true);

        // Assert
        interno.Llamadas.Should().Equal("PTT 1");
    }

    [Fact]
    public async Task MetodoPtt_DtrConCatNativo_ManejaLaLineaDtr()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConMetodoPtt control = new(interno, MetodoPttPerfil.Dtr, lineasPorMotor: false);

        // Act
        await control.CambiarPttAsync(true);

        // Assert
        interno.Llamadas.Should().Equal("PTTDTR 1");
    }

    [Fact]
    public async Task MetodoPtt_RtsConCatNativo_ManejaLaLineaRts()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConMetodoPtt control = new(interno, MetodoPttPerfil.Rts, lineasPorMotor: false);

        // Act
        await control.CambiarPttAsync(false);

        // Assert
        interno.Llamadas.Should().Equal("PTTRTS 0");
    }

    [Theory]
    [InlineData(MetodoPttPerfil.Dtr)]
    [InlineData(MetodoPttPerfil.Rts)]
    public async Task MetodoPtt_LineasPorMotorHamlib_BastaLaOrdenDePtt(MetodoPttPerfil metodo)
    {
        // Arrange: con Hamlib el metodo va en el arranque del motor (-P DTR|RTS).
        ControlRigFalso interno = new();
        await using ControlRigConMetodoPtt control = new(interno, metodo, lineasPorMotor: true);

        // Act
        await control.CambiarPttAsync(true);

        // Assert
        interno.Llamadas.Should().Equal("PTT 1");
    }

    [Fact]
    public async Task MetodoPtt_Vox_NoActivaElPtt()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConMetodoPtt control = new(interno, MetodoPttPerfil.Vox, lineasPorMotor: false);

        // Act
        await control.CambiarPttAsync(true);

        // Assert
        interno.Llamadas.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- split

    [Fact]
    public async Task Split_Ninguno_NoTocaElPtt()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConSplit control = new(interno, ModoSplit.Ninguno, 1500);

        // Act
        await control.CambiarPttAsync(true);
        await control.CambiarPttAsync(false);

        // Assert
        interno.Llamadas.Should().Equal("PTT 1", "PTT 0");
    }

    [Fact]
    public async Task Split_Radio_AlAplicarActivaElSplitDelRadio()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConSplit control = new(interno, ModoSplit.Radio, 0);

        // Act
        await control.AplicarAsync();

        // Assert
        interno.Llamadas.Should().Equal("SPLIT 1");
    }

    [Fact]
    public async Task Split_Radio_CambiarFrecuenciaPoneTambienElVfoBConElDesplazamiento()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConSplit control = new(interno, ModoSplit.Radio, 2000);

        // Act
        await control.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(14_074_000));

        // Assert
        interno.Llamadas.Should().Equal("FREQ 14074000", "VFOB 14076000");
    }

    [Fact]
    public async Task Split_Simulado_AlTransmitirDesplazaLaFrecuenciaYDespuesLaRestaura()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConSplit control = new(interno, ModoSplit.Simulado, 1500);

        // Act
        await control.CambiarPttAsync(true);
        await control.CambiarPttAsync(false);

        // Assert: la frecuencia cambia ANTES del PTT y se restaura DESPUES de soltarlo; el split interno del radio no se usa.
        interno.Llamadas.Should().Equal("ESTADO", "FREQ 14075500", "PTT 1", "PTT 0", "FREQ 14074000");
        interno.Llamadas.Should().NotContain(l => l.StartsWith("SPLIT", StringComparison.Ordinal));
        interno.Llamadas.Should().NotContain(l => l.StartsWith("VFOB", StringComparison.Ordinal));
        control.HayFrecuenciaPendienteDeRestaurar.Should().BeFalse();
    }

    [Fact]
    public async Task Split_Simulado_SiFallaElPttSeRestauraLaFrecuencia()
    {
        // Arrange
        ControlRigFalso interno = new();
        interno.Fallos["PTT"] = new InvalidOperationException("rig sin respuesta");
        await using ControlRigConSplit control = new(interno, ModoSplit.Simulado, 1500);

        // Act
        Func<Task> accion = async () => await control.CambiarPttAsync(true);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
        interno.Estado.Frecuencia.Hz.Should().Be(14_074_000);
        control.HayFrecuenciaPendienteDeRestaurar.Should().BeFalse();
    }

    [Fact]
    public async Task Split_Simulado_SiFallaSoltarElPttIgualSeRestauraLaFrecuencia()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConSplit control = new(interno, ModoSplit.Simulado, 1500);
        await control.CambiarPttAsync(true);
        interno.Fallos["PTTOFF"] = new InvalidOperationException("sin respuesta");

        // Act
        Func<Task> accion = async () => await control.CambiarPttAsync(false);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
        interno.Estado.Frecuencia.Hz.Should().Be(14_074_000);
    }

    [Fact]
    public async Task Split_Simulado_DosPttSeguidosNoPierdenLaFrecuenciaOriginal()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConSplit control = new(interno, ModoSplit.Simulado, 1500);

        // Act
        await control.CambiarPttAsync(true);
        await control.CambiarPttAsync(true);
        await control.CambiarPttAsync(false);

        // Assert
        interno.Estado.Frecuencia.Hz.Should().Be(14_074_000);
    }

    [Fact]
    public async Task Split_SimuladoConDesplazamientoCero_ActuaComoSinSplit()
    {
        // Arrange
        ControlRigFalso interno = new();
        await using ControlRigConSplit control = new(interno, ModoSplit.Simulado, 0);

        // Act
        await control.CambiarPttAsync(true);

        // Assert
        interno.Llamadas.Should().Equal("PTT 1");
    }

    [Fact]
    public async Task Split_AplicarAsync_ElModeloNoSoportaSplit_NoLanza()
    {
        // Arrange
        ControlRigFalso interno = new();
        interno.Fallos["SPLIT"] = new NotSupportedException("sin split");
        await using ControlRigConSplit control = new(interno, ModoSplit.Radio, 0);

        // Act
        Func<Task> accion = async () => await control.AplicarAsync();

        // Assert
        await accion.Should().NotThrowAsync();
    }

    // ---------------------------------------------------------------- cadena y liberacion

    [Fact]
    public async Task Cadena_TransverterSobreSplitSimulado_AplicaElDesplazamientoEnFi()
    {
        // Arrange: usuario ve 144.174 MHz; FI = 28.174; split simulado +1500 Hz sobre la FI.
        ControlRigFalso interno = new();
        interno.Estado = new EstadoRig { Frecuencia = Frecuencia.DesdeHz(28_174_000), Modo = ModoOperacion.SSB };
        ControlRigConSplit split = new(interno, ModoSplit.Simulado, 1500);
        await using ControlRigConTransverter control = new(split, 116_000_000);

        // Act
        await control.CambiarPttAsync(true);
        await control.CambiarPttAsync(false);

        // Assert
        interno.Llamadas.Should().Equal("ESTADO", "FREQ 28175500", "PTT 1", "PTT 0", "FREQ 28174000");
    }

    [Fact]
    public async Task Decorador_DisposeAsync_LiberaElControlInterno()
    {
        // Arrange
        ControlRigFalso interno = new();
        ControlRigConMetodoPtt control = new(interno, MetodoPttPerfil.Cat, false);

        // Act
        await control.DisposeAsync();
        await control.DisposeAsync();

        // Assert
        interno.Liberado.Should().BeTrue();
        interno.Llamadas.Count(l => l == "DISPOSE").Should().Be(1);
    }

    [Fact]
    public async Task Decorador_TrasDispose_DejaDeReenviarEventos()
    {
        // Arrange
        ControlRigFalso interno = new();
        ControlRigConMetodoPtt control = new(interno, MetodoPttPerfil.Cat, false);
        int eventos = 0;
        control.EstadoCambiado += (_, _) => eventos++;
        await control.DisposeAsync();

        // Act
        interno.EmitirEstado(new EstadoRig { Frecuencia = Frecuencia.DesdeHz(7_000_000) });

        // Assert
        eventos.Should().Be(0);
    }
}
