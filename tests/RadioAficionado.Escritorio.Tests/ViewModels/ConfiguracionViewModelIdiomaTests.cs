using FluentAssertions;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Tests del selector real de idioma de la configuracion de escritorio (PRP i18n-web, Fase 7).
/// </summary>
[Collection("IdiomaEscritorio")]
public class ConfiguracionViewModelIdiomaTests
{
    private static async Task<(ConfiguracionViewModel ViewModel, Func<ConfiguracionCompleta?> Guardada)> CrearAsync(string idiomaGuardado)
    {
        ConfiguracionCompleta configuracion = new();
        configuracion.General.IdiomaInterfaz = idiomaGuardado;
        ConfiguracionCompleta? guardada = null;
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(configuracion);
        servicio.Setup(s => s.GuardarAsync(It.IsAny<ConfiguracionCompleta>(), It.IsAny<CancellationToken>()))
            .Callback<ConfiguracionCompleta, CancellationToken>((c, _) => guardada = c)
            .Returns(Task.CompletedTask);
        ConfiguracionViewModel viewModel = new(servicio.Object);
        await viewModel.CargarCommand.ExecuteAsync(null);
        return (viewModel, () => guardada);
    }

    [Fact]
    public async Task Cargar_IdiomaGuardadoIngles_LoSeleccionaEnElDesplegable()
    {
        // Act
        (ConfiguracionViewModel viewModel, _) = await CrearAsync("en");

        // Assert
        viewModel.OpcionIdiomaSeleccionada.Should().NotBeNull();
        viewModel.OpcionIdiomaSeleccionada!.Codigo.Should().Be("en");
        viewModel.IdiomaInterfaz.Should().Be("en");
    }

    [Fact]
    public async Task Cargar_IdiomaGuardadoInexistente_UsaEspanol()
    {
        // Act
        (ConfiguracionViewModel viewModel, _) = await CrearAsync("klingon");

        // Assert
        viewModel.OpcionIdiomaSeleccionada!.Codigo.Should().Be("es");
        viewModel.IdiomaInterfaz.Should().Be("es");
    }

    [Fact]
    public async Task Opciones_SonLosIdiomasVisiblesCadaUnoEnSuPropioIdioma()
    {
        // Act
        (ConfiguracionViewModel viewModel, _) = await CrearAsync("es");

        // Assert
        viewModel.OpcionesIdioma.Select(o => o.Nombre).Should().Equal("Español", "English");
    }

    [Fact]
    public async Task Cargar_IdiomaRegistradoSinRevisarGuardado_SeIncluyeEnLasOpciones()
    {
        // Act
        (ConfiguracionViewModel viewModel, _) = await CrearAsync("pt");

        // Assert
        viewModel.OpcionesIdioma.Select(o => o.Codigo).Should().Contain("pt");
        viewModel.OpcionIdiomaSeleccionada!.Codigo.Should().Be("pt");
    }

    [Fact]
    public async Task ElegirIdioma_Y_Guardar_PersisteElCodigoElegido()
    {
        // Arrange
        (ConfiguracionViewModel viewModel, Func<ConfiguracionCompleta?> guardada) = await CrearAsync("es");

        // Act
        viewModel.OpcionIdiomaSeleccionada = viewModel.OpcionesIdioma.First(o => o.Codigo == "en");
        string mensajeAlElegir = viewModel.MensajeEstado;
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        guardada()!.General.IdiomaInterfaz.Should().Be("en");
        mensajeAlElegir.Should().Contain("English");

        // Limpieza: los textos son singletons de proceso.
        viewModel.OpcionIdiomaSeleccionada = viewModel.OpcionesIdioma.First(o => o.Codigo == "es");
    }
}
