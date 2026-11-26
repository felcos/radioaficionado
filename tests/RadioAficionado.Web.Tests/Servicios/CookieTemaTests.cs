using FluentAssertions;
using Microsoft.AspNetCore.Http;
using RadioAficionado.Web.Servicios;

namespace RadioAficionado.Web.Tests.Servicios;

/// <summary>
/// Tests de la cookie de tema: nunca se confia en su valor, siempre se valida contra el catalogo.
/// </summary>
public sealed class CookieTemaTests
{
    private static HttpRequest PeticionConCookie(string? valor)
    {
        DefaultHttpContext contexto = new();
        if (valor is not null)
        {
            contexto.Request.Headers.Cookie = "ra_tema=" + Uri.EscapeDataString(valor);
        }

        return contexto.Request;
    }

    [Theory]
    [InlineData("oscuro", "oscuro")]
    [InlineData("AUTOMATICO", "automatico")]
    [InlineData("daltonismo-claro", "daltonismo-claro")]
    public void Leer_ValorValido_LoDevuelveNormalizado(string cookie, string esperado)
    {
        // Act
        string resultado = CookieTema.Leer(PeticionConCookie(cookie));

        // Assert
        resultado.Should().Be(esperado);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tema-que-no-existe")]
    [InlineData("\"><script>alert(1)</script>")]
    [InlineData("oscuro;} body{display:none")]
    public void Leer_ValorAusenteOInvalido_DevuelveVacio(string? cookie)
    {
        // Act
        string resultado = CookieTema.Leer(PeticionConCookie(cookie));

        // Assert
        resultado.Should().BeEmpty();
    }

    [Fact]
    public void Escribir_ConPreferencia_CreaCookieLaxNoHttpOnly()
    {
        // Arrange
        DefaultHttpContext contexto = new();

        // Act
        CookieTema.Escribir(contexto.Response, "suave-oscuro", https: true);

        // Assert
        string cabecera = contexto.Response.Headers.SetCookie.ToString();
        cabecera.Should().Contain("ra_tema=suave-oscuro");
        cabecera.Should().Contain("samesite=lax");
        cabecera.Should().Contain("secure");
        cabecera.Should().NotContain("httponly");
    }

    [Fact]
    public void Escribir_PreferenciaVacia_BorraLaCookie()
    {
        // Arrange
        DefaultHttpContext contexto = new();

        // Act
        CookieTema.Escribir(contexto.Response, string.Empty, https: false);

        // Assert
        contexto.Response.Headers.SetCookie.ToString().Should().Contain("ra_tema=;");
    }
}
