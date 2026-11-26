using FluentAssertions;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Alertas;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.Tests.ServiciosLinea;

/// <summary>Motor de premios declarativo: al menos 30 casos por premio (IOTA, WPX, Marathon, POTA y SOTA).</summary>
public sealed class MotorPremiosTests
{
    private static readonly DateTimeOffset _hoy = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static MotorPremios Motor(params DefinicionPremio[] d) => new(d, new RelojManualServiciosLinea(_hoy));

    private static DefinicionPremio Def(string id, string elemento, bool anual = false, params int[] umbrales) =>
        new() { Id = id, Nombre = id, Elemento = elemento, Umbrales = umbrales.ToList(), AnioNatural = anual, Verificada = false, UrlReglas = "https://example.test/reglas" };

    private static ContactoPremio Contacto(string indicativo, DateTimeOffset? fecha = null, string? banda = "20m", string modo = "CW", params (TipoReferenciaPremio Tipo, string Valor)[] refs) =>
        new(Guid.NewGuid(), indicativo, fecha ?? _hoy.AddDays(-1), banda, modo, refs.ToDictionary(r => r.Tipo, r => r.Valor));

    /// <summary>30 escenarios: n elementos trabajados distintos, de los que los primeros c estan confirmados, con repeticiones.</summary>
    public static IEnumerable<object[]> Escenarios() => Enumerable.Range(1, 30).Select(n => new object[] { n, n / 3 });

    [Theory]
    [MemberData(nameof(Escenarios))]
    public void Iota_ConIslasDistintasRepetidasYConfirmadas_CuentaTrabajadosYConfirmadosPorSeparado(int n, int confirmadas)
    {
        // Arrange
        List<ContactoPremio> contactos = [];
        for (int i = 0; i < n; i++)
        {
            string iota = "EU-" + (i + 1).ToString("000");
            contactos.Add(Contacto("EA4A" + (char)('A' + i), refs: (TipoReferenciaPremio.Iota, iota)));
            contactos.Add(Contacto("EA5A" + (char)('A' + i), refs: (TipoReferenciaPremio.Iota, iota)));
        }

        HashSet<Guid> conf = contactos.Where((_, i) => i < confirmadas * 2).Select(c => c.QsoId).ToHashSet();

        // Act
        ProgresoPremio p = Motor(Def("iota", "iota", false, 10, 20)).Calcular("iota", contactos, conf)!;

        // Assert
        p.Trabajados.Should().Be(n);
        p.Confirmados.Should().Be(confirmadas);
        p.Umbrales.Single(u => u.Valor == 10).Trabajado.Should().Be(n >= 10);
        p.Umbrales.Single(u => u.Valor == 20).Confirmado.Should().BeFalse();
        p.Verificada.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Escenarios))]
    public void Pota_ConParquesDistintos_CuentaCazados(int n, int confirmadas)
    {
        // Arrange
        List<ContactoPremio> contactos = Enumerable.Range(1, n).Select(i => Contacto("W1A" + (char)('A' + (i % 26)), refs: (TipoReferenciaPremio.Pota, "K-" + i.ToString("0000")))).ToList();
        HashSet<Guid> conf = contactos.Take(confirmadas).Select(c => c.QsoId).ToHashSet();

        // Act
        ProgresoPremio p = Motor(Def("pota", "pota")).Calcular("pota", contactos, conf)!;

        // Assert
        p.Trabajados.Should().Be(n);
        p.Confirmados.Should().Be(confirmadas);
        p.ElementosTrabajados.Should().OnlyContain(x => x.StartsWith("K-", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Escenarios))]
    public void Sota_ConCumbresDistintas_CuentaCazadas(int n, int confirmadas)
    {
        // Arrange
        List<ContactoPremio> contactos = Enumerable.Range(1, n).Select(i => Contacto("G4A" + (char)('A' + (i % 26)), refs: (TipoReferenciaPremio.Sota, "G/LD-" + i.ToString("000")))).ToList();
        HashSet<Guid> conf = contactos.Take(confirmadas).Select(c => c.QsoId).ToHashSet();

        // Act
        ProgresoPremio p = Motor(Def("sota", "sota")).Calcular("sota", contactos, conf)!;

        // Assert
        p.Trabajados.Should().Be(n);
        p.Confirmados.Should().Be(confirmadas);
    }

    /// <summary>30 indicativos con su prefijo WPX.</summary>
    public static IEnumerable<object[]> Prefijos() =>
    [
        ["K1ABC", "K1"], ["W1AW", "W1"], ["N2ABC", "N2"], ["AA3AB", "AA3"], ["EA4XYZ", "EA4"], ["EA5XYZ", "EA5"], ["EA7XYZ", "EA7"], ["EC1A", "EC1"], ["3DA0XX", "3DA0"], ["9A1A", "9A1"],
        ["HB9XYZ", "HB9"], ["OH0AM", "OH0"], ["A61Q", "A61"], ["VK2ABC", "VK2"], ["VK3ABC", "VK3"], ["JA1YXP", "JA1"], ["JA2ABC", "JA2"], ["DL1ABC", "DL1"], ["DL2ABC", "DL2"], ["F5ABC", "F5"],
        ["I2ABC", "I2"], ["UA3ABC", "UA3"], ["4X4AAA", "4X4"], ["PY2ABC", "PY2"], ["LU1ABC", "LU1"], ["ZS6ABC", "ZS6"], ["VE3ABC", "VE3"], ["G4ABC", "G4"], ["SM5ABC", "SM5"], ["OK1ABC", "OK1"]
    ];

    [Theory]
    [MemberData(nameof(Prefijos))]
    public void Wpx_ConIndicativoConocido_CuentaSuPrefijoUnaSolaVez(string indicativo, string prefijo)
    {
        // Arrange
        List<ContactoPremio> contactos = [Contacto(indicativo, banda: "20m"), Contacto(indicativo, banda: "40m", modo: "SSB")];

        // Act
        ProgresoPremio p = Motor(Def("wpx", "wpx")).Calcular("wpx", contactos, new HashSet<Guid>())!;

        // Assert
        p.ElementosTrabajados.Should().Equal(prefijo);
        p.PorBanda.Should().ContainKey("20m").And.ContainKey("40m");
        p.PorModo["SSB"].Should().Be(1);
    }

    [Fact]
    public void Wpx_ConMovilMaritimo_NoCuenta()
    {
        // Act
        ProgresoPremio p = Motor(Def("wpx", "wpx")).Calcular("wpx", [Contacto("EA4XYZ/MM"), Contacto("W1AW")], new HashSet<Guid>())!;

        // Assert
        p.ElementosTrabajados.Should().Equal("W1");
    }

    /// <summary>30 escenarios del Marathon: entidades (por indicativo) y zonas, en el ano elegido.</summary>
    public static IEnumerable<object[]> Marathon() =>
    [
        ["EA4ABC", 1], ["EA4ABC", 2], ["W1AW", 1], ["JA1YXP", 1], ["DL1ABC", 1], ["F5ABC", 1], ["I2ABC", 1], ["VK2ABC", 1], ["ZS6ABC", 1], ["PY2ABC", 1],
        ["EA4ABC", 3], ["W1AW", 2], ["JA1YXP", 2], ["DL1ABC", 2], ["F5ABC", 2], ["I2ABC", 2], ["VK2ABC", 2], ["ZS6ABC", 2], ["PY2ABC", 2], ["LU1ABC", 1],
        ["G4ABC", 1], ["SM5ABC", 1], ["OK1ABC", 1], ["UA3ABC", 1], ["VE3ABC", 1], ["G4ABC", 2], ["SM5ABC", 2], ["OK1ABC", 2], ["UA3ABC", 2], ["VE3ABC", 2]
    ];

    [Theory]
    [MemberData(nameof(Marathon))]
    public void Marathon_ConContactosDelAnoYDeOtroAno_SoloCuentanLosDelAnoElegido(string indicativo, int repeticiones)
    {
        // Arrange
        List<ContactoPremio> contactos = [];
        for (int i = 0; i < repeticiones; i++)
        {
            contactos.Add(Contacto(indicativo, _hoy.AddDays(-i - 1)));
        }

        contactos.Add(Contacto("VU2ABC", new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)));

        // Act
        ProgresoPremio p = Motor(Def("marathon", "marathon", true)).Calcular("marathon", contactos, new HashSet<Guid>())!;

        // Assert
        p.Anio.Should().Be(2026);
        p.ElementosTrabajados.Should().Contain(x => x.StartsWith("E:", StringComparison.Ordinal));
        p.ElementosTrabajados.Count(x => x.StartsWith("E:", StringComparison.Ordinal)).Should().Be(1, "el contacto de 2025 no cuenta");
        p.Faltantes.Should().NotBeEmpty();
        p.Total.Should().BeGreaterThan(40);
    }

    [Fact]
    public void Marathon_ConAnioElegidoDistinto_CuentaOtroAno()
    {
        // Arrange
        List<ContactoPremio> contactos = [Contacto("EA4ABC", _hoy), Contacto("W1AW", new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero))];

        // Act
        ProgresoPremio p = Motor(Def("marathon", "marathon", true)).Calcular("marathon", contactos, new HashSet<Guid>(), 2025)!;

        // Assert
        p.Anio.Should().Be(2025);
        p.ElementosTrabajados.Count(x => x.StartsWith("E:", StringComparison.Ordinal)).Should().Be(1);
    }

    [Fact]
    public void Marathon_ConZonaCqManual_PrevaleceSobreLaDeLaEntidad()
    {
        // Arrange
        ContactoPremio c = Contacto("W1AW", refs: (TipoReferenciaPremio.ZonaCq, "3"));

        // Act
        ProgresoPremio p = Motor(Def("marathon", "marathon", true)).Calcular("marathon", [c], new HashSet<Guid>())!;

        // Assert
        p.ElementosTrabajados.Should().Contain("Z:3");
    }

    [Fact]
    public void Calcular_ConContactoSoloEnviado_NoCuentaComoConfirmado()
    {
        // Arrange
        ContactoPremio c = Contacto("EA4ABC", refs: (TipoReferenciaPremio.Iota, "EU-031"));

        // Act
        ProgresoPremio p = Motor(Def("iota", "iota")).Calcular("iota", [c], new HashSet<Guid>())!;

        // Assert
        p.Trabajados.Should().Be(1);
        p.Confirmados.Should().Be(0);
    }

    [Fact]
    public void Calcular_ConCatalogoDeIslas_DevuelveTotalYFaltantes()
    {
        // Arrange
        MotorPremios motor = new([Def("iota", "iota")], new RelojManualServiciosLinea(_hoy), ["EU-001", "EU-002", "EU-003"]);

        // Act
        ProgresoPremio p = motor.Calcular("iota", [Contacto("EA4ABC", refs: (TipoReferenciaPremio.Iota, "EU-002"))], new HashSet<Guid>())!;

        // Assert
        p.Total.Should().Be(3);
        p.Faltantes.Should().Equal("EU-001", "EU-003");
    }

    [Fact]
    public void Calcular_SinCatalogoDeIslas_NoInventaTotalNiFaltantes()
    {
        // Act
        ProgresoPremio p = Motor(Def("iota", "iota")).Calcular("iota", [Contacto("EA4ABC", refs: (TipoReferenciaPremio.Iota, "EU-002"))], new HashSet<Guid>())!;

        // Assert
        p.Total.Should().BeNull();
        p.Faltantes.Should().BeEmpty();
    }

    [Fact]
    public void Calcular_ConDefinicionesNuevas_UsaLasReglasNuevasSinCambiarElPrograma()
    {
        // Arrange
        ContactoPremio[] contactos = [Contacto("EA4ABC", refs: (TipoReferenciaPremio.Pota, "EA-0012"))];
        IReadOnlyList<DefinicionPremio> v1 = CargadorDefinicionesPremio.Parsear("{\"premios\":[{\"id\":\"p\",\"nombre\":\"P\",\"version\":1,\"elemento\":\"pota\",\"umbrales\":[5]}]}");
        IReadOnlyList<DefinicionPremio> v2 = CargadorDefinicionesPremio.Parsear("{\"premios\":[{\"id\":\"p\",\"nombre\":\"P\",\"version\":2,\"verificada\":true,\"elemento\":\"pota\",\"umbrales\":[1]}]}");

        // Act
        ProgresoPremio a = new MotorPremios(v1, new RelojManualServiciosLinea(_hoy)).Calcular("p", contactos, new HashSet<Guid>())!;
        ProgresoPremio b = new MotorPremios(v2, new RelojManualServiciosLinea(_hoy)).Calcular("p", contactos, new HashSet<Guid>())!;

        // Assert
        a.Umbrales.Single().Trabajado.Should().BeFalse();
        b.Umbrales.Single().Trabajado.Should().BeTrue();
        b.Version.Should().Be(2);
        b.Verificada.Should().BeTrue();
    }

    [Fact]
    public void Calcular_ConPremioInexistente_DevuelveNulo()
    {
        Motor(Def("iota", "iota")).Calcular("nada", [], new HashSet<Guid>()).Should().BeNull();
    }

    [Fact]
    public void Calcular_Todos_DevuelveUnProgresoPorDefinicion()
    {
        // Act
        IReadOnlyList<ProgresoPremio> todos = Motor(Def("a", "iota"), Def("b", "wpx")).Calcular([], new HashSet<Guid>());

        // Assert
        todos.Select(p => p.Id).Should().Equal("a", "b");
    }
}

/// <summary>Alertas ampliadas: reglas por tipo, silencio, limite por hora, resumen, contenido minimo y push.</summary>
public sealed class NotificacionesTests
{
    private static readonly DateTimeOffset _t = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static SpotUnificado Spot(string indicativo = "W1AW", long hz = 14_074_000, string modo = "FT8", OrigenSpot[]? origenes = null, string? referencia = null, NecesidadSpot[]? necesidades = null, string banda = "20m") =>
        new(indicativo, hz, modo, _t, origenes ?? [OrigenSpot.Cluster], referencia, null, null, null, null, null, necesidades ?? [], banda);

    private static (ServicioNotificaciones Servicio, NotificadorRegistro Pantalla, NotificadorRegistro Sonido, NotificadorRegistro Movil, RelojManualServiciosLinea Reloj, ConfiguracionMemoria Config) Crear(AjustesServiciosLinea? c = null)
    {
        RelojManualServiciosLinea reloj = new(_t);
        ConfiguracionMemoria cfg = new(c);
        NotificadorRegistro p = new(CanalAlerta.Pantalla);
        NotificadorRegistro s = new(CanalAlerta.Sonido);
        NotificadorRegistro m = new(CanalAlerta.Movil);
        return (new ServicioNotificaciones(cfg, [p, s, m], reloj), p, s, m, reloj, cfg);
    }

    private static ReglaNotificacion Regla(TipoAlerta tipo, CanalAlerta canales = CanalAlerta.Pantalla, Action<ReglaNotificacion>? ajustar = null)
    {
        ReglaNotificacion r = new() { Nombre = "R-" + tipo, Tipo = tipo, Canales = canales };
        ajustar?.Invoke(r);
        return r;
    }

    [Theory]
    [InlineData(TipoAlerta.DxccNueva, true)]
    [InlineData(TipoAlerta.PrefijoNuevo, false)]
    [InlineData(TipoAlerta.IslaNueva, false)]
    public async Task ProcesarSpot_ConNecesidadDeEntidad_SoloLaReglaCorrespondienteSeDispara(TipoAlerta tipo, bool dispara)
    {
        // Arrange
        (ServicioNotificaciones s, NotificadorRegistro pantalla, _, _, _, _) = Crear();
        await s.GuardarReglaAsync(Regla(tipo));

        // Act
        await s.ProcesarSpotAsync(Spot(necesidades: [NecesidadSpot.EntidadNueva]));

        // Assert
        pantalla.Recibidos.Count.Should().Be(dispara ? 1 : 0);
    }

    [Theory]
    [InlineData(TipoAlerta.Banda, "20m", null, null, null, true)]
    [InlineData(TipoAlerta.Banda, "40m", null, null, null, false)]
    [InlineData(TipoAlerta.Modo, null, "ft8", null, null, true)]
    [InlineData(TipoAlerta.Modo, null, "CW", null, null, false)]
    [InlineData(TipoAlerta.BandaYModo, "20m", "FT8", null, null, true)]
    [InlineData(TipoAlerta.BandaYModo, "20m", "CW", null, null, false)]
    [InlineData(TipoAlerta.Indicativo, null, null, "1A", null, true)]
    [InlineData(TipoAlerta.Indicativo, null, null, "ZZ", null, false)]
    [InlineData(TipoAlerta.ActivacionPota, null, null, null, null, true)]
    [InlineData(TipoAlerta.ActivacionPota, null, null, null, "K-0039", true)]
    [InlineData(TipoAlerta.ActivacionPota, null, null, null, "K-0100", false)]
    [InlineData(TipoAlerta.ActivacionSota, null, null, null, null, false)]
    public async Task ProcesarSpot_ConReglaDeTipo_SeDisparaSoloSiSeCumple(TipoAlerta tipo, string? banda, string? modo, string? indicativo, string? referencia, bool dispara)
    {
        // Arrange
        (ServicioNotificaciones s, NotificadorRegistro pantalla, _, _, _, _) = Crear();
        await s.GuardarReglaAsync(Regla(tipo, ajustar: r =>
        {
            r.Banda = banda;
            r.Modo = modo;
            r.Indicativo = indicativo;
            r.Referencia = referencia;
        }));

        // Act
        await s.ProcesarSpotAsync(Spot(origenes: [OrigenSpot.Pota], referencia: "K-0039"));

        // Assert
        pantalla.Recibidos.Count.Should().Be(dispara ? 1 : 0);
    }

    [Fact]
    public async Task ProcesarSpot_ConPrefijoNuevoYPrefijoConcreto_SoloDisparaParaEseprefijo()
    {
        // Arrange
        (ServicioNotificaciones s, NotificadorRegistro pantalla, _, _, _, _) = Crear();
        await s.GuardarReglaAsync(Regla(TipoAlerta.PrefijoNuevo, ajustar: r => r.Prefijo = "W1"));
        await s.GuardarReglaAsync(Regla(TipoAlerta.PrefijoNuevo, ajustar: r => r.Prefijo = "K9"));

        // Act
        await s.ProcesarSpotAsync(Spot(necesidades: [NecesidadSpot.PrefijoNuevo]));

        // Assert
        pantalla.Recibidos.Should().ContainSingle();
    }

    [Fact]
    public async Task ProcesarSpot_ConReglaInactiva_NoNotifica()
    {
        // Arrange
        (ServicioNotificaciones s, NotificadorRegistro pantalla, _, _, _, _) = Crear();
        await s.GuardarReglaAsync(Regla(TipoAlerta.Banda, ajustar: r =>
        {
            r.Banda = "20m";
            r.Activa = false;
        }));

        // Act
        await s.ProcesarSpotAsync(Spot());

        // Assert
        pantalla.Recibidos.Should().BeEmpty();
    }

    [Fact]
    public async Task ProcesarSpot_ConVariosCanales_EntregaPorLosCanalesDeLaRegla()
    {
        // Arrange
        (ServicioNotificaciones s, NotificadorRegistro pantalla, NotificadorRegistro sonido, NotificadorRegistro movil, _, _) = Crear();
        await s.GuardarReglaAsync(Regla(TipoAlerta.Banda, CanalAlerta.Pantalla | CanalAlerta.Movil, r => r.Banda = "20m"));

        // Act
        await s.ProcesarSpotAsync(Spot());

        // Assert
        pantalla.Recibidos.Should().ContainSingle();
        movil.Recibidos.Should().ContainSingle();
        sonido.Recibidos.Should().BeEmpty();
    }

    [Fact]
    public async Task ProcesarSpot_ConElMismoSpotRepetido_NoRepiteLaAlertaDentroDeLaVentana()
    {
        // Arrange
        (ServicioNotificaciones s, NotificadorRegistro pantalla, _, _, RelojManualServiciosLinea reloj, _) = Crear();
        await s.GuardarReglaAsync(Regla(TipoAlerta.Banda, ajustar: r => r.Banda = "20m"));

        // Act
        await s.ProcesarSpotAsync(Spot());
        await s.ProcesarSpotAsync(Spot());
        reloj.Avanzar(TimeSpan.FromMinutes(31));
        await s.ProcesarSpotAsync(Spot());

        // Assert
        pantalla.Recibidos.Should().HaveCount(2);
    }

    [Fact]
    public async Task ProcesarSpot_ConHorarioDeSilencio_NoEnviaSonidoNiMovilYLoAcumulaEnElResumen()
    {
        // Arrange
        AjustesServiciosLinea c = new() { SilencioActivo = true, SilencioInicio = "11:00", SilencioFin = "13:00" };
        (ServicioNotificaciones s, NotificadorRegistro pantalla, NotificadorRegistro sonido, NotificadorRegistro movil, _, _) = Crear(c);
        await s.GuardarReglaAsync(Regla(TipoAlerta.Banda, CanalAlerta.Pantalla | CanalAlerta.Sonido | CanalAlerta.Movil, r => r.Banda = "20m"));

        // Act
        await s.ProcesarSpotAsync(Spot());

        // Assert
        sonido.Recibidos.Should().BeEmpty();
        movil.Recibidos.Should().BeEmpty();
        pantalla.Recibidos.Should().ContainSingle();
        s.ObtenerResumen(false).Elementos.Should().ContainSingle().Which.Motivo.Should().Be("silencio");
    }

    [Theory]
    [InlineData("23:00", "07:00", 12, false)]
    [InlineData("23:00", "07:00", 23, true)]
    [InlineData("23:00", "07:00", 3, true)]
    [InlineData("23:00", "07:00", 7, false)]
    [InlineData("08:00", "09:00", 8, true)]
    public void EnSilencio_ConRangoQueCruzaLaMedianoche_LoCalculaBien(string inicio, string fin, int hora, bool esperado)
    {
        // Arrange
        (ServicioNotificaciones s, _, _, _, _, _) = Crear(new AjustesServiciosLinea { SilencioActivo = true, SilencioInicio = inicio, SilencioFin = fin });

        // Assert
        s.EnSilencio(new DateTimeOffset(2026, 11, 26, hora, 0, 0, TimeSpan.Zero)).Should().Be(esperado);
    }

    [Fact]
    public void EnSilencio_ConSilencioDesactivado_NuncaHaySilencio()
    {
        // Arrange
        (ServicioNotificaciones s, _, _, _, _, _) = Crear(new AjustesServiciosLinea { SilencioActivo = false });

        // Assert
        s.EnSilencio(_t).Should().BeFalse();
    }

    [Fact]
    public async Task ProcesarSpot_AlSuperarElLimitePorHora_AgrupaLasSiguientesEnUnResumen()
    {
        // Arrange
        (ServicioNotificaciones s, NotificadorRegistro pantalla, _, _, RelojManualServiciosLinea reloj, _) = Crear(new AjustesServiciosLinea { LimitePorHora = 3 });
        await s.GuardarReglaAsync(Regla(TipoAlerta.Banda, ajustar: r => r.Banda = "20m"));

        // Act
        for (int i = 0; i < 5; i++)
        {
            await s.ProcesarSpotAsync(Spot("W" + i + "AW"));
        }

        reloj.Avanzar(TimeSpan.FromMinutes(61));
        await s.ProcesarSpotAsync(Spot("W9AW"));

        // Assert
        pantalla.Recibidos.Should().HaveCount(4);
        s.ObtenerResumen().Elementos.Should().HaveCount(2).And.OnlyContain(e => e.Motivo == "limite_hora");
        s.ObtenerResumen().Elementos.Should().BeEmpty("el resumen se vacia al leerlo");
    }

    [Fact]
    public async Task ProcesarSpot_ConContenidoMinimoActivo_ElCanalRecibeLaIndicacion()
    {
        // Arrange
        (ServicioNotificaciones s, _, _, NotificadorRegistro movil, _, _) = Crear(new AjustesServiciosLinea { ContenidoMinimo = true });
        await s.GuardarReglaAsync(Regla(TipoAlerta.Banda, CanalAlerta.Movil, r => r.Banda = "20m"));

        // Act
        await s.ProcesarSpotAsync(Spot());

        // Assert
        movil.Recibidos.Single().Minimo.Should().BeTrue();
    }

    [Fact]
    public async Task ProcesarRecordatorios_ConReglaDeConcursoProximo_LaDispara()
    {
        // Arrange
        (ServicioNotificaciones s, NotificadorRegistro pantalla, _, _, _, _) = Crear();
        await s.GuardarReglaAsync(Regla(TipoAlerta.ConcursoProximo));
        EntradaCalendarioConcurso c = new("a", "CQ WW CW", _t.AddHours(1), _t.AddHours(49), [], [], null, "x", _t, null);

        // Act
        await s.ProcesarRecordatoriosAsync([new RecordatorioConcurso(c, 1)]);

        // Assert
        pantalla.Recibidos.Single().Evento.Mensaje.Should().Contain("CQ WW CW");
    }

    [Fact]
    public async Task Reglas_AlGuardarYReiniciar_SeConservan()
    {
        // Arrange
        CopiaMemoria<List<ReglaNotificacion>> copia = new();
        ServicioNotificaciones a = new(new ConfiguracionMemoria(), [], new RelojManualServiciosLinea(_t), copia);
        ReglaNotificacion r = Regla(TipoAlerta.Banda, ajustar: x => x.Banda = "20m");
        await a.GuardarReglaAsync(r);

        // Act
        ServicioNotificaciones b = new(new ConfiguracionMemoria(), [], new RelojManualServiciosLinea(_t), copia);
        await b.CargarAsync();

        // Assert
        b.Reglas().Should().ContainSingle().Which.Id.Should().Be(r.Id);
        (await b.EliminarReglaAsync(r.Id)).Should().BeTrue();
        b.Reglas().Should().BeEmpty();
    }

    [Fact]
    public async Task NotificadorMovil_SinEstacionConectada_NoFallaYNoEntrega()
    {
        // Arrange
        NotificadorMovil n = new(new EmisorAlertaMovilNulo());
        ReglaNotificacion r = Regla(TipoAlerta.Banda);

        // Act
        bool ok = await n.NotificarAsync(new EventoNotificacion(r, "t", "m", "W1AW", 14_074_000, _t), false);

        // Assert
        ok.Should().BeFalse();
    }

    [Fact]
    public void NotificadorMovil_ConContenidoMinimo_NoIncluyeIndicativoNiFrecuencia()
    {
        // Arrange
        EventoNotificacion e = new(Regla(TipoAlerta.Banda), "Alerta W1AW", "W1AW 14074 kHz", "W1AW", 14_074_000, _t);

        // Act
        NotificacionPush minima = NotificadorMovil.Construir(e, true);
        NotificacionPush completa = NotificadorMovil.Construir(e, false);

        // Assert
        minima.Indicativo.Should().BeNull();
        minima.FrecuenciaHz.Should().BeNull();
        minima.Titulo.Should().NotContain("W1AW");
        completa.Indicativo.Should().Be("W1AW");
        completa.FrecuenciaHz.Should().Be(14_074_000);
    }

    private sealed class ProveedorFalso : IProveedorPush
    {
        public bool Configurado { get; set; } = true;

        public List<(string Plataforma, string Token)> Enviados { get; } = [];

        public Task<bool> EnviarAsync(string plataforma, string tokenPush, NotificacionPush notificacion, CancellationToken ct = default)
        {
            Enviados.Add((plataforma, tokenPush));
            return Task.FromResult(true);
        }
    }

    private sealed class OrigenFalso : IOrigenDispositivosPush
    {
        public List<DestinoPush> Destinos { get; } = [];

        public Task<IReadOnlyList<DestinoPush>> ObtenerDestinosAsync(string usuarioId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DestinoPush>>(Destinos);
    }

    [Fact]
    public async Task EntregaPush_ConDosDispositivos_EnviaACadaUno()
    {
        // Arrange
        ProveedorFalso p = new();
        OrigenFalso o = new();
        o.Destinos.Add(new DestinoPush("android", "t1"));
        o.Destinos.Add(new DestinoPush("ios", "t2"));
        ServicioEntregaPush s = new(p, o, new RelojManualServiciosLinea(_t));

        // Act
        int n = await s.EntregarAsync("u1", new NotificacionPush("t", null, null));

        // Assert
        n.Should().Be(2);
        p.Enviados.Select(e => e.Plataforma).Should().BeEquivalentTo(["android", "ios"]);
    }

    [Fact]
    public async Task EntregaPush_SinDispositivosOSinProveedor_DevuelveCeroSinError()
    {
        // Arrange
        ProveedorFalso p = new();
        OrigenFalso vacio = new();
        OrigenFalso con = new();
        con.Destinos.Add(new DestinoPush("android", "t1"));

        // Act
        int sinDispositivos = await new ServicioEntregaPush(p, vacio, new RelojManualServiciosLinea(_t)).EntregarAsync("u1", new NotificacionPush("t", null, null));
        int sinProveedor = await new ServicioEntregaPush(new ProveedorFalso { Configurado = false }, con, new RelojManualServiciosLinea(_t)).EntregarAsync("u1", new NotificacionPush("t", null, null));

        // Assert
        sinDispositivos.Should().Be(0);
        sinProveedor.Should().Be(0);
    }

    [Fact]
    public async Task EntregaPush_AlSuperarElLimitePorUsuarioYHora_DejaDeEnviar()
    {
        // Arrange
        ProveedorFalso p = new();
        OrigenFalso o = new();
        o.Destinos.Add(new DestinoPush("android", "t1"));
        RelojManualServiciosLinea reloj = new(_t);
        ServicioEntregaPush s = new(p, o, reloj, 3);

        // Act
        for (int i = 0; i < 5; i++)
        {
            await s.EntregarAsync("u1", new NotificacionPush("t", null, null));
        }

        int otroUsuario = await s.EntregarAsync("u2", new NotificacionPush("t", null, null));
        reloj.Avanzar(TimeSpan.FromMinutes(61));
        int despues = await s.EntregarAsync("u1", new NotificacionPush("t", null, null));

        // Assert
        p.Enviados.Should().HaveCount(5);
        otroUsuario.Should().Be(1);
        despues.Should().Be(1);
    }
}

/// <summary>Filtros guardados y paquete sin conexion.</summary>
public sealed class FiltrosYPaqueteTests
{
    [Fact]
    public async Task Filtros_AlGuardarYReiniciar_SiguenDisponibles()
    {
        // Arrange
        CopiaMemoria<List<FiltroGuardado>> copia = new();
        AlmacenFiltrosGuardados a = new(copia, new RelojManualServiciosLinea());
        await a.GuardarAsync(new FiltroGuardado("Mi filtro", "spots", "{\"banda\":\"20m\"}"));
        await a.GuardarAsync(new FiltroGuardado("Mi filtro", "alertas", "{}"));

        // Act
        AlmacenFiltrosGuardados b = new(copia, new RelojManualServiciosLinea());

        // Assert
        (await b.ListarAsync("spots")).Should().ContainSingle().Which.ContenidoJson.Should().Contain("20m");
        (await b.ListarAsync("alertas")).Should().ContainSingle();
        (await b.EliminarAsync("spots", "Mi filtro")).Should().BeTrue();
        (await b.ListarAsync("spots")).Should().BeEmpty();
    }

    [Fact]
    public async Task Filtros_ConNombreVacio_SeRechaza()
    {
        // Arrange
        AlmacenFiltrosGuardados a = new(new CopiaMemoria<List<FiltroGuardado>>(), new RelojManualServiciosLinea());

        // Act
        Func<Task> accion = () => a.GuardarAsync(new FiltroGuardado(" ", "spots", "{}"));

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    private sealed class ReferenciasMemoria : IRepositorioReferenciasPremio
    {
        public List<ReferenciaPremioQso> Lista { get; } = [];

        public Task<IReadOnlyList<ReferenciaPremioQso>> ListarAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ReferenciaPremioQso>>(Lista);

        public Task<IReadOnlyList<ReferenciaPremioQso>> ListarPorQsoAsync(Guid qsoId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ReferenciaPremioQso>>(Lista.Where(r => r.QsoId == qsoId).ToList());

        public Task<bool> GuardarAsync(ReferenciaPremioQso referencia, CancellationToken ct = default)
        {
            Lista.Add(referencia);
            return Task.FromResult(true);
        }

        public Task<bool> EliminarAsync(Guid qsoId, TipoReferenciaPremio tipo, CancellationToken ct = default) => Task.FromResult(Lista.RemoveAll(r => r.QsoId == qsoId && r.Tipo == tipo) > 0);
    }

    [Fact]
    public async Task Paquete_ConDatosRecientes_SePreparaSinPeticionesYCaducaALos7Dias()
    {
        // Arrange
        BancoServiciosLinea b = new([FuenteIndicativosFalsa.Con(FuenteServicioLinea.Qrz)]);
        b.Config.Actual.Activar(FuenteServicioLinea.Calendario, true);
        await b.Servicio.ConsultarAsync("EA4ABC");
        ServicioCalendarioConcursos cal = new([], new CopiaMemoria<List<EntradaCalendarioConcurso>>(), new CopiaMemoria<List<string>>(), b.Ejecutor, b.Config, b.Reloj);
        ServicioSpotsUnificados spots = new([], b.Ejecutor, new CopiaMemoria<List<SpotUnificado>>(), b.Reloj);
        spots.IngestarActivaciones([new SpotActivacion(OrigenSpot.Pota, "K-0039", "W1AW", 14_074_000, "FT8", b.Reloj.GetUtcNow(), "Parque", "FN31", null)]);
        ReferenciasMemoria refs = new();
        refs.Lista.Add(ReferenciaPremioQso.Crear(Guid.NewGuid(), TipoReferenciaPremio.Sota, "G/LD-001", OrigenReferenciaPremio.Manual));
        ServicioPaqueteSinConexion s = new(cal, b.Cache, spots, refs, new CopiaMemoria<PaqueteSinConexion>(), b.Config, b.Reloj);

        // Act
        PaqueteSinConexion p = await s.PrepararAsync();
        EstadoPaqueteSinConexion fresco = await s.ObtenerAsync();
        b.Reloj.Avanzar(TimeSpan.FromDays(8));
        EstadoPaqueteSinConexion caducado = await s.ObtenerAsync();

        // Assert
        p.Indicativos.Should().ContainSingle().Which.Direccion.Should().BeNull();
        p.Lugares.Select(l => l.Referencia).Should().BeEquivalentTo(["K-0039", "G/LD-001"]);
        fresco.Caducado.Should().BeFalse();
        caducado.Caducado.Should().BeTrue();
        caducado.Paquete!.GeneradoEn.Should().Be(p.GeneradoEn);
    }

    [Fact]
    public async Task Paquete_SinPreparar_DiceQueNoHay()
    {
        // Arrange
        BancoServiciosLinea b = new([]);
        ServicioPaqueteSinConexion s = new(
            new ServicioCalendarioConcursos([], new CopiaMemoria<List<EntradaCalendarioConcurso>>(), new CopiaMemoria<List<string>>(), b.Ejecutor, b.Config, b.Reloj),
            b.Cache,
            new ServicioSpotsUnificados([], b.Ejecutor, new CopiaMemoria<List<SpotUnificado>>(), b.Reloj),
            new ReferenciasMemoria(),
            new CopiaMemoria<PaqueteSinConexion>(),
            b.Config,
            b.Reloj);

        // Act
        EstadoPaqueteSinConexion e = await s.ObtenerAsync();

        // Assert
        e.Paquete.Should().BeNull();
    }
}
