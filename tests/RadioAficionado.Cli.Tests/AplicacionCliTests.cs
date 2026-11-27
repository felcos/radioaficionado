using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Cli;
using RadioAficionado.Compartido.Plataforma;

namespace RadioAficionado.Cli.Tests;

public sealed class AplicacionCliTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-cli-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly ManejadorFalso _manejador = new();
    private readonly StringWriter _salida = new();
    private readonly StringWriter _errores = new();
    private readonly Dictionary<string, string?> _entorno = [];

    public AplicacionCliTests()
    {
        Directory.CreateDirectory(_carpeta);
        _entorno["RADIOAFICIONADO_DATOS"] = _carpeta;
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    private async Task<int> EjecutarAsync(params string[] args)
    {
        AplicacionCli app = new(new HttpClient(_manejador), _salida, _errores, n => _entorno.GetValueOrDefault(n), "es");
        return await app.EjecutarAsync(args);
    }

    [Fact]
    public async Task Ayuda_ListaLosComandosConEjemplosYLosCodigosDeSalida()
    {
        int codigo = await EjecutarAsync("ayuda");

        codigo.Should().Be(CodigosSalida.Correcto);
        string texto = _salida.ToString();
        texto.Should().Contain("Ej.:").And.Contain("copia").And.Contain("configuracion").And.Contain("diagnostico").And.Contain("credencial").And.Contain("Codigos de salida");
    }

    [Fact]
    public async Task Ayuda_EnIngles_SeMuestraEnIngles()
    {
        int codigo = await EjecutarAsync("--ayuda", "--idioma", "en");

        codigo.Should().Be(CodigosSalida.Correcto);
        _salida.ToString().Should().Contain("Usage:").And.Contain("E.g.:");
    }

    [Fact]
    public async Task SinComando_EsUsoIncorrectoYMuestraLaAyuda()
    {
        int codigo = await EjecutarAsync();

        codigo.Should().Be(CodigosSalida.UsoIncorrecto);
        _errores.ToString().Should().Contain("Falta el comando");
    }

    [Fact]
    public async Task ComandoDesconocido_EsUsoIncorrecto()
    {
        (await EjecutarAsync("inventado")).Should().Be(CodigosSalida.UsoIncorrecto);
        (await EjecutarAsync("copia", "inventada")).Should().Be(CodigosSalida.UsoIncorrecto);
        (await EjecutarAsync("contactos")).Should().Be(CodigosSalida.UsoIncorrecto);
    }

    [Fact]
    public async Task ServicioNoEnMarcha_DevuelveCodigoDeServicioYMensajeClaro()
    {
        _manejador.Lanza = true;

        int codigo = await EjecutarAsync("contactos", "listar", "--url", "http://localhost:59999");

        codigo.Should().Be(CodigosSalida.ServicioNoDisponible);
        _errores.ToString().Should().Contain("No se pudo conectar con el Servicio en http://localhost:59999");
    }

    [Fact]
    public async Task ServicioNoEnMarcha_ConJson_DaUnJsonConElCodigo()
    {
        _manejador.Lanza = true;

        int codigo = await EjecutarAsync("copia", "listar", "--json");

        codigo.Should().Be(CodigosSalida.ServicioNoDisponible);
        JsonDocument.Parse(_salida.ToString()).RootElement.GetProperty("codigoSalida").GetInt32().Should().Be(3);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, CodigosSalida.NoAutorizado)]
    [InlineData(HttpStatusCode.Forbidden, CodigosSalida.PermisoInsuficiente)]
    [InlineData(HttpStatusCode.NotFound, CodigosSalida.NoEncontrado)]
    [InlineData(HttpStatusCode.Conflict, CodigosSalida.EnCurso)]
    [InlineData(HttpStatusCode.BadRequest, CodigosSalida.DatosNoValidos)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, CodigosSalida.DatosNoValidos)]
    [InlineData(HttpStatusCode.UnprocessableEntity, CodigosSalida.DatosNoValidos)]
    [InlineData(HttpStatusCode.InternalServerError, CodigosSalida.ErrorDelServicio)]
    public async Task UnaRespuestaDeError_SeTraduceAUnCodigoDeSalidaDistinto(HttpStatusCode http, int esperado)
    {
        _manejador.Responder("GET", "/api/plataforma/copias", http, "{\"error\":\"x\"}");

        (await EjecutarAsync("copia", "listar")).Should().Be(esperado);
    }

    [Fact]
    public async Task ContactosListar_ConJson_ImprimeElCuerpoTalCual()
    {
        _manejador.Responder("GET", "/api/logbook", HttpStatusCode.OK, "{\"items\":[{\"indicativoContacto\":\"EA4ABC\"}],\"total\":1}");

        int codigo = await EjecutarAsync("contactos", "listar", "--json", "--buscar", "EA4", "--pagina", "2");

        codigo.Should().Be(0);
        JsonDocument.Parse(_salida.ToString()).RootElement.GetProperty("total").GetInt32().Should().Be(1);
        _manejador.Peticiones.Single().Ruta.Should().Contain("pagina=2").And.Contain("busqueda=EA4");
    }

    [Fact]
    public async Task ContactosListar_SinJson_ImprimeUnaLineaPorContacto()
    {
        _manejador.Responder("GET", "/api/logbook", HttpStatusCode.OK, "{\"items\":[{\"indicativoContacto\":\"EA4ABC\",\"banda\":\"20m\",\"modo\":\"SSB\"}]}");

        await EjecutarAsync("contactos", "listar");

        _salida.ToString().Should().Contain("EA4ABC").And.Contain("20m");
    }

    [Fact]
    public async Task Estado_MuestraElEstadoDelServicioYLaSalud()
    {
        _manejador.Responder("GET", "/health/ready", HttpStatusCode.OK, "Healthy");
        _manejador.Responder("GET", "/api/plataforma/salud", HttpStatusCode.OK, "[{\"id\":\"disco\",\"estado\":\"ok\",\"detalle\":\"900 MB libres\"}]");

        int codigo = await EjecutarAsync("estado");

        codigo.Should().Be(0);
        _salida.ToString().Should().Contain("Healthy").And.Contain("disco");
    }

    [Fact]
    public async Task Estado_ConJson_EsEstructurado()
    {
        _manejador.Responder("GET", "/health/ready", HttpStatusCode.OK, "Healthy");
        _manejador.Responder("GET", "/api/plataforma/salud", HttpStatusCode.OK, "[]");

        await EjecutarAsync("estado", "--json");

        JsonDocument.Parse(_salida.ToString()).RootElement.GetProperty("servicio").GetString().Should().Be("Healthy");
    }

    [Fact]
    public async Task CredencialExplicita_GanaAlEntornoYALaDeSesionLocal()
    {
        File.WriteAllText(Path.Combine(_carpeta, "sesion-local.token"), "ra_sesion_local_valor");
        _entorno["RADIOAFICIONADO_CREDENCIAL"] = "ra_del_entorno";
        _manejador.Responder("GET", "/api/plataforma/copias", HttpStatusCode.OK, "[]");

        await EjecutarAsync("copia", "listar", "--credencial", "ra_explicita");
        _entorno.Remove("RADIOAFICIONADO_CREDENCIAL");
        _manejador.Peticiones.Clear();
        await EjecutarAsync("copia", "listar");

        _manejador.Peticiones.Should().ContainSingle().Which.Autorizacion.Should().Be("Bearer ra_sesion_local_valor");
    }

    [Fact]
    public async Task UrlRemota_NoEnviaElTokenDeSesionLocal()
    {
        File.WriteAllText(Path.Combine(_carpeta, "sesion-local.token"), "ra_sesion_local_valor");
        _manejador.Responder("GET", "/api/plataforma/copias", HttpStatusCode.OK, "[]");

        await EjecutarAsync("copia", "listar", "--url", "http://servidor-ajeno:5200");

        _manejador.Peticiones.Should().OnlyContain(p => string.IsNullOrEmpty(p.Autorizacion));
    }

    [Fact]
    public async Task UrlRemota_ConFlagExplicito_SiEnviaElTokenDeSesionLocal()
    {
        File.WriteAllText(Path.Combine(_carpeta, "sesion-local.token"), "ra_sesion_local_valor");
        _manejador.Responder("GET", "/api/plataforma/copias", HttpStatusCode.OK, "[]");

        await EjecutarAsync("copia", "listar", "--url", "http://servidor-ajeno:5200", "--enviar-sesion-local");

        _manejador.Peticiones.Should().ContainSingle().Which.Autorizacion.Should().Be("Bearer ra_sesion_local_valor");
    }

    [Fact]
    public async Task CredencialDelEntorno_SeEnvia()
    {
        _entorno["RADIOAFICIONADO_CREDENCIAL"] = "ra_del_entorno";
        _manejador.Responder("GET", "/api/plataforma/copias", HttpStatusCode.OK, "[]");

        await EjecutarAsync("copia", "listar");

        _manejador.Peticiones.Single().Autorizacion.Should().Be("Bearer ra_del_entorno");
    }

    [Fact]
    public async Task CopiaCrear_ImprimeLaRutaYConJsonElCuerpo()
    {
        _manejador.Responder("POST", "/api/plataforma/copias", HttpStatusCode.OK, "{\"ruta\":\"C:\\\\x\\\\backup_1\",\"verificacion\":{\"integra\":true}}");

        await EjecutarAsync("copia", "crear");

        _salida.ToString().Should().Contain("Copia creada").And.Contain("backup_1");
    }

    [Fact]
    public async Task CopiaRestaurar_EnviaRutaFicherosYConfirmacionDeBaseDeDatos()
    {
        _manejador.Responder("POST", "/api/plataforma/copias/restaurar", HttpStatusCode.OK, "{\"restaurados\":[\"configuracion.json\"],\"copiaPrevia\":\"p\"}");

        int codigo = await EjecutarAsync("copia", "restaurar", "C:\\copias\\backup_1", "--fichero", "configuracion.json", "--con-bd");

        codigo.Should().Be(0);
        JsonElement cuerpo = JsonDocument.Parse(_manejador.Peticiones.Single().Cuerpo!).RootElement;
        cuerpo.GetProperty("ruta").GetString().Should().Be("C:\\copias\\backup_1");
        cuerpo.GetProperty("incluirBaseDatos").GetBoolean().Should().BeTrue();
        cuerpo.GetProperty("ficheros")[0].GetString().Should().Be("configuracion.json");
    }

    [Fact]
    public async Task CopiaVerificar_SinRuta_EsUsoIncorrecto()
    {
        (await EjecutarAsync("copia", "verificar")).Should().Be(CodigosSalida.UsoIncorrecto);
    }

    [Fact]
    public async Task ConfiguracionExportar_GuardaElPaqueteEnElFichero()
    {
        _manejador.RespuestaBinaria("POST", "/api/plataforma/exportar", [1, 2, 3, 4]);
        string salida = Path.Combine(_carpeta, "mi.rapaquete");

        int codigo = await EjecutarAsync("configuracion", "exportar", "--salida", salida, "--secretos", "--frase", "frase-larga-1");

        codigo.Should().Be(0);
        File.ReadAllBytes(salida).Should().Equal(1, 2, 3, 4);
        JsonElement cuerpo = JsonDocument.Parse(_manejador.Peticiones.Single().Cuerpo!).RootElement;
        cuerpo.GetProperty("incluirSecretos").GetBoolean().Should().BeTrue();
        cuerpo.GetProperty("frasePaso").GetString().Should().Be("frase-larga-1");
    }

    [Fact]
    public async Task ConfiguracionImportar_ConFicheroInexistente_EsDatosNoValidos()
    {
        (await EjecutarAsync("configuracion", "importar", Path.Combine(_carpeta, "no-existe.rapaquete"))).Should().Be(CodigosSalida.DatosNoValidos);
    }

    [Fact]
    public async Task ConfiguracionImportar_EnviaElPaqueteYLaFraseEnCabecera()
    {
        string paquete = Path.Combine(_carpeta, "x.rapaquete");
        File.WriteAllBytes(paquete, [9, 9]);
        _manejador.Responder("POST", "/api/plataforma/importar", HttpStatusCode.OK, "{\"aplicados\":[{},{}]}");

        int codigo = await EjecutarAsync("configuracion", "importar", paquete, "--frase", "frase-larga-1");

        codigo.Should().Be(0);
        _manejador.Peticiones.Single().FrasePaso.Should().Be("frase-larga-1");
        _salida.ToString().Should().Contain("Importados 2");
    }

    [Fact]
    public async Task ConfiguracionImportar_Previsualizar_UsaElPuntoDeVistaPrevia()
    {
        string paquete = Path.Combine(_carpeta, "x.rapaquete");
        File.WriteAllBytes(paquete, [9, 9]);
        _manejador.Responder("POST", "/api/plataforma/importar/previsualizar", HttpStatusCode.OK, "{\"cambios\":[{}]}");

        await EjecutarAsync("configuracion", "importar", paquete, "--previsualizar");

        _manejador.Peticiones.Single().Ruta.Should().EndWith("/importar/previsualizar");
    }

    [Fact]
    public async Task Diagnostico_GuardaElPaquete()
    {
        _manejador.RespuestaBinaria("POST", "/api/plataforma/diagnostico", [5, 6]);
        string salida = Path.Combine(_carpeta, "diag.zip");

        int codigo = await EjecutarAsync("diagnostico", "--salida", salida);

        codigo.Should().Be(0);
        File.Exists(salida).Should().BeTrue();
    }

    [Fact]
    public async Task AdifExportar_Guarda_YAdifImportar_EnviaUnFormulario()
    {
        _manejador.RespuestaBinaria("GET", "/api/logbook/exportar-adif", Encoding.UTF8.GetBytes("<EOH>"));
        string salida = Path.Combine(_carpeta, "libro.adi");
        await EjecutarAsync("adif", "exportar", "--salida", salida);
        _manejador.Responder("POST", "/api/logbook/importar-adif", HttpStatusCode.OK, "{\"importados\":1}");

        int codigo = await EjecutarAsync("adif", "importar", salida);

        File.ReadAllText(salida).Should().Be("<EOH>");
        codigo.Should().Be(0);
        _manejador.Peticiones.Last().TipoContenido.Should().StartWith("multipart/form-data");
    }

    [Fact]
    public async Task CredencialCrear_EnviaNombreYPermisosYMuestraElValor()
    {
        _manejador.Responder("POST", "/api/plataforma/credenciales", HttpStatusCode.OK, "{\"valor\":\"ra_nueva_valor\",\"credencial\":{}}");

        int codigo = await EjecutarAsync("credencial", "crear", "mi-script", "--permisos", "lectura,escritura-log");

        codigo.Should().Be(0);
        _salida.ToString().Should().Contain("ra_nueva_valor");
        JsonElement cuerpo = JsonDocument.Parse(_manejador.Peticiones.Single().Cuerpo!).RootElement;
        cuerpo.GetProperty("nombre").GetString().Should().Be("mi-script");
        cuerpo.GetProperty("permisos").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task CredencialRevocar_ConJson_EsEstructurado()
    {
        _manejador.Responder("DELETE", "/api/plataforma/credenciales/abc", HttpStatusCode.NoContent, string.Empty);

        int codigo = await EjecutarAsync("credencial", "revocar", "abc", "--json");

        codigo.Should().Be(0);
        _salida.ToString().Should().Contain("\"revocada\":true");
    }

    [Fact]
    public async Task Mantenedor_GenerarClavesSumasYFirmar_ProduceUnaFirmaQueElVerificadorAcepta()
    {
        string privada = Path.Combine(_carpeta, "priv.txt");
        string publica = Path.Combine(_carpeta, "pub.txt");
        string paquetes = Path.Combine(_carpeta, "paquetes");
        Directory.CreateDirectory(paquetes);
        File.WriteAllBytes(Path.Combine(paquetes, "Servicio.zip"), [1, 2, 3]);
        string manifiesto = Path.Combine(_carpeta, "manifiesto.json");
        string sobre = Path.Combine(_carpeta, "estable.json");

        int claves = await EjecutarAsync("mantenedor", "generar-claves", "--privada", privada, "--publica", publica);
        int sumas = await EjecutarAsync("mantenedor", "sumas", paquetes, "--version", "2.1.0", "--salida", manifiesto);
        int firma = await EjecutarAsync("mantenedor", "firmar", "--manifiesto", manifiesto, "--clave-privada", privada, "--salida", sobre);

        (claves + sumas + firma).Should().Be(0);
        File.Exists(Path.Combine(paquetes, "SHA256SUMS.txt")).Should().BeTrue();
        SobreManifiestoFirmado? leido = ManifiestoActualizacionJson.LeerSobre(File.ReadAllText(sobre));
        ResultadoVerificacionManifiesto verificado = new VerificadorFirmaActualizacion(File.ReadAllText(publica)).Verificar(leido);
        verificado.Valido.Should().BeTrue();
        verificado.Manifiesto!.Componentes.Single().Sha256.Should().Be(ManifiestoActualizacionJson.Sha256Hex([1, 2, 3]));
    }

    [Fact]
    public async Task Mantenedor_SumasSinVersionValida_EsUsoIncorrecto()
    {
        (await EjecutarAsync("mantenedor", "sumas", _carpeta, "--version", "no-es-version")).Should().Be(CodigosSalida.UsoIncorrecto);
    }

    [Fact]
    public void TextosCli_EspanolEIngles_TienenLasMismasClavesYMarcadores()
    {
        TextosCli.Es.Keys.OrderBy(k => k).Should().Equal(TextosCli.En.Keys.OrderBy(k => k));
        foreach (string clave in TextosCli.Es.Keys)
        {
            string[] es = Regex.Matches(TextosCli.Es[clave], "\\{\\d+\\}").Select(m => m.Value).OrderBy(x => x).ToArray();
            string[] en = Regex.Matches(TextosCli.En[clave], "\\{\\d+\\}").Select(m => m.Value).OrderBy(x => x).ToArray();
            en.Should().Equal(es, "marcadores de {0}", clave);
            TextosCli.Es[clave].Should().NotBeNullOrWhiteSpace();
            TextosCli.En[clave].Should().NotBeNullOrWhiteSpace();
        }
    }

    [Theory]
    [InlineData("en", null, "es", "en")]
    [InlineData(null, "en", "es", "en")]
    [InlineData(null, null, "en-US", "en")]
    [InlineData(null, null, "fr", "es")]
    [InlineData("es", "en", "en", "es")]
    public void ElegirIdioma_PrioridadOpcionEntornoSistema(string? opcion, string? entorno, string sistema, string esperado)
    {
        TextosCli.ElegirIdioma(opcion, entorno, sistema).Should().Be(esperado);
    }

    [Fact]
    public void Argumentos_SeparanPosicionalesOpcionesIndicadoresYValoresRepetidos()
    {
        ArgumentosCli a = ArgumentosCli.Analizar(["copia", "restaurar", "ruta", "--json", "--fichero", "a.json", "--fichero=b.json", "--con-bd", "--url", "http://x"]);

        a.Posicionales.Should().Equal("copia", "restaurar", "ruta");
        a.Tiene("json").Should().BeTrue();
        a.Valores("fichero").Should().Equal("a.json", "b.json");
        a.Valor("url").Should().Be("http://x");
        a.Tiene("con-bd").Should().BeTrue();
    }

    private sealed record Peticion(string Metodo, string Ruta, string? Autorizacion, string? FrasePaso, string? Cuerpo, string? TipoContenido);

    private sealed class ManejadorFalso : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Codigo, byte[] Cuerpo)> _respuestas = [];

        public bool Lanza { get; set; }

        public List<Peticion> Peticiones { get; } = [];

        public void Responder(string metodo, string ruta, HttpStatusCode codigo, string cuerpo) => _respuestas[metodo + " " + ruta] = (codigo, Encoding.UTF8.GetBytes(cuerpo));

        public void RespuestaBinaria(string metodo, string ruta, byte[] cuerpo) => _respuestas[metodo + " " + ruta] = (HttpStatusCode.OK, cuerpo);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Lanza)
            {
                throw new HttpRequestException("Conexion rechazada");
            }

            string? cuerpo = request.Content is null || request.Content is MultipartFormDataContent ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Peticiones.Add(new Peticion(
                request.Method.Method,
                request.RequestUri!.PathAndQuery,
                request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("X-Frase-Paso", out IEnumerable<string>? f) ? f.First() : null,
                cuerpo,
                request.Content?.Headers.ContentType?.ToString()));
            string clave = request.Method.Method + " " + request.RequestUri.AbsolutePath;
            if (!_respuestas.TryGetValue(clave, out (HttpStatusCode Codigo, byte[] Cuerpo) r))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            HttpResponseMessage respuesta = new(r.Codigo) { Content = new ByteArrayContent(r.Cuerpo) };
            respuesta.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            return respuesta;
        }
    }
}
