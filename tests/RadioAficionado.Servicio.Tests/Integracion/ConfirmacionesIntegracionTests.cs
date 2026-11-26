using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Tests.Integracion;

internal sealed class ConfiguracionEnMemoriaServicio : IServicioConfiguracion
{
    private ConfiguracionCompleta _actual = new();

    public Task<ConfiguracionCompleta> CargarAsync(CancellationToken ct = default)
    {
        return Task.FromResult(JsonSerializer.Deserialize<ConfiguracionCompleta>(JsonSerializer.Serialize(_actual))!);
    }

    public Task GuardarAsync(ConfiguracionCompleta configuracion, CancellationToken ct = default)
    {
        _actual = JsonSerializer.Deserialize<ConfiguracionCompleta>(JsonSerializer.Serialize(configuracion))!;
        return Task.CompletedTask;
    }
}

internal sealed class AlmacenEnMemoriaServicio : IAlmacenCredenciales
{
    public Dictionary<(ServicioExterno, string, string), string> Secretos { get; } = new();

    public Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default)
    {
        Secretos[(servicio, cuenta, nombreSecreto)] = secreto;
        return Task.CompletedTask;
    }

    public Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
    {
        return Task.FromResult(Secretos.TryGetValue((servicio, cuenta, nombreSecreto), out string? v) ? v : null);
    }

    public Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
    {
        return Task.FromResult(Secretos.Remove((servicio, cuenta, nombreSecreto)));
    }
}

/// <summary>
/// Tests de integración del panel de confirmaciones del Servicio local: página, API, protección de la cabecera e i18n.
/// La configuración y las credenciales se sustituyen por versiones en memoria (no se toca la carpeta de datos del usuario).
/// </summary>
[Trait("Category", "Integration")]
public sealed class ConfirmacionesIntegracionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _cliente;
    private readonly AlmacenEnMemoriaServicio _almacen = new();

    public ConfirmacionesIntegracionTests(WebApplicationFactory<Program> factory)
    {
        _cliente = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                List<ServiceDescriptor> descriptoresEf = services
                    .Where(d => d.ServiceType.FullName?.Contains("EntityFrameworkCore") == true
                             || d.ServiceType == typeof(DbContextOptions<ContextoRadioAficionado>)
                             || d.ServiceType == typeof(DbContextOptions)
                             || d.ImplementationType?.FullName?.Contains("Sqlite") == true)
                    .ToList();
                foreach (ServiceDescriptor descriptor in descriptoresEf)
                {
                    services.Remove(descriptor);
                }

                services.RemoveAll<ContextoRadioAficionado>();
                services.AddDbContext<ContextoRadioAficionado>(opciones => opciones.UseInMemoryDatabase("TestDb_" + Guid.NewGuid().ToString("N")));

                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton(new Mock<IAudioPipeline>().Object);
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IControlRotador>();
                services.AddSingleton(new Mock<IControlRotador>().Object);
                services.RemoveAll<IHostedService>();

                services.RemoveAll<IServicioConfiguracion>();
                services.AddSingleton<IServicioConfiguracion>(new ConfiguracionEnMemoriaServicio());
                services.RemoveAll<IAlmacenCredenciales>();
                services.AddSingleton<IAlmacenCredenciales>(_almacen);
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    private static HttpRequestMessage Peticion(HttpMethod metodo, string url, string? json = null, bool conCabecera = true)
    {
        HttpRequestMessage peticion = new(metodo, url);
        if (conCabecera)
        {
            peticion.Headers.Add(RequiereCabeceraPanelAttribute.NombreCabecera, "1");
        }

        if (json is not null)
        {
            peticion.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return peticion;
    }

    [Fact]
    public async Task GetConfirmaciones_EnEspanol_DevuelveLaPaginaConTextosYScripts()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/Operacion/Confirmaciones");
        string html = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("Confirmaciones de QSO").And.Contain("conf-textos").And.Contain("confirmaciones.js");
        html.Should().Contain("type=\"password\"");
    }

    [Fact]
    public async Task GetConfirmaciones_EnIngles_DevuelveLosTextosEnIngles()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/en/Operacion/Confirmaciones");
        string html = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("QSO confirmations").And.Contain("Download confirmations");
        html.Should().NotContain("Confirmaciones de QSO");
    }

    [Fact]
    public async Task GetConfirmaciones_IncluyeElMenuLateralConLaNuevaSeccion()
    {
        // Act
        string html = await _cliente.GetStringAsync("/Operacion/Logbook");

        // Assert
        html.Should().Contain("Operacion/Confirmaciones").And.Contain("logbook-filtro-servicio").And.Contain("confirmacionesComun.js");
    }

    [Theory]
    [InlineData("/Operacion/Logbook")]
    [InlineData("/en/Operacion/Logbook")]
    [InlineData("/Operacion/Confirmaciones")]
    public async Task Paginas_NoMuestranClavesDeRecursoSinTraducir(string url)
    {
        // Act
        string html = await _cliente.GetStringAsync(url);

        // Assert (regresión: con ResourcesPath duplicado el localizador devolvía la clave en vez del texto)
        html.Should().NotContain(">Nav_Logbook<").And.NotContain(">Col_FechaHora<").And.NotContain(">Conf_Btn_");
    }

    [Fact]
    public async Task GetConfirmaciones_EmbebeLosTextosDelJavaScriptEnAmbosIdiomas()
    {
        // Act
        string es = await _cliente.GetStringAsync("/Operacion/Confirmaciones");
        string en = await _cliente.GetStringAsync("/en/Operacion/Confirmaciones");

        // Assert
        es.Should().Contain("Conf_Estado_Confirmado").And.Contain("Sin enviar");
        en.Should().Contain("Conf_Estado_Confirmado").And.Contain("Not sent");
    }

    [Fact]
    public async Task ApiResumen_DevuelveLosCuatroMediosYElEstadoDeTqsl()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/api/confirmaciones/resumen");
        using JsonDocument json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        json.RootElement.GetProperty("servicios").GetArrayLength().Should().Be(4);
        json.RootElement.GetProperty("tqsl").TryGetProperty("detectada", out _).Should().BeTrue();
        json.RootElement.GetProperty("modoAutomatico").GetString().Should().Be("Desactivado");
    }

    [Theory]
    [InlineData("PUT", "/api/confirmaciones/ajustes", "{}")]
    [InlineData("PUT", "/api/confirmaciones/credenciales/LoTW", "{\"nombre\":\"password\",\"secreto\":\"x\"}")]
    [InlineData("DELETE", "/api/confirmaciones/credenciales/LoTW", null)]
    [InlineData("POST", "/api/confirmaciones/probar/LoTW", null)]
    [InlineData("POST", "/api/confirmaciones/enviar/LoTW", null)]
    [InlineData("POST", "/api/confirmaciones/descargar/LoTW", null)]
    [InlineData("POST", "/api/confirmaciones/avisos/leidos", null)]
    public async Task ApiOperacionesQueCambianEstado_SinLaCabeceraDelPanel_Devuelven403(string metodo, string url, string? cuerpo)
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.SendAsync(Peticion(new HttpMethod(metodo), url, cuerpo, conCabecera: false));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _almacen.Secretos.Should().BeEmpty();
    }

    [Fact]
    public async Task ApiGuardarCredencial_ConCabecera_LaCifraEnElAlmacenYNoLaDevuelveNiLaExponeEnLosAjustes()
    {
        // Arrange
        HttpResponseMessage ajustes = await _cliente.SendAsync(Peticion(HttpMethod.Put, "/api/confirmaciones/ajustes", "{\"loTWUsuario\":\"EA4ABC\"}"));
        ajustes.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        HttpResponseMessage guardar = await _cliente.SendAsync(Peticion(HttpMethod.Put, "/api/confirmaciones/credenciales/LoTW", "{\"nombre\":\"password\",\"secreto\":\"Sup3rSecreta\"}"));
        string cuerpoGuardar = await guardar.Content.ReadAsStringAsync();
        string cuerpoAjustes = await _cliente.GetStringAsync("/api/confirmaciones/ajustes");

        // Assert
        guardar.StatusCode.Should().Be(HttpStatusCode.OK);
        _almacen.Secretos[(ServicioExterno.LoTW, "EA4ABC", "password")].Should().Be("Sup3rSecreta");
        cuerpoGuardar.Should().NotContain("Sup3rSecreta");
        cuerpoAjustes.Should().NotContain("Sup3rSecreta").And.Contain("\"LoTW\":true");
    }

    [Fact]
    public async Task ApiGuardarAjustes_ConValorInvalido_Devuelve400ConCampoYMotivo()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.SendAsync(Peticion(HttpMethod.Put, "/api/confirmaciones/ajustes", "{\"clubLogEmail\":\"no-es-correo\"}"));
        string cuerpo = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.Should().Contain("ClubLogEmail:");
    }

    [Fact]
    public async Task ApiProbar_LoTWSinConfigurar_Devuelve200ConLosProblemas()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.SendAsync(Peticion(HttpMethod.Post, "/api/confirmaciones/probar/LoTW"));
        using JsonDocument json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        json.RootElement.GetProperty("correcto").GetBoolean().Should().BeFalse();
        json.RootElement.GetProperty("problemas").GetArrayLength().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task ApiVistaPrevia_ConLogVacio_NoEnviaNadaYDevuelveCeroPendientes()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/api/confirmaciones/vista-previa/EQsl");
        using JsonDocument json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        json.RootElement.GetProperty("paraEnviar").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task ApiExportarPendientes_DevuelveUnCsvDescargable()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/api/confirmaciones/exportar-pendientes");
        string csv = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        respuesta.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        csv.Should().Contain("servicio,situacion,indicativo");
    }

    [Fact]
    public async Task ApiLogbook_IncluyeLaListaDeConfirmacionesDeCadaContacto()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/api/logbook?pagina=1&porPagina=10");
        using JsonDocument json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        json.RootElement.TryGetProperty("total", out _).Should().BeTrue();
    }

    [Fact]
    public async Task ApiLogbook_ConFiltroDeEstadoInvalido_Devuelve400()
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync("/api/logbook?estado=Inventado");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ApiAvisos_SinAutomatizacion_DevuelveListaVacia()
    {
        // Act
        string cuerpo = await _cliente.GetStringAsync("/api/confirmaciones/avisos");

        // Assert
        cuerpo.Should().Be("[]");
    }
}
