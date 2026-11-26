using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias.Persistencia;

namespace RadioAficionado.Web.Tests.Emergencias;

/// <summary>
/// Los datos de emergencia no existen en la web publica (ADR-007 y ADR-023): ni rutas, ni hub, ni servicios, ni contexto de base de datos.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WebSinEmergenciasTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public WebSinEmergenciasTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:RadioAficionado", "Host=127.0.0.1;Port=1;Database=prueba;Username=prueba;Timeout=1");
        });
    }

    [Theory]
    [InlineData("/api/emergencias/estado")]
    [InlineData("/api/emergencias/mensajes")]
    [InlineData("/api/emergencias/acceso/entrar")]
    [InlineData("/es/Emergencias")]
    [InlineData("/hubs/emergencias/negotiate")]
    public async Task PeticionesDeEmergencias_NoExistenEnLaWebPublica(string ruta)
    {
        // Arrange
        using HttpClient cliente = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });

        // Act
        using HttpResponseMessage respuesta = await cliente.SendAsync(new HttpRequestMessage(ruta.Contains("negotiate", StringComparison.Ordinal) || ruta.Contains("entrar", StringComparison.Ordinal) ? HttpMethod.Post : HttpMethod.Get, ruta));

        // Assert
        respuesta.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Redirect, HttpStatusCode.Found, HttpStatusCode.Unauthorized, HttpStatusCode.MethodNotAllowed, HttpStatusCode.BadRequest);
        (await respuesta.Content.ReadAsStringAsync()).Should().NotContain("emg-raiz");
    }

    [Fact]
    public void ElContenedorDeLaWeb_NoRegistraElContextoNiElRepositorioDeEmergencias()
    {
        // Act
        IServiceProvider servicios = _factory.Services;

        // Assert
        servicios.GetService<IDbContextFactory<ContextoEmergencias>>().Should().BeNull();
        servicios.GetService<IRepositorioEmergencias>().Should().BeNull();
        servicios.GetService<IEnumerable<ICanalDeEnvio>>()!.Should().BeEmpty();
    }

    [Fact]
    public void ElEnsambladoDeLaWeb_NoDefineTiposDeEmergencias()
    {
        // Act
        List<string> tipos = typeof(Program).Assembly.GetTypes()
            .Where(t => (t.Namespace ?? string.Empty).Contains("Emergencias", StringComparison.OrdinalIgnoreCase))
            .Select(t => t.FullName ?? t.Name)
            .ToList();

        // Assert
        tipos.Should().BeEmpty();
    }
}
