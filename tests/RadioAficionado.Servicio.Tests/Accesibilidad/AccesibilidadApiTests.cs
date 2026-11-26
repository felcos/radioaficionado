using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using RadioAficionado.Compartido.Accesibilidad;
using RadioAficionado.Servicio.Accesibilidad;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Tests.Accesibilidad;

/// <summary>Servicio de preferencias de accesibilidad (persistencia atomica, ficheros corruptos, concurrencia) y su API local.</summary>
public sealed class AccesibilidadApiTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-acc-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    private ServicioPreferenciasAccesibilidad NuevoServicio() => new(_carpeta, NullLogger<ServicioPreferenciasAccesibilidad>.Instance);

    private AccesibilidadApiController NuevoControlador(ServicioPreferenciasAccesibilidad? servicio = null) => new(servicio ?? NuevoServicio());

    [Fact]
    public void Obtener_SinFichero_DevuelveLosValoresPorDefecto()
    {
        // Act
        PreferenciasAccesibilidad prefs = NuevoServicio().Obtener();

        // Assert
        prefs.Should().BeEquivalentTo(PreferenciasAccesibilidad.PorDefecto);
    }

    [Fact]
    public void Obtener_ConFicheroCorrupto_DevuelveLosValoresPorDefectoSinLanzar()
    {
        // Arrange
        Directory.CreateDirectory(_carpeta);
        File.WriteAllText(Path.Combine(_carpeta, ServicioPreferenciasAccesibilidad.NombreFichero), "{ esto no es json");

        // Act
        PreferenciasAccesibilidad prefs = NuevoServicio().Obtener();

        // Assert
        prefs.BajoConsumo.Should().BeFalse();
        prefs.Anuncios.Should().BeTrue();
    }

    [Fact]
    public async Task Actualizar_GuardaYSobreviveAUnNuevoServicio()
    {
        // Arrange
        ServicioPreferenciasAccesibilidad servicio = NuevoServicio();

        // Act
        await servicio.ActualizarAsync(p => p with { BajoConsumo = true, AvisosVoz = true });
        PreferenciasAccesibilidad recargadas = NuevoServicio().Obtener();

        // Assert
        recargadas.BajoConsumo.Should().BeTrue();
        recargadas.AvisosVoz.Should().BeTrue();
        File.Exists(Path.Combine(_carpeta, ServicioPreferenciasAccesibilidad.NombreFichero + ".tmp")).Should().BeFalse("la escritura es atomica y no deja temporales");
    }

    [Fact]
    public async Task Actualizar_EnParalelo_NoCorrompeElFichero()
    {
        // Arrange
        ServicioPreferenciasAccesibilidad servicio = NuevoServicio();

        // Act
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => servicio.ActualizarAsync(p => p with { BajoConsumo = i % 2 == 0 })));
        string contenido = File.ReadAllText(Path.Combine(_carpeta, ServicioPreferenciasAccesibilidad.NombreFichero));

        // Assert
        Action leer = () => JsonDocument.Parse(contenido).Dispose();
        leer.Should().NotThrow();
    }

    [Fact]
    public void ComoJsonParaPagina_IncluyeEstadoCatalogoYTextosYEscapaElMarcado()
    {
        // Arrange
        ServicioPreferenciasAccesibilidad servicio = NuevoServicio();
        Dictionary<string, string> textos = new() { ["Acc_Cerrar"] = "</script><b>x</b>" };

        // Act
        string json = servicio.ComoJsonParaPagina(c => c.Nombre, textos, "EA1ABC", "es");
        using JsonDocument documento = JsonDocument.Parse(json);

        // Assert
        json.Should().NotContain("</script>");
        documento.RootElement.GetProperty("estado").GetProperty("atajos").GetProperty("activo").GetString().Should().Be("defecto");
        documento.RootElement.GetProperty("catalogo").GetArrayLength().Should().BeGreaterThan(20);
        documento.RootElement.GetProperty("textos").GetProperty("Acc_Cerrar").GetString().Should().Be("</script><b>x</b>");
        documento.RootElement.GetProperty("indicativo").GetString().Should().Be("EA1ABC");
    }

    [Fact]
    public void Obtener_Api_DevuelveElEstadoConEsquemaDeFabrica()
    {
        // Act
        ActionResult<EstadoAccesibilidadDto> resultado = NuevoControlador().Obtener();

        // Assert
        EstadoAccesibilidadDto estado = (EstadoAccesibilidadDto)((OkObjectResult)resultado.Result!).Value!;
        estado.Atajos.Activo.Should().Be("defecto");
        estado.Atajos.Efectivos["tx-mensaje-1"].Should().Be("F1");
        estado.Atajos.Conflictos.Should().BeEmpty();
    }

    [Fact]
    public async Task GuardarPreferencias_CambiaSoloLosCamposEnviados()
    {
        // Arrange
        AccesibilidadApiController api = NuevoControlador();

        // Act
        await api.GuardarPreferencias(new PreferenciasAccesibilidadDto(BajoConsumo: true), CancellationToken.None);
        ActionResult<EstadoAccesibilidadDto> resultado = await api.GuardarPreferencias(new PreferenciasAccesibilidadDto(AvisosVoz: true), CancellationToken.None);

        // Assert
        EstadoAccesibilidadDto estado = (EstadoAccesibilidadDto)((OkObjectResult)resultado.Result!).Value!;
        estado.BajoConsumo.Should().BeTrue();
        estado.AvisosVoz.Should().BeTrue();
        estado.Anuncios.Should().BeTrue();
        estado.Perfil.Should().Be(PerfilConsumo.Bajo);
    }

    [Fact]
    public async Task Asignar_EnEsquemaDeFabrica_Devuelve400()
    {
        // Act
        IActionResult resultado = await NuevoControlador().Asignar(new AsignarAtajoDto("tx-mensaje-1", "F9"), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Asignar_ConConflicto_Devuelve409YNoGuardaNada()
    {
        // Arrange
        AccesibilidadApiController api = NuevoControlador();
        await api.CrearEsquema(new NombreEsquemaDto("Concurso"), CancellationToken.None);

        // Act
        IActionResult resultado = await api.Asignar(new AsignarAtajoDto("tx-mensaje-1", "F2"), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<ConflictObjectResult>();
        NuevoServicio().CrearGestor().AtajoDe("tx-mensaje-1").Should().Be("F1");
    }

    [Fact]
    public async Task Asignar_ConflictoConfirmado_GuardaYSobreviveAUnNuevoServicio()
    {
        // Arrange
        AccesibilidadApiController api = NuevoControlador();
        await api.CrearEsquema(new NombreEsquemaDto("Concurso"), CancellationToken.None);

        // Act
        IActionResult resultado = await api.Asignar(new AsignarAtajoDto("tx-mensaje-1", "F2", Sustituir: true), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<OkObjectResult>();
        GestorAtajos recargado = NuevoServicio().CrearGestor();
        recargado.Activo.Should().Be("Concurso");
        recargado.AtajoDe("tx-mensaje-1").Should().Be("F2");
        recargado.AtajoDe("tx-mensaje-2").Should().BeNull();
    }

    [Theory]
    [InlineData("Ctrl+W")]
    [InlineData("Hyper+x")]
    public async Task Asignar_AtajoReservadoOInvalido_Devuelve400(string atajo)
    {
        // Arrange
        AccesibilidadApiController api = NuevoControlador();
        await api.CrearEsquema(new NombreEsquemaDto("Pruebas"), CancellationToken.None);

        // Act
        IActionResult resultado = await api.Asignar(new AsignarAtajoDto("tx-mensaje-1", atajo), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Asignar_ComandoDesconocido_Devuelve404()
    {
        // Arrange
        AccesibilidadApiController api = NuevoControlador();
        await api.CrearEsquema(new NombreEsquemaDto("Pruebas"), CancellationToken.None);

        // Act
        IActionResult resultado = await api.Asignar(new AsignarAtajoDto("no-existe", "F9"), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task CrearEsquema_ConNombreInvalido_Devuelve400()
    {
        // Act
        IActionResult resultado = await NuevoControlador().CrearEsquema(new NombreEsquemaDto("<script>"), CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Activar_EsquemaInexistente_Devuelve404YCambiarEsInstantaneo()
    {
        // Arrange
        AccesibilidadApiController api = NuevoControlador();
        await api.CrearEsquema(new NombreEsquemaDto("Concurso"), CancellationToken.None);
        await api.Asignar(new AsignarAtajoDto("tx-mensaje-1", "F9"), CancellationToken.None);

        // Act
        IActionResult inexistente = await api.Activar(new NombreEsquemaDto("nada"), CancellationToken.None);
        IActionResult aFabrica = await api.Activar(new NombreEsquemaDto("defecto"), CancellationToken.None);

        // Assert
        inexistente.Should().BeOfType<NotFoundObjectResult>();
        EstadoAccesibilidadDto estado = (EstadoAccesibilidadDto)((OkObjectResult)aFabrica).Value!;
        estado.Atajos.Efectivos["tx-mensaje-1"].Should().Be("F1");
    }

    [Fact]
    public async Task Eliminar_EsquemaPropio_LoQuitaYElDeFabricaDa404()
    {
        // Arrange
        AccesibilidadApiController api = NuevoControlador();
        await api.CrearEsquema(new NombreEsquemaDto("Concurso"), CancellationToken.None);

        // Act
        IActionResult propio = await api.Eliminar("Concurso", CancellationToken.None);
        IActionResult fabrica = await api.Eliminar("defecto", CancellationToken.None);

        // Assert
        propio.Should().BeOfType<OkObjectResult>();
        fabrica.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task ExportarEImportar_IdaYVuelta_ReproduceLosEsquemas()
    {
        // Arrange
        AccesibilidadApiController origen = NuevoControlador();
        await origen.CrearEsquema(new NombreEsquemaDto("Concurso"), CancellationToken.None);
        await origen.Asignar(new AsignarAtajoDto("tx-mensaje-1", "F9"), CancellationToken.None);
        string exportado = ((ContentResult)origen.Exportar()).Content!;

        string otraCarpeta = Path.Combine(Path.GetTempPath(), "ra-acc-" + Guid.NewGuid().ToString("N"));
        try
        {
            AccesibilidadApiController destino = new(new ServicioPreferenciasAccesibilidad(otraCarpeta, NullLogger<ServicioPreferenciasAccesibilidad>.Instance));

            // Act
            IActionResult resultado = await destino.Importar(JsonDocument.Parse(JsonSerializer.Serialize(exportado)).RootElement, CancellationToken.None);

            // Assert
            resultado.Should().BeOfType<OkObjectResult>();
            new ServicioPreferenciasAccesibilidad(otraCarpeta, NullLogger<ServicioPreferenciasAccesibilidad>.Instance).CrearGestor().AtajoDe("tx-mensaje-1").Should().Be("F9");
        }
        finally
        {
            if (Directory.Exists(otraCarpeta))
            {
                Directory.Delete(otraCarpeta, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Importar_FicheroDemasiadoGrande_Devuelve413()
    {
        // Arrange
        string grande = JsonSerializer.Serialize(new string('x', GestorAtajos.TamanoMaximoImportacion + 10));

        // Act
        IActionResult resultado = await NuevoControlador().Importar(JsonDocument.Parse(grande).RootElement, CancellationToken.None);

        // Assert
        ((ObjectResult)resultado).StatusCode.Should().Be(413);
    }

    [Fact]
    public async Task Importar_FicheroIlegible_Devuelve400YNoCambiaNada()
    {
        // Arrange
        AccesibilidadApiController api = NuevoControlador();

        // Act
        IActionResult resultado = await api.Importar(JsonDocument.Parse("\"esto no es un esquema\"").RootElement, CancellationToken.None);

        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>();
        NuevoServicio().CrearGestor().Esquemas.Should().Equal("defecto");
    }

    [Fact]
    public async Task Restaurar_VuelveALosValoresDeFabricaDelEsquemaActivo()
    {
        // Arrange
        AccesibilidadApiController api = NuevoControlador();
        await api.CrearEsquema(new NombreEsquemaDto("Concurso"), CancellationToken.None);
        await api.Asignar(new AsignarAtajoDto("tx-mensaje-1", "F9"), CancellationToken.None);

        // Act
        await api.Restaurar(CancellationToken.None);

        // Assert
        NuevoServicio().CrearGestor().AtajoDe("tx-mensaje-1").Should().Be("F1");
    }
}
