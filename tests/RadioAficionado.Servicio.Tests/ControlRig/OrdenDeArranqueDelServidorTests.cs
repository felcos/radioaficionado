using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// La liberacion de seguridad del PTT al arrancar solo cumple su promesa ("antes de aceptar ordenes") si los servicios alojados terminan su
/// <c>StartAsync</c> antes de que el servidor web empiece a escuchar. Esta prueba lo comprueba con el host real de ASP.NET (sin red util).
/// </summary>
public sealed class OrdenDeArranqueDelServidorTests
{
    private sealed class Sonda : IHostedService
    {
        private readonly IServer _servidor;

        public Sonda(IServer servidor)
        {
            _servidor = servidor;
        }

        public bool EscuchabaAlArrancar { get; private set; }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            // Antes de enlazar, Kestrel solo tiene la direccion pedida (puerto 0); despues tiene el puerto real asignado.
            IServerAddressesFeature? direcciones = _servidor.Features.Get<IServerAddressesFeature>();
            EscuchabaAlArrancar = direcciones is not null && direcciones.Addresses.Any(a => !a.EndsWith(":0", StringComparison.Ordinal));
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public async Task UnServicioAlojado_TerminaSuArranqueAntesDeQueElServidorEscuche()
    {
        // Arrange
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        Sonda? sonda = null;
        builder.Services.AddHostedService(sp =>
        {
            sonda = new Sonda(sp.GetRequiredService<IServer>());
            return sonda;
        });
        await using WebApplication app = builder.Build();

        // Act
        await app.StartAsync();
        string[] direccionesFinales = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.ToArray();
        await app.StopAsync();

        // Assert
        sonda.Should().NotBeNull();
        sonda!.EscuchabaAlArrancar.Should().BeFalse("el servicio alojado corre antes de que el servidor escuche");
        direccionesFinales.Should().OnlyContain(a => !a.EndsWith(":0", StringComparison.Ordinal), "tras arrancar el servidor ya tiene el puerto real");
    }
}
