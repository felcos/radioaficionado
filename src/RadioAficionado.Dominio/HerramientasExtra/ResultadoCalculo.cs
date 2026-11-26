namespace RadioAficionado.Dominio.HerramientasExtra;

/// <summary>Un valor numerico de un calculo, con su clave de texto (i18n) y su unidad.</summary>
/// <param name="Clave">Clave estable del valor (por ejemplo <c>LongitudTotal</c>); la interfaz la traduce.</param>
/// <param name="Valor">Valor numerico.</param>
/// <param name="Unidad">Unidad (<c>m</c>, <c>dB</c>, <c>W</c>, ...), vacia si no tiene.</param>
public sealed record ValorCalculado(string Clave, double Valor, string Unidad);

/// <summary>
/// Resultado de una calculadora: valores, formulas usadas, hipotesis y avisos. Un calculo rechazado lleva <see cref="Valido"/> en falso, el
/// campo culpable y un codigo de error traducible. Los textos de formulas son expresiones y los de aviso, claves traducibles.
/// </summary>
public sealed class ResultadoCalculo
{
    private ResultadoCalculo(bool valido, string? campo, string? codigoError, IReadOnlyList<ValorCalculado> valores,
        IReadOnlyList<string> formulas, IReadOnlyList<string> hipotesis, IReadOnlyList<string> avisos, bool esEstimacion)
    {
        Valido = valido;
        Campo = campo;
        CodigoError = codigoError;
        Valores = valores;
        Formulas = formulas;
        Hipotesis = hipotesis;
        Avisos = avisos;
        EsEstimacion = esEstimacion;
    }

    /// <summary>Indica si el calculo se pudo hacer.</summary>
    public bool Valido { get; }

    /// <summary>Campo de entrada culpable cuando el calculo se rechaza.</summary>
    public string? Campo { get; }

    /// <summary>Codigo de error traducible (<c>Calc_Err_*</c>) cuando el calculo se rechaza.</summary>
    public string? CodigoError { get; }

    /// <summary>Valores calculados.</summary>
    public IReadOnlyList<ValorCalculado> Valores { get; }

    /// <summary>Formulas aplicadas, en texto plano.</summary>
    public IReadOnlyList<string> Formulas { get; }

    /// <summary>Hipotesis usadas (por ejemplo <c>FactorVelocidad=0,95</c>).</summary>
    public IReadOnlyList<string> Hipotesis { get; }

    /// <summary>Claves de aviso (<c>Calc_Aviso_*</c>).</summary>
    public IReadOnlyList<string> Avisos { get; }

    /// <summary>True si el resultado es una estimacion (extrapolacion, tabla orientativa).</summary>
    public bool EsEstimacion { get; }

    /// <summary>Busca un valor por su clave.</summary>
    /// <param name="clave">Clave del valor.</param>
    /// <returns>El valor, o null si no existe.</returns>
    public double? Obtener(string clave)
    {
        foreach (ValorCalculado v in Valores)
        {
            if (string.Equals(v.Clave, clave, StringComparison.Ordinal))
            {
                return v.Valor;
            }
        }

        return null;
    }

    /// <summary>Crea un resultado correcto.</summary>
    /// <param name="valores">Valores.</param>
    /// <param name="formulas">Formulas.</param>
    /// <param name="hipotesis">Hipotesis.</param>
    /// <param name="avisos">Avisos.</param>
    /// <param name="esEstimacion">Si es una estimacion.</param>
    /// <returns>El resultado.</returns>
    public static ResultadoCalculo Correcto(IReadOnlyList<ValorCalculado> valores, IReadOnlyList<string> formulas,
        IReadOnlyList<string> hipotesis, IReadOnlyList<string>? avisos = null, bool esEstimacion = false)
    {
        return new ResultadoCalculo(true, null, null, valores, formulas, hipotesis, avisos ?? Array.Empty<string>(), esEstimacion);
    }

    /// <summary>Crea un resultado rechazado.</summary>
    /// <param name="campo">Campo culpable.</param>
    /// <param name="codigoError">Codigo de error traducible.</param>
    /// <returns>El resultado.</returns>
    public static ResultadoCalculo Rechazado(string campo, string codigoError)
    {
        return new ResultadoCalculo(false, campo, codigoError, Array.Empty<ValorCalculado>(), Array.Empty<string>(),
            Array.Empty<string>(), Array.Empty<string>(), false);
    }
}

/// <summary>Constantes y utilidades numericas comunes de las calculadoras.</summary>
public static class ConstantesCalculo
{
    /// <summary>Velocidad de la luz en el vacio, en metros por segundo.</summary>
    public const double VelocidadLuz = 299_792_458.0;

    /// <summary>Media longitud de onda en metros para 1 MHz (c / 2 / 1e6).</summary>
    public const double MediaOndaMetrosMhz = 149.896229;

    /// <summary>Longitud de onda en metros para 1 MHz.</summary>
    public const double OndaMetrosMhz = 299.792458;

    /// <summary>Metros que tiene un pie.</summary>
    public const double MetrosPorPie = 0.3048;

    /// <summary>Longitud minima realista de un elemento, en metros (por debajo se rechaza).</summary>
    public const double LongitudMinimaMetros = 0.01;

    /// <summary>Indica si un numero es finito y mayor que cero.</summary>
    /// <param name="valor">Valor a comprobar.</param>
    /// <returns>True si es positivo y finito.</returns>
    public static bool EsPositivo(double valor) => double.IsFinite(valor) && valor > 0;
}
