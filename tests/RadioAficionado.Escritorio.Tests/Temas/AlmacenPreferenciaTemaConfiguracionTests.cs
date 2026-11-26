using FluentAssertions;
using Moq;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Interfaz.Temas;

namespace RadioAficionado.Escritorio.Tests.Temas;

/// <summary>
/// Tests de la persistencia de la preferencia de tema de Escritorio y Movil en la configuracion JSON.
/// </summary>
public class AlmacenPreferenciaTemaConfiguracionTests
{
    [Fact]
    public async Task CargarAsync_ConfiguracionNueva_DevuelveAzulClaroSinEleccion()
    {
        // Arrange
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ConfiguracionCompleta());
        AlmacenPreferenciaTemaConfiguracion almacen = new(servicio.Object);

        // Act
        (string preferencia, bool elegida) = await almacen.CargarAsync();

        // Assert
        (preferencia, elegida).Should().Be((CatalogoTemas.IdPorDefecto, false));
    }

    [Fact]
    public async Task CargarAsync_TemaGuardado_LoDevuelve()
    {
        // Arrange
        ConfiguracionCompleta configuracion = new();
        configuracion.General.Tema = "oscuro";
        configuracion.General.TemaElegidoPorUsuario = true;
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(configuracion);
        AlmacenPreferenciaTemaConfiguracion almacen = new(servicio.Object);

        // Act
        (string preferencia, bool elegida) = await almacen.CargarAsync();

        // Assert
        (preferencia, elegida).Should().Be(("oscuro", true));
    }

    [Fact]
    public async Task CargarAsync_TemaVacioEnDisco_DevuelveAzulClaro()
    {
        // Arrange
        ConfiguracionCompleta configuracion = new();
        configuracion.General.Tema = "  ";
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(configuracion);
        AlmacenPreferenciaTemaConfiguracion almacen = new(servicio.Object);

        // Act
        (string preferencia, _) = await almacen.CargarAsync();

        // Assert
        preferencia.Should().Be(CatalogoTemas.IdPorDefecto);
    }

    [Fact]
    public async Task GuardarAsync_CambiaSoloLosCamposDeTema()
    {
        // Arrange
        ConfiguracionCompleta configuracion = new();
        configuracion.Estacion.IndicativoPropio = "EA4FKR";
        configuracion.General.MaxBackups = 7;
        ConfiguracionCompleta? guardada = null;
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(configuracion);
        servicio.Setup(s => s.GuardarAsync(It.IsAny<ConfiguracionCompleta>(), It.IsAny<CancellationToken>()))
            .Callback<ConfiguracionCompleta, CancellationToken>((c, _) => guardada = c)
            .Returns(Task.CompletedTask);
        AlmacenPreferenciaTemaConfiguracion almacen = new(servicio.Object);

        // Act
        await almacen.GuardarAsync("contraste-claro", true);

        // Assert
        guardada.Should().NotBeNull();
        guardada!.General.Tema.Should().Be("contraste-claro");
        guardada.General.TemaElegidoPorUsuario.Should().BeTrue();
        guardada.Estacion.IndicativoPropio.Should().Be("EA4FKR");
        guardada.General.MaxBackups.Should().Be(7);
    }

    [Fact]
    public void Constructor_ServicioNulo_Lanza()
    {
        // Act
        Action accion = () => _ = new AlmacenPreferenciaTemaConfiguracion(null!);

        // Assert
        accion.Should().Throw<ArgumentNullException>();
    }
}
