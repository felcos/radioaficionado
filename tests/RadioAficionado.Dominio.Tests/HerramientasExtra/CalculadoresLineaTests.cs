using FluentAssertions;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Dominio.Tests.HerramientasExtra;

/// <summary>Casos de referencia de ROE, perdidas de linea, cables y calculadoras complementarias.</summary>
public sealed class CalculadoresLineaTests
{
    [Theory]
    [InlineData(1.5, 0.2, 13.979, 4.0)]
    [InlineData(2.0, 1.0 / 3.0, 9.542, 11.111)]
    [InlineData(3.0, 0.5, 6.021, 25.0)]
    [InlineData(1.2, 1.0 / 11.0, 20.828, 0.826)]
    [InlineData(10.0, 9.0 / 11.0, 1.743, 66.942)]
    public void ConvertirRoe_ValoresDeReferencia_CoincideConLaTeoria(double roe, double rho, double perdidaRetornoDb, double reflejadaPorcentaje)
    {
        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.ConvertirRoe(roe);

        // Assert
        r.Obtener("CoeficienteReflexion")!.Value.Should().BeApproximately(rho, rho * 0.01);
        r.Obtener("PerdidaRetorno")!.Value.Should().BeApproximately(perdidaRetornoDb, perdidaRetornoDb * 0.01);
        r.Obtener("PotenciaReflejadaPorcentaje")!.Value.Should().BeApproximately(reflejadaPorcentaje, reflejadaPorcentaje * 0.01);
    }

    [Fact]
    public void ConvertirRoe_RoeUno_DiceQueLaPerdidaDeRetornoEsInfinita()
    {
        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.ConvertirRoe(1);

        // Assert
        r.Valido.Should().BeTrue();
        r.Avisos.Should().Contain("Calc_Aviso_RoeUno");
    }

    [Theory]
    [InlineData(0.99)]
    [InlineData(0)]
    [InlineData(double.NaN)]
    public void ConvertirRoe_RoeMenorDeUno_SeRechaza(double roe)
    {
        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.ConvertirRoe(roe);

        // Assert
        r.CodigoError.Should().Be("Calc_Err_RoeInvalida");
    }

    [Fact]
    public void RoeDesdePotencias_CienDirectaYCuatroReflejada_DaRoeUnoCinco()
    {
        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.RoeDesdePotencias(100, 4);

        // Assert
        r.Obtener("Roe")!.Value.Should().BeApproximately(1.5, 1e-9);
    }

    [Fact]
    public void RoeDesdePotencias_ReflejadaMayorQueDirecta_SeRechaza()
    {
        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.RoeDesdePotencias(10, 12);

        // Assert
        r.CodigoError.Should().Be("Calc_Err_ReflejadaInvalida");
    }

    [Theory]
    [InlineData(1.0, 1.5)]
    [InlineData(0.5, 2.0)]
    [InlineData(3.0, 3.0)]
    [InlineData(0.2, 5.0)]
    [InlineData(2.0, 1.2)]
    public void PerdidaTotalConRoe_ContraElBalanceDePotenciasDeLaLinea_CoincideConMenosDeCincoCentesimasDeDb(double perdidaAdaptadaDb, double roe)
    {
        // Arrange: se propagan a mano las ondas directa y reflejada de la carga al generador.
        double rho = (roe - 1) / (roe + 1);
        double a = Math.Pow(10, perdidaAdaptadaDb / 10);
        double directaEnCarga = 1.0;
        double reflejadaEnCarga = rho * rho;
        double directaEnEntrada = directaEnCarga * a;
        double reflejadaEnEntrada = reflejadaEnCarga / a;
        double potenciaEntrada = directaEnEntrada - reflejadaEnEntrada;
        double potenciaCarga = directaEnCarga - reflejadaEnCarga;
        double esperadoDb = 10 * Math.Log10(potenciaEntrada / potenciaCarga);

        // Act
        double total = CalculadorLineaTransmision.PerdidaTotalConRoe(perdidaAdaptadaDb, roe);

        // Assert
        total.Should().BeApproximately(esperadoDb, 0.05);
        total.Should().BeGreaterThanOrEqualTo(perdidaAdaptadaDb);
    }

    [Fact]
    public void PerdidaTotalConRoe_RoeUnoYPerdidaUnDb_NoAnadePerdida()
    {
        // Act
        double total = CalculadorLineaTransmision.PerdidaTotalConRoe(1.0, 1.0);

        // Assert
        total.Should().BeApproximately(1.0, 1e-9);
    }

    [Theory]
    [InlineData("RG-58", 100, 4.9)]
    [InlineData("RG-213", 100, 1.9)]
    [InlineData("LMR-400", 150, 1.5)]
    [InlineData("RG-8X", 400, 8.0)]
    [InlineData("RG-58", 10, 1.4)]
    public void Interpolar_EnUnNodoDeLaTabla_DevuelveElValorDeCatalogoConvertidoADbPor100Metros(string id, double mhz, double dbPor100Pies)
    {
        // Arrange
        TipoCable cable = CatalogoCables.PorDefecto.Buscar(id)!;

        // Act
        AtenuacionCable a = CatalogoCables.Interpolar(cable, mhz);

        // Assert
        a.AtenuacionDb100m.Should().BeApproximately(dbPor100Pies / 0.3048, 1e-6);
        a.EsExtrapolacion.Should().BeFalse();
    }

    [Fact]
    public void Interpolar_EntreDosNodos_QuedaEntreLosValoresVecinos()
    {
        // Arrange
        TipoCable cable = CatalogoCables.PorDefecto.Buscar("RG-213")!;

        // Act
        AtenuacionCable a = CatalogoCables.Interpolar(cable, 14.2);

        // Assert
        a.AtenuacionDb100m.Should().BeInRange(0.6 / 0.3048, 1.3 / 0.3048);
        (a.AtenuacionDb100m * 30 / 100).Should().BeApproximately(0.699, 0.02);
    }

    [Fact]
    public void Interpolar_FueraDelRangoDeLaTabla_ExtrapolaYLoMarca()
    {
        // Arrange
        TipoCable cable = CatalogoCables.PorDefecto.Buscar("LMR-400")!;

        // Act
        AtenuacionCable a = CatalogoCables.Interpolar(cable, 2400);

        // Assert
        a.EsExtrapolacion.Should().BeTrue();
        a.AtenuacionDb100m.Should().BeGreaterThan(3.9 / 0.3048);
    }

    [Fact]
    public void PerdidaDeLinea_ConRoeYPotencia_DaPerdidaTotalYPotenciaEnAntena()
    {
        // Arrange
        TipoCable cable = CatalogoCables.PorDefecto.Buscar("RG-58")!;

        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.PerdidaDeLinea(cable, 30.48, 100, 3.0, 100);

        // Assert
        r.Obtener("PerdidaAdaptada")!.Value.Should().BeApproximately(4.9, 0.01);
        r.Obtener("PerdidaTotal")!.Value.Should().BeGreaterThan(4.9);
        r.Obtener("PerdidaExtraRoe")!.Value.Should().BeApproximately(r.Obtener("PerdidaTotal")!.Value - 4.9, 0.01);
        double esperadaAntena = 100 * Math.Pow(10, -r.Obtener("PerdidaTotal")!.Value / 10);
        r.Obtener("PotenciaEnAntena")!.Value.Should().BeApproximately(esperadaAntena, 1e-6);
        r.Formulas.Should().HaveCountGreaterThan(2);
    }

    [Fact]
    public void PerdidaDeLinea_SinRoe_LaPerdidaTotalEsLaAdaptada()
    {
        // Arrange
        TipoCable cable = CatalogoCables.PorDefecto.Buscar("RG-213")!;

        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.PerdidaDeLinea(cable, 30, 14.2, null, null);

        // Assert
        r.Obtener("PerdidaExtraRoe")!.Value.Should().BeApproximately(0, 1e-9);
        r.Obtener("PotenciaEnAntena").Should().BeNull();
    }

    [Fact]
    public void PerdidaDeLinea_FrecuenciaFueraDeLaTabla_MarcaEstimacion()
    {
        // Arrange
        TipoCable cable = CatalogoCables.PorDefecto.Buscar("RG-58")!;

        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.PerdidaDeLinea(cable, 10, 5000, null, null);

        // Assert
        r.EsEstimacion.Should().BeTrue();
        r.Avisos.Should().Contain("Calc_Aviso_Extrapolacion");
    }

    [Theory]
    [InlineData(0, 10, 14.0, 1.0, "frecuenciaMhz")]
    [InlineData(10, 0, 14.0, 1.0, "longitudMetros")]
    [InlineData(10, 10, 14.0, 0.5, "roe")]
    public void PerdidaDeLinea_EntradaImposible_SeRechazaConElCampo(double mhzInvalida, double longitud, double mhz, double roe, string campo)
    {
        // Arrange
        TipoCable cable = CatalogoCables.PorDefecto.Buscar("RG-58")!;
        double frecuencia = campo == "frecuenciaMhz" ? mhzInvalida : mhz;

        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.PerdidaDeLinea(cable, longitud == 0 ? 0 : 10, frecuencia, roe, null);

        // Assert
        r.Valido.Should().BeFalse();
        r.Campo.Should().Be(campo);
    }

    [Fact]
    public void CompararCables_Rg58YLmr400_ElSegundoPierdeMenos()
    {
        // Arrange
        CatalogoCables c = CatalogoCables.PorDefecto;

        // Act
        ResultadoCalculo r = CalculadorLineaTransmision.CompararCables(c.Buscar("RG-58")!, c.Buscar("LMR-400")!, 20, 144, 1.5);

        // Assert
        r.Obtener("Diferencia")!.Value.Should().BeGreaterThan(1);
        r.Obtener("PotenciaRelativaB")!.Value.Should().BeGreaterThan(100);
    }

    [Fact]
    public void ConPersonalizados_CableValido_SeAnadeYUnoInvalidoSeDescartaConMotivo()
    {
        // Arrange
        string json = "[{\"id\":\"MI-CABLE\",\"nombre\":\"Mi cable\",\"impedanciaOhm\":50,\"factorVelocidad\":0.8,\"puntos\":[{\"mhz\":10,\"dbPor100m\":1},{\"mhz\":100,\"dbPor100m\":4}]},{\"id\":\"MALO\",\"impedanciaOhm\":-1,\"factorVelocidad\":0.8,\"puntos\":[]}]";

        // Act
        CatalogoCables c = CatalogoCables.PorDefecto.ConPersonalizados(json, out IReadOnlyList<string> errores);

        // Assert
        c.Buscar("mi-cable")!.EsPersonalizado.Should().BeTrue();
        c.Buscar("MALO").Should().BeNull();
        errores.Should().ContainSingle().Which.Should().Be("Calc_Err_CableInvalido");
        CatalogoCables.PorDefecto.Buscar("MI-CABLE").Should().BeNull();
    }

    [Fact]
    public void ConPersonalizados_JsonIlegible_DevuelveElMismoCatalogoYAvisa()
    {
        // Act
        CatalogoCables c = CatalogoCables.PorDefecto.ConPersonalizados("{no es json", out IReadOnlyList<string> errores);

        // Assert
        c.Should().BeSameAs(CatalogoCables.PorDefecto);
        errores.Should().Contain("Calc_Err_CablesFormato");
    }

    [Fact]
    public void AcopladorL_CincuentaADoscientosEn7Mhz_DaLosValoresDeReferencia()
    {
        // Act
        ResultadoCalculo r = CalculadorComplementario.AcopladorL(7.1, 50, 200);

        // Assert
        r.Obtener("FactorQ")!.Value.Should().BeApproximately(Math.Sqrt(3), 1e-9);
        r.Obtener("PasoBajoInductanciaSerie")!.Value.Should().BeApproximately(1941, 1941 * 0.01);
        r.Obtener("PasoBajoCondensadorParalelo")!.Value.Should().BeApproximately(194.1, 194.1 * 0.01);
    }

    [Theory]
    [InlineData(3.7, 50, 450)]
    [InlineData(14.2, 25, 50)]
    [InlineData(144.0, 50, 12.5)]
    [InlineData(1.9, 10, 1000)]
    [InlineData(28.5, 75, 300)]
    public void AcopladorL_CualquierPar_CumpleQueElProductoDeReactanciasEsElProductoDeResistencias(double mhz, double origen, double carga)
    {
        // Act
        ResultadoCalculo r = CalculadorComplementario.AcopladorL(mhz, origen, carga);

        // Assert
        (r.Obtener("ReactanciaSerie")!.Value * r.Obtener("ReactanciaParalelo")!.Value).Should().BeApproximately(origen * carga, origen * carga * 0.001);
    }

    [Fact]
    public void AcopladorL_ResistenciasIguales_NoHaceFaltaAcoplador()
    {
        // Act
        ResultadoCalculo r = CalculadorComplementario.AcopladorL(7.1, 50, 50);

        // Assert
        r.CodigoError.Should().Be("Calc_Err_NoHaceFaltaAcoplador");
    }

    [Fact]
    public void BobinaDeCarga_3Mhz7Y300Ohm_DaLaInductanciaDeReferencia()
    {
        // Act
        ResultadoCalculo r = CalculadorComplementario.BobinaDeCarga(3.7, 300);

        // Assert
        r.Obtener("Inductancia")!.Value.Should().BeApproximately(12.904, 12.904 * 0.01);
    }

    [Fact]
    public void Radiales_ElevadosOSobreElSuelo_RecomiendaMasEnElSuelo()
    {
        // Act
        ResultadoCalculo suelo = CalculadorComplementario.Radiales(7.1, false);
        ResultadoCalculo elevados = CalculadorComplementario.Radiales(7.1, true);

        // Assert
        suelo.Obtener("RadialesRecomendado").Should().Be(16);
        elevados.Obtener("RadialesRecomendado").Should().Be(4);
        suelo.Obtener("LongitudRadial")!.Value.Should().BeApproximately(11.08, 0.05);
    }

    [Theory]
    [InlineData(10, 30, 35.6)]
    [InlineData(0, 0, 0)]
    [InlineData(2, 2, 11.65)]
    [InlineData(100, 100, 82.4)]
    [InlineData(1000, 10, 143.3)]
    public void Horizonte_AlturasDeReferencia_DaElAlcanceConRefraccion(double a, double b, double kmEsperados)
    {
        // Act
        ResultadoCalculo r = CalculadorComplementario.Horizonte(a, b);

        // Assert
        r.Obtener("AlcanceRadioelectrico")!.Value.Should().BeApproximately(kmEsperados, Math.Max(0.05, kmEsperados * 0.01));
    }

    [Fact]
    public void Horizonte_AlturaNegativa_SeRechaza()
    {
        // Act
        ResultadoCalculo r = CalculadorComplementario.Horizonte(-1, 10);

        // Assert
        r.CodigoError.Should().Be("Calc_Err_AlturaInvalida");
    }

    [Fact]
    public void TrazarRoe_PuntosDeEjemplo_DaMejorFrecuenciaYAnchoDeBanda()
    {
        // Arrange
        IReadOnlyList<PuntoRoe> puntos = CalculadorComplementario.LeerPuntosRoe("7.0 2.8\n7.05 1.9\n7.1 1.3\n7.15 1.7\n7.2 2.4\n7.3 3.5", out IReadOnlyList<int> malas);

        // Act
        ResultadoTrazadoRoe r = CalculadorComplementario.TrazarRoe(puntos, 2.0, malas);

        // Assert
        r.Resultado.Obtener("FrecuenciaMejorAdaptacion").Should().Be(7.1);
        r.Resultado.Obtener("RoeMinima").Should().Be(1.3);
        r.Resultado.Obtener("AnchoDeBanda")!.Value.Should().BeApproximately(0.127, 0.001);
        r.Resultado.Obtener("FrecuenciaInicioBanda")!.Value.Should().BeApproximately(7.0444, 0.001);
    }

    [Fact]
    public void LeerPuntosRoe_LineasConComaDecimalYBasura_LeeLasBuenasYNumeraLasMalas()
    {
        // Act
        IReadOnlyList<PuntoRoe> puntos = CalculadorComplementario.LeerPuntosRoe("7,05;1,9\nhola mundo\n7.1\t1.3\n\n7.2 0.5", out IReadOnlyList<int> malas);

        // Assert
        puntos.Should().HaveCount(2);
        puntos[0].Roe.Should().Be(1.9);
        malas.Should().Equal(2, 5);
    }

    [Fact]
    public void TrazarRoe_UnSoloPunto_SeRechaza()
    {
        // Act
        ResultadoTrazadoRoe r = CalculadorComplementario.TrazarRoe(new[] { new PuntoRoe(7.1, 1.3) }, 2.0);

        // Assert
        r.Resultado.CodigoError.Should().Be("Calc_Err_PocosPuntos");
    }

    [Fact]
    public void TrazarRoe_NingunPuntoCumpleElLimite_AvisaDeQueNoHayBanda()
    {
        // Act
        ResultadoTrazadoRoe r = CalculadorComplementario.TrazarRoe(new[] { new PuntoRoe(7.0, 5), new PuntoRoe(7.1, 4) }, 2.0);

        // Assert
        r.Resultado.Avisos.Should().Contain("Calc_Aviso_RoeSinBanda");
        r.Resultado.Obtener("AnchoDeBanda").Should().Be(0);
    }
}
