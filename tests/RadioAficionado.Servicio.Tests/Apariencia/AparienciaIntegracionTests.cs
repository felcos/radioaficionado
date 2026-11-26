using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Servicio.Apariencia;

namespace RadioAficionado.Servicio.Tests.Apariencia;

/// <summary>
/// Integracion de la apariencia avanzada: pantallas, API de programacion y temas propios, hoja de temas y avisos de licencia. Usa una carpeta de
/// datos temporal (nunca la del usuario) y comparte coleccion con el resto de pruebas del registro estatico de temas propios.
/// </summary>
[Trait("Category", "Integration")]
[Collection("RegistroTemasPropios")]
public sealed class AparienciaIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly HttpClient _cliente;
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-apariencia-int-" + Guid.NewGuid().ToString("N"));
    private readonly ConfiguracionCompleta _configuracionPrueba = new();

    public AparienciaIntegracionTests(WebApplicationFactory<Program> factory)
    {
        RegistroTemasPropios.Vaciar();
        _cliente = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                List<ServiceDescriptor> descriptoresEf = services
                    .Where(d => d.ServiceType.FullName?.Contains("EntityFrameworkCore") == true
                             || d.ServiceType == typeof(DbContextOptions<ContextoRadioAficionado>)
                             || d.ServiceType == typeof(DbContextOptions)
                             || d.ImplementationType?.FullName?.Contains("Sqlite") == true)
                    .ToList();
                foreach (ServiceDescriptor descriptor in descriptoresEf)
                {
                    services.Remove(descriptor);
                }

                services.RemoveAll<ContextoRadioAficionado>();
                services.AddDbContext<ContextoRadioAficionado>(opciones => opciones.UseInMemoryDatabase("TestDbApariencia_" + Guid.NewGuid().ToString("N")));
                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton(new Mock<IAudioPipeline>().Object);
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IControlRotador>();
                services.AddSingleton(new Mock<IControlRotador>().Object);
                services.RemoveAll<IHostedService>();

                services.RemoveAll<IServicioConfiguracion>();
                Mock<IServicioConfiguracion> configuracion = new();
                configuracion.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_configuracionPrueba);
                services.AddSingleton(configuracion.Object);

                // Carpeta de datos propia de la prueba: nunca se escribe en la del usuario.
                services.RemoveAll<ServicioApariencia>();
                services.AddSingleton(new ServicioApariencia(_carpeta, NullLogger<ServicioApariencia>.Instance));
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        RegistroTemasPropios.Vaciar();
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private static StringContent Json(string contenido) => new(contenido, Encoding.UTF8, "application/json");

    private static string FicheroDeTema(string nombre) => ArchivoTemaPropio.Exportar(CatalogoTemas.TemaPorDefecto, nombre);

    [Fact]
    public async Task GetApariencia_Pantalla_MuestraLasSeccionesYLosDiezTemas()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/Apariencia");
        string html = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("id=\"apa-tema\"").And.Contain("id=\"apa-prog-modo\"").And.Contain("id=\"apa-sim\"").And.Contain("id=\"apa-fichero\"");
        html.Should().Contain("value=\"sala-nocturna\"").And.Contain("value=\"proyector\"");
        html.Should().Contain("/js/aparienciaPagina.js");
    }

    [Fact]
    public async Task GetMuestrario_Pantalla_TieneComponentesYContenedoresDeEstado()
    {
        // Act
        string html = await (await _cliente.GetAsync("/Apariencia/Muestrario")).Content.ReadAsStringAsync();

        // Assert
        html.Should().Contain("ra-aviso-error").And.Contain("id=\"mue-estado-vacio\"").And.Contain("id=\"mue-estado-carga\"").And.Contain("id=\"mue-estado-error\"");
    }

    [Fact]
    public async Task GetOperacion_Diseno_IncluyeElRecorridoPendienteYElEnlaceDeApariencia()
    {
        // Act
        string html = await (await _cliente.GetAsync("/Operacion")).Content.ReadAsStringAsync();

        // Assert: configuracion de prueba sin recorrido completado
        html.Should().Contain("id=\"ra-textos-recorrido\"").And.Contain("\"pendiente\":true");
        html.Should().Contain("id=\"ra-textos-componentes\"");
        html.Should().Contain("/js/recorrido.js");
        html.Should().Contain("/Apariencia");
    }

    [Fact]
    public async Task GetOperacion_RecorridoYaCompletado_NoLoOfrece()
    {
        // Arrange
        _configuracionPrueba.General.OnboardingCompletado = true;

        try
        {
            // Act
            string html = await (await _cliente.GetAsync("/Operacion")).Content.ReadAsStringAsync();

            // Assert
            html.Should().Contain("\"pendiente\":false");
        }
        finally
        {
            _configuracionPrueba.General.OnboardingCompletado = false;
        }
    }

    [Fact]
    public async Task PutProgramacion_Valida_Guarda_YElDisenoApuntaALaConsultaDelTemaAhora()
    {
        // Arrange
        string cuerpo = JsonSerializer.Serialize(new { modo = "hora", temaDia = "azul-claro", temaNoche = "sala-nocturna", inicioNoche = "00:00", finNoche = "23:59" });

        // Act
        HttpResponseMessage guardado = await _cliente.PutAsync("/api/apariencia/programacion", Json(cuerpo));
        string html = await (await _cliente.GetAsync("/Operacion")).Content.ReadAsStringAsync();
        string ahora = await (await _cliente.GetAsync("/api/apariencia/programacion/ahora")).Content.ReadAsStringAsync();

        // Assert
        guardado.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("data-tema-programado=\"/api/apariencia/programacion/ahora\"");
        html.Should().Contain("data-tema=\"sala-nocturna\"");
        ahora.Should().Contain("\"activa\":true").And.Contain("sala-nocturna");
    }

    [Fact]
    public async Task PutProgramacion_Invalida_Devuelve400ConLosMotivos()
    {
        // Arrange
        string cuerpo = JsonSerializer.Serialize(new { modo = "hora", temaDia = "no-existe", temaNoche = "oscuro", inicioNoche = "25:00", finNoche = "07:00" });

        // Act
        HttpResponseMessage respuesta = await _cliente.PutAsync("/api/apariencia/programacion", Json(cuerpo));
        string texto = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        texto.Should().Contain("temaDia").And.Contain("inicioNoche");
    }

    [Fact]
    public async Task GetProgramacionAhora_SinProgramacion_NoEstaActiva()
    {
        // Act
        string cuerpo = await (await _cliente.GetAsync("/api/apariencia/programacion/ahora")).Content.ReadAsStringAsync();

        // Assert
        cuerpo.Should().Contain("\"activa\":false");
    }

    [Fact]
    public async Task Importar_TemaValido_SeServiraEnLaHojaYApareceEnLaPantalla()
    {
        // Act
        HttpResponseMessage importado = await _cliente.PostAsync("/api/apariencia/temas/importar", Json(FicheroDeTema("Azul club")));
        string css = await (await _cliente.GetAsync("/temas/temas.css")).Content.ReadAsStringAsync();
        string pantalla = await (await _cliente.GetAsync("/Apariencia")).Content.ReadAsStringAsync();

        // Assert
        importado.StatusCode.Should().Be(HttpStatusCode.OK);
        css.Should().Contain(":root[data-tema=\"propio-azul-club\"]");
        pantalla.Should().Contain("propio-azul-club");
    }

    [Fact]
    public async Task Importar_FicheroAlterado_Devuelve422ConElMotivoYNoCambiaLaHoja()
    {
        // Arrange
        string alterado = FicheroDeTema("Azul club").Replace("#13203a", "#13203b", StringComparison.Ordinal);

        // Act
        HttpResponseMessage respuesta = await _cliente.PostAsync("/api/apariencia/temas/importar", Json(alterado));
        string texto = await respuesta.Content.ReadAsStringAsync();
        string css = await (await _cliente.GetAsync("/temas/temas.css")).Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        texto.Should().Contain("suma");
        css.Should().NotContain("propio-azul-club");
    }

    [Fact]
    public async Task Importar_ValorConInyeccionDeCss_Devuelve422()
    {
        // Arrange: se reescribe el fichero con un valor malicioso (la suma ya no coincide, pero tambien se rechazaria por formato)
        string malicioso = FicheroDeTema("Malo").Replace("#13203a", "red;}body{display:none}", StringComparison.Ordinal);

        // Act
        HttpResponseMessage respuesta = await _cliente.PostAsync("/api/apariencia/temas/importar", Json(malicioso));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await (await _cliente.GetAsync("/temas/temas.css")).Content.ReadAsStringAsync()).Should().NotContain("display:none");
    }

    [Fact]
    public async Task Importar_FicheroMayorDe64Kb_Devuelve413()
    {
        // Arrange
        string grande = new('x', ValidadorColor.TamanoMaximoTemaBytes + 100);

        // Act
        HttpResponseMessage respuesta = await _cliente.PostAsync("/api/apariencia/temas/importar", Json(grande));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task Exportar_TemaDelCatalogo_DevuelveUnFicheroQueSePuedeVolverAImportar()
    {
        // Act
        HttpResponseMessage exportado = await _cliente.GetAsync("/api/apariencia/temas/exportar/sala-nocturna");
        string contenido = await exportado.Content.ReadAsStringAsync();
        HttpResponseMessage reimportado = await _cliente.PostAsync("/api/apariencia/temas/importar", Json(contenido));

        // Assert
        exportado.StatusCode.Should().Be(HttpStatusCode.OK);
        exportado.Content.Headers.ContentDisposition!.FileName.Should().Contain("sala-nocturna");
        reimportado.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Exportar_TemaInexistente_Devuelve404()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/api/apariencia/temas/exportar/no-existe");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task QuitarPropio_TemaImportado_Devuelve204YDeCatalogoDevuelve404()
    {
        // Arrange
        await _cliente.PostAsync("/api/apariencia/temas/importar", Json(FicheroDeTema("Azul club")));

        // Act
        HttpResponseMessage quitado = await _cliente.DeleteAsync("/api/apariencia/temas/propios/propio-azul-club");
        HttpResponseMessage delCatalogo = await _cliente.DeleteAsync("/api/apariencia/temas/propios/azul-claro");

        // Assert
        quitado.StatusCode.Should().Be(HttpStatusCode.NoContent);
        delCatalogo.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task InformeDeContraste_Endpoint_DevuelveMarkdownConTodosLosTemas()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/api/apariencia/temas/informe-contraste");
        string md = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        md.Should().Contain("# Informe de contraste por tema").And.Contain("proyector").And.NotContain("NO CUMPLE");
    }

    [Fact]
    public async Task AvisosDeLicencias_Endpoint_DevuelveLosAvisosDePrimer()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/temas/avisos-licencias");
        string texto = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        texto.Should().Contain("Primer");
    }

    [Fact]
    public async Task TemasJs_Script_IncluyeLaBibliotecaDeComponentes()
    {
        // Act
        string js = await (await _cliente.GetAsync("/temas/ra-temas.js")).Content.ReadAsStringAsync();

        // Assert
        js.Should().Contain("const RaEstados").And.Contain("const RaVistaPrevia").And.Contain("const RaSimulador");
    }

    [Fact]
    public async Task TemasCss_Hoja_IncluyeLosComponentesComunes()
    {
        // Act
        string css = await (await _cliente.GetAsync("/temas/temas.css")).Content.ReadAsStringAsync();

        // Assert
        css.Should().Contain(".ra-estado-error").And.Contain("data-simulador");
    }
}
