using System.Text.RegularExpressions;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Valida colores con formato hexadecimal estricto (#rrggbb). Cualquier valor de un tema
/// (propio o importado) debe pasar por aqui antes de llegar a una hoja de estilo (Art. 6):
/// asi nunca se puede inyectar CSS ni codigo a traves de un tema.
/// </summary>
public static partial class ValidadorColor
{
    /// <summary>Tamano maximo en bytes de un fichero de tema importable.</summary>
    public const int TamanoMaximoTemaBytes = 64 * 1024;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronHexadecimal();

    /// <summary>
    /// Indica si el texto es exactamente un color <c>#rrggbb</c> (sin espacios, sin canal alfa, sin otros formatos).
    /// </summary>
    /// <param name="valor">Texto a comprobar.</param>
    /// <returns>true si es un color hexadecimal estricto.</returns>
    public static bool EsHexadecimalEstricto(string? valor)
    {
        return valor is not null && valor.Length == 7 && PatronHexadecimal().IsMatch(valor);
    }
}
