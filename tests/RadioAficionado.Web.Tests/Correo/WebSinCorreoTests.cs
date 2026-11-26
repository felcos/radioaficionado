using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Infraestructura.Correo.Persistencia;

namespace RadioAficionado.Web.Tests.Correo;

/// <summary>
/// El buzon de Winlink y sus credenciales no existen en la web publica (ADR-007 y ADR-022): ni rutas, ni hub, ni servicios, ni contexto de base de datos.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebSinCorreoTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public WebSinCorreoTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:RadioAficionado", "Host=127.0.0.1;Port=1;Database=prueba;Username=prueba;Timeout=1");
        });
    }

    [Theory]
    [InlineData("/api/correo/estado")]
    [InlineData("/api/correo/mensajes?carpeta=Entrada")]
    [InlineData("/api/correo/contrasena")]
    [InlineData("/es/Correo")]
    [InlineData("/hubs/correo/negotiate")]
    public async Task PeticionesDeCorreoDeRadio_NoExistenEnLaWebPublica(string ruta)
    {
        // Arrange
        using HttpClient cliente = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });

        // Act
        using HttpResponseMessage respuesta = await cliente.SendAsync(new HttpRequestMessage(ruta.Contains("negotiate", StringComparison.Ordinal) ? HttpMethod.Post : HttpMethod.Get, ruta));

        // Assert
        respuesta.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Redirect, HttpStatusCode.Found, HttpStatusCode.Unauthorized, HttpStatusCode.MethodNotAllowed);
        (await respuesta.Content.ReadAsStringAsync()).Should().NotContain("cor-raiz");
    }

    [Fact]
    public void ElContenedorDeLaWeb_NoRegistraElBuzonNiLaColaNiLaPasarela()
    {
        // Act
        IServiceProvider servicios = _factory.Services;

        // Assert
        servicios.GetService<IDbContextFactory<ContextoCorreoRadio>>().Should().BeNull();
        servicios.GetService<IRepositorioCorreo>().Should().BeNull();
        servicios.GetService<IEncoladorCorreo>().Should().BeNull();
        servicios.GetService<IPasarelaCorreo>().Should().BeNull();
        servicios.GetService<IProtectorDatosLocales>().Should().BeNull();
    }

    [Fact]
    public void ElEnsambladoDeLaWeb_NoDefineTiposDeCorreoDeRadio()
    {
        // Act
        List<string> tipos = typeof(Program).Assembly.GetTypes()
            .Where(t => (t.Namespace ?? string.Empty).Contains("Correo", StringComparison.OrdinalIgnoreCase) || t.Name.Contains("Winlink", StringComparison.OrdinalIgnoreCase))
            .Select(t => t.FullName ?? t.Name)
            .ToList();

        // Assert
        tipos.Should().BeEmpty();
    }
}
