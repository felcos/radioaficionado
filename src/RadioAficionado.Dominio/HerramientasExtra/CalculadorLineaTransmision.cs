using System.Globalization;

namespace RadioAficionado.Dominio.HerramientasExtra;

/// <summary>
/// Calculos de linea de transmision: perdida adaptada por cable, perdida extra por ROE (formula de la perdida total de ARRL),
/// potencia que llega a la antena y conversion entre ROE, coeficiente de reflexion y perdida de retorno.
/// </summary>
public static class CalculadorLineaTransmision
{
    /// <summary>Convierte ROE (SWR) en modulo del coeficiente de reflexion.</summary>
    /// <param name="roe">ROE, mayor o igual que 1.</param>
    /// <returns>Coeficiente de reflexion entre 0 y 1.</returns>
    public static double CoeficienteDesdeRoe(double roe) => (roe - 1) / (roe + 1);

    /// <summary>Convierte un coeficiente de reflexion en ROE.</summary>
    /// <param name="rho">Modulo del coeficiente, de 0 a menos de 1.</param>
    /// <returns>ROE.</returns>
    public static double RoeDesdeCoeficiente(double rho) => (1 + rho) / (1 - rho);

    /// <summary>Convierte ROE en perdida de retorno en dB (infinito si la ROE es 1).</summary>
    /// <param name="roe">ROE, mayor o igual que 1.</param>
    /// <returns>Perdida de retorno en dB.</returns>
    public static double PerdidaRetornoDesdeRoe(double roe)
    {
        double rho = CoeficienteDesdeRoe(roe);
        return rho <= 0 ? double.PositiveInfinity : -20 * Math.Log10(rho);
    }

    /// <summary>Convierte entre ROE, coeficiente de reflexion y perdida de retorno a partir de la ROE.</summary>
    /// <param name="roe">ROE, mayor o igual que 1.</param>
    /// <returns>Coeficiente, perdida de retorno y potencia reflejada en porcentaje.</returns>
    public static ResultadoCalculo ConvertirRoe(double roe)
    {
        if (!double.IsFinite(roe) || roe < 1)
        {
            return ResultadoCalculo.Rechazado("roe", "Calc_Err_RoeInvalida");
        }

        double rho = CoeficienteDesdeRoe(roe);
        double rl = PerdidaRetornoDesdeRoe(roe);
        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("CoeficienteReflexion", rho, string.Empty),
                new ValorCalculado("PerdidaRetorno", double.IsInfinity(rl) ? 999 : rl, "dB"),
                new ValorCalculado("PotenciaReflejadaPorcentaje", rho * rho * 100, "%"),
            },
            new[] { "rho = (ROE - 1) / (ROE + 1)", "RL = -20 x log10(rho)", "P_refl = rho^2" },
            new[] { Hip("Roe", roe) },
            double.IsInfinity(rl) ? new[] { "Calc_Aviso_RoeUno" } : null);
    }

    /// <summary>Calcula la ROE a partir de las potencias directa y reflejada.</summary>
    /// <param name="potenciaDirecta">Potencia directa (mayor que 0).</param>
    /// <param name="potenciaReflejada">Potencia reflejada (de 0 a menos que la directa).</param>
    /// <returns>ROE, coeficiente y perdida de retorno.</returns>
    public static ResultadoCalculo RoeDesdePotencias(double potenciaDirecta, double potenciaReflejada)
    {
        if (!ConstantesCalculo.EsPositivo(potenciaDirecta))
        {
            return ResultadoCalculo.Rechazado("potenciaDirecta", "Calc_Err_PotenciaInvalida");
        }

        if (!double.IsFinite(potenciaReflejada) || potenciaReflejada < 0 || potenciaReflejada >= potenciaDirecta)
        {
            return ResultadoCalculo.Rechazado("potenciaReflejada", "Calc_Err_ReflejadaInvalida");
        }

        double rho = Math.Sqrt(potenciaReflejada / potenciaDirecta);
        double roe = RoeDesdeCoeficiente(rho);
        ResultadoCalculo conversion = ConvertirRoe(roe);
        List<ValorCalculado> valores = new() { new ValorCalculado("Roe", roe, string.Empty) };
        valores.AddRange(conversion.Valores);
        return ResultadoCalculo.Correcto(
            valores,
            new[] { "rho = sqrt(P_refl / P_dir)", "ROE = (1 + rho) / (1 - rho)" },
            new[] { Hip("PotenciaDirecta", potenciaDirecta), Hip("PotenciaReflejada", potenciaReflejada) },
            conversion.Avisos);
    }

    /// <summary>Calcula la perdida de un cable y la potencia que llega a la antena.</summary>
    /// <param name="cable">Tipo de cable.</param>
    /// <param name="longitudMetros">Longitud en metros (mayor que 0).</param>
    /// <param name="frecuenciaMhz">Frecuencia en MHz (mayor que 0).</param>
    /// <param name="roe">ROE en la carga, o null para ignorarla (mayor o igual que 1).</param>
    /// <param name="potenciaEntradaVatios">Potencia a la entrada del cable, o null para no calcular la de antena.</param>
    /// <returns>Perdida adaptada, extra por ROE, total y potencia en antena.</returns>
    public static ResultadoCalculo PerdidaDeLinea(TipoCable cable, double longitudMetros, double frecuenciaMhz, double? roe, double? potenciaEntradaVatios)
    {
        ArgumentNullException.ThrowIfNull(cable);
        if (!ConstantesCalculo.EsPositivo(frecuenciaMhz))
        {
            return ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_FrecuenciaInvalida");
        }

        if (!ConstantesCalculo.EsPositivo(longitudMetros))
        {
            return ResultadoCalculo.Rechazado("longitudMetros", "Calc_Err_LongitudInvalida");
        }

        if (roe.HasValue && (!double.IsFinite(roe.Value) || roe.Value < 1))
        {
            return ResultadoCalculo.Rechazado("roe", "Calc_Err_RoeInvalida");
        }

        if (potenciaEntradaVatios.HasValue && !ConstantesCalculo.EsPositivo(potenciaEntradaVatios.Value))
        {
            return ResultadoCalculo.Rechazado("potenciaEntradaVatios", "Calc_Err_PotenciaInvalida");
        }

        AtenuacionCable atenuacion = CatalogoCables.Interpolar(cable, frecuenciaMhz);
        double adaptada = atenuacion.AtenuacionDb100m * longitudMetros / 100.0;
        double total = adaptada;
        List<string> avisos = new() { "Calc_Aviso_Orientativo" };
        List<string> formulas = new() { "A = a(f) x L / 100  [dB]" };
        List<string> hipotesis = new()
        {
            "Cable=" + cable.Id,
            "ImpedanciaOhm=" + cable.ImpedanciaOhm.ToString("0.##", CultureInfo.InvariantCulture),
            Hip("a_dB100m", atenuacion.AtenuacionDb100m),
        };
        if (atenuacion.EsExtrapolacion)
        {
            avisos.Add("Calc_Aviso_Extrapolacion");
        }

        if (roe.HasValue && roe.Value > 1)
        {
            total = PerdidaTotalConRoe(adaptada, roe.Value);
            formulas.Add("A_total = 10 x log10[(k^2 - rho^2) / (k x (1 - rho^2))],  k = 10^(A/10)");
            hipotesis.Add(Hip("Roe", roe.Value));
        }

        List<ValorCalculado> valores = new()
        {
            new ValorCalculado("PerdidaAdaptada", adaptada, "dB"),
            new ValorCalculado("PerdidaExtraRoe", total - adaptada, "dB"),
            new ValorCalculado("PerdidaTotal", total, "dB"),
        };
        if (potenciaEntradaVatios.HasValue)
        {
            double enAntena = potenciaEntradaVatios.Value * Math.Pow(10, -total / 10);
            valores.Add(new ValorCalculado("PotenciaEnAntena", enAntena, "W"));
            valores.Add(new ValorCalculado("PotenciaPerdida", potenciaEntradaVatios.Value - enAntena, "W"));
            formulas.Add("P_antena = P_entrada x 10^(-A_total / 10)");
        }

        return ResultadoCalculo.Correcto(valores, formulas, hipotesis, avisos, atenuacion.EsExtrapolacion);
    }

    /// <summary>Perdida total en dB de una linea con perdida adaptada y ROE en la carga (formula de ARRL).</summary>
    /// <param name="perdidaAdaptadaDb">Perdida adaptada (en dB, mayor o igual que 0).</param>
    /// <param name="roeCarga">ROE en la carga (mayor o igual que 1).</param>
    /// <returns>Perdida total en dB.</returns>
    public static double PerdidaTotalConRoe(double perdidaAdaptadaDb, double roeCarga)
    {
        double rho = CoeficienteDesdeRoe(roeCarga);
        double k = Math.Pow(10, perdidaAdaptadaDb / 10);
        return 10 * Math.Log10(((k * k) - (rho * rho)) / (k * (1 - (rho * rho))));
    }

    /// <summary>Compara dos cables con la misma longitud y frecuencia: diferencia de perdida en dB y de potencia en antena.</summary>
    /// <param name="a">Primer cable.</param>
    /// <param name="b">Segundo cable.</param>
    /// <param name="longitudMetros">Longitud en metros.</param>
    /// <param name="frecuenciaMhz">Frecuencia en MHz.</param>
    /// <param name="roe">ROE opcional.</param>
    /// <returns>Perdida de cada uno y diferencia (a menos b).</returns>
    public static ResultadoCalculo CompararCables(TipoCable a, TipoCable b, double longitudMetros, double frecuenciaMhz, double? roe)
    {
        ResultadoCalculo ra = PerdidaDeLinea(a, longitudMetros, frecuenciaMhz, roe, null);
        if (!ra.Valido)
        {
            return ra;
        }

        ResultadoCalculo rb = PerdidaDeLinea(b, longitudMetros, frecuenciaMhz, roe, null);
        if (!rb.Valido)
        {
            return rb;
        }

        double ta = ra.Obtener("PerdidaTotal") ?? 0;
        double tb = rb.Obtener("PerdidaTotal") ?? 0;
        List<string> avisos = new() { "Calc_Aviso_Orientativo" };
        foreach (string x in ra.Avisos.Concat(rb.Avisos))
        {
            if (!avisos.Contains(x))
            {
                avisos.Add(x);
            }
        }

        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("PerdidaCableA", ta, "dB"),
                new ValorCalculado("PerdidaCableB", tb, "dB"),
                new ValorCalculado("Diferencia", ta - tb, "dB"),
                new ValorCalculado("PotenciaRelativaB", Math.Pow(10, (ta - tb) / 10) * 100, "%"),
            },
            new[] { "Diferencia = A_total(A) - A_total(B)", "P_rel(B) = 10^(Diferencia/10) x 100" },
            new[] { "CableA=" + a.Id, "CableB=" + b.Id, Hip("LongitudMetros", longitudMetros), Hip("FrecuenciaMhz", frecuenciaMhz) },
            avisos,
            ra.EsEstimacion || rb.EsEstimacion);
    }

    private static string Hip(string nombre, double valor)
    {
        return nombre + "=" + valor.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
