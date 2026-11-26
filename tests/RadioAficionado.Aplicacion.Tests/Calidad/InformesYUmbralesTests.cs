using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;

namespace RadioAficionado.Aplicacion.Tests.Calidad;

/// <summary>Exportacion, comparacion de informes, umbrales que no retroceden, casos dorados, sugerencias y salud en vivo.</summary>
public sealed class InformesYUmbralesTests
{
    private static ResumenModo Resumen(string modo, string fuente, double? recuperacion, string estado = EstadosMedicion.Medido, int referencia = 10, int extras = 0, string material = "real", string tipo = TiposReferencia.Historial) =>
        new(modo, fuente, material, tipo, estado, null, 5, referencia, referencia, (int)((recuperacion ?? 0) * referencia), referencia - (int)((recuperacion ?? 0) * referencia), extras, extras, 0, recuperacion, referencia == 0 ? null : (double)extras / Math.Max(1, referencia), -1.5, 2.0, 0.1, 1.0);

    private static InformeCalidad Informe(string id, IReadOnlyList<ResumenModo> modos, IReadOnlyList<DetallePeriodo>? periodos = null, IReadOnlyList<CurvaModo>? curvas = null) =>
        new(1, id, "Titulo =cmd|' /C calc'!A0", "real", modos, curvas ?? Array.Empty<CurvaModo>(), periodos ?? Array.Empty<DetallePeriodo>(),
            new[] { new MaterialOmitido("a.wav", "wav_truncado") }, new[] { "aviso" },
            new EntornoInforme("2026-11-25 10:00:00", "8 CPU", "Windows", "2.7.0", "p", "H", 4),
            new[] { new CosteModo("FT8", "externo", 5, 1.2, 2.0, 100, 1.2, 4) });

    // ---------------------------------------------------------------- JSON y exportacion

    [Fact]
    public void Json_IdaYVuelta_ConservaElInforme()
    {
        // Arrange
        InformeCalidad informe = Informe("i1", new[] { Resumen("FT8", "externo", 0.9) });

        // Act
        InformeCalidad? leido = InformeCalidad.DeJson(informe.ToJson());

        // Assert
        leido.Should().NotBeNull();
        leido!.HuellaFuncional().Should().Be(informe.HuellaFuncional());
        leido.Modos[0].Recuperacion.Should().Be(0.9);
    }

    [Fact]
    public void Json_Invalido_DevuelveNuloSinLanzar()
    {
        // Act & Assert
        InformeCalidad.DeJson("{ no es json").Should().BeNull();
    }

    [Fact]
    public void Csv_NoPermiteInyeccionDeFormulasYSeparaConPuntoYComa()
    {
        // Arrange
        InformeCalidad informe = Informe("i1", new[] { Resumen("=HYPERLINK(\"x\")", "externo", 0.5) });

        // Act
        string csv = ExportadorInforme.ACsv(informe);

        // Assert
        csv.Should().Contain("modo;fuente;material");
        csv.Should().NotContain("\n=HYPERLINK");
        csv.Should().Contain("'=HYPERLINK");
    }

    [Fact]
    public void Html_EsAutocontenidoSinRecursosExternos_YEscapaElTexto()
    {
        // Arrange
        InformeCalidad informe = Informe("i1", new[] { Resumen("FT8", "externo", 0.9) });

        // Act
        string html = ExportadorInforme.AHtml(informe, "es");

        // Assert
        Regex.IsMatch(html, @"(src|href)\s*=\s*""https?://").Should().BeFalse("sin CDN ni recursos externos");
        html.Should().NotContain("<script");
        html.Should().Contain("prefers-color-scheme");
        html.Should().Contain("lang=\"es\"");
        html.Should().NotContain("<cmd", "el titulo se escapa");
        html.Should().Contain("scope=\"col\"");
    }

    [Fact]
    public void Html_ConCurvas_IncluyeDescripcionTextualYTablaDeLosPuntos()
    {
        // Arrange
        CurvaModo curva = new("FT8", "externo", 1, new[] { new PuntoCurva(-22, 10, 2, 0.2), new PuntoCurva(-20, 10, 8, 0.8) }, -20.8, null);
        InformeCalidad informe = Informe("i1", new[] { Resumen("FT8", "externo", 0.9) }, null, new[] { curva });

        // Act
        string html = ExportadorInforme.AHtml(informe, "en");

        // Assert
        html.Should().Contain("role=\"img\"").And.Contain("aria-label=");
        html.Should().Contain("Sensitivity curves");
        html.Should().Contain("<polyline");
    }

    [Fact]
    public void Markdown_EnIngles_UsaLosTextosEnIngles()
    {
        // Act
        string md = ExportadorInforme.AMarkdown(Informe("i1", new[] { Resumen("FT8", "externo", 0.9) }), "en");

        // Assert
        md.Should().Contain("Summary by mode");
        md.Should().Contain("The reference is WSJT-X output");
    }

    [Fact]
    public void ResumenHablado_NoDisponible_NoDiceCero()
    {
        // Arrange
        InformeCalidad informe = Informe("i1", new[] { Resumen("FT8", "propio", null, EstadosMedicion.NoDisponible, 0) });

        // Act
        IReadOnlyList<string> frases = ExportadorInforme.ResumenHablado(informe, "es");

        // Assert
        frases.Should().ContainSingle().Which.Should().Contain("no_disponible").And.NotContain("0.0 %");
    }

    // ---------------------------------------------------------------- comparacion

    [Fact]
    public void Comparar_MejoraYEmpeora_DaVeredictoPorModoYPeriodosNuevosPerdidos()
    {
        // Arrange
        DetallePeriodo antes = new("FT8", "propio", "historial", "p1", new[] { "A @ 100 Hz" }, Array.Empty<string>());
        DetallePeriodo despues = new("FT8", "propio", "historial", "p1", new[] { "B @ 200 Hz" }, Array.Empty<string>());
        InformeCalidad a = Informe("a", new[] { Resumen("FT8", "propio", 0.8), Resumen("FT4", "propio", 0.5) }, new[] { antes });
        InformeCalidad b = Informe("b", new[] { Resumen("FT8", "propio", 0.7), Resumen("FT4", "propio", 0.9) }, new[] { despues });

        // Act
        ComparacionInformes c = ComparadorInformes.Comparar(a, b);

        // Assert
        c.Modos.Single(m => m.Clave.StartsWith("FT8|", StringComparison.Ordinal)).Veredicto.Should().Be("empeora");
        c.Modos.Single(m => m.Clave.StartsWith("FT4|", StringComparison.Ordinal)).Veredicto.Should().Be("mejora");
        DiferenciaPeriodo p = c.Periodos.Single();
        p.PerdidosNuevos.Should().BeEquivalentTo(new[] { "B @ 200 Hz" });
        p.PerdidosRecuperados.Should().BeEquivalentTo(new[] { "A @ 100 Hz" });
    }

    // ---------------------------------------------------------------- umbrales

    [Fact]
    public void Verificar_RecuperacionPorDebajoDelUmbral_FallaIndicandoModoYDiferencia()
    {
        // Arrange
        InformeCalidad informe = Informe("i", new[] { Resumen("FT8", "propio", 0.80) }, new[] { new DetallePeriodo("FT8", "propio", "historial", "251012_173230", new[] { "X @ 1 Hz" }, Array.Empty<string>()) });
        UmbralesCalidad umbrales = new(1, new[] { new UmbralModo("FT8|propio|real|historial", 0.95, null) }, Array.Empty<CasoDorado>());

        // Act
        IReadOnlyList<IncumplimientoUmbral> fallos = VerificadorUmbrales.Verificar(informe, umbrales);

        // Assert
        IncumplimientoUmbral f = fallos.Should().ContainSingle().Subject;
        f.Tipo.Should().Be("recuperacion");
        f.Detalle.Should().Contain("251012_173230");
    }

    [Fact]
    public void Verificar_CumpleElUmbral_NoHayFallos()
    {
        // Arrange
        InformeCalidad informe = Informe("i", new[] { Resumen("FT8", "propio", 0.97) });
        UmbralesCalidad umbrales = new(1, new[] { new UmbralModo("FT8|propio|real|historial", 0.95, 0.5) }, Array.Empty<CasoDorado>());

        // Act & Assert
        VerificadorUmbrales.Verificar(informe, umbrales).Should().BeEmpty();
    }

    [Fact]
    public void Verificar_ModoNoMedido_NoSePuedeComprobarYSeAvisa()
    {
        // Arrange
        InformeCalidad informe = Informe("i", new[] { Resumen("FT8", "propio", null, EstadosMedicion.NoDisponible, 0) });
        UmbralesCalidad umbrales = new(1, new[] { new UmbralModo("FT8|propio|real|historial", 0.95, null) }, Array.Empty<CasoDorado>());

        // Act
        IReadOnlyList<IncumplimientoUmbral> fallos = VerificadorUmbrales.Verificar(informe, umbrales);

        // Assert
        fallos.Should().ContainSingle().Which.Tipo.Should().Be("no_medido");
    }

    [Fact]
    public void Verificar_CasoDoradoQueDejaDeDecodificarse_Falla()
    {
        // Arrange
        InformeCalidad informe = Informe("i", new[] { Resumen("FT8", "externo", 0.9) },
            new[] { new DetallePeriodo("FT8", "externo", "historial", "251012_173230", new[] { "CQ DL1ABC JO31 @ 800 Hz" }, Array.Empty<string>()) });
        UmbralesCalidad umbrales = new(1, Array.Empty<UmbralModo>(), new[] { new CasoDorado("FT8", "externo", "251012_173230", "CQ DL1ABC JO31") });

        // Act
        IReadOnlyList<IncumplimientoUmbral> fallos = VerificadorUmbrales.Verificar(informe, umbrales);

        // Assert
        fallos.Should().ContainSingle().Which.Tipo.Should().Be("caso_dorado");
    }

    [Fact]
    public void Verificar_CasoDoradoQueSigueDecodificandose_NoFalla()
    {
        // Arrange
        InformeCalidad informe = Informe("i", new[] { Resumen("FT8", "externo", 0.9) });
        UmbralesCalidad umbrales = new(1, Array.Empty<UmbralModo>(), new[] { new CasoDorado("FT8", "externo", "251012_173230", "CQ DL1ABC JO31") });

        // Act & Assert
        VerificadorUmbrales.Verificar(informe, umbrales).Should().BeEmpty();
    }

    [Fact]
    public void Subir_NuncaBajaUnUmbralExistenteYAnadeLosNuevos()
    {
        // Arrange
        UmbralesCalidad actuales = new(1, new[] { new UmbralModo("FT8|propio|real|historial", 0.90, 0.1), new UmbralModo("FT4|propio|real|historial", 0.50, null) }, Array.Empty<CasoDorado>());
        InformeCalidad informe = Informe("i", new[] { Resumen("FT8", "propio", 0.95), Resumen("FT4", "propio", 0.40), Resumen("WSPR", "propio", 0.7) });

        // Act
        UmbralesCalidad nuevos = VerificadorUmbrales.Subir(informe, actuales);

        // Assert
        nuevos.Umbrales.Single(u => u.Clave.StartsWith("FT8|", StringComparison.Ordinal)).RecuperacionMinima.Should().Be(0.95);
        nuevos.Umbrales.Single(u => u.Clave.StartsWith("FT8|", StringComparison.Ordinal)).ExtrasMaximos.Should().Be(0.1);
        nuevos.Umbrales.Single(u => u.Clave.StartsWith("FT4|", StringComparison.Ordinal)).RecuperacionMinima.Should().Be(0.50);
        nuevos.Umbrales.Should().Contain(u => u.Clave.StartsWith("WSPR|", StringComparison.Ordinal));
    }

    [Fact]
    public void Umbrales_JsonIdaYVuelta()
    {
        // Arrange
        UmbralesCalidad u = new(1, new[] { new UmbralModo("k", 0.9, null) }, new[] { new CasoDorado("FT8", "externo", "p", "t") });

        // Act
        UmbralesCalidad leido = UmbralesCalidad.DeJson(u.ToJson());

        // Assert
        leido.Umbrales.Should().ContainSingle();
        leido.CasosDorados.Should().ContainSingle();
    }

    // ---------------------------------------------------------------- sugerencias y salud

    [Fact]
    public void SugeridorMotor_ExternoRecuperaCincoPuntosMas_Sugiere()
    {
        // Arrange
        InformeCalidad informe = Informe("i", new[] { Resumen("FT8", "propio", 0.80), Resumen("FT8", "externo", 0.90) });

        // Act
        IReadOnlyList<SugerenciaMotor> s = SugeridorMotor.Sugerir(informe, true);

        // Assert
        s.Should().ContainSingle();
        s[0].DiferenciaPuntos.Should().Be(10.0);
        s[0].Sugerido.Should().Be(MotorDecodificacion.ExternoWsjtx);
    }

    [Fact]
    public void SugeridorMotor_DiferenciaPequena_NoSugiere()
    {
        // Arrange
        InformeCalidad informe = Informe("i", new[] { Resumen("FT8", "propio", 0.88), Resumen("FT8", "externo", 0.90) });

        // Act & Assert
        SugeridorMotor.Sugerir(informe, true).Should().BeEmpty();
    }

    [Fact]
    public void SugeridorMotor_PropioNoDisponible_SugiereElExternoSiEstaDisponible()
    {
        // Arrange
        InformeCalidad informe = Informe("i", new[] { Resumen("FT8", "propio", null, EstadosMedicion.NoDisponible, 0), Resumen("FT8", "externo", 0.94) });

        // Act
        IReadOnlyList<SugerenciaMotor> conMotor = SugeridorMotor.Sugerir(informe, true);
        IReadOnlyList<SugerenciaMotor> sinMotor = SugeridorMotor.Sugerir(informe, false);

        // Assert
        conMotor.Should().ContainSingle().Which.Motivo.Should().Be("propio_no_disponible");
        sinMotor.Should().BeEmpty();
    }

    [Fact]
    public void MonitorSalud_TresPeriodosPorDebajoDeLaMitadDeLaMedia_Avisa()
    {
        // Arrange
        MonitorSaludDecodificacion monitor = new();
        for (int i = 0; i < MonitorSaludDecodificacion.HistoriaMinima; i++)
        {
            monitor.RegistrarPeriodo("20m", 14, 10);
        }

        // Act
        AvisoSalud? a1 = monitor.RegistrarPeriodo("20m", 14, 2);
        AvisoSalud? a2 = monitor.RegistrarPeriodo("20m", 14, 1);
        AvisoSalud? a3 = monitor.RegistrarPeriodo("20m", 14, 0);

        // Assert
        a1.Should().BeNull();
        a2.Should().BeNull();
        a3.Should().NotBeNull();
        a3!.Media.Should().Be(10);
    }

    [Fact]
    public void MonitorSalud_UnPeriodoNormalEntreMedias_ReiniciaLaCuenta()
    {
        // Arrange
        MonitorSaludDecodificacion monitor = new();
        for (int i = 0; i < MonitorSaludDecodificacion.HistoriaMinima; i++)
        {
            monitor.RegistrarPeriodo("40m", 3, 8);
        }

        // Act
        monitor.RegistrarPeriodo("40m", 3, 1);
        monitor.RegistrarPeriodo("40m", 3, 8);
        monitor.RegistrarPeriodo("40m", 3, 1);
        AvisoSalud? aviso = monitor.RegistrarPeriodo("40m", 3, 1);

        // Assert
        aviso.Should().BeNull();
    }

    [Fact]
    public void MonitorSalud_SinHistoriaSuficiente_NoAvisa()
    {
        // Arrange
        MonitorSaludDecodificacion monitor = new();

        // Act
        AvisoSalud? aviso = null;
        for (int i = 0; i < 6; i++)
        {
            aviso = monitor.RegistrarPeriodo("20m", 1, 0);
        }

        // Assert
        aviso.Should().BeNull();
    }
}
