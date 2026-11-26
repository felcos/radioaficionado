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
/// Comprobaciones de salud del Servicio: /health (lo usa el Lanzador), /health/live y /health/ready, con cuerpo minimo sin detalles.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SaludIntegracionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _fabrica;

    public SaludIntegracionTests(WebApplicationFactory<Program> fabrica)
    {
        _fabrica = fabrica;
    }

    private HttpClient CrearCliente(bool baseDeDatosCaida = false)
    {
        return _fabrica.WithWebHostBuilder(builder =>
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

                if (baseDeDatosCaida)
                {
                    // Un puerto cerrado en loopback: la conexion falla de inmediato, con una cadena que NO debe filtrarse.
                    services.AddDbContext<ContextoRadioAficionado>(opciones =>
                        opciones.UseSqlite("Data Source=Z:\\ruta-inexistente-secreta\\no-existe.db;Mode=ReadOnly"));
                }
                else
                {
                    services.AddDbContext<ContextoRadioAficionado>(opciones =>
                        opciones.UseInMemoryDatabase("TestDbSalud_" + Guid.NewGuid().ToString("N")));
                }

                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton(new Mock<IAudioPipeline>().Object);
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IControlRotador>();
                services.AddSingleton(new Mock<IControlRotador>().Object);
                services.RemoveAll<IHostedService>();
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    [Fact]
    public async Task Health_ConBaseDeDatosDisponible_DevuelveOkConCuerpoMinimo()
    {
        // Arrange
        HttpClient cliente = CrearCliente();

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/health");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await respuesta.Content.ReadAsStringAsync()).Should().BeOneOf("Healthy", "Degraded");
    }

    [Fact]
    public async Task HealthLive_SiempreResponde200()
    {
        // Arrange
        HttpClient cliente = CrearCliente();

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/health/live");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await respuesta.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task HealthReady_ConServiciosOpcionalesCaidos_EsDegradedPeroNoFalla()
    {
        // Arrange: en las pruebas no hay radio conectado ni relay, asi que el resultado es Healthy o Degraded, nunca 503.
        HttpClient cliente = CrearCliente();

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/health/ready");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await respuesta.Content.ReadAsStringAsync()).Should().BeOneOf("Healthy", "Degraded");
    }

    [Fact]
    public async Task HealthReady_ConBaseDeDatosCaida_Devuelve503SinFiltrarRutasNiCadenas()
    {
        // Arrange
        HttpClient cliente = CrearCliente(baseDeDatosCaida: true);

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/health/ready");
        string cuerpo = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        cuerpo.Should().Be("Unhealthy");
        cuerpo.Should().NotContain("ruta-inexistente").And.NotContain("Data Source");
    }
}
