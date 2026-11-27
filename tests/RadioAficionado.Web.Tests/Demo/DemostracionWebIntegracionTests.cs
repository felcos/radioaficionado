using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RadioAficionado.Web.Tests.Demo;

/// <summary>
/// Integracion de la demostracion de la Web publica con la aplicacion real arrancada en memoria. La cadena de conexion es ficticia
/// (puerto 1): si algun visitante anonimo llegase a la base de datos, la pagina fallaria. Asi se comprueba que la demostracion
/// no pasa por la base de datos y que el banner se ve en cada pagina con datos simulados.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DemostracionWebIntegracionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public DemostracionWebIntegracionTests(WebApplicationFactory<Program> factory)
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

    private static async Task<string> PedirAsync(HttpClient cliente, string ruta, string idioma = "es")
    {
        using HttpRequestMessage peticion = new(HttpMethod.Get, ruta);
        peticion.Headers.TryAddWithoutValidation("Accept-Language", idioma);
        using HttpResponseMessage respuesta = await cliente.SendAsync(peticion);
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK, ruta);
        return await respuesta.Content.ReadAsStringAsync();
    }

    [Theory]
    [InlineData("/Operacion")]
    [InlineData("/Logbook")]
    [InlineData("/Logbook/Mapa")]
    [InlineData("/Estadisticas")]
    public async Task PaginaPrincipal_Anonimo_MuestraElBannerDeDatosDeDemostracion(string ruta)
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, ruta);

        // Assert
        html.Should().Contain("data-demo-banner=\"true\"");
        html.Should().Contain("Datos de demostraci");
    }

    [Fact]
    public async Task PaginaPrincipal_AnonimoEnIngles_MuestraElBannerEnIngles()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, "/Operacion", "en");

        // Assert
        html.Should().Contain("Demo data");
        html.Should().Contain("Read-only view of the station");
    }

    [Fact]
    public async Task Operacion_Anonimo_IncluyeWaterfallScriptYSelectorDeEscenarios()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, "/Operacion");

        // Assert
        html.Should().Contain("id=\"opd-waterfall\"");
        html.Should().Contain("/js/operacionDemo.js");
        html.Should().Contain("value=\"ft4-concurso\"");
    }

    [Fact]
    public async Task OperacionDatosDemo_Anonimo_DevuelveJsonSinBaseDeDatos()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string json = await PedirAsync(cliente, "/Operacion/DatosDemo?escenario=primer-contacto&periodos=2");

        // Assert
        json.Should().Contain("\"simulado\":true");
        json.Should().Contain("primer-contacto");
    }

    [Fact]
    public async Task EstadisticasDatosBandas_Anonimo_DevuelveCifrasDeDemostracion()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string json = await PedirAsync(cliente, "/Estadisticas/DatosBandas");

        // Assert
        json.Should().Contain("\"cantidades\"");
        json.Should().NotContain("\"cantidades\":[]");
    }

    [Fact]
    public async Task MapaDatos_Anonimo_DevuelveMarcadoresDeDemostracion()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string json = await PedirAsync(cliente, "/Logbook/MapaDatos");

        // Assert
        json.Should().Contain("\"latitud\"");
    }

    [Fact]
    public async Task Layout_EnlazaLaSeccionOperacionEnLaNavegacion()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await PedirAsync(cliente, "/");

        // Assert
        html.Should().Contain("href=\"/Operacion\"");
    }
}
