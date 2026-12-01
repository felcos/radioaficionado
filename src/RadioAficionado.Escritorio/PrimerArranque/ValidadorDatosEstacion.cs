using System.Text.RegularExpressions;

namespace RadioAficionado.Escritorio.PrimerArranque;

/// <summary>Validacion ligera de indicativo y localizador Maidenhead para el asistente (el vacio es valido: se puede omitir).</summary>
public static partial class ValidadorDatosEstacion
{
    [GeneratedRegex(@"^[A-Z0-9]{1,3}[0-9][A-Z0-9]{0,3}[A-Z](/[A-Z0-9]{1,4})?$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronIndicativo();

    [GeneratedRegex(@"^[A-R]{2}[0-9]{2}([A-X]{2}([0-9]{2})?)?$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronLocalizador();

    /// <summary>Comprueba el formato de un indicativo (por ejemplo EA4IPV o EA4IPV/P). Vacio = valido.</summary>
    /// <param name="indicativo">Texto introducido.</param>
    /// <returns>Verdadero si esta vacio o tiene un formato plausible.</returns>
    public static bool IndicativoValido(string? indicativo)
    {
        return string.IsNullOrWhiteSpace(indicativo) || PatronIndicativo().IsMatch(indicativo.Trim().ToUpperInvariant());
    }

    /// <summary>Comprueba el formato de un localizador Maidenhead de 4, 6 u 8 caracteres. Vacio = valido.</summary>
    /// <param name="localizador">Texto introducido.</param>
    /// <returns>Verdadero si esta vacio o tiene un formato valido.</returns>
    public static bool LocalizadorValido(string? localizador)
    {
        return string.IsNullOrWhiteSpace(localizador) || PatronLocalizador().IsMatch(localizador.Trim().ToUpperInvariant());
    }
}
