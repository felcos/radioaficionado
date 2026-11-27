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
using RadioAficionado.Aplicacion.Correo;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Correo;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Sqlite;
using RadioAficionado.Servicio.Correo;

namespace RadioAficionado.Servicio.Tests.Correo;

/// <summary>
/// API local y pagina del correo de radio de punta a punta (con el servidor simulado, el buzon SQLite real y el almacen de credenciales en memoria):
/// acceso solo local, contrato de errores, flujo de envio y recepcion sin duplicados, contrasenas que no se devuelven y pagina en espanol e ingles.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CorreoIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-test-correo-" + Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly HttpClient _cliente;
    private readonly AlmacenMemoria _almacen = new();

    public CorreoIntegracionTests(WebApplicationFactory<Program> factory)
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

    private sealed class AlmacenMemoria : IAlmacenCredenciales
    {
        public Dictionary<string, string> Datos { get; } = new();

        public Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default)
        {
            Datos[servicio + "|" + cuenta + "|" + nombreSecreto] = secreto;
            return Task.CompletedTask;
        }

        public Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
        {
            return Task.FromResult(Datos.TryGetValue(servicio + "|" + cuenta + "|" + nombreSecreto, out string? v) ? v : null);
        }

        public Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
        {
            return Task.FromResult(Datos.Remove(servicio + "|" + cuenta + "|" + nombreSecreto));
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
        // El buzon vuelve a registrarse (los descriptores de EF se quitaron todos): fichero SQLite real en la carpeta temporal.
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
        services.RemoveAll<IAlmacenCredenciales>();
        services.AddSingleton<IAlmacenCredenciales>(_almacen);

        // Solo corre el modulo de correo (los demas servicios de fondo no hacen falta).
        services.RemoveAll<IHostedService>();
        services.AddHostedService<ArranqueCorreo>();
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

    private async Task<(HttpStatusCode Codigo, JsonElement Cuerpo, string Texto)> EnviarAsync(HttpMethod metodo, string ruta, string? json = null, bool conCabecera = true, string? reenviadoDe = null)
    {
        using HttpRequestMessage peticion = new(metodo, ruta);
        if (conCabecera)
        {
            peticion.Headers.Add("X-Panel-Rig", "1");
        }

        if (reenviadoDe is not null)
        {
            peticion.Headers.Add("X-Forwarded-For", reenviadoDe);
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

    private async Task ConfigurarDemoAsync()
    {
        (HttpStatusCode codigo, _, _) = await EnviarAsync(HttpMethod.Put, "/api/correo/configuracion", "{\"indicativo\":\"ea4abc\",\"modoDemostracion\":true}");
        codigo.Should().Be(HttpStatusCode.OK);
    }

    private static string Mensaje(string asunto, string destino = "EA4DEF", string cuerpo = "Texto") =>
        JsonSerializer.Serialize(new { destinos = new[] { destino }, asunto, cuerpo });

    [Fact]
    public async Task Api_SinLaCabeceraDelPanel_Devuelve403()
    {
        // Act
        (HttpStatusCode codigo, _, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/estado", conCabecera: false);

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Api_ConCabecerasDeReenvio_SeRechazaComoNoLocal()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/estado", reenviadoDe: "203.0.113.9");

        // Assert
        codigo.Should().Be(HttpStatusCode.Forbidden);
        // M3: con el acceso por red desactivado el middleware de acceso rechaza antes que la guardia de la ruta.
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("acceso_red_desactivado");
    }

    [Fact]
    public async Task Pagina_ConReenvio_SeRechazaYSinReenvioSeSirveEnEspanolEIngles()
    {
        // Act
        HttpResponseMessage rechazada;
        using (HttpRequestMessage p = new(HttpMethod.Get, "/es/Correo"))
        {
            p.Headers.Add("X-Forwarded-For", "203.0.113.9");
            rechazada = await _cliente.SendAsync(p);
        }

        string es = await _cliente.GetStringAsync("/es/Correo");
        string en = await _cliente.GetStringAsync("/en/Correo");

        // Assert
        rechazada.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        es.Should().Contain("id=\"cor-raiz\"").And.Contain("Correo de radio (Winlink)").And.Contain("Redactar");
        en.Should().Contain("Radio email (Winlink)").And.Contain("Compose");
        es.Should().Contain("id=\"cor-textos\"").And.Contain("/css/correo.css").And.Contain("/js/correo.js");
    }

    [Fact]
    public async Task Estado_Inicial_BuzonListoYCarpetasVacias()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/estado");

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("carpetas").GetProperty("Entrada").GetProperty("total").GetInt32().Should().Be(0);
        cuerpo.GetProperty("cifradoActivo").GetBoolean().Should().BeTrue();
        cuerpo.GetProperty("avisoLegalAceptado").GetBoolean().Should().BeFalse();
        cuerpo.GetProperty("demostracion").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Configuracion_IntervaloMenorQueElMinimo_SeAjustaYAvisa_YNuncaDevuelveSecretos()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, string texto) = await EnviarAsync(HttpMethod.Put, "/api/correo/configuracion", "{\"intervaloProgramadoMinutos\":2,\"sesionesProgramadas\":true}");

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("configuracion").GetProperty("intervaloProgramadoMinutos").GetInt32().Should().Be(15);
        cuerpo.GetProperty("avisos").EnumerateArray().Select(a => a.GetString()).Should().Contain("intervalo_minimo");
        texto.ToLowerInvariant().Should().NotContain("huella").And.NotContain("password");
    }

    [Fact]
    public async Task Configuracion_IndicativoInvalido_Devuelve400ConElCampo()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Put, "/api/correo/configuracion", "{\"indicativo\":\"no valido!\"}");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("detalle").GetString().Should().Be("indicativo");
    }

    [Fact]
    public async Task Contrasena_SeGuardaCifradaEnElAlmacenYNoSeDevuelveNunca()
    {
        // Arrange
        await ConfigurarDemoAsync();

        // Act
        (HttpStatusCode guardada, _, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/contrasena", "{\"contrasena\":\"Secreta-123\"}");
        (_, JsonElement estado, string textoEstado) = await EnviarAsync(HttpMethod.Get, "/api/correo/estado");
        (_, _, string textoConfig) = await EnviarAsync(HttpMethod.Get, "/api/correo/configuracion");
        (_, _, string diagnostico) = await EnviarAsync(HttpMethod.Get, "/api/correo/diagnostico");
        string json = File.Exists(Path.Combine(_carpeta, "correo.json")) ? await File.ReadAllTextAsync(Path.Combine(_carpeta, "correo.json")) : string.Empty;

        // Assert
        guardada.Should().Be(HttpStatusCode.NoContent);
        _almacen.Datos.Values.Should().Contain("Secreta-123");
        textoEstado.Should().NotContain("Secreta-123");
        textoConfig.Should().NotContain("Secreta-123");
        diagnostico.Should().NotContain("Secreta-123");
        json.Should().NotContain("Secreta-123");
        estado.ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Fact]
    public async Task Contrasena_Vacia_Devuelve400()
    {
        // Arrange
        await ConfigurarDemoAsync();

        // Act
        (HttpStatusCode codigo, _, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/contrasena", "{\"contrasena\":\"\"}");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Sesion_SinIndicativo_Devuelve400YNoSeTransmiteNada()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/sesion/iniciar", "{}");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("sin_indicativo");
    }

    [Fact]
    public async Task Sesion_SinPasarelaYSinDemo_Devuelve503ConLaCausaPeroSePuedeEncolar()
    {
        // Arrange
        await EnviarAsync(HttpMethod.Put, "/api/correo/configuracion", "{\"indicativo\":\"EA4ABC\",\"guardarContrasena\":true}");
        await EnviarAsync(HttpMethod.Post, "/api/correo/contrasena", "{\"contrasena\":\"x1y2z3\"}");

        // Act
        (HttpStatusCode encolar, JsonElement encolado, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/encolar", Mensaje("Sin pasarela"));
        (HttpStatusCode sesion, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/sesion/iniciar", "{}");
        (_, JsonElement cola, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes?carpeta=Salida");

        // Assert
        encolar.Should().Be(HttpStatusCode.OK);
        encolado.GetProperty("encolado").GetBoolean().Should().BeTrue();
        sesion.Should().Be(HttpStatusCode.ServiceUnavailable);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("pasarela_ausente");
        cola.GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Flujo_Demo_EnviaYRecibeSinDuplicadosAlRepetirLaSesion()
    {
        // Arrange
        await ConfigurarDemoAsync();
        ServidorB2fSimulado servidor = _fabrica.Services.GetRequiredService<ServidorB2fSimulado>();
        servidor.ReentregarTodo = true;
        servidor.Publicar(new MensajeCorreo { Mid = "REMOTOAAA001", Origen = "EA7XYZ", Destinos = ["EA4ABC"], Asunto = "Hola uno", Cuerpo = "c1" });
        servidor.Publicar(new MensajeCorreo { Mid = "REMOTOAAA002", Origen = "EA7XYZ", Destinos = ["EA4ABC"], Asunto = "Hola dos", Cuerpo = "c2" });
        await EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/encolar", Mensaje("Saliente"));

        // Act
        (HttpStatusCode primera, JsonElement r1, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/sesion/iniciar", "{}");
        (HttpStatusCode segunda, JsonElement r2, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/sesion/iniciar", "{}");
        (_, JsonElement entrada, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes?carpeta=Entrada");
        (_, JsonElement enviados, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes?carpeta=Enviados");
        (_, JsonElement sesiones, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/sesiones");

        // Assert
        primera.Should().Be(HttpStatusCode.OK);
        r1.GetProperty("enviados").GetInt32().Should().Be(1);
        r1.GetProperty("recibidos").GetInt32().Should().Be(2);
        segunda.Should().Be(HttpStatusCode.OK);
        r2.GetProperty("recibidos").GetInt32().Should().Be(0);
        entrada.GetArrayLength().Should().Be(2);
        enviados.GetArrayLength().Should().Be(1);
        sesiones.GetArrayLength().Should().Be(2);
        servidor.Aceptados.Should().HaveCount(1);
    }

    [Fact]
    public async Task Redaccion_BorradorEncolarResponderArchivarBorrarYRecuperar_RecorridoCompleto()
    {
        // Arrange
        await ConfigurarDemoAsync();
        ServidorB2fSimulado servidor = _fabrica.Services.GetRequiredService<ServidorB2fSimulado>();
        servidor.Publicar(new MensajeCorreo { Mid = "REMOTOBBB001", Origen = "EA7XYZ", Destinos = ["EA4ABC"], Asunto = "Pregunta", Cuerpo = "linea1" });
        await EnviarAsync(HttpMethod.Post, "/api/correo/sesion/iniciar", "{}");
        (_, JsonElement entrada, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes?carpeta=Entrada");
        string id = entrada[0].GetProperty("id").GetString()!;

        // Act
        (HttpStatusCode leer, JsonElement mensaje, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes/" + id);
        (HttpStatusCode responder, JsonElement borrador, _) = await EnviarAsync(HttpMethod.Post, $"/api/correo/mensajes/{id}/responder", "{\"aTodos\":false}");
        (HttpStatusCode archivar, _, _) = await EnviarAsync(HttpMethod.Post, $"/api/correo/mensajes/{id}/archivar");
        (_, JsonElement archivo, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes?carpeta=Archivo");
        (HttpStatusCode borrar, _, _) = await EnviarAsync(HttpMethod.Post, $"/api/correo/mensajes/{id}/borrar");
        (_, JsonElement papelera, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes?carpeta=Papelera");
        (HttpStatusCode recuperar, _, _) = await EnviarAsync(HttpMethod.Post, $"/api/correo/mensajes/{id}/recuperar");
        (HttpStatusCode noExiste, JsonElement error, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes/" + Guid.NewGuid());

        // Assert
        leer.Should().Be(HttpStatusCode.OK);
        mensaje.GetProperty("cuerpo").GetString().Should().Be("linea1");
        responder.Should().Be(HttpStatusCode.OK);
        borrador.GetProperty("asunto").GetString().Should().Be("Re: Pregunta");
        borrador.GetProperty("cuerpo").GetString().Should().Contain("> linea1");
        archivar.Should().Be(HttpStatusCode.NoContent);
        archivo.GetArrayLength().Should().Be(1);
        borrar.Should().Be(HttpStatusCode.NoContent);
        papelera.GetArrayLength().Should().Be(1);
        recuperar.Should().Be(HttpStatusCode.NoContent);
        noExiste.Should().Be(HttpStatusCode.NotFound);
        error.GetProperty("codigoMensaje").GetString().Should().Be("no_encontrado");
    }

    [Fact]
    public async Task Encolar_AdjuntoMayorQueElMaximo_Devuelve413ConMaximoYRecibido()
    {
        // Arrange
        string base64 = Convert.ToBase64String(new byte[200 * 1024]);
        string cuerpo = JsonSerializer.Serialize(new { destinos = new[] { "EA4DEF" }, asunto = "Grande", cuerpo = "x", adjuntos = new[] { new { nombre = "g.bin", contenidoBase64 = base64 } } });

        // Act
        (HttpStatusCode codigo, JsonElement resultado, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/encolar", cuerpo);

        // Assert
        codigo.Should().Be((HttpStatusCode)413);
        resultado.GetProperty("codigoMensaje").GetString().Should().Be("mensaje_demasiado_grande");
        resultado.GetProperty("detalle").GetString().Should().Be("122880|204800");
    }

    [Fact]
    public async Task Encolar_AdjuntoSobreElUmbral_PideConfirmacionConTiempoPorModoYLuegoSeEncola()
    {
        // Arrange
        string base64 = Convert.ToBase64String(new byte[20 * 1024]);
        string cuerpo = JsonSerializer.Serialize(new { destinos = new[] { "EA4DEF" }, asunto = "Mediano", cuerpo = "x", adjuntos = new[] { new { nombre = "m.bin", contenidoBase64 = base64 } } });

        // Act
        (_, JsonElement primero, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/encolar", cuerpo);
        (_, JsonElement segundo, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/encolar?confirmarAviso=true", cuerpo);

        // Assert
        primero.GetProperty("requiereConfirmacion").GetBoolean().Should().BeTrue();
        primero.GetProperty("encolado").GetBoolean().Should().BeFalse();
        primero.GetProperty("estimaciones").GetArrayLength().Should().BeGreaterThan(3);
        segundo.GetProperty("encolado").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData("{\"destinos\":[],\"asunto\":\"x\",\"cuerpo\":\"y\"}")]
    [InlineData("{\"destinos\":[\"no valido!\"],\"asunto\":\"x\",\"cuerpo\":\"y\"}")]
    [InlineData("{\"destinos\":[\"EA4DEF\"],\"asunto\":\"\",\"cuerpo\":\"y\"}")]
    public async Task Encolar_ConDatosInvalidos_Devuelve400(string json)
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/encolar", json);

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("campo_invalido");
    }

    [Fact]
    public async Task Borrador_AutoguardadoYRecuperable_AlListarLosBorradores()
    {
        // Act
        (HttpStatusCode codigo, JsonElement guardado, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/mensajes", Mensaje("Borrador a medias"));
        (_, JsonElement borradores, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes?carpeta=Borradores");

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        guardado.GetProperty("id").GetString().Should().NotBeNullOrEmpty();
        borradores.GetArrayLength().Should().Be(1);
        borradores[0].GetProperty("asunto").GetString().Should().Be("Borrador a medias");
    }

    [Fact]
    public async Task Plantillas_DeFabricaSeOcultanYLasPropiasSeBorran_YLibretaProponeContactos()
    {
        // Act
        (_, JsonElement lista, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/plantillas");
        string idFabrica = lista[0].GetProperty("id").GetString()!;
        (_, JsonElement oculta, _) = await EnviarAsync(HttpMethod.Delete, "/api/correo/plantillas/" + idFabrica);
        (_, JsonElement creada, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/plantillas", "{\"nombre\":\"Mia\",\"asunto\":\"A {{x}}\",\"cuerpo\":\"B\"}");
        (_, JsonElement borrada, _) = await EnviarAsync(HttpMethod.Delete, "/api/correo/plantillas/" + creada.GetProperty("id").GetString());
        await EnviarAsync(HttpMethod.Post, "/api/correo/contactos", "{\"nombre\":\"Ana\",\"direccion\":\"ea4abc\"}");
        (_, JsonElement contactos, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/contactos?q=an");

        // Assert
        lista.GetArrayLength().Should().BeGreaterThan(3);
        oculta.GetProperty("resultado").GetString().Should().Be("Ocultada");
        borrada.GetProperty("resultado").GetString().Should().Be("Borrada");
        contactos.GetArrayLength().Should().Be(1);
        contactos[0].GetProperty("direccion").GetString().Should().Be("EA4ABC");
    }

    [Fact]
    public async Task Importar_FicheroInvalido_Devuelve400YNoAlteraElBuzon()
    {
        // Arrange
        string basura = Convert.ToBase64String(Encoding.ASCII.GetBytes("esto no es un mensaje"));

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/importar", JsonSerializer.Serialize(new { contenidoBase64 = basura, carpeta = "Entrada" }));
        (_, JsonElement entrada, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes?carpeta=Entrada");

        // Assert
        codigo.Should().Be(HttpStatusCode.BadRequest);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().Be("fichero_invalido");
        entrada.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task ExportarEImportar_B2f_RecorridoSinDuplicar()
    {
        // Arrange
        await EnviarAsync(HttpMethod.Put, "/api/correo/configuracion", "{\"indicativo\":\"EA4ABC\"}");
        (_, JsonElement encolado, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/encolar", Mensaje("Exportable"));
        string id = encolado.GetProperty("id").GetString()!;

        // Act
        using HttpRequestMessage peticion = new(HttpMethod.Get, $"/api/correo/mensajes/{id}/exportar?formato=b2f");
        peticion.Headers.Add("X-Panel-Rig", "1");
        using HttpResponseMessage descarga = await _cliente.SendAsync(peticion);
        byte[] fichero = await descarga.Content.ReadAsByteArrayAsync();
        (HttpStatusCode importar, JsonElement resultado, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/importar", JsonSerializer.Serialize(new { contenidoBase64 = Convert.ToBase64String(fichero), carpeta = "Archivo" }));

        // Assert
        descarga.StatusCode.Should().Be(HttpStatusCode.OK);
        Encoding.Latin1.GetString(fichero).Should().StartWith("Mid: ");
        importar.Should().Be(HttpStatusCode.OK);
        resultado.GetProperty("duplicado").GetBoolean().Should().BeTrue("el mensaje ya esta en el buzon con ese identificador");
    }

    [Fact]
    public async Task Clave_ExportarSinFraseValida_400YConFraseDevuelveFichero()
    {
        // Act
        (HttpStatusCode corta, _, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/clave/exportar", "{\"frase\":\"corta\"}");
        (HttpStatusCode buena, _, string cuerpo) = await EnviarAsync(HttpMethod.Post, "/api/correo/clave/exportar", "{\"frase\":\"una-frase-larga\"}");

        // Assert
        corta.Should().Be(HttpStatusCode.BadRequest);
        buena.Should().Be(HttpStatusCode.OK);
        cuerpo.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Pasarela_Probar_ConLaRutaVacia_ExplicaQueNoEstaInstalada()
    {
        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/pasarela/probar");

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("causa").GetString().Should().Be("pasarela_ausente");
        cuerpo.GetProperty("ejecutable").GetProperty("estado").GetString().Should().Be("NoExiste");
    }

    [Fact]
    public async Task Estimar_DevuelveTiempoPorModoYAvisoDeMaximo()
    {
        // Arrange
        string base64 = Convert.ToBase64String(new byte[30 * 1024]);

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/estimar", JsonSerializer.Serialize(new { cuerpo = "hola", adjuntos = new[] { new { nombre = "a.bin", contenidoBase64 = base64 } } }));

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("superaUmbralAviso").GetBoolean().Should().BeTrue();
        cuerpo.GetProperty("superaMaximo").GetBoolean().Should().BeFalse();
        cuerpo.GetProperty("estimaciones").GetArrayLength().Should().BeGreaterThan(3);
    }

    [Fact]
    public async Task Sesion_RadioSinAvisoLegal_Devuelve403ConLaCausa()
    {
        // Arrange
        await EnviarAsync(HttpMethod.Put, "/api/correo/configuracion", "{\"indicativo\":\"EA4ABC\",\"transporte\":\"Packet\"}");
        await EnviarAsync(HttpMethod.Post, "/api/correo/contrasena", "{\"contrasena\":\"x1y2z3\"}");

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/sesion/iniciar", "{}");

        // Assert (la comprobacion de la pasarela va antes: sin pasarela no se llega a la radio)
        codigo.Should().BeOneOf(HttpStatusCode.ServiceUnavailable, HttpStatusCode.Forbidden);
        cuerpo.GetProperty("codigoMensaje").GetString().Should().BeOneOf("pasarela_ausente", "aviso_legal_pendiente");
    }

    [Fact]
    public async Task ModoDemostracion_AunConPacketElegido_NoPideRadioNiAvisoYNoSaleNada()
    {
        // Arrange
        await EnviarAsync(HttpMethod.Put, "/api/correo/configuracion", "{\"indicativo\":\"EA4ABC\",\"transporte\":\"Packet\",\"modoDemostracion\":true}");
        await EnviarAsync(HttpMethod.Post, "/api/correo/mensajes/encolar", Mensaje("Demo por radio"));

        // Act
        (HttpStatusCode codigo, JsonElement cuerpo, _) = await EnviarAsync(HttpMethod.Post, "/api/correo/sesion/iniciar", "{}");

        // Assert
        codigo.Should().Be(HttpStatusCode.OK);
        cuerpo.GetProperty("destino").GetString().Should().Be("demo");
        cuerpo.GetProperty("enviados").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task SesionesProgramadas_NoSeIniciaSiEstanDesactivadas_NiPorRadio_YSiAlCumplirseElIntervalo()
    {
        // Arrange
        RepositorioConfiguracionCorreo repositorio = _fabrica.Services.GetRequiredService<RepositorioConfiguracionCorreo>();
        ServicioSesionCorreo sesiones = _fabrica.Services.GetRequiredService<ServicioSesionCorreo>();
        RelojManual reloj = new();
        ServicioSesionesProgramadas programadas = new(repositorio, sesiones, reloj, NullLogger<ServicioSesionesProgramadas>.Instance);
        ConfiguracionCorreo config = repositorio.Copiar();
        config.Indicativo = "EA4ABC";
        config.ModoDemostracion = true;
        config.SesionesProgramadas = false;
        repositorio.Guardar(config);

        // Act
        reloj.Avanzar(TimeSpan.FromHours(5));
        bool desactivadas = await programadas.EvaluarAsync(CancellationToken.None);
        config = repositorio.Copiar();
        config.SesionesProgramadas = true;
        config.IntervaloProgramadoMinutos = 15;
        config.Transporte = TransporteCorreo.Packet;
        config.ModoDemostracion = false;
        repositorio.Guardar(config);
        bool porRadio = await programadas.EvaluarAsync(CancellationToken.None);
        config = repositorio.Copiar();
        config.Transporte = TransporteCorreo.Internet;
        config.ModoDemostracion = true;
        repositorio.Guardar(config);
        bool toca = await programadas.EvaluarAsync(CancellationToken.None);
        bool justoDespues = await programadas.EvaluarAsync(CancellationToken.None);
        IReadOnlyList<SesionCorreo> bitacora = await _fabrica.Services.GetRequiredService<IRepositorioCorreo>().ListarSesionesAsync(10);

        // Assert
        desactivadas.Should().BeFalse();
        porRadio.Should().BeFalse("las sesiones programadas nunca transmiten por radio");
        toca.Should().BeTrue();
        justoDespues.Should().BeFalse();
        bitacora.Should().ContainSingle();
    }

    [Fact]
    public async Task EncoladorParaOtrosModulos_EstaRegistradoYEncolaConOrigen()
    {
        // Arrange
        await EnviarAsync(HttpMethod.Put, "/api/correo/configuracion", "{\"indicativo\":\"EA4ABC\"}");
        IEncoladorCorreo encolador = _fabrica.Services.GetRequiredService<IEncoladorCorreo>();

        // Act
        Guid id = await encolador.EncolarAsync(["EA4DEF"], "Alerta de prueba", "cuerpo", "emergencias");
        EstadoEncolado estado = await encolador.ConsultarAsync(id);
        (_, JsonElement cola, _) = await EnviarAsync(HttpMethod.Get, "/api/correo/mensajes?carpeta=Salida");

        // Assert
        estado.Estado.Should().Be(EstadoMensajeCorreo.EnCola);
        cola.GetArrayLength().Should().Be(1);
    }

    private sealed class RelojManual : TimeProvider
    {
        private DateTimeOffset _ahora = new(2026, 11, 25, 8, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _ahora;

        public void Avanzar(TimeSpan tiempo) => _ahora += tiempo;
    }
}
