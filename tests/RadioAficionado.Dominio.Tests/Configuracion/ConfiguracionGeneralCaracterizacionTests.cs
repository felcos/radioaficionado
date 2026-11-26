using FluentAssertions;
using RadioAficionado.Dominio.Configuracion;

namespace RadioAficionado.Dominio.Tests.Configuracion;

/// <summary>
/// Tests de caracterizacion (Fase 0 del PRP de temas): fijan los valores por defecto ACTUALES de
/// <see cref="ConfiguracionGeneral"/> y su serializacion JSON, que no deben cambiar al anadir la apariencia.
/// </summary>
public class ConfiguracionGeneralCaracterizacionTests
{
    [Fact]
    public void ConfiguracionGeneral_ValoresPorDefecto_ConservanLosCamposHistoricos()
    {
        // Act
        ConfiguracionGeneral config = new();

        // Assert
        config.IdiomaInterfaz.Should().Be("es");
        config.IniciarMinimizado.Should().BeFalse();
        config.MostrarNotificaciones.Should().BeTrue();
        config.RutaBaseDatos.Should().BeEmpty();
    }

    [Fact]
    public void ConfiguracionGeneral_JsonAntiguoSinCamposDeApariencia_SeDeserializaConValoresPorDefecto()
    {
        // Arrange (fichero escrito por una version anterior, sin ningun campo de tema)
        string jsonAntiguo = "{\"IdiomaInterfaz\":\"en\",\"FormatoFecha\":\"yyyy-MM-dd\",\"MaxBackups\":3}";

        // Act
        ConfiguracionGeneral? config = System.Text.Json.JsonSerializer.Deserialize<ConfiguracionGeneral>(jsonAntiguo);

        // Assert
        config.Should().NotBeNull();
        config!.IdiomaInterfaz.Should().Be("en");
        config.FormatoFecha.Should().Be("yyyy-MM-dd");
        config.MaxBackups.Should().Be(3);
        config.BackupAutomatico.Should().BeTrue();
    }

    [Fact]
    public void ConfiguracionCompleta_General_NoEsNulaPorDefecto()
    {
        // Act
        ConfiguracionCompleta completa = new();

        // Assert
        completa.General.Should().NotBeNull();
    }
}
