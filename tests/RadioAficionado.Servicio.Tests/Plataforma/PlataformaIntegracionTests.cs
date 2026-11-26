using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Servicio.Plataforma;

namespace RadioAficionado.Servicio.Tests.Plataforma;

/// <summary>Interfaz local de la plataforma con el servidor real (credenciales, copias, paquetes, extensiones y diagnostico) y proteccion activada.</summary>
[Trait("Category", "Integration")]
public sealed class PlataformaIntegracionTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly string _datos = Path.Combine(Path.GetTempPath(), "ra-plat-int-" + Guid.NewGuid().ToString("N")[..10]);
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly HttpClient _cliente;

    public PlataformaIntegracionTests(WebApplicationFactory<Program> fabrica)
    {
        Directory.CreateDirectory(_datos);
        _fabrica = PlataformaFabrica.Crear(fabrica, _datos);
        _cliente = _fabrica.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    public void Dispose()
    {
        _cliente.Dispose();
        if (Directory.Exists(_datos))
        {
            try
            {
                Directory.Delete(_datos, recursive: true);
            }
            catch (IOException)
            {
                // Limpieza de mejor esfuerzo.
            }
        }
    }

    private async Task<HttpResponseMessage> Enviar(HttpMethod metodo, string ruta, object? cuerpo = null, string? sitio = "same-origin", string? credencial = null)
    {
        HttpContent? contenido = cuerpo is null ? null : JsonContent.Create(cuerpo);
        return await _cliente.SendAsync(PlataformaFabrica.Peticion(metodo, ruta, sitio, credencial, contenido));
    }

    private async Task<(string Id, string Valor)> CrearCredencialAsync(params string[] permisos)
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/plataforma/credenciales", new { nombre = "prueba", permisos });
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement json = await r.Content.ReadFromJsonAsync<JsonElement>();
        return (json.GetProperty("credencial").GetProperty("id").GetString()!, json.GetProperty("valor").GetString()!);
    }

    [Fact]
    public async Task ProgramaExternoSinCredencial_SeRechaza()
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Get, "/api/plataforma/areas", sitio: null);

        r.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PaginaAjenaIntentaUnaEscritura_SeRechaza()
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/plataforma/copias", sitio: "cross-site");

        r.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ElHealthDelLanzadorNoExigeCredencial()
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Get, "/health/live", sitio: null);

        r.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CredencialDeLectura_LeePeroNoEscribe_YRevocadaDejaDeFuncionar()
    {
        (string id, string valor) = await CrearCredencialAsync("lectura");

        HttpResponseMessage lee = await Enviar(HttpMethod.Get, "/api/plataforma/areas", sitio: null, credencial: valor);
        HttpResponseMessage escribe = await Enviar(HttpMethod.Post, "/api/plataforma/copias", sitio: null, credencial: valor);
        HttpResponseMessage revoca = await Enviar(HttpMethod.Delete, "/api/plataforma/credenciales/" + id);
        HttpResponseMessage trasRevocar = await Enviar(HttpMethod.Get, "/api/plataforma/areas", sitio: null, credencial: valor);

        lee.StatusCode.Should().Be(HttpStatusCode.OK);
        escribe.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        revoca.StatusCode.Should().Be(HttpStatusCode.NoContent);
        trasRevocar.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CrearCredencial_ConPermisoDesconocido_Es400YElValorSoloSaleEnLaCreacion()
    {
        HttpResponseMessage mala = await Enviar(HttpMethod.Post, "/api/plataforma/credenciales", new { nombre = "x", permisos = new[] { "root" } });
        (_, string valor) = await CrearCredencialAsync("lectura");
        string listado = await (await Enviar(HttpMethod.Get, "/api/plataforma/credenciales")).Content.ReadAsStringAsync();

        mala.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        listado.Should().NotContain(valor).And.NotContain("suma").And.NotContain("sal\"");
    }

    [Fact]
    public async Task ExportarEImportar_IdaYVueltaPorLaInterfaz_YQuedaEnElRegistroDeCambios()
    {
        await File.WriteAllTextAsync(Path.Combine(_datos, "configuracion.json"), "{\"Estacion\":{\"Indicativo\":\"EA4ABC\"},\"Qrz\":{\"Password\":\"nuncaEnElPaquete\"}}");

        HttpResponseMessage exportar = await Enviar(HttpMethod.Post, "/api/plataforma/exportar", new { incluirSecretos = false });
        byte[] paquete = await exportar.Content.ReadAsByteArrayAsync();
        File.Delete(Path.Combine(_datos, "configuracion.json"));
        HttpResponseMessage previa = await _cliente.SendAsync(PlataformaFabrica.Peticion(HttpMethod.Post, "/api/plataforma/importar/previsualizar", contenido: new ByteArrayContent(paquete)));
        HttpResponseMessage importar = await _cliente.SendAsync(PlataformaFabrica.Peticion(HttpMethod.Post, "/api/plataforma/importar", contenido: new ByteArrayContent(paquete)));
        string auditoria = await (await Enviar(HttpMethod.Get, "/api/plataforma/auditoria")).Content.ReadAsStringAsync();

        exportar.StatusCode.Should().Be(HttpStatusCode.OK);
        exportar.Content.Headers.ContentDisposition!.FileName.Should().EndWith(ManifiestoPaquete.Extension);
        Encoding.UTF8.GetString(paquete).Should().NotContain("nuncaEnElPaquete");
        previa.StatusCode.Should().Be(HttpStatusCode.OK);
        importar.StatusCode.Should().Be(HttpStatusCode.OK);
        File.ReadAllText(Path.Combine(_datos, "configuracion.json")).Should().Contain("EA4ABC");
        auditoria.Should().Contain("importacion");
    }

    [Fact]
    public async Task Importar_ConUnFicheroQueNoEsUnPaquete_Es400()
    {
        HttpResponseMessage r = await _cliente.SendAsync(PlataformaFabrica.Peticion(HttpMethod.Post, "/api/plataforma/importar", contenido: new ByteArrayContent([1, 2, 3, 4])));

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Exportar_ConSecretosSinFrase_Es400()
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/plataforma/exportar", new { incluirSecretos = true });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Copias_CrearVerificarYRestaurarPorLaInterfaz()
    {
        await File.WriteAllTextAsync(Path.Combine(_datos, "configuracion.json"), "{\"v\":\"original\"}");

        HttpResponseMessage crea = await Enviar(HttpMethod.Post, "/api/plataforma/copias");
        JsonElement copia = await crea.Content.ReadFromJsonAsync<JsonElement>();
        string ruta = copia.GetProperty("ruta").GetString()!;
        await File.WriteAllTextAsync(Path.Combine(_datos, "configuracion.json"), "{\"v\":\"cambiado\"}");
        HttpResponseMessage verifica = await Enviar(HttpMethod.Post, "/api/plataforma/copias/verificar", new { ruta });
        HttpResponseMessage restaura = await Enviar(HttpMethod.Post, "/api/plataforma/copias/restaurar", new { ruta });

        crea.StatusCode.Should().Be(HttpStatusCode.OK);
        (await verifica.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("integra").GetBoolean().Should().BeTrue();
        restaura.StatusCode.Should().Be(HttpStatusCode.OK);
        File.ReadAllText(Path.Combine(_datos, "configuracion.json")).Should().Contain("original");
    }

    [Fact]
    public async Task Copias_RestaurarUnaRutaAjenaALasCopias_Es404()
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/plataforma/copias/restaurar", new { ruta = _datos });

        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Diagnostico_NoContieneSecretosSembradosEnLaConfiguracion()
    {
        await File.WriteAllTextAsync(Path.Combine(_datos, "configuracion.json"), "{\"Qrz\":{\"Password\":\"secretoDeDiagnostico\"},\"Estacion\":{\"Indicativo\":\"EA4ABC\"}}");

        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/plataforma/diagnostico");
        byte[] zip = await r.Content.ReadAsByteArrayAsync();

        r.StatusCode.Should().Be(HttpStatusCode.OK);
        using MemoryStream m = new(zip);
        using ZipArchive a = new(m);
        StringBuilder texto = new();
        foreach (ZipArchiveEntry e in a.Entries)
        {
            using StreamReader lector = new(e.Open());
            texto.AppendLine(lector.ReadToEnd());
        }

        texto.ToString().Should().Contain("EA4ABC").And.NotContain("secretoDeDiagnostico");
    }

    [Fact]
    public async Task Extensiones_InstalarExaminarYDesinstalarPorLaInterfaz()
    {
        string origen = Path.Combine(_datos, "origen-ext");
        Directory.CreateDirectory(origen);
        await File.WriteAllTextAsync(Path.Combine(origen, "tema.json"), "{}");
        await File.WriteAllTextAsync(Path.Combine(origen, "extension.json"), "{\"id\":\"tema-prueba\",\"nombre\":\"Tema\",\"version\":\"1.0\",\"tipo\":\"datos\",\"permisos\":[\"lectura\"],\"contribuciones\":[{\"tipo\":\"tema\",\"fichero\":\"tema.json\"}]}");

        HttpResponseMessage examina = await Enviar(HttpMethod.Post, "/api/plataforma/extensiones/examinar", new { carpeta = origen });
        HttpResponseMessage instala = await Enviar(HttpMethod.Post, "/api/plataforma/extensiones/instalar", new { carpeta = origen, permisos = new[] { "lectura" } });
        string lista = await (await Enviar(HttpMethod.Get, "/api/plataforma/extensiones")).Content.ReadAsStringAsync();
        HttpResponseMessage borra = await Enviar(HttpMethod.Delete, "/api/plataforma/extensiones/tema-prueba");
        HttpResponseMessage borraOtraVez = await Enviar(HttpMethod.Delete, "/api/plataforma/extensiones/tema-prueba");

        examina.StatusCode.Should().Be(HttpStatusCode.OK);
        instala.StatusCode.Should().Be(HttpStatusCode.OK);
        lista.Should().Contain("tema-prueba");
        borra.StatusCode.Should().Be(HttpStatusCode.NoContent);
        borraOtraVez.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Extensiones_ConManifiestoInvalido_Es400ConElMotivo()
    {
        string origen = Path.Combine(_datos, "origen-mala");
        Directory.CreateDirectory(origen);
        await File.WriteAllTextAsync(Path.Combine(origen, "extension.json"), "{\"id\":\"MAL ID\",\"nombre\":\"x\",\"version\":\"1.0\",\"tipo\":\"datos\",\"permisos\":[]}");

        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/plataforma/extensiones/instalar", new { carpeta = origen, permisos = Array.Empty<string>() });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadAsStringAsync()).Should().Contain("id_invalido");
    }

    [Fact]
    public async Task Telemetria_ArrancaDesactivada_YDesactivarBorraTodo()
    {
        JsonElement inicial = await (await Enviar(HttpMethod.Get, "/api/plataforma/telemetria")).Content.ReadFromJsonAsync<JsonElement>();
        await Enviar(HttpMethod.Put, "/api/plataforma/telemetria", new { activada = true, destino = "https://destino-propio.test/x" });
        JsonElement activada = await (await Enviar(HttpMethod.Get, "/api/plataforma/telemetria")).Content.ReadFromJsonAsync<JsonElement>();
        await Enviar(HttpMethod.Put, "/api/plataforma/telemetria", new { activada = false });
        JsonElement final = await (await Enviar(HttpMethod.Get, "/api/plataforma/telemetria")).Content.ReadFromJsonAsync<JsonElement>();

        inicial.GetProperty("activada").GetBoolean().Should().BeFalse();
        activada.GetProperty("activada").GetBoolean().Should().BeTrue();
        final.GetProperty("activada").GetBoolean().Should().BeFalse();
        final.GetProperty("idInstalacion").GetString().Should().BeEmpty();
    }

    [Fact]
    public async Task Actualizaciones_PorDefectoEstanDesactivadas_YNoContactanConNadie()
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Get, "/api/plataforma/actualizaciones/comprobar");

        r.StatusCode.Should().Be(HttpStatusCode.OK);
        (await r.Content.ReadAsStringAsync()).Should().Contain("\"estado\":0");
    }

    [Fact]
    public async Task Webhooks_ConDireccionPublica_Es400()
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Post, "/api/plataforma/webhooks", new { url = "http://8.8.8.8/hook" });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadAsStringAsync()).Should().Contain("NoLocal");
    }

    [Fact]
    public async Task Ajustes_GuardarCorrigeValoresFueraDeRango()
    {
        object ajustes = new
        {
            copias = new { automatica = true, frecuenciaHoras = 99999, diarias = 7, semanales = 4, mensuales = 6 },
            actualizaciones = new { modo = "inventado", canal = "estable" },
            seguridad = new { credencialExterna = "exigir" }
        };

        HttpResponseMessage r = await Enviar(HttpMethod.Put, "/api/plataforma/ajustes", ajustes);
        JsonElement guardados = await r.Content.ReadFromJsonAsync<JsonElement>();

        guardados.GetProperty("copias").GetProperty("frecuenciaHoras").GetInt32().Should().Be(720);
        guardados.GetProperty("actualizaciones").GetProperty("modo").GetString().Should().Be("desactivado");
    }

    [Fact]
    public async Task Ajustes_PutNoPuedeCambiarLaClavePublicaDelActualizador()
    {
        object ajustes = new
        {
            copias = new { automatica = true, frecuenciaHoras = 24, diarias = 7, semanales = 4, mensuales = 6 },
            actualizaciones = new { modo = "descargar", canal = "estable", url = "https://atacante.test", clavePublica = "CLAVE-DEL-ATACANTE" },
            seguridad = new { credencialExterna = "exigir" }
        };

        HttpResponseMessage r = await Enviar(HttpMethod.Put, "/api/plataforma/ajustes", ajustes);
        JsonElement guardados = await r.Content.ReadFromJsonAsync<JsonElement>();
        JsonElement leidos = await (await Enviar(HttpMethod.Get, "/api/plataforma/ajustes")).Content.ReadFromJsonAsync<JsonElement>();

        r.StatusCode.Should().Be(HttpStatusCode.OK);
        guardados.GetProperty("actualizaciones").GetProperty("clavePublica").ValueKind.Should().Be(JsonValueKind.Null);
        leidos.GetProperty("actualizaciones").GetProperty("clavePublica").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Documentacion_ElDocumentoOpenApiIncluyeLosPuntosDeAccesoDeLaPlataforma()
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Get, "/api/docs/openapi.json");
        JsonElement doc = await r.Content.ReadFromJsonAsync<JsonElement>();

        r.StatusCode.Should().Be(HttpStatusCode.OK);
        doc.GetProperty("openapi").GetString().Should().StartWith("3.");
        doc.GetProperty("paths").TryGetProperty("/api/plataforma/exportar", out JsonElement exportar).Should().BeTrue();
        exportar.GetProperty("post").GetProperty("x-permiso").GetString().Should().Be("config");
    }

    [Fact]
    public async Task Visor_FuncionaSinRecursosExternos()
    {
        HttpResponseMessage r = await Enviar(HttpMethod.Get, "/documentacion-api/index.html", sitio: null);
        string html = await r.Content.ReadAsStringAsync();

        r.StatusCode.Should().Be(HttpStatusCode.OK);
        html.Should().NotContain("http://").And.NotContain("https://");
        _fabrica.Services.GetRequiredService<GeneradorOpenApi>().Should().NotBeNull();
    }
}
