using FluentAssertions;
using Microsoft.AspNetCore.Http;
using RadioAficionado.Compartido.Seguridad;
using RadioAficionado.Servicio.Seguridad;

namespace RadioAficionado.Servicio.Tests.Seguridad;

/// <summary>M7 de la auditoria 2026-11-26: cabeceras de seguridad y CSP con nonce en el Servicio.</summary>
public sealed class CabecerasSeguridadMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_AnadeCspSinUnsafeInlineEnScriptsYFrameAncestorsNone()
    {
        // Arrange
        DefaultHttpContext contexto = new();
        bool siguienteInvocado = false;
        CabecerasSeguridadMiddleware middleware = new(_ =>
        {
            siguienteInvocado = true;
            return Task.CompletedTask;
        });

        // Act
        await middleware.InvokeAsync(contexto);

        // Assert
        string csp = contexto.Response.Headers["Content-Security-Policy"].ToString();
        string nonce = (string)contexto.Items[PoliticaCabecerasSeguridad.ClaveNonce]!;
        siguienteInvocado.Should().BeTrue();
        csp.Should().Contain($"script-src 'self' 'nonce-{nonce}'").And.Contain("frame-ancestors 'none'").And.Contain("object-src 'none'");
        csp.Split(';').Single(d => d.Trim().StartsWith("script-src", StringComparison.Ordinal)).Should().NotContain("unsafe-inline");
        csp.Should().Contain("https://*.basemaps.cartocdn.com");
    }

    [Fact]
    public async Task InvokeAsync_AnadeLasCabecerasFijas()
    {
        // Arrange
        DefaultHttpContext contexto = new();
        CabecerasSeguridadMiddleware middleware = new(_ => Task.CompletedTask);

        // Act
        await middleware.InvokeAsync(contexto);

        // Assert
        contexto.Response.Headers["X-Content-Type-Options"].ToString().Should().Be("nosniff");
        contexto.Response.Headers["X-Frame-Options"].ToString().Should().Be("DENY");
        contexto.Response.Headers["Referrer-Policy"].ToString().Should().NotBeNullOrWhiteSpace();
        contexto.Response.Headers["Permissions-Policy"].ToString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task InvokeAsync_DosPeticiones_TienenNonceDistinto()
    {
        // Arrange
        DefaultHttpContext a = new();
        DefaultHttpContext b = new();
        CabecerasSeguridadMiddleware middleware = new(_ => Task.CompletedTask);

        // Act
        await middleware.InvokeAsync(a);
        await middleware.InvokeAsync(b);

        // Assert
        a.Items[PoliticaCabecerasSeguridad.ClaveNonce].Should().NotBe(b.Items[PoliticaCabecerasSeguridad.ClaveNonce]);
    }
}
