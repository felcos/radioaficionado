using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using RadioAficionado.Dominio.Activaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios.Demo;
using RadioAficionado.Web.Servicios.Paridad;
using RadioAficionado.Web.Tests.Demo;
using RadioAficionado.Web.Tests.Idiomas;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Tests.Paridad;

/// <summary>Localizador de prueba: devuelve la clave como texto.</summary>
internal sealed class LocalizadorClave<T> : IStringLocalizer<T>
{
    public LocalizedString this[string name] => new(name, name);

    public LocalizedString this[string name, params object[] arguments] => new(name, name);

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => Array.Empty<LocalizedString>();
}

/// <summary>Pruebas de las paginas de paridad Web / app: calculos, servicios con la regla demo/propios y controladores.</summary>
public sealed class ParidadWebTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 26, 18, 30, 7, TimeSpan.Zero);

    private readonly ProveedorDatosDemoWeb _demo = new(new RelojFijo(Ahora));
    private readonly Mock<IServicioDatosWeb> _servicioDatos = new();

    private static ClaimsPrincipal Anonimo() => new(new ClaimsIdentity());

    private static ClaimsPrincipal ConSesion() => new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "ea4abc") }, "Prueba"));

    private static Mock<UserManager<UsuarioRadio>> CrearGestor()
    {
        return new Mock<UserManager<UsuarioRadio>>(
            new Mock<IUserStore<UsuarioRadio>>().Object,
            new Mock<IOptions<IdentityOptions>>().Object,
            new Mock<IPasswordHasher<UsuarioRadio>>().Object,
            Array.Empty<IUserValidator<UsuarioRadio>>(),
            Array.Empty<IPasswordValidator<UsuarioRadio>>(),
            new Mock<ILookupNormalizer>().Object,
            new Mock<IdentityErrorDescriber>().Object,
            new Mock<IServiceProvider>().Object,
            new Mock<ILogger<UserManager<UsuarioRadio>>>().Object);
    }

    private static ControllerContext Contexto(ClaimsPrincipal usuario)
    {
        return new ControllerContext { HttpContext = new DefaultHttpContext { User = usuario } };
    }

    private static Qso CrearQso(string contacto, DateTimeOffset cuando, long hz = 14_074_000)
    {
        return Qso.Crear(new Indicativo("EA4ABC"), new Indicativo(contacto), cuando, Frecuencia.DesdeHz(hz), ModoOperacion.FT8, "59");
    }

    // ---------------------------------------------------------------- DXCC y premios

    [Fact]
    public void ConstructorResumenDxcc_LibroDemo_CalculaEntidadesPremiosYFaltantes()
    {
        // Arrange
        IReadOnlyList<Qso> qsos = _demo.ObtenerQsos();

        // Act
        ResumenDxccWeb resumen = ConstructorResumenDxccWeb.Construir(qsos);

        // Assert
        resumen.TotalContactos.Should().Be(qsos.Count);
        resumen.Trabajadas.Should().NotBeEmpty();
        resumen.Diplomas.Should().HaveCount(4);
        (resumen.Trabajadas.Count + resumen.Faltantes.Count).Should().Be(resumen.TotalActivas);
    }

    [Fact]
    public void ConstructorResumenDxcc_SinContactos_DevuelveTodoVacioYTodasFaltan()
    {
        // Act
        ResumenDxccWeb resumen = ConstructorResumenDxccWeb.Construir(Array.Empty<Qso>());

        // Assert
        resumen.Trabajadas.Should().BeEmpty();
        resumen.Faltantes.Count.Should().Be(resumen.TotalActivas);
        resumen.PorcentajeDxcc.Should().Be(0);
    }

    [Fact]
    public void ConstructorResumenDxcc_DosContactosMismaEntidad_ContabilizaUnaEntidadConDosQsos()
    {
        // Arrange
        List<Qso> qsos = new() { CrearQso("DL1ABC", Ahora.AddHours(-3)), CrearQso("DL2XYZ", Ahora.AddHours(-2), 7_074_000) };

        // Act
        ResumenDxccWeb resumen = ConstructorResumenDxccWeb.Construir(qsos);

        // Assert
        resumen.Trabajadas.Should().ContainSingle().Which.Qsos.Should().Be(2);
    }

    // ---------------------------------------------------------------- Contest

    [Fact]
    public void AnalizadorRitmo_TresContactosEnUnaHora_LaMejorVentanaEsTres()
    {
        // Arrange
        DateTimeOffset inicio = Ahora.AddDays(-1);
        List<Qso> qsos = new()
        {
            CrearQso("DL1ABC", inicio),
            CrearQso("F5ABC", inicio.AddMinutes(10)),
            CrearQso("G3ABC", inicio.AddMinutes(20)),
            CrearQso("JA1ABC", inicio.AddHours(5))
        };

        // Act
        RitmoContestWeb ritmo = AnalizadorRitmoContestWeb.Analizar(qsos, Ahora);

        // Assert
        ritmo.MejorVentanaQsos.Should().Be(3);
        ritmo.Sesiones.Should().HaveCount(2);
        ritmo.TotalQsos.Should().Be(4);
        ritmo.UltimosDias.Should().HaveCount(30);
    }

    [Fact]
    public void AnalizadorRitmo_SinContactos_DevuelveCeros()
    {
        // Act
        RitmoContestWeb ritmo = AnalizadorRitmoContestWeb.Analizar(Array.Empty<Qso>(), Ahora);

        // Assert
        ritmo.TotalQsos.Should().Be(0);
        ritmo.HoraMasActiva.Should().BeNull();
        ritmo.RitmoMedioPorHora.Should().Be(0);
    }

    [Theory]
    [InlineData(2026, 10, -1, 24)]
    [InlineData(2026, 11, -1, 28)]
    [InlineData(2026, 3, 1, 7)]
    [InlineData(2026, 6, 4, 27)]
    public void SabadoDeFinDeSemanaCompleto_Regla_DevuelveElSabadoEsperado(int anio, int mes, int ordinal, int diaEsperado)
    {
        // Act
        DateOnly sabado = CalendarioConcursosWeb.SabadoDeFinDeSemanaCompleto(anio, mes, ordinal);

        // Assert
        sabado.Day.Should().Be(diaEsperado);
        sabado.DayOfWeek.Should().Be(DayOfWeek.Saturday);
    }

    [Fact]
    public void CalendarioConcursos_Proximas_EstanOrdenadasYNoHanTerminado()
    {
        // Act
        IReadOnlyList<EdicionConcursoWeb> ediciones = CalendarioConcursosWeb.Proximas(Ahora);

        // Assert
        ediciones.Should().NotBeEmpty();
        ediciones.Should().BeInAscendingOrder(e => e.InicioUtc);
        ediciones.Should().OnlyContain(e => e.FinUtc >= Ahora);
        ediciones.First().Nombre.Should().Be("CQ WW CW");
    }

    [Fact]
    public void CalendarioConcursos_ConElConcursoEnMarcha_LoMarcaEnCurso()
    {
        // Arrange
        DateTimeOffset durante = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        // Act
        IReadOnlyList<EdicionConcursoWeb> ediciones = CalendarioConcursosWeb.Proximas(durante);

        // Assert
        ediciones.Single(e => e.Nombre == "CQ WW CW").EnCurso.Should().BeTrue();
    }

    // ---------------------------------------------------------------- Activaciones

    private ServicioActivacionesWeb CrearServicioActivaciones(Mock<IRepositorioActivaciones> repositorio)
    {
        return new ServicioActivacionesWeb(_servicioDatos.Object, repositorio.Object, NullLogger<ServicioActivacionesWeb>.Instance, new RelojFijo(Ahora));
    }

    [Fact]
    public async Task Activaciones_Anonimo_DevuelveDemoSinConsultarElRepositorio()
    {
        // Arrange
        Mock<IRepositorioActivaciones> repositorio = new(MockBehavior.Strict);
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Demo, _demo.ObtenerQsos(), _demo.IndicativoDemo));

        // Act
        ResultadoActivacionesWeb resultado = await CrearServicioActivaciones(repositorio).ObtenerAsync(Anonimo(), false, CancellationToken.None);

        // Assert
        resultado.EsDemo.Should().BeTrue();
        resultado.Activaciones.Should().HaveCount(10);
        resultado.Activaciones.Should().BeInDescendingOrder(a => a.InicioUtc);
    }

    [Fact]
    public async Task Activaciones_ConSesion_SoloDevuelveLasDelIndicativoPropio()
    {
        // Arrange
        Activacion propia = Activacion.Crear(TipoActivacion.Pota, "EA-0123", new Indicativo("EA4ABC"));
        Activacion ajena = Activacion.Crear(TipoActivacion.Pota, "EA-0456", new Indicativo("EA1XYZ"));
        Mock<IRepositorioActivaciones> repositorio = new();
        repositorio.Setup(r => r.ObtenerTodasAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Activacion> { propia, ajena });
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Propios, Array.Empty<Qso>(), "EA4ABC"));

        // Act
        ResultadoActivacionesWeb resultado = await CrearServicioActivaciones(repositorio).ObtenerAsync(ConSesion(), false, CancellationToken.None);

        // Assert
        resultado.EsDemo.Should().BeFalse();
        resultado.Activaciones.Should().ContainSingle().Which.Referencia.Should().Be("EA-0123");
    }

    [Fact]
    public async Task Activaciones_ConSesionSinIndicativo_NoSustituyePorDemo()
    {
        // Arrange
        Mock<IRepositorioActivaciones> repositorio = new(MockBehavior.Strict);
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.SinIndicativo, Array.Empty<Qso>(), null));

        // Act
        ResultadoActivacionesWeb resultado = await CrearServicioActivaciones(repositorio).ObtenerAsync(ConSesion(), false, CancellationToken.None);

        // Assert
        resultado.Origen.Should().Be(OrigenDatosWeb.SinIndicativo);
        resultado.Activaciones.Should().BeEmpty();
    }

    [Fact]
    public async Task Activaciones_FallaElRepositorio_DevuelveEstadoDeError()
    {
        // Arrange
        Mock<IRepositorioActivaciones> repositorio = new();
        repositorio.Setup(r => r.ObtenerTodasAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("bd"));
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Propios, Array.Empty<Qso>(), "EA4ABC"));

        // Act
        ResultadoActivacionesWeb resultado = await CrearServicioActivaciones(repositorio).ObtenerAsync(ConSesion(), false, CancellationToken.None);

        // Assert
        resultado.Error.Should().BeTrue();
    }

    [Theory]
    [InlineData(TipoActivacion.Pota, 9, false)]
    [InlineData(TipoActivacion.Pota, 10, true)]
    [InlineData(TipoActivacion.Sota, 4, true)]
    [InlineData(TipoActivacion.Sota, 3, false)]
    [InlineData(TipoActivacion.Wwff, 0, true)]
    public void ActivacionWeb_Valida_SegunElMinimoDelPrograma(TipoActivacion tipo, int qsos, bool esperado)
    {
        // Arrange
        ActivacionWeb activacion = new(tipo, "X", Ahora, null, EstadoActivacion.Completada, null, qsos);

        // Act
        bool valida = activacion.Valida;

        // Assert
        valida.Should().Be(esperado);
    }

    // ---------------------------------------------------------------- Roster

    [Fact]
    public async Task Roster_Anonimo_ConstruyeEntradasConNecesidades()
    {
        // Arrange
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Demo, _demo.ObtenerQsos(), _demo.IndicativoDemo));
        ServicioRosterWeb servicio = new(_servicioDatos.Object, _demo, new RelojFijo(Ahora));

        // Act
        ResultadoRosterWeb resultado = await servicio.ObtenerAsync(Anonimo(), false, null, CancellationToken.None);

        // Assert
        resultado.EsDemo.Should().BeTrue();
        resultado.Entradas.Should().NotBeEmpty();
        resultado.Entradas.Select(e => e.Indicativo).Should().OnlyHaveUniqueItems();
        resultado.Entradas.Should().BeInAscendingOrder(e => e.Necesidad);
    }

    [Fact]
    public async Task Roster_ConSesion_NoMuestraDatosDeDemostracion()
    {
        // Arrange
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Propios, Array.Empty<Qso>(), "EA4ABC"));
        ServicioRosterWeb servicio = new(_servicioDatos.Object, _demo, new RelojFijo(Ahora));

        // Act
        ResultadoRosterWeb resultado = await servicio.ObtenerAsync(ConSesion(), false, null, CancellationToken.None);

        // Assert
        resultado.EsDemo.Should().BeFalse();
        resultado.Entradas.Should().BeEmpty();
    }

    [Fact]
    public void Roster_SinContactos_TodasLasEstacionesIdentificadasSonEntidadNueva()
    {
        // Arrange
        InstantaneaOperacionDemoWeb instantanea = _demo.ObtenerInstantanea(null, Ahora, 8);

        // Act
        IReadOnlyList<EntradaRosterWeb> entradas = ServicioRosterWeb.Construir(instantanea, Array.Empty<Qso>());

        // Assert
        entradas.Where(e => e.Necesidad != NecesidadRosterWeb.Desconocida).Should().OnlyContain(e => e.Necesidad == NecesidadRosterWeb.NuevaEntidad);
    }

    // ---------------------------------------------------------------- Satelites

    private static PasoSatelite CrearPaso(DateTime aos)
    {
        SateliteAmateur satelite = new(25544, "ISS (ZARYA)", "RS0ISS", Array.Empty<TransponderSatelite>(), true);
        return new PasoSatelite(satelite, aos, aos.AddMinutes(10), 62.0, 200.0, 20.0);
    }

    [Fact]
    public async Task Satelites_Anonimo_UsaLaUbicacionDeDemostracionYOrdenaLosPases()
    {
        // Arrange
        DateTime ahora = Ahora.UtcDateTime;
        Mock<IServicioSatelites> satelites = new();
        satelites.Setup(s => s.PredecirPasosAsync(It.IsAny<int>(), It.IsAny<Coordenadas>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PasoSatelite> { CrearPaso(ahora.AddHours(5)), CrearPaso(ahora.AddHours(1)) });
        ServicioSatelitesWeb servicio = new(satelites.Object, CrearGestor().Object, NullLogger<ServicioSatelitesWeb>.Instance, new RelojFijo(Ahora));

        // Act
        ResultadoSatelitesWeb resultado = await servicio.ObtenerPasesAsync(Anonimo(), false, CancellationToken.None);

        // Assert
        resultado.EsDemo.Should().BeTrue();
        resultado.Estado.Should().Be(EstadoSatelitesWeb.Correcto);
        resultado.Localizador.Should().Be(ServicioSatelitesWeb.LocalizadorDemo);
        resultado.Pases.Should().BeInAscendingOrder(p => p.AosUtc);
        resultado.Pases.Count.Should().BeLessThanOrEqualTo(ServicioSatelitesWeb.MaximoPases);
    }

    [Fact]
    public async Task Satelites_TodosLosCalculosFallan_DevuelveError()
    {
        // Arrange
        Mock<IServicioSatelites> satelites = new();
        satelites.Setup(s => s.PredecirPasosAsync(It.IsAny<int>(), It.IsAny<Coordenadas>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("sin TLE"));
        ServicioSatelitesWeb servicio = new(satelites.Object, CrearGestor().Object, NullLogger<ServicioSatelitesWeb>.Instance, new RelojFijo(Ahora));

        // Act
        ResultadoSatelitesWeb resultado = await servicio.ObtenerPasesAsync(Anonimo(), false, CancellationToken.None);

        // Assert
        resultado.Estado.Should().Be(EstadoSatelitesWeb.Error);
    }

    [Fact]
    public async Task Satelites_ConSesionSinLocalizador_PideCompletarElPerfilYNoUsaLaDemo()
    {
        // Arrange
        Mock<UserManager<UsuarioRadio>> gestor = CrearGestor();
        gestor.Setup(g => g.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(new UsuarioRadio { Indicativo = "EA4ABC", Localizador = null });
        Mock<IServicioSatelites> satelites = new(MockBehavior.Strict);
        ServicioSatelitesWeb servicio = new(satelites.Object, gestor.Object, NullLogger<ServicioSatelitesWeb>.Instance, new RelojFijo(Ahora));

        // Act
        ResultadoSatelitesWeb resultado = await servicio.ObtenerPasesAsync(ConSesion(), false, CancellationToken.None);

        // Assert
        resultado.Estado.Should().Be(EstadoSatelitesWeb.SinLocalizador);
        resultado.EsDemo.Should().BeFalse();
    }

    [Fact]
    public async Task Satelites_ConSesionYLocalizador_UsaElLocalizadorDelPerfil()
    {
        // Arrange
        Mock<UserManager<UsuarioRadio>> gestor = CrearGestor();
        gestor.Setup(g => g.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(new UsuarioRadio { Indicativo = "EA4ABC", Localizador = "IM98" });
        Mock<IServicioSatelites> satelites = new();
        satelites.Setup(s => s.PredecirPasosAsync(It.IsAny<int>(), It.IsAny<Coordenadas>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PasoSatelite>());
        ServicioSatelitesWeb servicio = new(satelites.Object, gestor.Object, NullLogger<ServicioSatelitesWeb>.Instance, new RelojFijo(Ahora));

        // Act
        ResultadoSatelitesWeb resultado = await servicio.ObtenerPasesAsync(ConSesion(), false, CancellationToken.None);

        // Assert
        resultado.Localizador.Should().Be("IM98");
        resultado.Estado.Should().Be(EstadoSatelitesWeb.SinPases);
    }

    // ---------------------------------------------------------------- Controladores

    [Fact]
    public async Task DxccController_Anonimo_MarcaDemoYGeneraGraficosValidos()
    {
        // Arrange
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Demo, _demo.ObtenerQsos(), _demo.IndicativoDemo));
        DxccController controlador = new(_servicioDatos.Object, new LocalizadorClave<RecursoParidadWeb>()) { ControllerContext = Contexto(Anonimo()) };

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        DxccViewModel modelo = vista.Model.Should().BeOfType<DxccViewModel>().Subject;
        modelo.EsDemo.Should().BeTrue();
        vista.ViewData["EsDemo"].Should().Be(true);
        using JsonDocument grafico = JsonDocument.Parse(modelo.GraficoBandas);
        grafico.RootElement.GetProperty("tipo").GetString().Should().Be("bar");
    }

    [Fact]
    public async Task DxccController_ConSesionSinIndicativo_MarcaElAvisoYNoLaDemo()
    {
        // Arrange
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.SinIndicativo, Array.Empty<Qso>(), null));
        DxccController controlador = new(_servicioDatos.Object, new LocalizadorClave<RecursoParidadWeb>()) { ControllerContext = Contexto(ConSesion()) };

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        DxccViewModel modelo = resultado.Should().BeOfType<ViewResult>().Subject.Model.Should().BeOfType<DxccViewModel>().Subject;
        modelo.SinIndicativo.Should().BeTrue();
        modelo.EsDemo.Should().BeFalse();
        modelo.Resumen.TotalContactos.Should().Be(0);
    }

    [Fact]
    public async Task ContestController_ConDemoExplicita_MarcaDemoExplicita()
    {
        // Arrange
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Demo, _demo.ObtenerQsos(), _demo.IndicativoDemo));
        ContestController controlador = new(_servicioDatos.Object, new LocalizadorClave<RecursoParidadWeb>(), new RelojFijo(Ahora)) { ControllerContext = Contexto(ConSesion()) };

        // Act
        IActionResult resultado = await controlador.Index(demo: true, ct: CancellationToken.None);

        // Assert
        ContestViewModel modelo = resultado.Should().BeOfType<ViewResult>().Subject.Model.Should().BeOfType<ContestViewModel>().Subject;
        modelo.DemoExplicita.Should().BeTrue();
        modelo.Ritmo.TotalQsos.Should().Be(ProveedorDatosDemoWeb.TotalQsosDemo);
        modelo.Calendario.Should().NotBeEmpty();
    }

    [Fact]
    public async Task SatelitesController_ServicioTardaDemasiado_MuestraEstadoDeError()
    {
        // Arrange
        Mock<IServicioSatelitesWeb> servicio = new();
        servicio.Setup(s => s.ObtenerPasesAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());
        SatelitesController controlador = new(servicio.Object, new LocalizadorClave<RecursoParidadWeb>()) { ControllerContext = Contexto(Anonimo()) };

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        SatelitesPasesViewModel modelo = resultado.Should().BeOfType<ViewResult>().Subject.Model.Should().BeOfType<SatelitesPasesViewModel>().Subject;
        modelo.Resultado!.Estado.Should().Be(EstadoSatelitesWeb.Error);
    }

    [Fact]
    public async Task ActivacionesController_ConSesionSinActivaciones_NoMarcaDemo()
    {
        // Arrange
        Mock<IServicioActivacionesWeb> servicio = new();
        servicio.Setup(s => s.ObtenerAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoActivacionesWeb(OrigenDatosWeb.Propios, Array.Empty<ActivacionWeb>(), "EA4ABC", false));
        ActivacionesController controlador = new(servicio.Object, new LocalizadorClave<RecursoParidadWeb>()) { ControllerContext = Contexto(ConSesion()) };

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        ViewResult vista = resultado.Should().BeOfType<ViewResult>().Subject;
        vista.ViewData["EsDemo"].Should().Be(false);
        vista.Model.Should().BeOfType<ActivacionesViewModel>().Which.Activaciones.Should().BeEmpty();
    }

    [Fact]
    public async Task RosterController_Anonimo_DevuelveEntradasYGraficoDeNecesidades()
    {
        // Arrange
        _servicioDatos.Setup(s => s.ObtenerQsosAsync(It.IsAny<ClaimsPrincipal>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoDatosWeb(OrigenDatosWeb.Demo, _demo.ObtenerQsos(), _demo.IndicativoDemo));
        ServicioRosterWeb servicio = new(_servicioDatos.Object, _demo, new RelojFijo(Ahora));
        RosterController controlador = new(servicio, _demo, new LocalizadorClave<RecursoParidadWeb>()) { ControllerContext = Contexto(Anonimo()) };

        // Act
        IActionResult resultado = await controlador.Index(ct: CancellationToken.None);

        // Assert
        RosterViewModel modelo = resultado.Should().BeOfType<ViewResult>().Subject.Model.Should().BeOfType<RosterViewModel>().Subject;
        modelo.Entradas.Should().NotBeEmpty();
        modelo.Escenarios.Should().NotBeEmpty();
        using JsonDocument grafico = JsonDocument.Parse(modelo.GraficoNecesidades);
        grafico.RootElement.GetProperty("series")[0].GetProperty("datos").GetArrayLength().Should().Be(4);
    }

    // ---------------------------------------------------------------- Textos (es / en)

    [Fact]
    public void Textos_TodasLasClavesUsadasExistenEnEspanolEIngles()
    {
        // Arrange
        string[] ficheros = new[]
        {
            RutasRepositorio.De("src", "RadioAficionado.Web", "Controllers"),
            RutasRepositorio.De("src", "RadioAficionado.Web", "Views", "Dxcc"),
            RutasRepositorio.De("src", "RadioAficionado.Web", "Views", "Contest"),
            RutasRepositorio.De("src", "RadioAficionado.Web", "Views", "Activaciones"),
            RutasRepositorio.De("src", "RadioAficionado.Web", "Views", "Satelites"),
            RutasRepositorio.De("src", "RadioAficionado.Web", "Views", "Roster"),
            RutasRepositorio.De("src", "RadioAficionado.Web", "Views", "Shared")
        };
        HashSet<string> usadas = new(StringComparer.Ordinal);
        Regex patron = new(@"(?:LP|lParidadNav|_textos)\[\s*""(Par_[A-Za-z0-9_]+)""", RegexOptions.Compiled);
        foreach (string carpeta in ficheros)
        {
            foreach (string ruta in Directory.EnumerateFiles(carpeta, "*.*", SearchOption.TopDirectoryOnly).Where(f => f.EndsWith(".cs") || f.EndsWith(".cshtml")))
            {
                foreach (System.Text.RegularExpressions.Match m in patron.Matches(File.ReadAllText(ruta)))
                {
                    if (!m.Groups[1].Value.EndsWith('_'))
                    {
                        usadas.Add(m.Groups[1].Value);
                    }
                }
            }
        }

        // claves compuestas: prefijo + valor del enum
        string[] dinamicas =
        {
            "Par_Premio_Wac", "Par_Premio_Waz", "Par_Premio_Was", "Par_Premio_Vucc",
            "Par_Act_Estado_Planificada", "Par_Act_Estado_EnCurso", "Par_Act_Estado_Completada", "Par_Act_Estado_Cancelada",
            "Par_Roster_Origen_Senal", "Par_Roster_Origen_Spot",
            "Par_Roster_NuevaEntidad", "Par_Roster_NuevaBanda", "Par_Roster_Trabajada", "Par_Roster_Desconocida"
        };
        usadas.UnionWith(dinamicas);

        // Act
        Dictionary<string, string> es = Leer("es");
        Dictionary<string, string> en = Leer("en");

        // Assert
        usadas.Should().NotBeEmpty();
        usadas.Where(k => !es.ContainsKey(k)).Should().BeEmpty("faltan claves en espanol");
        usadas.Where(k => !en.ContainsKey(k)).Should().BeEmpty("faltan claves en ingles");
        es.Keys.Should().BeEquivalentTo(en.Keys);
    }

    private static Dictionary<string, string> Leer(string idioma)
    {
        string ruta = RutasRepositorio.De("src", "RadioAficionado.Web", "Resources", $"RecursoParidadWeb.{idioma}.resx");
        return XDocument.Load(ruta).Root!.Elements("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")?.Value ?? string.Empty, StringComparer.Ordinal);
    }
}
