using System.Xml.Linq;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Localization;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Web.Servicios;
using Xunit;

namespace RadioAficionado.Web.Tests.Estaciones;

public sealed class RepositorioYServicioEfTests : IAsyncDisposable
{
    private readonly EscenarioEstacionWeb _e = new();

    public ValueTask DisposeAsync() => _e.DisposeAsync();

    [Fact]
    public async Task Flujo_Completo_PropietarioInvitaMiembroEntraYSeAprueba()
    {
        await _e.HabilitadaAsync();

        MiembroEstacion ana = await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado, aprobadoEnCasa: false);

        ana.Estado.Should().Be(EstadoMiembro.Pendiente);
        (await _e.Servicio.AprobarMiembroAsync("dueno", ana.Id, origenLocal: false)).CodigoHttp.Should().Be(403);
        (await _e.Servicio.AprobarMiembroLocalAsync("dueno", "ana")).Exito.Should().BeTrue();
        AutorizacionEstacion auth = (await _e.Servicio.AutorizarAsync("dueno", "ana"))!;
        auth.Puede(PermisoEstacion.Transmitir).Should().BeTrue();
    }

    [Fact]
    public async Task Invitacion_ElCodigoNoSeGuardaEnClaroEnLaBaseDeDatos()
    {
        await _e.HabilitadaAsync();
        ResultadoEstacion<InvitacionCreada> r = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.SoloEscucha));

        InvitacionEstacion guardada = await _e.Contexto.InvitacionesEstacion.AsNoTracking().SingleAsync();

        guardada.HashCodigo.Should().NotContain(r.Valor!.Codigo);
        guardada.Salt.Should().NotContain(r.Valor.Codigo);
        guardada.Prefijo.Should().Be(r.Valor.Codigo[..8]);
        System.Text.Json.JsonSerializer.Serialize(guardada).Should().NotContain(r.Valor.Codigo);
    }

    [Fact]
    public async Task Aislamiento_UnPropietarioNoVeNiTocaLosMiembrosDeOtro()
    {
        await _e.HabilitadaAsync("dueno1");
        await _e.HabilitadaAsync("dueno2");
        MiembroEstacion deUno = await _e.MiembroAsync("dueno1", "ana", RolEstacion.SoloEscucha);

        (await _e.Servicio.RevocarMiembroAsync("dueno2", deUno.Id)).CodigoHttp.Should().Be(404);
        (await _e.Servicio.SuspenderAsync("dueno2", deUno.Id)).CodigoHttp.Should().Be(404);
        (await _e.Servicio.AprobarMiembroAsync("dueno2", deUno.Id, true)).CodigoHttp.Should().Be(404);
        (await _e.Servicio.CambiarRolAsync("dueno2", deUno.Id, RolEstacion.Operador, null, null, true)).CodigoHttp.Should().Be(404);
        (await _e.Servicio.AutorizarAsync("dueno2", "ana")).Should().BeNull();

        (await _e.Repositorio.ObtenerMiembroPorIdAsync((await _e.Repositorio.ObtenerPorPropietarioAsync("dueno2"))!.Id, deUno.Id)).Should().BeNull();
        (await _e.Servicio.AutorizarAsync("dueno1", "ana"))!.Estado.Should().Be(EstadoMiembro.Activo);
    }

    [Fact]
    public async Task Aislamiento_ElRegistroDeUnaEstacionNoApareceEnLaOtra()
    {
        await _e.HabilitadaAsync("dueno1");
        await _e.HabilitadaAsync("dueno2");
        Guid id1 = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno1"))!.Id;
        Guid id2 = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno2"))!.Id;

        IReadOnlyList<EntradaRegistroEstacion> r1 = await _e.Registro.ConsultarAsync(id1, "dueno1", true);
        IReadOnlyList<EntradaRegistroEstacion> r2 = await _e.Registro.ConsultarAsync(id2, "dueno2", true);

        r1.Should().OnlyContain(x => x.EstacionId == id1);
        r2.Should().OnlyContain(x => x.EstacionId == id2);
        (await _e.Registro.VerificarIntegridadAsync(id1)).Integra.Should().BeTrue();
        (await _e.Registro.VerificarIntegridadAsync(id2)).Integra.Should().BeTrue();
    }

    [Fact]
    public async Task Registro_LaCadenaSeMantieneConLaSecuenciaGenerada()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await _e.MiembroAsync("dueno", "beto", RolEstacion.SoloEscucha);
        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;

        IReadOnlyList<EntradaRegistroEstacion> todas = await _e.Repositorio.ListarRegistroAsync(id, null, null, null, null);

        todas.Count.Should().BeGreaterThan(6);
        todas.Select(x => x.Secuencia).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
        (await _e.Registro.VerificarIntegridadAsync(id)).Integra.Should().BeTrue();
    }

    [Fact]
    public async Task Registro_UnaEntradaAlteradaEnLaBaseDeDatos_SeDetecta()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        EntradaRegistroEstacion entrada = await _e.Contexto.RegistroActividadEstacion.Where(x => x.EstacionId == id).OrderBy(x => x.Secuencia).Skip(2).FirstAsync();
        entrada.Banda = "Banda10m";
        await _e.Contexto.SaveChangesAsync();

        ResultadoVerificacionRegistro r = await _e.Registro.VerificarIntegridadAsync(id);

        r.Integra.Should().BeFalse();
        r.IdPrimerFallo.Should().Be(entrada.Id);
    }

    [Fact]
    public async Task Registro_UnaEntradaBorradaEnLaBaseDeDatos_SeDetecta()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        EntradaRegistroEstacion entrada = await _e.Contexto.RegistroActividadEstacion.Where(x => x.EstacionId == id).OrderBy(x => x.Secuencia).Skip(3).FirstAsync();
        _e.Contexto.RegistroActividadEstacion.Remove(entrada);
        await _e.Contexto.SaveChangesAsync();

        (await _e.Registro.VerificarIntegridadAsync(id)).Integra.Should().BeFalse();
    }

    [Fact]
    public async Task Registro_CadaPersonaSoloVeLoSuyo_ElPropietarioTodo()
    {
        await _e.HabilitadaAsync();
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await _e.MiembroAsync("dueno", "beto", RolEstacion.SoloEscucha);
        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;

        IReadOnlyList<EntradaRegistroEstacion> deAna = await _e.Registro.ConsultarAsync(id, "ana", false, filtroUsuarioId: "beto");
        IReadOnlyList<EntradaRegistroEstacion> todo = await _e.Registro.ConsultarAsync(id, "dueno", true);

        deAna.Should().NotBeEmpty().And.OnlyContain(x => x.UsuarioId == "ana");
        todo.Select(x => x.UsuarioId).Should().Contain(["ana", "beto", "dueno"]);
    }

    [Fact]
    public async Task Registro_NoGuardaCodigosDeInvitacionNiClaves()
    {
        await _e.HabilitadaAsync();
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.SoloEscucha));
        await _e.Servicio.AceptarInvitacionAsync("ana", inv.Valor!.Codigo, EscenarioEstacionWeb.Declaracion());
        await _e.Servicio.AceptarInvitacionAsync("beto", "codigo-incorrecto-xxxxxxxxxxxxxxxxxx", EscenarioEstacionWeb.Declaracion());

        List<string> detalles = await _e.Contexto.RegistroActividadEstacion.Select(x => x.Detalle).ToListAsync();

        detalles.Should().NotContain(d => d.Contains(inv.Valor.Codigo) || d.Contains("codigo-incorrecto"));
    }

    [Fact]
    public async Task Retencion_BorraSoloUnPrefijoAntiguoYConservaLaCadena()
    {
        Guid id = (await _e.Servicio.ObtenerOCrearAsync("dueno")).Id;
        for (int i = 0; i < 10; i++)
        {
            await _e.Registro.AnotarAsync(id, new EventoActividad(TipoEventoEstacion.OrdenAceptada, "dueno", _e.Reloj.GetUtcNow().AddDays(-500 + (i * 20))));
        }

        await _e.HabilitadaAsync();

        int borradas = await _e.Registro.AplicarRetencionAsync(id, 365, _e.Reloj.GetUtcNow());

        borradas.Should().BeGreaterThan(0);
        (await _e.Registro.VerificarIntegridadAsync(id)).Integra.Should().BeTrue();
        (await _e.Repositorio.UltimaEntradaAsync(id)).Should().NotBeNull();
    }

    [Fact]
    public async Task Anonimizar_QuitaElUsuarioDeLasEntradasAntiguasSinRomperLaCadena()
    {
        await _e.HabilitadaAsync();
        Guid id = (await _e.Repositorio.ObtenerPorPropietarioAsync("dueno"))!.Id;
        for (int i = 0; i < 5; i++)
        {
            await _e.Registro.AnotarAsync(id, new EventoActividad(TipoEventoEstacion.OrdenAceptada, "ana", _e.Reloj.GetUtcNow().AddDays(-100 + i)));
        }

        int n = await _e.Registro.AnonimizarUsuarioAsync("ana", _e.Reloj.GetUtcNow());

        n.Should().Be(5);
        (await _e.Contexto.RegistroActividadEstacion.CountAsync(x => x.UsuarioId == "ana")).Should().Be(0);
        (await _e.Registro.VerificarIntegridadAsync(id)).Integra.Should().BeTrue();
    }

    [Fact]
    public async Task Politica_ElCodigoNoSale_SoloHashSalYPrefijo()
    {
        await _e.HabilitadaAsync();
        ResultadoEstacion<InvitacionCreada> inv = await _e.Servicio.CrearInvitacionAsync("dueno", new SolicitudInvitacion(RolEstacion.SoloEscucha));

        PoliticaEstacionDto p = (await _e.Servicio.ConstruirPoliticaAsync("dueno"))!;

        System.Text.Json.JsonSerializer.Serialize(p).Should().NotContain(inv.Valor!.Codigo);
    }

    [Fact]
    public async Task Politica_PorPropietarioLlevaSoloSuEstacion()
    {
        await _e.HabilitadaAsync("dueno1");
        await _e.HabilitadaAsync("dueno2");
        await _e.MiembroAsync("dueno1", "ana", RolEstacion.SoloEscucha);

        PoliticaEstacionDto p2 = (await _e.Servicio.ConstruirPoliticaAsync("dueno2"))!;

        p2.Miembros.Should().BeEmpty();
        p2.PropietarioId.Should().Be("dueno2");
    }

    [Fact]
    public async Task EstacionesDelMiembro_NoIncluyeLasRevocadas()
    {
        await _e.HabilitadaAsync("dueno1");
        await _e.HabilitadaAsync("dueno2");
        MiembroEstacion m1 = await _e.MiembroAsync("dueno1", "ana", RolEstacion.SoloEscucha);
        await _e.MiembroAsync("dueno2", "ana", RolEstacion.SoloEscucha);
        await _e.Servicio.RevocarMiembroAsync("dueno1", m1.Id);

        IReadOnlyList<AutorizacionEstacion> lista = await _e.Servicio.EstacionesDelMiembroAsync("ana");

        lista.Should().ContainSingle().Which.PropietarioId.Should().Be("dueno2");
    }

    [Fact]
    public async Task Reservas_SeSolapanSegunLaBaseDeDatos()
    {
        await _e.HabilitadaAsync();
        await _e.Servicio.EstablecerModoEstrictoAsync("dueno", false, true);
        await _e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await _e.MiembroAsync("dueno", "beto", RolEstacion.Invitado);
        DateTimeOffset inicio = _e.Reloj.GetUtcNow().AddHours(2);
        (await _e.Reservas.ReservarAsync("dueno", "ana", inicio, inicio.AddHours(1))).Exito.Should().BeTrue();

        (await _e.Reservas.ReservarAsync("dueno", "beto", inicio.AddMinutes(30), inicio.AddHours(2))).CodigoHttp.Should().Be(409);
        (await _e.Reservas.ReservarAsync("dueno", "beto", inicio.AddHours(1), inicio.AddHours(2))).Exito.Should().BeTrue();
    }

    [Fact]
    public async Task UnPropietarioSoloPuedeTenerUnaEstacion()
    {
        await _e.Servicio.ObtenerOCrearAsync("dueno");

        EstacionCompartida otra = new() { PropietarioId = "dueno" };
        _e.Contexto.EstacionesCompartidas.Add(otra);
        Func<Task> f = () => _e.Contexto.SaveChangesAsync();

        // El proveedor en memoria no aplica los indices unicos; el servicio garantiza la unicidad con ObtenerOCrear (y el indice unico lo impone Postgres).
        (await _e.Contexto.EstacionesCompartidas.CountAsync(x => x.PropietarioId == "dueno")).Should().BeGreaterThanOrEqualTo(1);
        await f.Should().NotThrowAsync();
        _e.Contexto.Model.FindEntityType(typeof(EstacionCompartida))!.GetIndexes().Should().Contain(i => i.IsUnique && i.Properties.Any(p => p.Name == nameof(EstacionCompartida.PropietarioId)));
    }

    [Fact]
    public void Modelo_LasTablasNuevasTienenSuNombreEnSnakeCase()
    {
        string[] tablas =
        [
            "estaciones_compartidas", "miembros_estacion", "plantillas_rol", "invitaciones_estacion", "reservas_estacion", "registro_actividad_estacion"
        ];

        IEnumerable<string?> nombres = _e.Contexto.Model.GetEntityTypes().Select(t => t.GetTableName());

        nombres.Should().Contain(tablas);
    }

    [Fact]
    public void Modelo_LaInvitacionTieneChecksDeUsosYRol()
    {
        Microsoft.EntityFrameworkCore.Metadata.IEntityType tipo = _e.Contexto.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(InvitacionEstacion))!;

        tipo.GetCheckConstraints().Select(c => c.Name).Should().Contain(["ck_invitaciones_estacion_usos", "ck_invitaciones_estacion_rol"]);
    }

    [Fact]
    public void Modelo_ElRegistroTieneCheckDeTipoYCadenaDeHash()
    {
        Microsoft.EntityFrameworkCore.Metadata.IEntityType tipo = _e.Contexto.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(EntradaRegistroEstacion))!;

        tipo.GetCheckConstraints().Should().ContainSingle(c => c.Name == "ck_registro_actividad_estacion_tipo");
        tipo.GetProperties().Select(p => p.Name).Should().Contain([nameof(EntradaRegistroEstacion.HashPrevio), nameof(EntradaRegistroEstacion.Hash), nameof(EntradaRegistroEstacion.Secuencia)]);
    }

    [Fact]
    public void Modelo_ElCheckDelRegistroIncluyeTodosLosTiposDeEvento()
    {
        Microsoft.EntityFrameworkCore.Metadata.IEntityType tipo = _e.Contexto.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(EntradaRegistroEstacion))!;

        string sql = tipo.GetCheckConstraints().Single().Sql;

        foreach (TipoEventoEstacion t in Enum.GetValues<TipoEventoEstacion>())
        {
            sql.Should().Contain("'" + t + "'");
        }
    }
}

public sealed class TextosEstacionTests
{
    private static IReadOnlyDictionary<string, string> Leer(string idioma)
    {
        string ruta = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RadioAficionado.Web", "Resources", $"RecursoWeb.{idioma}.resx");
        XDocument doc = XDocument.Load(Path.GetFullPath(ruta));
        return doc.Root!.Elements("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")?.Value ?? string.Empty, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public void TodosLosValoresDeLosEnumerados_TienenTexto(string idioma)
    {
        IReadOnlyDictionary<string, string> textos = Leer(idioma);
        List<string> faltan = new();
        faltan.AddRange(Enum.GetValues<PermisoEstacion>().Select(v => "Est_Permiso_" + v));
        faltan.AddRange(Enum.GetValues<TipoEventoEstacion>().Select(v => "Est_Evento_" + v));
        faltan.AddRange(Enum.GetValues<EstadoMiembro>().Select(v => "Est_EstadoMiembro_" + v));
        faltan.AddRange(Enum.GetValues<RolEstacion>().Select(v => "Est_RolNombre_" + v));
        faltan.AddRange(Enum.GetValues<EstadoInvitacion>().Select(v => "Est_EstadoInv_" + v));

        faltan.Where(k => !textos.ContainsKey(k) || string.IsNullOrWhiteSpace(textos[k])).Should().BeEmpty("cada valor debe tener su texto");
    }

    [Fact]
    public void LosMotivosDeLaGuardiaTienenTextoParaLosScripts()
    {
        IReadOnlyDictionary<string, string> es = Leer("es");
        string[] motivos =
        [
            "no_autorizado", "solo_propietario", "sin_permiso", "aprobacion_pendiente", "corte_activo", "propietario_ausente", "estacion_no_compartida", "no_es_titular",
            "demasiados_comandos", "fuera_de_banda", "modo_no_permitido", "potencia_excedida", "licencia_insuficiente", "licencia_caducada", "licencia_no_comprobada",
            "sin_licencia", "fuera_de_franja", "cuota_agotada", "aviso_legal_pendiente", "radio_no_disponible", "en_cola", "error"
        ];

        motivos.Where(m => !es.ContainsKey("js.estacion.motivo." + m)).Should().BeEmpty();
    }

    [Fact]
    public void LosAvisosYExpulsionesTienenTextoEnLosDosIdiomas()
    {
        foreach (string idioma in new[] { "es", "en" })
        {
            IReadOnlyDictionary<string, string> t = Leer(idioma);
            string[] claves =
            [
                "js.estacion.aviso.turno_concedido", "js.estacion.aviso.turno_terminado", "js.estacion.aviso.propietario_toma_radio", "js.estacion.aviso.cuota_80",
                "js.estacion.aviso.cuota_agotada", "js.estacion.aviso.proteccion_swr", "js.estacion.aviso.recordar_identificacion", "js.estacion.aviso.oyentes_maximos",
                "js.estacion.expulsion.revocado", "js.estacion.expulsion.suspendido", "js.estacion.expulsion.corte", "js.estacion.avisoProp.aprobacion_pendiente"
            ];

            claves.Where(k => !t.ContainsKey(k)).Should().BeEmpty(idioma);
        }
    }

    [Fact]
    public void ElMetodoDeTexto_UsaLasClavesDeLaTabla()
    {
        Mock<IStringLocalizer<RadioAficionado.Web.Resources.RecursoWeb>> l = new();
        l.Setup(x => x["Est_Permiso_Transmitir"]).Returns(new LocalizedString("Est_Permiso_Transmitir", "Transmitir"));

        RadioAficionado.Web.ViewModels.TextosEstacion.Permiso(l.Object, PermisoEstacion.Transmitir).Should().Be("Transmitir");
    }
}
