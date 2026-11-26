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
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Servicio.Satelites;

namespace RadioAficionado.Servicio.Tests.Satelites;

/// <summary>
/// Pantalla y API local del seguimiento de satelites: las ordenes exigen la cabecera del panel local (nada que mueva el rotor se
/// acepta sin ella), los ajustes se validan, la ubicacion sale de la configuracion y no hay datos de ejemplo, y la vista sale en
/// espanol e ingles.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SeguimientoIntegracionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static ConfiguracionCompleta _configuracion = new() { Estacion = new ConfiguracionEstacion { Localizador = "IN80DK" } };

    private readonly HttpClient _cliente;
    private readonly AjustesEnMemoria _ajustes = new();

    public SeguimientoIntegracionTests(WebApplicationFactory<Program> factory)
    {
        EntornoSeguimiento entorno = new();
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

                // Sin red ni disco del usuario: elementos y catalogo falsos, ajustes y resumenes en memoria, configuracion controlada.
                services.RemoveAll<IServicioSatelites>();
                services.AddSingleton(entorno.Catalogo);
                services.RemoveAll<IFuenteElementosOrbitales>();
                services.AddSingleton<IFuenteElementosOrbitales>(entorno.Fuente);
                services.RemoveAll<IRepositorioAjustesSeguimiento>();
                services.AddSingleton<IRepositorioAjustesSeguimiento>(_ajustes);
                services.RemoveAll<IRegistroPasosSeguidos>();
                services.AddSingleton<IRegistroPasosSeguidos>(new RegistroEnMemoria());
                Mock<IServicioConfiguracion> config = new();
                config.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _configuracion);
                services.RemoveAll<IServicioConfiguracion>();
                services.AddSingleton(config.Object);

                services.RemoveAll<IHostedService>();
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    private static HttpRequestMessage Peticion(HttpMethod metodo, string url, object? cuerpo = null, bool conCabecera = true)
    {
        HttpRequestMessage p = new(metodo, url);
        if (conCabecera)
        {
            p.Headers.Add("X-Panel-Rig", "1");
        }

        if (cuerpo is not null)
        {
            p.Content = new StringContent(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/json");
        }

        return p;
    }

    private async Task<(HttpStatusCode Codigo, JsonElement Json)> EnviarAsync(HttpRequestMessage p)
    {
        HttpResponseMessage r = await _cliente.SendAsync(p);
        string texto = await r.Content.ReadAsStringAsync();
        JsonElement json = string.IsNullOrWhiteSpace(texto) ? default : JsonDocument.Parse(texto).RootElement.Clone();
        return (r.StatusCode, json);
    }

    // ---------------------------------------------------------------- vista

    [Fact]
    public async Task Vista_EnEspanol_MuestraLosTextosYElDiccionarioParaElScript()
    {
        // Act
        HttpResponseMessage r = await _cliente.GetAsync("/es/Operacion/SeguimientoSatelites");
        string html = await r.Content.ReadAsStringAsync();

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("Seguimiento de sat");
        html.Should().Contain("id=\"seg-textos\"");
        html.Should().Contain("PARADA DE EMERGENCIA");
        html.Should().Contain("seguimientoSatelites.js");
        html.Should().NotContain(">Seg_", "ninguna clave debe verse sin traducir como texto");
    }

    [Fact]
    public async Task Vista_EnIngles_MuestraLosTextosEnIngles()
    {
        // Act
        HttpResponseMessage r = await _cliente.GetAsync("/en/Operacion/SeguimientoSatelites");
        string html = await r.Content.ReadAsStringAsync();

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("Satellite tracking");
        html.Should().Contain("EMERGENCY STOP");
        html.Should().NotContain(">Seg_");
    }

    [Fact]
    public async Task Vista_TraeLosEstadosVacioYCargaYElBotonDeEmergenciaEnElHtml()
    {
        // Act
        string html = await (await _cliente.GetAsync("/es/Operacion/SeguimientoSatelites")).Content.ReadAsStringAsync();

        // Assert
        html.Should().Contain("id=\"seg-vacio\"");
        html.Should().Contain("id=\"seg-pasos-estado\"");
        html.Should().Contain("id=\"seg-btn-emergencia\"");
        html.Should().Contain("aria-live");
    }

    [Fact]
    public async Task ElScript_NoTieneColoresFijosNiTextosEnEspanol()
    {
        // Arrange
        string raiz = AppContext.BaseDirectory;
        string ruta = BuscarArchivo("seguimientoSatelites.js");
        string js = await File.ReadAllTextAsync(ruta);

        // Assert
        js.Should().NotMatchRegex("#[0-9a-fA-F]{3,8}\\b");
        js.Should().NotContain("rgb(");
        js.Should().NotContain("'Parada").And.NotContain("\"Parada");
        js.Should().NotContain("'Seguir'").And.NotContain("\"Seguir\"");
        raiz.Should().NotBeNull();
    }

    private static string BuscarArchivo(string nombre)
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            string candidato = Path.Combine(d.FullName, "src", "RadioAficionado.Servicio", "wwwroot", "js", nombre);
            if (File.Exists(candidato))
            {
                return candidato;
            }

            d = d.Parent;
        }

        throw new FileNotFoundException(nombre);
    }

    // ---------------------------------------------------------------- seguridad de las ordenes

    [Theory]
    [InlineData("POST", "/api/seguimiento-satelites/iniciar")]
    [InlineData("POST", "/api/seguimiento-satelites/pausar")]
    [InlineData("POST", "/api/seguimiento-satelites/reanudar")]
    [InlineData("POST", "/api/seguimiento-satelites/detener")]
    [InlineData("POST", "/api/seguimiento-satelites/emergencia")]
    [InlineData("POST", "/api/seguimiento-satelites/bajada")]
    [InlineData("PUT", "/api/seguimiento-satelites/ajustes")]
    [InlineData("POST", "/api/seguimiento-satelites/ajustes/importar")]
    [InlineData("POST", "/api/seguimiento-satelites/confirmacion-zona")]
    [InlineData("POST", "/api/seguimiento-satelites/rotor/probar")]
    [InlineData("POST", "/api/satelites/elementos/actualizar")]
    [InlineData("POST", "/api/satelites/elementos/importar")]
    public async Task Ordenes_SinLaCabeceraDelPanelLocal_SeRechazanConCodigo403(string metodo, string url)
    {
        // Arrange
        object cuerpo = new { };

        // Act
        (HttpStatusCode codigo, _) = await EnviarAsync(Peticion(new HttpMethod(metodo), url, cuerpo, conCabecera: false));

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Emergencia_ConLaCabeceraDelPanel_SeAceptaAunSinSeguimientoActivo()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/seguimiento-satelites/emergencia"));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        json.GetProperty("exito").GetBoolean().Should().BeTrue();
    }

    // ---------------------------------------------------------------- estado, ajustes y ordenes

    [Fact]
    public async Task Estado_SinSeguimiento_EsInactivo()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/seguimiento-satelites/estado", null, false));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        json.GetProperty("estado").GetString().Should().Be("inactivo");
    }

    [Fact]
    public async Task Ajustes_ConValoresInvalidos_Devuelven400ConLosCampos()
    {
        // Arrange
        ConfiguracionSeguimiento malos = new() { IntervaloSegundos = 99.0 };

        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Put, "/api/seguimiento-satelites/ajustes", malos));

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        json.GetProperty("codigo").GetString().Should().Be("parametros_invalidos");
        json.GetProperty("campos").EnumerateArray().Select(c => c.GetString()).Should().Contain("IntervaloSegundos");
    }

    [Fact]
    public async Task Ajustes_Validos_SeGuardanYSeLeen()
    {
        // Arrange
        ConfiguracionSeguimiento buenos = new() { ElevacionMinima = 12.0, OffsetDopplerHz = 150 };

        // Act
        (HttpStatusCode guardado, _) = await EnviarAsync(Peticion(HttpMethod.Put, "/api/seguimiento-satelites/ajustes", buenos));
        (HttpStatusCode leido, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/seguimiento-satelites/ajustes", null, false));

        // Assert
        guardado.Should().Be(HttpStatusCode.OK);
        leido.Should().Be(HttpStatusCode.OK);
        json.GetProperty("elevacionMinima").GetDouble().Should().Be(12.0);
        json.GetProperty("offsetDopplerHz").GetInt32().Should().Be(150);
    }

    [Fact]
    public async Task Ajustes_UnaConfirmacionDeZonaEnElCuerpo_NoSeAcepta()
    {
        // Arrange
        ConfiguracionSeguimiento conTrampa = new() { ConfirmacionZonaDespejadaUtc = DateTime.UtcNow };

        // Act
        await EnviarAsync(Peticion(HttpMethod.Put, "/api/seguimiento-satelites/ajustes", conTrampa));

        // Assert
        _ajustes.Actual.ConfirmacionZonaDespejadaUtc.Should().BeNull("la confirmacion solo se concede con la orden propia");
    }

    [Fact]
    public async Task Iniciar_ConSateliteDesconocido_Devuelve404ConElCodigo()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/seguimiento-satelites/iniciar", new { norad = 1, soloMostrar = true }));

        // Assert
        codigo.Should().Be(HttpStatusCode.NotFound);
        json.GetProperty("codigo").GetString().Should().Be("satelite_no_encontrado");
    }

    [Fact]
    public async Task Iniciar_SinUbicacionConfigurada_Devuelve400()
    {
        // Arrange
        ConfiguracionCompleta anterior = _configuracion;
        _configuracion = new ConfiguracionCompleta();
        try
        {
            // Act
            (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/seguimiento-satelites/iniciar", new { norad = 44909, soloMostrar = true }));

            // Assert
            codigo.Should().Be(HttpStatusCode.BadRequest);
            json.GetProperty("codigo").GetString().Should().Be("sin_ubicacion");
        }
        finally
        {
            _configuracion = anterior;
        }
    }

    [Fact]
    public async Task Iniciar_ConParametrosInvalidos_Devuelve400()
    {
        // Act
        (HttpStatusCode codigo, _) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/seguimiento-satelites/iniciar", new { norad = 0 }));

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Pausar_SinSeguimientoActivo_Devuelve409()
    {
        // Act
        (HttpStatusCode codigo, _) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/seguimiento-satelites/pausar"));

        // Assert
        codigo.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Autodiagnostico_DevuelveLasComprobacionesConLaAccionDeCadaFallo()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/seguimiento-satelites/autodiagnostico?norad=44909", null, false));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        string[] ids = json.GetProperty("comprobaciones").EnumerateArray().Select(c => c.GetProperty("id").GetString()!).ToArray();
        ids.Should().Contain(new[] { "ubicacion", "radio", "rotor", "elementos", "hora" });
    }

    [Fact]
    public async Task ConfirmarZona_ConLaCabecera_LaGuardaYSeAvisaHastaCuando()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/seguimiento-satelites/confirmacion-zona"));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        json.GetProperty("hastaUtc").GetDateTime().Should().BeAfter(DateTime.UtcNow.AddHours(23));
        _ajustes.Actual.ConfirmacionZonaDespejadaUtc.Should().NotBeNull();
    }

    [Fact]
    public async Task ExportarAjustes_SinPedirLaUbicacion_NoLaIncluye()
    {
        // Act
        HttpResponseMessage r = await _cliente.GetAsync("/api/seguimiento-satelites/ajustes/exportar?ubicacion=false");
        string cuerpo = await r.Content.ReadAsStringAsync();

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        cuerpo.Should().Contain("\"ubicacion\": null");
    }

    [Fact]
    public async Task ImportarAjustes_ConArchivoInvalido_Devuelve400()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/seguimiento-satelites/ajustes/importar", new { json = "esto no es json" }));

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        json.GetProperty("codigo").GetString().Should().Be("archivo_invalido");
    }

    // ---------------------------------------------------------------- datos de satelites

    [Fact]
    public async Task Pases_SinUbicacion_PideConfigurarlaYNoInventaNinguna()
    {
        // Arrange
        ConfiguracionCompleta anterior = _configuracion;
        _configuracion = new ConfiguracionCompleta();
        try
        {
            // Act
            (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/satelites", null, false));

            // Assert
            codigo.Should().Be(HttpStatusCode.OK);
            json.GetProperty("requiereUbicacion").GetBoolean().Should().BeTrue();
            json.GetProperty("pases").GetArrayLength().Should().Be(0);
        }
        finally
        {
            _configuracion = anterior;
        }
    }

    [Fact]
    public async Task Pases_ConUbicacionDeLaConfiguracion_UsanLaFuenteConSusElementos()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/satelites", null, false));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        json.GetProperty("pases").GetArrayLength().Should().BeGreaterThan(0);
        json.GetProperty("pases")[0].GetProperty("satelite").GetString().Should().Be("RS-44");
    }

    [Fact]
    public async Task Catalogo_DevuelveTranspondedoresConRangoLinealYTono()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/satelites/catalogo", null, false));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        JsonElement sat = json.GetProperty("satelites")[0];
        sat.GetProperty("transpondedores").EnumerateArray().Should().Contain(t => t.GetProperty("lineal").GetBoolean());
        sat.GetProperty("transpondedores").EnumerateArray().Should().Contain(t => t.GetProperty("tonoHz").ValueKind == JsonValueKind.Number);
    }

    [Fact]
    public async Task Calendario_Ics_DevuelveUnArchivoDeCalendarioConLosPasos()
    {
        // Act
        HttpResponseMessage r = await _cliente.GetAsync("/api/satelites/pasos.ics?norad=44909&horas=48");
        string cuerpo = await r.Content.ReadAsStringAsync();

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        r.Content.Headers.ContentType!.MediaType.Should().Be("text/calendar");
        cuerpo.Should().Contain("BEGIN:VCALENDAR").And.Contain("BEGIN:VEVENT");
    }

    [Theory]
    [InlineData("horas=0")]
    [InlineData("horas=500")]
    [InlineData("elevacionMinima=120")]
    [InlineData("horaDesde=30")]
    public async Task Pasos_ConFiltrosInvalidos_Devuelven400(string consulta)
    {
        // Act
        (HttpStatusCode codigo, _) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/satelites/pasos?" + consulta, null, false));

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Pasos_ConSateliteInexistente_Devuelve404()
    {
        // Act
        (HttpStatusCode codigo, _) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/satelites/pasos?norad=1", null, false));

        // Assert
        codigo.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Traza_DevuelveLosPuntosDelPasoYLaEstacion()
    {
        // Arrange
        DateTime aos = EntornoSeguimiento.Inicio.AddMinutes(10);
        string url = $"/api/satelites/traza?norad=44909&aosUtc={aos:yyyy-MM-ddTHH:mm:ssZ}&losUtc={aos.AddMinutes(10):yyyy-MM-ddTHH:mm:ssZ}";

        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, url, null, false));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        json.GetProperty("puntos").GetArrayLength().Should().BeGreaterThan(30);
        json.GetProperty("estacion").GetProperty("lat").GetDouble().Should().BeInRange(40.0, 41.0);
    }
}
