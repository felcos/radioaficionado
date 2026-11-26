using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Servicio.Tests.Plataforma;

/// <summary>Crea servidores de prueba aislados (carpeta de datos temporal, base en memoria, sin tareas en segundo plano) con la proteccion de credencial local activada.</summary>
internal static class PlataformaFabrica
{
    internal static WebApplicationFactory<Program> Crear(WebApplicationFactory<Program> baseFabrica, string carpetaDatos, string modo = "exigir") =>
        baseFabrica.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ControlRig:CarpetaDatos", carpetaDatos);
            builder.UseSetting("Seguridad:CredencialLocal:Modo", modo);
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
                services.AddDbContext<ContextoRadioAficionado>(opciones => opciones.UseInMemoryDatabase("TestDbPlat_" + Guid.NewGuid().ToString("N")));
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
            });
        });

    internal static HttpRequestMessage Peticion(HttpMethod metodo, string ruta, string? sitio = "same-origin", string? credencial = null, HttpContent? contenido = null)
    {
        HttpRequestMessage p = new(metodo, ruta) { Content = contenido };
        if (sitio is not null)
        {
            p.Headers.TryAddWithoutValidation("Sec-Fetch-Site", sitio);
        }

        if (credencial is not null)
        {
            p.Headers.TryAddWithoutValidation("Authorization", "Bearer " + credencial);
        }

        return p;
    }
}
