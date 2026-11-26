using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Servicio.Tests.HerramientasExtra;

/// <summary>
/// API local y pantallas de las herramientas extra: cabecera obligatoria, calculadoras con errores 400, calculos guardados, libreta de
/// memorias (crear, editar, borrar con deshacer, importar, exportar), herramientas externas sin configurar y vistas en es y en.
/// </summary>
[Trait("Category", "Integration")]
public sealed class HerramientasExtraIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-hx-" + Guid.NewGuid().ToString("N"));
    private readonly HttpClient _cliente;

    public HerramientasExtraIntegracionTests(WebApplicationFactory<Program> factory)
    {
        Directory.CreateDirectory(_carpeta);
        string datos = Path.Combine(_carpeta, "datos");
        string baseDeDatos = "TestDb_" + Guid.NewGuid().ToString("N");
        _cliente = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ControlRig:CarpetaDatos", datos);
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
                services.AddDbContext<ContextoRadioAficionado>(opciones => opciones.UseInMemoryDatabase(baseDeDatos));
                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton(new Mock<IAudioPipeline>().Object);
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IControlRotador>();
                services.AddSingleton(new Mock<IControlRotador>().Object);
                services.RemoveAll<IHostedService>();
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Carpeta temporal de la prueba: se limpia al borrar el directorio temporal del sistema.
        }
    }

    private static StringContent Json(object cuerpo) => new(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/json");

    private async Task<HttpResponseMessage> Enviar(HttpMethod metodo, string ruta, object? cuerpo = null, bool conCabecera = true)
    {
        HttpRequestMessage peticion = new(metodo, "/api/herramientas/" + ruta);
        if (conCabecera)
        {
            peticion.Headers.Add("X-Panel-Rig", "1");
        }

        if (cuerpo is not null)
        {
            peticion.Content = Json(cuerpo);
        }

        return await _cliente.SendAsync(peticion);
    }

    private static async Task<JsonElement> Cuerpo(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone();

    private static object Memoria(string nombre, long hz, string grupo = "General") => new
    {
        nombre,
        grupo,
        frecuenciaHz = hz,
        duplex = "Menos",
        separacionHz = 600000,
        modo = "fm",
        tipoTono = "Tono",
        tonoTxHz10 = 885,
        orden = 0,
        fueraDeBandas = false,
    };

    [Fact]
    public async Task Api_SinLaCabeceraDelPanel_Devuelve403()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Get, "calc/tipos", conCabecera: false);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Calculadoras_Tipos_DevuelveLosCatorceTiposEjemplosYCables()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Get, "calc/tipos");
        JsonElement j = await Cuerpo(r);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        j.GetProperty("tipos").GetArrayLength().Should().Be(14);
        j.GetProperty("ejemplos").GetProperty("dipolo").GetProperty("frecuenciaMhz").GetString().Should().Be("7.1");
        j.GetProperty("cables").GetArrayLength().Should().BeGreaterThanOrEqualTo(5);
    }

    [Fact]
    public async Task Calculadoras_Dipolo7Mhz_DevuelveLongitudYElMotorEsUnico()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "calc/dipolo", new { entradas = new Dictionary<string, string> { ["frecuenciaMhz"] = "7.1", ["factor"] = "0.95" } });
        JsonElement j = await Cuerpo(r);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        j.GetProperty("valores").EnumerateArray().First(v => v.GetProperty("clave").GetString() == "LongitudTotal").GetProperty("valor").GetDouble().Should().BeApproximately(20.0565, 0.001);
        j.GetProperty("formulas").GetArrayLength().Should().BeGreaterThan(0);
        j.GetProperty("hipotesis").GetArrayLength().Should().BeGreaterThan(0);
    }

    [Theory]
    [InlineData("dipolo", "0", "frecuenciaMhz", "Calc_Err_FrecuenciaInvalida")]
    [InlineData("dipolo", "-3", "frecuenciaMhz", "Calc_Err_FrecuenciaInvalida")]
    [InlineData("dipolo", "abc", "frecuenciaMhz", "Calc_Err_NoNumerico")]
    public async Task Calculadoras_EntradaImposible_Devuelve400ConCampoYMotivo(string tipo, string frecuencia, string campo, string codigo)
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "calc/" + tipo, new { entradas = new Dictionary<string, string> { ["frecuenciaMhz"] = frecuencia } });
        JsonElement j = await Cuerpo(r);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        j.GetProperty("campo").GetString().Should().Be(campo);
        j.GetProperty("codigoMensaje").GetString().Should().Be(codigo);
    }

    [Fact]
    public async Task Calculadoras_RoeMenorDeUno_Devuelve400()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "calc/roe", new { entradas = new Dictionary<string, string> { ["roe"] = "0.5" } });

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Cuerpo(r)).GetProperty("codigoMensaje").GetString().Should().Be("Calc_Err_RoeInvalida");
    }

    [Fact]
    public async Task Calculadoras_PerdidaDeLineaConCableDelCatalogo_DaLaPotenciaEnAntena()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "calc/perdida-linea", new
        {
            entradas = new Dictionary<string, string> { ["cable"] = "RG-213", ["longitudMetros"] = "30", ["frecuenciaMhz"] = "14.2", ["roe"] = "2", ["potenciaEntradaVatios"] = "100" },
        });
        JsonElement j = await Cuerpo(r);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        j.GetProperty("valores").EnumerateArray().Select(v => v.GetProperty("clave").GetString()).Should().Contain("PotenciaEnAntena");
    }

    [Fact]
    public async Task Calculadoras_CalculoGuardado_SeListaSeReabreYSeBorra()
    {
        // Arrange
        object cuerpo = new { nombre = "Mi dipolo", tipo = "dipolo", entradas = new Dictionary<string, string> { ["frecuenciaMhz"] = "7.1" }, notas = "jardin" };

        // Act
        HttpResponseMessage creado = await Enviar(HttpMethod.Post, "calc/guardados", cuerpo);
        JsonElement guardado = await Cuerpo(creado);
        JsonElement lista = await Cuerpo(await Enviar(HttpMethod.Get, "calc/guardados"));
        HttpResponseMessage sinNombre = await Enviar(HttpMethod.Post, "calc/guardados", new { nombre = "", tipo = "dipolo", entradas = new Dictionary<string, string>() });
        HttpResponseMessage borrado = await Enviar(HttpMethod.Delete, "calc/guardados/" + guardado.GetProperty("id").GetString());
        HttpResponseMessage borradoDeNuevo = await Enviar(HttpMethod.Delete, "calc/guardados/" + guardado.GetProperty("id").GetString());

        // Assert
        creado.StatusCode.Should().Be(HttpStatusCode.OK);
        lista.GetArrayLength().Should().Be(1);
        lista[0].GetProperty("entradas").GetProperty("frecuenciaMhz").GetString().Should().Be("7.1");
        sinNombre.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        borrado.StatusCode.Should().Be(HttpStatusCode.NoContent);
        borradoDeNuevo.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Calculadoras_ExportarComoTexto_IncluyeEntradasResultadosYFormulas()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "calc/exportar", new { tipo = "dipolo", nombre = "Prueba", entradas = new Dictionary<string, string> { ["frecuenciaMhz"] = "7.1" } });
        string texto = await r.Content.ReadAsStringAsync();

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        r.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");
        texto.Should().Contain("[Entradas]").And.Contain("[Resultados]").And.Contain("[Formulas]");
    }

    [Fact]
    public async Task Memorias_CrearEditarBorrarYDeshacer_FuncionanDeExtremoAExtremo()
    {
        // Act
        HttpResponseMessage creada = await Enviar(HttpMethod.Post, "memorias", Memoria("R-Madrid", 145_600_000, "Repetidores"));
        JsonElement m = await Cuerpo(creada);
        string id = m.GetProperty("id").GetString()!;
        HttpResponseMessage editada = await Enviar(HttpMethod.Put, "memorias/" + id, Memoria("R-Madrid 2", 145_625_000, "Repetidores"));
        JsonElement lista = await Cuerpo(await Enviar(HttpMethod.Get, "memorias?q=145.625"));
        HttpResponseMessage borrada = await Enviar(HttpMethod.Delete, "memorias/" + id);
        JsonElement tras = await Cuerpo(await Enviar(HttpMethod.Get, "memorias"));
        HttpResponseMessage deshecha = await Enviar(HttpMethod.Post, "memorias/deshacer");
        JsonElement final = await Cuerpo(await Enviar(HttpMethod.Get, "memorias"));

        // Assert
        creada.StatusCode.Should().Be(HttpStatusCode.OK);
        m.GetProperty("modo").GetString().Should().Be("FM");
        editada.StatusCode.Should().Be(HttpStatusCode.OK);
        lista.GetProperty("memorias").GetArrayLength().Should().Be(1);
        lista.GetProperty("memorias")[0].GetProperty("nombre").GetString().Should().Be("R-Madrid 2");
        lista.GetProperty("hayRadio").GetBoolean().Should().BeFalse();
        borrada.StatusCode.Should().Be(HttpStatusCode.NoContent);
        tras.GetProperty("memorias").GetArrayLength().Should().Be(0);
        tras.GetProperty("deshacer").GetInt32().Should().Be(1);
        deshecha.StatusCode.Should().Be(HttpStatusCode.OK);
        final.GetProperty("memorias").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Memorias_MemoriaInvalida_Devuelve400ConCampoYMotivo()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "memorias", Memoria("X", 0));
        JsonElement j = await Cuerpo(r);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        j.GetProperty("campo").GetString().Should().Be("frecuenciaHz");
        j.GetProperty("codigoMensaje").GetString().Should().Be("Mem_Err_Frecuencia");
    }

    [Fact]
    public async Task Memorias_IdInexistente_Devuelve404()
    {
        // Act
        HttpResponseMessage editar = await Enviar(HttpMethod.Put, "memorias/" + Guid.NewGuid(), Memoria("X", 145_500_000));
        HttpResponseMessage borrar = await Enviar(HttpMethod.Delete, "memorias/" + Guid.NewGuid());
        HttpResponseMessage deshacer = await Enviar(HttpMethod.Post, "memorias/deshacer");

        // Assert
        editar.StatusCode.Should().Be(HttpStatusCode.NotFound);
        borrar.StatusCode.Should().Be(HttpStatusCode.NotFound);
        deshacer.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Memorias_ImportarChirpConUnaFilaMala_ImportaLasBuenasYInformaDeLaRechazada()
    {
        // Arrange
        string csv = "Location,Name,Frequency,Duplex,Offset,Tone,rToneFreq,cToneFreq,DtcsCode,DtcsPolarity,Mode,TStep\n"
            + "0,Uno,145.500000,,0.600000,,88.5,88.5,023,NN,FM,5.00\n"
            + "1,Malo,abc,,0.600000,,88.5,88.5,023,NN,FM,5.00\n"
            + "2,Dos,145.600000,-,0.600000,Tone,88.5,88.5,023,NN,FM,5.00\n";

        // Act
        JsonElement previa = await Cuerpo(await Enviar(HttpMethod.Post, "memorias/previsualizar", new { contenido = csv, formato = "auto" }));
        HttpResponseMessage importada = await Enviar(HttpMethod.Post, "memorias/importar", new { contenido = csv, formato = "auto", grupo = "Locales", politica = "omitir" });
        JsonElement j = await Cuerpo(importada);
        JsonElement lista = await Cuerpo(await Enviar(HttpMethod.Get, "memorias?grupo=Locales"));

        // Assert
        previa.GetProperty("validas").GetInt32().Should().Be(2);
        previa.GetProperty("rechazadas").GetArrayLength().Should().Be(1);
        importada.StatusCode.Should().Be(HttpStatusCode.OK);
        j.GetProperty("importadas").GetInt32().Should().Be(2);
        j.GetProperty("rechazadas")[0].GetProperty("linea").GetInt32().Should().Be(3);
        j.GetProperty("columnasIgnoradas").EnumerateArray().Select(c => c.GetString()).Should().Contain("TStep");
        lista.GetProperty("memorias").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task Memorias_ImportarFicheroVacioOCabeceraDesconocida_Devuelve400()
    {
        // Act
        HttpResponseMessage vacio = await Enviar(HttpMethod.Post, "memorias/importar", new { contenido = "", formato = "auto" });
        HttpResponseMessage rara = await Enviar(HttpMethod.Post, "memorias/importar", new { contenido = "a,b\n1,2\n", formato = "auto" });

        // Assert
        vacio.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Cuerpo(vacio)).GetProperty("codigoMensaje").GetString().Should().Be("Mem_Err_FicheroVacio");
        rara.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Cuerpo(rara)).GetProperty("codigoMensaje").GetString().Should().Be("Mem_Err_CabeceraDesconocida");
    }

    [Fact]
    public async Task Memorias_FicheroDeMasDeCincoMegas_Devuelve413()
    {
        // Arrange
        string enorme = "Location,Name,Frequency\n" + new string('a', 5 * 1024 * 1024 + 100);

        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "memorias/importar", new { contenido = enorme, formato = "chirp" });

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await Cuerpo(r)).GetProperty("codigoMensaje").GetString().Should().Be("Mem_Err_FicheroGrande");
    }

    [Fact]
    public async Task Memorias_ExportarYAvisos_ChirpAvisaDeCamposSinEquivalenteYElPropioNo()
    {
        // Arrange
        await Enviar(HttpMethod.Post, "memorias", Memoria("R", 145_600_000, "Repetidores"));

        // Act
        HttpResponseMessage chirp = await Enviar(HttpMethod.Get, "memorias/exportar?formato=chirp");
        string texto = await chirp.Content.ReadAsStringAsync();
        JsonElement avisosChirp = await Cuerpo(await Enviar(HttpMethod.Get, "memorias/exportar/avisos?formato=chirp"));
        JsonElement avisosPropio = await Cuerpo(await Enviar(HttpMethod.Get, "memorias/exportar/avisos?formato=propio"));

        // Assert
        chirp.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        texto.Should().StartWith("Location,Name,Frequency");
        texto.Should().Contain("145.600000");
        avisosChirp.EnumerateArray().Select(a => a.GetProperty("campo").GetString()).Should().Contain("Grupo");
        avisosPropio.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Memorias_AplicarSinRadioConectada_Devuelve503ConMotivo()
    {
        // Arrange
        JsonElement m = await Cuerpo(await Enviar(HttpMethod.Post, "memorias", Memoria("R", 145_600_000)));

        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "memorias/" + m.GetProperty("id").GetString() + "/aplicar");

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await Cuerpo(r)).GetProperty("codigoMensaje").GetString().Should().Be("Mem_Err_SinRadio");
    }

    [Fact]
    public async Task Externas_SinConfigurar_ExplicanComoActivarseYNoLanzanNada()
    {
        // Act
        JsonElement estado = await Cuerpo(await Enviar(HttpMethod.Get, "externas/estado"));
        HttpResponseMessage lanzar = await Enviar(HttpMethod.Post, "externas/satdump/lanzar", new { satelite = "NOAA 19" });
        HttpResponseMessage simular = await Enviar(HttpMethod.Post, "externas/nec/simular", new { tipo = "dipolo", frecuenciaMhz = 7.1, alturaMetros = 10, radioHiloMm = 1, elementos = 3 });
        HttpResponseMessage satDesconocido = await Enviar(HttpMethod.Post, "externas/satdump/preparar", new { satelite = "ISS" });
        HttpResponseMessage rutaRelativa = await Enviar(HttpMethod.Put, "externas/satdump", new { ruta = "satdump", licenciaAceptada = true });

        // Assert
        estado.GetProperty("satdump").GetProperty("configurado").GetBoolean().Should().BeFalse();
        estado.GetProperty("satdump").GetProperty("licencia").GetString().Should().Contain("GPL");
        estado.GetProperty("nec").GetProperty("configurado").GetBoolean().Should().BeFalse();
        lanzar.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await Cuerpo(lanzar)).GetProperty("codigoMensaje").GetString().Should().Be("Sat_Err_NoConfigurada");
        simular.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        satDesconocido.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        rutaRelativa.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Externas_PrepararRecepcion_DevuelveLosParametrosDelPasoSinLanzarNada()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "externas/satdump/preparar", new { satelite = "NOAA 19", aos = DateTimeOffset.UtcNow.AddHours(1), los = DateTimeOffset.UtcNow.AddHours(1).AddMinutes(12) });
        JsonElement j = await Cuerpo(r);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        j.GetProperty("pipeline").GetString().Should().Be("noaa_apt");
        j.GetProperty("frecuenciaHz").GetInt64().Should().Be(137_100_000);
        j.GetProperty("argumentos")[0].GetString().Should().Be("live");
    }

    [Fact]
    public async Task Externas_ImagenConRutaQueSaleDeLaCarpeta_Devuelve404()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Get, "externas/satdump/sesiones/abc/imagen?ruta=..%2F..%2Fsecreto.png");

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("Calculadoras", "es", "Calculadoras de antena y línea de transmisión")]
    [InlineData("Calculadoras", "en", "Antenna and transmission line calculators")]
    [InlineData("Memorias", "es", "Libreta de memorias de radio")]
    [InlineData("Memorias", "en", "Radio memory book")]
    [InlineData("MemoriasImprimir", "es", "Hoja de memorias")]
    [InlineData("HerramientasExternas", "es", "Herramientas externas opcionales")]
    [InlineData("HerramientasExternas", "en", "Optional external tools")]
    public async Task Pantallas_SalenEnElIdiomaPedidoSinClavesTecnicasYConLosTextosParaElScript(string accion, string cultura, string titulo)
    {
        // Act
        HttpResponseMessage r = await _cliente.GetAsync($"/{cultura}/Operacion/{accion}");
        string html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain(titulo);
        html.Should().Contain("id=\"hx-textos\"");
        Regex.IsMatch(html.Split("id=\"hx-textos\"")[0], @">HX_[A-Za-z_]+<").Should().BeFalse("no se debe ver ninguna clave tecnica");
    }

    [Fact]
    public async Task Navegacion_IncluyeLosTresEnlacesNuevosEnEspanolEIngles()
    {
        // Act
        string es = WebUtility.HtmlDecode(await (await _cliente.GetAsync("/es/Operacion/Herramientas")).Content.ReadAsStringAsync());
        string en = WebUtility.HtmlDecode(await (await _cliente.GetAsync("/en/Operacion/Herramientas")).Content.ReadAsStringAsync());

        // Assert
        es.Should().Contain("Calculadoras de antena").And.Contain("Memorias de radio").And.Contain("Herramientas externas");
        en.Should().Contain("Antenna calculators").And.Contain("Radio memories").And.Contain("External tools");
    }

    [Fact]
    public async Task Herramientas_LasHerramientasExistentesSeConservan()
    {
        // Act
        string html = await (await _cliente.GetAsync("/es/Operacion/Herramientas")).Content.ReadAsStringAsync();

        // Assert
        html.Should().Contain("potencia-dbm").And.Contain("distancia-grid-a");
    }
}
