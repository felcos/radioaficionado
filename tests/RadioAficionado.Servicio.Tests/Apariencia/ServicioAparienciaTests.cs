using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Servicio.Apariencia;

namespace RadioAficionado.Servicio.Tests.Apariencia;

/// <summary>
/// Tests de la apariencia avanzada de la app de casa: programacion del tema y temas propios (persistencia en carpeta temporal).
/// Comparten coleccion con el resto de pruebas que tocan el registro estatico de temas propios.
/// </summary>
[Collection("RegistroTemasPropios")]
public sealed class ServicioAparienciaTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-apariencia-" + Guid.NewGuid().ToString("N"));

    public ServicioAparienciaTests()
    {
        RegistroTemasPropios.Vaciar();
    }

    public void Dispose()
    {
        RegistroTemasPropios.Vaciar();
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private ServicioApariencia Crear() => new(_carpeta, NullLogger<ServicioApariencia>.Instance);

    private static string FicheroDeTema(string nombre) => ArchivoTemaPropio.Exportar(CatalogoTemas.TemaPorDefecto, nombre);

    [Fact]
    public void ObtenerProgramacion_SinFichero_EstaDesactivada()
    {
        // Act
        ProgramacionTema programacion = Crear().ObtenerProgramacion();

        // Assert
        programacion.Activa.Should().BeFalse();
    }

    [Fact]
    public async Task GuardarProgramacionAsync_Valida_SePersisteYSobreviveAUnaReapertura()
    {
        // Arrange
        ProgramacionTema nueva = new(ProgramacionTema.ModoHora, "azul-claro", "sala-nocturna", "21:30", "06:30");

        // Act
        IReadOnlyList<string> errores = await Crear().GuardarProgramacionAsync(nueva);
        ProgramacionTema releida = Crear().ObtenerProgramacion();

        // Assert
        errores.Should().BeEmpty();
        releida.Should().Be(nueva);
    }

    [Fact]
    public async Task GuardarProgramacionAsync_Invalida_NoEscribeNada()
    {
        // Arrange
        ProgramacionTema invalida = new("hora", "no-existe", "oscuro", "99:99", "07:00");

        // Act
        IReadOnlyList<string> errores = await Crear().GuardarProgramacionAsync(invalida);

        // Assert
        errores.Should().NotBeEmpty();
        File.Exists(Path.Combine(_carpeta, ServicioApariencia.NombreFichero)).Should().BeFalse();
    }

    [Fact]
    public void ObtenerProgramacion_FicheroCorrupto_DaProgramacionDesactivada()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        File.WriteAllText(Path.Combine(_carpeta, ServicioApariencia.NombreFichero), "{ esto no es json");

        // Act
        ProgramacionTema programacion = Crear().ObtenerProgramacion();

        // Assert
        programacion.Activa.Should().BeFalse();
    }

    [Fact]
    public async Task AtributoRaiz_ConProgramacionActiva_ApuntaALaConsultaDelTemaAhora()
    {
        // Arrange
        ServicioApariencia servicio = Crear();
        servicio.AtributoRaiz().Should().BeEmpty();

        // Act
        await servicio.GuardarProgramacionAsync(new ProgramacionTema(ProgramacionTema.ModoHora));

        // Assert
        servicio.AtributoRaiz().Should().Contain("data-tema-programado=\"/api/apariencia/programacion/ahora\"");
    }

    [Fact]
    public async Task TemaProgramado_ModoSolConLocalizador_UsaLaPosicionDeLaEstacion()
    {
        // Arrange: IN80 (norte de Portugal/Espana), junio: a las 12:00 UTC es de dia; a las 23:00 UTC es de noche
        ServicioApariencia servicio = Crear();
        await servicio.GuardarProgramacionAsync(new ProgramacionTema(ProgramacionTema.ModoSol, "azul-claro", "oscuro"));
        ConfiguracionEstacion estacion = new() { Localizador = "IN80" };

        // Act
        string? dia = servicio.TemaProgramado(estacion, new DateTimeOffset(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));
        string? noche = servicio.TemaProgramado(estacion, new DateTimeOffset(2026, 6, 21, 23, 30, 0, TimeSpan.Zero));

        // Assert
        dia.Should().Be("azul-claro");
        noche.Should().Be("oscuro");
    }

    [Fact]
    public void TemaProgramado_SinProgramacion_DevuelveNull()
    {
        // Act
        string? tema = Crear().TemaProgramado(new ConfiguracionEstacion(), DateTimeOffset.UtcNow);

        // Assert
        tema.Should().BeNull();
    }

    [Fact]
    public async Task ImportarAsync_FicheroValido_RegistraElTemaYLoGuardaEnDisco()
    {
        // Act
        ResultadoImportacionTema resultado = await Crear().ImportarAsync(FicheroDeTema("Azul club"));

        // Assert
        resultado.Correcta.Should().BeTrue();
        CatalogoTemas.EsPreferenciaValida("propio-azul-club").Should().BeTrue();
        File.Exists(Path.Combine(_carpeta, ServicioApariencia.CarpetaTemasPropios, "propio-azul-club.json")).Should().BeTrue();
    }

    [Fact]
    public async Task ImportarAsync_FicheroInvalido_NoRegistraNiEscribeNada()
    {
        // Arrange
        string alterado = FicheroDeTema("Azul club").Replace("#13203a", "#13203b", StringComparison.Ordinal);

        // Act
        ResultadoImportacionTema resultado = await Crear().ImportarAsync(alterado);

        // Assert
        resultado.Correcta.Should().BeFalse();
        RegistroTemasPropios.Todos.Should().BeEmpty();
        Directory.Exists(Path.Combine(_carpeta, ServicioApariencia.CarpetaTemasPropios)).Should().BeFalse();
    }

    [Fact]
    public async Task Constructor_ConTemasEnDisco_LosRecargaEnElRegistro()
    {
        // Arrange
        await Crear().ImportarAsync(FicheroDeTema("Azul club"));
        RegistroTemasPropios.Vaciar();

        // Act
        _ = Crear();

        // Assert
        CatalogoTemas.EsPreferenciaValida("propio-azul-club").Should().BeTrue();
    }

    [Fact]
    public void Constructor_FicheroDeTemaManipulado_SeIgnora()
    {
        // Arrange: un fichero editado a mano en la carpeta no se carga (suma de control invalida)
        string carpetaTemas = Path.Combine(_carpeta, ServicioApariencia.CarpetaTemasPropios);
        Directory.CreateDirectory(carpetaTemas);
        File.WriteAllText(Path.Combine(carpetaTemas, "propio-malo.json"), FicheroDeTema("Malo").Replace("#13203a", "#13203b", StringComparison.Ordinal));

        // Act
        _ = Crear();

        // Assert
        RegistroTemasPropios.Todos.Should().BeEmpty();
    }

    [Fact]
    public async Task Quitar_TemaPropio_LoEliminaDelRegistroYDelDisco()
    {
        // Arrange
        ServicioApariencia servicio = Crear();
        await servicio.ImportarAsync(FicheroDeTema("Azul club"));

        // Act
        bool quitado = servicio.Quitar("propio-azul-club");

        // Assert
        quitado.Should().BeTrue();
        File.Exists(Path.Combine(_carpeta, ServicioApariencia.CarpetaTemasPropios, "propio-azul-club.json")).Should().BeFalse();
        CatalogoTemas.EsPreferenciaValida("propio-azul-club").Should().BeFalse();
    }

    [Theory]
    [InlineData("azul-claro")]
    [InlineData("oscuro")]
    [InlineData("propio-no-existe")]
    [InlineData("")]
    [InlineData("../../etc/passwd")]
    public void Quitar_TemaDelCatalogoOInexistente_NoHaceNada(string id)
    {
        // Act
        bool quitado = Crear().Quitar(id);

        // Assert
        quitado.Should().BeFalse();
        CatalogoTemas.ObtenerPorId("azul-claro").Should().NotBeNull();
    }
}
