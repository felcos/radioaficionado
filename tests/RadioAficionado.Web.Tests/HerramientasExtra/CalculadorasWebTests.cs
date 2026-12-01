using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Tests.Idiomas;

namespace RadioAficionado.Web.Tests.HerramientasExtra;

/// <summary>
/// Calculadoras publicas de la Web (PRP herramientas-extra): API anonima con el motor unico de Dominio, errores 400 con campo y motivo,
/// pagina en es y en sin claves tecnicas, y recursos con paridad. La Web NO ofrece memorias ni herramientas externas (ADR-007).
/// </summary>
[Trait("Category", "Integration")]
public sealed class CalculadorasWebTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public CalculadorasWebTests(WebApplicationFactory<Program> factory)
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

    private static StringContent Json(object cuerpo) => new(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/json");

    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = RutasRepositorio.De("src", "RadioAficionado.Web", "Resources", $"RecursoCalculadorasWeb.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
    }

    [Fact]
    public async Task Api_Tipos_EsAnonimaYDevuelveLosCatorceTipos()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        using HttpResponseMessage r = await cliente.GetAsync("/api/calculadoras/calc/tipos");
        JsonElement j = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        j.GetProperty("tipos").GetArrayLength().Should().Be(14);
        j.GetProperty("cables").GetArrayLength().Should().BeGreaterThanOrEqualTo(5);
    }

    [Fact]
    public async Task Api_Dipolo_DevuelveLaMismaLongitudQueElMotorDeDominio()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        using HttpResponseMessage r = await cliente.PostAsync("/api/calculadoras/calc/dipolo", Json(new { entradas = new Dictionary<string, string> { ["frecuenciaMhz"] = "7.1", ["factor"] = "0.95" } }));
        JsonElement j = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        j.GetProperty("valores").EnumerateArray().First(v => v.GetProperty("clave").GetString() == "LongitudTotal").GetProperty("valor").GetDouble().Should().BeApproximately(20.0565, 0.001);
        j.GetProperty("formulas").GetArrayLength().Should().BeGreaterThan(0);
    }

    [Theory]
    [InlineData("dipolo", "0")]
    [InlineData("dipolo", "-5")]
    public async Task Api_FrecuenciaNoPositiva_Devuelve400ConCampoYMotivo(string tipo, string frecuencia)
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        using HttpResponseMessage r = await cliente.PostAsync("/api/calculadoras/calc/" + tipo, Json(new { entradas = new Dictionary<string, string> { ["frecuenciaMhz"] = frecuencia } }));
        JsonElement j = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        j.GetProperty("campo").GetString().Should().Be("frecuenciaMhz");
        j.GetProperty("codigoMensaje").GetString().Should().Be("Calc_Err_FrecuenciaInvalida");
    }

    [Fact]
    public async Task Api_PerdidaDeLineaConRoe_DaLaPotenciaEnAntena()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        using HttpResponseMessage r = await cliente.PostAsync("/api/calculadoras/calc/perdida-linea", Json(new
        {
            entradas = new Dictionary<string, string> { ["cable"] = "RG-58", ["longitudMetros"] = "30.48", ["frecuenciaMhz"] = "100", ["roe"] = "3", ["potenciaEntradaVatios"] = "100" },
        }));
        JsonElement j = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement perdida = j.GetProperty("valores").EnumerateArray().First(v => v.GetProperty("clave").GetString() == "PerdidaAdaptada");
        perdida.GetProperty("valor").GetDouble().Should().BeApproximately(4.9, 0.01);
    }

    [Fact]
    public async Task Api_LaWebNoOfreceMemoriasNiHerramientasExternas()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        using HttpResponseMessage memorias = await cliente.GetAsync("/api/herramientas/memorias");
        using HttpResponseMessage externas = await cliente.GetAsync("/api/herramientas/externas/estado");

        // Assert
        memorias.StatusCode.Should().Be(HttpStatusCode.NotFound);
        externas.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("es", "Calculadoras de antena y línea de transmisión")]
    [InlineData("en", "Antenna and transmission line calculators")]
    public async Task Pagina_SaleEnElIdiomaPedidoSinClavesTecnicas(string idioma, string titulo)
    {
        // Arrange
        using HttpClient cliente = Crear();
        using HttpRequestMessage peticion = new(HttpMethod.Get, "/Utilidades/Calculadoras");
        peticion.Headers.TryAddWithoutValidation("Accept-Language", idioma);

        // Act
        using HttpResponseMessage r = await cliente.SendAsync(peticion);
        string html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain(titulo);
        html.Should().Contain("id=\"hx-textos\"").And.Contain("data-api=\"/api/calculadoras/\"");
        html.Should().NotContain("hx-btn-guardar", "la Web publica no guarda calculos");
        Regex.IsMatch(html.Split("id=\"hx-textos\"")[0], @">HX_[A-Za-z_]+<").Should().BeFalse();
    }

    [Fact]
    public async Task Navegacion_LasTarjetasDeSeccionIncluyenElEnlaceALasCalculadoras()
    {
        // Arrange
        using HttpClient cliente = Crear();

        // Act
        string html = await (await cliente.GetAsync("/Inicio/Secciones")).Content.ReadAsStringAsync();

        // Assert
        html.Should().Contain("/Utilidades/Calculadoras");
    }

    [Fact]
    public void Recursos_ParidadEsEnConLasClavesDelScriptYSinVacios()
    {
        // Act
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Assert
        en.Keys.Should().BeEquivalentTo(es.Keys);
        ClavesCalculadorasWeb.Todas.Should().BeEquivalentTo(es.Keys);
        es.Values.Concat(en.Values).Should().OnlyContain(v => !string.IsNullOrWhiteSpace(v));
    }

    [Fact]
    public void Scripts_DeLaWebSonIgualesALosDelServicioLocal()
    {
        // Act / Assert
        foreach (string script in new[] { "hxComun.js", "calculadoras.js" })
        {
            File.ReadAllText(RutasRepositorio.De("src", "RadioAficionado.Web", "wwwroot", "js", script))
                .Should().Be(File.ReadAllText(RutasRepositorio.De("src", "RadioAficionado.Servicio", "wwwroot", "js", script)), "no deben divergir (ver DEUDA.md)");
        }

        File.ReadAllText(RutasRepositorio.De("src", "RadioAficionado.Web", "wwwroot", "css", "herramientasExtra.css"))
            .Should().Be(File.ReadAllText(RutasRepositorio.De("src", "RadioAficionado.Servicio", "wwwroot", "css", "herramientasExtra.css")));
    }
}
