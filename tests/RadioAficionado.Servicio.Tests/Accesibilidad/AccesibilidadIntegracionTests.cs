using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Compartido.Accesibilidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Servicio.Accesibilidad;

namespace RadioAficionado.Servicio.Tests.Accesibilidad;

/// <summary>
/// Integracion de accesibilidad en la app de casa: estructura real del diseno comun (salto al contenido, region principal, regiones vivas),
/// pantalla de accesibilidad en espanol e ingles, API de atajos y perfil de bajo consumo, y auditoria del HTML REAL renderizado de varias
/// pantallas (el escaneo de ficheros no ve lo que generan los parciales y los tag helpers).
/// </summary>
[Trait("Category", "Integration")]
public sealed class AccesibilidadIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly string _carpetaDatos = Path.Combine(Path.GetTempPath(), "ra-acc-int-" + Guid.NewGuid().ToString("N"));
    private readonly HttpClient _cliente;

    public AccesibilidadIntegracionTests(WebApplicationFactory<Program> factory)
    {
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
                services.AddDbContext<ContextoRadioAficionado>(opciones => opciones.UseInMemoryDatabase("TestDbAcc_" + Guid.NewGuid().ToString("N")));

                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton(new Mock<IAudioPipeline>().Object);
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IControlRotador>();
                services.AddSingleton(new Mock<IControlRotador>().Object);
                services.RemoveAll<IHostedService>();

                services.RemoveAll<IServicioConfiguracion>();
                Mock<IServicioConfiguracion> configuracion = new();
                configuracion
                    .Setup(c => c.CargarAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new RadioAficionado.Dominio.Configuracion.ConfiguracionCompleta());
                services.AddSingleton(configuracion.Object);

                // Las preferencias de prueba no deben leer ni escribir las del usuario real.
                services.RemoveAll<ServicioPreferenciasAccesibilidad>();
                services.AddSingleton(new ServicioPreferenciasAccesibilidad(_carpetaDatos, NullLogger<ServicioPreferenciasAccesibilidad>.Instance));
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpetaDatos))
        {
            Directory.Delete(_carpetaDatos, recursive: true);
        }
    }

    private async Task<string> Pagina(string ruta)
    {
        HttpResponseMessage respuesta = await _cliente.GetAsync(ruta);
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK, $"{ruta} debe renderizar");
        return await respuesta.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task DisenoComun_TieneSaltoRegionPrincipalYRegionesVivas()
    {
        // Act
        string html = await Pagina("/Operacion");

        // Assert
        html.Should().Contain("class=\"ra-salto-contenido\" href=\"#contenido-principal\"");
        html.Should().Contain("<main class=\"contenido-principal\" id=\"contenido-principal\" tabindex=\"-1\">");
        html.Should().Contain("id=\"ra-anuncios\"").And.Contain("id=\"ra-anuncios-urgente\"").And.Contain("id=\"ra-avisos-visuales\"");
        html.Should().Contain("<nav class=\"sidebar\" id=\"sidebar\" aria-label=\"");
        html.Should().Contain("/js/accesibilidad.js").And.Contain("/css/accesibilidad.css");
    }

    [Fact]
    public async Task ElDisenoComun_IncrustaElCatalogoDeComandosYLosTextosEnJsonValido()
    {
        // Act
        string html = await Pagina("/Operacion");
        System.Text.RegularExpressions.Match bloque = Regex.Match(html, "<script id=\"ra-config-accesibilidad\" type=\"application/json\">(.*?)</script>", RegexOptions.Singleline);
        using JsonDocument documento = JsonDocument.Parse(bloque.Groups[1].Value);

        // Assert
        bloque.Success.Should().BeTrue();
        documento.RootElement.GetProperty("catalogo").GetArrayLength().Should().BeGreaterThan(20);
        documento.RootElement.GetProperty("estado").GetProperty("atajos").GetProperty("efectivos").GetProperty("tx-mensaje-1").GetString().Should().Be("F1");
        documento.RootElement.GetProperty("textos").GetProperty("Acc_Cerrar").GetString().Should().Be("Cerrar");
        documento.RootElement.GetProperty("cultura").GetString().Should().Be("es");
    }

    [Fact]
    public async Task PantallaDeAccesibilidad_Espanol_RenderizaLosControlesYLaTablaDeAtajos()
    {
        // Act
        string html = await Pagina("/es/Accesibilidad/Index");

        // Assert
        html.Should().Contain("id=\"acc-tamano-texto\"").And.Contain("id=\"acc-anuncios\"").And.Contain("id=\"acc-voz-activar\"")
            .And.Contain("id=\"acc-bajo-consumo\"").And.Contain("id=\"acc-atajos-filas\"");
        html.Should().Contain("Atajos de teclado");
    }

    [Fact]
    public async Task PantallaDeAccesibilidad_Ingles_EstaTraducida()
    {
        // Act
        string html = await Pagina("/en/Accesibilidad/Index");

        // Assert
        html.Should().Contain("Keyboard shortcuts").And.Contain("Skip to main content");
        html.Should().NotContain("Saltar al contenido principal");
    }

    [Theory]
    [InlineData("/Operacion")]
    [InlineData("/Operacion/Logbook")]
    [InlineData("/Operacion/DxCluster")]
    [InlineData("/Operacion/Dxcc")]
    [InlineData("/Operacion/Propagacion")]
    [InlineData("/Operacion/Satelites")]
    [InlineData("/Operacion/Contest")]
    [InlineData("/Operacion/Herramientas")]
    [InlineData("/Operacion/Demo")]
    [InlineData("/es/Accesibilidad/Index")]
    [InlineData("/en/Accesibilidad/Index")]
    public async Task HtmlRenderizado_NoTieneErroresDeAccesibilidad(string ruta)
    {
        // Act
        string html = await Pagina(ruta);
        List<string> errores = AuditorAccesibilidad.AuditarVista(html, ruta)
            .Where(h => h.Gravedad == GravedadAccesibilidad.Error)
            .Select(h => h.ToString())
            .ToList();

        // Assert
        errores.Should().BeEmpty();
    }

    [Fact]
    public async Task Api_Atajos_AsignarConConflictoDevuelve409YConfirmadoGuarda()
    {
        // Arrange
        HttpResponseMessage creado = await _cliente.PostAsJsonAsync("/api/accesibilidad/atajos/esquemas", new { nombre = "Concurso" });
        creado.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        HttpResponseMessage conflicto = await _cliente.PostAsJsonAsync("/api/accesibilidad/atajos/asignar", new { idComando = "tx-mensaje-1", atajo = "F2" });
        HttpResponseMessage confirmado = await _cliente.PostAsJsonAsync("/api/accesibilidad/atajos/asignar", new { idComando = "tx-mensaje-1", atajo = "F2", sustituir = true });
        HttpResponseMessage reservado = await _cliente.PostAsJsonAsync("/api/accesibilidad/atajos/asignar", new { idComando = "tx-mensaje-1", atajo = "Ctrl+W" });
        HttpResponseMessage estado = await _cliente.GetAsync("/api/accesibilidad");
        using JsonDocument documento = JsonDocument.Parse(await estado.Content.ReadAsStringAsync());

        // Assert
        conflicto.StatusCode.Should().Be(HttpStatusCode.Conflict);
        confirmado.StatusCode.Should().Be(HttpStatusCode.OK);
        reservado.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        documento.RootElement.GetProperty("atajos").GetProperty("efectivos").GetProperty("tx-mensaje-1").GetString().Should().Be("F2");
        documento.RootElement.GetProperty("atajos").GetProperty("efectivos").GetProperty("tx-mensaje-2").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Api_Atajos_ImportarFicheroDemasiadoGrandeDevuelve413()
    {
        // Arrange
        string grande = JsonSerializer.Serialize(new string('x', GestorAtajos.TamanoMaximoImportacion + 10));
        using StringContent contenido = new(grande, Encoding.UTF8, "application/json");

        // Act
        HttpResponseMessage respuesta = await _cliente.PostAsync("/api/accesibilidad/atajos/importar", contenido);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task PerfilDeBajoConsumo_SeEscribeEnLaEtiquetaRaizTrasActivarlo()
    {
        // Arrange
        string antes = await Pagina("/Operacion");

        // Act
        HttpResponseMessage guardado = await _cliente.PutAsJsonAsync("/api/accesibilidad/preferencias", new { bajoConsumo = true });
        string despues = await Pagina("/Operacion");
        await _cliente.PutAsJsonAsync("/api/accesibilidad/preferencias", new { bajoConsumo = false });

        // Assert
        guardado.StatusCode.Should().Be(HttpStatusCode.OK);
        antes.Should().NotContain("data-consumo=\"bajo\"");
        despues.Should().Contain("data-consumo=\"bajo\"");
    }
}
