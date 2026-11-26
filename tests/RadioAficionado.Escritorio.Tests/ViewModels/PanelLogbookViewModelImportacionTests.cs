using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// La importacion de ADIF del Escritorio debe persistir los contactos (antes solo los agregaba al contexto sin guardar).
/// </summary>
public sealed class PanelLogbookViewModelImportacionTests
{
    private const string Adif =
        "<ADIF_VER:5>3.1.4<EOH>\r\n" +
        "<CALL:4>W1AW<QSO_DATE:8>20250601<TIME_ON:6>120000<BAND:3>20m<FREQ:6>14.074<MODE:3>FT8<RST_SENT:3>-10<RST_RCVD:3>-12<EOR>\r\n";

    private readonly Mock<IRepositorioQso> _repositorio = new();
    private readonly Mock<IUnidadDeTrabajo> _unidad = new();

    private PanelLogbookViewModel Crear(bool conUnidad)
    {
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<FiltroQso?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoPaginado<Qso>(new List<Qso>(), 0));
        return new PanelLogbookViewModel(
            _repositorio.Object,
            new Mock<ILogger<PanelLogbookViewModel>>().Object,
            confirmaciones: null,
            unidadDeTrabajo: conUnidad ? _unidad.Object : null);
    }

    [Fact]
    public async Task ImportarDesdeFlujo_ConContactosNuevos_GuardaCambiosUnaVez()
    {
        // Arrange
        PanelLogbookViewModel vm = Crear(true);
        using MemoryStream flujo = new(Encoding.UTF8.GetBytes(Adif));

        // Act
        int importados = await vm.ImportarDesdeFlujoAsync(flujo, CancellationToken.None);

        // Assert
        importados.Should().Be(1);
        _repositorio.Verify(r => r.AgregarAsync(It.IsAny<Qso>(), It.IsAny<CancellationToken>()), Times.Once);
        _unidad.Verify(u => u.GuardarCambiosAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ImportarDesdeFlujo_SinContactosValidos_NoGuardaCambios()
    {
        // Arrange
        PanelLogbookViewModel vm = Crear(true);
        using MemoryStream flujo = new(Encoding.UTF8.GetBytes("<ADIF_VER:5>3.1.4<EOH>\r\n"));

        // Act
        int importados = await vm.ImportarDesdeFlujoAsync(flujo, CancellationToken.None);

        // Assert
        importados.Should().Be(0);
        _unidad.Verify(u => u.GuardarCambiosAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportarDesdeFlujo_SinUnidadDeTrabajo_ImportaSinFallar()
    {
        // Arrange
        PanelLogbookViewModel vm = Crear(false);
        using MemoryStream flujo = new(Encoding.UTF8.GetBytes(Adif));

        // Act
        int importados = await vm.ImportarDesdeFlujoAsync(flujo, CancellationToken.None);

        // Assert
        importados.Should().Be(1);
    }
}
