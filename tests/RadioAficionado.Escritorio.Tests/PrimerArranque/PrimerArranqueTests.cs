using FluentAssertions;
using Moq;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Escritorio.PrimerArranque;
using RadioAficionado.Escritorio.ViewModels;
using RadioAficionado.Infraestructura.Calidad;

namespace RadioAficionado.Escritorio.Tests.PrimerArranque;

/// <summary>Asistente de primer arranque: datos del instalador, marcador, validacion y flujo del ViewModel.</summary>
public sealed class PrimerArranqueTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-pa-" + Guid.NewGuid().ToString("N"));

    public PrimerArranqueTests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    // ---------------------------------------------------------------- DatosInstalacion

    [Fact]
    public void Leer_FicheroDelInstalador_DevuelveTemaIdiomaYCarpeta()
    {
        // Arrange
        File.WriteAllText(Path.Combine(_carpeta, DatosInstalacion.NombreFichero),
            "{\"tema\":\"oscuro\",\"idioma\":\"en\",\"wsjtxCarpetaBin\":\"C:\\\\WSJT\\\\wsjtx\\\\bin\"}");

        // Act
        DatosInstalacion datos = DatosInstalacion.Leer(_carpeta);

        // Assert
        datos.Should().Be(new DatosInstalacion("oscuro", "en", @"C:\WSJT\wsjtx\bin"));
    }

    [Fact]
    public void Leer_SinFichero_DevuelveVacios()
    {
        // Arrange / Act
        DatosInstalacion datos = DatosInstalacion.Leer(_carpeta);

        // Assert
        datos.Should().Be(DatosInstalacion.Vacios);
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("[1,2,3]")]
    [InlineData("{\"tema\":5}")]
    public void Leer_FicheroCorruptoOInesperado_NoLanzaYDevuelveVacios(string contenido)
    {
        // Arrange
        File.WriteAllText(Path.Combine(_carpeta, DatosInstalacion.NombreFichero), contenido);

        // Act
        DatosInstalacion datos = DatosInstalacion.Leer(_carpeta);

        // Assert
        datos.Should().Be(DatosInstalacion.Vacios);
    }

    // ---------------------------------------------------------------- ServicioPrimerArranque

    [Fact]
    public void DebeMostrarse_SinMarcador_EsVerdaderoYTrasMarcarEsFalso()
    {
        // Arrange
        ServicioPrimerArranque servicio = new(Path.Combine(_carpeta, "datos"));
        bool antes = servicio.DebeMostrarse();

        // Act
        servicio.MarcarCompletado();

        // Assert
        antes.Should().BeTrue();
        servicio.DebeMostrarse().Should().BeFalse();
    }

    [Fact]
    public void Reiniciar_TrasMarcar_VuelveAMostrarse()
    {
        // Arrange
        ServicioPrimerArranque servicio = new(_carpeta);
        servicio.MarcarCompletado();

        // Act
        servicio.Reiniciar();

        // Assert
        servicio.DebeMostrarse().Should().BeTrue();
    }

    // ---------------------------------------------------------------- Validador

    [Theory]
    [InlineData("")]
    [InlineData("EA4IPV")]
    [InlineData("ea4ipv")]
    [InlineData("EA4IPV/P")]
    [InlineData("W1AW")]
    [InlineData("9A1A")]
    public void IndicativoValido_FormatosPlausibles_EsVerdadero(string indicativo)
    {
        // Arrange / Act
        bool valido = ValidadorDatosEstacion.IndicativoValido(indicativo);

        // Assert
        valido.Should().BeTrue();
    }

    [Theory]
    [InlineData("HOLA")]
    [InlineData("123")]
    [InlineData("EA 4IPV")]
    [InlineData("EA4IPV;DROP")]
    public void IndicativoValido_FormatosInvalidos_EsFalso(string indicativo)
    {
        // Arrange / Act
        bool valido = ValidadorDatosEstacion.IndicativoValido(indicativo);

        // Assert
        valido.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("IN80")]
    [InlineData("in80do")]
    [InlineData("IN80do12")]
    public void LocalizadorValido_FormatosMaidenhead_EsVerdadero(string localizador)
    {
        // Arrange / Act
        bool valido = ValidadorDatosEstacion.LocalizadorValido(localizador);

        // Assert
        valido.Should().BeTrue();
    }

    [Theory]
    [InlineData("ZZ99")]
    [InlineData("IN8")]
    [InlineData("IN80d")]
    [InlineData("1234")]
    public void LocalizadorValido_FormatosInvalidos_EsFalso(string localizador)
    {
        // Arrange / Act
        bool valido = ValidadorDatosEstacion.LocalizadorValido(localizador);

        // Assert
        valido.Should().BeFalse();
    }

    // ---------------------------------------------------------------- ViewModel

    private (AsistentePrimerArranqueViewModel Vm, Mock<IServicioConfiguracion> Config, ConfiguracionCompleta Guardada, ServicioPrimerArranque Marcador)
        Crear(InstalacionWsjtx? wsjtx = null, DatosInstalacion? datos = null)
    {
        ConfiguracionCompleta completa = new();
        Mock<IServicioConfiguracion> config = new();
        config.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(completa);
        Mock<IServicioTemas> temas = new();
        temas.Setup(t => t.CambiarTemaAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        ServicioPrimerArranque marcador = new(_carpeta);
        AsistentePrimerArranqueViewModel vm = new(config.Object, temas.Object, marcador, _ => Task.FromResult(wsjtx), datos ?? DatosInstalacion.Vacios);
        return (vm, config, completa, marcador);
    }

    [Fact]
    public void Constructor_SinDatosDelInstalador_ElegidoAzulClaroPorDefecto()
    {
        // Arrange / Act
        (AsistentePrimerArranqueViewModel vm, _, _, _) = Crear();

        // Assert
        vm.TemaSeleccionado!.Id.Should().Be(CatalogoTemas.IdPorDefecto);
        vm.Paso.Should().Be(0);
        vm.EsPrimerPaso.Should().BeTrue();
    }

    [Fact]
    public void Constructor_ConTemaDelInstalador_LoPreselecciona()
    {
        // Arrange / Act
        (AsistentePrimerArranqueViewModel vm, _, _, _) = Crear(datos: new DatosInstalacion("oscuro", "es", null));

        // Assert
        vm.TemaSeleccionado!.Id.Should().Be("oscuro");
    }

    [Fact]
    public async Task Siguiente_IndicativoInvalido_NoAvanzaDelPasoDeEstacion()
    {
        // Arrange
        (AsistentePrimerArranqueViewModel vm, _, _, _) = Crear();
        await vm.SiguienteAsync();
        vm.Indicativo = "HOLA";

        // Act
        await vm.SiguienteAsync();

        // Assert
        vm.Paso.Should().Be(1);
        vm.PuedeAvanzar.Should().BeFalse();
    }

    [Fact]
    public async Task Siguiente_EntrandoEnPasoWsjtx_DetectaYMuestraLaCarpeta()
    {
        // Arrange
        InstalacionWsjtx instalacion = new(@"C:\WSJT\wsjtx\bin", @"C:\WSJT\wsjtx\bin\jt9.exe", null, null, "2.7.0");
        (AsistentePrimerArranqueViewModel vm, _, _, _) = Crear(instalacion);
        await vm.SiguienteAsync();

        // Act
        await vm.SiguienteAsync();

        // Assert
        vm.Paso.Should().Be(2);
        vm.WsjtxEncontrado.Should().BeTrue();
        vm.CarpetaWsjtx.Should().Be(@"C:\WSJT\wsjtx\bin");
    }

    [Fact]
    public async Task DetectarWsjtx_SinInstalacion_AvisaPeroNoFalla()
    {
        // Arrange
        (AsistentePrimerArranqueViewModel vm, _, _, _) = Crear(wsjtx: null);

        // Act
        await vm.DetectarWsjtxAsync();

        // Assert
        vm.WsjtxEncontrado.Should().BeFalse();
        vm.CarpetaWsjtx.Should().BeEmpty();
    }

    [Fact]
    public async Task Terminar_GuardaEstacionTemaIdiomaYMarcaComoCompletado()
    {
        // Arrange
        (AsistentePrimerArranqueViewModel vm, Mock<IServicioConfiguracion> config, ConfiguracionCompleta guardada, ServicioPrimerArranque marcador) = Crear();
        vm.Indicativo = "ea4ipv";
        vm.Localizador = "in80do";
        vm.TemaSeleccionado = vm.Temas.First(t => t.Id == "oscuro");

        // Act
        await vm.TerminarAsync();

        // Assert
        guardada.Estacion.IndicativoPropio.Should().Be("EA4IPV");
        guardada.Estacion.Localizador.Should().Be("IN80DO");
        guardada.General.Tema.Should().Be("oscuro");
        config.Verify(c => c.GuardarAsync(guardada, It.IsAny<CancellationToken>()), Times.Once);
        marcador.DebeMostrarse().Should().BeFalse();
        vm.Terminado.Should().BeTrue();
    }

    [Fact]
    public void Omitir_MarcaComoCompletadoSinGuardarConfiguracion()
    {
        // Arrange
        (AsistentePrimerArranqueViewModel vm, Mock<IServicioConfiguracion> config, _, ServicioPrimerArranque marcador) = Crear();

        // Act
        vm.Omitir();

        // Assert
        marcador.DebeMostrarse().Should().BeFalse();
        vm.Terminado.Should().BeTrue();
        config.Verify(c => c.GuardarAsync(It.IsAny<ConfiguracionCompleta>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void AbrirPaginaWsjtx_AbreSoloLaPaginaOficial()
    {
        // Arrange
        (AsistentePrimerArranqueViewModel vm, _, _, _) = Crear();
        string? abierta = null;
        vm.AbridorUrl = url => abierta = url;

        // Act
        vm.AbrirPaginaWsjtx();

        // Assert
        abierta.Should().Be(AsistentePrimerArranqueViewModel.PaginaOficialWsjtx);
    }
}
