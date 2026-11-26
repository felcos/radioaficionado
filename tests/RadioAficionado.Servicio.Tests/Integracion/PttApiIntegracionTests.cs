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
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Ptt;
using RadioAficionado.Infraestructura.Tests.Rig.Ptt;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Seguridad;

namespace RadioAficionado.Servicio.Tests.Integracion;

/// <summary>
/// Pruebas de integracion de la API local de PTT con el host real (hardware sustituido por dobles): registro en DI, proteccion con cabecera del panel
/// y token de sesion local, modo bloqueo persistente, historial y metodos disponibles. Ninguna prueba emite PTT real.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PttApiIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly string _carpetaDatos = Path.Combine(Path.GetTempPath(), "ra-ptt-api-" + Guid.NewGuid().ToString("N"));
    private readonly ProveedorHidFalso _hid = new();

    public PttApiIntegracionTests(WebApplicationFactory<Program> fabrica)
    {
        _hid.AnadirCm108("hid-test", "DMK URI");
        _fabrica = fabrica.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ControlRig:CarpetaDatos", _carpetaDatos);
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
                services.AddDbContext<ContextoRadioAficionado>(o => o.UseInMemoryDatabase("TestDb_" + Guid.NewGuid().ToString("N")));
                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton(new Mock<IAudioPipeline>().Object);
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IHostedService>();

                // Nunca hardware real en las pruebas.
                services.RemoveAll<IProveedorHid>();
                services.AddSingleton<IProveedorHid>(_hid);
                services.RemoveAll<IProveedorGpio>();
                services.AddSingleton<IProveedorGpio>(new ProveedorGpioFalso { Motivo = "solo_linux" });
            });
        });
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_carpetaDatos))
            {
                Directory.Delete(_carpetaDatos, true);
            }
        }
        catch (IOException)
        {
            // Limpieza de temporales: no es critico.
        }
    }

    private string Token() => _fabrica.Services.GetRequiredService<ServicioTokenSesionLocal>().Token;

    private HttpClient Cliente(bool cabecera = true, bool token = false)
    {
        HttpClient cliente = _fabrica.CreateClient();
        if (cabecera)
        {
            cliente.DefaultRequestHeaders.Add(RequierePanelRigAttribute.NombreCabecera, "1");
        }

        if (token)
        {
            cliente.DefaultRequestHeaders.Add(ServicioTokenSesionLocal.NombreCabecera, Token());
        }

        return cliente;
    }

    private static StringContent Json(string cuerpo) => new(cuerpo, Encoding.UTF8, "application/json");

    [Fact]
    public void Registro_ElCoordinadorUsaElHistorialYElAlmacenDeBloqueoReales_YLosServiciosDePttEstanRegistrados()
    {
        // Act
        using IServiceScope ambito = _fabrica.Services.CreateScope();
        IServiceProvider sp = ambito.ServiceProvider;

        // Assert
        sp.GetRequiredService<IRegistroTransmisiones>().Should().BeOfType<RegistroTransmisionesJsonl>();
        sp.GetRequiredService<IAlmacenBloqueoPtt>().Should().BeOfType<AlmacenBloqueoPttJson>();
        sp.GetRequiredService<ICatalogoDispositivosPtt>().Should().NotBeNull();
        sp.GetRequiredService<IFabricaControladoresPtt>().Should().NotBeNull();
        sp.GetRequiredService<BufferAvisosPtt>().Should().NotBeNull();
        sp.GetRequiredService<ICoordinadorPtt>().Should().BeOfType<CoordinadorPtt>();
    }

    [Theory]
    [InlineData("GET", "/api/control-rig/ptt/estado")]
    [InlineData("GET", "/api/control-rig/ptt/metodos")]
    [InlineData("GET", "/api/control-rig/ptt/historial")]
    [InlineData("GET", "/api/control-rig/ptt/avisos?desde=0")]
    [InlineData("GET", "/api/control-rig/ptt/dispositivos")]
    [InlineData("POST", "/api/control-rig/ptt/probar")]
    [InlineData("PUT", "/api/control-rig/ptt/bloqueo")]
    [InlineData("POST", "/api/control-rig/ptt/confirmar-arranque")]
    [InlineData("POST", "/api/control-rig/probar-ptt")]
    public async Task SinLaCabeceraDelPanel_TodaLaApiDePttDevuelve403(string metodo, string ruta)
    {
        // Arrange
        using HttpClient cliente = Cliente(cabecera: false);
        using HttpRequestMessage peticion = new(new HttpMethod(metodo), ruta) { Content = metodo == "GET" ? null : Json("{}") };

        // Act
        HttpResponseMessage respuesta = await cliente.SendAsync(peticion);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("GET", "/api/control-rig/ptt/dispositivos")]
    [InlineData("POST", "/api/control-rig/ptt/probar")]
    [InlineData("PUT", "/api/control-rig/ptt/bloqueo")]
    [InlineData("POST", "/api/control-rig/ptt/confirmar-arranque")]
    [InlineData("POST", "/api/control-rig/probar-ptt")]
    public async Task LasOperacionesQueTransmitenOCambianLaSeguridad_SinElTokenDeSesionLocal_Devuelven403(string metodo, string ruta)
    {
        // Arrange: tiene la cabecera del panel pero no el token (otra pagina del mismo equipo, el relay web o el movil).
        using HttpClient cliente = Cliente(cabecera: true, token: false);
        using HttpRequestMessage peticion = new(new HttpMethod(metodo), ruta) { Content = metodo == "GET" ? null : Json("{}") };

        // Act
        HttpResponseMessage respuesta = await cliente.SendAsync(peticion);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ElTokenEquivocado_Devuelve403()
    {
        // Arrange
        using HttpClient cliente = Cliente();
        cliente.DefaultRequestHeaders.Add(ServicioTokenSesionLocal.NombreCabecera, "token-falso");

        // Act
        HttpResponseMessage respuesta = await cliente.PostAsync("/api/control-rig/ptt/probar", Json("{}"));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Estado_SinTransmitir_MuestraLimiteBloqueoYArranque()
    {
        // Arrange
        using HttpClient cliente = Cliente();

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/api/control-rig/ptt/estado");
        using JsonDocument documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        documento.RootElement.GetProperty("transmitiendo").GetBoolean().Should().BeFalse();
        documento.RootElement.GetProperty("limiteSegundos").GetInt32().Should().Be(180);
        documento.RootElement.GetProperty("bloqueado").GetBoolean().Should().BeFalse();
        documento.RootElement.GetProperty("arranque").GetString().Should().Be("Listo");
    }

    [Fact]
    public async Task Metodos_ListaLosSeisConSuDisponibilidadYElMotivoDelPin()
    {
        // Arrange
        using HttpClient cliente = Cliente();

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/api/control-rig/ptt/metodos");
        using JsonDocument documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement metodos = documento.RootElement.GetProperty("metodos");
        metodos.GetArrayLength().Should().Be(6);
        JsonElement pin = metodos.EnumerateArray().Single(m => m.GetProperty("metodo").GetString() == "PinGpio");
        pin.GetProperty("disponible").GetBoolean().Should().BeFalse();
        pin.GetProperty("motivo").GetString().Should().Be("solo_linux");
    }

    [Fact]
    public async Task Dispositivos_ConToken_ListaLaTarjetaCompatible()
    {
        // Arrange
        using HttpClient cliente = Cliente(token: true);

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/api/control-rig/ptt/dispositivos");
        using JsonDocument documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement tarjeta = documento.RootElement.GetProperty("dispositivos").EnumerateArray().Single();
        tarjeta.GetProperty("ruta").GetString().Should().Be("hid-test");
        tarjeta.GetProperty("estado").GetString().Should().Be("Compatible");
    }

    [Fact]
    public async Task Dispositivos_ElSistemaNoPuedeEnumerar_Devuelve422ConElMotivo()
    {
        // Arrange
        _hid.MotivoNoDisponible = "no_se_puede_enumerar";
        using HttpClient cliente = Cliente(token: true);

        try
        {
            // Act
            HttpResponseMessage respuesta = await cliente.GetAsync("/api/control-rig/ptt/dispositivos");

            // Assert
            respuesta.StatusCode.Should().Be((HttpStatusCode)422);
        }
        finally
        {
            _hid.MotivoNoDisponible = null;
        }
    }

    [Fact]
    public async Task Bloqueo_ConToken_BloqueaYSePersisteEnDisco_YAlDesbloquearSeVuelveAPoderTransmitir()
    {
        // Arrange
        using HttpClient cliente = Cliente(token: true);
        ICoordinadorPtt coordinador = _fabrica.Services.GetRequiredService<ICoordinadorPtt>();

        // Act
        HttpResponseMessage bloquear = await cliente.PutAsync("/api/control-rig/ptt/bloqueo", Json("{\"bloqueado\":true}"));
        bool bloqueado = coordinador.Bloqueado;
        string archivo = File.ReadAllText(Path.Combine(_carpetaDatos, "bloqueo-ptt.json"));
        RespuestaPtt rechazada = await coordinador.ActivarAsync("local:prueba");
        HttpResponseMessage desbloquear = await cliente.PutAsync("/api/control-rig/ptt/bloqueo", Json("{\"bloqueado\":false}"));

        // Assert
        bloquear.StatusCode.Should().Be(HttpStatusCode.OK);
        bloqueado.Should().BeTrue();
        archivo.Should().Contain("\"bloqueado\":true");
        rechazada.CodigoHttp.Should().Be(423);
        desbloquear.StatusCode.Should().Be(HttpStatusCode.OK);
        coordinador.Bloqueado.Should().BeFalse();
    }

    [Fact]
    public async Task Bloqueo_UnCuerpoQueNoEsValido_Devuelve400()
    {
        // Arrange
        using HttpClient cliente = Cliente(token: true);

        // Act
        HttpResponseMessage respuesta = await cliente.PutAsync("/api/control-rig/ptt/bloqueo", Json("[1,2,3]"));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Probar_ConTokenPeroSinPerfil_Devuelve400_YNoTransmite()
    {
        // Arrange
        using HttpClient cliente = Cliente(token: true);
        ICoordinadorPtt coordinador = _fabrica.Services.GetRequiredService<ICoordinadorPtt>();

        // Act
        HttpResponseMessage respuesta = await cliente.PostAsync("/api/control-rig/ptt/probar", Json("{\"enSeco\":true}"));

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        coordinador.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task ConfirmarArranque_ConToken_DejaElArranqueListo()
    {
        // Arrange
        using HttpClient cliente = Cliente(token: true);
        ICoordinadorPtt coordinador = _fabrica.Services.GetRequiredService<ICoordinadorPtt>();
        coordinador.RegistrarArranque(false, "prueba");

        // Act
        HttpResponseMessage respuesta = await cliente.PostAsync("/api/control-rig/ptt/confirmar-arranque", null);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        coordinador.EstadoArranque.Should().Be(EstadoArranquePtt.Listo);
    }

    [Fact]
    public async Task Historial_YExportacion_DevuelvenLasTransmisionesSinDatosDeAcceso()
    {
        // Arrange
        using HttpClient cliente = Cliente();
        IRegistroTransmisiones registro = _fabrica.Services.GetRequiredService<IRegistroTransmisiones>();
        registro.Registrar(new RegistroTransmision(DateTimeOffset.UtcNow, 1200, MetodoPttPerfil.PinGpio, "web", MotivoLiberacionPtt.LimiteDeTiempo));

        // Act
        HttpResponseMessage historial = await cliente.GetAsync("/api/control-rig/ptt/historial?maximo=5");
        HttpResponseMessage exportar = await cliente.GetAsync("/api/control-rig/ptt/historial/exportar");
        string texto = await historial.Content.ReadAsStringAsync();
        string csv = await exportar.Content.ReadAsStringAsync();

        // Assert
        historial.StatusCode.Should().Be(HttpStatusCode.OK);
        texto.Should().Contain("LimiteDeTiempo").And.Contain("PinGpio");
        csv.Should().Contain("inicio_utc,duracion_ms,metodo,origen,causa").And.Contain("LimiteDeTiempo");
        csv.Should().NotContainEquivalentOf("token");
    }

    [Fact]
    public async Task Avisos_DevuelveLosAvisosNuevosDesdeUnNumero()
    {
        // Arrange
        using HttpClient cliente = Cliente(token: true);
        ICoordinadorPtt coordinador = _fabrica.Services.GetRequiredService<ICoordinadorPtt>();
        _ = _fabrica.Services.GetRequiredService<BufferAvisosPtt>();

        // Act
        await cliente.PutAsync("/api/control-rig/ptt/bloqueo", Json("{\"bloqueado\":true}"));
        HttpResponseMessage respuesta = await cliente.GetAsync("/api/control-rig/ptt/avisos?desde=0");
        string texto = await respuesta.Content.ReadAsStringAsync();
        await coordinador.EstablecerBloqueoAsync(false, "local");

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        texto.Should().Contain("Bloqueo");
    }
}
