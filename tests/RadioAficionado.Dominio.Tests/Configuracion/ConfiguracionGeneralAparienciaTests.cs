using System.Text.Json;
using FluentAssertions;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;

namespace RadioAficionado.Dominio.Tests.Configuracion;

/// <summary>
/// Tests de los campos de apariencia de <see cref="ConfiguracionGeneral"/> (PRP de temas).
/// </summary>
public class ConfiguracionGeneralAparienciaTests
{
    [Fact]
    public void ConfiguracionGeneral_ValoresPorDefecto_AparienciaDePartida()
    {
        // Act
        ConfiguracionGeneral config = new();

        // Assert
        config.Tema.Should().Be("azul-claro");
        config.TemaElegidoPorUsuario.Should().BeFalse();
        config.TamanoTexto.Should().Be(100);
        config.Densidad.Should().Be("comoda");
        config.ReducirMovimiento.Should().Be("sistema");
        config.OnboardingCompletado.Should().BeFalse();
    }

    [Fact]
    public void ConfiguracionGeneral_TemaPorDefecto_ExisteEnElCatalogo()
    {
        // Act
        ConfiguracionGeneral config = new();

        // Assert
        CatalogoTemas.ObtenerPorId(config.Tema).Should().NotBeNull();
    }

    [Fact]
    public void ConfiguracionGeneral_RoundTripJson_ConservaLaApariencia()
    {
        // Arrange
        ConfiguracionGeneral original = new()
        {
            Tema = "suave-calido",
            TemaElegidoPorUsuario = true,
            TamanoTexto = 130,
            Densidad = "compacta",
            ReducirMovimiento = "reducir",
            OnboardingCompletado = true
        };

        // Act
        string json = JsonSerializer.Serialize(original);
        ConfiguracionGeneral? copia = JsonSerializer.Deserialize<ConfiguracionGeneral>(json);

        // Assert
        copia.Should().BeEquivalentTo(original);
    }
}
