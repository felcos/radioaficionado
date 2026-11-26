using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>Receptores virtuales del panel SDR de Escritorio: crear, quitar, rechazo con motivo y salida de audio.</summary>
public sealed class PanelSdrViewModelReceptoresTests
{
    private readonly Mock<IMotorReceptores> _motor = new();
    private readonly SalidaFalsa _salida = new();

    private sealed class SalidaFalsa : ISalidaAudioSdr
    {
        public List<(int Tasa, int Muestras)> Llamadas { get; } = new();

        public bool EstaActiva => true;

        public void Reproducir(ReadOnlySpan<float> muestras, int tasaHz) => Llamadas.Add((tasaHz, muestras.Length));

        public void Detener()
        {
        }

        public void Dispose()
        {
        }
    }

    private PanelSdrViewModel Crear(bool conMotor = true)
        => new(
            Mock.Of<IReceptorSdr>(),
            Mock.Of<IServicioWaterfall>(),
            Mock.Of<IServicioWaterfallSdr>(),
            NullLogger<PanelSdrViewModel>.Instance,
            conMotor ? _motor.Object : null,
            conMotor ? _salida : null);

    private static ICanalReceptor Canal(int id, ConfiguracionCanalReceptor cfg)
    {
        Mock<ICanalReceptor> canal = new();
        canal.SetupGet(c => c.Id).Returns(id);
        canal.SetupGet(c => c.Configuracion).Returns(cfg with { Id = id });
        return canal.Object;
    }

    [Fact]
    public void AgregarReceptor_ConMotor_AnadeElReceptorALaListaConSuDescripcion()
    {
        // Arrange
        _motor.Setup(m => m.CrearCanal(It.IsAny<ConfiguracionCanalReceptor>())).Returns<ConfiguracionCanalReceptor>(c => Canal(7, c));
        PanelSdrViewModel vm = Crear();
        vm.NuevoReceptorFrecuencia = 145_500_000;
        vm.NuevoReceptorModo = ModoDemodulacion.FmEstrecha;

        // Act
        vm.AgregarReceptorCommand.Execute(null);

        // Assert
        vm.ReceptoresVirtuales.Should().ContainSingle();
        vm.ReceptoresVirtuales[0].Id.Should().Be(7);
        vm.ReceptoresVirtuales[0].Descripcion.Should().Contain("145,5000").And.Contain("FmEstrecha");
        vm.EstadoMotor.Should().Contain("creado");
    }

    [Fact]
    public void AgregarReceptor_ConLimiteAlcanzado_MuestraElMotivoYNoAnade()
    {
        // Arrange
        _motor.Setup(m => m.CrearCanal(It.IsAny<ConfiguracionCanalReceptor>())).Throws(new MotorSdrException("Limite de receptores alcanzado (8).", true));
        PanelSdrViewModel vm = Crear();

        // Act
        vm.AgregarReceptorCommand.Execute(null);

        // Assert
        vm.ReceptoresVirtuales.Should().BeEmpty();
        vm.EstadoMotor.Should().Be("Limite de receptores alcanzado (8).");
    }

    [Fact]
    public void QuitarReceptor_LoEliminaDelMotorYDeLaLista()
    {
        // Arrange
        _motor.Setup(m => m.CrearCanal(It.IsAny<ConfiguracionCanalReceptor>())).Returns<ConfiguracionCanalReceptor>(c => Canal(3, c));
        _motor.Setup(m => m.EliminarCanal(3)).Returns(true);
        PanelSdrViewModel vm = Crear();
        vm.AgregarReceptorCommand.Execute(null);
        ReceptorVirtualItem item = vm.ReceptoresVirtuales.Single();

        // Act
        vm.QuitarReceptorCommand.Execute(item);

        // Assert
        vm.ReceptoresVirtuales.Should().BeEmpty();
        _motor.Verify(m => m.EliminarCanal(3), Times.Once);
        vm.EstadoMotor.Should().Contain("eliminado");
    }

    [Fact]
    public void AudioProducido_ParaElAltavoz_VaALaSalidaDeAudio_YElDeOtrosDestinosNo()
    {
        // Arrange
        PanelSdrViewModel vm = Crear();
        float[] muestras = new float[480];

        // Act
        _motor.Raise(m => m.AudioProducido += null, new AudioCanalSdr(1, muestras, 48_000, DestinoAudioSdr.Altavoz));
        _motor.Raise(m => m.AudioProducido += null, new AudioCanalSdr(1, new float[120], 12_000, DestinoAudioSdr.Decodificador));

        // Assert
        _salida.Llamadas.Should().Equal((48_000, 480));
        vm.Should().NotBeNull();
    }

    [Fact]
    public void SinMotor_AgregarYQuitar_NoHacenNadaNiLanzan()
    {
        // Arrange
        PanelSdrViewModel vm = Crear(conMotor: false);

        // Act
        Action accion = () =>
        {
            vm.AgregarReceptorCommand.Execute(null);
            vm.QuitarReceptorCommand.Execute(null);
        };

        // Assert
        accion.Should().NotThrow();
        vm.ReceptoresVirtuales.Should().BeEmpty();
    }

    [Fact]
    public void ModosDisponibles_IncluyeLosSeisModosDelPrp()
    {
        // Arrange
        PanelSdrViewModel vm = Crear();

        // Assert
        vm.ModosDisponibles.Should().BeEquivalentTo(new[]
        {
            ModoDemodulacion.Am, ModoDemodulacion.FmEstrecha, ModoDemodulacion.FmAncha, ModoDemodulacion.Usb, ModoDemodulacion.Lsb, ModoDemodulacion.Cw
        });
    }
}
