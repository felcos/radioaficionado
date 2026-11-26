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
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Tests.Integracion;

namespace RadioAficionado.Servicio.Tests.Interoperabilidad;

/// <summary>
/// Pantallas y API locales de interoperabilidad con el Servicio real: roster, mapa, ajustes, Wavelog, ADIF, prefijos, grabaciones,
/// proteccion de la cabecera del panel e i18n. La configuracion, las credenciales y la carpeta de grabaciones son de prueba.
/// </summary>
[Trait("Category", "Integration")]
public sealed class InteroperabilidadIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private const string ClaveSecreta = "wl-CLAVE-SECRETA-INTEGRACION";
    private readonly HttpClient _cliente;
    private readonly AlmacenEnMemoriaServicio _almacen = new();
    private readonly string _carpetaGrabaciones = Path.Combine(Path.GetTempPath(), "ra-grab-" + Guid.NewGuid().ToString("N"));

    public InteroperabilidadIntegracionTests(WebApplicationFactory<Program> factory)
    {
        // El nombre se calcula una sola vez: todas las peticiones (cada una con su ambito) comparten la misma base en memoria.
        string nombreBaseDeDatos = "TestDb_" + Guid.NewGuid().ToString("N");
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
                services.AddDbContext<ContextoRadioAficionado>(opciones => opciones.UseInMemoryDatabase(nombreBaseDeDatos));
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
                services.RemoveAll<GrabadorUdp>();
                services.AddSingleton(proveedor => new GrabadorUdp(proveedor.GetRequiredService<MonitorUdp>(), _carpetaGrabaciones));
            });
        }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpetaGrabaciones))
        {
            Directory.Delete(_carpetaGrabaciones, true);
        }
    }

    private static HttpRequestMessage Peticion(HttpMethod metodo, string url, string? json = null, bool conCabecera = true)
    {
        HttpRequestMessage peticion = new(metodo, url);
        if (conCabecera)
        {
            peticion.Headers.Add(RequiereCabeceraInteropAttribute.NombreCabecera, "1");
        }

        if (json is not null)
        {
            peticion.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return peticion;
    }

    private async Task<(HttpStatusCode Estado, JsonElement Cuerpo, string Texto)> EnviarAsync(HttpMethod metodo, string url, string? json = null, bool conCabecera = true)
    {
        HttpResponseMessage respuesta = await _cliente.SendAsync(Peticion(metodo, url, json, conCabecera));
        string texto = await respuesta.Content.ReadAsStringAsync();
        JsonElement cuerpo = default;
        if (!string.IsNullOrWhiteSpace(texto) && texto.TrimStart().StartsWith('{') || texto.TrimStart().StartsWith('['))
        {
            using JsonDocument documento = JsonDocument.Parse(texto);
            cuerpo = documento.RootElement.Clone();
        }

        return (respuesta.StatusCode, cuerpo, texto);
    }

    // ------------------------------------------------------------ Paginas

    [Theory]
    [InlineData("/Operacion/Roster", "int-roster-raiz", "roster.js")]
    [InlineData("/Operacion/MapaVivo", "int-mapa-vivo", "mapaVivo.js")]
    [InlineData("/Operacion/Interoperabilidad", "int-raiz", "interoperabilidad.js")]
    public async Task Paginas_EnEspanol_SeSirvenConTextosEstadosYScripts(string ruta, string idRaiz, string script)
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync(ruta);
        string html = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain(idRaiz).And.Contain("int-textos").And.Contain(script).And.Contain("interoperabilidad.css");
        html.Should().Contain("int-estado-carga").And.Contain("int-estado-error", "estados de carga y error (Art. 12)");
    }

    [Fact]
    public async Task Roster_EnEspanolEIngles_MuestraLosTextosDeCadaIdioma()
    {
        // Act
        string es = await _cliente.GetStringAsync("/Operacion/Roster");
        string en = await _cliente.GetStringAsync("/en/Operacion/Roster");

        // Assert
        es.Should().Contain("Lista de llamadas (roster)").And.Contain("Todav").And.Contain("no hay decodificaciones");
        en.Should().Contain("Call roster").And.Contain("No decodes yet");
    }

    [Fact]
    public async Task Navegacion_IncluyeLosEnlacesALasPantallasNuevas()
    {
        // Act
        string html = await _cliente.GetStringAsync("/Operacion/Roster");

        // Assert
        html.Should().Contain("/Operacion/Roster").And.Contain("/Operacion/MapaVivo").And.Contain("/Operacion/Interoperabilidad");
    }

    [Fact]
    public async Task Roster_ElRosterTieneEstadoVacioConExplicacionYFiltrosAccesibles()
    {
        // Act
        string html = await _cliente.GetStringAsync("/Operacion/Roster");

        // Assert
        html.Should().Contain("int-estado-vacio").And.Contain("int-f-solo-cq").And.Contain("int-f-solo-necesarias").And.Contain("aria-live");
        html.Should().Contain("scope=\"col\"");
    }

    // ------------------------------------------------------------ Roster y mapa API

    [Fact]
    public async Task ApiRoster_SinEstaciones_DevuelveListaVaciaYAvisos()
    {
        // Act
        (HttpStatusCode estado, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Get, "/api/roster");

        // Assert
        estado.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("total").GetInt32().Should().Be(0);
        cuerpo.GetProperty("tienePosicionPropia").GetBoolean().Should().BeFalse();
        cuerpo.GetProperty("ajustes").GetProperty("caducidadMin").GetInt32().Should().Be(15);
    }

    [Fact]
    public async Task ApiRoster_Mapa_DevuelveAjustesPorDefectoDelMapa()
    {
        // Act
        (HttpStatusCode estado, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Get, "/api/roster/mapa");

        // Assert
        estado.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("ajustes").GetProperty("edadMaxMin").GetInt32().Should().Be(30);
        cuerpo.GetProperty("ajustes").GetProperty("teselasEnLinea").GetBoolean().Should().BeFalse("las teselas en linea estan desactivadas por defecto");
    }

    [Fact]
    public async Task ApiRoster_GuardarAjustesSinCabecera_Devuelve403()
    {
        // Act
        (HttpStatusCode estado, _, _) = await EnviarAsync(HttpMethod.Put, "/api/roster/ajustes", "{}", conCabecera: false);

        // Assert
        estado.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ApiRoster_GuardarAjustesInvalidos_Devuelve400ConElCampo()
    {
        // Arrange
        string json = "{\"roster\":{\"caducidadMin\":500,\"alertas\":{\"activas\":true,\"sonido\":true,\"categorias\":[],\"maximoPorMinuto\":6,\"repeticionMin\":10}},\"mapa\":{\"edadMaxMin\":30,\"colorPor\":\"necesidad\",\"mostrarTrayectos\":true,\"mostrarLineaGris\":true,\"teselasEnLinea\":false}}";

        // Act
        (HttpStatusCode estado, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Put, "/api/roster/ajustes", json);

        // Assert
        estado.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("mensaje").GetString().Should().Contain("caducidadMin");
    }

    [Fact]
    public async Task ApiRoster_PresetsSeGuardanSeListanYSeBorran()
    {
        // Act
        (HttpStatusCode guardado, _, _) = await EnviarAsync(HttpMethod.Post, "/api/roster/presets", "{\"nombre\":\"Solo DX CW\",\"soloCq\":true,\"soloNecesarias\":true,\"soloDx\":true,\"banda\":\"20m\",\"modificador\":\"Dx\"}");
        (_, JsonElement lista, _) = await EnviarAsync(HttpMethod.Get, "/api/roster/presets");
        (HttpStatusCode borrado, _, _) = await EnviarAsync(HttpMethod.Delete, "/api/roster/presets/Solo%20DX%20CW");
        (HttpStatusCode noExiste, _, _) = await EnviarAsync(HttpMethod.Delete, "/api/roster/presets/Solo%20DX%20CW");

        // Assert
        guardado.Should().Be(HttpStatusCode.OK);
        lista.GetArrayLength().Should().Be(1);
        lista[0].GetProperty("nombre").GetString().Should().Be("Solo DX CW");
        lista[0].GetProperty("banda").GetString().Should().Be("20m");
        borrado.Should().Be(HttpStatusCode.OK);
        noExiste.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("{\"nombre\":\"\"}")]
    [InlineData("{\"nombre\":\"ok\",\"modificador\":\"Inventado\"}")]
    public async Task ApiRoster_PresetInvalido_Devuelve400(string json)
    {
        // Act
        (HttpStatusCode estado, _, _) = await EnviarAsync(HttpMethod.Post, "/api/roster/presets", json);

        // Assert
        estado.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ApiRoster_ResponderAEstacionInexistente_Devuelve404YSinCabecera403()
    {
        // Act
        (HttpStatusCode noExiste, _, _) = await EnviarAsync(HttpMethod.Post, "/api/roster/responder", "{\"clave\":\"NADA|20m\"}");
        (HttpStatusCode sinCabecera, _, _) = await EnviarAsync(HttpMethod.Post, "/api/roster/responder", "{\"clave\":\"NADA|20m\"}", conCabecera: false);
        (HttpStatusCode vacio, _, _) = await EnviarAsync(HttpMethod.Post, "/api/roster/responder", "{}");

        // Assert
        noExiste.Should().Be(HttpStatusCode.NotFound);
        sinCabecera.Should().Be(HttpStatusCode.Forbidden);
        vacio.Should().Be(HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------ UDP

    [Fact]
    public async Task ApiUdp_Estado_EnLosValoresPorDefectoElReceptorEstaDesactivadoYElDestinoEsLocal()
    {
        // Act
        (HttpStatusCode estado, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/udp/estado");

        // Assert
        estado.Should().Be(HttpStatusCode.OK);
        JsonElement ajustes = cuerpo.GetProperty("ajustes");
        ajustes.GetProperty("receptorActivo").GetBoolean().Should().BeFalse();
        ajustes.GetProperty("escucharEnRed").GetBoolean().Should().BeFalse();
        ajustes.GetProperty("destinos")[0].GetString().Should().Be("127.0.0.1:2237");
        cuerpo.GetProperty("avisoRed").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task ApiUdp_AbrirElUdpALaRed_MuestraElAvisoYSeGuarda()
    {
        // Arrange: puerto efimero propio (un 2238 fijo choca con WSJT-X o GridTracker reales y con ejecuciones en paralelo)
        int puertoEfimero = ApoyoRed.PuertoLibre();
        string json = "{\"emisorActivo\":true,\"destinos\":[\"127.0.0.1:2237\"],\"multicastActivo\":false,\"grupoMulticast\":\"224.0.0.1\",\"idAplicacion\":\"RadioAficionado\",\"esquemaMaximo\":3,\"permitirOrdenesTransmisionLocales\":true,\"permitirOrdenesTransmisionDesdeRed\":false,\"permitirEmisionDeDemo\":false,\"receptorActivo\":true,\"puertoReceptor\":" + puertoEfimero + ",\"escucharEnRed\":true,\"receptorMulticast\":false,\"maxDatagramasPorSegundo\":100,\"maxBytesDatagrama\":2048,\"toleranciaDuplicadoMin\":5,\"guardarContactosRecibidos\":true}";

        // Act
        (HttpStatusCode guardado, _, _) = await EnviarAsync(HttpMethod.Put, "/api/interop/udp/ajustes", json);
        (_, JsonElement estado, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/udp/estado");

        // Assert
        guardado.Should().Be(HttpStatusCode.OK);
        estado.GetProperty("avisoRed").GetBoolean().Should().BeTrue();
        estado.GetProperty("ajustes").GetProperty("puertoReceptor").GetInt32().Should().Be(puertoEfimero);
    }

    [Theory]
    [InlineData("\"destinos\":[\"no-es-una-direccion\"]", "udp.destinos")]
    [InlineData("\"puertoReceptor\":80", "udp.puertoReceptor")]
    [InlineData("\"esquemaMaximo\":9", "udp.esquemaMaximo")]
    [InlineData("\"maxDatagramasPorSegundo\":0", "udp.maxDatagramasPorSegundo")]
    [InlineData("\"maxBytesDatagrama\":10", "udp.maxBytesDatagrama")]
    [InlineData("\"multicastActivo\":true,\"grupoMulticast\":\"10.0.0.1\"", "udp.grupoMulticast")]
    public async Task ApiUdp_AjustesInvalidos_Devuelve400ConElMotivo(string fragmento, string campo)
    {
        // Arrange
        string baseJson = "{\"emisorActivo\":true,\"destinos\":[\"127.0.0.1:2237\"],\"multicastActivo\":false,\"grupoMulticast\":\"224.0.0.1\",\"esquemaMaximo\":3,\"permitirOrdenesTransmisionLocales\":true,\"permitirOrdenesTransmisionDesdeRed\":false,\"receptorActivo\":false,\"puertoReceptor\":2237,\"escucharEnRed\":false,\"maxDatagramasPorSegundo\":100,\"maxBytesDatagrama\":2048,\"toleranciaDuplicadoMin\":5}";
        JsonElement raiz = JsonDocument.Parse(baseJson).RootElement;
        Dictionary<string, JsonElement> mezcla = raiz.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
        JsonElement cambios = JsonDocument.Parse("{" + fragmento + "}").RootElement;
        foreach (JsonProperty p in cambios.EnumerateObject())
        {
            mezcla[p.Name] = p.Value.Clone();
        }

        // Act
        (HttpStatusCode estado, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Put, "/api/interop/udp/ajustes", JsonSerializer.Serialize(mezcla));

        // Assert
        estado.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("mensaje").GetString().Should().Contain(campo);
    }

    [Fact]
    public async Task ApiUdp_GuardarSinCabecera_Devuelve403()
    {
        // Act
        (HttpStatusCode estado, _, _) = await EnviarAsync(HttpMethod.Put, "/api/interop/udp/ajustes", "{}", conCabecera: false);

        // Assert
        estado.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ApiUdp_Probar_ExplicaCadaComponenteConCausaYAccion()
    {
        // Act
        (HttpStatusCode estado, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/udp/probar");

        // Assert
        estado.Should().Be(HttpStatusCode.OK);
        cuerpo.GetArrayLength().Should().BeGreaterThan(1);
        foreach (JsonElement diagnostico in cuerpo.EnumerateArray())
        {
            diagnostico.GetProperty("causa").GetString().Should().NotBeNullOrWhiteSpace();
            diagnostico.GetProperty("estado").GetString().Should().BeOneOf("correcto", "aviso", "error", "desactivado");
        }
    }

    [Fact]
    public async Task ApiUdp_MonitorYTexto_DevuelvenFormatoValido()
    {
        // Act
        (HttpStatusCode monitor, JsonElement lista, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/udp/monitor?max=50");
        HttpResponseMessage texto = await _cliente.GetAsync("/api/interop/udp/monitor/texto");

        // Assert
        monitor.Should().Be(HttpStatusCode.OK);
        lista.ValueKind.Should().Be(JsonValueKind.Array);
        texto.StatusCode.Should().Be(HttpStatusCode.OK);
        texto.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");
    }

    // ------------------------------------------------------------ Grabaciones

    [Fact]
    public async Task ApiGrabaciones_IniciarDetenerYListar_Funciona()
    {
        // Act
        (HttpStatusCode inicio, JsonElement creada, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/udp/grabaciones/iniciar", "{\"nombre\":\"mi prueba!\"}");
        (HttpStatusCode segundo, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/udp/grabaciones/iniciar", "{\"nombre\":\"otra\"}");
        (HttpStatusCode parada, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/udp/grabaciones/detener");
        (_, JsonElement lista, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/udp/grabaciones");

        // Assert
        inicio.Should().Be(HttpStatusCode.OK);
        creada.GetProperty("nombre").GetString().Should().Be("mipueba.rudp".Replace("pueba", "prueba"));
        segundo.Should().Be(HttpStatusCode.Conflict);
        parada.Should().Be(HttpStatusCode.OK);
        lista.GetProperty("ficheros").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task ApiGrabaciones_ReproducirFicheroDanadoOInexistente_Devuelve422SinAlterarDatos()
    {
        // Arrange
        Directory.CreateDirectory(_carpetaGrabaciones);
        await File.WriteAllTextAsync(Path.Combine(_carpetaGrabaciones, "danada.rudp"), "esto no es una grabacion\n{roto");

        // Act
        (HttpStatusCode danada, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/udp/grabaciones/reproducir", "{\"nombre\":\"danada\"}");
        (HttpStatusCode inexistente, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/udp/grabaciones/reproducir", "{\"nombre\":\"nada\"}");
        (HttpStatusCode sinNombre, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/udp/grabaciones/reproducir", "{}");

        // Assert
        danada.Should().Be(HttpStatusCode.UnprocessableEntity);
        cuerpo.GetProperty("mensaje").GetString().Should().NotBeNullOrWhiteSpace();
        inexistente.Should().Be(HttpStatusCode.UnprocessableEntity);
        sinNombre.Should().Be(HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------ N1MM y Wavelog

    [Fact]
    public async Task ApiN1mm_PorDefectoTodoDesactivadoYLosAjustesSeValidan()
    {
        // Act
        (_, JsonElement porDefecto, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/n1mm/ajustes");
        (HttpStatusCode invalido, _, _) = await EnviarAsync(HttpMethod.Put, "/api/interop/n1mm/ajustes", "{\"emisionActiva\":true,\"destinoEmision\":\"basura\",\"recepcionActiva\":false,\"puertoRecepcion\":12060}");
        (HttpStatusCode valido, _, _) = await EnviarAsync(HttpMethod.Put, "/api/interop/n1mm/ajustes", "{\"emisionActiva\":true,\"destinoEmision\":\"127.0.0.1:12060\",\"recepcionActiva\":false,\"puertoRecepcion\":12060,\"maxDatagramasPorSegundo\":100,\"maxBytes\":16384}");

        // Assert
        porDefecto.GetProperty("emisionActiva").GetBoolean().Should().BeFalse();
        porDefecto.GetProperty("recepcionActiva").GetBoolean().Should().BeFalse();
        invalido.Should().Be(HttpStatusCode.BadRequest);
        valido.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ApiWavelog_LaClaveSeGuardaCifradaEnElAlmacenYNuncaSeDevuelve()
    {
        // Act
        (HttpStatusCode guardado, string respuestaGuardado) = await EnviarTextoAsync(HttpMethod.Put, "/api/interop/wavelog/credenciales", $"{{\"url\":\"https://wavelog.ejemplo.test\",\"clave\":\"{ClaveSecreta}\"}}");
        (HttpStatusCode estado, string textoEstado) = await EnviarTextoAsync(HttpMethod.Get, "/api/interop/wavelog/estado");
        string html = await _cliente.GetStringAsync("/Operacion/Interoperabilidad");

        // Assert
        guardado.Should().Be(HttpStatusCode.OK);
        estado.Should().Be(HttpStatusCode.OK);
        _almacen.Secretos.Values.Should().Contain(ClaveSecreta);
        respuestaGuardado.Should().NotContain(ClaveSecreta);
        textoEstado.Should().NotContain(ClaveSecreta);
        html.Should().NotContain(ClaveSecreta);
        textoEstado.Should().Contain("\"configurado\":true").And.Contain("https://wavelog.ejemplo.test");
    }

    private async Task<(HttpStatusCode Estado, string Texto)> EnviarTextoAsync(HttpMethod metodo, string url, string? json = null)
    {
        HttpResponseMessage respuesta = await _cliente.SendAsync(Peticion(metodo, url, json));
        return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("{\"url\":\"ftp://x.test\",\"clave\":\"k\"}")]
    [InlineData("{\"url\":\"\",\"clave\":\"k\"}")]
    [InlineData("{\"url\":\"https://usuario:clave@x.test\",\"clave\":\"k\"}")]
    public async Task ApiWavelog_DireccionInvalida_Devuelve400(string json)
    {
        // Act
        (HttpStatusCode estado, _, _) = await EnviarAsync(HttpMethod.Put, "/api/interop/wavelog/credenciales", json);

        // Assert
        estado.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ApiWavelog_ProbarSinConfigurar_Devuelve400ConElMotivo()
    {
        // Act
        (HttpStatusCode estado, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/wavelog/probar");

        // Assert
        estado.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("mensaje").GetString().Should().Contain("Falta");
    }

    [Fact]
    public async Task ApiWavelog_SubirSinActivar_Devuelve400YSinCabecera403()
    {
        // Act
        (HttpStatusCode desactivado, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/wavelog/subir", "{}");
        (HttpStatusCode sinCabecera, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/wavelog/subir", "{}", conCabecera: false);

        // Assert
        desactivado.Should().Be(HttpStatusCode.BadRequest);
        sinCabecera.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ApiWavelog_SubirActivadoYOtraVezMientrasSigue_AceptaYDespuesDevuelve409()
    {
        // Arrange
        await EnviarAsync(HttpMethod.Put, "/api/interop/wavelog/ajustes", "{\"activo\":true,\"modoAutomatico\":false,\"perfilEstacion\":\"1\",\"tamanoLote\":100,\"esperaInicialSeg\":30,\"esperaMaximaSeg\":900,\"maximoIntentos\":8}");

        // Act
        (HttpStatusCode primera, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/wavelog/subir", "{}");
        (HttpStatusCode segunda, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/wavelog/subir", "{}");
        (HttpStatusCode rangoInvalido, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/wavelog/subir", "{\"desde\":\"2026-02-30\",\"hasta\":\"2026-03-01\"}");

        // Assert
        primera.Should().Be(HttpStatusCode.Accepted);
        segunda.Should().Be(HttpStatusCode.Conflict);
        cuerpo.GetProperty("mensaje").GetString().Should().Be("Subida en curso");
        rangoInvalido.Should().Be(HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------ ADIF

    private async Task<(HttpStatusCode Estado, JsonElement Cuerpo)> SubirAdifAsync(string nombre, string contenido, bool conCabecera = true)
    {
        using MultipartFormDataContent formulario = new();
        ByteArrayContent archivo = new(Encoding.UTF8.GetBytes(contenido));
        archivo.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        formulario.Add(archivo, "archivo", nombre);
        HttpRequestMessage peticion = new(HttpMethod.Post, "/api/interop/adif/importar") { Content = formulario };
        if (conCabecera)
        {
            peticion.Headers.Add(RequiereCabeceraInteropAttribute.NombreCabecera, "1");
        }

        HttpResponseMessage respuesta = await _cliente.SendAsync(peticion);
        string texto = await respuesta.Content.ReadAsStringAsync();
        JsonElement cuerpo = default;
        if (texto.TrimStart().StartsWith('{'))
        {
            cuerpo = JsonDocument.Parse(texto).RootElement.Clone();
        }

        return (respuesta.StatusCode, cuerpo);
    }

    [Fact]
    public async Task ApiAdif_ImportarDosVeces_ElResumenIndicaNuevosYLaSegundaNoCreaNada()
    {
        // Arrange
        string adif = "<adif_ver:5>3.1.4<eoh>\n<call:6>DL1ABC<qso_date:8>20250302<time_on:6>183000<freq:9>14.074000<mode:3>FT8<submode:4>XXXX<eor>\n<call:5>F5ABC<qso_date:8>20250302<time_on:6>184000<freq:9>14.074000<mode:3>FT8<eor>\n";

        // Act
        (HttpStatusCode primera, JsonElement r1) = await SubirAdifAsync("log.adi", adif);
        (HttpStatusCode segunda, JsonElement r2) = await SubirAdifAsync("log.adi", adif);
        (_, _, string exportado) = await EnviarAsync(HttpMethod.Get, "/api/interop/adif/exportar?perfil=log4om");

        // Assert
        primera.Should().Be(HttpStatusCode.OK);
        r1.GetProperty("nuevos").GetInt32().Should().Be(2);
        segunda.Should().Be(HttpStatusCode.OK);
        r2.GetProperty("nuevos").GetInt32().Should().Be(0);
        r2.GetProperty("duplicados").GetInt32().Should().Be(2);
        exportado.Should().Contain("<ADIF_VER:5>3.1.6").And.Contain("DL1ABC").And.Contain("<SUBMODE:4>XXXX", "los campos desconocidos se reexportan sin cambios");
    }

    [Fact]
    public async Task ApiAdif_ExportarConRango_SoloContieneEseRango()
    {
        // Arrange
        await SubirAdifAsync("a.adi", "<eoh><call:6>EA7YYY<qso_date:8>20250302<time_on:6>183000<freq:9>14.074000<mode:3>FT8<eor><call:6>EA7ZZZ<qso_date:8>20250602<time_on:6>184000<freq:9>14.074000<mode:3>FT8<eor>");

        // Act
        (_, _, string marzo) = await EnviarAsync(HttpMethod.Get, "/api/interop/adif/exportar?desde=2025-03-01&hasta=2025-03-31");
        (HttpStatusCode invalida, _, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/adif/exportar?desde=ayer");

        // Assert
        marzo.Should().Contain("EA7YYY").And.NotContain("EA7ZZZ");
        invalida.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("log.txt", "<eor>", HttpStatusCode.BadRequest)]
    [InlineData("log.adi", "", HttpStatusCode.BadRequest)]
    [InlineData("log.adi", "esto no tiene ningun registro", HttpStatusCode.UnprocessableEntity)]
    public async Task ApiAdif_FicherosInvalidos_SeRechazanConElCodigoDelContrato(string nombre, string contenido, HttpStatusCode esperado)
    {
        // Act
        (HttpStatusCode estado, _) = await SubirAdifAsync(nombre, contenido);

        // Assert
        estado.Should().Be(esperado);
    }

    [Fact]
    public async Task ApiAdif_ImportarSinCabecera_Devuelve403()
    {
        // Act
        (HttpStatusCode estado, _) = await SubirAdifAsync("log.adi", "<eor>", conCabecera: false);

        // Assert
        estado.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ApiAdif_AjustesIncluyenLaVersionVigenteYLosPerfiles()
    {
        // Act
        (_, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/adif/ajustes");
        (HttpStatusCode invalido, _, _) = await EnviarAsync(HttpMethod.Put, "/api/interop/adif/ajustes", "{\"perfil\":\"otro\",\"carpetaVigilada\":\"\",\"vigilanciaActiva\":false,\"toleranciaDuplicadoMin\":5}");

        // Assert
        cuerpo.GetProperty("versionAdif").GetString().Should().Be("3.1.6");
        cuerpo.GetProperty("perfiles").GetArrayLength().Should().Be(4);
        cuerpo.GetProperty("ajustes").GetProperty("vigilanciaActiva").GetBoolean().Should().BeFalse("la carpeta vigilada esta desactivada por defecto");
        invalido.Should().Be(HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------ Prefijos

    [Fact]
    public async Task ApiPrefijos_FicheroInexistenteODanado_Devuelve422YConservaLaTablaInterna()
    {
        // Arrange
        string danado = Path.Combine(Path.GetTempPath(), "cty-malo-" + Guid.NewGuid().ToString("N") + ".dat");
        await File.WriteAllTextAsync(danado, "esto no es un fichero de prefijos");

        try
        {
            // Act
            (HttpStatusCode inexistente, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/prefijos/cargar", "{\"ruta\":\"C:/no/existe/cty.dat\"}");
            (HttpStatusCode malo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/prefijos/cargar", JsonSerializer.Serialize(new { ruta = danado }));
            (_, JsonElement estado, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/prefijos");

            // Assert
            inexistente.Should().Be(HttpStatusCode.UnprocessableEntity);
            malo.Should().Be(HttpStatusCode.UnprocessableEntity);
            cuerpo.GetProperty("mensaje").GetString().Should().NotBeNullOrWhiteSpace();
            estado.GetProperty("personalizada").GetBoolean().Should().BeFalse();
        }
        finally
        {
            File.Delete(danado);
        }
    }

    [Fact]
    public async Task ApiPrefijos_FicheroValido_SeCargaYSeMuestraSuVersionYSePuedeRestablecer()
    {
        // Arrange
        StringBuilder cty = new();
        for (int i = 0; i < 60; i++)
        {
            string prefijo = "A" + (char)('A' + i % 26) + (i / 26);
            cty.Append($"Pais {i}:   14:  27:  EU:   40.00:     4.00:    -1.0:  {prefijo}:\n    {prefijo},=XX{i}ZZ;\n");
        }

        cty.Append("Pais extra:   14:  27:  EU:   40.00:     4.00:    -1.0:  ZZ:\n    ZZ,VER20260102;\n");
        string ruta = Path.Combine(Path.GetTempPath(), "cty-ok-" + Guid.NewGuid().ToString("N") + ".dat");
        await File.WriteAllTextAsync(ruta, cty.ToString());

        try
        {
            // Act
            (HttpStatusCode carga, JsonElement resultado, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/prefijos/cargar", JsonSerializer.Serialize(new { ruta }));
            (_, JsonElement estado, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/prefijos");
            (HttpStatusCode restablecer, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/prefijos/restablecer");
            (_, JsonElement despues, _) = await EnviarAsync(HttpMethod.Get, "/api/interop/prefijos");

            // Assert
            carga.Should().Be(HttpStatusCode.OK);
            resultado.GetProperty("version").GetString().Should().Be("2026-01-02");
            estado.GetProperty("personalizada").GetBoolean().Should().BeTrue();
            estado.GetProperty("entidades").GetInt32().Should().Be(61);
            restablecer.Should().Be(HttpStatusCode.OK);
            despues.GetProperty("personalizada").GetBoolean().Should().BeFalse();
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    [Fact]
    public async Task ApiPrefijos_CargarSinCabecera_Devuelve403()
    {
        // Act
        (HttpStatusCode estado, _, _) = await EnviarAsync(HttpMethod.Post, "/api/interop/prefijos/cargar", "{\"ruta\":\"x\"}", conCabecera: false);

        // Assert
        estado.Should().Be(HttpStatusCode.Forbidden);
    }
}
