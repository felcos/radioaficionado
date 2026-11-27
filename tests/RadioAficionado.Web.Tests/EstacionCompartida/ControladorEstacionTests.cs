using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.Controllers;
using RadioAficionado.Web.ViewModels;
using Xunit;

namespace RadioAficionado.Web.Tests.Estaciones;

public sealed class ControladorEstacionTests : IAsyncDisposable
{
    private readonly EscenarioEstacionWeb _e = new();
    private readonly Mock<IRepositorioQso> _qsos = new();

    public ControladorEstacionTests()
    {
        _qsos.Setup(q => q.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso>());
        _qsos.Setup(q => q.BuscarPorIndicativoAsync(It.IsAny<Indicativo>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Qso>());
    }

    public ValueTask DisposeAsync() => _e.DisposeAsync();

    private EstacionCompartidaController Crear(string usuario)
    {
        EstacionCompartidaController c = new(_e.Servicio, _e.Reservas, _e.Registro, _e.Repositorio, new UsuariosEstacionFalsos(), _qsos.Object, _e.Reloj);
        DefaultHttpContext http = new()
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, usuario)], "prueba"))
        };
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("ham.ejemplo.es");
        c.ControllerContext = new ControllerContext { HttpContext = http };
        c.TempData = new TempDataDictionary(http, Mock.Of<ITempDataProvider>());
        Mock<IUrlHelper> url = new();
        url.Setup(u => u.Action(It.IsAny<Microsoft.AspNetCore.Mvc.Routing.UrlActionContext>())).Returns<Microsoft.AspNetCore.Mvc.Routing.UrlActionContext>(ctx => "https://ham.ejemplo.es/EstacionCompartida/Unirse?codigo=" + ctx.Values?.GetType().GetProperty("codigo")?.GetValue(ctx.Values));
        c.Url = url.Object;
        return c;
    }

    // ---------------------------------------------------------------- seguridad estatica

    [Fact]
    public void ElControlador_ExigeSesionYAntiforgeryEnTodo()
    {
        typeof(EstacionCompartidaController).GetCustomAttribute<AuthorizeAttribute>().Should().NotBeNull();
        typeof(EstacionCompartidaController).GetCustomAttribute<AutoValidateAntiforgeryTokenAttribute>().Should().NotBeNull();
    }

    [Fact]
    public void LasAccionesQueCambianAlgo_SonPostYNingunaPermiteAnonimos()
    {
        string[] mutadoras = ["Habilitar", "Deshabilitar", "ModoEstricto", "Ajustes", "Corte", "CrearInvitacion", "RevocarInvitacion", "Aprobar", "Suspender", "Reanudar", "Revocar", "CambiarRol", "ConfirmarLicencia", "CrearPlantilla", "EditarPlantilla", "AceptarAvisoLegal", "Reservar", "CancelarReserva"];

        foreach (string nombre in mutadoras)
        {
            MethodInfo m = typeof(EstacionCompartidaController).GetMethod(nombre)!;
            m.GetCustomAttribute<HttpPostAttribute>().Should().NotBeNull(nombre + " debe ser POST");
            m.GetCustomAttribute<AllowAnonymousAttribute>().Should().BeNull();
        }

        typeof(EstacionCompartidaController).GetMethods().Where(x => x.GetCustomAttribute<AllowAnonymousAttribute>() is not null).Should().BeEmpty();
    }

    [Fact]
    public void LaUnicaAprobacionDeLaWeb_PasaOrigenLocalFalso()
    {
        // Revision estatica: el controlador no puede aprobar con origen local (es solo el aviso del tunel de casa).
        string codigo = File.ReadAllText(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RadioAficionado.Web", "Controllers", "EstacionCompartidaController.cs")));

        codigo.Should().NotContain("origenLocal: true");
        codigo.Should().Contain("AprobarMiembroAsync(UsuarioId, id, origenLocal: false)");
    }

    // ---------------------------------------------------------------- panel y acciones del propietario

    [Fact]
    public async Task Index_MuestraElPanelConLaIntegridadDelRegistro()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        EstacionCompartidaController c = Crear("dueno");

        IActionResult r = await c.Index(CancellationToken.None);

        PanelEstacionVm vm = (PanelEstacionVm)((ViewResult)r).Model!;
        vm.Integridad.Integra.Should().BeTrue();
        vm.Miembros.Should().ContainSingle(m => m.Miembro.UsuarioId == "ana");
        vm.Estacion.PropietarioId.Should().Be("dueno");
    }

    [Fact]
    public async Task Index_UnaPersonaNuncaVeLosMiembrosDeOtraEstacion()
    {
        await _e.HabilitadaAsync("dueno1");
        await _e.MiembroAsync("dueno1", "ana", RolEstacion.Invitado);
        EstacionCompartidaController c = Crear("dueno2");

        PanelEstacionVm vm = (PanelEstacionVm)((ViewResult)await c.Index(CancellationToken.None)).Model!;

        vm.Miembros.Should().BeEmpty();
        vm.Estacion.PropietarioId.Should().Be("dueno2");
    }

    [Fact]
    public async Task Habilitar_SinAceptarElAvisoLegal_MuestraElError()
    {
        EstacionCompartidaController c = Crear("dueno");

        IActionResult r = await c.Habilitar(false, AvisosLegales.VersionActual);

        r.Should().BeOfType<RedirectToActionResult>();
        c.TempData["Error"].Should().NotBeNull();
        (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Habilitada.Should().BeFalse();
    }

    [Fact]
    public async Task CrearInvitacion_MuestraElEnlaceYElQrUnaVez_YElCodigoNoVaEnLaRedireccion()
    {
        await _e.HabilitadaAsync();
        EstacionCompartidaController c = Crear("dueno");

        IActionResult r = await c.CrearInvitacion(RolEstacion.SoloEscucha, null, new LimitesFormulario(), "Bienvenida", 24, 1, "Ana", false);

        RedirectToActionResult redir = r.Should().BeOfType<RedirectToActionResult>().Subject;
        redir.RouteValues.Should().BeNullOrEmpty("el codigo viaja en TempData, no en la URL");
        c.TempData["CodigoNuevo"].Should().NotBeNull();
        c.TempData["QrNuevo"]!.ToString().Should().Contain("<svg").And.Contain("qr-modulo");
        c.TempData["EnlaceNuevo"]!.ToString().Should().Contain("Unirse");
    }

    [Fact]
    public async Task CrearInvitacion_ConEstacionNoHabilitada_DaErrorSinCodigo()
    {
        EstacionCompartidaController c = Crear("dueno");

        await c.CrearInvitacion(RolEstacion.SoloEscucha, null, new LimitesFormulario(), "", null, 1, "", false);

        c.TempData["CodigoNuevo"].Should().BeNull();
        c.TempData["Error"].Should().NotBeNull();
    }

    [Fact]
    public async Task Aprobar_DesdeLaWebEnModoEstricto_SeRechazaYElMiembroSigueEnPendiente()
    {
        await _e.HabilitadaAsync();
        MiembroEstacion m = await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado, aprobadoEnCasa: false);
        EstacionCompartidaController c = Crear("dueno");

        await c.Aprobar(m.Id);

        c.TempData["Error"]!.ToString().Should().Contain("PC de casa");
        (await _e.Servicio.AutorizarAsync("dueno", "ana"))!.Estado.Should().Be(EstadoMiembro.Pendiente);
    }

    [Fact]
    public async Task Aprobar_SinModoEstricto_SiPuedeLaWeb()
    {
        await _e.HabilitadaAsync();
        await _e.Servicio.EstablecerModoEstrictoAsync("dueno", false, true);
        MiembroEstacion m = await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado, aprobadoEnCasa: false);
        m.Estado = EstadoMiembro.Pendiente;
        await _e.Contexto.SaveChangesAsync();
        EstacionCompartidaController c = Crear("dueno");

        await c.Aprobar(m.Id);

        (await _e.Servicio.AutorizarAsync("dueno", "ana"))!.Estado.Should().Be(EstadoMiembro.Activo);
    }

    [Fact]
    public async Task Revocar_UnMiembroDeOtroPropietario_NoLoAfecta()
    {
        await _e.HabilitadaAsync("dueno1");
        await _e.HabilitadaAsync("dueno2");
        MiembroEstacion m = await _e.MiembroAsync("dueno1", "ana", RolEstacion.SoloEscucha);
        EstacionCompartidaController c = Crear("dueno2");

        await c.Revocar(m.Id);

        (await _e.Servicio.AutorizarAsync("dueno1", "ana"))!.Estado.Should().Be(EstadoMiembro.Activo);
    }

    [Fact]
    public async Task Corte_ElPropietarioCortaYLevanta()
    {
        await _e.HabilitadaAsync();
        EstacionCompartidaController c = Crear("dueno");

        await c.Corte(true);
        (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.CorteActivo.Should().BeTrue();
        await c.Corte(false);

        (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.CorteActivo.Should().BeFalse();
    }

    [Fact]
    public async Task PlantillaCreadaYEditada_SeAplicaALosMiembros()
    {
        await _e.HabilitadaAsync();
        EstacionCompartidaController c = Crear("dueno");
        await c.CrearPlantilla("Solo CW", ["VerEstado"], new LimitesFormulario());
        Guid plantilla = (await _e.Repositorio.ListarPlantillasAsync((await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id)).Single().Id;
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.Personalizado, plantilla));
        await _e.Servicio.AceptarInvitacionAsync("ana", inv.Valor!.Codigo, EscenarioEstacionWeb.Declaracion());
        (await _e.Servicio.AutorizarAsync("dueno", "ana"))!.Puede(PermisoEstacion.CambiarModo).Should().BeFalse();

        await c.EditarPlantilla(plantilla, ["VerEstado", "CambiarModo"], new LimitesFormulario());

        (await _e.Servicio.AutorizarAsync("dueno", "ana"))!.Puede(PermisoEstacion.CambiarModo).Should().BeTrue();
    }

    [Fact]
    public async Task Plantilla_ConPermisosInventados_LosIgnora()
    {
        await _e.HabilitadaAsync();
        EstacionCompartidaController c = Crear("dueno");

        await c.CrearPlantilla("Rara", ["NoExiste", "Transmitir"], new LimitesFormulario());

        PlantillaRol p = (await _e.Repositorio.ListarPlantillasAsync((await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id)).Single();
        p.ObtenerPermisos().Should().BeEquivalentTo([PermisoEstacion.Transmitir]);
    }

    // ---------------------------------------------------------------- unirse

    [Fact]
    public async Task Unirse_VistaPrevia_NoGastaLaInvitacionYNoSeCachea()
    {
        await _e.HabilitadaAsync();
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.Invitado, Mensaje: "Hola"));
        EstacionCompartidaController c = Crear("ana");

        IActionResult r = await c.Unirse(inv.Valor!.Codigo, CancellationToken.None);

        ((UnirseVm)((ViewResult)r).Model!).Vista.MensajeBienvenida.Should().Be("Hola");
        inv.Valor.Invitacion.UsosRealizados.Should().Be(0);
        c.Response.Headers["Cache-Control"].ToString().Should().Contain("no-store");
        c.Response.Headers["Referrer-Policy"].ToString().Should().Be("no-referrer");
    }

    [Theory]
    [InlineData("")]
    [InlineData("basura")]
    public async Task Unirse_CodigoInvalido_Da404ConLaVistaDeError(string codigo)
    {
        EstacionCompartidaController c = Crear("ana");

        IActionResult r = await c.Unirse(codigo, CancellationToken.None);

        r.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Unirse_Caducada_Da410()
    {
        await _e.HabilitadaAsync();
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.Invitado));
        _e.Reloj.Avanzar(TimeSpan.FromHours(49));
        EstacionCompartidaController c = Crear("ana");

        IActionResult r = await c.Unirse(inv.Valor!.Codigo, CancellationToken.None);

        r.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(410);
    }

    [Fact]
    public async Task Unirse_Post_AceptaYVaAMisEstaciones()
    {
        await _e.HabilitadaAsync();
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.SoloEscucha));
        EstacionCompartidaController c = Crear("ana");

        IActionResult r = await c.Unirse(inv.Valor!.Codigo, "es", "Basico", null, true, true, AvisosLegales.VersionActual);

        r.Should().BeOfType<RedirectToActionResult>().Which.ActionName.Should().Be("Mis");
        (await _e.Servicio.AutorizarAsync("dueno", "ana")).Should().NotBeNull();
    }

    [Fact]
    public async Task Unirse_Post_SinAceptarElAvisoLegal_VuelveAlFormulario()
    {
        await _e.HabilitadaAsync();
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.SoloEscucha));
        EstacionCompartidaController c = Crear("ana");

        IActionResult r = await c.Unirse(inv.Valor!.Codigo, "es", null, null, false, true, AvisosLegales.VersionActual);

        r.Should().BeOfType<RedirectToActionResult>().Which.ActionName.Should().Be("Unirse");
        c.TempData["Error"].Should().NotBeNull();
        (await _e.Servicio.AutorizarAsync("dueno", "ana")).Should().BeNull();
    }

    [Fact]
    public async Task Unirse_Post_NivelDeLicenciaInventado_SeTrataComoSinLicencia()
    {
        await _e.HabilitadaAsync();
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.SoloEscucha));
        EstacionCompartidaController c = Crear("ana");

        await c.Unirse(inv.Valor!.Codigo, "es", "SuperExtra", null, true, true, AvisosLegales.VersionActual);

        (await _e.Repositorio.ObtenerMiembroAsync((await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id, "ana"))!.NivelLicenciaDeclarado.Should().BeNull();
    }

    // ---------------------------------------------------------------- panel del invitado, registro y estadisticas

    [Fact]
    public async Task Operar_UnNoMiembro_RecibeNotFound()
    {
        await _e.HabilitadaAsync();

        (await Crear("intruso").Operar("dueno", CancellationToken.None)).Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Operar_ElPropietarioNoUsaEstePanel()
    {
        await _e.HabilitadaAsync();

        (await Crear("dueno").Operar("dueno", CancellationToken.None)).Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Operar_UnMiembro_VeSuAutorizacion()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);

        IActionResult r = await Crear("ana").Operar("dueno", CancellationToken.None);

        ((OperarVm)((ViewResult)r).Model!).Autorizacion.Puede(PermisoEstacion.Transmitir).Should().BeTrue();
    }

    [Fact]
    public async Task Mis_ListaSoloLasEstacionesDeLaPersona()
    {
        await _e.HabilitadaAsync("dueno1");
        await _e.HabilitadaAsync("dueno2");
        await _e.MiembroAsync("dueno1", "ana", RolEstacion.SoloEscucha);
        await _e.MiembroAsync("dueno2", "beto", RolEstacion.SoloEscucha);

        IReadOnlyList<FilaMisEstacionesVm> filas = (IReadOnlyList<FilaMisEstacionesVm>)((ViewResult)await Crear("ana").Mis(CancellationToken.None)).Model!;

        filas.Should().ContainSingle().Which.Autorizacion.PropietarioId.Should().Be("dueno1");
    }

    [Fact]
    public async Task Registro_UnMiembroSoloVeLoSuyo_ElPropietarioTodo()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await _e.MiembroAsync("dueno", "beto", RolEstacion.SoloEscucha);

        RegistroVm deAna = (RegistroVm)((ViewResult)await Crear("ana").Registro("dueno", "beto", CancellationToken.None)).Model!;
        RegistroVm todo = (RegistroVm)((ViewResult)await Crear("dueno").Registro(null, null, CancellationToken.None)).Model!;

        deAna.Entradas.Should().NotBeEmpty().And.OnlyContain(x => x.UsuarioId == "ana");
        deAna.EsPropietario.Should().BeFalse();
        todo.Entradas.Select(x => x.UsuarioId).Distinct().Should().Contain(["ana", "beto"]);
    }

    [Fact]
    public async Task Registro_UnNoMiembro_RecibeNotFound()
    {
        await _e.HabilitadaAsync();

        (await Crear("intruso").Registro("dueno", null, CancellationToken.None)).Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task ExportarRegistro_UnMiembroSoloExportaLoSuyo()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await _e.MiembroAsync("dueno", "beto", RolEstacion.SoloEscucha);

        FileContentResult f = (FileContentResult)await Crear("ana").ExportarRegistro("dueno", CancellationToken.None);
        string csv = System.Text.Encoding.UTF8.GetString(f.FileContents);

        csv.Should().Contain("ana").And.NotContain(";beto;");
        f.ContentType.Should().StartWith("text/csv");
    }

    [Fact]
    public async Task ExportarLibro_Adif_LlevaElOperadorDeCadaContacto()
    {
        await _e.HabilitadaAsync();
        MiembroEstacion ana = await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        DateTimeOffset t = _e.Reloj.GetUtcNow();
        await _e.Registro.AnotarAsync(id, new EventoActividad(TipoEventoEstacion.TurnoConcedido, "ana", t.AddMinutes(-10)));
        await _e.Registro.AnotarAsync(id, new EventoActividad(TipoEventoEstacion.TurnoTerminado, "ana", t.AddMinutes(10)));
        string indicativoDueno = (await new UsuariosEstacionFalsos().ObtenerAsync("dueno"))!.Indicativo;
        List<Qso> delDueno = new()
        {
            Qso.Crear(new Indicativo(indicativoDueno), new Indicativo("EA2XYZ"), t, Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "-10", 25)
        };
        _qsos.Setup(q => q.ObtenerTodosAsync(It.IsAny<CancellationToken>())).ReturnsAsync(delDueno);
        _qsos.Setup(q => q.BuscarPorIndicativoAsync(It.IsAny<Indicativo>(), It.IsAny<CancellationToken>())).ReturnsAsync(delDueno);

        FileContentResult f = (FileContentResult)await Crear("dueno").ExportarLibro("adif", CancellationToken.None);
        string adif = System.Text.Encoding.UTF8.GetString(f.FileContents);

        adif.Should().Contain("<OPERATOR:").And.Contain(ana.Indicativo).And.Contain("<STATION_CALLSIGN:");
    }

    [Fact]
    public async Task ExportarLibro_SinEstacion_Da404()
    {
        (await Crear("dueno").ExportarLibro("csv", CancellationToken.None)).Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task Estadisticas_UnPropietarioNoVeLasDeUnMiembroAjeno()
    {
        await _e.HabilitadaAsync("dueno1");
        await _e.HabilitadaAsync("dueno2");
        MiembroEstacion m = await _e.MiembroAsync("dueno1", "ana", RolEstacion.Invitado);

        (await Crear("dueno2").Estadisticas(m.Id, CancellationToken.None)).Should().BeOfType<NotFoundResult>();
        (await Crear("dueno1").Estadisticas(m.Id, CancellationToken.None)).Should().BeOfType<ViewResult>();
    }

    [Fact]
    public async Task Reservar_YSolapar_MuestraElConflicto()
    {
        await _e.HabilitadaAsync();
        await _e.Servicio.EstablecerModoEstrictoAsync("dueno", false, true);
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await _e.MiembroAsync("dueno", "beto", RolEstacion.Invitado);
        DateTimeOffset inicio = _e.Reloj.GetUtcNow().AddHours(3);
        EstacionCompartidaController ana = Crear("ana");
        EstacionCompartidaController beto = Crear("beto");

        await ana.Reservar("dueno", inicio, 60);
        await beto.Reservar("dueno", inicio.AddMinutes(10), 30);

        ana.TempData["Exito"].Should().NotBeNull();
        beto.TempData["Error"]!.ToString().Should().Contain("solapa");
    }

    [Fact]
    public async Task AceptarAvisoLegal_DeUnNoMiembro_Da404()
    {
        await _e.HabilitadaAsync();

        (await Crear("intruso").AceptarAvisoLegal("dueno", AvisosLegales.VersionActual)).Should().BeOfType<NotFoundResult>();
    }

    // ---------------------------------------------------------------- formulario de limites

    [Fact]
    public void LimitesFormulario_IgnoraBandasModosYValoresInventados()
    {
        LimitesFormulario f = new()
        {
            Bandas = ["Banda20m", "BandaInventada", "Banda20m"],
            Modos = ["FT8", "Magia"],
            PotenciaMaximaVatios = double.NaN,
            FranjaDesde = "25:99",
            FranjaHasta = "08:00"
        };

        LimitesOperador l = f.ALimites();

        l.Bandas.Should().Equal(BandaRadio.Banda20m);
        l.Modos.Should().Equal(ModoOperacion.FT8);
        l.PotenciaMaximaVatios.Should().BeNull();
        l.Franjas.Should().BeEmpty();
    }

    [Fact]
    public void LimitesFormulario_AcotaLasCuotasYLaPotenciaYLeeLaFranja()
    {
        LimitesFormulario f = new() { TransmisionMinutosDia = 99999, SesionesDia = -5, PotenciaMaximaVatios = 9999, FranjaDesde = "08:00", FranjaHasta = "22:30", LimitarPotencia = true };

        LimitesOperador l = f.ALimites();

        l.Cuotas.TransmisionMinutosDia.Should().Be(24 * 60);
        l.Cuotas.SesionesDia.Should().Be(0);
        l.PotenciaMaximaVatios.Should().BeNull("por encima de 5000 W se ignora");
        l.Franjas.Single().Hasta.Should().Be(new TimeOnly(22, 30));
        l.LimitarPotencia.Should().BeTrue();
    }
}
