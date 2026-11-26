using System.Text.RegularExpressions;

namespace RadioAficionado.Dominio.Confirmaciones;

/// <summary>
/// Normaliza indicativos para compararlos entre el log local y las confirmaciones descargadas:
/// mayúsculas, sin sufijos de operación (/P, /M, /MM, /AM, /QRP...), sin indicador de área numérico
/// (/7) y sin prefijo de país (EA8/DL1ABC o DL1ABC/EA8 se reducen a DL1ABC).
/// </summary>
public static class NormalizadorIndicativo
{
    private static readonly HashSet<string> _modificadores = new(StringComparer.Ordinal)
    {
        "P", "M", "MM", "AM", "QRP", "QRPP", "A", "B", "LH", "LGT"
    };

    private static readonly Regex _patronIndicativoCompleto = new(
        @"^[A-Z0-9]{1,3}[0-9][A-Z0-9]{0,3}[A-Z]$",
        RegexOptions.Compiled);

    /// <summary>
    /// Devuelve el indicativo base normalizado, o cadena vacía si el texto está vacío.
    /// </summary>
    /// <param name="indicativo">Indicativo tal como aparece en el log o en el ADIF.</param>
    /// <returns>Indicativo base en mayúsculas.</returns>
    public static string Normalizar(string? indicativo)
    {
        if (string.IsNullOrWhiteSpace(indicativo))
        {
            return string.Empty;
        }

        string texto = indicativo.Trim().ToUpperInvariant();
        List<string> partes = texto
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (partes.Count <= 1)
        {
            return partes.Count == 1 ? partes[0] : string.Empty;
        }

        List<string> utiles = partes
            .Where(p => !_modificadores.Contains(p) && !p.All(char.IsDigit))
            .ToList();

        if (utiles.Count == 0)
        {
            return partes[0];
        }

        if (utiles.Count == 1)
        {
            return utiles[0];
        }

        List<string> completos = utiles.Where(p => _patronIndicativoCompleto.IsMatch(p)).ToList();
        IReadOnlyList<string> candidatos = completos.Count > 0 ? completos : utiles;

        string elegido = candidatos[0];
        foreach (string candidato in candidatos)
        {
            if (candidato.Length > elegido.Length)
            {
                elegido = candidato;
            }
        }

        return elegido;
    }

    /// <summary>
    /// Indica si dos indicativos son el mismo tras normalizarlos.
    /// </summary>
    /// <param name="a">Primer indicativo.</param>
    /// <param name="b">Segundo indicativo.</param>
    /// <returns>True si ambos normalizados coinciden y no están vacíos.</returns>
    public static bool Coinciden(string? a, string? b)
    {
        string na = Normalizar(a);
        return na.Length > 0 && string.Equals(na, Normalizar(b), StringComparison.Ordinal);
    }
}
