using FluentAssertions;
using RadioAficionado.Aplicacion.Satelites;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Aplicacion.Tests.Satelites;

/// <summary>Filtros de pasos, alertas, calendario .ics, rosa de vientos, posicion solar y portabilidad de ajustes.</summary>
public sealed class PasosYAlertasTests
{
    private static readonly DateTime _ahora = new(2026, 6, 21, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Coordenadas _madrid = new(40.4, -3.7);

    private static SateliteAmateur Sat(int norad, string nombre)
    {
        return new SateliteAmateur(norad, nombre, nombre + "-X", Array.Empty<TransponderSatelite>(), true);
    }

    private static PasoSatelite Paso(SateliteAmateur sat, TimeSpan desdeAhora, double elevacion, double az1 = 200.0, double az2 = 40.0)
    {
        return new PasoSatelite(sat, _ahora + desdeAhora, _ahora + desdeAhora + TimeSpan.FromMinutes(10), elevacion, az1, az2);
    }

    private static ConfiguracionSeguimiento Config(params FavoritoSatelite[] favoritos)
    {
        return new ConfiguracionSeguimiento { AntelacionAlertaMinutos = 5, Favoritos = favoritos.ToList() };
    }

    [Fact]
    public void Evaluar_ConPasoDentroDeLaAntelacion_EmiteLaAlertaUnaSolaVez()
    {
        // Arrange
        SateliteAmateur iss = Sat(25544, "ISS");
        List<PasoSatelite> pasos = new() { Paso(iss, TimeSpan.FromMinutes(4), 40.0) };
        ConfiguracionSeguimiento cfg = Config(new FavoritoSatelite { NumeroNorad = 25544 });
        HashSet<(int, DateTime)> avisados = new();

        // Act
        IReadOnlyList<AlertaPaso> primera = EvaluadorAlertasPasos.Evaluar(pasos, _ahora, cfg, _madrid, avisados);
        IReadOnlyList<AlertaPaso> segunda = EvaluadorAlertasPasos.Evaluar(pasos, _ahora.AddSeconds(2), cfg, _madrid, avisados);

        // Assert
        primera.Should().HaveCount(1);
        primera[0].MinutosRestantes.Should().BeApproximately(4.0, 0.01);
        segunda.Should().BeEmpty();
    }

    [Fact]
    public void Evaluar_ConPasoFueraDeLaAntelacion_NoEmiteAlerta()
    {
        // Arrange
        SateliteAmateur iss = Sat(25544, "ISS");
        List<PasoSatelite> pasos = new() { Paso(iss, TimeSpan.FromMinutes(20), 40.0) };

        // Act
        IReadOnlyList<AlertaPaso> alertas = EvaluadorAlertasPasos.Evaluar(pasos, _ahora, Config(new FavoritoSatelite { NumeroNorad = 25544 }), _madrid, new HashSet<(int, DateTime)>());

        // Assert
        alertas.Should().BeEmpty();
    }

    [Fact]
    public void Evaluar_ConLasAlertasDesactivadas_NoMuestraNinguna()
    {
        // Arrange
        SateliteAmateur iss = Sat(25544, "ISS");
        ConfiguracionSeguimiento cfg = Config(new FavoritoSatelite { NumeroNorad = 25544 });
        cfg.AlertasActivadas = false;

        // Act
        IReadOnlyList<AlertaPaso> alertas = EvaluadorAlertasPasos.Evaluar(new[] { Paso(iss, TimeSpan.FromMinutes(1), 40.0) }, _ahora, cfg, _madrid, new HashSet<(int, DateTime)>());

        // Assert
        alertas.Should().BeEmpty();
    }

    [Fact]
    public void Evaluar_ConSateliteQueNoEsFavorito_NoAvisa()
    {
        // Arrange
        SateliteAmateur so50 = Sat(27607, "SO-50");

        // Act
        IReadOnlyList<AlertaPaso> alertas = EvaluadorAlertasPasos.Evaluar(new[] { Paso(so50, TimeSpan.FromMinutes(1), 60.0) }, _ahora, Config(new FavoritoSatelite { NumeroNorad = 25544 }), _madrid, new HashSet<(int, DateTime)>());

        // Assert
        alertas.Should().BeEmpty();
    }

    [Fact]
    public void Evaluar_ConFiltroDeElevacionMinimaDelFavorito_DescartaLosPasosBajos()
    {
        // Arrange
        SateliteAmateur iss = Sat(25544, "ISS");
        ConfiguracionSeguimiento cfg = Config(new FavoritoSatelite { NumeroNorad = 25544, ElevacionMinima = 30.0 });

        // Act
        IReadOnlyList<AlertaPaso> alertas = EvaluadorAlertasPasos.Evaluar(new[] { Paso(iss, TimeSpan.FromMinutes(1), 12.0) }, _ahora, cfg, _madrid, new HashSet<(int, DateTime)>());

        // Assert
        alertas.Should().BeEmpty();
    }

    [Fact]
    public void Cumple_ConSoloAltaElevacion_ExigeAlMenos45Grados()
    {
        // Arrange
        SateliteAmateur iss = Sat(25544, "ISS");
        FavoritoSatelite favorito = new() { NumeroNorad = 25544, SoloAltaElevacion = true };

        // Act
        bool bajo = FiltroPasos.Cumple(Paso(iss, TimeSpan.Zero, 30.0), favorito, _madrid);
        bool alto = FiltroPasos.Cumple(Paso(iss, TimeSpan.Zero, 60.0), favorito, _madrid);

        // Assert
        bajo.Should().BeFalse();
        alto.Should().BeTrue();
    }

    [Fact]
    public void Cumple_ConSoloDia_DescartaPasosNocturnos()
    {
        // Arrange
        SateliteAmateur iss = Sat(25544, "ISS");
        FavoritoSatelite favorito = new() { NumeroNorad = 25544, SoloDia = true };
        PasoSatelite dia = new(iss, new DateTime(2026, 6, 21, 11, 0, 0, DateTimeKind.Utc), new DateTime(2026, 6, 21, 11, 10, 0, DateTimeKind.Utc), 50.0, 200, 40);
        PasoSatelite noche = new(iss, new DateTime(2026, 6, 21, 0, 30, 0, DateTimeKind.Utc), new DateTime(2026, 6, 21, 0, 40, 0, DateTimeKind.Utc), 50.0, 200, 40);

        // Act
        bool deDia = FiltroPasos.Cumple(dia, favorito, _madrid);
        bool deNoche = FiltroPasos.Cumple(noche, favorito, _madrid);

        // Assert
        deDia.Should().BeTrue();
        deNoche.Should().BeFalse();
    }

    [Fact]
    public void PosicionSolar_AlMediodiaDelEquinoccioEnElEcuador_EstaCasiEnElCenit()
    {
        // Act
        double elevacion = PosicionSolar.Elevacion(new DateTime(2026, 3, 20, 12, 0, 0, DateTimeKind.Utc), new Coordenadas(0.0, 0.0));

        // Assert
        elevacion.Should().BeGreaterThan(85.0);
    }

    [Fact]
    public void PosicionSolar_AMedianocheEstaBajoElHorizonte()
    {
        // Act
        double elevacion = PosicionSolar.Elevacion(new DateTime(2026, 3, 20, 0, 0, 0, DateTimeKind.Utc), new Coordenadas(0.0, 0.0));

        // Assert
        elevacion.Should().BeLessThan(-80.0);
    }

    [Theory]
    [InlineData(0.0, "N")]
    [InlineData(90.0, "E")]
    [InlineData(180.0, "S")]
    [InlineData(270.0, "W")]
    [InlineData(355.0, "N")]
    [InlineData(45.0, "NE")]
    public void RosaDeVientos_ConvierteElAzimut(double azimut, string esperado)
    {
        // Act
        string texto = RosaDeVientos.Texto(azimut);

        // Assert
        texto.Should().Be(esperado);
    }

    [Fact]
    public void GenerarIcs_ContieneUnEventoPorPasoConHorasEnUtc()
    {
        // Arrange
        SateliteAmateur iss = Sat(25544, "ISS");
        PasoSatelite paso = new(iss, new DateTime(2026, 6, 21, 18, 30, 15, DateTimeKind.Utc), new DateTime(2026, 6, 21, 18, 40, 45, DateTimeKind.Utc), 62.4, 215.0, 42.0);

        // Act
        string ics = GeneradorCalendarioIcs.Generar(new[] { paso }, _ahora);

        // Assert
        ics.Should().Contain("BEGIN:VEVENT");
        ics.Should().Contain("DTSTART:20260621T183015Z");
        ics.Should().Contain("DTEND:20260621T184045Z");
        ics.Should().Contain("SUMMARY:ISS (62");
        ics.Should().Contain("\r\n");
        ics.Should().EndWith("END:VCALENDAR\r\n");
    }

    [Fact]
    public void GenerarIcs_EscapaLasComasDelNombre()
    {
        // Arrange
        SateliteAmateur raro = Sat(1, "A,B;C");
        PasoSatelite paso = Paso(raro, TimeSpan.FromMinutes(1), 30.0);

        // Act
        string ics = GeneradorCalendarioIcs.Generar(new[] { paso }, _ahora);

        // Assert
        ics.Should().Contain("A\\,B\\;C");
    }

    // ---- Portabilidad ----

    [Fact]
    public void Exportar_SinUbicacion_NoIncluyeLaUbicacionNiLaConfirmacion()
    {
        // Arrange
        ConfiguracionSeguimiento cfg = new() { ConfirmacionZonaDespejadaUtc = _ahora };

        // Act
        string json = PortabilidadAjustesSeguimiento.Exportar(cfg, null);
        ResultadoImportacionAjustes importado = PortabilidadAjustesSeguimiento.Importar(json);

        // Assert
        json.Should().Contain("\"ubicacion\": null");
        importado.Exito.Should().BeTrue();
        importado.Ubicacion.Should().BeNull();
        importado.Ajustes!.ConfirmacionZonaDespejadaUtc.Should().BeNull();
    }

    [Fact]
    public void Exportar_ConUbicacionElegida_LaIncluye()
    {
        // Act
        string json = PortabilidadAjustesSeguimiento.Exportar(new ConfiguracionSeguimiento(), new UbicacionExportada(40.4, -3.7));
        ResultadoImportacionAjustes importado = PortabilidadAjustesSeguimiento.Importar(json);

        // Assert
        importado.Ubicacion.Should().NotBeNull();
        importado.Ubicacion!.Latitud.Should().Be(40.4);
    }

    [Fact]
    public void Importar_ReproduceLosAjustesYLosFavoritos()
    {
        // Arrange
        ConfiguracionSeguimiento cfg = new() { ElevacionMinima = 12.0, OffsetDopplerHz = 120, Favoritos = new List<FavoritoSatelite> { new() { NumeroNorad = 44909, SoloDia = true } } };

        // Act
        ResultadoImportacionAjustes importado = PortabilidadAjustesSeguimiento.Importar(PortabilidadAjustesSeguimiento.Exportar(cfg, null));

        // Assert
        importado.Ajustes!.ElevacionMinima.Should().Be(12.0);
        importado.Ajustes.OffsetDopplerHz.Should().Be(120);
        importado.Ajustes.Favoritos.Should().ContainSingle(f => f.NumeroNorad == 44909 && f.SoloDia);
    }

    [Fact]
    public void Importar_NuncaImportaLosLimitesConfirmadosNiElSeguimientoAutomatico()
    {
        // Arrange
        ConfiguracionSeguimiento cfg = new() { SeguimientoAutomatico = true };
        cfg.Rotor.Activado = true;
        cfg.Rotor.Limites.Configurado = true;

        // Act
        ResultadoImportacionAjustes importado = PortabilidadAjustesSeguimiento.Importar(PortabilidadAjustesSeguimiento.Exportar(cfg, null));

        // Assert
        importado.Ajustes!.Rotor.Limites.Configurado.Should().BeFalse();
        importado.Ajustes.SeguimientoAutomatico.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("no es json")]
    [InlineData("{\"version\": 99, \"ajustes\": {}}")]
    public void Importar_ConArchivoInvalido_Falla(string json)
    {
        // Act
        ResultadoImportacionAjustes importado = PortabilidadAjustesSeguimiento.Importar(json);

        // Assert
        importado.Exito.Should().BeFalse();
    }

    [Fact]
    public void Importar_ConValoresFueraDeRango_Falla()
    {
        // Arrange
        ConfiguracionSeguimiento cfg = new() { IntervaloSegundos = 99.0 };
        string json = PortabilidadAjustesSeguimiento.Exportar(cfg, null);

        // Act
        ResultadoImportacionAjustes importado = PortabilidadAjustesSeguimiento.Importar(json);

        // Assert
        importado.Exito.Should().BeFalse();
        importado.Error.Should().Be("valores_invalidos");
    }

    // ---- Validacion de ajustes y ubicacion ----

    [Fact]
    public void Validar_ConLosValoresPorDefecto_NoDaErrores()
    {
        // Act
        IReadOnlyList<string> errores = new ConfiguracionSeguimiento().Validar();

        // Assert
        errores.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(11.0)]
    public void Validar_ConIntervaloFueraDeRango_DaError(double intervalo)
    {
        // Arrange
        ConfiguracionSeguimiento cfg = new() { IntervaloSegundos = intervalo };

        // Act
        IReadOnlyList<string> errores = cfg.Validar();

        // Assert
        errores.Should().Contain(nameof(ConfiguracionSeguimiento.IntervaloSegundos));
    }

    [Fact]
    public void ConfirmacionVigente_Caduca_A_Las24Horas()
    {
        // Arrange
        ConfiguracionSeguimiento cfg = new() { ConfirmacionZonaDespejadaUtc = _ahora };

        // Act
        bool a23 = cfg.ConfirmacionVigente(_ahora.AddHours(23));
        bool a25 = cfg.ConfirmacionVigente(_ahora.AddHours(25));

        // Assert
        a23.Should().BeTrue();
        a25.Should().BeFalse();
    }

    [Fact]
    public void Resolver_SinUbicacionConfigurada_DevuelveNull()
    {
        // Act
        Coordenadas? c = UbicacionEstacion.Resolver(new RadioAficionado.Dominio.Configuracion.ConfiguracionEstacion());

        // Assert
        c.Should().BeNull();
    }

    [Fact]
    public void Resolver_ConLocalizador_DevuelveElCentroDelCuadrado()
    {
        // Act
        Coordenadas? c = UbicacionEstacion.Resolver(new RadioAficionado.Dominio.Configuracion.ConfiguracionEstacion { Localizador = "IN80DK" });

        // Assert
        c.Should().NotBeNull();
        c!.Value.Latitud.Should().BeApproximately(40.4, 0.2);
        c.Value.Longitud.Should().BeApproximately(-3.7, 0.2);
    }

    [Fact]
    public void Resolver_ConCoordenadasExactas_TienenPrioridadSobreElLocalizador()
    {
        // Act
        Coordenadas? c = UbicacionEstacion.Resolver(new RadioAficionado.Dominio.Configuracion.ConfiguracionEstacion { Localizador = "IN80DK", LatitudEstacion = 10.0, LongitudEstacion = 20.0 });

        // Assert
        c!.Value.Latitud.Should().Be(10.0);
        c.Value.Longitud.Should().Be(20.0);
    }

    [Fact]
    public void Resolver_ConLocalizadorInvalido_DevuelveNull()
    {
        // Act
        Coordenadas? c = UbicacionEstacion.Resolver(new RadioAficionado.Dominio.Configuracion.ConfiguracionEstacion { Localizador = "ZZZ" });

        // Assert
        c.Should().BeNull();
    }
}

/// <summary>Filtro por franja horaria.</summary>
public sealed class FiltroFranjaHorariaTests
{
    private static PasoSatelite PasoALas(int hora)
    {
        SateliteAmateur sat = new(1, "S", "S-X", Array.Empty<TransponderSatelite>(), true);
        DateTime aos = new(2026, 6, 21, hora, 15, 0, DateTimeKind.Utc);
        return new PasoSatelite(sat, aos, aos.AddMinutes(10), 30.0, 100, 200);
    }

    [Theory]
    [InlineData(8, 20, 10, true)]
    [InlineData(8, 20, 7, false)]
    [InlineData(8, 20, 20, false)]
    [InlineData(22, 6, 23, true)]
    [InlineData(22, 6, 3, true)]
    [InlineData(22, 6, 12, false)]
    [InlineData(0, 0, 12, true)]
    public void Cumple_SegunLaFranjaIncluidoElCruceDeMedianoche(int desde, int hasta, int hora, bool esperado)
    {
        // Act
        bool cumple = FiltroFranjaHoraria.Cumple(PasoALas(hora), desde, hasta);

        // Assert
        cumple.Should().Be(esperado);
    }
}
