using FluentAssertions;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Tests del ajuste de tamano de texto de la pestana de apariencia: carga, redondeo a pasos de 10, texto de ayuda y guardado.
/// </summary>
public class ConfiguracionViewModelTamanoTextoTests
{
    private static (ConfiguracionViewModel ViewModel, Func<ConfiguracionCompleta?> Guardada) Crear(int tamanoTexto)
    {
        ConfiguracionCompleta configuracion = new();
        configuracion.General.TamanoTexto = tamanoTexto;
        ConfiguracionCompleta? guardada = null;
        Mock<IServicioConfiguracion> servicio = new();
        servicio.Setup(s => s.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(configuracion);
        servicio.Setup(s => s.GuardarAsync(It.IsAny<ConfiguracionCompleta>(), It.IsAny<CancellationToken>()))
            .Callback<ConfiguracionCompleta, CancellationToken>((c, _) => guardada = c)
            .Returns(Task.CompletedTask);
        return (new ConfiguracionViewModel(servicio.Object), () => guardada);
    }

    [Fact]
    public async Task Cargar_ConTamanoDeTextoGuardado_LoMuestraEnElDeslizador()
    {
        // Arrange
        (ConfiguracionViewModel viewModel, _) = Crear(170);

        // Act
        await viewModel.CargarCommand.ExecuteAsync(null);

        // Assert
        viewModel.TamanoTextoPorcentaje.Should().Be(170);
    }

    [Theory]
    [InlineData(104, 100)]
    [InlineData(135, 140)]
    [InlineData(260, 200)]
    [InlineData(40, 100)]
    public async Task Guardar_DeslizadorMovido_GuardaElTamanoRedondeadoYAcotado(double valor, int esperado)
    {
        // Arrange
        (ConfiguracionViewModel viewModel, Func<ConfiguracionCompleta?> guardada) = Crear(100);
        await viewModel.CargarCommand.ExecuteAsync(null);
        viewModel.TamanoTextoPorcentaje = valor;

        // Act
        await viewModel.GuardarCommand.ExecuteAsync(null);

        // Assert
        guardada()!.General.TamanoTexto.Should().Be(esperado);
    }

    [Fact]
    public void AyudaTamanoTexto_ValorElegido_IndicaElPorcentaje()
    {
        // Arrange
        (ConfiguracionViewModel viewModel, _) = Crear(100);

        // Act
        viewModel.TamanoTextoPorcentaje = 150;

        // Assert
        viewModel.AyudaTamanoTexto.Should().Contain("150 %");
    }
}
