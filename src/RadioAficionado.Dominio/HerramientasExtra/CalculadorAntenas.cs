using System.Globalization;

namespace RadioAficionado.Dominio.HerramientasExtra;

/// <summary>Elemento de un yagi: nombre, longitud total y posicion a lo largo del boom desde el reflector.</summary>
/// <param name="Nombre">Rol (<c>Reflector</c>, <c>Excitado</c>, <c>Director1</c>, ...).</param>
/// <param name="LongitudMetros">Longitud total del elemento.</param>
/// <param name="PosicionMetros">Posicion desde el reflector.</param>
public sealed record ElementoYagi(string Nombre, double LongitudMetros, double PosicionMetros);

/// <summary>Resultado del calculo de un yagi.</summary>
/// <param name="Resultado">Valores, formulas, hipotesis y avisos.</param>
/// <param name="Elementos">Elementos calculados.</param>
/// <param name="ElementosUsados">Numero de elementos finalmente usado (puede diferir del pedido).</param>
public sealed record ResultadoYagi(ResultadoCalculo Resultado, IReadOnlyList<ElementoYagi> Elementos, int ElementosUsados);

/// <summary>
/// Motor propio de calculo de antenas: dipolo de media onda, vertical de cuarto de onda, yagi por tablas de diseno orientativas y
/// baluns de cable. Formulas cerradas en funcion de la frecuencia y el factor de velocidad o de acortamiento.
/// </summary>
public static class CalculadorAntenas
{
    /// <summary>Factor de acortamiento por defecto de dipolos y verticales (efecto de extremo, hilo desnudo).</summary>
    public const double FactorAcortamientoPorDefecto = 0.95;

    /// <summary>Numero minimo de elementos de la tabla de yagis.</summary>
    public const int YagiMinimoElementos = 2;

    /// <summary>Numero maximo de elementos de la tabla de yagis.</summary>
    public const int YagiMaximoElementos = 6;

    // Tabla orientativa en longitudes de onda (lambda): longitud de cada elemento y posicion desde el reflector.
    // Valores tipicos de diseno publicados en la literatura de aficionados; son una aproximacion, no una simulacion (ver ADR de herramientas extra).
    private static readonly (string Nombre, double Longitud, double Posicion)[] TablaYagi =
    {
        ("Reflector", 0.495, 0.00),
        ("Excitado", 0.473, 0.20),
        ("Director1", 0.440, 0.35),
        ("Director2", 0.435, 0.60),
        ("Director3", 0.430, 0.85),
        ("Director4", 0.425, 1.15),
    };

    // Ganancia orientativa en dBi para 2..6 elementos.
    private static readonly double[] GananciaYagiDbi = { 6.0, 8.0, 9.5, 10.5, 11.5 };

    /// <summary>Calcula un dipolo de media onda.</summary>
    /// <param name="frecuenciaMhz">Frecuencia de resonancia en MHz (mayor que 0).</param>
    /// <param name="factor">Factor de acortamiento / velocidad del hilo (0,5 a 1).</param>
    /// <returns>Longitud total y de cada brazo.</returns>
    public static ResultadoCalculo Dipolo(double frecuenciaMhz, double factor = FactorAcortamientoPorDefecto)
    {
        ResultadoCalculo? error = Validar(frecuenciaMhz, factor);
        if (error is not null)
        {
            return error;
        }

        double total = ConstantesCalculo.MediaOndaMetrosMhz * factor / frecuenciaMhz;
        if (total < ConstantesCalculo.LongitudMinimaMetros)
        {
            return ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_LongitudIrreal");
        }

        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("LongitudTotal", total, "m"),
                new ValorCalculado("LongitudBrazo", total / 2, "m"),
                new ValorCalculado("LongitudTotalPies", total / ConstantesCalculo.MetrosPorPie, "ft"),
            },
            new[] { "L = 149.896 x k / f(MHz)  [m]", "L_brazo = L / 2" },
            new[] { Hip("FactorVelocidad", factor), Hip("FrecuenciaMhz", frecuenciaMhz) },
            Avisos(total));
    }

    /// <summary>Calcula una vertical de cuarto de onda.</summary>
    /// <param name="frecuenciaMhz">Frecuencia de resonancia en MHz (mayor que 0).</param>
    /// <param name="factor">Factor de acortamiento / velocidad (0,5 a 1).</param>
    /// <returns>Longitud del radiador y de los radiales.</returns>
    public static ResultadoCalculo Vertical(double frecuenciaMhz, double factor = FactorAcortamientoPorDefecto)
    {
        ResultadoCalculo? error = Validar(frecuenciaMhz, factor);
        if (error is not null)
        {
            return error;
        }

        double largo = ConstantesCalculo.MediaOndaMetrosMhz / 2 * factor / frecuenciaMhz;
        if (largo < ConstantesCalculo.LongitudMinimaMetros)
        {
            return ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_LongitudIrreal");
        }

        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("LongitudRadiador", largo, "m"),
                new ValorCalculado("LongitudRadial", largo * 1.05, "m"),
                new ValorCalculado("LongitudRadiadorPies", largo / ConstantesCalculo.MetrosPorPie, "ft"),
            },
            new[] { "L = 74.948 x k / f(MHz)  [m]", "L_radial = 1.05 x L" },
            new[] { Hip("FactorVelocidad", factor), Hip("FrecuenciaMhz", frecuenciaMhz) },
            Avisos(largo));
    }

    /// <summary>Propone un yagi de 2 a 6 elementos a partir de la tabla de diseno.</summary>
    /// <param name="frecuenciaMhz">Frecuencia central en MHz (mayor que 0).</param>
    /// <param name="elementos">Numero de elementos pedido; fuera de 2-6 se ofrece el mas cercano.</param>
    /// <returns>Elementos con longitud y posicion y ganancia orientativa.</returns>
    public static ResultadoYagi Yagi(double frecuenciaMhz, int elementos)
    {
        if (!ConstantesCalculo.EsPositivo(frecuenciaMhz))
        {
            return new ResultadoYagi(ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_FrecuenciaInvalida"), Array.Empty<ElementoYagi>(), 0);
        }

        int usados = Math.Clamp(elementos, YagiMinimoElementos, YagiMaximoElementos);
        double lambda = ConstantesCalculo.OndaMetrosMhz / frecuenciaMhz;
        List<ElementoYagi> lista = new();
        for (int i = 0; i < usados; i++)
        {
            lista.Add(new ElementoYagi(TablaYagi[i].Nombre, TablaYagi[i].Longitud * lambda, TablaYagi[i].Posicion * lambda));
        }

        if (lista[0].LongitudMetros < ConstantesCalculo.LongitudMinimaMetros)
        {
            return new ResultadoYagi(ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_LongitudIrreal"), Array.Empty<ElementoYagi>(), 0);
        }

        List<string> avisos = new() { "Calc_Aviso_Orientativo", "Calc_Aviso_YagiTabla" };
        if (usados != elementos)
        {
            avisos.Add("Calc_Aviso_YagiElementosAjustado");
        }

        double boom = lista[usados - 1].PosicionMetros;
        ResultadoCalculo res = ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("GananciaOrientativa", GananciaYagiDbi[usados - 2], "dBi"),
                new ValorCalculado("LongitudBoom", boom, "m"),
                new ValorCalculado("Elementos", usados, string.Empty),
            },
            new[] { "L_elemento = coef x lambda;  lambda = 299.792 / f(MHz)", "posicion = pos x lambda" },
            new[] { Hip("FrecuenciaMhz", frecuenciaMhz), Hip("Lambda", lambda), "Margen=longitud +-5 %, ganancia +-1.5 dB" },
            avisos,
            esEstimacion: true);
        return new ResultadoYagi(res, lista, usados);
    }

    /// <summary>Calcula la relacion de transformacion necesaria entre dos impedancias y el balun recomendado.</summary>
    /// <param name="impedanciaOrigenOhm">Impedancia del origen (mayor que 0).</param>
    /// <param name="impedanciaCargaOhm">Impedancia de la carga (mayor que 0).</param>
    /// <returns>Relacion exacta, la normalizada mas cercana y el tipo.</returns>
    public static ResultadoCalculo RelacionBalun(double impedanciaOrigenOhm, double impedanciaCargaOhm)
    {
        if (!ConstantesCalculo.EsPositivo(impedanciaOrigenOhm))
        {
            return ResultadoCalculo.Rechazado("impedanciaOrigenOhm", "Calc_Err_ImpedanciaInvalida");
        }

        if (!ConstantesCalculo.EsPositivo(impedanciaCargaOhm))
        {
            return ResultadoCalculo.Rechazado("impedanciaCargaOhm", "Calc_Err_ImpedanciaInvalida");
        }

        double relacion = Math.Max(impedanciaOrigenOhm, impedanciaCargaOhm) / Math.Min(impedanciaOrigenOhm, impedanciaCargaOhm);
        double[] normalizadas = { 1, 2, 4, 6, 9, 12, 16, 25, 49 };
        double cercana = normalizadas[0];
        foreach (double n in normalizadas)
        {
            if (Math.Abs(Math.Log(n / relacion)) < Math.Abs(Math.Log(cercana / relacion)))
            {
                cercana = n;
            }
        }

        double roeResidual = Math.Max(relacion / cercana, cercana / relacion);
        List<string> avisos = new() { "Calc_Aviso_Orientativo" };
        if (roeResidual > 1.5)
        {
            avisos.Add("Calc_Aviso_BalunSinRelacionNormal");
        }

        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("RelacionExacta", relacion, ":1"),
                new ValorCalculado("RelacionNormalizada", cercana, ":1"),
                new ValorCalculado("RoeResidual", roeResidual, string.Empty),
            },
            new[] { "n = max(Z1,Z2) / min(Z1,Z2)", "ROE residual = max(n / n_norm, n_norm / n)" },
            new[] { Hip("ImpedanciaOrigenOhm", impedanciaOrigenOhm), Hip("ImpedanciaCargaOhm", impedanciaCargaOhm) },
            avisos);
    }

    /// <summary>Calcula la longitud de los baluns de cable coaxial habituales (choke de cuarto de onda y U de media onda 4:1).</summary>
    /// <param name="frecuenciaMhz">Frecuencia en MHz (mayor que 0).</param>
    /// <param name="factorVelocidadCable">Factor de velocidad del cable (0,5 a 1).</param>
    /// <returns>Longitudes electricas fisicas del cable.</returns>
    public static ResultadoCalculo LongitudBalunCable(double frecuenciaMhz, double factorVelocidadCable)
    {
        ResultadoCalculo? error = Validar(frecuenciaMhz, factorVelocidadCable);
        if (error is not null)
        {
            return error;
        }

        double cuarto = ConstantesCalculo.MediaOndaMetrosMhz / 2 * factorVelocidadCable / frecuenciaMhz;
        double media = cuarto * 2;
        if (cuarto < ConstantesCalculo.LongitudMinimaMetros)
        {
            return ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_LongitudIrreal");
        }

        return ResultadoCalculo.Correcto(
            new[]
            {
                new ValorCalculado("LongitudCuartoOnda", cuarto, "m"),
                new ValorCalculado("LongitudMediaOnda", media, "m"),
            },
            new[] { "L_1/4 = 74.948 x VF / f(MHz)  [m]", "L_1/2 = 149.896 x VF / f(MHz)  [m]" },
            new[] { Hip("FactorVelocidadCable", factorVelocidadCable), Hip("FrecuenciaMhz", frecuenciaMhz) },
            Avisos(cuarto));
    }

    private static ResultadoCalculo? Validar(double frecuenciaMhz, double factor)
    {
        if (!ConstantesCalculo.EsPositivo(frecuenciaMhz))
        {
            return ResultadoCalculo.Rechazado("frecuenciaMhz", "Calc_Err_FrecuenciaInvalida");
        }

        if (!double.IsFinite(factor) || factor < 0.5 || factor > 1.0)
        {
            return ResultadoCalculo.Rechazado("factor", "Calc_Err_FactorInvalido");
        }

        return null;
    }

    private static string[] Avisos(double longitudMetros)
    {
        return longitudMetros < 0.1
            ? new[] { "Calc_Aviso_Orientativo", "Calc_Aviso_LongitudMuyCorta" }
            : new[] { "Calc_Aviso_Orientativo" };
    }

    private static string Hip(string nombre, double valor)
    {
        return nombre + "=" + valor.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
