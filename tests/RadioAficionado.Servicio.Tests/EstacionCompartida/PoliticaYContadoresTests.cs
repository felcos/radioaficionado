using FluentAssertions;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Servicio.EstacionCompartida;
using RadioAficionado.Servicio.Remoto;
using Xunit;

namespace RadioAficionado.Servicio.Tests.Estaciones;

/// <summary>Constructor de politicas y miembros para las pruebas.</summary>
public static class Politicas
{
    public static readonly Guid Estacion = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public static MiembroPoliticaDto Miembro(
        string usuario,
        RolEstacion rol = RolEstacion.Invitado,
        EstadoMiembro estado = EstadoMiembro.Activo,
        string? nivel = "Basico",
        bool comprobada = true,
        LimitesOperador? limites = null,
        IEnumerable<PermisoEstacion>? permisos = null,
        string? licenciaCaduca = null,
        bool avisoLegal = true)
        => new(
            Guid.NewGuid(),
            usuario,
            "EA1" + usuario.ToUpperInvariant().PadRight(3, 'X')[..3],
            rol.ToString(),
            estado.ToString(),
            (permisos ?? MatrizPermisos.PermisosBase(rol)).Select(p => p.ToString()).ToList(),
            SerializadorLimites.Serializar(limites ?? LimitesOperador.SinRestricciones),
            nivel,
            "ES",
            licenciaCaduca,
            comprobada,
            null,
            avisoLegal);

    public static PoliticaEstacionDto Politica(
        string propietario = "dueno",
        bool habilitada = true,
        bool estricto = true,
        bool corte = false,
        long version = 1,
        IEnumerable<MiembroPoliticaDto>? miembros = null,
        IEnumerable<ReservaPoliticaDto>? reservas = null,
        int maxOyentes = 3,
        double swr = 3.0)
        => new(
            Estacion,
            propietario,
            habilitada,
            estricto,
            corte,
            "UTC",
            maxOyentes,
            600,
            60,
            swr,
            false,
            1,
            version,
            DateTimeOffset.UtcNow,
            (miembros ?? []).ToList(),
            [],
            (reservas ?? []).ToList());
}

public sealed class PoliticaEstacionLocalTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-pol-" + Guid.NewGuid().ToString("N"));
    private readonly RelojManual _reloj = new();

    public PoliticaEstacionLocalTests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    private string Ruta => Path.Combine(_carpeta, "estacion-compartida.json");

    private string RutaClave => Path.Combine(_carpeta, "estacion-compartida.clave");

    private PoliticaEstacionLocal Nueva(string? propietario = "dueno")
        => new(Ruta, RutaClave, propietario is null ? null : new PropietarioEstacion(propietario, true), _reloj);

    [Fact]
    public void SinPolitica_NadieEsMiembroYNoHayDisponibilidad()
    {
        PoliticaEstacionLocal p = Nueva();

        p.Disponible.Should().BeFalse();
        p.ObtenerMiembro("ana").Should().BeNull();
        p.ModoEstricto.Should().BeTrue();
    }

    [Fact]
    public void Aplicar_PoliticaDelPropietario_LaGuardaYDevuelveMiembros()
    {
        PoliticaEstacionLocal p = Nueva();

        bool ok = p.AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha)]));

        ok.Should().BeTrue();
        p.ObtenerMiembro("ana")!.Rol.Should().Be(RolEstacion.SoloEscucha);
    }

    [Fact]
    public void Aplicar_PoliticaDeOtroPropietario_SeRechaza()
    {
        PoliticaEstacionLocal p = Nueva("dueno");

        p.AplicarPolitica(Politicas.Politica(propietario: "intruso", miembros: [Politicas.Miembro("ana")])).Should().BeFalse();
        p.Politica.Should().BeNull();
    }

    [Fact]
    public void Aplicar_PoliticaMasAntigua_SeRechazaParaImpedirReponerUnaVieja()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(version: 10, miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha, EstadoMiembro.Revocado)]));

        p.AplicarPolitica(Politicas.Politica(version: 5, miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha)])).Should().BeFalse();

        p.ObtenerMiembro("ana").Should().BeNull();
    }

    [Fact]
    public void Aplicar_OtroIdentificadorDeEstacion_SeRechaza()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(version: 1));

        p.AplicarPolitica(Politicas.Politica(version: 2) with { EstacionId = Guid.NewGuid() }).Should().BeFalse();
    }

    [Fact]
    public void Persistencia_SobreviveAUnReinicio()
    {
        Nueva().AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha)]));

        PoliticaEstacionLocal despues = Nueva();

        despues.FirmaInvalidaAlArrancar.Should().BeFalse();
        despues.ObtenerMiembro("ana").Should().NotBeNull();
    }

    [Fact]
    public void Firma_UnArchivoAlteradoSeDescartaYQuedaSinTerceros()
    {
        Nueva().AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha, EstadoMiembro.Revocado)]));
        string texto = File.ReadAllText(Ruta);
        File.WriteAllText(Ruta, texto.Replace("Revocado", "Activo", StringComparison.Ordinal));

        PoliticaEstacionLocal despues = Nueva();

        despues.FirmaInvalidaAlArrancar.Should().BeTrue();
        despues.Politica.Should().BeNull();
        despues.ObtenerMiembro("ana").Should().BeNull();
    }

    [Fact]
    public void Firma_UnArchivoQueNoEsJson_SeDescartaSinLanzar()
    {
        File.WriteAllText(Ruta, "{{{{ esto no es json");

        PoliticaEstacionLocal p = Nueva();

        p.FirmaInvalidaAlArrancar.Should().BeTrue();
        p.Politica.Should().BeNull();
    }

    [Fact]
    public void Firma_ConUnaClaveDistintaElArchivoNoSeAcepta()
    {
        Nueva().AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana")]));
        File.Delete(RutaClave);

        PoliticaEstacionLocal despues = Nueva();

        despues.FirmaInvalidaAlArrancar.Should().BeTrue();
    }

    [Theory]
    [InlineData(EstadoMiembro.Suspendido)]
    [InlineData(EstadoMiembro.Revocado)]
    [InlineData(EstadoMiembro.Caducado)]
    public void ObtenerMiembro_EstadosSinAcceso_DevuelveNull(EstadoMiembro estado)
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha, estado)]));

        p.ObtenerMiembro("ana").Should().BeNull();
    }

    [Fact]
    public void ObtenerMiembro_ConLaEstacionDeshabilitada_DevuelveNull()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(habilitada: false, miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha)]));

        p.ObtenerMiembro("ana").Should().BeNull();
        p.Disponible.Should().BeFalse();
    }

    [Fact]
    public void ObtenerMiembro_ConAccesoCaducado_DevuelveNull()
    {
        PoliticaEstacionLocal p = Nueva();
        MiembroPoliticaDto m = Politicas.Miembro("ana", RolEstacion.SoloEscucha) with { CaducaEn = _reloj.GetUtcNow().AddMinutes(5) };
        p.AplicarPolitica(Politicas.Politica(miembros: [m]));
        p.ObtenerMiembro("ana").Should().NotBeNull();

        _reloj.Avanzar(TimeSpan.FromMinutes(6));

        p.ObtenerMiembro("ana").Should().BeNull();
    }

    [Fact]
    public void Estricto_UnInvitadoSinAprobacionLocalSoloPuedeEscuchar_AunqueLaWebDigaActivo()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.Operador)]));

        MiembroEfectivo m = p.ObtenerMiembro("ana")!;

        m.PendienteAprobacionLocal.Should().BeTrue();
        m.Permisos.Should().NotContain(PermisoEstacion.Transmitir).And.NotContain(PermisoEstacion.CambiarFrecuencia).And.NotContain(PermisoEstacion.EnviarAudio);
        m.Permisos.Should().Contain(PermisoEstacion.VerEstado);
    }

    [Fact]
    public void Estricto_ConAprobacionLocal_ObtieneLosPermisosAprobados()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.Invitado)]));

        p.AprobarLocal("ana").Should().BeTrue();

        MiembroEfectivo m = p.ObtenerMiembro("ana")!;
        m.PendienteAprobacionLocal.Should().BeFalse();
        m.Permisos.Should().Contain(PermisoEstacion.Transmitir);
    }

    [Fact]
    public void Estricto_UnaPoliticaPosteriorQueAmpliaPermisos_NoLosConcedeSinReaprobar()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(version: 1, miembros: [Politicas.Miembro("ana", RolEstacion.Invitado)]));
        p.AprobarLocal("ana");

        // La web (o alguien que la controle) intenta subirla a operador: con audio de envio.
        p.AplicarPolitica(Politicas.Politica(version: 2, miembros: [Politicas.Miembro("ana", RolEstacion.Operador)]));

        MiembroEfectivo m = p.ObtenerMiembro("ana")!;
        m.Permisos.Should().NotContain(PermisoEstacion.EnviarAudio);
        m.Permisos.Should().Contain(PermisoEstacion.Transmitir);
        p.Pendientes().Should().ContainSingle(x => x.UsuarioId == "ana");
    }

    [Fact]
    public void Estricto_UnaPoliticaQueReducePermisos_SeAplicaAlInstante()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(version: 1, miembros: [Politicas.Miembro("ana", RolEstacion.Operador)]));
        p.AprobarLocal("ana");

        p.AplicarPolitica(Politicas.Politica(version: 2, miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha)]));

        p.ObtenerMiembro("ana")!.Permisos.Should().NotContain(PermisoEstacion.Transmitir);
    }

    [Fact]
    public void Estricto_UnNivelDeLicenciaMasAltoDeclaradoDespues_NoSeAdmiteSinReaprobar()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(version: 1, miembros: [Politicas.Miembro("ana", RolEstacion.Invitado, nivel: "Basico")]));
        p.AprobarLocal("ana");

        p.AplicarPolitica(Politicas.Politica(version: 2, miembros: [Politicas.Miembro("ana", RolEstacion.Invitado, nivel: "Avanzado")]));

        // El nivel aprobado era Basico: el efectivo es el menor.
        p.ObtenerMiembro("ana")!.Nivel.Should().Be(RadioAficionado.Dominio.ObjetosDeValor.NivelLicencia.Basico);
        p.Pendientes().Should().ContainSingle();
    }

    [Fact]
    public void Estricto_PendienteEnLaWebPeroAprobadoEnLocal_EsActivo()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.Invitado, EstadoMiembro.Pendiente)]));
        p.ObtenerMiembro("ana").Should().BeNull();

        p.AprobarLocal("ana");

        p.ObtenerMiembro("ana").Should().NotBeNull();
    }

    [Fact]
    public void SinEstricto_NoSeExigeAprobacionLocal()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(estricto: false, miembros: [Politicas.Miembro("ana", RolEstacion.Operador)]));

        p.ObtenerMiembro("ana")!.Permisos.Should().Contain(PermisoEstacion.Transmitir);
        p.Pendientes().Should().BeEmpty();
    }

    [Fact]
    public void Aprobar_AlguienQueNoEstaEnLaPolitica_DaFalso()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica());

        p.AprobarLocal("fantasma").Should().BeFalse();
    }

    [Fact]
    public void Aprobar_LanzaElEventoYQuedaPendienteDeSincronizar()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.Invitado)]));
        string? aprobado = null;
        p.AprobadoLocalmente += (_, u) => aprobado = u;

        p.AprobarLocal("ana");

        aprobado.Should().Be("ana");
        p.PendienteDeSincronizar().Aprobaciones.Should().Equal("ana");
        p.ConfirmarSincronizacion(["ana"], false);
        p.PendienteDeSincronizar().Aprobaciones.Should().BeEmpty();
    }

    [Fact]
    public void Aprobacion_SobreviveAUnReinicio()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.Invitado)]));
        p.AprobarLocal("ana");

        Nueva().ObtenerMiembro("ana")!.PendienteAprobacionLocal.Should().BeFalse();
    }

    [Fact]
    public void RetirarAprobacion_VuelveASoloEscuchar()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(miembros: [Politicas.Miembro("ana", RolEstacion.Invitado)]));
        p.AprobarLocal("ana");

        p.RetirarAprobacion("ana").Should().BeTrue();

        p.ObtenerMiembro("ana")!.PendienteAprobacionLocal.Should().BeTrue();
    }

    [Fact]
    public void Bloqueo_LaListaLocalGanaALaWebYSobreviveAUnReinicio()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(estricto: false, miembros: [Politicas.Miembro("ana", RolEstacion.Operador)]));
        p.Bloquear("ana");

        p.AplicarPolitica(Politicas.Politica(version: 2, estricto: false, miembros: [Politicas.Miembro("ana", RolEstacion.Operador)]));

        p.ObtenerMiembro("ana").Should().BeNull();
        Nueva().ObtenerMiembro("ana").Should().BeNull();
        p.AprobarLocal("ana").Should().BeFalse();
    }

    [Fact]
    public void Desbloquear_DevuelveElAcceso()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(estricto: false, miembros: [Politicas.Miembro("ana", RolEstacion.SoloEscucha)]));
        p.Bloquear("ana");

        p.Desbloquear("ana");

        p.ObtenerMiembro("ana").Should().NotBeNull();
    }

    [Fact]
    public void CorteLocal_ElCorteDeLaWebNoLoLevanta()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(corte: false));
        p.EstablecerCorteLocal(true);

        p.AplicarPolitica(Politicas.Politica(version: 2, corte: false));

        p.CorteActivo.Should().BeTrue();
        p.Disponible.Should().BeFalse();
        p.CorteLocalActivo.Should().BeTrue();
        Nueva().CorteActivo.Should().BeTrue();
    }

    [Fact]
    public void CorteLocal_QuedaPendienteDeSincronizarYSeConfirma()
    {
        PoliticaEstacionLocal p = Nueva();
        bool? evento = null;
        p.CorteLocalCambiado += (_, a) => evento = a;

        p.EstablecerCorteLocal(true);

        evento.Should().BeTrue();
        p.PendienteDeSincronizar().CorteLocal.Should().BeTrue();
        p.ConfirmarSincronizacion([], true);
        p.PendienteDeSincronizar().CorteLocal.Should().BeNull();
    }

    [Fact]
    public void CorteDeLaWeb_HaceQueLaEstacionNoEsteDisponible()
    {
        PoliticaEstacionLocal p = Nueva();

        p.AplicarPolitica(Politicas.Politica(corte: true));

        p.CorteActivo.Should().BeTrue();
        p.Disponible.Should().BeFalse();
    }

    [Fact]
    public void Presencia_EnEstricto_ExigeUnaSenalReciente()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(estricto: true));
        p.PropietarioPresente(_reloj.GetUtcNow()).Should().BeFalse();

        p.RegistrarPresencia();
        p.PropietarioPresente(_reloj.GetUtcNow()).Should().BeTrue();

        _reloj.Avanzar(TimeSpan.FromSeconds(61));
        p.PropietarioPresente(_reloj.GetUtcNow()).Should().BeFalse();
    }

    [Fact]
    public void Presencia_SinEstricto_NoSeExige()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(estricto: false));

        p.PropietarioPresente(_reloj.GetUtcNow()).Should().BeTrue();
    }

    [Fact]
    public void Reserva_DevuelveElTitularDeLaFranjaVigente()
    {
        PoliticaEstacionLocal p = Nueva();
        DateTimeOffset ahora = _reloj.GetUtcNow();
        p.AplicarPolitica(Politicas.Politica(reservas: [new ReservaPoliticaDto("ana", ahora.AddMinutes(-5), ahora.AddMinutes(25)), new ReservaPoliticaDto("beto", ahora.AddHours(1), ahora.AddHours(2))]));

        p.TitularDeReservaVigente(ahora).Should().Be("ana");
        p.TitularDeReservaVigente(ahora.AddMinutes(30)).Should().BeNull();
        p.TitularDeReservaVigente(ahora.AddMinutes(90)).Should().Be("beto");
    }

    [Fact]
    public void Pendientes_ListaSoloLosQueOperanSinAprobar()
    {
        PoliticaEstacionLocal p = Nueva();
        p.AplicarPolitica(Politicas.Politica(miembros:
        [
            Politicas.Miembro("ana", RolEstacion.Invitado),
            Politicas.Miembro("beto", RolEstacion.SoloEscucha),
            Politicas.Miembro("carla", RolEstacion.Operador, EstadoMiembro.Suspendido)
        ]));

        p.Pendientes().Select(x => x.UsuarioId).Should().Equal("ana");
    }

    [Fact]
    public void ActualizarInvitacion_ConservaLosUsosAunqueLaWebNoLosConozca()
    {
        PoliticaEstacionLocal p = Nueva();
        Guid id = Guid.NewGuid();
        p.AplicarPolitica(Politicas.Politica() with { Invitaciones = [new InvitacionPoliticaDto(id, "abcdefgh", "h", "s", "SoloEscucha", [], "{}", 5, 0, DateTimeOffset.UtcNow.AddHours(1), false, "x", DateTimeOffset.UtcNow)] });

        p.ActualizarInvitacion(id, 3, true);

        p.Invitaciones().Single().UsosRealizados.Should().Be(3);
        p.Invitaciones().Single().Revocada.Should().BeTrue();
    }
}

public class ContadoresCuotaEstacionTests
{
    private readonly RelojManual _reloj = new();
    private readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    private ContadoresCuotaEstacion Nuevos(string? ruta = null) => new(ruta, _reloj);

    [Fact]
    public void Transmision_SeSumaEnLosTresPeriodos()
    {
        ContadoresCuotaEstacion c = Nuevos();

        c.SumarTransmision("ana", TimeSpan.FromMinutes(5), _utc);

        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, _utc).Should().Be(300);
        c.SegundosTransmitidos("ana", PeriodoCuota.Semana, _utc).Should().Be(300);
        c.SegundosTransmitidos("ana", PeriodoCuota.Mes, _utc).Should().Be(300);
    }

    [Fact]
    public void Transmision_ElTiempoEnCursoCuentaEnVivo()
    {
        ContadoresCuotaEstacion c = Nuevos();
        c.IniciarTransmision("ana");

        _reloj.Avanzar(TimeSpan.FromSeconds(90));

        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, _utc).Should().Be(90);
        c.FinalizarTransmision("ana", _utc);
        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, _utc).Should().Be(90);
    }

    [Fact]
    public void Cuota_AlAlcanzarElLimite_SeAgota()
    {
        ContadoresCuotaEstacion c = Nuevos();
        CuotasOperador cuotas = new(TransmisionMinutosDia: 10);
        c.SumarTransmision("ana", TimeSpan.FromMinutes(10), _utc);

        EstadoCuota? agotada = c.PrimeraAgotada("ana", cuotas, _utc);

        agotada.Should().NotBeNull();
        agotada!.Codigo.Should().Be("cuota_transmision_dia");
    }

    [Fact]
    public void Cuota_SinLimite_NuncaSeAgota()
    {
        ContadoresCuotaEstacion c = Nuevos();
        c.SumarTransmision("ana", TimeSpan.FromHours(100), _utc);

        c.PrimeraAgotada("ana", CuotasOperador.SinLimite, _utc).Should().BeNull();
    }

    [Fact]
    public void Dia_ElContadorDelDiaSeReiniciaAlCambiarDeDia()
    {
        ContadoresCuotaEstacion c = Nuevos();
        c.SumarTransmision("ana", TimeSpan.FromMinutes(10), _utc);

        _reloj.Avanzar(TimeSpan.FromHours(13));

        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, _utc).Should().Be(0);
        c.SegundosTransmitidos("ana", PeriodoCuota.Semana, _utc).Should().Be(600);
    }

    [Fact]
    public void Semana_SeReiniciaElLunes()
    {
        ContadoresCuotaEstacion c = Nuevos(); // miercoles 25 de noviembre de 2026
        c.SumarTransmision("ana", TimeSpan.FromMinutes(10), _utc);

        _reloj.Avanzar(TimeSpan.FromDays(5)); // lunes 30

        c.SegundosTransmitidos("ana", PeriodoCuota.Semana, _utc).Should().Be(0);
        c.SegundosTransmitidos("ana", PeriodoCuota.Mes, _utc).Should().Be(600);
    }

    [Fact]
    public void Mes_SeReiniciaElDiaUno()
    {
        ContadoresCuotaEstacion c = Nuevos();
        c.SumarTransmision("ana", TimeSpan.FromMinutes(10), _utc);

        _reloj.Avanzar(TimeSpan.FromDays(6)); // 1 de diciembre

        c.SegundosTransmitidos("ana", PeriodoCuota.Mes, _utc).Should().Be(0);
    }

    [Fact]
    public void ZonaHoraria_ElReinicioDelDiaSigueLaZonaDeLaEstacion()
    {
        TimeZoneInfo madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid"); // UTC+1 en noviembre
        ContadoresCuotaEstacion c = Nuevos();
        _reloj.Avanzar(TimeSpan.FromHours(11)); // 23:00 UTC = 00:00 del dia siguiente en Madrid
        c.SumarTransmision("ana", TimeSpan.FromMinutes(10), madrid);

        _reloj.Avanzar(TimeSpan.FromMinutes(30)); // 23:30 UTC = 00:30 Madrid: el mismo dia local

        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, madrid).Should().Be(600);
        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, _utc).Should().Be(0, "en UTC todavia es otro dia");
    }

    [Fact]
    public void Evaluar_IndicaCuandoSeReiniciaCadaCuota()
    {
        ContadoresCuotaEstacion c = Nuevos();

        IReadOnlyList<EstadoCuota> estados = c.Evaluar("ana", new CuotasOperador(TransmisionMinutosDia: 10, TransmisionMinutosSemana: 60, TransmisionMinutosMes: 120), _utc);

        estados.Single(e => e.Periodo == PeriodoCuota.Dia).ReinicioEn.Should().Be(new DateTimeOffset(2026, 11, 26, 0, 0, 0, TimeSpan.Zero));
        estados.Single(e => e.Periodo == PeriodoCuota.Semana).ReinicioEn.Should().Be(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero));
        estados.Single(e => e.Periodo == PeriodoCuota.Mes).ReinicioEn.Should().Be(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Avisos_Al80YAl100_CadaUnoUnaSolaVez()
    {
        ContadoresCuotaEstacion c = Nuevos();
        CuotasOperador cuotas = new(TransmisionMinutosDia: 10);

        c.SumarTransmision("ana", TimeSpan.FromMinutes(7), _utc);
        c.AvisosPendientes("ana", cuotas, _utc).Should().BeEmpty();

        c.SumarTransmision("ana", TimeSpan.FromMinutes(1), _utc);
        IReadOnlyList<AvisoCuota> a80 = c.AvisosPendientes("ana", cuotas, _utc);
        c.AvisosPendientes("ana", cuotas, _utc).Should().BeEmpty("no se repite");

        c.SumarTransmision("ana", TimeSpan.FromMinutes(2), _utc);
        IReadOnlyList<AvisoCuota> a100 = c.AvisosPendientes("ana", cuotas, _utc);
        c.AvisosPendientes("ana", cuotas, _utc).Should().BeEmpty();

        a80.Should().ContainSingle().Which.Agotada.Should().BeFalse();
        a100.Should().ContainSingle().Which.Agotada.Should().BeTrue();
    }

    [Fact]
    public void Avisos_SeVuelvenAEmitirEnElPeriodoSiguiente()
    {
        ContadoresCuotaEstacion c = Nuevos();
        CuotasOperador cuotas = new(TransmisionMinutosDia: 10);
        c.SumarTransmision("ana", TimeSpan.FromMinutes(10), _utc);
        c.AvisosPendientes("ana", cuotas, _utc).Should().NotBeEmpty();

        _reloj.Avanzar(TimeSpan.FromDays(1));
        c.SumarTransmision("ana", TimeSpan.FromMinutes(10), _utc);

        c.AvisosPendientes("ana", cuotas, _utc).Should().NotBeEmpty();
    }

    [Fact]
    public void Sesiones_SeContabilizanPorDia()
    {
        ContadoresCuotaEstacion c = Nuevos();
        CuotasOperador cuotas = new(SesionesDia: 2);

        c.RegistrarSesion("ana", _utc);
        c.RegistrarSesion("ana", _utc);

        c.PrimeraAgotada("ana", cuotas, _utc)!.Tipo.Should().Be(TipoCuota.Sesiones);
        _reloj.Avanzar(TimeSpan.FromDays(1));
        c.PrimeraAgotada("ana", cuotas, _utc).Should().BeNull();
    }

    [Fact]
    public void Conexion_SeSumaYAgotaLaCuota()
    {
        ContadoresCuotaEstacion c = Nuevos();
        c.SumarConexion("ana", TimeSpan.FromMinutes(30), _utc);

        c.PrimeraAgotada("ana", new CuotasOperador(ConexionMinutosDia: 30), _utc)!.Tipo.Should().Be(TipoCuota.Conexion);
    }

    [Fact]
    public void Personas_NoSeMezclan()
    {
        ContadoresCuotaEstacion c = Nuevos();

        c.SumarTransmision("ana", TimeSpan.FromHours(1), _utc);

        c.SegundosTransmitidos("beto", PeriodoCuota.Dia, _utc).Should().Be(0);
    }

    [Fact]
    public void Persistencia_ElConsumoSobreviveAUnReinicio()
    {
        string ruta = Path.Combine(Path.GetTempPath(), "ra-cont-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Nuevos(ruta).SumarTransmision("ana", TimeSpan.FromMinutes(4), _utc);

            Nuevos(ruta).SegundosTransmitidos("ana", PeriodoCuota.Dia, _utc).Should().Be(240);
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    [Fact]
    public void Persistencia_ArchivoDanado_EmpiezaDeCeroSinLanzar()
    {
        string ruta = Path.Combine(Path.GetTempPath(), "ra-cont-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(ruta, "no es json");

            Nuevos(ruta).SegundosTransmitidos("ana", PeriodoCuota.Dia, _utc).Should().Be(0);
        }
        finally
        {
            File.Delete(ruta);
        }
    }

    [Fact]
    public void Transmision_DuracionNegativaOCero_NoCambiaNada()
    {
        ContadoresCuotaEstacion c = Nuevos();

        c.SumarTransmision("ana", TimeSpan.Zero, _utc);
        c.SumarTransmision("ana", TimeSpan.FromSeconds(-5), _utc);

        c.SegundosTransmitidos("ana", PeriodoCuota.Dia, _utc).Should().Be(0);
    }
}
