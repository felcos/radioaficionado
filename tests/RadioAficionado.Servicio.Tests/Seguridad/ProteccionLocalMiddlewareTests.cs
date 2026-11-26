using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using RadioAficionado.Servicio.Seguridad;

namespace RadioAficionado.Servicio.Tests.Seguridad;

/// <summary>
/// Pruebas de la proteccion del Servicio local frente a reasignacion de DNS y secuestro de WebSocket entre sitios
/// (revision de seguridad de la Fase 4 del PRP control-rig-hamlib).
/// </summary>
public sealed class ProteccionLocalMiddlewareTests
{
    private static async Task<(int Estado, bool LlegoAlSiguiente)> EjecutarAsync(
        string host, string? origen = null, IConfiguration? configuracion = null)
    {
        bool llego = false;
        ProteccionLocalMiddleware middleware = new(_ =>
        {
            llego = true;
            return Task.CompletedTask;
        }, configuracion);

        DefaultHttpContext contexto = new();
        contexto.Request.Scheme = "http";
        contexto.Request.Host = HostString.FromUriComponent(host);
        if (origen is not null)
        {
            contexto.Request.Headers.Origin = origen;
        }

        contexto.Response.Body = new MemoryStream();
        await middleware.InvokeAsync(contexto);
        return (contexto.Response.StatusCode, llego);
    }

    [Theory]
    [InlineData("localhost:5200")]
    [InlineData("LOCALHOST:5200")]
    [InlineData("127.0.0.1:5200")]
    [InlineData("[::1]:5200")]
    public async Task InvokeAsync_HostLocal_DejaPasar(string host)
    {
        // Act
        (int estado, bool llego) = await EjecutarAsync(host);

        // Assert
        llego.Should().BeTrue();
        estado.Should().Be(StatusCodes.Status200OK);
    }

    [Theory]
    [InlineData("evil.example.com:5200")]
    [InlineData("localhost.evil.com:5200")]
    [InlineData("192.168.1.20:5200")]
    [InlineData("0.0.0.0:5200")]
    public async Task InvokeAsync_HostAjeno_ReasignacionDeDns_SeRechazaCon403(string host)
    {
        // Act
        (int estado, bool llego) = await EjecutarAsync(host);

        // Assert
        llego.Should().BeFalse();
        estado.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task InvokeAsync_SinOrigen_ClientesQueNoSonNavegador_DejaPasar()
    {
        // Act
        (int estado, bool llego) = await EjecutarAsync("localhost:5200");

        // Assert
        llego.Should().BeTrue();
        estado.Should().Be(StatusCodes.Status200OK);
    }

    [Theory]
    [InlineData("http://localhost:5200")]
    [InlineData("HTTP://LOCALHOST:5200")]
    public async Task InvokeAsync_OrigenIgualAlPropioServicio_DejaPasar(string origen)
    {
        // Act
        (int estado, bool llego) = await EjecutarAsync("localhost:5200", origen);

        // Assert
        llego.Should().BeTrue();
        estado.Should().Be(StatusCodes.Status200OK);
    }

    [Theory]
    [InlineData("http://evil.example.com")]
    [InlineData("https://evil.example.com:5200")]
    [InlineData("http://localhost:9999")]
    [InlineData("http://127.0.0.1:5200")]
    [InlineData("null")]
    [InlineData("no-es-una-url")]
    [InlineData("file://localhost")]
    public async Task InvokeAsync_OrigenDeOtraPagina_SecuestroDeWebSocket_SeRechazaCon403(string origen)
    {
        // Act
        (int estado, bool llego) = await EjecutarAsync("localhost:5200", origen);

        // Assert
        llego.Should().BeFalse();
        estado.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task InvokeAsync_HostAdicionalDeConfiguracion_DejaPasar()
    {
        // Arrange
        IConfiguration configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Seguridad:HostsPermitidos:0"] = "estacion.local" })
            .Build();

        // Act
        (int estado, bool llego) = await EjecutarAsync("estacion.local:5200", null, configuracion);

        // Assert
        llego.Should().BeTrue();
        estado.Should().Be(StatusCodes.Status200OK);
    }
}
