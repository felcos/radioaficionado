using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Propagacion;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Tests.ViewModels;

/// <summary>
/// Tests del selector de tema de la app movil y de los colores de tema de sus ViewModels.
/// </summary>
public class TemasMobileViewModelTests
{
    private static VentanaPrincipalMobileViewModel Crear(IServicioTemas? temas)
    {
        PanelLogbookMobileViewModel logbook = new(
            new Mock<IRepositorioQso>().Object, new Mock<IServicioConfiguracion>().Object, new Mock<ILogger<PanelLogbookMobileViewModel>>().Object);
        PanelMapaMobileViewModel mapa = new(
            new Mock<IRepositorioQso>().Object, new Mock<ILogger<PanelMapaMobileViewModel>>().Object);
        PanelPropagacionMobileViewModel propagacion = new(
            new Mock<IServicioPropagacion>().Object, new Mock<ILogger<PanelPropagacionMobileViewModel>>().Object);
        return new VentanaPrincipalMobileViewModel(
            new Mock<ILogger<VentanaPrincipalMobileViewModel>>().Object, logbook, mapa, propagacion, temas);
    }

    private static string Invocar(string metodo, object argumento)
    {
        MethodInfo? informacion = typeof(PanelPropagacionMobileViewModel).GetMethod(metodo, BindingFlags.NonPublic | BindingFlags.Static);
        informacion.Should().NotBeNull($"debe existir el metodo {metodo}");
        return (string)informacion!.Invoke(null, new[] { argumento })!;
    }

    [Fact]
    public void Constructor_ConServicioDeTemas_SeleccionaLaPreferenciaActual()
    {
        // Arrange
        Mock<IServicioTemas> temas = new();
        temas.Setup(t => t.Preferencia).Returns(CatalogoTemas.IdOscuro);

        // Act
        VentanaPrincipalMobileViewModel viewModel = Crear(temas.Object);

        // Assert
        viewModel.OpcionTemaSeleccionada!.Id.Should().Be(CatalogoTemas.IdOscuro);
    }

    [Fact]
    public void Constructor_ConServicioDeTemas_NoReaplicaElTemaAlSincronizar()
    {
        // Arrange
        Mock<IServicioTemas> temas = new();
        temas.Setup(t => t.Preferencia).Returns(CatalogoTemas.IdOscuro);

        // Act
        _ = Crear(temas.Object);

        // Assert
        temas.Verify(t => t.CambiarTemaAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ElegirOpcion_ConServicioDeTemas_AplicaElTemaEnCaliente()
    {
        // Arrange
        TaskCompletionSource<string> aplicado = new();
        Mock<IServicioTemas> temas = new();
        temas.Setup(t => t.Preferencia).Returns(CatalogoTemas.IdPorDefecto);
        temas.Setup(t => t.CambiarTemaAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, CancellationToken>((id, _) => aplicado.TrySetResult(id))
            .Returns(Task.CompletedTask);
        VentanaPrincipalMobileViewModel viewModel = Crear(temas.Object);

        // Act
        viewModel.OpcionTemaSeleccionada = viewModel.OpcionesTema.Single(o => o.Id == CatalogoTemas.IdContrasteOscuro);

        // Assert
        string id = await aplicado.Task.WaitAsync(TimeSpan.FromSeconds(5));
        id.Should().Be(CatalogoTemas.IdContrasteOscuro);
    }

    [Fact]
    public void ElegirOpcion_SinServicioDeTemas_NoLanza()
    {
        // Arrange
        VentanaPrincipalMobileViewModel viewModel = Crear(null);

        // Act
        Action accion = () => viewModel.OpcionTemaSeleccionada = viewModel.OpcionesTema[1];

        // Assert
        accion.Should().NotThrow();
    }

    [Fact]
    public void ElegirOpcion_ActualizaElTextoDeAyuda()
    {
        // Arrange
        VentanaPrincipalMobileViewModel viewModel = Crear(null);

        // Act
        viewModel.OpcionTemaSeleccionada = viewModel.OpcionesTema.Single(o => o.Id == CatalogoTemas.IdAutomatico);

        // Assert
        viewModel.AyudaTema.Should().Contain("sistema");
    }

    [Fact]
    public async Task ElegirOpcion_FalloAlGuardar_MuestraMensajeSinLanzar()
    {
        // Arrange
        Mock<IServicioTemas> temas = new();
        temas.Setup(t => t.Preferencia).Returns(CatalogoTemas.IdPorDefecto);
        temas.Setup(t => t.CambiarTemaAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("disco"));
        VentanaPrincipalMobileViewModel viewModel = Crear(temas.Object);

        // Act
        viewModel.OpcionTemaSeleccionada = viewModel.OpcionesTema.Single(o => o.Id == CatalogoTemas.IdOscuro);
        await Task.Delay(200);

        // Assert
        viewModel.MensajeTema.Should().Contain("No se pudo");
    }

    [Theory]
    [InlineData(NivelPropagacion.Nulo)]
    [InlineData(NivelPropagacion.Pobre)]
    [InlineData(NivelPropagacion.Regular)]
    [InlineData(NivelPropagacion.Bueno)]
    [InlineData(NivelPropagacion.Excelente)]
    public void ObtenerColorNivel_CadaNivel_ResuelveARecursoDeTema(NivelPropagacion nivel)
    {
        // Act
        string color = Invocar("ObtenerColorNivel", nivel);

        // Assert
        ExportadorTemaAvalonia.ClaveRecurso(color).Should().NotBeNull($"'{color}' debe ser un nombre de color de tema");
    }

    [Theory]
    [InlineData(40)]
    [InlineData(90)]
    [InlineData(150)]
    public void CalcularColorSfi_CualquierValor_ResuelveARecursoDeTema(int sfi)
    {
        // Act
        string color = Invocar("CalcularColorSfi", sfi);

        // Assert
        ExportadorTemaAvalonia.ClaveRecurso(color).Should().NotBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(9)]
    public void CalcularColorKp_CualquierValor_ResuelveARecursoDeTema(int kp)
    {
        // Act
        string color = Invocar("CalcularColorKp", kp);

        // Assert
        ExportadorTemaAvalonia.ClaveRecurso(color).Should().NotBeNull();
    }
}
