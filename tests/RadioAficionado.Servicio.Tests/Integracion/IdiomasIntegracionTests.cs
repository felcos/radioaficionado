using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Servicio.Tests.Integracion;

/// <summary>
/// Integracion de la internacionalizacion del Servicio local (PRP i18n-web): ruta con prefijo derivada del
/// registro, vistas sin claves, diccionario de scripts seguro con ETag, selector y recuerdo del idioma.
/// </summary>
[Trait("Category", "Integration")]
public sealed class IdiomasIntegracionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public IdiomasIntegracionTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    private (HttpClient Cliente, Mock<IServicioConfiguracion> Configuracion) Crear(string idiomaGuardado = "es")
    {
        Mock<IServicioConfiguracion> configuracion = new();
        ConfiguracionCompleta completa = new();
        completa.General.IdiomaInterfaz = idiomaGuardado;
        configuracion.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(completa);

        HttpClient cliente = _factory.WithWebHostBuilder(builder =>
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
                services.AddDbContext<ContextoRadioAficionado>(opciones => opciones.UseInMemoryDatabase("TestDbIdiomas_" + Guid.NewGuid().ToString("N")));
                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton(new Mock<IAudioPipeline>().Object);
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IControlRotador>();
                services.AddSingleton(new Mock<IControlRotador>().Object);
                services.RemoveAll<IHostedService>();
                services.RemoveAll<IServicioConfiguracion>();
                services.AddSingleton(configuracion.Object);
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        return (cliente, configuracion);
    }

    [Fact]
    public async Task PaginaEnEspanol_LlevaLangEsYElDiccionarioDeScripts_SinClavesTecnicas()
    {
        // Arrange
        (HttpClient cliente, _) = Crear();

        // Act
        string html = await cliente.GetStringAsync("/es/Operacion/Index");

        // Assert
        html.Should().Contain("<html lang=\"es\"");
        html.Should().Contain("/i18n/es.js").And.Contain("/i18n/ra-i18n.js");
        html.Should().NotContain("Nav_Logbook");
    }

    [Fact]
    public async Task PaginaEnIngles_SaleEnInglesYSinClaves()
    {
        // Arrange
        (HttpClient cliente, _) = Crear();

        // Act
        string html = await cliente.GetStringAsync("/en/Operacion/Herramientas");

        // Assert
        html.Should().Contain("<html lang=\"en\"");
        html.Should().Contain("Barely readable, isolated words");
        System.Text.RegularExpressions.MatchCollection claves = System.Text.RegularExpressions.Regex.Matches(html, ".{0,50}Operacion_Herramientas_.{0,40}");
        claves.Should().BeEmpty("las vistas no deben mostrar claves: {0}", string.Join(" | ", claves.Select(m => m.Value.Trim()).Take(5)));
    }

    [Fact]
    public async Task IdiomaRegistradoSinTextos_PortuguesCaeAlEspanolSinClaves()
    {
        // Arrange
        (HttpClient cliente, _) = Crear();

        // Act
        string html = await cliente.GetStringAsync("/pt/Operacion/Index");

        // Assert
        html.Should().Contain("<html lang=\"pt\"");
        html.Should().NotContain("Nav_Logbook");
    }

    [Fact]
    public async Task Selector_SoloOfreceLosIdiomasVisibles()
    {
        // Arrange
        (HttpClient cliente, _) = Crear();

        // Act
        string html = await cliente.GetStringAsync("/es/Operacion/Index");

        // Assert
        html.Should().Contain("hreflang=\"en\"").And.Contain("hreflang=\"es\"").And.Contain("English");
        html.Should().NotContain("hreflang=\"pt\"");
    }

    [Fact]
    public async Task DiccionarioDeScripts_ConservaLosNombresAntiguosYEscapaElContenido()
    {
        // Arrange
        (HttpClient cliente, _) = Crear();

        // Act
        string script = await cliente.GetStringAsync("/i18n/en.js");

        // Assert
        script.Should().StartWith("window.RA_I18N=");
        string json = script["window.RA_I18N=".Length..].TrimEnd(';');
        using JsonDocument documento = JsonDocument.Parse(json);
        documento.RootElement.GetProperty("cultura").GetString().Should().Be("en");
        documento.RootElement.GetProperty("legado").TryGetProperty("sinConexion", out JsonElement valor).Should().BeTrue();
        valor.GetString().Should().NotBeNullOrWhiteSpace();
        documento.RootElement.GetProperty("textos").GetProperty("js.op.errorRed").GetString().Should().Be("Network error: {error}");
    }

    [Fact]
    public async Task DiccionarioDeScripts_IdiomaInexistente_Devuelve404()
    {
        // Arrange
        (HttpClient cliente, _) = Crear();

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/i18n/xx.js");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DiccionarioDeScripts_ConEtagVigente_Devuelve304()
    {
        // Arrange
        (HttpClient cliente, _) = Crear();
        HttpResponseMessage primera = await cliente.GetAsync("/i18n/es.json");
        string etag = primera.Headers.ETag!.ToString();
        using HttpRequestMessage peticion = new(HttpMethod.Get, "/i18n/es.json");
        peticion.Headers.TryAddWithoutValidation("If-None-Match", etag);

        // Act
        HttpResponseMessage segunda = await cliente.SendAsync(peticion);

        // Assert
        primera.StatusCode.Should().Be(HttpStatusCode.OK);
        segunda.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task RaizSinPrefijo_ConIdiomaGuardadoIngles_RedirigeALaRutaEnIngles()
    {
        // Arrange
        (HttpClient cliente, _) = Crear("en");

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/Operacion/Logbook");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Redirect);
        respuesta.Headers.Location!.ToString().Should().EndWith("/en/Operacion/Logbook");
    }

    [Fact]
    public async Task PaginaConPrefijoDistintoDelGuardado_GuardaElNuevoIdioma()
    {
        // Arrange
        (HttpClient cliente, Mock<IServicioConfiguracion> configuracion) = Crear("es");

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/en/Operacion/Logbook");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        configuracion.Verify(c => c.GuardarAsync(It.Is<ConfiguracionCompleta>(x => x.General.IdiomaInterfaz == "en"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RaizSinPrefijo_ConIdiomaGuardadoEspanol_NoRedirige()
    {
        // Arrange
        (HttpClient cliente, _) = Crear("es");

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/Operacion/Logbook");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
