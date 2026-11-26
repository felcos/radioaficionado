using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Tests de la columna de estado de confirmación y de los filtros del logbook de Escritorio.
/// </summary>
[Collection("TextosConfirmaciones")]
public sealed class PanelLogbookViewModelConfirmacionesTests : IDisposable
{
    private readonly Mock<IRepositorioQso> _repositorio = new();
    private readonly Mock<IServicioPanelConfirmaciones> _panel = new();

    public PanelLogbookViewModelConfirmacionesTests()
    {
        TextosConfirmaciones.Instancia.EstablecerIdioma("es");
        _repositorio.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso>());
    }

    public void Dispose()
    {
        TextosConfirmaciones.Instancia.EstablecerIdioma("es");
    }

    private PanelLogbookViewModel Crear(bool conPanel = true)
    {
        return new PanelLogbookViewModel(
            _repositorio.Object,
            new Mock<ILogger<PanelLogbookViewModel>>().Object,
            conPanel ? _panel.Object : null);
    }

    private static Qso CrearQso(string contacto = "W1AW")
    {
        return Qso.Crear(new Indicativo("EA4ABC"), new Indicativo(contacto), new DateTimeOffset(2025, 6, 1, 12, 0, 0, TimeSpan.Zero), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "59");
    }

    private static EstadoContactoServicio Estado(ServicioExterno servicio, EstadoConfirmacion estado)
    {
        return new EstadoContactoServicio(servicio, estado, null, null, null);
    }

    [Fact]
    public async Task CargarPagina_ConEstados_MuestraCadaServicioConIconoYTexto()
    {
        // Arrange
        Qso qso = CrearQso();
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new[] { qso }, 1));
        _panel.Setup(p => p.ObtenerEstadosAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, IReadOnlyList<EstadoContactoServicio>>
            {
                [qso.Id] = new[]
                {
                    Estado(ServicioExterno.LoTW, EstadoConfirmacion.Confirmado),
                    Estado(ServicioExterno.EQsl, EstadoConfirmacion.Enviado),
                    Estado(ServicioExterno.ClubLog, EstadoConfirmacion.Rechazado)
                }
            });
        PanelLogbookViewModel vm = Crear();

        // Act
        await vm.CargarPaginaCommand.ExecuteAsync(null);

        // Assert
        vm.Qsos.Single().EstadosConfirmacion.Should().Be("LoTW: ✓ Confirmado | eQSL: ➤ Enviado | Club Log: ✖ Rechazado");
        vm.Qsos.Single().Confirmado.Should().Be("✓ Confirmado");
    }

    [Fact]
    public async Task CargarPagina_SoloEnviadoOConfirmadoEnClubLog_NoMarcaComoConfirmado()
    {
        // Arrange
        Qso qso = CrearQso();
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new[] { qso }, 1));
        _panel.Setup(p => p.ObtenerEstadosAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, IReadOnlyList<EstadoContactoServicio>>
            {
                [qso.Id] = new[] { Estado(ServicioExterno.LoTW, EstadoConfirmacion.Enviado), Estado(ServicioExterno.ClubLog, EstadoConfirmacion.Confirmado) }
            });
        PanelLogbookViewModel vm = Crear();

        // Act
        await vm.CargarPaginaCommand.ExecuteAsync(null);

        // Assert
        vm.Qsos.Single().Confirmado.Should().BeEmpty();
    }

    [Fact]
    public async Task CargarPagina_ConContactoSincronizadoSinConfirmacion_NoLoMarcaComoConfirmado()
    {
        // Arrange
        Qso qso = CrearQso();
        qso.MarcarComoSincronizado();
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new[] { qso }, 1));
        _panel.Setup(p => p.ObtenerEstadosAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, IReadOnlyList<EstadoContactoServicio>>());
        PanelLogbookViewModel vm = Crear();

        // Act
        await vm.CargarPaginaCommand.ExecuteAsync(null);

        // Assert
        vm.Qsos.Single().Confirmado.Should().BeEmpty();
        vm.Qsos.Single().EstadosConfirmacion.Should().BeEmpty();
    }

    [Fact]
    public async Task CargarPagina_ConIdiomaIngles_MuestraLosEstadosEnIngles()
    {
        // Arrange
        TextosConfirmaciones.Instancia.EstablecerIdioma("en");
        Qso qso = CrearQso();
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new[] { qso }, 1));
        _panel.Setup(p => p.ObtenerEstadosAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, IReadOnlyList<EstadoContactoServicio>> { [qso.Id] = new[] { Estado(ServicioExterno.QslPapel, EstadoConfirmacion.SinEnviar) } });
        PanelLogbookViewModel vm = Crear();

        // Act
        await vm.CargarPaginaCommand.ExecuteAsync(null);

        // Assert
        vm.Qsos.Single().EstadosConfirmacion.Should().Be("Paper QSL: ○ Not sent");
    }

    [Fact]
    public async Task CargarPagina_SiFallaLaConsultaDeEstados_ElLogbookSigueVisibleSinEstados()
    {
        // Arrange
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new[] { CrearQso() }, 1));
        _panel.Setup(p => p.ObtenerEstadosAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("bd"));
        PanelLogbookViewModel vm = Crear();

        // Act
        await vm.CargarPaginaCommand.ExecuteAsync(null);

        // Assert
        vm.Qsos.Should().HaveCount(1);
        vm.Qsos[0].EstadosConfirmacion.Should().BeEmpty();
    }

    [Fact]
    public async Task AplicarFiltros_ConServicioYEstado_UsaLaFachadaYMuestraSusEstados()
    {
        // Arrange
        Qso qso = CrearQso();
        FiltroConfirmacionesContactos? recibido = null;
        _panel.Setup(p => p.ListarContactosAsync(It.IsAny<FiltroConfirmacionesContactos>(), 1, 50, It.IsAny<CancellationToken>()))
            .Callback((FiltroConfirmacionesContactos f, int _, int _, CancellationToken _) => recibido = f)
            .ReturnsAsync(new PaginaContactosConfirmaciones(
                new[] { new ContactoConConfirmaciones(qso, new[] { Estado(ServicioExterno.LoTW, EstadoConfirmacion.Confirmado) }, true) },
                1));
        PanelLogbookViewModel vm = Crear();
        vm.FiltroServicioConfirmacion = "LoTW";
        vm.FiltroEstadoConfirmacion = "Confirmado";

        // Act
        await vm.AplicarFiltrosCommand.ExecuteAsync(null);

        // Assert
        recibido!.Servicio.Should().Be(ServicioExterno.LoTW);
        recibido.Estado.Should().Be(EstadoConfirmacion.Confirmado);
        vm.Qsos.Single().EstadosConfirmacion.Should().Contain("LoTW: ✓ Confirmado");
        vm.TotalQsos.Should().Be(1);
        _repositorio.Verify(r => r.ObtenerPaginadoAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<FiltroQso?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AplicarFiltros_ConFechasDeUltimoEnvio_LasPasaALaFachada()
    {
        // Arrange
        FiltroConfirmacionesContactos? recibido = null;
        _panel.Setup(p => p.ListarContactosAsync(It.IsAny<FiltroConfirmacionesContactos>(), 1, 50, It.IsAny<CancellationToken>()))
            .Callback((FiltroConfirmacionesContactos f, int _, int _, CancellationToken _) => recibido = f)
            .ReturnsAsync(new PaginaContactosConfirmaciones(Array.Empty<ContactoConConfirmaciones>(), 0));
        PanelLogbookViewModel vm = Crear();
        vm.FiltroServicioConfirmacion = "EQsl";
        vm.FiltroEnvioDesde = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero);
        vm.FiltroEnvioHasta = new DateTimeOffset(2025, 6, 30, 0, 0, 0, TimeSpan.Zero);

        // Act
        await vm.AplicarFiltrosCommand.ExecuteAsync(null);

        // Assert
        recibido!.UltimoEnvioDesde.Should().Be(vm.FiltroEnvioDesde);
        recibido.UltimoEnvioHasta.Should().Be(vm.FiltroEnvioHasta);
    }

    [Fact]
    public async Task AplicarFiltros_ConEstadoInvalido_NoAplicaFiltroDeConfirmacion()
    {
        // Arrange
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new List<Qso>(), 0));
        _panel.Setup(p => p.ObtenerEstadosAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, IReadOnlyList<EstadoContactoServicio>>());
        PanelLogbookViewModel vm = Crear();
        vm.FiltroEstadoConfirmacion = "Inventado";

        // Act
        await vm.AplicarFiltrosCommand.ExecuteAsync(null);

        // Assert
        _panel.Verify(p => p.ListarContactosAsync(It.IsAny<FiltroConfirmacionesContactos>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LimpiarFiltros_VaciaTambienLosFiltrosDeConfirmacion()
    {
        // Arrange
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new List<Qso>(), 0));
        _panel.Setup(p => p.ListarContactosAsync(It.IsAny<FiltroConfirmacionesContactos>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaginaContactosConfirmaciones(Array.Empty<ContactoConConfirmaciones>(), 0));
        _panel.Setup(p => p.ObtenerEstadosAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, IReadOnlyList<EstadoContactoServicio>>());
        PanelLogbookViewModel vm = Crear();
        vm.FiltroServicioConfirmacion = "LoTW";
        vm.FiltroEstadoConfirmacion = "Enviado";
        vm.FiltroEnvioDesde = DateTimeOffset.UtcNow;

        // Act
        await vm.LimpiarFiltrosCommand.ExecuteAsync(null);

        // Assert
        vm.FiltroServicioConfirmacion.Should().BeEmpty();
        vm.FiltroEstadoConfirmacion.Should().BeEmpty();
        vm.FiltroEnvioDesde.Should().BeNull();
    }

    [Fact]
    public void HayConfirmaciones_SoloConElServicioDisponible()
    {
        // Assert
        Crear(conPanel: true).HayConfirmaciones.Should().BeTrue();
        Crear(conPanel: false).HayConfirmaciones.Should().BeFalse();
    }

    [Fact]
    public async Task SinResultados_ConLogbookVacio_EsVerdaderoYConContactosFalso()
    {
        // Arrange
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new List<Qso>(), 0));
        PanelLogbookViewModel vacio = Crear(conPanel: false);
        PanelLogbookViewModel conDatos = Crear(conPanel: false);

        // Act
        await vacio.CargarPaginaCommand.ExecuteAsync(null);
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new[] { CrearQso() }, 1));
        await conDatos.CargarPaginaCommand.ExecuteAsync(null);

        // Assert
        vacio.SinResultados.Should().BeTrue();
        conDatos.SinResultados.Should().BeFalse();
    }

    [Fact]
    public void Opciones_DeFiltroEstanLocalizadasYConElValorTecnico()
    {
        // Arrange
        PanelLogbookViewModel vm = Crear();

        // Assert
        vm.OpcionesServicioConfirmacion.Select(o => o.Valor).Should().Equal(string.Empty, "LoTW", "EQsl", "ClubLog", "QslPapel");
        vm.OpcionesEstadoConfirmacion.Select(o => o.Valor).Should().Equal(string.Empty, "SinEnviar", "Enviado", "Confirmado", "Rechazado");
        vm.OpcionesEstadoConfirmacion.Single(o => o.Valor == "Enviado").Texto.Should().Be("Enviado");
    }

    [Fact]
    public async Task CargarPagina_SinServicioDeConfirmaciones_FuncionaComoAntesSinColumnasDeEstado()
    {
        // Arrange
        _repositorio.Setup(r => r.ObtenerPaginadoAsync(1, 50, null, It.IsAny<CancellationToken>())).ReturnsAsync(new ResultadoPaginado<Qso>(new[] { CrearQso() }, 1));
        PanelLogbookViewModel vm = Crear(conPanel: false);

        // Act
        await vm.CargarPaginaCommand.ExecuteAsync(null);

        // Assert
        vm.Qsos.Should().HaveCount(1);
        vm.Qsos[0].EstadosConfirmacion.Should().BeEmpty();
    }
}
