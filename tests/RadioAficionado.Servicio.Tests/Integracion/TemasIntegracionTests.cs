using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Servicio.Tests.Integracion;

/// <summary>
/// Integracion de los temas en la app de casa: el layout escribe el tema en la etiqueta raiz y enlaza la hoja
/// generada del catalogo y el script de temas, que se sirven desde sus endpoints.
/// </summary>
[Trait("Category", "Integration")]
[Collection("RegistroTemasPropios")]
public sealed class TemasIntegracionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _cliente;

    public TemasIntegracionTests(WebApplicationFactory<Program> factory)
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
                services.AddDbContext<ContextoRadioAficionado>(opciones =>
                {
                    opciones.UseInMemoryDatabase("TestDbTemas_" + Guid.NewGuid().ToString("N"));
                });

                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton(new Mock<IAudioPipeline>().Object);
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IControlRotador>();
                services.AddSingleton(new Mock<IControlRotador>().Object);
                services.RemoveAll<IHostedService>();

                // La configuracion de prueba no debe leer ni escribir la del usuario real.
                services.RemoveAll<IServicioConfiguracion>();
                Mock<IServicioConfiguracion> configuracion = new();
                configuracion
                    .Setup(c => c.CargarAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new RadioAficionado.Dominio.Configuracion.ConfiguracionCompleta());
                services.AddSingleton(configuracion.Object);
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    [Fact]
    public async Task GetOperacion_SinTemaElegido_EscribeAzulClaroYEnlazaLosRecursosDeTemas()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/Operacion");
        string html = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("data-tema=\"azul-claro\"");
        html.Should().Contain("data-tema-pref=\"\"");
        html.Should().Contain("data-bs-theme=\"light\"");
        html.Should().Contain("/temas/temas.css?v=");
        html.Should().Contain("/temas/ra-temas.js?v=");
        html.Should().Contain("RaTemasArranque");
        html.Should().Contain("id=\"ra-selector-tema\"");
        html.Should().NotContain("<body class=\"bg-dark text-light\">");
    }

    [Fact]
    public async Task GetOperacion_ScriptDeArranque_VaAntesDeLaHojaDeEstilos()
    {
        // Act
        string html = await (await _cliente.GetAsync("/Operacion")).Content.ReadAsStringAsync();

        // Assert (sin parpadeo: el tema se resuelve antes de cargar los estilos)
        html.IndexOf("RaTemasArranque", StringComparison.Ordinal)
            .Should().BeLessThan(html.IndexOf("bootstrap.min.css", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetTemasCss_DevuelveLaHojaGeneradaConEtag()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/temas/temas.css");
        string css = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        respuesta.Content.Headers.ContentType!.MediaType.Should().Be("text/css");
        respuesta.Headers.ETag.Should().NotBeNull();
        css.Should().Contain(":root[data-tema=\"oscuro\"]");
        css.Should().Contain("--tema-fondo:");
    }

    [Fact]
    public async Task GetRaTemasJs_DevuelveElScript()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/temas/ra-temas.js");
        string js = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        js.Should().Contain("const RaTemas = (function");
    }

    [Fact]
    public async Task GetTemasCss_ConEtagVigente_Devuelve304()
    {
        // Arrange
        HttpResponseMessage primera = await _cliente.GetAsync("/temas/temas.css");
        using HttpRequestMessage peticion = new(HttpMethod.Get, "/temas/temas.css");
        peticion.Headers.IfNoneMatch.Add(primera.Headers.ETag!);

        // Act
        HttpResponseMessage segunda = await _cliente.SendAsync(peticion);

        // Assert
        segunda.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }
}
