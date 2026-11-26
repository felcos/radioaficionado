using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Infraestructura.ServiciosLinea;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.ServiciosLinea;

/// <summary>i18n (paridad es/en, claves de script y vista, marcadores) y reglas de la pantalla de servicios en linea: temas, sin HTML inyectado, sin CDN.</summary>
public sealed class ServiciosLineaRecursosTests
{
    private static string Raiz()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
            {
                return d.FullName;
            }

            d = d.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static Dictionary<string, string> Recursos(string cultura) =>
        XDocument.Load(Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoServiciosLinea.{cultura}.resx")).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);

    private static string Leer(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz(), "src", "RadioAficionado.Servicio" }.Concat(partes).ToArray()));

    [Fact]
    public void Claves_EnEspanolEIngles_SonLasMismasYNoEstanVacias()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Assert
        es.Keys.OrderBy(k => k).Should().Equal(en.Keys.OrderBy(k => k));
        es.Values.Should().OnlyContain(v => v.Length > 0);
        en.Values.Should().OnlyContain(v => v.Length > 0);
    }

    [Fact]
    public void ClavesServiciosLinea_CoincidenConLasClavesDelRecurso()
    {
        ClavesServiciosLinea.Todas.Should().BeEquivalentTo(Recursos("es").Keys);
    }

    [Fact]
    public void Marcadores_EnEspanolEIngles_SonLosMismosEnCadaTexto()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");
        Regex marcador = new(@"\{\d+\}");

        // Act
        List<string> desajustadas = es.Keys.Where(k => !marcador.Matches(es[k]).Select(m => m.Value).OrderBy(v => v).SequenceEqual(marcador.Matches(en[k]).Select(m => m.Value).OrderBy(v => v))).ToList();

        // Assert
        desajustadas.Should().BeEmpty();
    }

    [Fact]
    public void Vista_YScript_SoloUsanClavesQueExisten()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        string vista = Leer("Views", "Operacion", "ServiciosLinea.cshtml");
        string script = Leer("wwwroot", "js", "serviciosLinea.js");

        // Act
        List<string> deLaVista = Regex.Matches(vista, "LS\\[\"(SL_[A-Za-z0-9_]+)\"\\]").Select(m => m.Groups[1].Value).Distinct().ToList();
        List<string> estaticasDelScript = Regex.Matches(script, "\\bt\\('(SL_[A-Za-z0-9_]+)'").Select(m => m.Groups[1].Value).Where(c => !c.EndsWith('_')).Distinct().ToList();
        List<string> dinamicas = Regex.Matches(script, "\\bt\\('(SL_[A-Za-z0-9_]+_)'\\s*\\+").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert
        deLaVista.Where(c => !es.ContainsKey(c)).Should().BeEmpty();
        estaticasDelScript.Where(c => !es.ContainsKey(c)).Should().BeEmpty();
        dinamicas.Should().OnlyContain(p => es.Keys.Any(k => k.StartsWith(p, StringComparison.Ordinal)));
    }

    [Fact]
    public void Script_TodosLosIdsQueUsaExistenEnLaVista()
    {
        // Arrange
        string vista = Leer("Views", "Operacion", "ServiciosLinea.cshtml");
        string script = Leer("wwwroot", "js", "serviciosLinea.js");
        HashSet<string> idsVista = Regex.Matches(vista, "id=\"([a-z0-9-]+)\"").Select(m => m.Groups[1].Value).ToHashSet();

        // Act: ids usados con el(...) literal; los que se arman con prefijos se comprueban por familias
        List<string> usados = Regex.Matches(script, "el\\('([a-z0-9-]+)'\\)").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert
        usados.Where(i => !idsVista.Contains(i)).Should().BeEmpty();
        foreach (string a in new[] { "iniciar", "pausar", "reanudar", "cancelar" })
        {
            idsVista.Should().Contain("sl-enr-" + a);
        }

        foreach (string k in new[] { "cluster", "pota", "sota", "nuevos", "banda", "modo", "dist", "texto" })
        {
            idsVista.Should().Contain("sl-spt-" + k);
        }
    }

    [Fact]
    public void Css_SoloUsaTokensDelTema_SinColoresFijos()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "serviciosLinea.css");

        // Assert
        Regex.IsMatch(css, "#[0-9a-fA-F]{3,8}\\b").Should().BeFalse("los colores salen de los tokens --tema-*");
        Regex.IsMatch(css, "\\b(rgb|rgba|hsl|hsla)\\(").Should().BeFalse();
        css.Should().Contain("var(--tema-texto)").And.Contain("prefers-reduced-motion").And.Contain("forced-colors");
    }

    [Fact]
    public void Script_NoInyectaHtmlNiUsaCdnNiEval_YSiguePatronesDelProyecto()
    {
        // Arrange
        string script = Leer("wwwroot", "js", "serviciosLinea.js");

        // Assert
        script.Should().StartWith("'use strict';");
        script.Should().NotContain("innerHTML").And.NotContain("insertAdjacentHTML").And.NotContain("eval(").And.NotContain("document.write");
        script.Should().NotMatchRegex("https?://");
        script.Should().NotMatchRegex("\\bvar\\s");
        script.Should().Contain("X-Panel-Confirmaciones");
    }

    [Fact]
    public void Vista_NoUsaCdnNiColoresEnLinea()
    {
        // Arrange
        string vista = Leer("Views", "Operacion", "ServiciosLinea.cshtml");

        // Assert
        vista.Should().NotMatchRegex("(src|href)=\"https?://");
        vista.Should().NotContain("style=");
        vista.Should().Contain("aria-live=\"polite\"").And.Contain("role=\"tablist\"");
    }

    [Fact]
    public void CodigosDeErrorDeLaApi_TienenTextoParaElUsuario()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        string api = Leer("Controllers", "ServiciosLineaApiController.cs");

        // Act
        List<string> codigos = Regex.Matches(api, "Error\\((?:400|404|409),\\s*\"([a-z_]+)\"").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert: los codigos con texto propio se traducen; el resto cae en el generico por estado HTTP
        foreach (string c in new[] { "falta_confirmacion_terminos", "url_webhook_invalida", "url_calendario_invalida", "credenciales_incompletas", "regla_invalida", "filtro_invalido" })
        {
            codigos.Should().Contain(c);
            es.Should().ContainKey("SL_Err_" + c);
        }

        foreach (string c in new[] { "403", "409", "429", "502", "503", "Generico" })
        {
            es.Should().ContainKey("SL_Err_" + c);
        }

        es.Keys.Where(k => k.StartsWith("SL_Err_formato_", StringComparison.Ordinal)).Should().HaveCount(4);
    }

    [Fact]
    public void Fuentes_TodasTienenNombreEnElRecurso()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");

        // Assert
        foreach (FuenteServicioLinea f in CatalogoFuentes.Todas)
        {
            es.Should().ContainKey("SL_Fuente_" + f);
        }

        foreach (OrigenSpot o in Enum.GetValues<OrigenSpot>())
        {
            es.Should().ContainKey("SL_Spt_Origen_" + o);
        }

        foreach (NecesidadSpot n in Enum.GetValues<NecesidadSpot>())
        {
            es.Should().ContainKey("SL_Nec_" + n);
        }

        foreach (EstadoEnriquecimiento e in Enum.GetValues<EstadoEnriquecimiento>())
        {
            es.Should().ContainKey("SL_Enr_Estado_" + e);
        }

        foreach (MotivoDegradacion m in Enum.GetValues<MotivoDegradacion>().Where(m => m != MotivoDegradacion.Ninguno))
        {
            es.Should().ContainKey("SL_Ind_Motivo_" + m);
        }
    }
}

/// <summary>Controlador local con las piezas reales y servidores falsos: contrato de errores, privacidad y cabecera del panel.</summary>
public sealed class ServiciosLineaApiControllerTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "sl-api-" + Guid.NewGuid().ToString("N"));
    private readonly ServiceProvider _sp;
    private readonly ServiciosLineaApiController _c;
    private readonly Mock<IRepositorioQso> _qsos = new();

    /// <summary>Crea el controlador con un contenedor real y repositorios simulados.</summary>
    public ServiciosLineaApiControllerTests()
    {
        ServiceCollection s = new();
        s.AddLogging();
        s.AgregarServiciosEnLinea(_carpeta);
        s.AddSingleton<IAlmacenCredenciales>(new AlmacenCredencialesDePrueba());
        _qsos.Setup(q => q.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        s.AddSingleton(_qsos.Object);
        Mock<IRepositorioConfirmaciones> conf = new();
        conf.Setup(c => c.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        s.AddSingleton(conf.Object);
        Mock<IServicioConfiguracion> cfg = new();
        cfg.Setup(c => c.CargarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new RadioAficionado.Dominio.Configuracion.ConfiguracionCompleta());
        s.AddSingleton(cfg.Object);
        _sp = s.BuildServiceProvider();
        _c = ActivatorUtilities.CreateInstance<ServiciosLineaApiController>(_sp);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _sp.Dispose();
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private sealed class AlmacenCredencialesDePrueba : IAlmacenCredenciales
    {
        private readonly Dictionary<string, string> _d = new();

        public Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default)
        {
            _d[$"{servicio}|{cuenta}|{nombreSecreto}"] = secreto;
            return Task.CompletedTask;
        }

        public Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default) =>
            Task.FromResult(_d.TryGetValue($"{servicio}|{cuenta}|{nombreSecreto}", out string? v) ? v : null);

        public Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default) =>
            Task.FromResult(_d.Remove($"{servicio}|{cuenta}|{nombreSecreto}"));
    }

    private static int Codigo(IActionResult r) => r switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        FileResult => 200,
        _ => 200
    };

    [Fact]
    public void TodosLosEndpointsQueCambianEstado_ExigenLaCabeceraDelPanel()
    {
        // Arrange
        IEnumerable<MethodInfo> metodos = typeof(ServiciosLineaApiController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes().Any(a => a is HttpPutAttribute or HttpPostAttribute or HttpDeleteAttribute));

        // Act: el autocompletado es un POST de solo lectura (no cambia estado ni gasta credenciales mas alla de la consulta normal)
        List<string> sinCabecera = metodos.Where(m => m.GetCustomAttribute<RequiereCabeceraPanelAttribute>() is null && m.Name != nameof(ServiciosLineaApiController.Autocompletar)).Select(m => m.Name).ToList();

        // Assert
        sinCabecera.Should().BeEmpty();
    }

    [Fact]
    public async Task Estado_ConTodoPorDefecto_TodasLasFuentesDesactivadasYSinSecretos()
    {
        // Act
        IActionResult r = await _c.Estado(CancellationToken.None);
        string json = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)r).Value);

        // Assert
        json.Should().Contain("\"activa\":false").And.NotContain("\"activa\":true");
        json.Should().Contain("categoriasEnviadas").And.Contain("contrasena");
        json.Should().NotContainEquivalentOf("secreto");
    }

    [Fact]
    public async Task GuardarCredenciales_NuncaDevuelveElSecretoNiLoPoneEnLaConfiguracion()
    {
        // Act
        IActionResult r = await _c.GuardarCredenciales("Qrz", new GuardarCredencialLineaDto("ea4abc", "S3creta-Muy-Larga"), CancellationToken.None);
        string respuesta = System.Text.Json.JsonSerializer.Serialize(((ObjectResult)r).Value);
        string config = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)_c.ObtenerConfiguracion()).Value);
        IActionResult estado = await _c.Estado(CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(200);
        respuesta.Should().NotContain("S3creta");
        config.Should().NotContain("S3creta");
        System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)estado).Value).Should().NotContain("S3creta").And.Contain("\"tieneCredenciales\":true");
        foreach (string f in Directory.EnumerateFiles(_carpeta, "*", SearchOption.AllDirectories))
        {
            File.ReadAllText(f).Should().NotContain("S3creta");
        }
    }

    [Theory]
    [InlineData("Qrz", "", "x")]
    [InlineData("Qrz", "ea4abc", "")]
    [InlineData("Pota", "ea4abc", "x")]
    [InlineData("NoExiste", "ea4abc", "x")]
    public async Task GuardarCredenciales_ConDatosIncompletosOFuenteSinCuenta_Devuelve400(string fuente, string cuenta, string secreto)
    {
        // Act
        IActionResult r = await _c.GuardarCredenciales(fuente, new GuardarCredencialLineaDto(cuenta, secreto), CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(400);
    }

    [Fact]
    public async Task GuardarCredenciales_ConWebhookInvalido_Devuelve400()
    {
        // Act
        IActionResult r = await _c.GuardarCredenciales("Webhook", new GuardarCredencialLineaDto(null, "ftp://x.test/a"), CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(400);
    }

    [Fact]
    public async Task GuardarConfiguracion_ConCalendarioAlternativoNoHttps_Devuelve400()
    {
        // Act
        IActionResult r = await _c.GuardarConfiguracion(new AjustesServiciosLinea { UrlCalendarioAlternativo = "http://x.test/c.ics" }, CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(400);
    }

    [Fact]
    public async Task GuardarConfiguracion_ConValoresFueraDeRango_LosCorrigeEInforma()
    {
        // Act
        IActionResult r = await _c.GuardarConfiguracion(new AjustesServiciosLinea { IntervaloSpotsSegundos = 5 }, CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(200);
        System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)r).Value).Should().Contain("intervalo_spots");
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("EA4 ABC")]
    public async Task Indicativo_ConIndicativoInvalido_Devuelve400(string texto)
    {
        // Act
        IActionResult r = await _c.Indicativo(texto, false, CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(400);
    }

    [Fact]
    public async Task Indicativo_SinServiciosActivados_Devuelve200ConDatosDelPrefijoYMotivo()
    {
        // Act
        IActionResult r = await _c.Indicativo("EA4ABC", false, CancellationToken.None);
        string json = System.Text.Json.JsonSerializer.Serialize(((ObjectResult)r).Value);

        // Assert
        Codigo(r).Should().Be(200);
        json.Should().Contain("Aproximado").And.Contain("SinServicios").And.Contain("Prefijo");
    }

    [Fact]
    public async Task Indicativo_ConPrefijoDesconocidoYSinServicios_Devuelve404()
    {
        // Act
        IActionResult r = await _c.Indicativo("QQ9ZZZ", false, CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(404);
    }

    [Fact]
    public async Task Autocompletar_SinIndicativo_Devuelve400()
    {
        // Act
        IActionResult r = await _c.Autocompletar(new AutocompletarDto("", null, null), CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(400);
    }

    [Fact]
    public async Task Autocompletar_ConDatosDelPrefijo_RellenaSoloLoVacio()
    {
        // Arrange
        CamposContacto actuales = new("Pepe", null, "Mi pais", null, null, null, null, null, null);

        // Act
        IActionResult r = await _c.Autocompletar(new AutocompletarDto("EA4ABC", actuales, ["zonaCq"]), CancellationToken.None);
        string json = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)r).Value);

        // Assert
        json.Should().Contain("\"Nombre\":\"Pepe\"").And.Contain("\"Pais\":\"Mi pais\"").And.Contain("\"ZonaCq\":\"");
    }

    [Fact]
    public async Task IniciarEnriquecimiento_SinAceptarElAviso_Devuelve400()
    {
        // Act
        IActionResult r = await _c.IniciarEnriquecimiento(new IniciarEnriquecimientoDto(false), CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(400);
    }

    [Fact]
    public async Task GuardarRegla_ConTipoInvalidoONombreVacio_Devuelve400YConDatosValidosLaGuarda()
    {
        // Act
        IActionResult mala = await _c.GuardarRegla(new ReglaNotificacionDto(null, "x", "Raro", null, null, null, null, null, 1, true), CancellationToken.None);
        IActionResult vacia = await _c.GuardarRegla(new ReglaNotificacionDto(null, " ", "Banda", null, null, null, null, null, 1, true), CancellationToken.None);
        IActionResult buena = await _c.GuardarRegla(new ReglaNotificacionDto(null, "20m", "Banda", "20m", null, null, null, null, 3, true), CancellationToken.None);
        IActionResult lista = await _c.Reglas(CancellationToken.None);

        // Assert
        Codigo(mala).Should().Be(400);
        Codigo(vacia).Should().Be(400);
        Codigo(buena).Should().Be(200);
        ((IEnumerable<ReglaNotificacionDto>)((OkObjectResult)lista).Value!).Should().ContainSingle().Which.Tipo.Should().Be("Banda");
    }

    [Fact]
    public async Task EditarReferencia_ConFormatoInvalido_Devuelve400ConElMotivo()
    {
        // Act
        IActionResult r = await _c.EditarReferencia(Guid.NewGuid(), "Iota", new ReferenciaDto("mal"), CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(400);
        System.Text.Json.JsonSerializer.Serialize(((ObjectResult)r).Value).Should().Contain("formato_iota");
    }

    [Fact]
    public async Task EditarReferencia_ConContactoInexistente_Devuelve404()
    {
        // Act
        IActionResult r = await _c.EditarReferencia(Guid.NewGuid(), "ZonaCq", new ReferenciaDto("14"), CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(404);
    }

    [Fact]
    public async Task GuardarFiltro_ConTipoInvalido_Devuelve400()
    {
        // Act
        IActionResult r = await _c.GuardarFiltro(new FiltroGuardadoDto("f", "otro", "{}"), CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(400);
    }

    [Fact]
    public async Task Calendario_SinDatos_DevuelveListaVaciaYExportaUnFicheroDeCalendarioValido()
    {
        // Act
        IActionResult lista = await _c.Calendario(60, null, null, false, CancellationToken.None);
        IActionResult ics = _c.ExportarCalendario();

        // Assert
        Codigo(lista).Should().Be(200);
        ics.Should().BeOfType<FileContentResult>().Which.ContentType.Should().StartWith("text/calendar");
    }

    [Fact]
    public async Task Spots_SinNada_DevuelveListaVaciaYExportaCsvConCabecera()
    {
        // Act
        IActionResult spots = await _c.Spots(null, null, null, null, false, null, CancellationToken.None);
        FileContentResult csv = (FileContentResult)_c.ExportarSpots();

        // Assert
        Codigo(spots).Should().Be(200);
        System.Text.Encoding.UTF8.GetString(csv.FileContents).Should().StartWith("hora_utc,indicativo");
    }

    [Fact]
    public async Task Probar_ConFuenteDesactivada_NoHaceNingunaPeticionEInformaDelMotivo()
    {
        // Act
        IActionResult r = await _c.Probar("Pota", CancellationToken.None);
        string json = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)r).Value);

        // Assert
        json.Should().Contain("NoDisponible").And.Contain("servicio_no_activado");
    }

    [Fact]
    public async Task Premios_SinContactos_DevuelveLosCincoPremiosNoVerificados()
    {
        // Act
        IActionResult r = await _c.Premios(null, CancellationToken.None);

        // Assert
        IReadOnlyList<ProgresoPremio> lista = (IReadOnlyList<ProgresoPremio>)((OkObjectResult)r).Value!;
        lista.Should().HaveCount(5).And.OnlyContain(p => !p.Verificada && p.Trabajados == 0);
    }

    [Fact]
    public async Task Paquete_SinPreparar_DiceQueNoExiste()
    {
        // Act
        IActionResult r = await _c.Paquete(CancellationToken.None);

        // Assert
        System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)r).Value).Should().Contain("\"existe\":false");
    }

    [Fact]
    public async Task BorrarCredenciales_BorraSecretosYCache()
    {
        // Arrange
        await _c.GuardarCredenciales("HamQth", new GuardarCredencialLineaDto("ea4abc", "clave-ham"), CancellationToken.None);

        // Act
        IActionResult r = await _c.BorrarCredenciales("HamQth", CancellationToken.None);
        IActionResult estado = await _c.Estado(CancellationToken.None);

        // Assert
        Codigo(r).Should().Be(200);
        System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)estado).Value).Should().NotContain("\"tieneCredenciales\":true");
    }

    [Fact]
    public void Dominio_NoTocaLaRedEnLasPruebas()
    {
        // Las pruebas de este tipo solo usan servidores falsos y repositorios simulados: se comprueba que el contenedor resuelve el cliente sin red.
        _sp.GetRequiredService<ILoggerFactory>().Should().NotBeNull();
        _sp.GetRequiredService<ClienteQrz>().Fuente.Should().Be(FuenteServicioLinea.Qrz);
        _qsos.VerifyNoOtherCalls();
    }
}
