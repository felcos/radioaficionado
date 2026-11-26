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
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Servicio.Packet;

namespace RadioAficionado.Servicio.Tests.Packet;

/// <summary>
/// API local y pantalla de Packet y APRS por radio: exigen la cabecera del panel, validan la configuracion, no transmiten nada sin activacion expresa
/// (con TNC sin conectar: nunca sale nada por radio), reproducen capturas como si llegaran por radio y la vista sale en espanol e ingles.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PacketIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-pkt-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly HttpClient _cliente;

    public PacketIntegracionTests(WebApplicationFactory<Program> factory)
    {
        Directory.CreateDirectory(_carpeta);
        _fabrica = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ControlRig:CarpetaDatos", _carpeta);
            builder.ConfigureServices(Sustituir);
        });
        _cliente = _fabrica.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    private sealed class AlmacenCredencialesMemoria : IAlmacenCredenciales
    {
        private readonly Dictionary<string, string> _datos = new();

        public Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default)
        {
            _datos[servicio + "|" + cuenta + "|" + nombreSecreto] = secreto;
            return Task.CompletedTask;
        }

        public Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
        {
            return Task.FromResult(_datos.TryGetValue(servicio + "|" + cuenta + "|" + nombreSecreto, out string? v) ? v : null);
        }

        public Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
        {
            return Task.FromResult(_datos.Remove(servicio + "|" + cuenta + "|" + nombreSecreto));
        }
    }

    private static void Sustituir(IServiceCollection services)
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

        // Ni la configuracion ni las credenciales reales de la maquina: todo en memoria.
        ConfiguracionCompleta completa = new();
        completa.Estacion.IndicativoPropio = "EA4ABC";
        completa.Estacion.RegionItu = RegionItu.Region1;
        completa.Estacion.LatitudEstacion = 40.4168;
        completa.Estacion.LongitudEstacion = -3.7038;
        Mock<IServicioConfiguracion> configuracion = new();
        configuracion.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(completa);
        services.RemoveAll<IServicioConfiguracion>();
        services.AddSingleton(configuracion.Object);
        services.RemoveAll<IAlmacenCredenciales>();
        services.AddSingleton<IAlmacenCredenciales>(new AlmacenCredencialesMemoria());

        // Solo corre el orquestador de Packet (los demas servicios de fondo no hacen falta).
        services.RemoveAll<IHostedService>();
        services.AddHostedService(sp => sp.GetRequiredService<ServicioPacket>());
    }

    public void Dispose()
    {
        _cliente.Dispose();
        _fabrica.Dispose();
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

    private async Task<(HttpStatusCode Codigo, JsonElement Cuerpo, string Texto)> EnviarAsync(HttpMethod metodo, string ruta, string? json = null, bool conCabecera = true)
    {
        using HttpRequestMessage peticion = new(metodo, ruta);
        if (conCabecera)
        {
            peticion.Headers.Add("X-Panel-Rig", "1");
        }

        if (json is not null)
        {
            peticion.Content = new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        }

        using HttpResponseMessage respuesta = await _cliente.SendAsync(peticion);
        string texto = await respuesta.Content.ReadAsStringAsync();
        JsonElement cuerpo = default;
        if (respuesta.Content.Headers.ContentType?.MediaType == "application/json" && texto.Length > 0)
        {
            cuerpo = JsonDocument.Parse(texto).RootElement.Clone();
        }

        return (respuesta.StatusCode, cuerpo, texto);
    }

    private static async Task EsperarAsync(Func<Task<bool>> condicion, int milisegundos = 8000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite)
        {
            if (await condicion())
            {
                return;
            }

            await Task.Delay(50);
        }
    }

    [Fact]
    public async Task Api_SinLaCabeceraDelPanel_Devuelve403()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/estado", conCabecera: false);

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("no_autorizado");
    }

    [Fact]
    public async Task Estado_PorDefecto_TodoLoQueTransmiteEstaDesactivado()
    {
        // Act
        (HttpStatusCode codigo, JsonElement e, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/estado");

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        e.GetProperty("transmision").GetProperty("activada").GetBoolean().Should().BeFalse();
        e.GetProperty("baliza").GetProperty("activa").GetBoolean().Should().BeFalse();
        e.GetProperty("digipeater").GetProperty("activo").GetBoolean().Should().BeFalse();
        e.GetProperty("igate").GetProperty("activo").GetBoolean().Should().BeFalse();
        e.GetProperty("enlace").GetProperty("estado").GetString().Should().Be("Desconectado");
    }

    [Fact]
    public async Task Configuracion_ConUnPuertoInvalido_Devuelve400ConElCampoYElMotivo()
    {
        // Arrange
        (_, JsonElement actual, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/configuracion");
        string json = actual.GetRawText().Replace("\"puerto\":8001", "\"puerto\":70000");

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Put, "/api/packet/configuracion", json);

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("configuracion_invalida");
        cuerpo.GetProperty("problemas").EnumerateArray().Should().Contain(p => p.GetProperty("campo").GetString() == "tnc.puerto");
    }

    [Fact]
    public async Task Configuracion_Valida_SeGuardaYSePersisteEnPacketJson()
    {
        // Arrange
        (_, JsonElement actual, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/configuracion");
        string json = actual.GetRawText().Replace("\"puerto\":8001", "\"puerto\":8002");

        // Act
        (HttpStatusCode codigo, _, _) = await EnviarAsync(HttpMethod.Put, "/api/packet/configuracion", json);

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        File.ReadAllText(Path.Combine(_carpeta, "packet.json")).Should().Contain("8002");
    }

    [Fact]
    public async Task Configuracion_QueIntentaActivarLaTransmisionOElIgate_NoLoConsigue()
    {
        // Arrange
        (_, JsonElement actual, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/configuracion");
        string json = actual.GetRawText()
            .Replace("\"activada\":false", "\"activada\":true")
            .Replace("\"avisoLegalAceptado\":false", "\"avisoLegalAceptado\":true");
        json = json.Replace("\"igate\":{\"activo\":false", "\"igate\":{\"activo\":true");

        // Act
        await EnviarAsync(HttpMethod.Put, "/api/packet/configuracion", json);
        (_, JsonElement estado, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/estado");

        // Assert
        estado.GetProperty("transmision").GetProperty("activada").GetBoolean().Should().BeFalse();
        estado.GetProperty("transmision").GetProperty("avisoLegalAceptado").GetBoolean().Should().BeFalse();
        estado.GetProperty("igate").GetProperty("activo").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task ActivarTransmision_SinConfirmarElAvisoLegal_Devuelve400YNoSeActiva()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/transmision/activar", "{\"region\":\"Region1\",\"aceptoAviso\":false}");
        (_, JsonElement estado, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/estado");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("falta_aviso_legal");
        estado.GetProperty("transmision").GetProperty("activada").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task ActivarTransmision_ConUnaRegionQueNoEsLaDeLaEstacion_Devuelve400()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/transmision/activar", "{\"region\":\"Region2\",\"aceptoAviso\":true}");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("region_distinta");
    }

    [Fact]
    public async Task EnviarMensaje_ConLaTransmisionDesactivada_Devuelve403YElMensajeQuedaNoTransmitido()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/mensajes", "{\"destinatario\":\"EA4XYZ-7\",\"texto\":\"Hola\"}");
        (_, JsonElement bandeja, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/mensajes");

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("Desactivada");
        bandeja.GetProperty("salientes")[0].GetProperty("estado").GetString().Should().Be("NoTransmitido");
    }

    [Fact]
    public async Task EnviarMensaje_ConUnDestinatarioInvalido_Devuelve400()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/mensajes", "{\"destinatario\":\"DESTINATARIOLARGO\",\"texto\":\"Hola\"}");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("destinatario_invalido");
    }

    [Fact]
    public async Task ActivarTransmision_ConAvisoYSinConexionConElTnc_NoSaleNadaPorRadio()
    {
        // Arrange
        await EsperarAsync(async () => (await EnviarAsync(HttpMethod.Get, "/api/packet/estado")).Cuerpo.GetProperty("estacion").GetProperty("tieneIndicativo").GetBoolean());

        // Act
        (HttpStatusCode activar, _, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/transmision/activar", "{\"region\":\"Region1\",\"aceptoAviso\":true}");
        (HttpStatusCode mensaje, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/mensajes", "{\"destinatario\":\"EA4XYZ-7\",\"texto\":\"Hola\"}");
        (HttpStatusCode baliza, _, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/baliza/emitir");
        (_, JsonElement estado, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/estado");
        (HttpStatusCode desactivar, _, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/transmision/desactivar");

        // Assert
        activar.Should().Be(HttpStatusCode.OK);
        estado.GetProperty("transmision").GetProperty("activada").GetBoolean().Should().BeTrue();
        mensaje.Should().Be(HttpStatusCode.ServiceUnavailable);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("SinEnlace");
        baliza.Should().Be(HttpStatusCode.ServiceUnavailable);
        estado.GetProperty("enlace").GetProperty("estadisticas").GetProperty("enviadas").GetInt64().Should().Be(0);
        desactivar.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ReproducirCaptura_LasTramasAparecenComoPorRadioEnLaListaYEnElMonitor()
    {
        // Arrange
        string captura = "EA4XYZ-9>APRS,WIDE1-1*:!4025.00N/00341.00W>Prueba de movil\\nEA1ABC>APRS:=4130.50N/00540.25W-Casa";
        string json = JsonSerializer.Serialize(new { texto = captura.Replace("\\n", "\n"), velocidad = 1000 });

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/captura/reproducir", json);
        await EsperarAsync(async () => (await EnviarAsync(HttpMethod.Get, "/api/packet/estaciones?fuente=radio")).Cuerpo.GetArrayLength() >= 2);
        (_, JsonElement estaciones, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/estaciones?fuente=radio");
        (_, JsonElement internet, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/estaciones?fuente=internet");
        (_, JsonElement monitor, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/monitor?sentido=RX");

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("total").GetInt32().Should().Be(2);
        estaciones.EnumerateArray().Select(e => e.GetProperty("id").GetString()).Should().Contain("EA4XYZ-9").And.Contain("EA1ABC");
        estaciones.EnumerateArray().Should().OnlyContain(e => e.GetProperty("porRadio").GetBoolean());
        internet.GetArrayLength().Should().Be(0);
        monitor.GetArrayLength().Should().BeGreaterThanOrEqualTo(2);
        monitor.EnumerateArray().Should().OnlyContain(t => t.GetProperty("sentido").GetString() == "RX");
    }

    [Fact]
    public async Task ReproducirCaptura_ConLineasInvalidas_LasOmiteYLasCuenta()
    {
        // Arrange
        string json = JsonSerializer.Serialize(new { texto = "basura\nEA1ABC>APRS:>ok\notra basura", velocidad = 1000 });

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/captura/reproducir", json);

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("total").GetInt32().Should().Be(1);
        cuerpo.GetProperty("invalidas").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task ReproducirCaptura_VaciaOSinTramasValidas_Devuelve400()
    {
        // Act
        (HttpStatusCode vacia, _, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/captura/reproducir", "{\"texto\":\"\"}");
        (HttpStatusCode invalida, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/captura/reproducir", "{\"texto\":\"solo basura\"}");

        // Assert
        vacia.Should().Be(HttpStatusCode.BadRequest);
        invalida.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("captura_sin_tramas_validas");
    }

    [Fact]
    public async Task Presets_IncluyeLaFrecuenciaDeCadaRegion()
    {
        // Act
        (_, JsonElement presets, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/presets");

        // Assert
        presets.EnumerateArray().Select(p => p.GetProperty("frecuenciaHz").GetInt64()).Should().Contain(new long[] { 144_800_000, 144_390_000 });
    }

    [Fact]
    public async Task Direwolf_ConLaRutaVacia_Devuelve400ConElCodigoYNoLanzaNada()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/direwolf/iniciar");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("ruta_vacia");
    }

    [Fact]
    public async Task Credenciales_SeGuardanSinDevolverNuncaElCodigo()
    {
        // Arrange
        await EsperarAsync(async () => (await EnviarAsync(HttpMethod.Get, "/api/packet/estado")).Cuerpo.GetProperty("estacion").GetProperty("tieneIndicativo").GetBoolean());

        // Act
        (HttpStatusCode guardar, _, string cuerpoGuardar) = await EnviarAsync(HttpMethod.Put, "/api/packet/igate/credenciales", "{\"passcode\":\"31337\"}");
        (_, JsonElement estado, string textoEstado) = await EnviarAsync(HttpMethod.Get, "/api/packet/estado");
        (_, _, string textoConfig) = await EnviarAsync(HttpMethod.Get, "/api/packet/configuracion");

        // Assert
        guardar.Should().Be(HttpStatusCode.OK);
        estado.GetProperty("igate").GetProperty("tieneCredenciales").GetBoolean().Should().BeTrue();
        new[] { cuerpoGuardar, textoEstado, textoConfig }.Should().OnlyContain(t => !t.Contains("31337"));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("99999999")]
    public async Task Credenciales_ConUnCodigoNoNumerico_Devuelve400(string codigo)
    {
        // Act
        (HttpStatusCode estado, _, _) = await EnviarAsync(HttpMethod.Put, "/api/packet/igate/credenciales", "{\"passcode\":\"" + codigo + "\"}");

        // Assert
        estado.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ActivarIgate_SinCredenciales_Devuelve400YNoSeActiva()
    {
        // Arrange
        await EsperarAsync(async () => (await EnviarAsync(HttpMethod.Get, "/api/packet/estado")).Cuerpo.GetProperty("estacion").GetProperty("tieneIndicativo").GetBoolean());

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/igate/activar");
        (_, JsonElement estado, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/estado");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("sin_credenciales");
        estado.GetProperty("igate").GetProperty("activo").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Tnc_ProbarSinNadieEscuchando_Devuelve503ConLaCausaYLaAccionRecomendada()
    {
        // Arrange
        int puerto = Interoperabilidad.ApoyoRed.PuertoLibre();
        (_, JsonElement actual, _) = await EnviarAsync(HttpMethod.Get, "/api/packet/configuracion");
        string json = actual.GetRawText().Replace("\"puerto\":8001", "\"puerto\":" + puerto).Replace("\"reconectar\":true", "\"reconectar\":false");
        await EnviarAsync(HttpMethod.Put, "/api/packet/configuracion", json);

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/packet/tnc/probar");

        // Assert
        codigo.Should().Be(HttpStatusCode.ServiceUnavailable);
        cuerpo.GetProperty("conectado").GetBoolean().Should().BeFalse();
        cuerpo.GetProperty("accion").GetString().Should().Be("iniciar_tnc");
    }

    [Theory]
    [InlineData("/es/Operacion/Packet")]
    [InlineData("/en/Operacion/Packet")]
    public async Task Vista_SaleEnEspanolEIngles_SinClavesALaVista(string ruta)
    {
        // Act
        HttpResponseMessage respuesta = await _cliente.GetAsync(ruta);
        string html = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().Contain("pkt-raiz").And.Contain("/js/packet.js").And.Contain("pkt-textos");
        html.Should().NotContain("Titulo_Packet").And.NotContain("Nav_Packet");
        html.Should().Contain(ruta.StartsWith("/es", StringComparison.Ordinal) ? "Packet y APRS por radio" : "Packet and APRS over radio");
    }
}
