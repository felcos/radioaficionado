using System.Globalization;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Idiomas;

namespace RadioAficionado.Web.Tests.Idiomas;

/// <summary>
/// Prueba la configuracion real de localizacion de la Web (cookie, navegador, espanol por defecto, respaldo y
/// correccion de cookies) con un servidor de prueba minimo, sin base de datos.
/// </summary>
public sealed class LocalizacionWebHostTests : IAsyncLifetime
{
    private WebApplication? _aplicacion;
    private HttpClient? _cliente;

    public async Task InitializeAsync()
    {
        _aplicacion = await CrearAplicacionAsync(null);
        _cliente = _aplicacion.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        _cliente?.Dispose();
        if (_aplicacion is not null)
        {
            await _aplicacion.DisposeAsync();
        }
    }

    private static async Task<WebApplication> CrearAplicacionAsync(RegistroIdiomas? registroPersonalizado)
    {
        WebApplicationBuilder constructor = WebApplication.CreateBuilder();
        constructor.WebHost.UseTestServer();
        constructor.Services.AgregarLocalizacionWeb(esDesarrollo: false, constructor.Configuration);
        if (registroPersonalizado is not null)
        {
            constructor.Services.AddSingleton(registroPersonalizado);
        }

        WebApplication aplicacion = constructor.Build();
        aplicacion.UsarLocalizacionWeb();
        aplicacion.MapGet("/texto", (IStringLocalizer<RecursoWeb> l) => l["Shared_Layout_Inicio"].Value);
        aplicacion.MapGet("/cultura", () => CultureInfo.CurrentUICulture.Name);
        aplicacion.MapGet("/validacion", (IStringLocalizer<RecursoWeb> l) => l["El título es obligatorio."].Value);
        await aplicacion.StartAsync();
        return aplicacion;
    }

    private async Task<string> PedirAsync(string ruta, string? cabeceraIdioma = null, string? cookie = null)
    {
        using HttpRequestMessage peticion = new(HttpMethod.Get, ruta);
        if (cabeceraIdioma is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Accept-Language", cabeceraIdioma);
        }

        if (cookie is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Cookie", cookie);
        }

        using HttpResponseMessage respuesta = await _cliente!.SendAsync(peticion);
        return await respuesta.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task SinCookieNiCabecera_UsaEspanol()
    {
        // Act
        string texto = await PedirAsync("/texto");

        // Assert
        texto.Should().Be("Inicio");
    }

    [Fact]
    public async Task NavegadorPideIngles_ComoNoHayEleccion_VeIngles()
    {
        // Act
        string texto = await PedirAsync("/texto", cabeceraIdioma: "en-US,en;q=0.9,es;q=0.8");

        // Assert
        texto.Should().Be("Home");
    }

    [Fact]
    public async Task NavegadorPideFrances_IdiomaNoDisponible_UsaEspanol()
    {
        // Act
        string texto = await PedirAsync("/texto", cabeceraIdioma: "fr-FR,fr;q=0.9");

        // Assert
        texto.Should().Be("Inicio");
    }

    [Fact]
    public async Task CookieDeIdioma_TienePrioridadSobreElNavegador()
    {
        // Act
        string texto = await PedirAsync("/texto", cabeceraIdioma: "es", cookie: ".AspNetCore.Culture=c%3Den%7Cuic%3Den");

        // Assert
        texto.Should().Be("Home");
    }

    [Fact]
    public async Task CookieConIdiomaNoSoportado_UsaEspanolYCorrigeLaCookie()
    {
        // Arrange
        using HttpRequestMessage peticion = new(HttpMethod.Get, "/texto");
        peticion.Headers.TryAddWithoutValidation("Cookie", ".AspNetCore.Culture=c%3Dfr%7Cuic%3Dfr");

        // Act
        using HttpResponseMessage respuesta = await _cliente!.SendAsync(peticion);
        string texto = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        texto.Should().Be("Inicio");
        respuesta.Headers.GetValues("Set-Cookie").Should().Contain(c => c.Contains("c%3Des%7Cuic%3Des"));
    }

    [Fact]
    public async Task IdiomaRegistradoSinTextos_CaeAlEspanolSinMostrarClaves()
    {
        // Act
        string texto = await PedirAsync("/texto", cookie: ".AspNetCore.Culture=c%3Dpt%7Cuic%3Dpt");
        string cultura = await PedirAsync("/cultura", cookie: ".AspNetCore.Culture=c%3Dpt%7Cuic%3Dpt");

        // Assert
        texto.Should().Be("Inicio");
        cultura.Should().Be("pt");
    }

    [Fact]
    public async Task MensajeDeValidacion_EnIngles_SaleTraducido()
    {
        // Act
        string texto = await PedirAsync("/validacion", cookie: ".AspNetCore.Culture=c%3Den%7Cuic%3Den");

        // Assert
        texto.Should().Be("The title is required.");
    }

    [Fact]
    public async Task NavegadorPidePortuguesOculto_NoSeUsaHastaQueSeaVisible()
    {
        // Act
        string cultura = await PedirAsync("/cultura", cabeceraIdioma: "pt-BR,pt;q=0.9");

        // Assert
        cultura.Should().Be("es");
    }

    [Fact]
    public async Task IdiomaNuevoVisible_SeDetectaSinTocarCodigo()
    {
        // Arrange: portugues de prueba, visible, solo anadiendo una linea al registro.
        RegistroIdiomas registro = new(new[]
        {
            new DefinicionIdioma("es", "Español", true),
            new DefinicionIdioma("en", "English", true),
            new DefinicionIdioma("pt", "Português", true)
        }, "es");
        await using WebApplication aplicacion = await CrearAplicacionAsync(registro);
        using HttpClient cliente = aplicacion.GetTestClient();
        using HttpRequestMessage peticion = new(HttpMethod.Get, "/cultura");
        peticion.Headers.TryAddWithoutValidation("Accept-Language", "pt-BR,pt;q=0.9");

        // Act
        using HttpResponseMessage respuesta = await cliente.SendAsync(peticion);

        // Assert
        (await respuesta.Content.ReadAsStringAsync()).Should().Be("pt");
    }
}
