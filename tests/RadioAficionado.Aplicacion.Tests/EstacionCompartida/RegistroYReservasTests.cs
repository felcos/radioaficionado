using FluentAssertions;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Estaciones;
using Xunit;

namespace RadioAficionado.Aplicacion.Tests.Estaciones;

public class RegistroActividadTests
{
    private static EventoActividad Evento(string? usuario, int segundos = 0, TipoEventoEstacion tipo = TipoEventoEstacion.OrdenAceptada, IReadOnlyDictionary<string, string>? detalle = null)
        => new(tipo, usuario, new DateTimeOffset(2026, 11, 25, 12, 0, segundos, TimeSpan.Zero), "20m", "FT8", 14_074_000, 25m, null, detalle);

    [Fact]
    public async Task Anotar_VariasEntradas_FormanUnaCadenaIntegra()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();

        for (int i = 0; i < 30; i++)
        {
            await registro.AnotarAsync(estacion, Evento("u" + (i % 3), i));
        }

        (await registro.VerificarIntegridadAsync(estacion)).Integra.Should().BeTrue();
    }

    [Fact]
    public async Task Anotar_200TareasConcurrentes_LaCadenaNoSeBifurca()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();

        await Task.WhenAll(Enumerable.Range(0, 200).Select(i => Task.Run(() => registro.AnotarAsync(estacion, Evento("u" + i, i % 50)))));

        ResultadoVerificacionRegistro r = await registro.VerificarIntegridadAsync(estacion);
        r.Integra.Should().BeTrue();
        r.EntradasComprobadas.Should().Be(200);
    }

    [Fact]
    public async Task Verificar_UnaEntradaModificada_SeDetectaEnElCienPorCien()
    {
        for (int i = 0; i < 20; i++)
        {
            RepositorioEstacionMemoria repo = new();
            ServicioRegistroActividad registro = new(repo);
            Guid estacion = Guid.NewGuid();
            for (int j = 0; j < 20; j++)
            {
                await registro.AnotarAsync(estacion, Evento("u", j));
            }

            repo.RegistroCrudo[i].PotenciaW = 999;

            (await registro.VerificarIntegridadAsync(estacion)).Integra.Should().BeFalse();
        }
    }

    [Fact]
    public async Task Verificar_UnaEntradaBorrada_SeDetecta()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();
        for (int j = 0; j < 10; j++)
        {
            await registro.AnotarAsync(estacion, Evento("u", j));
        }

        repo.RegistroCrudo.RemoveAt(4);

        (await registro.VerificarIntegridadAsync(estacion)).Integra.Should().BeFalse();
    }

    [Fact]
    public async Task Consultar_UnMiembroSoloVeSuActividad()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();
        await registro.AnotarAsync(estacion, Evento("ana", 1));
        await registro.AnotarAsync(estacion, Evento("beto", 2));
        await registro.AnotarAsync(estacion, Evento("ana", 3));

        IReadOnlyList<EntradaRegistroEstacion> vistaAna = await registro.ConsultarAsync(estacion, "ana", false, filtroUsuarioId: "beto");

        vistaAna.Should().HaveCount(2).And.OnlyContain(e => e.UsuarioId == "ana");
    }

    [Fact]
    public async Task Consultar_ElPropietarioVeTodoYPuedeFiltrar()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();
        await registro.AnotarAsync(estacion, Evento("ana", 1));
        await registro.AnotarAsync(estacion, Evento("beto", 2));

        (await registro.ConsultarAsync(estacion, "dueno", true)).Should().HaveCount(2);
        (await registro.ConsultarAsync(estacion, "dueno", true, filtroUsuarioId: "beto")).Should().ContainSingle();
    }

    [Fact]
    public async Task Consultar_NoVeEntradasDeOtraEstacion()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        await registro.AnotarAsync(Guid.NewGuid(), Evento("ana", 1));

        (await registro.ConsultarAsync(Guid.NewGuid(), "dueno", true)).Should().BeEmpty();
    }

    [Fact]
    public async Task Anotar_DetalleConCodigosOClaves_SeDescartan()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();

        await registro.AnotarAsync(estacion, Evento("ana", 1, detalle: new Dictionary<string, string> { ["codigo"] = "SECRETO123", ["clave_api"] = "abc", ["token"] = "t", ["motivo"] = "ok" }));

        string detalle = (await repo.UltimaEntradaAsync(estacion))!.Detalle;
        detalle.Should().NotContain("SECRETO123").And.NotContain("abc").And.Contain("motivo");
    }

    [Fact]
    public async Task Anotar_DetalleConSaltosDeLinea_SeLimpia()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();

        await registro.AnotarAsync(estacion, Evento("ana", 1, detalle: new Dictionary<string, string> { ["motivo"] = "a\r\nb" }));

        (await repo.UltimaEntradaAsync(estacion))!.Detalle.Should().NotContain("\\r").And.NotContain("\\n");
    }

    [Fact]
    public async Task Retencion_BorraSoloUnPrefijoAntiguoYLaCadenaSigueIntegra()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();
        DateTimeOffset ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
        for (int dia = 0; dia < 10; dia++)
        {
            await registro.AnotarAsync(estacion, new EventoActividad(TipoEventoEstacion.OrdenAceptada, "u", ahora.AddDays(-400 + dia * 40)));
        }

        int borradas = await registro.AplicarRetencionAsync(estacion, 365, ahora);

        borradas.Should().BeGreaterThan(0);
        (await registro.VerificarIntegridadAsync(estacion)).Integra.Should().BeTrue();
        (await repo.ListarRegistroAsync(estacion, null, null, null, null)).Should().Contain(e => e.Tipo == TipoEventoEstacion.RegistroAnonimizado);
    }

    [Fact]
    public async Task Retencion_MenorQue30Dias_Lanza()
    {
        ServicioRegistroActividad registro = new(new RepositorioEstacionMemoria());

        Func<Task> f = () => registro.AplicarRetencionAsync(Guid.NewGuid(), 10, DateTimeOffset.UtcNow);

        await f.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Retencion_NuncaBorraLaUltimaEntrada()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();
        DateTimeOffset ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
        await registro.AnotarAsync(estacion, new EventoActividad(TipoEventoEstacion.OrdenAceptada, "u", ahora.AddDays(-1000)));

        await registro.AplicarRetencionAsync(estacion, 365, ahora);

        (await repo.UltimaEntradaAsync(estacion)).Should().NotBeNull();
    }

    [Fact]
    public async Task Anonimizar_QuitaElUsuarioSinRomperLaCadena()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();
        DateTimeOffset ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
        for (int i = 0; i < 6; i++)
        {
            await registro.AnotarAsync(estacion, new EventoActividad(TipoEventoEstacion.OrdenAceptada, i % 2 == 0 ? "ana" : "beto", ahora.AddDays(-100 + i)));
        }

        int n = await registro.AnonimizarUsuarioAsync("ana", ahora);

        n.Should().Be(3);
        (await repo.ListarRegistroAsync(estacion, "ana", null, null, null)).Should().BeEmpty();
        (await registro.VerificarIntegridadAsync(estacion)).Integra.Should().BeTrue();
    }

    [Fact]
    public async Task Anonimizar_NoToca_LasEntradasMasRecientesQue30Dias()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();
        DateTimeOffset ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
        await registro.AnotarAsync(estacion, new EventoActividad(TipoEventoEstacion.OrdenAceptada, "ana", ahora.AddDays(-5)));

        (await registro.AnonimizarUsuarioAsync("ana", ahora)).Should().Be(0);
    }

    [Theory]
    [InlineData("=1+1", "\"'=1+1\"")]
    [InlineData("+cmd", "\"'+cmd\"")]
    [InlineData("-2", "\"'-2\"")]
    [InlineData("@SUM(A1)", "\"'@SUM(A1)\"")]
    [InlineData("normal", "\"normal\"")]
    [InlineData("con \"comillas\"", "\"con \"\"comillas\"\"\"")]
    public void CampoCsv_ProtegeFormulasYComillas(string entrada, string esperado)
    {
        ServicioRegistroActividad.CampoCsv(entrada).Should().Be(esperado);
    }

    [Fact]
    public async Task ExportarCsv_IncluyeCabeceraUsuarioYHora()
    {
        RepositorioEstacionMemoria repo = new();
        ServicioRegistroActividad registro = new(repo);
        Guid estacion = Guid.NewGuid();
        await registro.AnotarAsync(estacion, Evento("ana", 5, TipoEventoEstacion.TransmisionInicio));

        string csv = ServicioRegistroActividad.ExportarCsv(await repo.ListarRegistroAsync(estacion, null, null, null, null));

        csv.Should().StartWith("fecha_utc;usuario;tipo");
        csv.Should().Contain("2026-11-25T12:00:05Z").And.Contain("ana").And.Contain("TransmisionInicio");
    }
}

public class ReservasTests
{
    private static async Task<EscenarioEstacion> ConMiembroOperadorAsync()
    {
        EscenarioEstacion e = new();
        await e.HabilitadaAsync();
        await e.Servicio.EstablecerModoEstrictoAsync("dueno", false, true);
        await e.MiembroAsync("dueno", "ana", RolEstacion.Invitado);
        await e.MiembroAsync("dueno", "beto", RolEstacion.Invitado);
        return e;
    }

    [Fact]
    public async Task Reservar_FranjaLibre_QuedaConfirmada()
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        DateTimeOffset inicio = e.Reloj.GetUtcNow().AddHours(2);

        ResultadoEstacion<ReservaEstacion> r = await e.Reservas.ReservarAsync("dueno", "ana", inicio, inicio.AddHours(1));

        r.Exito.Should().BeTrue();
        e.Notificador.Politicas.Last().Reservas.Should().ContainSingle(x => x.UsuarioId == "ana");
    }

    [Fact]
    public async Task Reservar_Solapada_SeRechazaIndicandoElConflicto()
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        DateTimeOffset inicio = e.Reloj.GetUtcNow().AddHours(2);
        await e.Reservas.ReservarAsync("dueno", "ana", inicio, inicio.AddHours(1));

        ResultadoEstacion<ReservaEstacion> r = await e.Reservas.ReservarAsync("dueno", "beto", inicio.AddMinutes(30), inicio.AddHours(2));

        r.CodigoHttp.Should().Be(409);
        r.Codigo.Should().Be("reserva_solapada");
        r.Detalle.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Reservar_Contigua_NoEsSolape()
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        DateTimeOffset inicio = e.Reloj.GetUtcNow().AddHours(2);
        await e.Reservas.ReservarAsync("dueno", "ana", inicio, inicio.AddHours(1));

        (await e.Reservas.ReservarAsync("dueno", "beto", inicio.AddHours(1), inicio.AddHours(2))).Exito.Should().BeTrue();
    }

    [Fact]
    public async Task Reservar_SoloEscucha_SeRechaza()
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        await e.MiembroAsync("dueno", "oyente", RolEstacion.SoloEscucha);
        DateTimeOffset inicio = e.Reloj.GetUtcNow().AddHours(2);

        (await e.Reservas.ReservarAsync("dueno", "oyente", inicio, inicio.AddHours(1))).CodigoHttp.Should().Be(403);
    }

    [Fact]
    public async Task Reservar_NoMiembro_Da404()
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        DateTimeOffset inicio = e.Reloj.GetUtcNow().AddHours(2);

        (await e.Reservas.ReservarAsync("dueno", "intruso", inicio, inicio.AddHours(1))).CodigoHttp.Should().Be(404);
    }

    [Theory]
    [InlineData(-5, 30)]
    [InlineData(60, -10)]
    [InlineData(60, 600)]
    public async Task Reservar_FechasInvalidas_Da400(int minutosInicio, int minutosDuracion)
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        DateTimeOffset inicio = e.Reloj.GetUtcNow().AddMinutes(minutosInicio);

        (await e.Reservas.ReservarAsync("dueno", "ana", inicio, inicio.AddMinutes(minutosDuracion))).CodigoHttp.Should().Be(400);
    }

    [Fact]
    public async Task Cancelar_ElMiembroSoloPuedeCancelarLasSuyas()
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        DateTimeOffset inicio = e.Reloj.GetUtcNow().AddHours(2);
        ReservaEstacion deAna = (await e.Reservas.ReservarAsync("dueno", "ana", inicio, inicio.AddHours(1))).Valor!;

        (await e.Reservas.CancelarAsync("dueno", "beto", deAna.Id)).CodigoHttp.Should().Be(404);
        (await e.Reservas.CancelarAsync("dueno", "ana", deAna.Id)).Exito.Should().BeTrue();
    }

    [Fact]
    public async Task Listar_ElMiembroVeSusReservasYElPropietarioTodas()
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        DateTimeOffset inicio = e.Reloj.GetUtcNow().AddHours(2);
        await e.Reservas.ReservarAsync("dueno", "ana", inicio, inicio.AddHours(1));
        await e.Reservas.ReservarAsync("dueno", "beto", inicio.AddHours(2), inicio.AddHours(3));

        (await e.Reservas.ListarAsync("dueno", "ana")).Should().ContainSingle();
        (await e.Reservas.ListarAsync("dueno", "dueno")).Should().HaveCount(2);
    }

    [Fact]
    public async Task Reservar_100IntentosConcurrentesALaMismaFranja_SoloUnoLaConsigue()
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        DateTimeOffset inicio = e.Reloj.GetUtcNow().AddHours(2);

        ResultadoEstacion<ReservaEstacion>[] r = await Task.WhenAll(Enumerable.Range(0, 100).Select(i =>
            Task.Run(() => e.Reservas.ReservarAsync("dueno", i % 2 == 0 ? "ana" : "beto", inicio, inicio.AddHours(1)))));

        r.Count(x => x.Exito).Should().Be(1);
    }

    [Fact]
    public async Task ProximasAAvisar_DevuelveLasQueEmpiezanEnLaVentana()
    {
        EscenarioEstacion e = await ConMiembroOperadorAsync();
        DateTimeOffset ahora = e.Reloj.GetUtcNow();
        ReservaEstacion pronto = (await e.Reservas.ReservarAsync("dueno", "ana", ahora.AddMinutes(10), ahora.AddMinutes(40))).Valor!;
        await e.Reservas.ReservarAsync("dueno", "beto", ahora.AddHours(3), ahora.AddHours(4));

        IReadOnlyList<ReservaEstacion> r = await e.Reservas.ProximasAAvisarAsync(pronto.EstacionId, TimeSpan.FromMinutes(15));

        r.Should().ContainSingle(x => x.UsuarioId == "ana");
    }
}
