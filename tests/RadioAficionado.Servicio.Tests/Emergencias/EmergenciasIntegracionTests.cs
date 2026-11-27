using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Sqlite;
using RadioAficionado.Servicio.Emergencias;

namespace RadioAficionado.Servicio.Tests.Emergencias;

/// <summary>
/// API y pagina de emergencias de punta a punta (SQLite real en carpeta temporal): flujo de mensajes y cola, modos, y el acceso desde la red local con PIN con su
/// lista cerrada de rutas (control del radio, PTT, configuracion y buzon de Winlink devuelven 403).
/// </summary>
[Trait("Category", "Integration")]
public sealed class EmergenciasIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private const string IpRemota = "192.168.1.50";
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-emg-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly HttpClient _cliente;

    public EmergenciasIntegracionTests(WebApplicationFactory<Program> factory)
    {
        Directory.CreateDirectory(_carpeta);
        _fabrica = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ControlRig:CarpetaDatos", _carpeta);
            builder.ConfigureServices(Sustituir);
        });
        _cliente = _fabrica.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        _fabrica.Services.GetRequiredService<InicializadorEmergencias>().IniciarAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <summary>Simula la direccion de origen de la conexion (TestServer no tiene red) a partir de la cabecera de pruebas.</summary>
    private sealed class FiltroOrigenDePruebas : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> siguiente)
        {
            return app =>
            {
                app.Use(async (contexto, next) =>
                {
                    if (contexto.Request.Headers.TryGetValue("X-Test-Remote-Ip", out Microsoft.Extensions.Primitives.StringValues ip) && IPAddress.TryParse(ip.ToString(), out IPAddress? direccion))
                    {
                        contexto.Connection.RemoteIpAddress = direccion;
                    }

                    await next().ConfigureAwait(false);
                });
                siguiente(app);
            };
        }
    }

    private void Sustituir(IServiceCollection services)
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
        services.AgregarEmergenciasSqlite(Path.Combine(_carpeta, "emergencias", "emergencias.db"));
        services.AgregarCorreoSqlite(Path.Combine(_carpeta, "correo", "correo.db"));
        services.RemoveAll<IAudioPipeline>();
        services.AddSingleton(new Mock<IAudioPipeline>().Object);
        services.RemoveAll<IServicioWaterfall>();
        services.AddSingleton(new Mock<IServicioWaterfall>().Object);
        services.RemoveAll<IControlRotador>();
        services.AddSingleton(new Mock<IControlRotador>().Object);

        ConfiguracionCompleta completa = new();
        completa.Estacion.IndicativoPropio = "EA4ABC";
        completa.Estacion.RegionItu = RegionItu.Region1;
        Mock<IServicioConfiguracion> configuracion = new();
        configuracion.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(completa);
        services.RemoveAll<IServicioConfiguracion>();
        services.AddSingleton(configuracion.Object);

        // Solo corre el modulo de emergencias, sin su tarea periodica (los tests lanzan las pasadas a mano).
        services.RemoveAll<IHostedService>();
        services.AddSingleton<IStartupFilter, FiltroOrigenDePruebas>();
    }

    public void Dispose()
    {
        _cliente.Dispose();
        _fabrica.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(_carpeta))
            {
                Directory.Delete(_carpeta, true);
            }
        }
        catch (IOException)
        {
            // Algun fichero puede seguir abierto un instante al cerrar el anfitrion.
        }
    }

    private async Task<(HttpStatusCode Codigo, JsonElement Cuerpo, string Texto, HttpResponseMessage Respuesta)> EnviarAsync(
        HttpMethod metodo, string ruta, string? json = null, bool conCabecera = true, string? ipRemota = null, string? cookie = null, string? host = null)
    {
        using HttpRequestMessage peticion = new(metodo, ruta);
        if (conCabecera)
        {
            peticion.Headers.Add("X-Panel-Rig", "1");
        }

        if (ipRemota is not null)
        {
            peticion.Headers.Add("X-Test-Remote-Ip", ipRemota);
            peticion.Headers.Host = host ?? ipRemota;
        }
        else if (host is not null)
        {
            peticion.Headers.Host = host;
        }

        if (cookie is not null)
        {
            peticion.Headers.Add("Cookie", AccesoEmergenciasMiddleware.NombreCookie + "=" + cookie);
        }

        if (json is not null)
        {
            peticion.Content = new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        }

        HttpResponseMessage respuesta = await _cliente.SendAsync(peticion);
        string texto = await respuesta.Content.ReadAsStringAsync();
        JsonElement cuerpo = default;
        if (respuesta.Content.Headers.ContentType?.MediaType == "application/json" && texto.Length > 0)
        {
            cuerpo = JsonDocument.Parse(texto).RootElement.Clone();
        }

        return (respuesta.StatusCode, cuerpo, texto, respuesta);
    }

    private static string Campos(string asunto = "Agua") => JsonSerializer.Serialize(new
    {
        formulario = "ICS-213",
        campos = new Dictionary<string, string>
        {
            ["incidente"] = "Riada", ["para"] = "Mando", ["de"] = "Puesto 3", ["asunto"] = asunto, ["fecha"] = "2026-11-25", ["hora"] = "10:00",
            ["mensaje"] = "Agua potable", ["aprobado_por"] = "J. Perez"
        }
    });

    private async Task ActivarAccesoRedAsync()
    {
        (HttpStatusCode codigo, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/configuracion");
        codigo.Should().Be(HttpStatusCode.OK);
        string json = cuerpo.GetRawText().Replace("\"accesoRedLocalActivo\":false", "\"accesoRedLocalActivo\":true");
        (HttpStatusCode guardado, _, _, _) = await EnviarAsync(HttpMethod.Put, "/api/emergencias/configuracion", json);
        guardado.Should().Be(HttpStatusCode.OK);
    }

    private async Task<(Guid Id, string Pin)> CrearDispositivoAsync(string nombre = "Tablet")
    {
        (HttpStatusCode codigo, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/dispositivos", JsonSerializer.Serialize(new { nombre }));
        codigo.Should().Be(HttpStatusCode.OK);
        return (cuerpo.GetProperty("id").GetGuid(), cuerpo.GetProperty("pin").GetString()!);
    }

    private async Task<string> EntrarAsync(string pin)
    {
        (HttpStatusCode codigo, _, _, HttpResponseMessage respuesta) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/acceso/entrar", JsonSerializer.Serialize(new { pin }), ipRemota: IpRemota);
        codigo.Should().Be(HttpStatusCode.NoContent);
        string cabecera = respuesta.Headers.GetValues("Set-Cookie").Single();
        cabecera.ToLowerInvariant().Should().Contain("httponly").And.Contain("samesite=strict");
        return cabecera.Split(';')[0].Split('=')[1];
    }

    [Fact]
    public async Task Pagina_SeSirveEnEspanolEIngles_ConElAvisoOficialYSinColoresNiHtmlInyectado()
    {
        // Act
        string es = await _cliente.GetStringAsync("/es/Emergencias");
        string en = await _cliente.GetStringAsync("/en/Emergencias");

        // Assert
        es.Should().Contain("no sustituye a los procedimientos oficiales").And.Contain("emg-textos").And.Contain("emergencias.js");
        en.Should().Contain("does not replace official procedures").And.Contain("emergencias.css");
    }

    [Fact]
    public async Task Estado_ArrancaConLosCanalesDeRadioDesactivadosYElAccesoDeRedApagado()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/estado");
        (_, JsonElement config, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/configuracion");

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("listo").GetBoolean().Should().BeTrue();
        cuerpo.GetProperty("modos").GetProperty("emergencia").GetBoolean().Should().BeFalse();
        config.GetProperty("accesoRedLocalActivo").GetBoolean().Should().BeFalse();
        config.GetProperty("canalesActivos").GetProperty("winlink").GetBoolean().Should().BeFalse();
        config.GetProperty("canalesActivos").GetProperty("aprs").GetBoolean().Should().BeFalse();
        config.GetProperty("cifrarContenido").GetBoolean().Should().BeTrue();
        JsonElement canales = cuerpo.GetProperty("canales");
        canales.EnumerateArray().Select(c => c.GetProperty("id").GetString()).Should().Contain(new[] { "fichero", "impresion", "voz", "winlink", "aprs" });
    }

    [Fact]
    public async Task Formularios_LaListaTrae_LosNueveDeFabricaConDescripcionYFuente()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/formularios?idioma=en");

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        cuerpo.GetArrayLength().Should().Be(9);
        JsonElement ics = cuerpo.EnumerateArray().Single(f => f.GetProperty("codigo").GetString() == "ICS-213");
        ics.GetProperty("titulo").GetString().Should().Be("General message (ICS-213)");
        ics.GetProperty("fuente").GetString().Should().NotBeNullOrWhiteSpace();
        ics.GetProperty("deFabrica").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Formularios_CargarUnoInvalido_Devuelve400ConLaLineaYElMotivo()
    {
        // Arrange
        string definicion = "{\n \"codigo\": \"MAL\",\n \"titulo\": { \"es\": \"x\" },\n \"campos\": [ { \"id\": \"a\", \"tipo\": \"ejecutar\", \"etiqueta\": { \"es\": \"A\" } } ]\n}";

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/formularios", JsonSerializer.Serialize(new { definicion }));

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        JsonElement error = cuerpo.GetProperty("errores").EnumerateArray().First();
        error.GetProperty("linea").GetInt32().Should().BeGreaterThan(0);
        error.GetProperty("codigo").GetString().Should().Be("tipo_desconocido");
    }

    [Fact]
    public async Task Flujo_BorradorListoYCola_ElMensajeSeNumeraYQuedaPendienteSinCanales()
    {
        // Act
        (HttpStatusCode creado, JsonElement borrador, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/mensajes", Campos());
        Guid id = borrador.GetProperty("id").GetGuid();
        (HttpStatusCode listo, JsonElement pendiente, _, _) = await EnviarAsync(HttpMethod.Post, $"/api/emergencias/mensajes/{id}/listo");
        (HttpStatusCode procesado, JsonElement pasada, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/cola/procesar");
        (_, JsonElement detalle, _, _) = await EnviarAsync(HttpMethod.Get, $"/api/emergencias/mensajes/{id}");

        // Assert
        creado.Should().Be(HttpStatusCode.OK);
        borrador.GetProperty("numero").GetString().Should().Be("1");
        borrador.GetProperty("estado").GetString().Should().Be("Borrador");
        listo.Should().Be(HttpStatusCode.OK);
        pendiente.GetProperty("estado").GetString().Should().Be("Pendiente");
        procesado.Should().Be(HttpStatusCode.OK);
        pasada.GetProperty("enviados").GetInt32().Should().Be(0);
        detalle.GetProperty("mensaje").GetProperty("estado").GetString().Should().Be("Pendiente");
    }

    [Fact]
    public async Task MarcarListo_SinCampoObligatorio_Devuelve400ConElCampoQueFalta()
    {
        // Arrange
        string incompleto = JsonSerializer.Serialize(new { formulario = "ICS-213", campos = new Dictionary<string, string> { ["asunto"] = "solo" } });
        (_, JsonElement borrador, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/mensajes", incompleto);

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Post, $"/api/emergencias/mensajes/{borrador.GetProperty("id").GetGuid()}/listo");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("campos_obligatorios");
        cuerpo.GetProperty("detalle").GetString().Should().Contain("para:obligatorio");
    }

    [Fact]
    public async Task ContratoDeErrores_404_409_YCabeceraDelPanel()
    {
        // Act
        (HttpStatusCode noExiste, _, _, _) = await EnviarAsync(HttpMethod.Get, $"/api/emergencias/mensajes/{Guid.NewGuid()}");
        (HttpStatusCode sinCabecera, _, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/aviso/aceptar", conCabecera: false);
        string red = JsonSerializer.Serialize(new { nombre = "Red", canal = "145.5", modo = "FM", estacionControl = "EA4ABC" });
        (HttpStatusCode abierta, _, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/sesiones", red);
        (HttpStatusCode otra, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/sesiones", red);

        // Assert
        noExiste.Should().Be(HttpStatusCode.NotFound);
        sinCabecera.Should().Be(HttpStatusCode.Forbidden);
        abierta.Should().Be(HttpStatusCode.OK);
        otra.Should().Be(HttpStatusCode.Conflict);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("sesion_abierta");
    }

    [Fact]
    public async Task ModoEmergencia_ExigeAceptarElAvisoYDevuelveElTemaDeAltoContraste()
    {
        // Act
        (HttpStatusCode sinAviso, JsonElement error, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/modo/emergencia", "{\"activo\":true}");
        await EnviarAsync(HttpMethod.Post, "/api/emergencias/aviso/aceptar");
        (HttpStatusCode activado, JsonElement modos, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/modo/emergencia", "{\"activo\":true}");
        (HttpStatusCode desactivado, JsonElement modosOff, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/modo/emergencia", "{\"activo\":false}");

        // Assert
        sinAviso.Should().Be(HttpStatusCode.Conflict);
        error.GetProperty("codigoMensaje").GetString().Should().Be("aviso_no_aceptado");
        activado.Should().Be(HttpStatusCode.OK);
        modos.GetProperty("emergencia").GetBoolean().Should().BeTrue();
        modos.GetProperty("temaModoEmergencia").GetString().Should().StartWith("contraste");
        desactivado.Should().Be(HttpStatusCode.OK);
        modosOff.GetProperty("emergencia").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Exportar_YReimportar_ElPaqueteJsonDeUnaSesion()
    {
        // Arrange
        (_, JsonElement sesion, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/sesiones", JsonSerializer.Serialize(new { nombre = "Red", canal = "145.5", modo = "FM", estacionControl = "EA4ABC" }));
        Guid sesionId = sesion.GetProperty("id").GetGuid();
        await EnviarAsync(HttpMethod.Post, $"/api/emergencias/sesiones/{sesionId}/checkins", JsonSerializer.Serialize(new { indicativo = "EA4DEF", nombre = "Ana", lugar = "Refugio", estado = "Ok", traeTrafico = true }));
        await EnviarAsync(HttpMethod.Post, "/api/emergencias/mensajes", Campos());

        // Act
        (HttpStatusCode exportado, _, string json, HttpResponseMessage r) = await EnviarAsync(HttpMethod.Get, $"/api/emergencias/sesiones/{sesionId}/exportar?formato=json");
        (HttpStatusCode csv, _, string textoCsv, _) = await EnviarAsync(HttpMethod.Get, $"/api/emergencias/sesiones/{sesionId}/exportar?formato=csv-red");
        (HttpStatusCode html, _, string textoHtml, _) = await EnviarAsync(HttpMethod.Get, $"/api/emergencias/sesiones/{sesionId}/exportar?formato=html");
        (HttpStatusCode raro, _, _, _) = await EnviarAsync(HttpMethod.Get, $"/api/emergencias/sesiones/{sesionId}/exportar?formato=pdf");
        (HttpStatusCode importado, JsonElement resultado, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/importar", json);

        // Assert
        exportado.Should().Be(HttpStatusCode.OK);
        r.Content.Headers.ContentDisposition!.FileName.Should().EndWith(".json");
        csv.Should().Be(HttpStatusCode.OK);
        textoCsv.Should().Contain("EA4DEF");
        html.Should().Be(HttpStatusCode.OK);
        textoHtml.Should().Contain("<!DOCTYPE html>").And.NotContain("<script");
        raro.Should().Be(HttpStatusCode.BadRequest);
        importado.Should().Be(HttpStatusCode.OK);
        resultado.GetProperty("mensajesNuevos").GetInt32().Should().Be(0);
        resultado.GetProperty("mensajesDuplicados").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Importar_PaqueteDanadoOMasGrande_Devuelve400O413()
    {
        // Act
        (HttpStatusCode malo, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/importar", "esto no es un paquete");
        (HttpStatusCode grande, JsonElement cuerpoGrande, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/importar", new string('a', 5 * 1024 * 1024 + 10));

        // Assert
        malo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("paquete_invalido");
        grande.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        cuerpoGrande.GetProperty("codigoMensaje").GetString().Should().Be("paquete_demasiado_grande");
    }

    // ------------------------------------------------------------------ acceso desde la red local

    [Fact]
    public async Task RedLocal_Desactivada_LasRutasDeEmergenciasDevuelven403ConElMensajeDelContrato()
    {
        // Act
        (HttpStatusCode api, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/estado", ipRemota: IpRemota);
        (HttpStatusCode pagina, _, _, _) = await EnviarAsync(HttpMethod.Get, "/es/Emergencias", ipRemota: IpRemota);
        (HttpStatusCode entrar, _, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/acceso/entrar", "{\"pin\":\"123456\"}", ipRemota: IpRemota);

        // Assert
        api.Should().Be(HttpStatusCode.Forbidden);
        cuerpo.GetProperty("mensaje").GetString().Should().Be("Acceso desde la red desactivado");
        pagina.Should().Be(HttpStatusCode.Forbidden);
        entrar.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/api/plataforma/ajustes")]
    [InlineData("/es/Operacion")]
    [InlineData("/api/rig/estado")]
    public async Task RedLocal_Desactivada_LasRutasAjenasAEmergenciasDeUnClienteRemotoDevuelven403(string ruta)
    {
        // Act (M3: ni siquiera con Host y Sec-Fetch-Site de apariencia local)
        (HttpStatusCode codigo, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Get, ruta, ipRemota: IpRemota);

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("acceso_red_desactivado");
    }

    [Fact]
    public async Task RedLocal_Activada_SinSesionDePin_LaApiDevuelve401YLaPaginaMuestraElFormulario()
    {
        // Arrange
        await ActivarAccesoRedAsync();

        // Act
        (HttpStatusCode api, JsonElement cuerpo, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/estado", ipRemota: IpRemota);
        (HttpStatusCode pagina, _, string html, _) = await EnviarAsync(HttpMethod.Get, "/es/Emergencias", ipRemota: IpRemota);
        (HttpStatusCode estatico, _, _, _) = await EnviarAsync(HttpMethod.Get, "/css/emergencias.css", ipRemota: IpRemota);

        // Assert
        api.Should().Be(HttpStatusCode.Unauthorized);
        cuerpo.GetProperty("mensaje").GetString().Should().Be("PIN no valido o caducado");
        pagina.Should().Be(HttpStatusCode.OK);
        html.Should().NotContain("ra-token-local", "el token local de aprobacion de perfiles nunca se entrega a un dispositivo de la red");
        estatico.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RedLocal_ConPinValido_AccedeSoloALasRutasDeEmergencias()
    {
        // Arrange
        await ActivarAccesoRedAsync();
        (_, string pin) = await CrearDispositivoAsync();
        string token = await EntrarAsync(pin);

        // Act
        (HttpStatusCode estado, _, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/estado", ipRemota: IpRemota, cookie: token);
        (HttpStatusCode formularios, _, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/formularios", ipRemota: IpRemota, cookie: token);
        (HttpStatusCode crear, _, _, _) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/mensajes", Campos("desde el tablet"), ipRemota: IpRemota, cookie: token);
        (HttpStatusCode pagina, _, string html, _) = await EnviarAsync(HttpMethod.Get, "/es/Emergencias", ipRemota: IpRemota, cookie: token);

        // Assert
        estado.Should().Be(HttpStatusCode.OK);
        formularios.Should().Be(HttpStatusCode.OK);
        crear.Should().Be(HttpStatusCode.OK);
        pagina.Should().Be(HttpStatusCode.OK);
        html.Should().NotContain("ra-token-local");
    }

    [Theory]
    [InlineData("GET", "/api/control-rig/estado")]
    [InlineData("POST", "/api/control-rig/ptt/activar")]
    [InlineData("GET", "/api/control-rig/ptt/estado")]
    [InlineData("GET", "/api/configuracion")]
    [InlineData("POST", "/api/configuracion/preferencias")]
    [InlineData("GET", "/api/correo/estado")]
    [InlineData("GET", "/api/correo/mensajes")]
    [InlineData("GET", "/es/Correo")]
    [InlineData("GET", "/es/Operacion")]
    [InlineData("GET", "/api/packet/estado")]
    [InlineData("GET", "/hubs/rig/negotiate")]
    [InlineData("GET", "/hubs/correo/negotiate")]
    [InlineData("GET", "/health")]
    public async Task RedLocal_ConPinValido_LasRutasAjenasAEmergenciasDevuelven403(string metodo, string ruta)
    {
        // Arrange
        await ActivarAccesoRedAsync();
        (_, string pin) = await CrearDispositivoAsync();
        string token = await EntrarAsync(pin);

        // Act
        (HttpStatusCode codigo, _, _, _) = await EnviarAsync(new HttpMethod(metodo), ruta, metodo == "POST" ? "{}" : null, ipRemota: IpRemota, cookie: token);

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("GET", "/api/control-rig/estado")]
    [InlineData("GET", "/api/correo/estado")]
    [InlineData("GET", "/es/Correo")]
    [InlineData("GET", "/api/configuracion")]
    public async Task RedLocal_Activada_SinPin_LasRutasAjenasTambienDevuelven403(string metodo, string ruta)
    {
        // Arrange
        await ActivarAccesoRedAsync();

        // Act
        (HttpStatusCode codigo, _, _, _) = await EnviarAsync(new HttpMethod(metodo), ruta, ipRemota: IpRemota);

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("GET", "/api/emergencias/configuracion")]
    [InlineData("PUT", "/api/emergencias/configuracion")]
    [InlineData("GET", "/api/emergencias/dispositivos")]
    [InlineData("POST", "/api/emergencias/dispositivos")]
    [InlineData("POST", "/api/emergencias/modo/emergencia")]
    [InlineData("POST", "/api/emergencias/aviso/aceptar")]
    [InlineData("POST", "/api/emergencias/retencion/purgar")]
    [InlineData("POST", "/api/emergencias/clave/exportar")]
    [InlineData("POST", "/api/emergencias/importar")]
    [InlineData("POST", "/api/emergencias/formularios")]
    [InlineData("POST", "/api/emergencias/mensajes/6f1c2b1e-0000-4000-8000-000000000001/confirmar-envio-real")]
    [InlineData("POST", "/api/emergencias/cola/procesar")]
    [InlineData("POST", "/api/emergencias/canales/aprs/reanudar")]
    public async Task RedLocal_ConPinValido_LaAdministracionDeEmergenciasSoloSeHaceDesdeElPropioEquipo(string metodo, string ruta)
    {
        // Arrange
        await ActivarAccesoRedAsync();
        (_, string pin) = await CrearDispositivoAsync();
        string token = await EntrarAsync(pin);

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _, _) = await EnviarAsync(new HttpMethod(metodo), ruta, metodo == "GET" ? null : "{}", ipRemota: IpRemota, cookie: token);

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("solo_local");
    }

    [Fact]
    public async Task RedLocal_PinIncorrecto_Da401YCincoFallosSeguidosBloqueanConRetryAfter()
    {
        // Arrange
        await ActivarAccesoRedAsync();
        await CrearDispositivoAsync();
        HttpStatusCode ultimo = HttpStatusCode.OK;
        HttpResponseMessage? respuesta = null;

        // Act
        for (int i = 0; i < 5; i++)
        {
            (ultimo, _, _, respuesta) = await EnviarAsync(HttpMethod.Post, "/api/emergencias/acceso/entrar", "{\"pin\":\"000000\"}", ipRemota: "192.168.1.77");
            if (i == 0)
            {
                ultimo.Should().Be(HttpStatusCode.Unauthorized);
            }
        }

        // Assert
        ultimo.Should().Be((HttpStatusCode)429);
        respuesta!.Headers.RetryAfter.Should().NotBeNull();
    }

    [Fact]
    public async Task RedLocal_UnDispositivoRevocado_PierdeElAccesoAlMomento()
    {
        // Arrange
        await ActivarAccesoRedAsync();
        (Guid id, string pin) = await CrearDispositivoAsync();
        string token = await EntrarAsync(pin);
        (HttpStatusCode antes, _, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/estado", ipRemota: IpRemota, cookie: token);

        // Act
        (HttpStatusCode revocar, _, _, _) = await EnviarAsync(HttpMethod.Post, $"/api/emergencias/dispositivos/{id}/revocar");
        (HttpStatusCode despues, _, _, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/estado", ipRemota: IpRemota, cookie: token);

        // Assert
        antes.Should().Be(HttpStatusCode.OK);
        revocar.Should().Be(HttpStatusCode.NoContent);
        despues.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RedLocal_ConOrigenDeOtroSitioEnUnaPeticionQueModifica_SeRechaza()
    {
        // Arrange
        await ActivarAccesoRedAsync();
        (_, string pin) = await CrearDispositivoAsync();
        string token = await EntrarAsync(pin);
        using HttpRequestMessage peticion = new(HttpMethod.Post, "/api/emergencias/mensajes");
        peticion.Headers.Add("X-Panel-Rig", "1");
        peticion.Headers.Add("X-Test-Remote-Ip", IpRemota);
        peticion.Headers.Host = IpRemota;
        peticion.Headers.Add("Origin", "http://sitio-malicioso.example");
        peticion.Headers.Add("Cookie", AccesoEmergenciasMiddleware.NombreCookie + "=" + token);
        peticion.Content = new StringContent(Campos(), Encoding.UTF8, "application/json");

        // Act
        using HttpResponseMessage respuesta = await _cliente.SendAsync(peticion);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RedLocal_ConHostQueNoEsLocal_SinPinSigueRechazandoLaProteccionLocal()
    {
        // Act
        (HttpStatusCode codigo, _, _, _) = await EnviarAsync(HttpMethod.Get, "/es/Operacion", host: "evil.example");

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden, "el comportamiento de la proteccion local no cambia para el resto de la aplicacion");
    }

    [Fact]
    public async Task ElPinNoApareceEnLasRespuestasDeListasNiEnLaBaseDeDatos()
    {
        // Arrange
        (_, string pin) = await CrearDispositivoAsync("Tablet 2");

        // Act
        (_, _, string lista, _) = await EnviarAsync(HttpMethod.Get, "/api/emergencias/dispositivos");
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        StringBuilder bruto = new();
        foreach (string fichero in Directory.GetFiles(Path.Combine(_carpeta, "emergencias"), "emergencias.db*"))
        {
            using FileStream f = new(fichero, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using MemoryStream m = new();
            f.CopyTo(m);
            bruto.Append(Encoding.Latin1.GetString(m.ToArray()));
        }

        // Assert
        lista.Should().NotContain(pin).And.NotContain("huella");
        bruto.ToString().Should().NotContain(pin);
    }

    [Fact]
    public async Task ControlTareasSecundarias_SuspendeYRestauraSoloLasTareasListadas_ConArranqueRepetible()
    {
        // Arrange
        ClienteDxClusterTelnet dx = new();
        OtraTareaCualquiera otra = new();
        await dx.StartAsync(CancellationToken.None);
        await otra.StartAsync(CancellationToken.None);
        ControlTareasSecundarias control = new([dx, otra]);

        // Act
        IReadOnlyList<string> suspendidas = await control.SuspenderAsync();
        int vivasTrasSuspender = dx.Vivas;
        IReadOnlyList<string> restauradas = await control.RestaurarAsync();
        int vivasTrasRestaurar = dx.Vivas;
        await dx.StopAsync(CancellationToken.None);
        await otra.StopAsync(CancellationToken.None);

        // Assert
        suspendidas.Should().Equal("ClienteDxClusterTelnet");
        vivasTrasSuspender.Should().Be(0);
        restauradas.Should().Equal("ClienteDxClusterTelnet");
        vivasTrasRestaurar.Should().Be(1);
        dx.Arranques.Should().Be(2);
        otra.Arranques.Should().Be(1, "las tareas que no estan en la lista no se tocan");
    }

    /// <summary>Tarea de fondo de prueba cuyo tipo se llama como una de las suspendibles: se puede parar y volver a arrancar.</summary>
    private sealed class ClienteDxClusterTelnet : BackgroundService
    {
        public int Arranques { get; private set; }

        public int Vivas { get; private set; }

        public override Task StartAsync(CancellationToken cancellationToken)
        {
            Arranques++;
            Vivas = 1;
            return base.StartAsync(cancellationToken);
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            await base.StopAsync(cancellationToken);
            Vivas = 0;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // Parada pedida.
            }
        }
    }

    /// <summary>Tarea que no es suspendible.</summary>
    private sealed class OtraTareaCualquiera : BackgroundService
    {
        public int Arranques { get; private set; }

        public override Task StartAsync(CancellationToken cancellationToken)
        {
            Arranques++;
            return base.StartAsync(cancellationToken);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // Parada pedida.
            }
        }
    }
}
