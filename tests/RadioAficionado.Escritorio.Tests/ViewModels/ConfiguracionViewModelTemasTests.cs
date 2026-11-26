using FluentAssertions;
using Moq;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Tests de la pestana de apariencia de <see cref="ConfiguracionViewModel"/>: cambio de tema en caliente
/// y conservacion de los ajustes de apariencia al guardar.
/// </summary>
public class ConfiguracionViewModelTemasTests
{
    private static ConfiguracionCompleta ConfiguracionConApariencia()
    {
        ConfiguracionCompleta configuracion = new();
        configuracion.General.Tema = CatalogoTemas.IdOscuro;
        configuracion.General.TemaElegidoPorUsuario = true;
        configuracion.General.TamanoTexto = 150;
        configuracion.General.Densidad = "compacta";
        configuracion.General.ReducirMovimiento = "reducir";
        configuracion.General.OnboardingCompletado = true;
        return configuracion;
    }

    [Fact]
    public async Task Guardar_ConfiguracionConApariencia_ConservaLosAjustesQueLaVentanaNoEdita()
    {
        // Arrange
        ConfiguracionCompleta? guardada = null;
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(ConfiguracionConApariencia());
        servicio.Setup(s => s.GuardarAsync(It.IsAny<ConfiguracionCompleta>(), It.IsAny<CancellationToken>()))
            .Callback<ConfiguracionCompleta, CancellationToken>((c, _) => guardada = c)
            .Returns(Task.CompletedTask);
        ConfiguracionViewModel viewModel = new(servicio.Object);
        await viewModel.CargarCommand.ExecuteAsync(null);

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        guardada.Should().NotBeNull();
        guardada!.General.TamanoTexto.Should().Be(150);
        guardada.General.Densidad.Should().Be("compacta");
        guardada.General.ReducirMovimiento.Should().Be("reducir");
        guardada.General.OnboardingCompletado.Should().BeTrue();
    }

    [Fact]
    public async Task Guardar_TemaCargado_ConservaElTemaYLaEleccion()
    {
        // Arrange
        ConfiguracionCompleta? guardada = null;
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(ConfiguracionConApariencia());
        servicio.Setup(s => s.GuardarAsync(It.IsAny<ConfiguracionCompleta>(), It.IsAny<CancellationToken>()))
            .Callback<ConfiguracionCompleta, CancellationToken>((c, _) => guardada = c)
            .Returns(Task.CompletedTask);
        ConfiguracionViewModel viewModel = new(servicio.Object);
        await viewModel.CargarCommand.ExecuteAsync(null);

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        (guardada!.General.Tema, guardada.General.TemaElegidoPorUsuario).Should().Be((CatalogoTemas.IdOscuro, true));
    }

    [Fact]
    public async Task Cargar_ConTemaGuardado_NoDisparaElCambioDeTema()
    {
        // Arrange
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(ConfiguracionConApariencia());
        Mock<IServicioTemas> temas = new();
        ConfiguracionViewModel viewModel = new(servicio.Object, temas.Object);

        // Act
        await viewModel.CargarCommand.ExecuteAsync(null);

        // Assert
        temas.Verify(t => t.CambiarTemaAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Cargar_ConTemaGuardado_SeleccionaLaOpcionCorrespondiente()
    {
        // Arrange
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(ConfiguracionConApariencia());
        ConfiguracionViewModel viewModel = new(servicio.Object);

        // Act
        await viewModel.CargarCommand.ExecuteAsync(null);

        // Assert
        viewModel.OpcionTemaSeleccionada!.Id.Should().Be(CatalogoTemas.IdOscuro);
    }

    [Fact]
    public async Task ElegirOpcion_ConServicioDeTemas_AplicaElTemaEnCaliente()
    {
        // Arrange
        TaskCompletionSource<string> aplicado = new();
        Mock<IServicioTemas> temas = new();
        temas.Setup(t => t.CambiarTemaAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, CancellationToken>((id, _) => aplicado.TrySetResult(id))
            .Returns(Task.CompletedTask);
        ConfiguracionViewModel viewModel = new(new Mock<IServicioConfiguracion>().Object, temas.Object);

        // Act
        viewModel.OpcionTemaSeleccionada = viewModel.OpcionesTema.Single(o => o.Id == CatalogoTemas.IdContrasteClaro);

        // Assert
        string id = await aplicado.Task.WaitAsync(TimeSpan.FromSeconds(5));
        id.Should().Be(CatalogoTemas.IdContrasteClaro);
    }

    [Fact]
    public void ElegirOpcion_ActualizaElTextoDeAyuda()
    {
        // Arrange
        ConfiguracionViewModel viewModel = new(new Mock<IServicioConfiguracion>().Object);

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
        temas.Setup(t => t.CambiarTemaAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("disco lleno"));
        ConfiguracionViewModel viewModel = new(new Mock<IServicioConfiguracion>().Object, temas.Object);

        // Act
        viewModel.OpcionTemaSeleccionada = viewModel.OpcionesTema.Single(o => o.Id == CatalogoTemas.IdOscuro);
        await Task.Delay(200);

        // Assert
        viewModel.MensajeEstado.Should().Contain("No se pudo");
    }

    [Fact]
    public void OpcionesTema_Ventana_IncluyeAutomaticoYTodoElCatalogo()
    {
        // Arrange
        ConfiguracionViewModel viewModel = new(new Mock<IServicioConfiguracion>().Object);

        // Assert
        viewModel.OpcionesTema.Should().HaveCount(CatalogoTemas.Todos.Count + 1);
    }
}
