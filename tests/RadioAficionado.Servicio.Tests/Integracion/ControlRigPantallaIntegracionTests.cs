using System.Net;
using System.Text.RegularExpressions;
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
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Seguridad;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Tests.Integracion;

/// <summary>
/// Pruebas de integracion de las Fases 4 y 5 del PRP control-rig-hamlib: registro en DI del arbitro de PTT, la seguridad remota, el proxy
/// y la API local, y la pagina de radio (con sus textos es/en y el token de sesion local) servida por el host real.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ControlRigPantallaIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly string _carpetaDatos = Path.Combine(Path.GetTempPath(), "ra-pantalla-" + Guid.NewGuid().ToString("N"));

    public ControlRigPantallaIntegracionTests(WebApplicationFactory<Program> fabrica)
    {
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

                // La configuracion NO es la real del usuario: pedir /en/... guarda el idioma elegido, y con el archivo compartido de
                // %APPDATA% eso hacia que otras pruebas en paralelo recibieran 302 (causa raiz del test intermitente, ver DEUDA.md).
                services.RemoveAll<IServicioConfiguracion>();
                services.AddSingleton<IServicioConfiguracion>(new RadioAficionado.Infraestructura.Configuracion.ServicioConfiguracionJson(
                    Path.Combine(_carpetaDatos, "configuracion.json"),
                    Microsoft.Extensions.Logging.Abstractions.NullLogger<RadioAficionado.Infraestructura.Configuracion.ServicioConfiguracionJson>.Instance));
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

    private HttpClient CrearCliente(bool conCabecera)
    {
        HttpClient cliente = _fabrica.CreateClient();
        if (conCabecera)
        {
            cliente.DefaultRequestHeaders.Add(RequierePanelRigAttribute.NombreCabecera, "1");
        }

        return cliente;
    }

    [Fact]
    public void RegistroDeServicios_ElArbitroDePttYLaSeguridadRemotaEstanRegistrados()
    {
        // Act
        using IServiceScope ambito = _fabrica.Services.CreateScope();
        IServiceProvider sp = ambito.ServiceProvider;

        // Assert
        sp.GetRequiredService<ICoordinadorPtt>().Should().BeOfType<CoordinadorPtt>();
        sp.GetRequiredService<ServicioConexionRig>().Coordinador.Should().BeSameAs(sp.GetRequiredService<ICoordinadorPtt>());
        sp.GetRequiredService<ICoordinadorPtt>().LimiteTransmision.Should().Be(TimeSpan.FromSeconds(180));
        sp.GetRequiredService<IValidadorCredencialLocal>().Should().BeOfType<ServicioTokenSesionLocal>();
        sp.GetRequiredService<IAuditoriaRemota>().Should().BeOfType<RegistroAuditoriaRemota>();
        sp.GetRequiredService<LimitadorComandosRemotos>().MaximoPorSegundo.Should().Be(20);
        sp.GetRequiredService<ServicioComandosRemotosRig>().Coordinador.Should().BeSameAs(sp.GetRequiredService<ICoordinadorPtt>());
        sp.GetRequiredService<ServidorProxyRigctl>().Activo.Should().BeFalse("compartir radio esta desactivado por defecto");
        ActivatorUtilities.CreateInstance<ClienteRelaySignalR>(sp).Should().NotBeNull();
    }

    [Fact]
    public void TodoElPttDelServicio_PasaPorUnUnicoCoordinador()
    {
        // Act
        using IServiceScope ambito = _fabrica.Services.CreateScope();
        ICoordinadorPtt coordinador = ambito.ServiceProvider.GetRequiredService<ICoordinadorPtt>();

        // Assert
        ambito.ServiceProvider.GetRequiredService<ServicioComandosRemotosRig>().Coordinador.Should().BeSameAs(coordinador);
        ambito.ServiceProvider.GetRequiredService<ServicioEstadoOperacion>().Conexion!.Coordinador.Should().BeSameAs(coordinador);
    }

    [Fact]
    public async Task ApiLocal_SinLaCabeceraDelPanel_Devuelve403()
    {
        // Arrange
        using HttpClient cliente = CrearCliente(conCabecera: false);

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/api/control-rig/perfiles");
        HttpResponseMessage aprobar = await cliente.PostAsync($"/api/control-rig/perfiles/{Guid.NewGuid()}/aprobar", null);

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        aprobar.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ApiLocal_ConLaCabeceraDelPanel_ListaLosPerfiles()
    {
        // Arrange
        using HttpClient cliente = CrearCliente(conCabecera: true);

        // Act
        HttpResponseMessage respuesta = await cliente.GetAsync("/api/control-rig/perfiles");
        string cuerpo = await respuesta.Content.ReadAsStringAsync();

        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        cuerpo.Should().Contain("\"perfiles\"");
    }

    [Fact]
    public async Task Aprobar_ConCabeceraPeroSinToken_Devuelve403_ConElTokenDeLaPaginaPasaLaAutenticacion()
    {
        // Arrange
        using HttpClient cliente = CrearCliente(conCabecera: true);
        string pagina = await cliente.GetStringAsync("/es/Operacion/Radio");
        string token = Regex.Match(pagina, "<meta name=\"ra-token-local\" content=\"([^\"]+)\"").Groups[1].Value;
        string ruta = $"/api/control-rig/perfiles/{Guid.NewGuid()}/aprobar";

        // Act
        HttpResponseMessage sinToken = await cliente.PostAsync(ruta, null);
        using HttpRequestMessage conToken = new(HttpMethod.Post, ruta);
        conToken.Headers.Add(ServicioTokenSesionLocal.NombreCabecera, token);
        HttpResponseMessage conTokenRespuesta = await cliente.SendAsync(conToken);
        using HttpRequestMessage tokenFalso = new(HttpMethod.Post, ruta);
        tokenFalso.Headers.Add(ServicioTokenSesionLocal.NombreCabecera, "falso");
        HttpResponseMessage falsoRespuesta = await cliente.SendAsync(tokenFalso);

        // Assert
        token.Should().NotBeNullOrWhiteSpace();
        sinToken.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        falsoRespuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        conTokenRespuesta.StatusCode.Should().Be(HttpStatusCode.NotFound, "el perfil no existe, pero la autenticacion paso");
    }

    [Fact]
    public async Task PaginaDeRadio_EnEspanol_TrajeLosTextosElNodoDeTextosYLosScripts()
    {
        // Arrange
        using HttpClient cliente = CrearCliente(conCabecera: false);

        // Act
        string pagina = WebUtility.HtmlDecode(await cliente.GetStringAsync("/es/Operacion/Radio"));

        // Assert
        pagina.Should().Contain("id=\"rig-raiz\"");
        pagina.Should().Contain("id=\"rig-textos\"");
        pagina.Should().Contain("Configuración de radio");
        pagina.Should().Contain("Probar CAT");
        pagina.Should().Contain("radioConfigUi.js");
        pagina.Should().Contain("radioLocal.js");
        pagina.Should().Contain("radioConfig.css");
        pagina.Should().Contain("name=\"ra-token-local\"");
    }

    [Fact]
    public async Task PaginaDeRadio_EnIngles_MuestraLosTextosEnIngles()
    {
        // Arrange
        using HttpClient cliente = CrearCliente(conCabecera: false);

        // Act
        string pagina = await cliente.GetStringAsync("/en/Operacion/Radio");

        // Assert
        pagina.Should().Contain("Radio setup");
        pagina.Should().Contain("Test CAT");
        pagina.Should().NotContain("Probar CAT");
    }

    [Fact]
    public async Task ElMenuLateral_TieneElEnlaceAPantallaDeRadio()
    {
        // Arrange
        using HttpClient cliente = CrearCliente(conCabecera: false);

        // Act
        string pagina = await cliente.GetStringAsync("/es/Operacion/Index");

        // Assert
        pagina.Should().Contain("/es/Operacion/Radio");
    }

    [Fact]
    public async Task ElTokenDeSesion_EsElMismoEntrePeticionesDeLaMismaSesionYNoSeVeEnLaApi()
    {
        // Arrange
        using HttpClient cliente = CrearCliente(conCabecera: true);

        // Act
        string uno = await cliente.GetStringAsync("/es/Operacion/Radio");
        string dos = await cliente.GetStringAsync("/en/Operacion/Radio");
        string api = await cliente.GetStringAsync("/api/control-rig/estado");
        string token = Regex.Match(uno, "<meta name=\"ra-token-local\" content=\"([^\"]+)\"").Groups[1].Value;

        // Assert
        dos.Should().Contain(token);
        api.Should().NotContain(token);
    }
}
