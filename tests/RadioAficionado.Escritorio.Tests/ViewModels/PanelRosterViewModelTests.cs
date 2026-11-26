using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>Panel de roster de Escritorio: carga, estados vacio y error, etiquetas con icono y texto, filtros y responder.</summary>
[Collection("TextosConfirmaciones")]
public sealed class PanelRosterViewModelTests : IDisposable
{
    private readonly Mock<IRepositorioQso> _repositorio = new();
    private readonly Mock<IRegistroDecodificadores> _registro = new();
    private readonly Mock<IDecodificadorDigital> _decodificador = new();
    private readonly Mock<IServicioOperacionDigital> _operacion = new();
    private readonly Mock<IServicioConfiguracion> _configuracion = new();
    private readonly ProveedorResolutorEntidades _resolutor = new();
    private readonly IndiceLogbook _indice;
    private readonly RosterEnVivo _roster;
    private readonly ConfiguracionCompleta _completa = new();

    public PanelRosterViewModelTests()
    {
        TextosRoster.Instancia.EstablecerIdioma("es");
        _indice = new IndiceLogbook(_resolutor);
        _roster = new RosterEnVivo(new EvaluadorNecesidades(_indice, _resolutor));
        _repositorio.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso>());
        _registro.Setup(r => r.ObtenerTodos()).Returns(new List<IDecodificadorDigital> { _decodificador.Object });
        _configuracion.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_completa);
        _operacion.Setup(o => o.SeleccionarEstacionAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
    }

    public void Dispose()
    {
        TextosRoster.Instancia.EstablecerIdioma("es");
    }

    private PanelRosterViewModel Crear()
    {
        return new PanelRosterViewModel(
            _roster,
            _indice,
            _registro.Object,
            _repositorio.Object,
            NullLogger<PanelRosterViewModel>.Instance,
            null,
            _configuracion.Object,
            _operacion.Object,
            accion => accion());
    }

    private void Decodificar(string texto, string? indicativo = null, string? grid = null)
    {
        MensajeDecodificado mensaje = new(DateTimeOffset.UtcNow, 1500, -10, 0.2, ModoOperacion.FT8, texto, null, indicativo, null, grid);
        _decodificador.Raise(d => d.MensajeDecodificadoRecibido += null, _decodificador.Object, mensaje);
    }

    [Fact]
    public async Task Cargar_SinDecodificaciones_MuestraElEstadoVacioYLosAvisosDeConfiguracion()
    {
        // Arrange
        using PanelRosterViewModel vm = Crear();

        // Act
        await vm.CargarAsync();

        // Assert
        vm.EstaCargado.Should().BeTrue();
        vm.EstaCargando.Should().BeFalse();
        vm.HayError.Should().BeFalse();
        vm.EstaVacio.Should().BeTrue();
        vm.AvisoSinLocalizador.Should().BeTrue();
        vm.AvisoSoloTrabajado.Should().BeTrue();
    }

    [Fact]
    public async Task Cargar_ConLocalizadorPropio_QuitaElAvisoYCalculaDistancia()
    {
        // Arrange
        _completa.Estacion.Localizador = "IN80";
        using PanelRosterViewModel vm = Crear();
        await vm.CargarAsync();

        // Act
        Decodificar("CQ DL1ABC JO31");

        // Assert
        vm.AvisoSinLocalizador.Should().BeFalse();
        vm.Filas.Should().ContainSingle();
        vm.Filas[0].DistanciaRumbo.Should().Contain("km");
    }

    [Fact]
    public async Task Decodificacion_AparecEnLaListaConEtiquetasConIconoYTexto()
    {
        // Arrange
        using PanelRosterViewModel vm = Crear();
        await vm.CargarAsync();

        // Act
        Decodificar("CQ DX VK2ABC QF56");

        // Assert
        vm.EstaVacio.Should().BeFalse();
        FilaRosterVm fila = vm.Filas.Single();
        fila.Indicativo.Should().Be("VK2ABC");
        fila.EsNecesaria.Should().BeTrue();
        fila.Icono.Should().Be("★");
        fila.Etiquetas.Should().Contain("★ Entidad nueva").And.Contain("CQ DX");
        vm.TotalTexto.Should().Be("Estaciones: 1 de 1");
    }

    [Fact]
    public async Task Filtros_SoloCqYSoloNecesarias_OcultanLasQueNoCumplen()
    {
        // Arrange
        Qso trabajado = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), DateTimeOffset.UtcNow.AddDays(-1), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10", localizadorContacto: new Localizador("JO31"));
        _repositorio.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso> { trabajado });
        using PanelRosterViewModel vm = Crear();
        await vm.CargarAsync();
        Decodificar("CQ VK2ABC QF56");
        Decodificar("EA4TST DL1ABC -10", "DL1ABC");
        Decodificar("EA4TST VK3XYZ R-05", "VK3XYZ");

        // Act
        vm.SoloCq = true;
        int soloCq = vm.Filas.Count;
        vm.SoloCq = false;
        vm.SoloNecesarias = true;
        List<string> necesarias = vm.Filas.Select(f => f.Indicativo).ToList();

        // Assert
        soloCq.Should().Be(1);
        necesarias.Should().Contain("VK2ABC").And.NotContain("DL1ABC");
    }

    [Fact]
    public async Task Filtros_SinCoincidencias_MuestraElEstadoCorrespondiente()
    {
        // Arrange
        using PanelRosterViewModel vm = Crear();
        await vm.CargarAsync();
        Decodificar("EA4TST VK3XYZ R-05", "VK3XYZ");

        // Act
        vm.SoloCq = true;

        // Assert
        vm.Filas.Should().BeEmpty();
        vm.SinCoincidencias.Should().BeTrue();
        vm.EstaVacio.Should().BeFalse();
    }

    [Fact]
    public async Task Cargar_ConErrorEnElRepositorio_MuestraElErrorYPermiteReintentar()
    {
        // Arrange
        _repositorio.SetupSequence(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("base de datos no disponible"))
            .ReturnsAsync(new List<Qso>());
        using PanelRosterViewModel vm = Crear();

        // Act
        await vm.CargarAsync();
        bool huboError = vm.HayError;
        string textoError = vm.TextoError;
        await vm.CargarAsync();

        // Assert
        huboError.Should().BeTrue();
        textoError.Should().Contain("base de datos no disponible");
        vm.HayError.Should().BeFalse();
        vm.EstaCargado.Should().BeTrue();
    }

    [Fact]
    public async Task Limpiar_VaciaElRoster()
    {
        // Arrange
        using PanelRosterViewModel vm = Crear();
        await vm.CargarAsync();
        Decodificar("CQ VK2ABC QF56");

        // Act
        vm.Limpiar();

        // Assert
        vm.Filas.Should().BeEmpty();
        vm.EstaVacio.Should().BeTrue();
    }

    [Fact]
    public async Task Responder_PreparaLaRespuestaYAvisaConUnMensaje()
    {
        // Arrange
        using PanelRosterViewModel vm = Crear();
        await vm.CargarAsync();
        Decodificar("CQ VK2ABC QF56");

        // Act
        await vm.ResponderAsync(vm.Filas.Single());

        // Assert
        _operacion.Verify(o => o.SeleccionarEstacionAsync("VK2ABC", "QF56", -10, It.IsAny<CancellationToken>()), Times.Once);
        vm.MensajeEstado.Should().Be("Respuesta preparada para VK2ABC.");
    }

    [Fact]
    public async Task Responder_ConFilaNula_NoHaceNada()
    {
        // Arrange
        using PanelRosterViewModel vm = Crear();

        // Act
        await vm.ResponderAsync(null);

        // Assert
        _operacion.Verify(o => o.SeleccionarEstacionAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Idioma_EnIngles_CambiaLosTextosDeLasEtiquetas()
    {
        // Arrange
        _completa.General.IdiomaInterfaz = "en";
        using PanelRosterViewModel vm = Crear();
        await vm.CargarAsync();

        // Act
        Decodificar("CQ VK2ABC QF56");

        // Assert
        vm.Filas.Single().Etiquetas.Should().Contain("New entity");
        vm.TotalTexto.Should().StartWith("Stations:");
    }

    [Fact]
    public async Task Etiquetas_SinDatosDeConfirmacion_NuncaMuestranYaConfirmado()
    {
        // Arrange
        Qso trabajado = Qso.Crear(new Indicativo("EA4TST"), new Indicativo("DL1ABC"), DateTimeOffset.UtcNow.AddDays(-1), Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10");
        trabajado.MarcarComoSincronizado();
        _repositorio.Setup(r => r.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso> { trabajado });
        using PanelRosterViewModel vm = Crear();
        await vm.CargarAsync();

        // Act
        Decodificar("CQ DL1ABC JO31");

        // Assert
        vm.Filas.Single().Etiquetas.Should().NotContain("Ya confirmado");
    }

    [Fact]
    public void TextosRoster_TablasConLasMismasClavesYTodoElAxamlTieneSuTexto()
    {
        // Arrange
        string axaml = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Escritorio", "Vistas", "PanelRoster.axaml"));
        HashSet<string> usadas = Regex.Matches(axaml, @"Textos\[([A-Za-z0-9_]+)\]").Select(m => m.Groups[1].Value).ToHashSet();

        // Assert
        TextosRoster.ClavesEn.Should().BeEquivalentTo(TextosRoster.ClavesEs);
        usadas.Should().NotBeEmpty();
        usadas.Where(k => !TextosRoster.ClavesEs.Contains(k)).Should().BeEmpty();
    }

    [Fact]
    public void TextosRoster_LasClavesCoincidenConLasDelServicioWeb()
    {
        // Arrange
        string resx = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", "RecursoCompartido.es.resx"));
        HashSet<string> web = Regex.Matches(resx, "<data name=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToHashSet();

        // Assert
        TextosRoster.ClavesEs.Where(k => !web.Contains(k)).Should().BeEmpty();
    }

    [Fact]
    public void Axaml_NoUsaColoresFijos()
    {
        // Arrange
        string axaml = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Escritorio", "Vistas", "PanelRoster.axaml"));

        // Assert
        Regex.IsMatch(axaml, @"(?<![&\w#])#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6}|[0-9a-fA-F]{3,4})(?![0-9a-zA-Z_-])").Should().BeFalse();
        axaml.Should().Contain("DynamicResource Tema");
    }

    private static string Raiz()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
            {
                return directorio.FullName;
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }
}
