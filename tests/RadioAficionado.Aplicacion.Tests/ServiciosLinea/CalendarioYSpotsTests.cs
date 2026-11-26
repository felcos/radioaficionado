using FluentAssertions;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Contests;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.Tests.ServiciosLinea;

/// <summary>Calendario de concursos: filtros, favoritos, recordatorios, exportacion en UTC y ultima copia.</summary>
public sealed class CalendarioConcursosTests
{
    private sealed class CalendarioFalso : IClienteCalendarioConcursos
    {
        public Func<RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>> Respuesta { get; set; } = () => RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>.Sin(ResultadoFuente.SinRespuesta);

        public int Llamadas { get; private set; }

        public Task<RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>> ObtenerAsync(CancellationToken ct = default)
        {
            Llamadas++;
            return Task.FromResult(Respuesta());
        }
    }

    private static EntradaCalendarioConcurso Concurso(string id, string nombre, DateTimeOffset inicio, int horas = 24, string[]? modos = null, string[]? bandas = null) =>
        new(id, nombre, inicio, inicio.AddHours(horas), bandas ?? [], modos ?? [], "https://example.test/reglas", "WA7BNM Contest Calendar", inicio, null);

    private static (ServicioCalendarioConcursos Servicio, CalendarioFalso Fuente, BancoServiciosLinea Banco, CopiaMemoria<List<EntradaCalendarioConcurso>> Copia) Crear(params EntradaCalendarioConcurso[] entradas)
    {
        BancoServiciosLinea b = new([]);
        b.Config.Actual.Activar(FuenteServicioLinea.Calendario, true);
        CalendarioFalso f = new() { Respuesta = () => new RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>(ResultadoFuente.Ok, entradas) };
        CopiaMemoria<List<EntradaCalendarioConcurso>> copia = new();
        return (new ServicioCalendarioConcursos([f], copia, new CopiaMemoria<List<string>>(), b.Ejecutor, b.Config, b.Reloj), f, b, copia);
    }

    [Fact]
    public async Task Listar_ConConcursos_MuestraLosDeLosProximos60DiasOrdenadosPorInicio()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        (ServicioCalendarioConcursos s, _, _, _) = Crear(
            Concurso("b", "B", hoy.AddDays(10)),
            Concurso("a", "A", hoy.AddDays(2)),
            Concurso("lejos", "Lejos", hoy.AddDays(90)),
            Concurso("pasado", "Pasado", hoy.AddDays(-5), 24));
        await s.ActualizarAsync(true);

        // Act
        IReadOnlyList<EntradaCalendarioConcurso> lista = s.Listar();

        // Assert
        lista.Select(c => c.Id).Should().Equal("a", "b");
    }

    [Fact]
    public async Task Listar_ConFiltroDeModoYBanda_SoloDevuelveLosQueCoinciden()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        (ServicioCalendarioConcursos s, _, _, _) = Crear(
            Concurso("cw", "CW", hoy.AddDays(1), 24, ["CW"], ["20m", "40m"]),
            Concurso("ssb", "SSB", hoy.AddDays(1), 24, ["SSB"], ["20m"]));
        await s.ActualizarAsync(true);

        // Assert
        s.Listar(new FiltroCalendario(Modo: "cw")).Select(c => c.Id).Should().Equal("cw");
        s.Listar(new FiltroCalendario(Banda: "40m")).Select(c => c.Id).Should().Equal("cw");
        s.Listar(new FiltroCalendario(Modo: "SSB", Banda: "20m")).Select(c => c.Id).Should().Equal("ssb");
    }

    [Fact]
    public async Task Actualizar_ConFuenteCaida_MuestraLaUltimaCopiaConSuFecha()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        (ServicioCalendarioConcursos s, CalendarioFalso f, BancoServiciosLinea b, _) = Crear(Concurso("a", "A", hoy.AddDays(2)));
        await s.ActualizarAsync(true);
        f.Respuesta = () => RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>.Sin(ResultadoFuente.SinRespuesta, "sin_conexion");
        b.Reloj.Avanzar(TimeSpan.FromHours(13));

        // Act
        EstadoCalendario e = await s.ActualizarAsync(true);

        // Assert
        e.DeCopia.Should().BeTrue();
        e.ObtenidoEn.Should().Be(hoy);
        e.Motivo.Should().Be("sin_conexion");
        s.Listar().Should().ContainSingle();
    }

    [Fact]
    public async Task Cargar_AlReiniciar_RecuperaLaCopiaDeDisco()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        (ServicioCalendarioConcursos s, _, BancoServiciosLinea b, CopiaMemoria<List<EntradaCalendarioConcurso>> copia) = Crear(Concurso("a", "A", hoy.AddDays(2)));
        await s.ActualizarAsync(true);
        ServicioCalendarioConcursos nuevo = new([new CalendarioFalso()], copia, new CopiaMemoria<List<string>>(), b.Ejecutor, b.Config, b.Reloj);

        // Act
        await nuevo.CargarAsync();

        // Assert
        nuevo.Listar().Should().ContainSingle();
        nuevo.Estado().DeCopia.Should().BeTrue();
    }

    [Fact]
    public async Task Actualizar_SinForzarAntesDeDoceHoras_NoVuelveAConsultar()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        (ServicioCalendarioConcursos s, CalendarioFalso f, BancoServiciosLinea b, _) = Crear(Concurso("a", "A", hoy.AddDays(2)));
        await s.ActualizarAsync(false);
        b.Reloj.Avanzar(TimeSpan.FromHours(6));

        // Act
        await s.ActualizarAsync(false);
        b.Reloj.Avanzar(TimeSpan.FromHours(7));
        await s.ActualizarAsync(false);

        // Assert
        f.Llamadas.Should().Be(2);
    }

    [Fact]
    public async Task Actualizar_ConFuenteDesactivada_NoHacePeticiones()
    {
        // Arrange
        BancoServiciosLinea b = new([]);
        CalendarioFalso f = new();
        ServicioCalendarioConcursos s = new([f], new CopiaMemoria<List<EntradaCalendarioConcurso>>(), new CopiaMemoria<List<string>>(), b.Ejecutor, b.Config, b.Reloj);

        // Act
        await s.ActualizarAsync(true);

        // Assert
        f.Llamadas.Should().Be(0);
    }

    [Fact]
    public async Task Recordatorios_ConFavoritoDentroDe24Y1Horas_SeLanzanUnaSolaVezPorPlazo()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        (ServicioCalendarioConcursos s, _, BancoServiciosLinea b, _) = Crear(Concurso("a", "A", hoy.AddHours(30)));
        await s.ActualizarAsync(true);
        await s.MarcarFavoritoAsync("a", true);

        // Act
        IReadOnlyList<RecordatorioConcurso> aunLejos = s.ObtenerRecordatorios();
        b.Reloj.Avanzar(TimeSpan.FromHours(7));
        IReadOnlyList<RecordatorioConcurso> a24 = s.ObtenerRecordatorios();
        IReadOnlyList<RecordatorioConcurso> repetido = s.ObtenerRecordatorios();
        b.Reloj.Avanzar(TimeSpan.FromHours(22));
        IReadOnlyList<RecordatorioConcurso> a1 = s.ObtenerRecordatorios();

        // Assert
        aunLejos.Should().BeEmpty();
        a24.Should().ContainSingle().Which.Plazo.Should().Be(24);
        repetido.Should().BeEmpty();
        a1.Should().ContainSingle().Which.Plazo.Should().Be(1);
    }

    [Fact]
    public async Task Recordatorios_ConConcursoNoFavorito_NoSeLanzan()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        (ServicioCalendarioConcursos s, _, _, _) = Crear(Concurso("a", "A", hoy.AddHours(2)));
        await s.ActualizarAsync(true);

        // Assert
        s.ObtenerRecordatorios().Should().BeEmpty();
    }

    [Fact]
    public async Task Favoritos_AlMarcarYDesmarcar_SePersisten()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        BancoServiciosLinea b = new([]);
        CopiaMemoria<List<string>> favoritos = new();
        ServicioCalendarioConcursos s = new([], new CopiaMemoria<List<EntradaCalendarioConcurso>>(), favoritos, b.Ejecutor, b.Config, b.Reloj);

        // Act
        await s.MarcarFavoritoAsync("x", true);
        await s.MarcarFavoritoAsync("y", true);
        await s.MarcarFavoritoAsync("x", false);

        // Assert
        (await favoritos.CargarAsync())!.Value.Datos.Should().Equal("y");
        hoy.Should().BeAfter(DateTimeOffset.MinValue);
    }

    [Fact]
    public async Task Exportar_GeneraIcalendarioConLasHorasEnUtc()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        (ServicioCalendarioConcursos s, _, _, _) = Crear(Concurso("a", "CQ WW CW; prueba, ok", new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero), 48));
        await s.ActualizarAsync(true);

        // Act
        string ics = s.Exportar();

        // Assert
        ics.Should().StartWith("BEGIN:VCALENDAR\r\n");
        ics.Should().Contain("DTSTART:20261128T000000Z").And.Contain("DTEND:20261130T000000Z");
        ics.Should().Contain("SUMMARY:CQ WW CW\\; prueba\\, ok");
        ics.Should().Contain("URL:https://example.test/reglas");
        ics.Should().Contain("Fuente: WA7BNM Contest Calendar");
        ics.TrimEnd().Should().EndWith("END:VCALENDAR");
        hoy.Should().BeBefore(DateTimeOffset.MaxValue);
    }

    [Fact]
    public void GeneradorIcalendario_ConLineaLarga_LaPliegaA75Octetos()
    {
        // Arrange
        EntradaCalendarioConcurso e = Concurso("a", new string('x', 200), new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero));

        // Act
        string ics = GeneradorIcalendario.Generar([e], DateTimeOffset.UnixEpoch);

        // Assert
        ics.Split("\r\n").Should().OnlyContain(l => System.Text.Encoding.UTF8.GetByteCount(l) <= 75);
    }

    [Theory]
    [InlineData("CQ WW SSB Contest", TipoContest.CqWw)]
    [InlineData("CQ WW RTTY Contest", TipoContest.CqWwRtty)]
    [InlineData("CQ WPX CW Contest", TipoContest.CqWpx)]
    [InlineData("ARRL International DX Contest, CW", TipoContest.ArrlDx)]
    [InlineData("ARRL Field Day", TipoContest.ArrlFieldDay)]
    [InlineData("IARU HF World Championship", TipoContest.IaruHf)]
    [InlineData("WAE DX Contest, CW", TipoContest.WaeEurope)]
    [InlineData("All Asian DX Contest", TipoContest.AllAsian)]
    public void Mapear_ConConcursoSoportado_DevuelveSuTipoParaElModoConcurso(string nombre, TipoContest esperado)
    {
        MapeadorConcursos.Mapear(nombre).Should().Be(esperado);
    }

    [Fact]
    public void Mapear_ConConcursoNoSoportado_DevuelveNulo()
    {
        MapeadorConcursos.Mapear("Concurso local de pruebas").Should().BeNull();
    }

    [Fact]
    public async Task Actualizar_ConConcursoSoportado_OfreceAbrirloEnElModoConcurso()
    {
        // Arrange
        DateTimeOffset hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        (ServicioCalendarioConcursos s, _, _, _) = Crear(Concurso("a", "CQ WW CW Contest", hoy.AddDays(2)));

        // Act
        await s.ActualizarAsync(true);

        // Assert
        s.Listar().Single().TipoModoConcurso.Should().Be(TipoContest.CqWw);
    }
}

/// <summary>Lista unificada de spots: deduplicacion, 500 entradas, necesidades, rumbo, CSV y ultima copia.</summary>
public sealed class SpotsUnificadosTests
{
    private sealed class FuenteSpotsFalsa : IFuenteSpotsActivaciones
    {
        public FuenteSpotsFalsa(OrigenSpot programa)
        {
            Programa = programa;
        }

        public OrigenSpot Programa { get; }

        public Func<RespuestaFuente<IReadOnlyList<SpotActivacion>>> Respuesta { get; set; } = () => RespuestaFuente<IReadOnlyList<SpotActivacion>>.Sin(ResultadoFuente.SinRespuesta);

        public int Llamadas { get; private set; }

        public Task<RespuestaFuente<IReadOnlyList<SpotActivacion>>> ObtenerAsync(CancellationToken ct = default)
        {
            Llamadas++;
            return Task.FromResult(Respuesta());
        }
    }

    private static readonly DateTimeOffset _t = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static (ServicioSpotsUnificados Servicio, BancoServiciosLinea Banco, CopiaMemoria<List<SpotUnificado>> Copia) Crear(params IFuenteSpotsActivaciones[] fuentes)
    {
        BancoServiciosLinea b = new([]);
        b.Config.Actual.Activar(FuenteServicioLinea.Pota, true);
        b.Config.Actual.Activar(FuenteServicioLinea.Sota, true);
        CopiaMemoria<List<SpotUnificado>> copia = new();
        return (new ServicioSpotsUnificados(fuentes, b.Ejecutor, copia, b.Reloj), b, copia);
    }

    private static SpotActivacion Pota(string activador, long hz = 14_074_000, string referencia = "K-0039", DateTimeOffset? hora = null) =>
        new(OrigenSpot.Pota, referencia, activador, hz, "FT8", hora ?? _t, "Parque de prueba", "FN31", null);

    [Fact]
    public void Ingestar_ConElMismoIndicativoPorClusterYPota_MuestraUnaSolaEntradaConAmbasFuentes()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();

        // Act
        s.IngestarCluster("W1AW", 14_074_300, "FT8 CQ", _t);
        s.IngestarActivaciones([Pota("W1AW")]);

        // Assert
        SpotUnificado spot = s.Listar().Should().ContainSingle().Subject;
        spot.Origenes.Should().BeEquivalentTo([OrigenSpot.Cluster, OrigenSpot.Pota]);
        spot.Referencia.Should().Be("K-0039");
    }

    [Fact]
    public void Ingestar_ConMasDeDiezMinutosOMasDeUnKiloherzio_NoLosFusiona()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();

        // Act
        s.IngestarCluster("W1AW", 14_074_000, "FT8", _t);
        s.IngestarCluster("W1AW", 14_074_000, "FT8", _t.AddMinutes(11));
        s.IngestarCluster("W1AW", 14_080_000, "FT8", _t.AddMinutes(11));

        // Assert
        s.Listar().Should().HaveCount(3);
    }

    [Fact]
    public void Ingestar_ConMasDe500Entradas_DescartaLasMasAntiguas()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();

        // Act
        for (int i = 0; i < 520; i++)
        {
            s.IngestarCluster("EA" + (i % 9 + 1) + "A" + (char)('A' + (i / 26 % 26)) + (char)('A' + (i % 26)), 7_000_000 + (i * 5000L), "CW", _t.AddSeconds(i));
        }

        // Assert
        IReadOnlyList<SpotUnificado> lista = s.Listar();
        lista.Should().HaveCount(ServicioSpotsUnificados.Maximo);
        lista.Min(x => x.Hora).Should().Be(_t.AddSeconds(20));
    }

    [Fact]
    public void Listar_ConParqueNoTrabajado_LoMarcaComoNuevoYSiEstaTrabajadoNo()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();
        Guid qso = Guid.NewGuid();
        s.EstablecerContexto(new ContextoNecesidadesDesdeContactos([new ContactoPremio(qso, "W1AW", _t.AddDays(-1), "20m", "FT8", new Dictionary<TipoReferenciaPremio, string> { [TipoReferenciaPremio.Pota] = "K-0039" })]));

        // Act
        s.IngestarActivaciones([Pota("W2XYZ", referencia: "K-0039"), Pota("W3ABC", 7_074_000, "K-0100")]);

        // Assert
        IReadOnlyList<SpotUnificado> lista = s.Listar();
        lista.Single(x => x.Indicativo == "W2XYZ").Necesidades.Should().NotContain(NecesidadSpot.ParqueNuevo);
        lista.Single(x => x.Indicativo == "W3ABC").Necesidades.Should().Contain(NecesidadSpot.ParqueNuevo);
    }

    [Fact]
    public void Listar_ConEntidadTrabajadaEnOtraBanda_MarcaBandaNueva()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();
        s.EstablecerContexto(new ContextoNecesidadesDesdeContactos([new ContactoPremio(Guid.NewGuid(), "JA1YXP", _t.AddDays(-1), "20m", "FT8", new Dictionary<TipoReferenciaPremio, string>())]));

        // Act
        s.IngestarCluster("JA1ABC", 7_030_000, "CW", _t);
        s.IngestarCluster("JA2ABC", 14_030_000, "CW", _t);

        // Assert
        IReadOnlyList<SpotUnificado> lista = s.Listar();
        lista.Single(x => x.Indicativo == "JA1ABC").Necesidades.Should().Contain(NecesidadSpot.BandaNueva).And.NotContain(NecesidadSpot.EntidadNueva);
        lista.Single(x => x.Indicativo == "JA2ABC").Necesidades.Should().NotContain(NecesidadSpot.EntidadNueva).And.NotContain(NecesidadSpot.BandaNueva);
    }

    [Fact]
    public void Listar_ConComentarioConIslaNoTrabajada_MarcaIslaNueva()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();

        // Act
        s.IngestarCluster("EA6ABC", 14_200_000, "IOTA EU-004 SSB", _t);

        // Assert
        s.Listar().Single().Necesidades.Should().Contain(NecesidadSpot.IslaNueva);
    }

    [Fact]
    public void Listar_ConCuadriculaPropia_MuestraDistanciaYRumboSinMoverRotor()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();
        s.EstablecerCuadriculaPropia("IN80");

        // Act
        s.IngestarActivaciones([Pota("W1AW")]);

        // Assert
        SpotUnificado spot = s.Listar().Single();
        spot.DistanciaKm.Should().BeInRange(5000, 5800);
        spot.RumboGrados.Should().BeInRange(270, 310);
    }

    [Fact]
    public void Listar_SinCuadriculaPropia_NoCalculaDistancia()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();

        // Act
        s.IngestarActivaciones([Pota("W1AW")]);

        // Assert
        s.Listar().Single().DistanciaKm.Should().BeNull();
    }

    [Fact]
    public void Listar_ConFiltros_AplicaOrigenBandaModoDistanciaYNuevos()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();
        s.EstablecerCuadriculaPropia("IN80");
        s.IngestarCluster("EA1AAA", 7_030_000, "CW", _t);
        s.IngestarCluster("JA1AAA", 14_074_000, "FT8", _t);
        s.IngestarActivaciones([Pota("W1AW", 14_074_000)]);

        // Assert
        s.Listar(new FiltroSpots(Origenes: [OrigenSpot.Pota])).Select(x => x.Indicativo).Should().Equal("W1AW");
        s.Listar(new FiltroSpots(Banda: "40m")).Select(x => x.Indicativo).Should().Equal("EA1AAA");
        s.Listar(new FiltroSpots(Modo: "ft8")).Should().HaveCount(2);
        s.Listar(new FiltroSpots(DistanciaMaximaKm: 2000)).Select(x => x.Indicativo).Should().Contain("EA1AAA").And.NotContain("JA1AAA");
        s.Listar(new FiltroSpots(Texto: "k-0039")).Should().ContainSingle();
    }

    [Fact]
    public async Task Actualizar_ConFuentesCorrectas_IncorporaSpotsYGuardaLaCopia()
    {
        // Arrange
        FuenteSpotsFalsa pota = new(OrigenSpot.Pota) { Respuesta = () => new RespuestaFuente<IReadOnlyList<SpotActivacion>>(ResultadoFuente.Ok, [Pota("W1AW")]) };
        (ServicioSpotsUnificados s, BancoServiciosLinea b, CopiaMemoria<List<SpotUnificado>> copia) = Crear(pota);

        // Act
        EstadoSpots e = await s.ActualizarAsync();

        // Assert
        e.DeCopia.Should().BeFalse();
        e.ActualizadoEn.Should().Be(b.Reloj.GetUtcNow());
        (await copia.CargarAsync())!.Value.Datos.Should().ContainSingle();
    }

    [Fact]
    public async Task Actualizar_SinRed_MuestraLaUltimaCopiaConSuHora()
    {
        // Arrange
        FuenteSpotsFalsa pota = new(OrigenSpot.Pota) { Respuesta = () => new RespuestaFuente<IReadOnlyList<SpotActivacion>>(ResultadoFuente.Ok, [Pota("W1AW")]) };
        (ServicioSpotsUnificados s, BancoServiciosLinea b, CopiaMemoria<List<SpotUnificado>> copia) = Crear(pota);
        await s.ActualizarAsync();
        DateTimeOffset guardado = b.Reloj.GetUtcNow();
        ServicioSpotsUnificados reinicio = new([new FuenteSpotsFalsa(OrigenSpot.Pota)], b.Ejecutor, copia, b.Reloj);
        b.Reloj.Avanzar(TimeSpan.FromMinutes(5));

        // Act
        EstadoSpots e = await reinicio.ActualizarAsync();

        // Assert
        e.DeCopia.Should().BeTrue();
        e.ActualizadoEn.Should().Be(guardado);
        reinicio.Listar().Should().ContainSingle();
    }

    [Fact]
    public async Task Actualizar_ConFuenteDesactivada_NoHacePeticiones()
    {
        // Arrange
        BancoServiciosLinea b = new([]);
        FuenteSpotsFalsa pota = new(OrigenSpot.Pota);
        ServicioSpotsUnificados s = new([pota], b.Ejecutor, new CopiaMemoria<List<SpotUnificado>>(), b.Reloj);

        // Act
        await s.ActualizarAsync();

        // Assert
        pota.Llamadas.Should().Be(0);
    }

    [Fact]
    public void Ingestar_ConSpot_DisparaElEventoParaLasAlertas()
    {
        // Arrange
        (ServicioSpotsUnificados s, _, _) = Crear();
        List<SpotUnificado> recibidos = [];
        s.SpotRecibido += (_, x) => recibidos.Add(x);

        // Act
        s.IngestarCluster("W1AW", 14_074_000, "FT8", _t);

        // Assert
        recibidos.Should().ContainSingle();
    }

    [Fact]
    public void Purgar_QuitaLosSpotsMasAntiguosQueLaEdadIndicada()
    {
        // Arrange
        (ServicioSpotsUnificados s, BancoServiciosLinea b, _) = Crear();
        s.IngestarCluster("W1AW", 14_074_000, "FT8", _t.AddHours(-3));
        s.IngestarCluster("W2AW", 14_075_000, "FT8", _t.AddMinutes(-5));

        // Act
        int n = s.Purgar(TimeSpan.FromHours(1));

        // Assert
        n.Should().Be(1);
        s.Listar().Select(x => x.Indicativo).Should().Equal("W2AW");
        b.Reloj.GetUtcNow().Should().Be(_t);
    }

    [Fact]
    public void ExportarCsv_ConSpotsFiltrados_GeneraColumnasYProtegeFormulas()
    {
        // Arrange
        SpotUnificado normal = new("W1AW", 14_074_300, "FT8", _t, [OrigenSpot.Cluster, OrigenSpot.Pota], "K-0039", "Parque, con coma", null, null, 5400, 290, [NecesidadSpot.ParqueNuevo], "20m");
        SpotUnificado peligroso = new("=CMD()", 7_000_000, "CW", _t, [OrigenSpot.Cluster], null, "+SUMA(1)", null, null, null, null, [], "40m");

        // Act
        string csv = ExportadorSpotsCsv.Generar([normal, peligroso]);

        // Assert
        string[] lineas = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lineas[0].Should().Be(string.Join(',', ExportadorSpotsCsv.Columnas));
        lineas[1].Should().Contain("W1AW,14074.3,20m,FT8,Cluster+Pota,K-0039,\"Parque, con coma\",5400,290,ParqueNuevo");
        lineas[2].Should().StartWith("2026-11-26 12:00:00,'=CMD()");
        lineas[2].Should().Contain("'+SUMA(1)");
    }
}
