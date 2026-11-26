using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests del estado en memoria de la automatización: avisos, avisos únicos y pausa de descargas.
/// </summary>
public sealed class EstadoAutomatizacionConfirmacionesTests
{
    private static readonly DateTimeOffset _ahora = new(2025, 7, 1, 12, 0, 0, TimeSpan.Zero);

    private static AvisoAutomatizacion Aviso(string texto) => new(_ahora, NivelAviso.Informacion, ServicioExterno.LoTW, texto);

    [Fact]
    public void AgregarAviso_PonePrimeroElMasNuevoYCuentaSinLeer()
    {
        // Arrange
        EstadoAutomatizacionConfirmaciones estado = new();

        // Act
        estado.AgregarAviso(Aviso("uno"));
        estado.AgregarAviso(Aviso("dos"));

        // Assert
        estado.ObtenerAvisos().Select(a => a.Mensaje).Should().Equal("dos", "uno");
        estado.AvisosSinLeer.Should().Be(2);
    }

    [Fact]
    public void AgregarAviso_ConMasDelMaximo_ConservaSoloLosMasNuevos()
    {
        // Arrange
        EstadoAutomatizacionConfirmaciones estado = new();

        // Act
        for (int i = 0; i < EstadoAutomatizacionConfirmaciones.MaximoAvisos + 10; i++)
        {
            estado.AgregarAviso(Aviso($"a{i}"));
        }

        // Assert
        estado.ObtenerAvisos().Should().HaveCount(EstadoAutomatizacionConfirmaciones.MaximoAvisos);
        estado.ObtenerAvisos()[0].Mensaje.Should().Be($"a{EstadoAutomatizacionConfirmaciones.MaximoAvisos + 9}");
    }

    [Fact]
    public void MarcarAvisosLeidos_PoneElContadorACero()
    {
        // Arrange
        EstadoAutomatizacionConfirmaciones estado = new();
        estado.AgregarAviso(Aviso("uno"));

        // Act
        estado.MarcarAvisosLeidos();

        // Assert
        estado.AvisosSinLeer.Should().Be(0);
    }

    [Fact]
    public void AgregarAvisoUnico_ConLaMismaClave_SoloLoAnadeUnaVez()
    {
        // Arrange
        EstadoAutomatizacionConfirmaciones estado = new();

        // Act
        bool primero = estado.AgregarAvisoUnico("LoTW:sinconfig", Aviso("uno"));
        bool segundo = estado.AgregarAvisoUnico("LoTW:sinconfig", Aviso("dos"));

        // Assert
        (primero, segundo).Should().Be((true, false));
        estado.ObtenerAvisos().Should().ContainSingle();
    }

    [Fact]
    public void ReiniciarAvisosUnicos_PermiteVolverAEmitirElAvisoDeEseServicio()
    {
        // Arrange
        EstadoAutomatizacionConfirmaciones estado = new();
        estado.AgregarAvisoUnico("LoTW:sinconfig", Aviso("uno"));

        // Act
        estado.ReiniciarAvisosUnicos(ServicioExterno.LoTW);
        bool denuevo = estado.AgregarAvisoUnico("LoTW:sinconfig", Aviso("dos"));

        // Assert
        denuevo.Should().BeTrue();
    }

    [Fact]
    public void RegistrarFalloDescarga_AlLlegarAlLimite_AbreLaPausaYLaCierraTrasElTiempo()
    {
        // Arrange
        EstadoAutomatizacionConfirmaciones estado = new();
        bool abierta = false;

        // Act
        for (int i = 0; i < 5; i++)
        {
            abierta = estado.RegistrarFalloDescarga(ServicioExterno.LoTW, _ahora, 5, TimeSpan.FromMinutes(60));
        }

        // Assert
        abierta.Should().BeTrue();
        estado.DescargaPausada(ServicioExterno.LoTW, _ahora.AddMinutes(59)).Should().BeTrue();
        estado.DescargaPausada(ServicioExterno.LoTW, _ahora.AddMinutes(61)).Should().BeFalse();
    }

    [Fact]
    public void RegistrarExitoDescarga_ReiniciaElContadorDeFallos()
    {
        // Arrange
        EstadoAutomatizacionConfirmaciones estado = new();
        estado.RegistrarFalloDescarga(ServicioExterno.LoTW, _ahora, 2, TimeSpan.FromMinutes(60));

        // Act
        estado.RegistrarExitoDescarga(ServicioExterno.LoTW);
        bool abierta = estado.RegistrarFalloDescarga(ServicioExterno.LoTW, _ahora, 2, TimeSpan.FromMinutes(60));

        // Assert
        abierta.Should().BeFalse();
    }
}
