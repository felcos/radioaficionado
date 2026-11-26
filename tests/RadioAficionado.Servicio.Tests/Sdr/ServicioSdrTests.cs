using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;
using RadioAficionado.Nativo.Sdr;
using RadioAficionado.Servicio.Controllers;
using RadioAficionado.Servicio.Hubs;
using RadioAficionado.Servicio.Resources;
using RadioAficionado.Servicio.Sdr;

namespace RadioAficionado.Servicio.Tests.Sdr;

/// <summary>El dueno del SDR en el Servicio: fuente, receptores, grabacion, invitaciones, API y recursos de la pantalla.</summary>
public sealed class ServicioSdrTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-svc-sdr-" + Guid.NewGuid().ToString("N"));
    private readonly MotorReceptores _motor = new(new OpcionesMotorReceptores(ProcesarEnHilo: false));
    private readonly ServicioSdr _servicio;

    public ServicioSdrTests()
    {
        Directory.CreateDirectory(_carpeta);
        Mock<IClienteHubSdr> clienteHub = new();
        Mock<IHubClients<IClienteHubSdr>> clientes = new();
        clientes.SetupGet(c => c.All).Returns(clienteHub.Object);
        Mock<IHubContext<HubSdr, IClienteHubSdr>> hub = new();
        hub.SetupGet(h => h.Clients).Returns(clientes.Object);
        ProveedorInvitacionesSdrMinimo proveedor = new(Path.Combine(_carpeta, "inv.json"), Path.Combine(_carpeta, "inv.clave"));
        PoliticaComparticionSdr politica = new(RegionItu.Region1);
        ServicioComparticionSdr comparticion = new(proveedor, _motor, politica);
        _servicio = new ServicioSdr(
            _motor,
            Mock.Of<IReceptorSdr>(),
            proveedor,
            comparticion,
            politica,
            new AlmacenMemoriasSdr(Path.Combine(_carpeta, "mem.json")),
            new RepositorioPerfilesSdr(Path.Combine(_carpeta, "perf.json")),
            hub.Object,
            NullLogger<ServicioSdr>.Instance,
            Path.Combine(_carpeta, "grabaciones"));
    }

    public void Dispose()
    {
        _servicio.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _motor.DisposeAsync().AsTask().GetAwaiter().GetResult();
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    private static SolicitudFuenteSdr Demo() => new(TipoFuenteSdr.Sintetica, TasaHz: 240_000, FrecuenciaHz: 7_100_000);

    [Fact]
    public async Task Conectar_ConElModoDemo_DaUnaFuenteActivaYSePuedeDesconectar()
    {
        // Act
        EstadoSdrDto conectado = await _servicio.ConectarAsync(Demo());
        EstadoSdrDto antes = _servicio.Estado();
        await _servicio.DesconectarAsync();
        EstadoSdrDto despues = _servicio.Estado();

        // Assert
        conectado.Conectado.Should().BeTrue();
        antes.Tipo.Should().Be("Sintetica");
        antes.Estado.Should().Be("Activa");
        antes.TasaHz.Should().Be(240_000);
        despues.Conectado.Should().BeFalse();
        despues.Estado.Should().Be("Desconectada");
        despues.EstacionDisponible.Should().BeFalse();
    }

    [Fact]
    public async Task Canales_SeCreanActualizanYEliminan_YLaFuenteFueraDelAnchoSeRechazaConMotivo()
    {
        // Arrange
        await _servicio.ConectarAsync(Demo());

        // Act
        CanalSdrDto canal = await _servicio.CrearCanalAsync(new ConfiguracionCanalReceptor(0, "am", 7_100_000 + 10_000, ModoDemodulacion.Am));
        _servicio.ActualizarCanal(canal.Id, canal.Configuracion with { Modo = ModoDemodulacion.Usb, AnchoFiltroHz = 2400 });
        EstadoSdrDto estado = _servicio.Estado();
        Func<Task> fuera = () => _servicio.CrearCanalAsync(new ConfiguracionCanalReceptor(0, "lejos", 9_000_000, ModoDemodulacion.Am));
        bool quitado = await _servicio.EliminarCanalAsync(canal.Id);

        // Assert
        estado.Canales.Should().ContainSingle().Which.Configuracion.Modo.Should().Be(ModoDemodulacion.Usb);
        (await fuera.Should().ThrowAsync<SdrException>()).Which.Codigo.Should().Be(400);
        quitado.Should().BeTrue();
        _servicio.Estado().Canales.Should().BeEmpty();
        Action noExiste = () => _servicio.ActualizarCanal(99, canal.Configuracion);
        noExiste.Should().Throw<SdrException>().Which.Codigo.Should().Be(404);
    }

    [Fact]
    public async Task CambiarFrecuenciaCentral_ValidaRangoYFuente()
    {
        // Act
        Func<Task> sinFuente = () => _servicio.CambiarFrecuenciaCentralAsync(7_000_000);
        SdrException errorSinFuente = (await sinFuente.Should().ThrowAsync<SdrException>()).Which;
        await _servicio.ConectarAsync(Demo());
        Func<Task> fueraDeRango = () => _servicio.CambiarFrecuenciaCentralAsync(5);
        SdrException errorRango = (await fueraDeRango.Should().ThrowAsync<SdrException>()).Which;
        await _servicio.CambiarFrecuenciaCentralAsync(7_050_000);

        // Assert
        errorSinFuente.Codigo.Should().Be(503);
        errorRango.Codigo.Should().Be(400);
        _servicio.Estado().FrecuenciaCentralHz.Should().Be(7_050_000);
    }

    [Theory]
    [InlineData("cmd.exe", "-f {frecuencia}")]
    [InlineData("rtl_sdr", "-f {frecuencia} ; calc")]
    public async Task Conectar_ConProgramaExternoNoPermitidoOArgumentosPeligrosos_Da400(string ejecutable, string argumentos)
    {
        // Arrange: un archivo que existe pero no esta en la lista, o argumentos con encadenado de comandos.
        string ruta = Path.Combine(_carpeta, ejecutable.EndsWith(".exe", StringComparison.Ordinal) ? ejecutable : ejecutable + ".exe");
        await File.WriteAllTextAsync(ruta, "x");

        // Act
        Func<Task> accion = () => _servicio.ConectarAsync(new SolicitudFuenteSdr(TipoFuenteSdr.ProcesoExterno, Ejecutable: ruta, Argumentos: argumentos));

        // Assert
        (await accion.Should().ThrowAsync<SdrException>()).Which.Codigo.Should().Be(400);
    }

    [Theory]
    [InlineData("", 1234)]
    [InlineData("host con espacios", 1234)]
    [InlineData("127.0.0.1", 70000)]
    public async Task Conectar_ConHostOPuertoInvalidos_Da400(string host, int puerto)
    {
        // Act
        Func<Task> accion = () => _servicio.ConectarAsync(new SolicitudFuenteSdr(TipoFuenteSdr.RtlTcp, Host: host, Puerto: puerto));

        // Assert
        (await accion.Should().ThrowAsync<SdrException>()).Which.Codigo.Should().Be(400);
    }

    [Fact]
    public async Task Conectar_ConUnArchivoQueNoExiste_Da404()
    {
        // Act
        Func<Task> accion = () => _servicio.ConectarAsync(new SolicitudFuenteSdr(TipoFuenteSdr.Archivo, Ruta: Path.Combine(_carpeta, "no-existe.sigmf-meta")));

        // Assert
        (await accion.Should().ThrowAsync<SdrException>()).Which.Codigo.Should().Be(404);
    }

    [Fact]
    public async Task Grabacion_SeIniciaYSeCierraConArchivosYElEstadoLoRefleja()
    {
        // Arrange
        await _servicio.ConectarAsync(Demo());

        // Act
        string ruta = _servicio.IniciarGrabacion(FormatoArchivoIq.SigMf, "prueba");
        bool grabando = _servicio.Estado().Grabando;
        Action otraVez = () => _servicio.IniciarGrabacion(FormatoArchivoIq.SigMf);
        SdrException errorOtraVez = otraVez.Should().Throw<SdrException>().Which;
        ResultadoGrabacionIq? resultado = _servicio.DetenerGrabacion();

        // Assert
        grabando.Should().BeTrue();
        errorOtraVez.Codigo.Should().Be(409);
        File.Exists(ruta).Should().BeTrue();
        resultado.Should().NotBeNull();
        File.Exists(Path.ChangeExtension(ruta, ".sigmf-data")).Should().BeTrue();
        _servicio.Estado().Grabando.Should().BeFalse();
    }

    [Fact]
    public async Task EstimarGrabacion_DaElEspacioPorHoraDeLaFuenteActual()
    {
        // Arrange
        await _servicio.ConectarAsync(Demo());

        // Act
        EstimacionEspacioGrabacion e = _servicio.EstimarGrabacion(FormatoArchivoIq.SigMf);

        // Assert
        e.BytesPorHora.Should().Be(240_000L * 8 * 3600);
        e.BytesLibres.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Circular_SinActivarNoSePuedeGuardar_YActivoSeGuardaAunqueSeaPoco()
    {
        // Arrange
        await _servicio.ConectarAsync(Demo());
        Func<Task> sinActivar = () => _servicio.GuardarUltimosAsync(5);
        SdrException errorSinActivar = (await sinActivar.Should().ThrowAsync<SdrException>()).Which;

        // Act
        bool recortado = _servicio.ConfigurarCircular(2);
        ResultadoGrabacionIq r = await _servicio.GuardarUltimosAsync(1, "prueba");

        // Assert
        errorSinActivar.Codigo.Should().Be(409);
        recortado.Should().BeFalse();
        File.Exists(r.Ruta).Should().BeTrue();
        Action demasiado = () => _servicio.ConfigurarCircular(9999);
        demasiado.Should().Throw<SdrException>().Which.Codigo.Should().Be(400);
    }

    [Fact]
    public void CrearInvitacion_PorDefectoUsaBandasDeAficionYAmpliarExigeConfirmacion()
    {
        // Arrange
        LimitesComparticionSdr amplios = _servicio.Politica.LimitesPorDefecto() with { BandasPermitidas = new[] { new RangoFrecuenciaHz(88_000_000, 108_000_000) } };

        // Act
        InvitacionCreadaSdr normal = _servicio.CrearInvitacion("a", 30);
        Action sinConfirmar = () => _servicio.CrearInvitacion("b", 30, amplios, false);
        InvitacionCreadaSdr confirmada = _servicio.CrearInvitacion("c", 30, amplios, true);
        Action minutosMalos = () => _servicio.CrearInvitacion("d", 0);

        // Assert
        normal.Invitacion.Limites.MaximoOyentes.Should().Be(3);
        sinConfirmar.Should().Throw<SdrException>().Which.Codigo.Should().Be(409);
        confirmada.Token.Should().NotBeNullOrEmpty();
        minutosMalos.Should().Throw<SdrException>().Which.Codigo.Should().Be(400);
    }

    [Fact]
    public async Task Api_TraduceLasExcepcionesAlCodigoHttpYNoFiltraDetallesInternos()
    {
        // Arrange
        SdrApiController api = new(_servicio);

        // Act
        IActionResult sinFuente = await api.FrecuenciaCentral(new ValorSdrDto(7_000_000), CancellationToken.None);
        IActionResult estado = api.Estado();
        IActionResult conectar = await api.Conectar(Demo(), CancellationToken.None);
        IActionResult malaRuta = await api.Conectar(new SolicitudFuenteSdr(TipoFuenteSdr.Archivo, Ruta: "no existe"), CancellationToken.None);
        IActionResult revocar = api.Revocar("noexiste");
        IActionResult expulsar = api.Expulsar("noexiste");

        // Assert
        ((ObjectResult)sinFuente).StatusCode.Should().Be(503);
        estado.Should().BeOfType<OkObjectResult>();
        conectar.Should().BeOfType<OkObjectResult>();
        ((ObjectResult)malaRuta).StatusCode.Should().Be(404);
        revocar.Should().BeOfType<OkObjectResult>();
        expulsar.Should().BeOfType<NotFoundObjectResult>();
        await _servicio.DesconectarAsync();
    }

    [Fact]
    public async Task Api_InvitacionYRevocacion_DevuelveElTokenUnaSolaVezYNoLoListaDespues()
    {
        // Arrange
        SdrApiController api = new(_servicio);

        // Act
        IActionResult creada = await ((Task<IActionResult>)api.CrearInvitacion(new InvitacionSdrDto("Ana", 30, 2, null)));
        string json = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)creada).Value);
        string listado = System.Text.Json.JsonSerializer.Serialize(((OkObjectResult)api.Compartir()).Value);

        // Assert
        json.Should().Contain("token");
        listado.Should().NotContain(System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("token").GetString()!);
        listado.Should().Contain("Ana");
    }

    // ------------------------------------------------------------------ recursos de la pantalla (i18n, temas, accesibilidad)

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

    private static Dictionary<string, string> Recursos(string cultura)
        => XDocument.Load(Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoCompartido.{cultura}.resx"))
            .Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);

    private static string Leer(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz(), "src", "RadioAficionado.Servicio" }.Concat(partes).ToArray()));

    [Fact]
    public void Recursos_EspanolEIngles_TienenLasMismasClavesSdrYMarcadores()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");
        Regex marcador = new(@"\{\d+\}");

        // Act
        List<string> clavesEs = es.Keys.Where(k => k.StartsWith("Sdr_", StringComparison.Ordinal)).OrderBy(k => k).ToList();
        List<string> clavesEn = en.Keys.Where(k => k.StartsWith("Sdr_", StringComparison.Ordinal)).OrderBy(k => k).ToList();
        List<string> marcadoresDistintos = clavesEs
            .Where(k => !marcador.Matches(es[k]).Select(m => m.Value).OrderBy(v => v).SequenceEqual(marcador.Matches(en[k]).Select(m => m.Value).OrderBy(v => v)))
            .ToList();

        // Assert
        clavesEs.Should().Equal(clavesEn);
        clavesEs.Should().OnlyContain(k => es[k].Length > 0 && en[k].Length > 0);
        marcadoresDistintos.Should().BeEmpty();
        es.Should().ContainKeys("Titulo_Sdr", "Nav_Sdr");
        en.Should().ContainKeys("Titulo_Sdr", "Nav_Sdr");
        ClavesSdr.Todas.Should().BeEquivalentTo(clavesEs);
    }

    [Fact]
    public void Script_UsaSoloClavesQueExisten_YTodosLosModosYEstadosTienenTexto()
    {
        // Arrange
        string js = Leer("wwwroot", "js", "sdr.js");
        HashSet<string> usadas = Regex.Matches(js, @"['""](Sdr_[A-Za-z0-9_]+)['""]").Select(m => m.Groups[1].Value).Where(c => !c.EndsWith('_')).ToHashSet();
        Dictionary<string, string> es = Recursos("es");

        // Assert
        usadas.Where(c => !es.ContainsKey(c)).Should().BeEmpty();
        foreach (ModoDemodulacion m in Enum.GetValues<ModoDemodulacion>())
        {
            es.Should().ContainKey("Sdr_Modo_" + m);
        }

        foreach (EstadoFuenteIq e in Enum.GetValues<EstadoFuenteIq>())
        {
            es.Should().ContainKey("Sdr_Estado_" + e);
        }

        foreach (TipoFuenteSdr tipo in Enum.GetValues<TipoFuenteSdr>())
        {
            es.Should().ContainKey("Sdr_Fuente_" + tipo);
        }
    }

    [Fact]
    public void EstilosYScript_NoUsanColoresFijos_SoloTokensDeTema()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "sdr.css");
        string js = Leer("wwwroot", "js", "sdr.js");
        Regex hex = new(@"#[0-9a-fA-F]{3,8}\b");
        Regex funcion = new(@"\b(rgb|rgba|hsl|hsla)\(");

        // Assert
        hex.Matches(css).Should().BeEmpty();
        funcion.Matches(css).Should().BeEmpty();
        hex.Matches(js).Should().BeEmpty();
        css.Should().Contain("var(--tema-").And.Contain("prefers-reduced-motion");
    }

    [Fact]
    public void Vista_TieneAyudaEstadosVacioYAccesibilidadPorTeclado()
    {
        // Arrange
        string vista = Leer("Views", "Operacion", "Sdr.cshtml");
        string js = Leer("wwwroot", "js", "sdr.js");

        // Assert
        vista.Should().Contain("Sdr_Ayuda_Titulo").And.Contain("sdr-vacio").And.Contain("sdr-estado").And.Contain("role=\"status\"").And.Contain("tabindex=\"0\"").And.Contain("aria-live");
        js.Should().Contain("ArrowLeft").And.Contain("Enter").And.Contain("textContent").And.NotContain("innerHTML");
        Leer("Views", "Shared", "_LayoutApp.cshtml").Should().Contain("Nav_Sdr");
    }

    [Fact]
    public void Vista_TodosLosIdentificadoresDelScriptExistenEnLaVista()
    {
        // Arrange
        string vista = Leer("Views", "Operacion", "Sdr.cshtml") + Leer("Views", "Paneles", "_SdrTextos.cshtml");
        string js = Leer("wwwroot", "js", "sdr.js");
        HashSet<string> usados = Regex.Matches(js, @"el\('(sdr-[a-z0-9-]+)'\)").Select(m => m.Groups[1].Value).ToHashSet();

        // Act
        List<string> faltan = usados.Where(id => !vista.Contains($"id=\"{id}\"", StringComparison.Ordinal)).ToList();

        // Assert
        faltan.Should().BeEmpty();
    }
}
