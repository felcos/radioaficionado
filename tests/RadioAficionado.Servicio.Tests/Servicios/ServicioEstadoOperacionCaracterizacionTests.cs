using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.Dtos;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Tests.Servicios;

/// <summary>
/// Fase 0 del PRP de control de radio: caracterizacion de <see cref="ServicioEstadoOperacion"/> (conexion al radio,
/// cambios sin conexion y limpieza) con el comportamiento ACTUAL, antes de pasar a perfiles.
/// </summary>
[Trait("Category", "Caracterizacion")]
public sealed class ServicioEstadoOperacionCaracterizacionTests : IAsyncDisposable
{
    private readonly ServicioEstadoOperacion _estado;

    public ServicioEstadoOperacionCaracterizacionTests()
    {
        Mock<IAudioPipeline> audio = new();
        Mock<IServicioWaterfall> waterfall = new();
        _estado = new ServicioEstadoOperacion(audio.Object, waterfall.Object, new Mock<ILogger<ServicioEstadoOperacion>>().Object);
    }

    private static ConfiguracionConexionDto ConfigRigctld(int puerto)
    {
        return new ConfiguracionConexionDto(
            UsarCatSerial: false, Puerto: "", Baudios: 38400, Modelo: "Automatico", BitsDeDatos: 8, BitsDeParada: 1,
            Paridad: "None", RtsEnable: false, DtrEnable: false, MetodoPtt: "CAT", IntervaloPollingMs: 100,
            HostRigctld: "127.0.0.1", PuertoRigctld: puerto, DispositivoAudioEntrada: "", TasaDeMuestreoHz: 48000);
    }

    [Fact]
    public async Task ConectarAsync_CatSerialSinPuerto_NoConectaYPideElPuerto()
    {
        // Arrange
        ConfiguracionConexionDto config = ConfigRigctld(4532) with { UsarCatSerial = true, Puerto = "" };

        // Act
        await _estado.ConectarAsync(config);

        // Assert
        _estado.Conectado.Should().BeFalse();
        _estado.EstadoConexionDetalle.Should().Be("No se pudo conectar");
    }

    [Fact]
    public async Task ConectarAsync_RigctldDisponible_ConectaYExponeElControl()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();

        // Act
        await _estado.ConectarAsync(ConfigRigctld(servidor.Puerto));

        // Assert
        _estado.Conectado.Should().BeTrue();
        _estado.TipoConexion.Should().Contain("rigctld");
        _estado.ControlRig.Should().NotBeNull();
        _estado.EstadoConexionDetalle.Should().Be("Conectado");
    }

    [Fact]
    public async Task ConectarAsync_RigctldNoDisponible_AvisaDelErrorSinLanzar()
    {
        // Arrange: puerto sin servidor
        int puertoSinServidor;
        await using (ServidorRigctldFalso temporal = new())
        {
            puertoSinServidor = temporal.Puerto;
        }

        // Act
        await _estado.ConectarAsync(ConfigRigctld(puertoSinServidor));

        // Assert
        _estado.Conectado.Should().BeFalse();
        _estado.EstadoConexionDetalle.Should().StartWith("Error:");
        _estado.TipoConexion.Should().Be("Error");
    }

    [Fact]
    public async Task ConectarAsync_YaConectado_IgnoraLaSegundaOrden()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await _estado.ConectarAsync(ConfigRigctld(servidor.Puerto));
        IControlRig? primero = _estado.ControlRig;

        // Act
        await _estado.ConectarAsync(ConfigRigctld(servidor.Puerto));

        // Assert
        _estado.ControlRig.Should().BeSameAs(primero);
    }

    [Fact]
    public async Task DesconectarAsync_Conectado_LimpiaElControl()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await _estado.ConectarAsync(ConfigRigctld(servidor.Puerto));

        // Act
        await _estado.DesconectarAsync();

        // Assert
        _estado.Conectado.Should().BeFalse();
        _estado.ControlRig.Should().BeNull();
        _estado.EstadoConexionDetalle.Should().Be("Desconectado");
    }

    [Fact]
    public async Task CambiarFrecuenciaAsync_SinConexion_ActualizaSoloElEstadoLocal()
    {
        // Act
        await _estado.CambiarFrecuenciaAsync(7_074_000);

        // Assert
        _estado.FrecuenciaHz.Should().Be(7_074_000);
        _estado.BandaActual.Should().Be("40m");
    }

    [Fact]
    public async Task CambiarPttAsync_SinConexion_NoHaceNada()
    {
        // Act
        await _estado.CambiarPttAsync(true);

        // Assert
        _estado.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task CambiarPttAsync_Conectado_EnviaLaOrdenAlMotor()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await _estado.ConectarAsync(ConfigRigctld(servidor.Puerto));

        // Act
        await _estado.CambiarPttAsync(true);

        // Assert
        servidor.Comandos.Should().Contain("T 1");
        _estado.Transmitiendo.Should().BeTrue();
    }

    public async ValueTask DisposeAsync()
    {
        await _estado.DisposeAsync();
    }
}
