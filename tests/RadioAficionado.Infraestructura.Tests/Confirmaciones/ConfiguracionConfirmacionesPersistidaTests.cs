using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Configuracion;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests de que los ajustes de confirmaciones sobreviven al fichero de configuración y nunca contienen secretos.
/// </summary>
public sealed class ConfiguracionConfirmacionesPersistidaTests : IDisposable
{
    private readonly string _ruta = Path.Combine(Path.GetTempPath(), $"conf-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_ruta))
        {
            File.Delete(_ruta);
        }
    }

    [Fact]
    public async Task GuardarYCargar_ConAjustesDeConfirmaciones_ConservaTodoIncluidosLosEnumerados()
    {
        // Arrange
        ServicioConfiguracionJson servicio = new(_ruta, NullLogger<ServicioConfiguracionJson>.Instance);
        ConfiguracionCompleta original = new();
        original.Confirmaciones.LoTWUsuario = "EA4ABC";
        original.Confirmaciones.LoTWUbicaciones.Add(new UbicacionLoTW { Indicativo = "EC4CLUB", NombreUbicacion = "Club" });
        original.Confirmaciones.Automatizacion.ModoEnvio = ModoEnvioAutomatico.Periodico;
        original.Confirmaciones.Automatizacion.ServiciosEnvio.Add(ServicioExterno.ClubLog);
        original.Confirmaciones.Automatizacion.ServiciosDescarga.Add(ServicioExterno.EQsl);

        // Act
        await servicio.GuardarAsync(original);
        ConfiguracionCompleta cargada = await servicio.CargarAsync();

        // Assert
        cargada.Confirmaciones.LoTWUsuario.Should().Be("EA4ABC");
        cargada.Confirmaciones.LoTWUbicaciones.Should().ContainSingle(u => u.Indicativo == "EC4CLUB" && u.NombreUbicacion == "Club");
        cargada.Confirmaciones.Automatizacion.ModoEnvio.Should().Be(ModoEnvioAutomatico.Periodico);
        cargada.Confirmaciones.Automatizacion.ServiciosEnvio.Should().Equal(ServicioExterno.ClubLog);
        cargada.Confirmaciones.Automatizacion.ServiciosDescarga.Should().Equal(ServicioExterno.EQsl);
    }

    [Fact]
    public async Task Cargar_ConUnFicheroAnteriorSinConfirmaciones_DevuelveAjustesPorDefectoDesactivados()
    {
        // Arrange
        await File.WriteAllTextAsync(_ruta, "{ \"general\": { \"idiomaInterfaz\": \"en\" } }");
        ServicioConfiguracionJson servicio = new(_ruta, NullLogger<ServicioConfiguracionJson>.Instance);

        // Act
        ConfiguracionCompleta cargada = await servicio.CargarAsync();

        // Assert
        cargada.Confirmaciones.Automatizacion.ModoEnvio.Should().Be(ModoEnvioAutomatico.Desactivado);
        cargada.Confirmaciones.LoTWTiempoEsperaSegundos.Should().Be(120);
    }

    [Fact]
    public void ConfiguracionConfirmacionesGuardada_NoTieneNingunaPropiedadDeSecreto()
    {
        // Act
        IEnumerable<string> propiedades = typeof(ConfiguracionConfirmacionesGuardada).GetProperties().Select(p => p.Name);

        // Assert
        propiedades.Should().NotContain(n => n.Contains("Password", StringComparison.OrdinalIgnoreCase)
                                             || n.Contains("Contrasena", StringComparison.OrdinalIgnoreCase)
                                             || n.Contains("ApiKey", StringComparison.OrdinalIgnoreCase)
                                             || n.Contains("Clave", StringComparison.OrdinalIgnoreCase));
    }
}
