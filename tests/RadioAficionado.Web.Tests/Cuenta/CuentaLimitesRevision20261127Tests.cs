using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace RadioAficionado.Web.Tests.Cuenta;

/// <summary>Pone la IP remota de la peticion a partir de la cabecera <c>X-Test-Ip</c> (TestServer no tiene IP de cliente).</summary>
public sealed class FiltroIpDePrueba : IStartupFilter
{
    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> siguiente)
    {
        return app =>
        {
            app.Use(async (contexto, continuar) =>
            {
                if (contexto.Request.Headers.TryGetValue("X-Test-Ip", out Microsoft.Extensions.Primitives.StringValues ip) && IPAddress.TryParse(ip.ToString(), out IPAddress? direccion))
                {
                    contexto.Connection.RemoteIpAddress = direccion;
                }

                await continuar();
            });
            siguiente(app);
        };
    }
}

/// <summary>M2 de la revision 2026-11-27: los limites de la cuenta no se pueden usar como arma y el login se limita por IP entre todas las cuentas.</summary>
[Trait("Category", "Integration")]
public sealed class CuentaLimitesRevision20261127Tests
{
    private static WebApplicationFactory<Program> ConIpsDePrueba(MundoCuenta mundo) => mundo.WithWebHostBuilder(b =>
    {
        b.UseSetting("RateLimiting:CuentaMaximoPorMinuto", "10000");
        b.ConfigureServices(s => s.AddTransient<IStartupFilter, FiltroIpDePrueba>());
    });

    private static HttpClient Cliente(WebApplicationFactory<Program> fabrica, string ip)
    {
        HttpClient cliente = fabrica.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true, BaseAddress = new Uri("https://localhost") });
        cliente.DefaultRequestHeaders.Add("X-Test-Ip", ip);
        return cliente;
    }

    [Fact]
    public async Task Login_MuchosIntentosDesdeUnaIp_BloqueanTambienLaContrasenaCorrecta()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea3ipx");
        using WebApplicationFactory<Program> fabrica = ConIpsDePrueba(mundo);
        using HttpClient atacante = Cliente(fabrica, "198.51.100.9");
        for (int i = 0; i < CuentaControllerLimites.MaximoLoginsPorIp; i++)
        {
            await MundoCuenta.IniciarSesionAsync(atacante, "relleno" + i + "@ejemplo.test", "mala");
        }

        // Act
        bool conPasswordCorrecta = await MundoCuenta.IniciarSesionAsync(atacante, "ea3ipx@ejemplo.test");

        // Assert
        conPasswordCorrecta.Should().BeFalse("pasado el limite por IP ni la contrasena buena entra desde esa IP");
    }

    [Fact]
    public async Task Login_OtraIp_NoSeVeAfectadaPorElLimiteDelAtacante()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea3ipy");
        using WebApplicationFactory<Program> fabrica = ConIpsDePrueba(mundo);
        using HttpClient atacante = Cliente(fabrica, "198.51.100.10");
        for (int i = 0; i < CuentaControllerLimites.MaximoLoginsPorIp + 2; i++)
        {
            await MundoCuenta.IniciarSesionAsync(atacante, "relleno" + i + "@ejemplo.test", "mala");
        }

        using HttpClient legitimo = Cliente(fabrica, "203.0.113.20");

        // Act
        bool entra = await MundoCuenta.IniciarSesionAsync(legitimo, "ea3ipy@ejemplo.test");

        // Assert
        entra.Should().BeTrue();
    }

    [Fact]
    public async Task Restablecer_TerceroAgotaSuCuotaDeOrigen_PeroLaVictimaSigueRecibiendoSuEnlace()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea3vic");
        using WebApplicationFactory<Program> fabrica = ConIpsDePrueba(mundo);
        using HttpClient atacante = Cliente(fabrica, "198.51.100.30");
        using HttpClient victima = Cliente(fabrica, "203.0.113.31");
        Dictionary<string, string> campos = new() { ["Email"] = "ea3vic@ejemplo.test" };
        for (int i = 0; i < 6; i++)
        {
            await MundoCuenta.EnviarFormularioAsync(atacante, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena", campos);
        }

        int antes = mundo.Correo.Mensajes.Count(m => m.Destinatario == "ea3vic@ejemplo.test");

        // Act
        await MundoCuenta.EnviarFormularioAsync(victima, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena", campos);
        int despues = mundo.Correo.Mensajes.Count(m => m.Destinatario == "ea3vic@ejemplo.test");

        // Assert
        antes.Should().BeLessThan(6, "el atacante topa con su cuota de origen");
        despues.Should().Be(antes + 1, "la victima, desde su propia IP, conserva su cuota");
    }

    [Fact]
    public async Task Restablecer_UnMismoOrigenInsistiendo_NoEnviaMasDeLaCuotaPorOrigen()
    {
        // Arrange
        using MundoCuenta mundo = new();
        await mundo.CrearUsuarioAsync("ea3ins");
        using WebApplicationFactory<Program> fabrica = ConIpsDePrueba(mundo);
        using HttpClient cliente = Cliente(fabrica, "198.51.100.40");
        Dictionary<string, string> campos = new() { ["Email"] = "ea3ins@ejemplo.test" };

        // Act
        for (int i = 0; i < 8; i++)
        {
            await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/OlvideContrasena", "/Cuenta/OlvideContrasena", campos);
        }

        // Assert
        mundo.Correo.Mensajes.Count(m => m.Destinatario == "ea3ins@ejemplo.test").Should().Be(new RadioAficionado.Web.Servicios.Mensajeria.OpcionesCorreo().MaximoPorUsuarioYHora);
    }
}

/// <summary>Constantes del controlador de cuenta usadas por las pruebas.</summary>
internal static class CuentaControllerLimites
{
    public const int MaximoLoginsPorIp = RadioAficionado.Web.Controllers.CuentaController.MaximoLoginsPorIp;
}
