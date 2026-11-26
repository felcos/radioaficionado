using FluentAssertions;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Tests.Calidad;

/// <summary>Emparejado, normalizacion, extras, sensibilidad, fusion y politica de carga del banco de pruebas.</summary>
public sealed class ComparadorYCalculosTests
{
    private static MensajeReferencia M(string periodo, string texto, int hz, int snr = -10, string origen = "x") =>
        new(periodo, ModoOperacion.FT8, texto, hz, snr, 0.1, origen);

    // ---------------------------------------------------------------- normalizacion

    [Theory]
    [InlineData("cq  dl1abc   jo31", "CQ DL1ABC JO31")]
    [InlineData("  K1ABC W9XYZ -10 ", "K1ABC W9XYZ -10")]
    [InlineData("", "")]
    public void Normalizar_MayusculasYEspacios_DevuelveTextoCanonico(string entrada, string esperado)
    {
        // Act
        string resultado = NormalizadorMensajes.Normalizar(entrada);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Theory]
    [InlineData("<...> PD1BU JO21", "PE2K PD1BU JO21", true)]
    [InlineData("E21EIC/8 <PD1BU> 73", "E21EIC/8 PD1BU 73", true)]
    [InlineData("CQ DL1ABC JO31", "CQ DL1ABD JO31", false)]
    [InlineData("CQ DL1ABC", "CQ DL1ABC JO31", false)]
    public void Coinciden_ComodinDeHashParcial_ComparaPorPalabras(string a, string b, bool esperado)
    {
        // Act
        bool resultado = NormalizadorMensajes.Coinciden(a, b);

        // Assert
        resultado.Should().Be(esperado);
    }

    [Theory]
    [InlineData("CQ DX LZ5UY KN22", true)]
    [InlineData("K1LNF OM3WBY KN08", true)]
    [InlineData("EA7GRD ON6IG R-12", true)]
    [InlineData("M0JUE RU3FM RR73", true)]
    [InlineData("XXXX YYYY ZZZZ", false)]
    [InlineData("QWERTY", false)]
    [InlineData("#@! 123 456", false)]
    public void EsPlausible_SintaxisDeMensajeEstandar_ClasificaExtras(string texto, bool esperado)
    {
        // Act
        bool resultado = ClasificadorExtras.EsPlausible(texto);

        // Assert
        resultado.Should().Be(esperado);
    }

    // ---------------------------------------------------------------- emparejado

    [Fact]
    public void Comparar_MismoMensajeYFrecuenciaCercana_Coincide()
    {
        // Arrange
        MensajeReferencia[] referencia = { M("p1", "CQ DL1ABC JO31", 1000) };
        MensajeReferencia[] obtenidos = { M("p1", "cq dl1abc jo31", 1006) };

        // Act
        ResultadoEmparejado r = ComparadorDecodificaciones.Comparar(referencia, obtenidos);

        // Assert
        r.Coincidencias.Should().HaveCount(1);
        r.Perdidos.Should().BeEmpty();
        r.Extras.Should().BeEmpty();
    }

    [Fact]
    public void Comparar_FrecuenciaFueraDeTolerancia_EsPerdidoYExtra()
    {
        // Arrange
        MensajeReferencia[] referencia = { M("p1", "CQ DL1ABC JO31", 1000) };
        MensajeReferencia[] obtenidos = { M("p1", "CQ DL1ABC JO31", 1011) };

        // Act
        ResultadoEmparejado r = ComparadorDecodificaciones.Comparar(referencia, obtenidos);

        // Assert
        r.Coincidencias.Should().BeEmpty();
        r.Perdidos.Should().HaveCount(1);
        r.Extras.Should().HaveCount(1);
    }

    [Fact]
    public void Comparar_PeriodoDistinto_NoCoincide()
    {
        // Arrange
        MensajeReferencia[] referencia = { M("p1", "CQ DL1ABC JO31", 1000) };
        MensajeReferencia[] obtenidos = { M("p2", "CQ DL1ABC JO31", 1000) };

        // Act
        ResultadoEmparejado r = ComparadorDecodificaciones.Comparar(referencia, obtenidos);

        // Assert
        r.Coincidencias.Should().BeEmpty();
    }

    [Fact]
    public void Comparar_VariosCandidatos_ElegiMasCercanoEnFrecuencia()
    {
        // Arrange: el mismo texto dos veces en el periodo; cada uno debe emparejar con el suyo.
        MensajeReferencia[] referencia = { M("p1", "CQ DL1ABC JO31", 1000), M("p1", "CQ DL1ABC JO31", 1500) };
        MensajeReferencia[] obtenidos = { M("p1", "CQ DL1ABC JO31", 1503), M("p1", "CQ DL1ABC JO31", 998) };

        // Act
        ResultadoEmparejado r = ComparadorDecodificaciones.Comparar(referencia, obtenidos);

        // Assert
        r.Coincidencias.Should().HaveCount(2);
        r.Coincidencias.Should().OnlyContain(p => Math.Abs(p.Referencia.FrecuenciaHz - p.Obtenido.FrecuenciaHz) <= 3);
    }

    [Fact]
    public void Comparar_OrdenDeEntradaDistinto_DaElMismoResultado()
    {
        // Arrange
        List<MensajeReferencia> referencia = new() { M("p1", "A1AA B2BB JN11", 400), M("p1", "C3CC D4DD -07", 900), M("p2", "CQ E5EE JO22", 1200) };
        List<MensajeReferencia> obtenidos = new() { M("p1", "A1AA B2BB JN11", 402), M("p2", "CQ E5EE JO22", 1203), M("p2", "XX1XX YY2YY RR73", 2000) };

        // Act
        ResultadoEmparejado a = ComparadorDecodificaciones.Comparar(referencia, obtenidos);
        referencia.Reverse();
        obtenidos.Reverse();
        ResultadoEmparejado b = ComparadorDecodificaciones.Comparar(referencia, obtenidos);

        // Assert
        b.Coincidencias.Count.Should().Be(a.Coincidencias.Count);
        b.Perdidos.Select(x => x.Texto).Should().BeEquivalentTo(a.Perdidos.Select(x => x.Texto));
        b.Extras.Select(x => x.Texto).Should().BeEquivalentTo(a.Extras.Select(x => x.Texto));
    }

    [Fact]
    public void Comparar_CasoEscritoAMano_DaRecuentosEsperados()
    {
        // Arrange: 4 en la referencia, 3 recuperados, 1 extra.
        MensajeReferencia[] referencia =
        {
            M("p1", "CQ DL1ABC JO31", 500), M("p1", "K1ABC W9XYZ -10", 900), M("p1", "<...> PD1BU JO21", 1300), M("p1", "EA7AAA ON6BBB R-05", 1700)
        };
        MensajeReferencia[] obtenidos =
        {
            M("p1", "CQ DL1ABC JO31", 500), M("p1", "K1ABC W9XYZ -10", 901), M("p1", "PE2K PD1BU JO21", 1299), M("p1", "ZZ9ZZ YY9YY JJ99", 2500)
        };

        // Act
        ResultadoEmparejado r = ComparadorDecodificaciones.Comparar(referencia, obtenidos);

        // Assert
        r.Coincidencias.Should().HaveCount(3);
        r.Perdidos.Should().ContainSingle().Which.Texto.Should().Be("EA7AAA ON6BBB R-05");
        r.Extras.Should().ContainSingle();
    }

    // ---------------------------------------------------------------- sensibilidad

    [Fact]
    public void Sensibilidad_CurvaMonotona_InterpolaUmbrales()
    {
        // Arrange: -22 dB 0 %, -20 dB 50 %, -18 dB 100 %.
        List<IntentoSensibilidad> intentos = new();
        intentos.AddRange(Enumerable.Repeat(new IntentoSensibilidad(-22, false), 10));
        intentos.AddRange(Enumerable.Repeat(new IntentoSensibilidad(-20, true), 5));
        intentos.AddRange(Enumerable.Repeat(new IntentoSensibilidad(-20, false), 5));
        intentos.AddRange(Enumerable.Repeat(new IntentoSensibilidad(-18, true), 10));

        // Act
        CurvaSensibilidad curva = CalculadorSensibilidad.Calcular(intentos);

        // Assert
        curva.Puntos.Should().HaveCount(3);
        curva.Umbral50.Should().Be(-20);
        curva.Umbral90.Should().BeApproximately(-18.4, 0.01);
    }

    [Fact]
    public void Sensibilidad_NuncaAlcanzaElNivel_DevuelveNulo()
    {
        // Act
        CurvaSensibilidad curva = CalculadorSensibilidad.Calcular(new[] { new IntentoSensibilidad(-10, false), new IntentoSensibilidad(-12, false) });

        // Assert
        curva.Umbral50.Should().BeNull();
        curva.Umbral90.Should().BeNull();
    }

    [Fact]
    public void Sensibilidad_SinDatos_NoLanzaYDevuelveVacio()
    {
        // Act
        CurvaSensibilidad curva = CalculadorSensibilidad.Calcular(Array.Empty<IntentoSensibilidad>());

        // Assert
        curva.Puntos.Should().BeEmpty();
        curva.Umbral50.Should().BeNull();
    }

    [Fact]
    public void Sensibilidad_TodoSeDecodifica_UmbralEsElNivelMasBajo()
    {
        // Act
        CurvaSensibilidad curva = CalculadorSensibilidad.Calcular(new[] { new IntentoSensibilidad(-24, true), new IntentoSensibilidad(-20, true) });

        // Assert
        curva.Umbral50.Should().Be(-24);
        curva.Umbral90.Should().Be(-24);
    }

    // ---------------------------------------------------------------- fusion

    [Fact]
    public void Fusionar_MismoMensajeEnDosFuentes_AparecePorUnaVezConLasDosFuentes()
    {
        // Arrange
        Dictionary<string, IReadOnlyList<MensajeReferencia>> fuentes = new()
        {
            ["propio"] = new[] { M("p1", "CQ DL1ABC JO31", 1000), M("p1", "SOLO PROPIO JO11", 2000) },
            ["externo"] = new[] { M("p1", "CQ DL1ABC JO31", 1004), M("p1", "SOLO EXT JN22", 600) }
        };

        // Act
        IReadOnlyList<MensajeFusionado> r = FusionadorDecodificaciones.Fusionar(fuentes);

        // Assert
        r.Should().HaveCount(3);
        r.Single(x => x.Mensaje.Texto.Contains("DL1ABC")).Fuentes.Should().BeEquivalentTo(new[] { "externo", "propio" });
    }

    [Fact]
    public void Fusionar_MismoTextoEnOtraFrecuencia_NoSeFusiona()
    {
        // Arrange
        Dictionary<string, IReadOnlyList<MensajeReferencia>> fuentes = new()
        {
            ["propio"] = new[] { M("p1", "CQ DL1ABC JO31", 1000) },
            ["externo"] = new[] { M("p1", "CQ DL1ABC JO31", 1500) }
        };

        // Act
        IReadOnlyList<MensajeFusionado> r = FusionadorDecodificaciones.Fusionar(fuentes);

        // Assert
        r.Should().HaveCount(2);
    }

    // ---------------------------------------------------------------- politica de carga

    [Fact]
    public void PoliticaCarga_CargaBaja_NoCambiaNada()
    {
        // Arrange
        FlujoCarga[] flujos = { new("a", 5, 3, 0.2), new("b", 1, 3, 0.2) };

        // Act
        ResultadoPoliticaCarga r = PoliticaCarga.Decidir(flujos, 0.8);

        // Assert
        r.Decisiones.Should().OnlyContain(d => d.ProfundidadNueva == 3);
        r.Avisos.Should().BeEmpty();
    }

    [Fact]
    public void PoliticaCarga_Sobrecarga_ReduceAntesLosMenosPrioritarios()
    {
        // Arrange
        FlujoCarga[] flujos = { new("principal", 10, 3, 0.4), new("secundario", 1, 3, 0.4), new("terciario", 2, 3, 0.4) };

        // Act
        ResultadoPoliticaCarga r = PoliticaCarga.Decidir(flujos, 0.9);

        // Assert
        r.CargaTotalEstimada.Should().BeLessThanOrEqualTo(0.9);
        r.Decisiones.Single(d => d.Id == "principal").ProfundidadNueva.Should().Be(3, "el flujo prioritario se conserva");
        r.Decisiones.Single(d => d.Id == "secundario").ProfundidadNueva.Should().BeLessThan(3);
        r.Avisos.Should().Contain(a => a.StartsWith("profundidad_reducida:secundario", StringComparison.Ordinal));
    }

    [Fact]
    public void PoliticaCarga_NoBastaConLaProfundidad_AvisaDeRiesgoDeSaltarPeriodos()
    {
        // Arrange
        FlujoCarga[] flujos = { new("a", 1, 3, 1.5), new("b", 2, 3, 1.5) };

        // Act
        ResultadoPoliticaCarga r = PoliticaCarga.Decidir(flujos, 0.8);

        // Assert
        r.Decisiones.Should().OnlyContain(d => d.ProfundidadNueva == 1);
        r.Avisos.Should().Contain("carga_insuficiente_riesgo_de_saltar_periodos");
    }
}
