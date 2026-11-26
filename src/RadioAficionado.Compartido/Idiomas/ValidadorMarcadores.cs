using System.Text.RegularExpressions;

namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Extrae y compara los marcadores de formato de un texto traducible (<c>{cantidad}</c>, <c>{0}</c>), para
/// que una traduccion no pierda ni desordene valores.
/// </summary>
public static partial class ValidadorMarcadores
{
    [GeneratedRegex(@"\{([A-Za-z0-9_]+)(?:[:,][^}]*)?\}", RegexOptions.CultureInvariant)]
    private static partial Regex PatronMarcador();

    /// <summary>
    /// Devuelve los nombres de marcador de un texto, ordenados y sin repetidos.
    /// </summary>
    /// <param name="texto">Texto a analizar.</param>
    /// <returns>Lista de marcadores.</returns>
    public static IReadOnlyList<string> Extraer(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return Array.Empty<string>();
        }

        return PatronMarcador().Matches(texto)
            .Select(m => m.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(m => m, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Indica si dos textos llevan exactamente los mismos marcadores.
    /// </summary>
    /// <param name="referencia">Texto de referencia (espanol).</param>
    /// <param name="traduccion">Texto traducido.</param>
    /// <returns>true si coinciden.</returns>
    public static bool Coinciden(string? referencia, string? traduccion)
    {
        return Extraer(referencia).SequenceEqual(Extraer(traduccion), StringComparer.Ordinal);
    }
}
