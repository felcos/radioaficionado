using System.Net;
using FluentAssertions;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Tests.Cuenta;

namespace RadioAficionado.Web.Tests.Diseno;

/// <summary>Tarjetas de seccion (sustituyen al menu largo) y pasarela de datos solares (la CSP bloquea NOAA desde el navegador).</summary>
public sealed class SeccionesYDatosSolaresTests
{
    [Theory]
    [InlineData("campo")]
    [InlineData("viento")]
    [InlineData("flujo10")]
    [InlineData("manchas")]
    [InlineData("kp1min")]
    [InlineData("rayosx")]
    [InlineData("kp")]
    [InlineData("sfi")]
    [InlineData("alertas")]
    public void EsFuenteValida_FuenteDeLaListaCerrada_DevuelveVerdadero(string fuente)
    {
        // Arrange / Act
        bool valida = ProxyDatosSolares.EsFuenteValida(fuente);

        // Assert
        valida.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://evil.example/x.json")]
    [InlineData("../../etc/passwd")]
    [InlineData("KP")]
    public void EsFuenteValida_FuenteNoListada_DevuelveFalso(string? fuente)
    {
        // Arrange / Act
        bool valida = ProxyDatosSolares.EsFuenteValida(fuente);

        // Assert
        valida.Should().BeFalse();
    }

    [Fact]
    public async Task DatosSolares_FuenteDesconocida_Devuelve400SinSalirAInternet()
    {
        // Arrange
        using MundoCuenta mundo = new();
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/Utilidades/DatosSolares?fuente=http://evil.example/");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Secciones_Anonimo_MuestraTarjetasPublicasYNoLasDeCuenta()
    {
        // Arrange
        using MundoCuenta mundo = new();
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/Inicio/Secciones");
        string html = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("ra-tarjeta-seccion");
        html.Should().Contain("/Utilidades/Propagacion");
        html.Should().Contain("/Dxcc");
        html.Should().NotContain("/ApiKeys");
        html.Should().NotContain("/Admin");
    }

    [Fact]
    public async Task Portada_NoLlevaLaInsigniaEnElHeroYMuestraLasTarjetas()
    {
        // Arrange
        using MundoCuenta mundo = new();
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/");
        string html = await respuesta.Content.ReadAsStringAsync();

        // Assert
        html.Should().NotContain("ra-hero__insignia");
        html.Should().Contain("ra-tarjeta-seccion");
    }
}
