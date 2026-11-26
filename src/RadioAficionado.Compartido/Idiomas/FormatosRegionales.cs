using System.Globalization;

namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Formatos de fecha, numero y frecuencia segun la cultura activa. Los indicativos y los localizadores NO pasan
/// por aqui: nunca se alteran ni se traducen.
/// </summary>
public static class FormatosRegionales
{
    /// <summary>
    /// Cultura de formato para un codigo de idioma registrado (cae a la cultura invariante si no existe).
    /// </summary>
    /// <param name="codigo">Codigo de idioma.</param>
    /// <returns>Cultura de formato.</returns>
    public static CultureInfo Cultura(string? codigo)
    {
        try
        {
            return string.IsNullOrWhiteSpace(codigo) ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(codigo);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    /// <summary>
    /// Formatea una fecha y hora corta segun la cultura (UTC explicito para el radioaficionado).
    /// </summary>
    /// <param name="fecha">Fecha.</param>
    /// <param name="cultura">Cultura de formato.</param>
    /// <returns>Texto, por ejemplo <c>24/11/2026 18:30</c> o <c>11/24/2026 18:30</c>.</returns>
    public static string FechaHora(DateTimeOffset fecha, CultureInfo cultura)
    {
        ArgumentNullException.ThrowIfNull(cultura);
        return fecha.UtcDateTime.ToString("g", cultura);
    }

    /// <summary>
    /// Formatea una fecha larga segun la cultura.
    /// </summary>
    /// <param name="fecha">Fecha.</param>
    /// <param name="cultura">Cultura de formato.</param>
    /// <returns>Texto de fecha larga.</returns>
    public static string FechaLarga(DateTimeOffset fecha, CultureInfo cultura)
    {
        ArgumentNullException.ThrowIfNull(cultura);
        return fecha.UtcDateTime.ToString("D", cultura);
    }

    /// <summary>
    /// Formatea un numero con los separadores de la cultura.
    /// </summary>
    /// <param name="valor">Valor.</param>
    /// <param name="decimales">Numero de decimales.</param>
    /// <param name="cultura">Cultura de formato.</param>
    /// <returns>Numero formateado.</returns>
    public static string Numero(double valor, int decimales, CultureInfo cultura)
    {
        ArgumentNullException.ThrowIfNull(cultura);
        return valor.ToString("N" + Math.Max(decimales, 0), cultura);
    }

    /// <summary>
    /// Formatea una frecuencia en hercios como MHz con los separadores de la cultura (por ejemplo <c>14,074 MHz</c>).
    /// </summary>
    /// <param name="hercios">Frecuencia en Hz.</param>
    /// <param name="cultura">Cultura de formato.</param>
    /// <returns>Texto con unidad.</returns>
    public static string FrecuenciaMhz(long hercios, CultureInfo cultura)
    {
        ArgumentNullException.ThrowIfNull(cultura);
        return (hercios / 1_000_000.0).ToString("0.000", cultura) + " MHz";
    }
}
