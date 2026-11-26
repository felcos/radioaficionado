using FluentAssertions;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Tests.Remoto;

/// <summary>
/// La clave de API de la app de casa hacia la Web se guarda cifrada y se lee del almacen, manteniendo compatibilidad con la configuracion.
/// </summary>
public sealed class ResolutorClaveRelayTests
{
    private readonly Mock<IAlmacenCredenciales> _almacen = new();

    [Fact]
    public async Task Resolver_ConClaveEnConfiguracion_LaDevuelveYLaCopiaAlAlmacenCifrado()
    {
        // Arrange
        ResolutorClaveRelay resolutor = new(_almacen.Object);

        // Act
        string clave = await resolutor.ResolverAsync("  ra_abc123 ");

        // Assert
        clave.Should().Be("ra_abc123");
        _almacen.Verify(a => a.GuardarAsync(ServicioExterno.RelayWeb, ResolutorClaveRelay.Cuenta, ResolutorClaveRelay.NombreSecreto, "ra_abc123", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Resolver_SinClaveEnConfiguracion_LaLeeDelAlmacen()
    {
        // Arrange
        _almacen.Setup(a => a.ObtenerAsync(ServicioExterno.RelayWeb, ResolutorClaveRelay.Cuenta, ResolutorClaveRelay.NombreSecreto, It.IsAny<CancellationToken>()))
            .ReturnsAsync("ra_guardada");
        ResolutorClaveRelay resolutor = new(_almacen.Object);

        // Act
        string clave = await resolutor.ResolverAsync(string.Empty);

        // Assert
        clave.Should().Be("ra_guardada");
        _almacen.Verify(a => a.GuardarAsync(It.IsAny<ServicioExterno>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resolver_SinClaveEnNingunSitio_DevuelveVacio()
    {
        // Arrange
        ResolutorClaveRelay resolutor = new(_almacen.Object);

        // Act
        string clave = await resolutor.ResolverAsync(null);

        // Assert
        clave.Should().BeEmpty();
    }

    [Fact]
    public async Task Resolver_SinAlmacen_UsaSoloLaConfiguracion()
    {
        // Arrange
        ResolutorClaveRelay resolutor = new(null);

        // Act
        string clave = await resolutor.ResolverAsync("ra_x");

        // Assert
        clave.Should().Be("ra_x");
    }

    [Fact]
    public async Task Guardar_ConClave_LaEscribeEnElAlmacenSinPasarPorConfiguracion()
    {
        // Arrange
        ResolutorClaveRelay resolutor = new(_almacen.Object);

        // Act
        await resolutor.GuardarAsync(" ra_nueva ");

        // Assert
        _almacen.Verify(a => a.GuardarAsync(ServicioExterno.RelayWeb, ResolutorClaveRelay.Cuenta, ResolutorClaveRelay.NombreSecreto, "ra_nueva", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Guardar_ConClaveVacia_LanzaExcepcion()
    {
        // Arrange
        ResolutorClaveRelay resolutor = new(_almacen.Object);

        // Act
        Func<Task> accion = () => resolutor.GuardarAsync("  ");

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }
}
