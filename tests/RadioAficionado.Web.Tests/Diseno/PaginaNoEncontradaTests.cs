using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RadioAficionado.Web.Tests.Diseno;

/// <summary>
/// Integracion de la pagina 404 con marca: una pagina inexistente muestra la vista del sitio con codigo 404,
/// y las rutas de API conservan su respuesta original (sin pagina HTML).
/// </summary>
[Trait("Category", "Integration")]
public sealed class PaginaNoEncontradaTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public PaginaNoEncontradaTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    private HttpClient Crear()
    {
        return _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:RadioAficionado", "Host=127.0.0.1;Port=1;Database=prueba;Username=prueba;Timeout=1");
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
    }

    [Fact]
    public async Task PaginaInexistente_DevuelveLaPaginaConMarcaConCodigo404()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/esta-pagina-no-existe");
        string cuerpo = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        cuerpo.Should().Contain("ra-error-pagina");
    }

    [Fact]
    public async Task RutaDeApiInexistente_NoDevuelveLaPaginaHtmlDeError()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/api/ruta-que-no-existe");
        string cuerpo = await respuesta.Content.ReadAsStringAsync();

        // Assert
        cuerpo.Should().NotContain("ra-error-pagina");
    }

    [Fact]
    public async Task PeticionRechazadaConOtroCodigo_NoSeConvierteEn404()
    {
        // Arrange
        using HttpClient cliente = Crear();
        using HttpRequestMessage peticion = new(HttpMethod.Post, "/Cuenta/CambiarContrasena");

        // Act
        using HttpResponseMessage respuesta = await cliente.SendAsync(peticion);

        // Assert
        respuesta.StatusCode.Should().NotBe(HttpStatusCode.NotFound);
    }
}
