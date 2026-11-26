using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Servicio.Calidad;

namespace RadioAficionado.Servicio.Tests.Calidad;

/// <summary>
/// Pantalla y API local de calidad de decodificadores: exigen la cabecera del panel, validan los parametros, importan historial de
/// forma idempotente, exportan informes y la vista sale en espanol e ingles sin claves a la vista.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CalidadIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-calint-" + Guid.NewGuid().ToString("N"));
    private readonly HttpClient _cliente;
    private readonly ServicioCalidad _calidad;

    public CalidadIntegracionTests(WebApplicationFactory<Program> factory)
    {
        Directory.CreateDirectory(_carpeta);
        _calidad = new ServicioCalidad(
            new RegistroVacio(),
            _carpeta,
            NullLogger<ServicioCalidad>.Instance,
            null,
            false,
            (cfg, progreso, ct) => Task.FromResult(new ResultadoBanco(Informe("informe-calidad-20261125-100000"), Array.Empty<EntradaManifiesto>())));
        _cliente = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                SustituirInfraestructura(services);
                services.RemoveAll<ServicioCalidad>();
                services.AddSingleton(_calidad);
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    private static void SustituirInfraestructura(IServiceCollection services)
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
    }

    [Fact]
    public void Registro_EnDi_ResuelveElServicioRealConLaCarpetaDeDatosConfigurada()
    {
        // Arrange
        string datos = Path.Combine(_carpeta, "datos-di");
        using WebApplicationFactory<Program> fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ControlRig:CarpetaDatos", datos);
            builder.ConfigureServices(SustituirInfraestructura);
        });

        // Act
        ServicioCalidad servicio = fabrica.Services.GetRequiredService<ServicioCalidad>();
        ServicioSaludDecodificacion salud = fabrica.Services.GetRequiredService<ServicioSaludDecodificacion>();

        // Assert
        servicio.Informes.Listar().Should().BeEmpty();
        Directory.Exists(Path.Combine(datos, "calidad")).Should().BeTrue();
        salud.Monitor.Should().BeSameAs(fabrica.Services.GetRequiredService<MonitorSaludDecodificacion>());
        servicio.Dispose();
    }

    public void Dispose()
    {
        _calidad.Dispose();
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private static InformeCalidad Informe(string id) =>
        new(1, id, "Titulo de prueba", "sintetico",
            new[] { new ResumenModo("FT8", "externo", "sintetico", "sintetica", "medido", null, 10, 10, 9, 9, 1, 0, 0, 0, 0.9, 0.0, -1.0, 1.0, 0.1, 1.0) },
            new[] { new CurvaModo("FT8", "externo", 1, new[] { new PuntoCurva(-22, 10, 2, 0.2), new PuntoCurva(-20, 10, 9, 0.9) }, -21.0, -20.1) },
            Array.Empty<DetallePeriodo>(), Array.Empty<MaterialOmitido>(), Array.Empty<string>(),
            new EntornoInforme("2026-11-25 10:00:00", "1 CPU", "OS", "2.7.0", "p", "h", 1), Array.Empty<CosteModo>());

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
        JsonElement json = string.IsNullOrWhiteSpace(texto) || !texto.TrimStart().StartsWith('{') && !texto.TrimStart().StartsWith('[') ? default : JsonDocument.Parse(texto).RootElement.Clone();
        return (r.StatusCode, json);
    }

    private static HttpRequestMessage Subida(string url, string nombre, byte[] contenido, params (string Nombre, string Valor)[] campos)
    {
        MultipartFormDataContent form = new();
        ByteArrayContent fichero = new(contenido);
        fichero.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(fichero, "fichero", nombre);
        foreach ((string n, string v) in campos)
        {
            form.Add(new StringContent(v), n);
        }

        HttpRequestMessage p = new(HttpMethod.Post, url) { Content = form };
        p.Headers.Add("X-Panel-Rig", "1");
        return p;
    }

    // ---------------------------------------------------------------- vista

    [Fact]
    public async Task Vista_EnEspanol_MuestraLosTextosElDiccionarioYElScript()
    {
        // Act
        HttpResponseMessage r = await _cliente.GetAsync("/es/Operacion/Calidad");
        string html = await r.Content.ReadAsStringAsync();

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("Calidad de decodificadores");
        html.Should().Contain("id=\"cal-textos\"");
        html.Should().Contain("calidad.js");
        html.Should().Contain("calidad.css");
        html.Should().Contain("Casos dorados");
        html.Should().NotContain(">Cal_", "ninguna clave debe verse sin traducir como texto");
    }

    [Fact]
    public async Task Vista_EnIngles_MuestraLosTextosEnIngles()
    {
        // Act
        HttpResponseMessage r = await _cliente.GetAsync("/en/Operacion/Calidad");
        string html = await r.Content.ReadAsStringAsync();

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("Decoder quality");
        html.Should().Contain("Golden cases");
        html.Should().NotContain(">Cal_");
    }

    [Fact]
    public async Task Vista_TraeEstadosVacioCargaYAyudaEnElHtml()
    {
        // Act
        string html = await (await _cliente.GetAsync("/es/Operacion/Calidad")).Content.ReadAsStringAsync();

        // Assert
        html.Should().Contain("id=\"cal-informes-vacio\"");
        html.Should().Contain("Cargando");
        html.Should().Contain("funciona la calidad");
        html.Should().Contain("aria-live=\"polite\"");
        html.Should().Contain("scope=\"col\"");
        html.Should().Contain("id=\"cal-zona-wav\"");
        html.Should().Contain("cal-motor-estado");
    }

    // ---------------------------------------------------------------- API: seguridad y contrato

    [Theory]
    [InlineData("GET", "/api/calidad/estado")]
    [InlineData("GET", "/api/calidad/informes")]
    [InlineData("GET", "/api/calidad/salud")]
    [InlineData("POST", "/api/calidad/medir")]
    [InlineData("POST", "/api/calidad/historial/importar-local")]
    [InlineData("PUT", "/api/calidad/ajustes")]
    public async Task Api_SinLaCabeceraDelPanel_Devuelve403(string metodo, string url)
    {
        // Act
        HttpResponseMessage r = await _cliente.SendAsync(Peticion(new HttpMethod(metodo), url, metodo == "GET" ? null : new { }, conCabecera: false));

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Estado_ConCabecera_DevuelveMotorPropiosAjustesYMedicion()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/calidad/estado"));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        json.GetProperty("motor").GetProperty("disponible").GetBoolean().Should().BeFalse();
        json.GetProperty("motor").GetProperty("licencia").GetString().Should().Contain("GPL");
        json.GetProperty("ajustes").GetProperty("perfil").GetString().Should().Be("Normal");
        json.GetProperty("medicion").GetProperty("estado").GetString().Should().Be("inactiva");
    }

    [Fact]
    public async Task Medir_MaterialNoValido_Devuelve400ConCodigo()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/calidad/medir", new { material = "raro" }));

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        json.GetProperty("codigoMensaje").GetString().Should().Be("material_no_valido");
    }

    [Fact]
    public async Task Medir_Valido_Devuelve202YElInformeApareceEnLaLista()
    {
        // Act
        (HttpStatusCode codigo, _) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/calidad/medir", new { material = "sintetico", titulo = "x" }));
        await _calidad.EsperarMedicionAsync();
        (HttpStatusCode codigoLista, JsonElement lista) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/calidad/informes"));

        // Assert
        codigo.Should().Be(HttpStatusCode.Accepted);
        codigoLista.Should().Be(HttpStatusCode.OK);
        lista.GetArrayLength().Should().Be(1);
        lista[0].GetProperty("id").GetString().Should().Be("informe-calidad-20261125-100000");
    }

    [Fact]
    public async Task Informes_IdentificadorConRutaORaro_Devuelve400Y404()
    {
        // Act
        HttpResponseMessage raro = await _cliente.SendAsync(Peticion(HttpMethod.Get, "/api/calidad/informes/MAYUS..culas"));
        HttpResponseMessage noExiste = await _cliente.SendAsync(Peticion(HttpMethod.Get, "/api/calidad/informes/informe-calidad-no-existe"));

        // Assert
        raro.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        noExiste.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("csv", "text/csv", "modo;fuente")]
    [InlineData("md", "text/markdown", "Summary by mode")]
    [InlineData("html", "text/html", "<!doctype html>")]
    [InlineData("json", "application/json", "\"titulo\"")]
    public async Task Exportar_CadaFormato_DevuelveElFicheroEsperado(string formato, string tipo, string contiene)
    {
        // Arrange
        await _calidad.Informes.GuardarAsync("informe-calidad-20261125-100000", Informe("informe-calidad-20261125-100000").ToJson());

        // Act
        HttpResponseMessage r = await _cliente.SendAsync(Peticion(HttpMethod.Get, $"/api/calidad/informes/informe-calidad-20261125-100000/exportar?formato={formato}&idioma=en"));
        string cuerpo = await r.Content.ReadAsStringAsync();

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        r.Content.Headers.ContentType!.MediaType.Should().Be(tipo);
        cuerpo.Should().Contain(contiene);
    }

    [Fact]
    public async Task Exportar_FormatoNoValido_Devuelve400()
    {
        // Arrange
        await _calidad.Informes.GuardarAsync("informe-calidad-20261125-100000", Informe("informe-calidad-20261125-100000").ToJson());

        // Act
        HttpResponseMessage r = await _cliente.SendAsync(Peticion(HttpMethod.Get, "/api/calidad/informes/informe-calidad-20261125-100000/exportar?formato=exe"));

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Comparar_DosInformes_DevuelveDiferenciasPorModo()
    {
        // Arrange
        await _calidad.Informes.GuardarAsync("informe-calidad-a", Informe("informe-calidad-a").ToJson());
        await _calidad.Informes.GuardarAsync("informe-calidad-b", Informe("informe-calidad-b").ToJson());

        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/calidad/comparar?antes=informe-calidad-a&despues=informe-calidad-b"));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        json.GetProperty("modos")[0].GetProperty("veredicto").GetString().Should().Be("igual");
    }

    // ---------------------------------------------------------------- historial

    [Fact]
    public async Task Historial_ImportarDosVeces_NoDuplicaYResumeValidasDescartadasYDuplicadas()
    {
        // Arrange
        byte[] contenido = Encoding.UTF8.GetBytes("251012_185130    14.074 Rx FT8     -8  0.0  796 VA2PM G8IXM JO02\r\nbasura\r\n251012_185130    14.074 Rx FT8    -14  0.0 1022 UB3GER 8Q7PR -14\r\n");

        // Act
        (HttpStatusCode c1, JsonElement r1) = await EnviarAsync(Subida("/api/calidad/historial/importar", "ALL.TXT", contenido));
        (HttpStatusCode c2, JsonElement r2) = await EnviarAsync(Subida("/api/calidad/historial/importar", "ALL.TXT", contenido));
        (HttpStatusCode c3, JsonElement dias) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/calidad/historial/dias"));

        // Assert
        c1.Should().Be(HttpStatusCode.OK);
        r1.GetProperty("validas").GetInt32().Should().Be(2);
        r1.GetProperty("descartadas").GetInt32().Should().Be(1);
        c2.Should().Be(HttpStatusCode.OK);
        r2.GetProperty("validas").GetInt32().Should().Be(0);
        r2.GetProperty("duplicadas").GetInt32().Should().Be(2);
        c3.Should().Be(HttpStatusCode.OK);
        dias.GetArrayLength().Should().Be(1);
        dias[0].GetProperty("dia").GetString().Should().Be("2025-10-12");
        dias[0].GetProperty("rx").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Historial_FicheroQueNoEsUnHistorial_Devuelve422()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Subida("/api/calidad/historial/importar", "x.txt", Encoding.UTF8.GetBytes("esto no es\nun historial\nde wsjtx\n")));

        // Assert
        codigo.Should().Be(HttpStatusCode.UnprocessableEntity);
        json.GetProperty("codigoMensaje").GetString().Should().Be("historial_no_valido");
    }

    [Fact]
    public async Task Historial_FicheroVacio_Devuelve400()
    {
        // Act
        HttpResponseMessage r = await _cliente.SendAsync(Subida("/api/calidad/historial/importar", "x.txt", Array.Empty<byte>()));

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Historial_CompararDiaConFormatoInvalido_Devuelve400()
    {
        // Act
        HttpResponseMessage r = await _cliente.SendAsync(Peticion(HttpMethod.Post, "/api/calidad/historial/dia/ayer/comparar"));

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ---------------------------------------------------------------- WAV suelto

    [Fact]
    public async Task DecodificarWav_QueNoEsPcm16Mono_Devuelve422()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Subida("/api/calidad/decodificar-wav", "a.wav", new byte[500], ("modo", "FT8"), ("motor", "Propio")));

        // Assert
        codigo.Should().Be(HttpStatusCode.UnprocessableEntity);
        json.GetProperty("codigoMensaje").GetString().Should().Be("wav_no_valido");
    }

    [Fact]
    public async Task DecodificarWav_ModoOMotorInvalidos_Devuelve400()
    {
        // Act
        HttpResponseMessage m1 = await _cliente.SendAsync(Subida("/api/calidad/decodificar-wav", "a.wav", new byte[10], ("modo", "XXX")));
        HttpResponseMessage m2 = await _cliente.SendAsync(Subida("/api/calidad/decodificar-wav", "a.wav", new byte[10], ("motor", "Nada")));

        // Assert
        m1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        m2.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DecodificarWav_SoloMotorExternoSinWsjtx_Devuelve503()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "a.wav");
        FormatoWav.Escribir(ruta, new short[12000 * 15], 12000);

        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Subida("/api/calidad/decodificar-wav", "a.wav", File.ReadAllBytes(ruta), ("modo", "FT8"), ("motor", "ExternoWsjtx")));

        // Assert
        codigo.Should().Be(HttpStatusCode.ServiceUnavailable);
        json.GetProperty("codigoMensaje").GetString().Should().Be("motor_externo_no_disponible");
    }

    // ---------------------------------------------------------------- ajustes, dorados, audio

    [Fact]
    public async Task Ajustes_GuardarYLeer_PersistenElMotorPorModo()
    {
        // Act
        (HttpStatusCode put, _) = await EnviarAsync(Peticion(HttpMethod.Put, "/api/calidad/ajustes", new { motorPorModo = new Dictionary<string, string> { ["FT8"] = "Ambos" }, perfil = "Ahorro", umbralSugerenciaPuntos = 8.0 }));
        (HttpStatusCode get, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/calidad/ajustes"));

        // Assert
        put.Should().Be(HttpStatusCode.OK);
        get.Should().Be(HttpStatusCode.OK);
        json.GetProperty("perfil").GetString().Should().Be("Ahorro");
        json.GetProperty("motorPorModo").GetProperty("FT8").GetString().Should().Be("Ambos");
    }

    [Fact]
    public async Task Ajustes_CarpetaDeRed_Devuelve400()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Put, "/api/calidad/ajustes", new { perfil = "Normal", carpetaWsjtx = @"\\servidor\wsjtx" }));

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        json.GetProperty("codigoMensaje").GetString().Should().Be("carpeta_wsjtx_no_valida");
    }

    [Fact]
    public async Task CasosDorados_AnadirYListar()
    {
        // Act
        (HttpStatusCode post, _) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/calidad/casos-dorados", new { modo = "FT8", fuente = "externo", idPeriodo = "251012_173230", texto = "CQ DL1ABC JO31" }));
        (HttpStatusCode malo, _) = await EnviarAsync(Peticion(HttpMethod.Post, "/api/calidad/casos-dorados", new { modo = "FT8", fuente = "externo", idPeriodo = "../x", texto = "CQ" }));
        (HttpStatusCode get, JsonElement lista) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/calidad/casos-dorados"));

        // Assert
        post.Should().Be(HttpStatusCode.OK);
        malo.Should().Be(HttpStatusCode.BadRequest);
        get.Should().Be(HttpStatusCode.OK);
        lista.GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Audio_PeriodoInexistenteOConRuta_Devuelve404()
    {
        // Arrange: carpeta de grabaciones vacia y propia (la prueba no toca la del usuario).
        _calidad.GuardarAjustes(AjustesCalidad.PorDefecto with { CarpetaWav = _carpeta }, out _).Should().BeTrue();

        // Act
        HttpResponseMessage a = await _cliente.SendAsync(Peticion(HttpMethod.Get, "/api/calidad/audio/251012_173230"));
        HttpResponseMessage b = await _cliente.SendAsync(Peticion(HttpMethod.Get, "/api/calidad/audio/..%2F..%2Fsecreto"));

        // Assert
        a.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound);
        b.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Salud_SinDatosDevuelveListasVacias()
    {
        // Act
        (HttpStatusCode codigo, JsonElement json) = await EnviarAsync(Peticion(HttpMethod.Get, "/api/calidad/salud"));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        json.GetProperty("estados").GetArrayLength().Should().Be(0);
        json.GetProperty("avisos").GetArrayLength().Should().Be(0);
    }
}

/// <summary>Registro de decodificadores vacio para las pruebas.</summary>
internal sealed class RegistroVacio : IRegistroDecodificadores
{
    public IReadOnlyList<IDecodificadorDigital> ObtenerTodos() => Array.Empty<IDecodificadorDigital>();

    public IDecodificadorDigital? ObtenerPorModo(RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion modo) => null;

    public void Registrar(IDecodificadorDigital decodificador)
    {
    }

    public IReadOnlyList<RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion> ObtenerModosDisponibles() => Array.Empty<RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion>();
}

/// <summary>Vigilante de salud de la decodificacion en vivo.</summary>
public sealed class ServicioSaludDecodificacionTests
{
    [Fact]
    public void Tic_TresPeriodosBajosSeguidos_GuardaUnAviso()
    {
        // Arrange
        MonitorSaludDecodificacion monitor = new();
        ServicioSaludDecodificacion s = new(new RegistroVacio(), null, monitor, NullLogger<ServicioSaludDecodificacion>.Instance, null, () => true, () => "20m");
        DateTimeOffset t = new(2026, 11, 25, 14, 0, 0, TimeSpan.Zero);
        s.Tic(t);
        for (int i = 0; i < MonitorSaludDecodificacion.HistoriaMinima; i++)
        {
            monitor.RegistrarPeriodo("20m", 14, 10);
        }

        // Act: tres periodos de 15 s sin mensajes (el contador del periodo esta a cero).
        for (int i = 1; i <= 3; i++)
        {
            s.Tic(t.AddSeconds(15 * i));
        }

        // Assert
        s.AvisosRecientes().Should().ContainSingle();
        s.AvisosRecientes()[0].Aviso.Banda.Should().Be("20m");
        monitor.Estados().Should().ContainSingle(e => e.Banda == "20m" && e.Consecutivos == 3);
    }

    [Fact]
    public void Tic_SinAudioCapturandose_NoRegistraPeriodos()
    {
        // Arrange
        MonitorSaludDecodificacion monitor = new();
        ServicioSaludDecodificacion s = new(new RegistroVacio(), null, monitor, NullLogger<ServicioSaludDecodificacion>.Instance, null, () => false, () => "20m");
        DateTimeOffset t = new(2026, 11, 25, 14, 0, 0, TimeSpan.Zero);

        // Act
        for (int i = 0; i < 5; i++)
        {
            s.Tic(t.AddSeconds(15 * i));
        }

        // Assert
        monitor.Estados().Should().BeEmpty();
    }

    [Fact]
    public void Constructor_SinEstadoNiFunciones_Lanza()
    {
        // Act
        Action accion = () => new ServicioSaludDecodificacion(new RegistroVacio(), null, new MonitorSaludDecodificacion(), NullLogger<ServicioSaludDecodificacion>.Instance);

        // Assert
        accion.Should().Throw<ArgumentNullException>();
    }
}
