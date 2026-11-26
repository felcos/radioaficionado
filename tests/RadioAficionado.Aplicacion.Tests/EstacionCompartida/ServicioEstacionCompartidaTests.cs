using FluentAssertions;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;
using Xunit;

namespace RadioAficionado.Aplicacion.Tests.Estaciones;

public class ActivacionYAjustesTests
{
    [Fact]
    public async Task Habilitar_SinAceptarAvisoLegal_SeRechaza()
    {
        EscenarioEstacion e = new();

        ResultadoEstacion r = await e.Servicio.HabilitarAsync("dueno", false, AvisosLegales.VersionActual);

        r.Exito.Should().BeFalse();
        r.CodigoHttp.Should().Be(400);
        r.Codigo.Should().Be("aviso_legal_obligatorio");
    }

    [Fact]
    public async Task Habilitar_AceptandoAviso_QuedaVersionYFecha()
    {
        EscenarioEstacion e = new();

        await e.HabilitadaAsync();

        EstacionCompartida est = (await e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!;
        est.Habilitada.Should().BeTrue();
        est.TextoLegalVersion.Should().Be(AvisosLegales.VersionActual);
        est.TextoLegalAceptadoEn.Should().Be(e.Reloj.GetUtcNow());
    }

    [Fact]
    public async Task Habilitar_VersionDeAvisoDistinta_SeRechaza()
    {
        EscenarioEstacion e = new();

        ResultadoEstacion r = await e.Servicio.HabilitarAsync("dueno", true, "version-vieja");

        r.Exito.Should().BeFalse();
    }

    [Fact]
    public async Task Estacion_NuevaViene_EnModoEstrictoYDeshabilitada()
    {
        EscenarioEstacion e = new();

        EstacionCompartida est = await e.Servicio.ObtenerOCrearAsync("dueno");

        est.ModoEstricto.Should().BeTrue();
        est.Habilitada.Should().BeFalse();
        est.MaxOyentesAudio.Should().Be(3);
    }

    [Fact]
    public async Task DesactivarModoEstricto_SinConfirmar_Pide409()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        ResultadoEstacion r = await e.Servicio.EstablecerModoEstrictoAsync("dueno", false, false);

        r.CodigoHttp.Should().Be(409);
        (await e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.ModoEstricto.Should().BeTrue();
    }

    [Fact]
    public async Task DesactivarModoEstricto_Confirmado_SeAplicaYQuedaRegistrado()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        await e.Servicio.EstablecerModoEstrictoAsync("dueno", false, true);

        Guid id = (await e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        (await e.Repositorio.ListarRegistroAsync(id, null, null, null, null)).Should().Contain(x => x.Tipo == TipoEventoEstacion.ModoEstrictoCambiado);
    }

    [Fact]
    public async Task Deshabilitar_LosTercerosVenEstacionNoDisponible()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        await e.MiembroAsync("dueno", "ana", RolEstacion.SoloEscucha);

        await e.Servicio.DeshabilitarAsync("dueno");

        AutorizacionEstacion auth = (await e.Servicio.AutorizarAsync("dueno", "ana"))!;
        auth.EstacionDisponible.Should().BeFalse();
        auth.Puede(PermisoEstacion.VerEstado).Should().BeFalse();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(21)]
    public async Task Ajustes_OyentesFueraDeRango_SeRechaza(int oyentes)
    {
        EscenarioEstacion e = new();

        ResultadoEstacion r = await e.Servicio.ActualizarAjustesAsync("dueno", new AjustesEstacion(MaxOyentesAudio: oyentes));

        r.CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task Ajustes_ZonaInexistente_SeRechaza()
    {
        EscenarioEstacion e = new();

        (await e.Servicio.ActualizarAjustesAsync("dueno", new AjustesEstacion(ZonaHoraria: "Marte/Olimpo"))).Codigo.Should().Be("zona_invalida");
    }

    [Fact]
    public async Task Ajustes_ValoresValidos_SeGuardan()
    {
        EscenarioEstacion e = new();

        ResultadoEstacion r = await e.Servicio.ActualizarAjustesAsync("dueno", new AjustesEstacion(MaxOyentesAudio: 5, TurnoMaximoSegundos: 300, UmbralSwr: 2.5));

        r.Exito.Should().BeTrue();
        EstacionCompartida est = (await e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!;
        est.MaxOyentesAudio.Should().Be(5);
        est.TurnoMaximoSegundos.Should().Be(300);
        est.UmbralSwr.Should().Be(2.5);
    }
}

public class InvitacionesTests
{
    [Fact]
    public async Task Crear_SinHabilitarLaEstacion_Da503()
    {
        EscenarioEstacion e = new();

        ResultadoEstacion<InvitacionCreada> r = await e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.SoloEscucha));

        r.CodigoHttp.Should().Be(503);
    }

    [Fact]
    public async Task Crear_PorDefecto_Caduca48HorasYElCodigoNoSeGuardaEnClaro()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        (InvitacionEstacion inv, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha);

        inv.CaducaEn.Should().Be(e.Reloj.GetUtcNow() + TimeSpan.FromHours(48));
        inv.HashCodigo.Should().NotContain(codigo);
        inv.Prefijo.Should().Be(codigo[..8]);
    }

    [Fact]
    public async Task Crear_Emergencia_EsOperadorCuatroHorasYUnUso()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        ResultadoEstacion<InvitacionCreada> r = await e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.SoloEscucha, Usos: 50, Emergencia: true));

        r.Valor!.Invitacion.Rol.Should().Be(RolEstacion.Operador);
        r.Valor.Invitacion.CaducaEn.Should().Be(e.Reloj.GetUtcNow() + TimeSpan.FromHours(4));
        r.Valor.Invitacion.UsosMaximos.Should().Be(1);
        r.Valor.Invitacion.Emergencia.Should().BeTrue();
    }

    [Theory]
    [InlineData(RolEstacion.Propietario, 1, 24)]
    [InlineData(RolEstacion.Invitado, 0, 24)]
    [InlineData(RolEstacion.Invitado, 101, 24)]
    [InlineData(RolEstacion.Invitado, 1, 0)]
    [InlineData(RolEstacion.Invitado, 1, 24 * 31)]
    public async Task Crear_ParametrosFueraDeRango_Da400(RolEstacion rol, int usos, int horas)
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        ResultadoEstacion<InvitacionCreada> r = await e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(rol, Usos: usos, Caducidad: TimeSpan.FromHours(horas)));

        r.CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task Crear_PersonalizadoSinPlantilla_Da400()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        (await e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.Personalizado))).Codigo.Should().Be("plantilla_no_encontrada");
    }

    [Fact]
    public async Task Aceptar_Vigente_CreaMiembroConRolYLimites()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (InvitacionEstacion inv, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.Invitado, usos: 2);

        ResultadoEstacion<MiembroEstacion> r = await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion());

        r.Exito.Should().BeTrue();
        r.Valor!.Rol.Should().Be(RolEstacion.Invitado);
        r.Valor.InvitacionId.Should().Be(inv.Id);
        inv.UsosRealizados.Should().Be(1);
    }

    [Fact]
    public async Task Aceptar_InvitadoEnModoEstricto_QuedaPendiente()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);

        m.Estado.Should().Be(EstadoMiembro.Pendiente);
    }

    [Fact]
    public async Task Aceptar_SoloEscuchaEnModoEstricto_QuedaActivo()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.SoloEscucha);

        m.Estado.Should().Be(EstadoMiembro.Activo);
    }

    [Fact]
    public async Task Aceptar_InvitadoSinModoEstricto_QuedaActivo()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        await e.Servicio.EstablecerModoEstrictoAsync("dueno", false, true);

        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);

        m.Estado.Should().Be(EstadoMiembro.Activo);
    }

    [Fact]
    public async Task Aceptar_Caducada_Da410ConMotivoYQuedaRegistrado()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (InvitacionEstacion inv, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha);
        e.Reloj.Avanzar(TimeSpan.FromHours(49));

        ResultadoEstacion<MiembroEstacion> r = await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion());

        r.CodigoHttp.Should().Be(410);
        r.Codigo.Should().Be("invitacion_caducada");
        (await e.Repositorio.ListarRegistroAsync(inv.EstacionId, null, null, null, null)).Should().Contain(x => x.Tipo == TipoEventoEstacion.InvitacionRechazada);
    }

    [Fact]
    public async Task Aceptar_Agotada_Da410()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha, usos: 1);
        await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion());

        ResultadoEstacion<MiembroEstacion> r = await e.Servicio.AceptarInvitacionAsync("beto", codigo, EscenarioEstacion.Declaracion());

        r.Codigo.Should().Be("invitacion_agotada");
        r.CodigoHttp.Should().Be(410);
    }

    [Fact]
    public async Task Aceptar_Revocada_Da410YNoAfectaALosQueYaEntraron()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (InvitacionEstacion inv, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha, usos: 5);
        await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion());

        await e.Servicio.RevocarInvitacionAsync("dueno", inv.Id);

        (await e.Servicio.AceptarInvitacionAsync("beto", codigo, EscenarioEstacion.Declaracion())).Codigo.Should().Be("invitacion_revocada");
        (await e.Servicio.AutorizarAsync("dueno", "ana"))!.Estado.Should().Be(EstadoMiembro.Activo);
    }

    [Fact]
    public async Task Aceptar_CodigoIncorrectoConPrefijoValido_Da404Generico()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha);

        ResultadoEstacion<MiembroEstacion> r = await e.Servicio.AceptarInvitacionAsync("ana", codigo[..8] + "XXXXXXXXXXXXXXXXXXXXXXXX", EscenarioEstacion.Declaracion());

        r.CodigoHttp.Should().Be(404);
    }

    [Theory]
    [InlineData("")]
    [InlineData("corto")]
    [InlineData("nadaquever12345")]
    public async Task Aceptar_CodigoQueNoExiste_Da404(string codigo)
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        (await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion())).CodigoHttp.Should().Be(404);
    }

    [Fact]
    public async Task Aceptar_SinAceptarAvisoLegalOReglas_Da400YNoConsumeUso()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (InvitacionEstacion inv, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha);

        ResultadoEstacion<MiembroEstacion> r = await e.Servicio.AceptarInvitacionAsync("ana", codigo, new DeclaracionMiembro("ES", null, null, true, false, AvisosLegales.VersionActual));

        r.CodigoHttp.Should().Be(400);
        inv.UsosRealizados.Should().Be(0);
    }

    [Fact]
    public async Task Aceptar_ElPropietarioConSuPropiaInvitacion_Da409()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha);

        (await e.Servicio.AceptarInvitacionAsync("dueno", codigo, EscenarioEstacion.Declaracion())).Codigo.Should().Be("es_propietario");
    }

    [Fact]
    public async Task Aceptar_DosVecesLaMismaPersona_Da409()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha, usos: 3);
        await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion());

        (await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion())).CodigoHttp.Should().Be(409);
    }

    [Fact]
    public async Task Aceptar_CorteActivo_Da503()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha);
        await e.Servicio.CorteGeneralAsync("dueno", true);

        (await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion())).CodigoHttp.Should().Be(503);
    }

    [Fact]
    public async Task Aceptar_PaisInvalido_Da400()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha);

        (await e.Servicio.AceptarInvitacionAsync("ana", codigo, new DeclaracionMiembro("ESPANA", null, null, true, true, AvisosLegales.VersionActual))).CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task Aceptar_50IntentosConcurrentesDeUnaInvitacionDeUnUso_SoloUnoEntra()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (InvitacionEstacion inv, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha, usos: 1);

        ResultadoEstacion<MiembroEstacion>[] r = await Task.WhenAll(Enumerable.Range(0, 50).Select(i =>
            Task.Run(() => e.Servicio.AceptarInvitacionAsync("u" + i, codigo, EscenarioEstacion.Declaracion()))));

        r.Count(x => x.Exito).Should().Be(1);
        inv.UsosRealizados.Should().Be(1);
    }

    [Fact]
    public async Task VerInvitacion_NoConsumeLaInvitacionYMuestraReglas()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        await e.Servicio.ActualizarAjustesAsync("dueno", new AjustesEstacion(ReglasDeLaCasa: "Nada de QRO."));
        (InvitacionEstacion inv, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.Invitado);

        ResultadoEstacion<VistaPreviaInvitacion> r = await e.Servicio.VerInvitacionAsync(codigo);

        r.Exito.Should().BeTrue();
        r.Valor!.ReglasDeLaCasa.Should().Be("Nada de QRO.");
        r.Valor.CodigoAviso.Should().Be(AvisosLegales.CodigoGeneral);
        inv.UsosRealizados.Should().Be(0);
    }

    [Fact]
    public async Task VerInvitacion_Caducada_Da410()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.Invitado);
        e.Reloj.Avanzar(TimeSpan.FromHours(50));

        (await e.Servicio.VerInvitacionAsync(codigo)).CodigoHttp.Should().Be(410);
    }

    [Fact]
    public async Task Politica_NuncaContieneElCodigoEnClaroSoloHashSalYPrefijo()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.Invitado);

        PoliticaEstacionDto politica = (await e.Servicio.ConstruirPoliticaAsync("dueno"))!;
        string json = System.Text.Json.JsonSerializer.Serialize(politica);

        json.Should().NotContain(codigo);
        politica.Invitaciones.Single().Prefijo.Should().Be(codigo[..8]);
    }
}

public class MiembrosTests
{
    [Fact]
    public async Task Aprobar_EnEstrictoDesdeRemoto_SeRechazaYSeRegistra()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);

        ResultadoEstacion r = await e.Servicio.AprobarMiembroAsync("dueno", m.Id, origenLocal: false);

        r.CodigoHttp.Should().Be(403);
        r.Codigo.Should().Be("aprobacion_local_requerida");
        m.Estado.Should().Be(EstadoMiembro.Pendiente);
        (await e.Repositorio.ListarRegistroAsync(m.EstacionId, null, null, null, null)).Should().Contain(x => x.Tipo == TipoEventoEstacion.AprobacionRechazadaRemota);
    }

    [Fact]
    public async Task Aprobar_EnEstrictoDesdeLocal_Activa()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);

        ResultadoEstacion r = await e.Servicio.AprobarMiembroAsync("dueno", m.Id, origenLocal: true);

        r.Exito.Should().BeTrue();
        m.Estado.Should().Be(EstadoMiembro.Activo);
    }

    [Fact]
    public async Task Aprobar_SinModoEstricto_PuedeHacerloLaWeb()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        await e.Servicio.EstablecerModoEstrictoAsync("dueno", false, true);
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        m.Estado = EstadoMiembro.Pendiente;

        (await e.Servicio.AprobarMiembroAsync("dueno", m.Id, origenLocal: false)).Exito.Should().BeTrue();
    }

    [Fact]
    public async Task Aprobar_MiembroDeOtraEstacion_Da404()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync("dueno1");
        await e.HabilitadaAsync("dueno2");
        MiembroEstacion deUno = await e.MiembroAsync("dueno1", "ana", RolEstacion.Invitado);

        ResultadoEstacion r = await e.Servicio.AprobarMiembroAsync("dueno2", deUno.Id, origenLocal: true);

        r.CodigoHttp.Should().Be(404);
        deUno.Estado.Should().Be(EstadoMiembro.Pendiente);
    }

    [Fact]
    public async Task Revocar_MiembroDeOtraEstacion_Da404YNoCambiaNada()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync("dueno1");
        await e.HabilitadaAsync("dueno2");
        MiembroEstacion deUno = await e.MiembroAsync("dueno1", "ana", RolEstacion.SoloEscucha);

        (await e.Servicio.RevocarMiembroAsync("dueno2", deUno.Id)).CodigoHttp.Should().Be(404);

        deUno.Estado.Should().Be(EstadoMiembro.Activo);
        e.Notificador.Expulsiones.Should().BeEmpty();
    }

    [Fact]
    public async Task Autorizar_UnMiembroDeUnaEstacionNoVeLaDeOtroPropietario()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync("dueno1");
        await e.HabilitadaAsync("dueno2");
        await e.MiembroAsync("dueno1", "ana", RolEstacion.SoloEscucha);

        (await e.Servicio.AutorizarAsync("dueno2", "ana")).Should().BeNull();
    }

    [Fact]
    public async Task Revocar_ExpulsaYNoPuedeVolverConLaMismaInvitacion()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha, usos: 5);
        MiembroEstacion m = (await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion())).Valor!;

        await e.Servicio.RevocarMiembroAsync("dueno", m.Id);
        ResultadoEstacion<MiembroEstacion> reintento = await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion());

        e.Notificador.Expulsiones.Should().ContainSingle(x => x.Usuario == "ana" && x.Codigo == "revocado");
        reintento.CodigoHttp.Should().Be(403);
        (await e.Servicio.AutorizarAsync("dueno", "ana"))!.Permisos.Should().BeEmpty();
    }

    [Fact]
    public async Task Revocar_PuedeVolverConUnaInvitacionNueva()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.SoloEscucha);
        await e.Servicio.RevocarMiembroAsync("dueno", m.Id);
        (_, string nuevo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha);

        (await e.Servicio.AceptarInvitacionAsync("ana", nuevo, EscenarioEstacion.Declaracion())).Exito.Should().BeTrue();
    }

    [Fact]
    public async Task Suspender_ExpulsaYSinPermisos()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.SoloEscucha);

        await e.Servicio.SuspenderAsync("dueno", m.Id);

        e.Notificador.Expulsiones.Should().ContainSingle(x => x.Codigo == "suspendido");
        (await e.Servicio.AutorizarAsync("dueno", "ana"))!.Permisos.Should().BeEmpty();
    }

    [Fact]
    public async Task Reanudar_EnEstrictoYConPermisoDeOperar_VuelveAPendiente()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await e.Servicio.AprobarMiembroAsync("dueno", m.Id, true);
        await e.Servicio.SuspenderAsync("dueno", m.Id);

        await e.Servicio.ReanudarAsync("dueno", m.Id);

        m.Estado.Should().Be(EstadoMiembro.Pendiente);
    }

    [Fact]
    public async Task CambiarRol_QueAmpliaPrivilegiosEnEstricto_VuelveAPendiente()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.SoloEscucha);

        await e.Servicio.CambiarRolAsync("dueno", m.Id, RolEstacion.Operador, null, null);

        m.Rol.Should().Be(RolEstacion.Operador);
        m.Estado.Should().Be(EstadoMiembro.Pendiente);
    }

    [Fact]
    public async Task CambiarRol_QueReducePrivilegios_SeAplicaAlMomento()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.Operador);
        await e.Servicio.AprobarMiembroAsync("dueno", m.Id, true);

        await e.Servicio.CambiarRolAsync("dueno", m.Id, RolEstacion.SoloEscucha, null, null);

        m.Estado.Should().Be(EstadoMiembro.Activo);
        (await e.Servicio.AutorizarAsync("dueno", "ana"))!.Puede(PermisoEstacion.Transmitir).Should().BeFalse();
    }

    [Fact]
    public async Task CambiarRol_APropietario_SeRechaza()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.SoloEscucha);

        (await e.Servicio.CambiarRolAsync("dueno", m.Id, RolEstacion.Propietario, null, null)).CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task Plantilla_EditadaSeAplicaALasSiguientesOrdenesDelMiembro()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        PlantillaRol plantilla = (await e.Servicio.CrearPlantillaAsync("dueno", "Solo CW", [PermisoEstacion.VerEstado], LimitesOperador.SinRestricciones)).Valor!;
        (_, string codigo) = await EmitirPersonalizadaAsync(e, plantilla.Id);
        await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion());
        (await e.Servicio.AutorizarAsync("dueno", "ana"))!.Puede(PermisoEstacion.CambiarModo).Should().BeFalse();

        await e.Servicio.EditarPlantillaAsync("dueno", plantilla.Id, [PermisoEstacion.VerEstado, PermisoEstacion.CambiarModo], LimitesOperador.SinRestricciones);

        (await e.Servicio.AutorizarAsync("dueno", "ana"))!.Puede(PermisoEstacion.CambiarModo).Should().BeTrue();
    }

    private static async Task<(InvitacionEstacion, string)> EmitirPersonalizadaAsync(EscenarioEstacion e, Guid plantillaId)
    {
        ResultadoEstacion<InvitacionCreada> r = await e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.Personalizado, PlantillaId: plantillaId));
        return (r.Valor!.Invitacion, r.Valor.Codigo);
    }

    [Fact]
    public async Task Autorizar_Propietario_TieneTodosLosPermisos()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        AutorizacionEstacion a = (await e.Servicio.AutorizarAsync("dueno", "dueno"))!;

        a.EsPropietario.Should().BeTrue();
        Enum.GetValues<PermisoEstacion>().Should().OnlyContain(p => a.Permisos.Contains(p));
    }

    [Fact]
    public async Task Autorizar_NoMiembro_DevuelveNull()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        (await e.Servicio.AutorizarAsync("dueno", "intruso")).Should().BeNull();
    }

    [Fact]
    public async Task Autorizar_PendienteNoTienePermisos()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);

        (await e.Servicio.AutorizarAsync("dueno", "ana"))!.Permisos.Should().BeEmpty();
    }

    [Fact]
    public async Task Autorizar_ConCorteActivo_NadaEstaDisponible()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        await e.MiembroAsync("dueno", "ana", RolEstacion.SoloEscucha);
        await e.Servicio.CorteGeneralAsync("dueno", true);

        (await e.Servicio.AutorizarAsync("dueno", "ana"))!.Puede(PermisoEstacion.VerEstado).Should().BeFalse();
    }

    [Fact]
    public async Task Corte_NotificaYSeRegistra_YSeLevanta()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        await e.Servicio.CorteGeneralAsync("dueno", true);
        await e.Servicio.CorteGeneralAsync("dueno", false);

        e.Notificador.Cortes.Should().Equal(("dueno", true), ("dueno", false));
    }

    [Fact]
    public async Task Caducidades_LicenciaDeclaradaCaducada_PasaASuspendido()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        (_, string codigo) = await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha);
        await e.Servicio.AceptarInvitacionAsync("ana", codigo, EscenarioEstacion.Declaracion(NivelLicencia.Basico, new DateOnly(2026, 11, 26)));
        e.Reloj.Avanzar(TimeSpan.FromDays(3));

        int cambios = await e.Servicio.ProcesarCaducidadesAsync("dueno");

        cambios.Should().Be(1);
        (await e.Servicio.AutorizarAsync("dueno", "ana"))!.Estado.Should().Be(EstadoMiembro.Suspendido);
        e.Notificador.Expulsiones.Should().Contain(x => x.Codigo == "licencia_caducada");
    }

    [Fact]
    public async Task Caducidades_InvitacionQueCaducaEnMenosDe24h_AvisaAlPropietario()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        await e.InvitacionAsync("dueno", RolEstacion.SoloEscucha, caducidad: TimeSpan.FromHours(10));

        await e.Servicio.ProcesarCaducidadesAsync("dueno");

        e.Notificador.Avisos.Should().Contain(x => x.Codigo == "invitacion_caduca_pronto");
    }

    [Fact]
    public async Task ConfirmarLicencia_QuedaAnotada()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);

        await e.Servicio.ConfirmarLicenciaAsync("dueno", m.Id);

        m.LicenciaComprobadaEn.Should().NotBeNull();
        (await e.Servicio.ConstruirPoliticaAsync("dueno"))!.Miembros.Single().LicenciaComprobada.Should().BeTrue();
    }

    [Fact]
    public async Task Aceptar_NuevoMiembro_AvisaAlPropietarioSegunEstado()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();

        await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await e.MiembroAsync("dueno", "beto", RolEstacion.SoloEscucha);

        e.Notificador.Avisos.Should().Contain(x => x.Codigo == "aprobacion_pendiente");
        e.Notificador.Avisos.Should().Contain(x => x.Codigo == "miembro_nuevo");
    }

    [Fact]
    public async Task AvisoLegalNuevo_ElMiembroDebeAceptarloDeNuevo()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        MiembroEstacion m = await e.MiembroAsync("dueno", "ana", RolEstacion.SoloEscucha);
        m.TextoLegalVersion = "version-antigua";

        ResultadoEstacion r = await e.Servicio.AceptarAvisoLegalAsync("ana", m.EstacionId, AvisosLegales.VersionActual);

        r.Exito.Should().BeTrue();
        m.TextoLegalVersion.Should().Be(AvisosLegales.VersionActual);
    }
}
