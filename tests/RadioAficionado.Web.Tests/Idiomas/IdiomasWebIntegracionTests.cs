using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RadioAficionado.Web.Tests.Idiomas;

/// <summary>
/// Integracion de la internacionalizacion de la Web publica (PRP i18n-web) con la aplicacion real arrancada en
/// memoria. La cadena de conexion es ficticia: las paginas probadas no consultan la base de datos.
/// </summary>
[Trait("Category", "Integration")]
public sealed class IdiomasWebIntegracionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public IdiomasWebIntegracionTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    private HttpClient Crear()
    {
        return _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:RadioAficionado", "Host=127.0.0.1;Port=1;Database=prueba;Username=prueba;Timeout=1");
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
    }

    private static async Task<string> PedirAsync(HttpClient cliente, string ruta, string? idioma = null, string? cookie = null)
    {
        using HttpRequestMessage peticion = new(HttpMethod.Get, ruta);
        if (idioma is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Accept-Language", idioma);
        }

        if (cookie is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Cookie", cookie);
        }

        using HttpResponseMessage respuesta = await cliente.SendAsync(peticion);
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK, ruta);
        return await respuesta.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Landing_SinEleccion_SaleEnEspanolConLangEs()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, "/");

        // Assert
        html.Should().Contain("<html lang=\"es\"");
        html.Should().Contain("Crear Cuenta Gratis");
        html.Should().Contain("/i18n/es.js").And.Contain("/i18n/ra-i18n.js");
    }

    [Fact]
    public async Task Landing_NavegadorEnIngles_SaleEnIngles()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, "/", idioma: "en-GB,en;q=0.8");

        // Assert
        html.Should().Contain("<html lang=\"en\"");
        html.Should().Contain("Create a free account");
        html.Should().NotContain("Crear Cuenta Gratis");
    }

    [Fact]
    public async Task Landing_CookieEnIngles_GanaAlNavegadorEnEspanol()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, "/", idioma: "es-ES", cookie: ".AspNetCore.Culture=c%3Den%7Cuic%3Den");

        // Assert
        html.Should().Contain("<html lang=\"en\"");
    }

    [Fact]
    public async Task Cabecera_LlevaElSelectorDeIdiomaConCadaIdiomaEnSuPropioIdioma()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, "/");

        // Assert
        html.Should().Contain("ra-selector-idioma-cabecera").And.Contain("ra-selector-idioma-pie");
        html.Should().Contain("English").And.Contain("lang=\"en\"");
        html.Should().NotContain("value=\"pt\"");
    }

    [Fact]
    public async Task Formulario_ValidacionEnIngles_NoMuestraClaves()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, "/Cuenta/Registrar", cookie: ".AspNetCore.Culture=c%3Den%7Cuic%3Den");

        // Assert
        html.Should().Contain("Create").And.Contain("account");
        html.Should().NotContain("Cuenta_Registrar_");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Utilidades/Herramientas")]
    [InlineData("/Utilidades/Espectro")]
    [InlineData("/Utilidades/Propagacion")]
    [InlineData("/Utilidades/Satelites")]
    [InlineData("/Cuenta/IniciarSesion")]
    [InlineData("/Cuenta/Registrar")]
    [InlineData("/Inicio/Privacy")]
    [InlineData("/Inicio/Acerca")]
    public async Task PaginasPublicas_EnIngles_NoMuestranClavesTecnicas(string ruta)
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, ruta, cookie: ".AspNetCore.Culture=c%3Den%7Cuic%3Den");

        // Assert
        System.Text.RegularExpressions.Regex.IsMatch(html, @"\b(Shared|Inicio|Utilidades|Cuenta|Logbook|Foro|Operadores|ApiKeys)_[A-Z][A-Za-z0-9]+_[A-Za-z0-9]+\b")
            .Should().BeFalse($"{ruta} no debe mostrar claves de recurso");
    }

    [Fact]
    public async Task PaginaEnIdiomaRegistradoSinTextos_CaeAlEspanol()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, "/", cookie: ".AspNetCore.Culture=c%3Dpt%7Cuic%3Dpt");

        // Assert
        html.Should().Contain("<html lang=\"pt\"");
        html.Should().Contain("Crear Cuenta Gratis");
    }

    [Fact]
    public async Task DiccionarioDeScripts_DeLaWeb_SirveElIdiomaPedido()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string script = await PedirAsync(cliente, "/i18n/en.js");

        // Assert
        script.Should().StartWith("window.RA_I18N=");
        script.Should().Contain("Command sent: {comando}");
    }

    [Fact]
    public async Task DiccionarioDeScripts_IdiomaInexistente_Devuelve404()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        using HttpResponseMessage respuesta = await cliente.GetAsync("/i18n/zz.js");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CambiarIdioma_SinTokenAntiforgery_SeRechaza()
    {
        // Arrange
        using HttpClient cliente = Crear();
        using FormUrlEncodedContent contenido = new(new Dictionary<string, string> { ["codigo"] = "en" });

        // Act
        using HttpResponseMessage respuesta = await cliente.PostAsync("/idioma/establecer", contenido);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
