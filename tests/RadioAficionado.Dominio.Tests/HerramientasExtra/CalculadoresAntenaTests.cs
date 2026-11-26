using FluentAssertions;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Dominio.Tests.HerramientasExtra;

/// <summary>
/// Casos de referencia de las calculadoras de antena: las formulas clasicas publicadas (468/f pies para el dipolo, 234/f pies para la
/// vertical) con una tolerancia del 1 %, y la tabla de diseno del yagi reproducida exactamente.
/// </summary>
public sealed class CalculadoresAntenaTests
{
    private static double PiesAMetros(double pies) => pies * ConstantesCalculo.MetrosPorPie;

    [Theory]
    [InlineData(3.6)]
    [InlineData(7.1)]
    [InlineData(14.2)]
    [InlineData(21.2)]
    [InlineData(28.5)]
    [InlineData(145.0)]
    public void Dipolo_FrecuenciaDeReferencia_CoincideConLaFormulaPublicadaDentroDelUnoPorCiento(double mhz)
    {
        // Arrange
        double esperado = PiesAMetros(468.0 / mhz);

        // Act
        ResultadoCalculo r = CalculadorAntenas.Dipolo(mhz);

        // Assert
        r.Valido.Should().BeTrue();
        r.Obtener("LongitudTotal")!.Value.Should().BeApproximately(esperado, esperado * 0.01);
    }

    [Fact]
    public void Dipolo_7MhzCon095_DaLongitudTotalYBrazosYMuestraLasHipotesis()
    {
        // Act
        ResultadoCalculo r = CalculadorAntenas.Dipolo(7.1, 0.95);

        // Assert
        r.Obtener("LongitudBrazo")!.Value.Should().BeApproximately(r.Obtener("LongitudTotal")!.Value / 2, 1e-9);
        r.Hipotesis.Should().Contain(h => h.StartsWith("FactorVelocidad=0.95", StringComparison.Ordinal));
        r.Formulas.Should().NotBeEmpty();
        r.Valores.Should().OnlyContain(v => v.Unidad.Length > 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-7)]
    [InlineData(double.NaN)]
    public void Dipolo_FrecuenciaNoPositiva_SeRechazaConMensaje(double mhz)
    {
        // Act
        ResultadoCalculo r = CalculadorAntenas.Dipolo(mhz);

        // Assert
        r.Valido.Should().BeFalse();
        r.CodigoError.Should().Be("Calc_Err_FrecuenciaInvalida");
        r.Campo.Should().Be("frecuenciaMhz");
    }

    [Fact]
    public void Dipolo_FactorFueraDeRango_SeRechaza()
    {
        // Act
        ResultadoCalculo r = CalculadorAntenas.Dipolo(7.1, 1.4);

        // Assert
        r.CodigoError.Should().Be("Calc_Err_FactorInvalido");
    }

    [Fact]
    public void Dipolo_LongitudMenorDeUnCentimetro_SeRechazaComoIrreal()
    {
        // Act
        ResultadoCalculo r = CalculadorAntenas.Dipolo(1_000_000);

        // Assert
        r.CodigoError.Should().Be("Calc_Err_LongitudIrreal");
    }

    [Theory]
    [InlineData(1.9)]
    [InlineData(3.6)]
    [InlineData(7.1)]
    [InlineData(14.2)]
    [InlineData(28.5)]
    public void Vertical_FrecuenciaDeReferencia_CoincideConLaFormulaPublicadaDentroDelUnoPorCiento(double mhz)
    {
        // Arrange
        double esperado = PiesAMetros(234.0 / mhz);

        // Act
        ResultadoCalculo r = CalculadorAntenas.Vertical(mhz);

        // Assert
        r.Obtener("LongitudRadiador")!.Value.Should().BeApproximately(esperado, esperado * 0.01);
    }

    [Theory]
    [InlineData(50.0, 200.0, 4.0)]
    [InlineData(50.0, 450.0, 9.0)]
    [InlineData(50.0, 50.0, 1.0)]
    [InlineData(50.0, 12.5, 4.0)]
    [InlineData(50.0, 800.0, 16.0)]
    [InlineData(75.0, 300.0, 4.0)]
    public void RelacionBalun_ImpedanciasDeReferencia_DevuelveLaRelacionNormalizada(double origen, double carga, double esperada)
    {
        // Act
        ResultadoCalculo r = CalculadorAntenas.RelacionBalun(origen, carga);

        // Assert
        r.Obtener("RelacionNormalizada").Should().Be(esperada);
        r.Obtener("RoeResidual")!.Value.Should().BeApproximately(1.0, 0.01);
    }

    [Fact]
    public void RelacionBalun_RelacionSinBalunNormal_AvisaDeRoeResidualAlta()
    {
        // Act
        ResultadoCalculo r = CalculadorAntenas.RelacionBalun(50, 5000);

        // Assert
        r.Avisos.Should().Contain("Calc_Aviso_BalunSinRelacionNormal");
    }

    [Fact]
    public void RelacionBalun_ImpedanciaCero_SeRechaza()
    {
        // Act
        ResultadoCalculo r = CalculadorAntenas.RelacionBalun(50, 0);

        // Assert
        r.CodigoError.Should().Be("Calc_Err_ImpedanciaInvalida");
        r.Campo.Should().Be("impedanciaCargaOhm");
    }

    [Theory]
    [InlineData(3.6, 0.66)]
    [InlineData(7.1, 0.66)]
    [InlineData(14.2, 0.66)]
    [InlineData(14.2, 0.85)]
    [InlineData(28.5, 0.78)]
    public void LongitudBalunCable_FrecuenciaYFactorDeReferencia_EsMediaOndaPorElFactorDeVelocidad(double mhz, double vf)
    {
        // Arrange
        double esperadoMedia = 149.896229 * vf / mhz;

        // Act
        ResultadoCalculo r = CalculadorAntenas.LongitudBalunCable(mhz, vf);

        // Assert
        r.Obtener("LongitudMediaOnda")!.Value.Should().BeApproximately(esperadoMedia, esperadoMedia * 0.01);
        r.Obtener("LongitudCuartoOnda")!.Value.Should().BeApproximately(esperadoMedia / 2, esperadoMedia * 0.005);
    }

    [Theory]
    [InlineData(50.1, 2)]
    [InlineData(144.3, 3)]
    [InlineData(144.3, 5)]
    [InlineData(432.1, 4)]
    [InlineData(28.5, 6)]
    public void Yagi_FrecuenciaYElementos_ReproduceLaTablaDeDiseno(double mhz, int elementos)
    {
        // Arrange
        double[] coeficientes = { 0.495, 0.473, 0.440, 0.435, 0.430, 0.425 };
        double[] posiciones = { 0.00, 0.20, 0.35, 0.60, 0.85, 1.15 };
        double lambda = 299.792458 / mhz;

        // Act
        ResultadoYagi y = CalculadorAntenas.Yagi(mhz, elementos);

        // Assert
        y.ElementosUsados.Should().Be(elementos);
        y.Elementos.Should().HaveCount(elementos);
        for (int i = 0; i < elementos; i++)
        {
            y.Elementos[i].LongitudMetros.Should().BeApproximately(coeficientes[i] * lambda, 1e-9);
            y.Elementos[i].PosicionMetros.Should().BeApproximately(posiciones[i] * lambda, 1e-9);
        }

        y.Resultado.EsEstimacion.Should().BeTrue();
        y.Resultado.Avisos.Should().Contain("Calc_Aviso_YagiTabla");
        y.Resultado.Obtener("GananciaOrientativa").Should().BeGreaterThan(5);
    }

    [Theory]
    [InlineData(9, 6)]
    [InlineData(1, 2)]
    [InlineData(0, 2)]
    public void Yagi_ElementosFueraDeLimite_OfreceElMasCercanoYAvisa(int pedidos, int esperados)
    {
        // Act
        ResultadoYagi y = CalculadorAntenas.Yagi(144.3, pedidos);

        // Assert
        y.ElementosUsados.Should().Be(esperados);
        y.Resultado.Avisos.Should().Contain("Calc_Aviso_YagiElementosAjustado");
    }

    [Fact]
    public void Yagi_FrecuenciaInvalida_SeRechaza()
    {
        // Act
        ResultadoYagi y = CalculadorAntenas.Yagi(-1, 3);

        // Assert
        y.Resultado.Valido.Should().BeFalse();
        y.Elementos.Should().BeEmpty();
    }
}
