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
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Demo;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Demo;

namespace RadioAficionado.Servicio.Tests.Demo;

/// <summary>
/// Integracion del modo demo con la aplicacion completa: aislamiento (radio, audio y libro reales intactos), contacto completo con una
/// estacion virtual, bloqueo de las llamadas con salida al exterior, API protegida, grabacion y reproduccion de punta a punta.
/// El hardware real se sustituye por dobles (nunca se abre un dispositivo) y los datos van a una carpeta temporal.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DemoIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-demo-srv-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly HttpClient _cliente;
    private readonly Mock<IAudioPipeline> _audioReal = new();

    public DemoIntegracionTests(WebApplicationFactory<Program> factory)
    {
        Directory.CreateDirectory(_carpeta);
        string datos = Path.Combine(_carpeta, "datos");
        string baseDeDatos = "TestDb_" + Guid.NewGuid().ToString("N");
        _fabrica = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ControlRig:CarpetaDatos", datos);
            builder.UseSetting("Demo:CarpetaSesiones", Path.Combine(_carpeta, "sesiones"));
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

                // El modulo de emergencias (otro PRP) usa su propio contexto con fabrica: se le da una base en memoria para que el host arranque.
                services.RemoveAll<IDbContextFactory<RadioAficionado.Infraestructura.Emergencias.Persistencia.ContextoEmergencias>>();
                services.AddDbContextFactory<RadioAficionado.Infraestructura.Emergencias.Persistencia.ContextoEmergencias>(opciones => opciones.UseInMemoryDatabase(baseDeDatos + "_emg"));

                // El audio real es un doble; el conmutador de la demo se vuelve a montar encima para probarlo de verdad.
                services.RemoveAll<IAudioPipeline>();
                services.AddSingleton<IAudioPipeline>(sp => new PipelineAudioConmutable(_audioReal.Object, sp.GetRequiredService<PipelineAudioSimulado>(), sp.GetRequiredService<IServicioModoDemo>()));
                services.RemoveAll<IServicioWaterfall>();
                services.AddSingleton(new Mock<IServicioWaterfall>().Object);
                services.RemoveAll<IControlRotador>();
                services.AddSingleton(new Mock<IControlRotador>().Object);
                services.RemoveAll<IHostedService>();
            });
        });
        _cliente = _fabrica.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Carpeta temporal de la prueba.
        }
    }

    private static StringContent Json(object cuerpo) => new(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/json");

    private async Task<HttpResponseMessage> Enviar(HttpMethod metodo, string ruta, object? cuerpo = null, bool conCabecera = true)
    {
        HttpRequestMessage peticion = new(metodo, ruta);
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

    private async Task SalirSiHaceFaltaAsync()
    {
        ServicioModoDemo demo = _fabrica.Services.GetRequiredService<ServicioModoDemo>();
        await demo.SalirAsync(true);
    }

    [Fact]
    public async Task Api_SinLaCabeceraDelPanel_Devuelve403()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto" }, conCabecera: false);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _fabrica.Services.GetRequiredService<IServicioModoDemo>().EsSimulado.Should().BeFalse();
    }

    [Fact]
    public async Task Escenarios_DevuelveElCatalogoPredefinido()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Get, "/api/demo/escenarios");
        JsonElement cuerpo = await Cuerpo(r);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        cuerpo.GetArrayLength().Should().BeGreaterThanOrEqualTo(7);
    }

    [Fact]
    public async Task Iniciar_ConEscenarioInexistente_Devuelve404()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "no-existe" });

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Cuerpo(r)).GetProperty("codigoMensaje").GetString().Should().Be("Demo_Err_EscenarioNoEncontrado");
    }

    [Fact]
    public async Task Iniciar_ActivaLaRadioSimuladaYNadaLlegaAlAudioNiAlLibroReales()
    {
        // Arrange
        ServicioConexionRig conexion = _fabrica.Services.GetRequiredService<ServicioConexionRig>();

        try
        {
            // Act
            HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto", indicativo = "EA4TST", cuadricula = "IN80" });
            IControlRig rig = _fabrica.Services.GetRequiredService<IControlRig>();
            EstadoRig estado = await rig.ObtenerEstadoAsync();
            IAudioPipeline audio = _fabrica.Services.GetRequiredService<IAudioPipeline>();
            await audio.IniciarCapturaAsync("tarjeta-real", 12000);
            await audio.TransmitirAudioAsync(new short[100]);

            // Assert
            r.StatusCode.Should().Be(HttpStatusCode.OK);
            conexion.ControlSimuladoActivo.Should().BeTrue();
            conexion.Conectado.Should().BeTrue();
            estado.Frecuencia.Hz.Should().Be(14_074_000);
            _audioReal.Verify(a => a.IniciarCapturaAsync(It.Is<string>(s => s == "tarjeta-real"), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            _audioReal.Verify(a => a.TransmitirAudioAsync(It.IsAny<ReadOnlyMemory<short>>(), It.IsAny<CancellationToken>()), Times.Never);
            _audioReal.Verify(a => a.DetenerCapturaAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        }
        finally
        {
            await SalirSiHaceFaltaAsync();
        }
    }

    [Fact]
    public async Task Iniciar_YaEnDemo_Devuelve409()
    {
        try
        {
            // Act
            await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto" });
            HttpResponseMessage segunda = await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto" });

            // Assert
            segunda.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await Cuerpo(segunda)).GetProperty("codigoMensaje").GetString().Should().Be("Demo_Err_YaActiva");
        }
        finally
        {
            await SalirSiHaceFaltaAsync();
        }
    }

    [Fact]
    public async Task ContactoCompleto_ConUnaEstacionVirtual_QuedaEnElLibroDePracticaYNoEnElReal()
    {
        // Arrange
        ServicioModoDemo demo = _fabrica.Services.GetRequiredService<ServicioModoDemo>();
        RepositorioQsoDemo libroDemo = _fabrica.Services.GetRequiredService<RepositorioQsoDemo>();

        try
        {
            await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto", indicativo = "EA4TST", cuadricula = "IN80" });

            // Act: llamada, reporte y cierre; cada respuesta virtual sale en el periodo siguiente.
            RespuestaVirtual llamada = demo.Transmitir("CQ EA4TST IN80")!;
            await demo.EjecutarPeriodoAsync(1000, DateTimeOffset.UtcNow, default);
            demo.Transmitir($"{llamada.Indicativo} EA4TST -05");
            await demo.EjecutarPeriodoAsync(1001, DateTimeOffset.UtcNow, default);
            RespuestaVirtual? cierre = demo.Transmitir($"{llamada.Indicativo} EA4TST RR73");
            await demo.EjecutarPeriodoAsync(1002, DateTimeOffset.UtcNow, default);

            // Assert
            cierre!.ContactoCompletado.Should().BeTrue();
            demo.Contactos.Should().ContainSingle(c => c.Indicativo == llamada.Indicativo);
            (await libroDemo.ContarAsync(default)).Should().Be(1);
            using IServiceScope ambito = _fabrica.Services.CreateScope();
            int enElLibroReal = await ambito.ServiceProvider.GetRequiredService<ContextoRadioAficionado>().Set<Qso>().CountAsync();
            enElLibroReal.Should().Be(0);
        }
        finally
        {
            await SalirSiHaceFaltaAsync();
        }
    }

    [Fact]
    public async Task EnDemo_UnQsoGuardadoPorLaAplicacionVaAlLibroDePractica()
    {
        // Arrange
        try
        {
            await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto" });
            using IServiceScope ambito = _fabrica.Services.CreateScope();
            IRepositorioQso repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioQso>();

            // Act
            await repositorio.AgregarAsync(Qso.Crear(new Indicativo("EA4TST"), new Indicativo("K1ABC"), DateTimeOffset.UtcNow.AddMinutes(-2), Frecuencia.DesdeHz(14_074_000), ModoOperacion.FT8, "-10"), default);

            // Assert
            repositorio.Should().BeOfType<RepositorioQsoConmutable>();
            (await _fabrica.Services.GetRequiredService<RepositorioQsoDemo>().ContarAsync(default)).Should().Be(1);
            int enElLibroReal = await ambito.ServiceProvider.GetRequiredService<ContextoRadioAficionado>().Set<Qso>().CountAsync();
            enElLibroReal.Should().Be(0);
        }
        finally
        {
            await SalirSiHaceFaltaAsync();
        }
    }

    [Fact]
    public async Task Salir_DejaLaRadioRealDesconectadaYElLibroDePracticaVacio()
    {
        // Arrange
        ServicioConexionRig conexion = _fabrica.Services.GetRequiredService<ServicioConexionRig>();
        await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto" });
        _fabrica.Services.GetRequiredService<ServicioModoDemo>().Transmitir("CQ N0CALL AA00");

        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/demo/salir", new { });

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        _fabrica.Services.GetRequiredService<IServicioModoDemo>().Modo.Should().Be(ModoAplicacion.Real);
        conexion.ControlSimuladoActivo.Should().BeFalse();
        conexion.Conectado.Should().BeFalse("la radio real no se reconecta sola");
        (await _fabrica.Services.GetRequiredService<RepositorioQsoDemo>().ContarAsync(default)).Should().Be(0);
    }

    [Fact]
    public async Task EnDemo_LasLlamadasConSalidaAlExterior_SeBloqueanConConflicto()
    {
        try
        {
            // Arrange
            await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto" });

            // Act
            HttpResponseMessage confirmaciones = await Enviar(HttpMethod.Post, "/api/confirmaciones/enviar/lotw", new { });
            HttpResponseMessage activarRadio = await Enviar(HttpMethod.Post, "/api/control-rig/perfiles/" + Guid.NewGuid() + "/activar", new { });
            HttpResponseMessage lectura = await Enviar(HttpMethod.Get, "/api/control-rig/perfiles");

            // Assert
            confirmaciones.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await Cuerpo(confirmaciones)).GetProperty("codigoMensaje").GetString().Should().Be(FiltroModoDemo.CodigoBloqueo);
            activarRadio.StatusCode.Should().Be(HttpStatusCode.Conflict);
            lectura.StatusCode.Should().NotBe(HttpStatusCode.Conflict, "las lecturas siguen permitidas");
        }
        finally
        {
            await SalirSiHaceFaltaAsync();
        }
    }

    [Fact]
    public async Task FueraDeLaDemo_LasLlamadasNoSeBloquean()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/confirmaciones/enviar/lotw", new { });

        // Assert
        r.StatusCode.Should().NotBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task DificultadYFallo_EnCaliente_SeAplicanSinReiniciar()
    {
        try
        {
            // Arrange
            await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "ft8-concurrida-20m" });

            // Act
            HttpResponseMessage dificultad = await Enviar(HttpMethod.Post, "/api/demo/dificultad", new ConfiguracionDificultad(4, -20, 0, 0, 0, 0, false, 600));
            HttpResponseMessage fallo = await Enviar(HttpMethod.Post, "/api/demo/fallo", new { fallo = "Desconexion" });
            HttpResponseMessage invalido = await Enviar(HttpMethod.Post, "/api/demo/fallo", new { fallo = "Inventado" });
            JsonElement estado = (await Cuerpo(await Enviar(HttpMethod.Get, "/api/demo/estado"))).GetProperty("demo");

            // Assert
            dificultad.StatusCode.Should().Be(HttpStatusCode.OK);
            fallo.StatusCode.Should().Be(HttpStatusCode.OK);
            invalido.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            estado.GetProperty("dificultad").GetProperty("estacionesPorPeriodo").GetInt32().Should().Be(4);
            estado.GetProperty("fallo").GetString().Should().Be("Desconexion");
        }
        finally
        {
            await SalirSiHaceFaltaAsync();
        }
    }

    [Fact]
    public async Task DificultadYFallo_SinDemo_Devuelven409()
    {
        // Act
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/demo/dificultad", ConfiguracionDificultad.PorDefecto);

        // Assert
        r.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Cuerpo(r)).GetProperty("codigoMensaje").GetString().Should().Be("Demo_Err_NoActiva");
    }

    [Fact]
    public async Task FalloTransmisionAtascada_ElCoordinadorDePttLimitaYLaTransmisionNoQuedaActiva()
    {
        try
        {
            // Arrange
            await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "fallo-radio" });
            ICoordinadorPtt coordinador = _fabrica.Services.GetRequiredService<ICoordinadorPtt>();
            ServicioModoDemo demo = _fabrica.Services.GetRequiredService<ServicioModoDemo>();

            // Act
            RespuestaPtt activar = await coordinador.ActivarAsync("local:prueba");
            await coordinador.LiberarAsync("local:prueba");
            bool atascada = (await demo.RadioSimulada!.ObtenerEstadoAsync()).Transmitiendo;
            demo.FijarFallo(FalloRadioDemo.Ninguno);
            bool trasRetirar = (await demo.RadioSimulada.ObtenerEstadoAsync()).Transmitiendo;

            // Assert
            activar.Exito.Should().BeTrue();
            atascada.Should().BeTrue("el fallo atasca la orden de soltar");
            trasRetirar.Should().BeFalse();
        }
        finally
        {
            await SalirSiHaceFaltaAsync();
        }
    }

    [Fact]
    public async Task Pagina_EnEspanolEIngles_TraeElAvisoDeSimulacionYLosTextosTraducidos()
    {
        // Act
        string es = WebUtility.HtmlDecode(await (await _cliente.GetAsync("/es/Operacion/Demo")).Content.ReadAsStringAsync());
        string en = WebUtility.HtmlDecode(await (await _cliente.GetAsync("/en/Operacion/Demo")).Content.ReadAsStringAsync());

        // Assert
        es.Should().Contain("id=\"aviso-simulacion\"").And.Contain("SIMULADO").And.Contain("Iniciar demo").And.Contain("Tutorial del primer contacto");
        en.Should().Contain("SIMULATED").And.Contain("Start demo").And.Contain("First contact tutorial");
    }

    [Fact]
    public async Task AvisoDeSimulacion_EnDemoLaPaginaLoMuestraConTextoEIconoYSinDemoVieneOculto()
    {
        // Arrange
        string sinDemo = await (await _cliente.GetAsync("/es/Operacion/Demo")).Content.ReadAsStringAsync();

        try
        {
            // Act
            await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto" });
            string enDemo = WebUtility.HtmlDecode(await (await _cliente.GetAsync("/es/Operacion/Logbook")).Content.ReadAsStringAsync());

            // Assert
            sinDemo.Should().MatchRegex("id=\"aviso-simulacion\"[^>]*hidden");
            enDemo.Should().Contain("id=\"aviso-simulacion\"").And.NotMatchRegex("id=\"aviso-simulacion\"[^>]*hidden");
            enDemo.Should().Contain("aviso-simulacion-icono").And.Contain("SIMULADO").And.Contain("Modo demo");
        }
        finally
        {
            await SalirSiHaceFaltaAsync();
        }
    }

    [Fact]
    public async Task Grabar_EnDemo_GuardaLaSesionConMarcadorYNoSePuedeReproducirSinSalirAntes()
    {
        // Arrange
        ServicioModoDemo demo = _fabrica.Services.GetRequiredService<ServicioModoDemo>();
        ServicioSesiones sesiones = _fabrica.Services.GetRequiredService<ServicioSesiones>();

        try
        {
            await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto", indicativo = "EA4TST", cuadricula = "IN80" });
            HttpResponseMessage grabar = await Enviar(HttpMethod.Post, "/api/demo/sesiones/grabar", new { nombre = "Prueba", etiquetas = new[] { "demo" }, indicativo = "EA4TST", cuadricula = "IN80" });

            // Act
            await demo.EjecutarPeriodoAsync(2000, DateTimeOffset.UtcNow, default);
            await Enviar(HttpMethod.Post, "/api/demo/sesiones/marcador", new { mensaje = "marca 1" });
            HttpResponseMessage parar = await Enviar(HttpMethod.Post, "/api/demo/sesiones/parar");
            JsonElement lista = await Cuerpo(await Enviar(HttpMethod.Get, "/api/demo/sesiones?q=Prueba"));
            Guid id = lista.GetProperty("sesiones")[0].GetProperty("id").GetGuid();
            HttpResponseMessage abrir = await Enviar(HttpMethod.Post, $"/api/demo/sesiones/{id}/abrir");

            // Assert
            grabar.StatusCode.Should().Be(HttpStatusCode.OK);
            parar.StatusCode.Should().Be(HttpStatusCode.OK);
            lista.GetProperty("sesiones").GetArrayLength().Should().Be(1);
            abrir.StatusCode.Should().Be(HttpStatusCode.Conflict, "ya se esta en demo: hay que salir antes de reproducir");
        }
        finally
        {
            await SalirSiHaceFaltaAsync();
            await sesiones.CerrarReproduccionAsync();
        }
    }

    [Fact]
    public async Task Reproduccion_DesdeModoRealEntraEnReproduccionConAvisoYSaleSinTocarLoReal()
    {
        // Arrange: se graba una sesion en demo, se sale y se reproduce desde el modo real.
        ServicioModoDemo demo = _fabrica.Services.GetRequiredService<ServicioModoDemo>();
        ServicioSesiones sesiones = _fabrica.Services.GetRequiredService<ServicioSesiones>();
        await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto", indicativo = "EA4TST", cuadricula = "IN80" });
        await Enviar(HttpMethod.Post, "/api/demo/sesiones/grabar", new { nombre = "Para reproducir", indicativo = "EA4TST", cuadricula = "IN80" });
        await demo.EjecutarPeriodoAsync(3000, DateTimeOffset.UtcNow, default);
        await Enviar(HttpMethod.Post, "/api/demo/sesiones/marcador", new { mensaje = "m" });
        await Enviar(HttpMethod.Post, "/api/demo/sesiones/parar");
        await Enviar(HttpMethod.Post, "/api/demo/salir", new { });
        JsonElement lista = await Cuerpo(await Enviar(HttpMethod.Get, "/api/demo/sesiones"));
        Guid id = lista.GetProperty("sesiones")[0].GetProperty("id").GetGuid();

        try
        {
            // Act
            HttpResponseMessage abrir = await Enviar(HttpMethod.Post, $"/api/demo/sesiones/{id}/abrir");
            IServicioModoDemo modo = _fabrica.Services.GetRequiredService<IServicioModoDemo>();
            HttpResponseMessage velocidad = await Enviar(HttpMethod.Post, "/api/demo/reproduccion", new { accion = "velocidad", valor = 8 });
            HttpResponseMessage saltar = await Enviar(HttpMethod.Post, "/api/demo/reproduccion", new { accion = "saltar", valor = 0 });
            HttpResponseMessage cerrar = await Enviar(HttpMethod.Post, "/api/demo/reproduccion", new { accion = "cerrar" });

            // Assert
            abrir.StatusCode.Should().Be(HttpStatusCode.OK);
            velocidad.StatusCode.Should().Be(HttpStatusCode.OK);
            saltar.StatusCode.Should().Be(HttpStatusCode.OK);
            cerrar.StatusCode.Should().Be(HttpStatusCode.OK);
            modo.Modo.Should().Be(ModoAplicacion.Real);
        }
        finally
        {
            await sesiones.CerrarReproduccionAsync();
        }
    }

    [Fact]
    public async Task BorrarSesion_ExigeConfirmacion()
    {
        // Arrange
        ServicioSesiones sesiones = _fabrica.Services.GetRequiredService<ServicioSesiones>();
        await Enviar(HttpMethod.Post, "/api/demo/sesiones/grabar", new { nombre = "A borrar" });
        await Enviar(HttpMethod.Post, "/api/demo/sesiones/parar");
        JsonElement lista = await Cuerpo(await Enviar(HttpMethod.Get, "/api/demo/sesiones"));
        Guid id = lista.GetProperty("sesiones")[0].GetProperty("id").GetGuid();

        // Act
        HttpResponseMessage sinConfirmar = await Enviar(HttpMethod.Delete, $"/api/demo/sesiones/{id}");
        HttpResponseMessage confirmada = await Enviar(HttpMethod.Delete, $"/api/demo/sesiones/{id}?confirmar=true");
        HttpResponseMessage otraVez = await Enviar(HttpMethod.Delete, $"/api/demo/sesiones/{id}?confirmar=true");

        // Assert
        sinConfirmar.StatusCode.Should().Be(HttpStatusCode.Conflict);
        confirmada.StatusCode.Should().Be(HttpStatusCode.NoContent);
        otraVez.StatusCode.Should().Be(HttpStatusCode.NotFound);
        sesiones.Grabando.Should().BeFalse();
    }

    [Fact]
    public async Task Exportar_Anonimizada_ConAudioSinAceptarElAviso_Devuelve400YSinAudioDevuelveElArchivoLimpio()
    {
        // Arrange
        ServicioModoDemo demo = _fabrica.Services.GetRequiredService<ServicioModoDemo>();
        await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto", indicativo = "EA4TST", cuadricula = "IN80" });
        await Enviar(HttpMethod.Post, "/api/demo/sesiones/grabar", new { nombre = "Anonimizar", indicativo = "EA4TST", cuadricula = "IN80" });
        await demo.EjecutarPeriodoAsync(4000, DateTimeOffset.UtcNow, default);
        await Enviar(HttpMethod.Post, "/api/demo/sesiones/nota", new { mensaje = "mi indicativo EA4TST en IN80" });
        await Enviar(HttpMethod.Post, "/api/demo/sesiones/parar");
        await Enviar(HttpMethod.Post, "/api/demo/salir", new { });
        Guid id = (await Cuerpo(await Enviar(HttpMethod.Get, "/api/demo/sesiones"))).GetProperty("sesiones")[0].GetProperty("id").GetGuid();

        // Act
        HttpResponseMessage conAudioSinAviso = await Enviar(HttpMethod.Get, $"/api/demo/sesiones/{id}/exportar?formato=sesion&anonimizar=true&audio=true");
        HttpResponseMessage soporte = await Enviar(HttpMethod.Get, $"/api/demo/sesiones/{id}/exportar?formato=soporte");
        byte[] bytes = await soporte.Content.ReadAsByteArrayAsync();
        string temporal = Path.Combine(_carpeta, "soporte.rasesion");
        await File.WriteAllBytesAsync(temporal, bytes);

        // Assert
        conAudioSinAviso.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Cuerpo(conAudioSinAviso)).GetProperty("codigoMensaje").GetString().Should().Be("Demo_Err_AvisoAudio");
        soporte.StatusCode.Should().Be(HttpStatusCode.OK);
        RadioAficionado.Infraestructura.Demo.ExportadorSesion.ContieneDatosPropios(temporal, "EA4TST", "IN80", false).Should().BeFalse();
    }

    [Fact]
    public async Task KioscoConClave_SoloSaleConLaClaveCorrectaYNoGuardaLaClaveEnClaro()
    {
        // Arrange
        string rutaClave = Path.Combine(_carpeta, "datos", "demo-kiosco.clave");

        try
        {
            // Act
            HttpResponseMessage iniciar = await Enviar(HttpMethod.Post, "/api/demo/kiosco/iniciar", new { clave = "miClaveSecreta" });
            string guardado = await File.ReadAllTextAsync(rutaClave);
            HttpResponseMessage mala = await Enviar(HttpMethod.Post, "/api/demo/kiosco/salir", new { clave = "otra" });
            HttpResponseMessage pausa = await Enviar(HttpMethod.Post, "/api/demo/kiosco/pausa");
            HttpResponseMessage buena = await Enviar(HttpMethod.Post, "/api/demo/kiosco/salir", new { clave = "miClaveSecreta" });

            // Assert
            iniciar.StatusCode.Should().Be(HttpStatusCode.OK);
            guardado.Should().StartWith("pbkdf2$").And.NotContain("miClaveSecreta");
            mala.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await Cuerpo(pausa)).GetProperty("pausado").GetBoolean().Should().BeTrue();
            buena.StatusCode.Should().Be(HttpStatusCode.OK);
            _fabrica.Services.GetRequiredService<IServicioModoDemo>().Modo.Should().Be(ModoAplicacion.Real);
        }
        finally
        {
            await _fabrica.Services.GetRequiredService<ServicioKiosco>().SalirAsync("miClaveSecreta");
            await SalirSiHaceFaltaAsync();
        }
    }

    [Fact]
    public async Task ModoDemoDeInteroperabilidad_SeActivaYDesactivaConLaDemo()
    {
        // Arrange
        RadioAficionado.Servicio.Interoperabilidad.RegistroModoDemo registro = _fabrica.Services.GetRequiredService<RadioAficionado.Servicio.Interoperabilidad.RegistroModoDemo>();
        registro.Activo.Should().BeFalse();

        // Act
        await Enviar(HttpMethod.Post, "/api/demo/iniciar", new { escenarioId = "primer-contacto" });
        bool enDemo = registro.Activo;
        await Enviar(HttpMethod.Post, "/api/demo/salir", new { });

        // Assert
        enDemo.Should().BeTrue();
        registro.Activo.Should().BeFalse();
    }
}
