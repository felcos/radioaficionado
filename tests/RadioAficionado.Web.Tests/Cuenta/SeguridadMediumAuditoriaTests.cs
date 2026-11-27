using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Identity;
using RadioAficionado.Compartido.Seguridad;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Hubs;
using RadioAficionado.Web.Middleware;

namespace RadioAficionado.Web.Tests.Cuenta;

/// <summary>Regresiones de los hallazgos MEDIUM M4, M7, M13 y M14 de la auditoria de seguridad 2026-11-26.</summary>
public sealed class SeguridadMediumAuditoriaTests
{
    // ---------------------------------------------------------------- M7 cabeceras

    [Fact]
    public async Task CabecerasSeguridad_LaPaginaLlevaCspConNonceSinUnsafeInlineEnScripts()
    {
        // Arrange
        using MundoCuenta mundo = new();
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/");
        string html = await respuesta.Content.ReadAsStringAsync();
        string csp = respuesta.Headers.GetValues("Content-Security-Policy").Single();

        // Assert
        string scriptSrc = csp.Split(';').Select(d => d.Trim()).Single(d => d.StartsWith("script-src", StringComparison.Ordinal));
        scriptSrc.Should().NotContain("unsafe-inline");
        csp.Should().Contain("frame-ancestors 'none'");
        respuesta.Headers.GetValues("X-Content-Type-Options").Single().Should().Be("nosniff");
        respuesta.Headers.GetValues("X-Frame-Options").Single().Should().Be("DENY");
        respuesta.Headers.Contains("Referrer-Policy").Should().BeTrue();
        respuesta.Headers.Contains("Permissions-Policy").Should().BeTrue();
        string nonce = Regex.Match(scriptSrc, "'nonce-([^']+)'").Groups[1].Value;
        nonce.Should().NotBeNullOrWhiteSpace();
        html.Should().Contain("nonce=\"" + nonce + "\"");
    }

    [Fact]
    public async Task CabecerasSeguridad_TodoScriptEnLineaEjecutableDeLaPaginaLlevaElNonce()
    {
        // Arrange
        using MundoCuenta mundo = new();
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        string html = await MundoCuenta.PedirAsync(cliente, "/Cuenta/Registrar");

        // Assert
        IEnumerable<string> enLinea = Regex.Matches(html, "<script(?<atributos>[^>]*)>", RegexOptions.IgnoreCase)
            .Select(m => m.Groups["atributos"].Value)
            .Where(a => !a.Contains("src=", StringComparison.OrdinalIgnoreCase) && !a.Contains("application/json", StringComparison.OrdinalIgnoreCase));
        enLinea.Should().NotBeEmpty().And.OnlyContain(a => a.Contains("nonce=", StringComparison.Ordinal), "con CSP sin unsafe-inline un script sin nonce no se ejecuta");
    }

    [Fact]
    public void ConstruirCsp_SinNonce_Lanza()
    {
        // Act
        Action accion = () => PoliticaCabecerasSeguridad.ConstruirCsp(" ");

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void GenerarNonce_DosLlamadas_SonDistintas()
    {
        // Act
        string a = PoliticaCabecerasSeguridad.GenerarNonce();
        string b = PoliticaCabecerasSeguridad.GenerarNonce();

        // Assert
        a.Should().NotBe(b);
    }

    // ---------------------------------------------------------------- M13 registro

    [Fact]
    public async Task Registrar_MasAltasPorIpQueElLimite_DevuelveElLimiteYNoCreaLaCuenta()
    {
        // Arrange
        using MundoCuenta mundo = new();
        HttpStatusCode ultimo = HttpStatusCode.OK;

        // Act
        for (int i = 0; i <= CuentaController.MaximoRegistrosPorIpYHora; i++)
        {
            using HttpClient cliente = mundo.ClienteConCookies();
            (ultimo, _, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/Registrar", "/Cuenta/Registrar", Formulario("EA1L" + i));
        }

        UsuarioRadio? excedido = await mundo.LeerUsuarioAsync("EA1L" + CuentaController.MaximoRegistrosPorIpYHora);

        // Assert
        ultimo.Should().Be(HttpStatusCode.TooManyRequests);
        excedido.Should().BeNull();
    }

    [Fact]
    public async Task Registrar_CuentaNueva_QuedaConElIndicativoSinVerificarYEntraSinConfirmarCorreo()
    {
        // Arrange
        using MundoCuenta mundo = new();
        using HttpClient cliente = mundo.ClienteConCookies();

        // Act
        (HttpStatusCode estado, _, _) = await MundoCuenta.EnviarFormularioAsync(cliente, "/Cuenta/Registrar", "/Cuenta/Registrar", Formulario("EA1V01"));
        UsuarioRadio? usuario = await mundo.LeerUsuarioAsync("EA1V01");
        IList<Claim> claims;
        using (IServiceScope ambito = mundo.Services.CreateScope())
        {
            claims = await ambito.ServiceProvider.GetRequiredService<UserManager<UsuarioRadio>>().GetClaimsAsync(usuario!);
        }

        // Assert
        estado.Should().Be(HttpStatusCode.Redirect);
        claims.Should().Contain(c => c.Type == ClaimsCuenta.IndicativoVerificado && c.Value == ClaimsCuenta.ValorNo);
    }

    [Theory]
    [InlineData("no", false)]
    [InlineData("si", true)]
    [InlineData(null, false)]
    public void EsIndicativoVerificado_SoloConElClaimExplicitoSi(string? valor, bool esperado)
    {
        // Arrange
        List<Claim> claims = valor is null ? [] : [new Claim(ClaimsCuenta.IndicativoVerificado, valor)];
        ClaimsPrincipal usuario = new(new ClaimsIdentity(claims, "Prueba"));

        // Act
        bool verificado = ClaimsCuenta.EsIndicativoVerificado(usuario);

        // Assert
        verificado.Should().Be(esperado);
    }

    // ---------------------------------------------------------------- M14 origen del hub

    [Theory]
    [InlineData(null, "ham.felcos.es", true)]
    [InlineData("https://ham.felcos.es", "ham.felcos.es", true)]
    [InlineData("https://otra-app.felcos.es", "ham.felcos.es", false)]
    [InlineData("https://evil.example", "ham.felcos.es", false)]
    [InlineData("no-es-una-uri", "ham.felcos.es", false)]
    public void ComprobadorOrigenHub_SegunElOrigen(string? origen, string host, bool esperado)
    {
        // Arrange
        DefaultHttpContext http = new();
        http.Request.Host = new HostString(host);
        if (origen is not null)
        {
            http.Request.Headers.Origin = origen;
        }

        // Act
        bool permitido = ComprobadorOrigenHub.Permitido(http);

        // Assert
        permitido.Should().Be(esperado);
    }

    // ---------------------------------------------------------------- M4 proxies y limitador

    [Fact]
    public void ProxiesReenviados_PorDefecto_SoloConfiaEnLoopback()
    {
        // Arrange
        ForwardedHeadersOptions opciones = new();
        IConfiguration configuracion = new ConfigurationBuilder().Build();

        // Act
        ProxiesReenviados.Configurar(opciones, configuracion);

        // Assert
        opciones.KnownProxies.Should().BeEquivalentTo([IPAddress.Loopback, IPAddress.IPv6Loopback]);
        opciones.KnownIPNetworks.Should().BeEmpty();
        // M3 (auditoria 2026-11-27): tambien X-Forwarded-Proto.
        opciones.ForwardedHeaders.Should().Be(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);
        opciones.ForwardLimit.Should().Be(1);
    }

    [Fact]
    public void ProxiesReenviados_ConConfiguracion_AnadeSoloIpValidas()
    {
        // Arrange
        ForwardedHeadersOptions opciones = new();
        IConfiguration configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Proxy:Confiables:0"] = "10.0.0.5",
            ["Proxy:Confiables:1"] = "no-es-ip",
            ["Proxy:Confiables:2"] = " "
        }).Build();

        // Act
        ProxiesReenviados.Configurar(opciones, configuracion);

        // Assert
        opciones.KnownProxies.Should().Contain(IPAddress.Parse("10.0.0.5")).And.HaveCount(3);
    }

    [Fact]
    public void ObtenerClaveUsuario_Autenticado_UsaElUsuarioYNoLaIp()
    {
        // Arrange
        DefaultHttpContext http = new();
        http.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "usuario-1")], "Prueba"));

        // Act
        string clave = RateLimitingMiddleware.ObtenerClaveUsuario(http);

        // Assert
        clave.Should().Be("u:usuario-1");
    }

    [Fact]
    public void ObtenerClaveUsuario_Anonimo_UsaLaIp()
    {
        // Arrange
        DefaultHttpContext http = new();
        http.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");

        // Act
        string clave = RateLimitingMiddleware.ObtenerClaveUsuario(http);

        // Assert
        clave.Should().Be("ip:203.0.113.9");
    }

    private static Dictionary<string, string> Formulario(string indicativo) => new()
    {
        ["Indicativo"] = indicativo,
        ["Nombre"] = "Prueba",
        ["Email"] = indicativo.ToLowerInvariant() + "@ejemplo.test",
        ["Contrasena"] = MundoCuenta.Contrasena,
        ["ConfirmarContrasena"] = MundoCuenta.Contrasena
    };
}
