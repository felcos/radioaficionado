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
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Tests.Integracion;

/// <summary>
/// Fase 0 del PRP de control de radio: caracterizacion del registro de servicios del Servicio local.
/// Hallazgo: <see cref="ClienteRelaySignalR"/> necesita un <see cref="IControlRig"/> pero el Servicio no registra ninguno
/// (las pruebas existentes quitan todos los servicios hospedados y por eso no lo detectaban).
/// </summary>
[Trait("Category", "Integration")]
public sealed class ControlRigRegistroCaracterizacionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _fabrica;

    public ControlRigRegistroCaracterizacionTests(WebApplicationFactory<Program> fabrica)
    {
        _fabrica = fabrica;
    }

    [Fact]
    public void RegistroDeServicios_ClienteRelayNecesitaControlRig_ConsultaElRegistro()
    {
        // Arrange
        bool registradoControlRig = false;
        bool registradoRelay = false;

        WebApplicationFactory<Program> fabrica = _fabrica.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                registradoControlRig = services.Any(d => d.ServiceType == typeof(IControlRig));
                registradoRelay = services.Any(d => d.ImplementationType == typeof(ClienteRelaySignalR));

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
                services.AddDbContext<ContextoRadioAficionado>(o => o.UseInMemoryDatabase("TestDb_" + Guid.NewGuid().ToString("N")));
                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton(new Mock<IAudioPipeline>().Object);
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IHostedService>();
            });
        });

        // Act
        using HttpClient cliente = fabrica.CreateClient();

        // Assert: linea base de la Fase 0 = no habia IControlRig registrado. Tras la Fase 2 el Servicio registra un IControlRig
        // que delega en el perfil activo y el relay puede construirse.
        registradoRelay.Should().BeTrue();
        registradoControlRig.Should().BeTrue();
        using IServiceScope ambito = fabrica.Services.CreateScope();
        ambito.ServiceProvider.GetRequiredService<IControlRig>().Should().BeOfType<ControlRigActivo>();
        Action construirRelay = () => ActivatorUtilities.CreateInstance<ClienteRelaySignalR>(ambito.ServiceProvider);
        construirRelay.Should().NotThrow();
    }
}
