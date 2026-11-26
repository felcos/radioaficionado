using System.Globalization;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Se lanza cuando la salida del motor no tiene el formato esperado (por ejemplo, una version nueva que cambio <c>rigctl -l</c>).
/// </summary>
public sealed class FormatoHamlibInesperadoException : Exception
{
    /// <summary>Crea la excepcion con un mensaje.</summary>
    /// <param name="mensaje">Mensaje descriptivo.</param>
    public FormatoHamlibInesperadoException(string mensaje) : base(mensaje)
    {
    }
}

/// <summary>
/// Resultado de leer el listado de modelos.
/// </summary>
/// <param name="Modelos">Modelos leidos.</param>
/// <param name="LineasIgnoradas">Lineas no vacias que no se pudieron interpretar.</param>
public sealed record ResultadoParseoCatalogo(IReadOnlyList<ModeloCatalogo> Modelos, int LineasIgnoradas);

/// <summary>
/// Lee la salida de <c>rigctl -l</c> (texto en columnas, sin JSON) y la convierte en modelos del catalogo.
/// </summary>
/// <remarks>
/// <para>Formato verificado con Hamlib 4.6.1: cabecera <c> Rig #  Mfg  Model  Version  Status  Macro</c> y una linea por modelo.</para>
/// <para>Se usan las posiciones de las columnas de la cabecera y, si una linea no cuadra (nombre mas largo que la columna), una expresion regular de respaldo.
/// Si no hay cabecera o no se lee ningun modelo se lanza <see cref="FormatoHamlibInesperadoException"/>: el formato cambio.</para>
/// </remarks>
public static class ParserCatalogoHamlib
{
    private static readonly Regex _regexLinea = new(
        @"^\s*(?<id>\d+)\s+(?<resto>.+?)\s+(?<version>\S+)\s+(?<estado>Stable|Beta|Alpha|Untested|Unknown|Buggy)(?:\s+(?<macro>\S+))?\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _regexDosEspacios = new(@"\s{2,}", RegexOptions.Compiled);

    /// <summary>
    /// Interpreta el texto de <c>rigctl -l</c>.
    /// </summary>
    /// <param name="texto">Salida completa del comando.</param>
    /// <returns>Los modelos leidos y el numero de lineas ignoradas.</returns>
    /// <exception cref="FormatoHamlibInesperadoException">Si falta la cabecera o no se lee ningun modelo.</exception>
    public static ResultadoParseoCatalogo Parsear(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            throw new FormatoHamlibInesperadoException("El listado de modelos esta vacio.");
        }

        string[] lineas = texto.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        int indiceCabecera = -1;
        for (int i = 0; i < lineas.Length; i++)
        {
            string linea = lineas[i];
            if (linea.Contains("Rig #", StringComparison.Ordinal)
                && linea.Contains("Mfg", StringComparison.Ordinal)
                && linea.Contains("Model", StringComparison.Ordinal)
                && linea.Contains("Status", StringComparison.Ordinal))
            {
                indiceCabecera = i;
                break;
            }
        }

        if (indiceCabecera < 0)
        {
            throw new FormatoHamlibInesperadoException("No se encontro la cabecera del listado de modelos (Rig # / Mfg / Model / Status).");
        }

        string cabecera = lineas[indiceCabecera];
        int colMfg = cabecera.IndexOf("Mfg", StringComparison.Ordinal);
        int colModelo = cabecera.IndexOf("Model", StringComparison.Ordinal);
        int colVersion = cabecera.IndexOf("Version", StringComparison.Ordinal);
        int colEstado = cabecera.IndexOf("Status", StringComparison.Ordinal);
        int colMacro = cabecera.IndexOf("Macro", StringComparison.Ordinal);

        List<ModeloCatalogo> modelos = new();
        int ignoradas = 0;

        for (int i = indiceCabecera + 1; i < lineas.Length; i++)
        {
            string linea = lineas[i];
            if (string.IsNullOrWhiteSpace(linea))
            {
                continue;
            }

            ModeloCatalogo? modelo = IntentarPorColumnas(linea, colMfg, colModelo, colVersion, colEstado, colMacro)
                ?? IntentarPorExpresion(linea);

            if (modelo is null)
            {
                ignoradas++;
                continue;
            }

            modelos.Add(modelo);
        }

        if (modelos.Count == 0)
        {
            throw new FormatoHamlibInesperadoException("El listado de modelos no contiene ninguna linea interpretable.");
        }

        return new ResultadoParseoCatalogo(modelos, ignoradas);
    }

    private static ModeloCatalogo? IntentarPorColumnas(string linea, int colMfg, int colModelo, int colVersion, int colEstado, int colMacro)
    {
        if (colMfg < 1 || colModelo <= colMfg || colVersion <= colModelo || colEstado <= colVersion || linea.Length <= colEstado)
        {
            return null;
        }

        // Si hay un caracter no espacio justo antes de una columna, la linea no cuadra con la cabecera.
        foreach (int col in new[] { colMfg, colModelo, colVersion, colEstado })
        {
            if (linea[col - 1] != ' ')
            {
                return null;
            }
        }

        if (!int.TryParse(linea.AsSpan(0, colMfg).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || id <= 0)
        {
            return null;
        }

        string fabricante = linea.Substring(colMfg, colModelo - colMfg).Trim();
        string nombre = linea.Substring(colModelo, colVersion - colModelo).Trim();
        string version = linea.Substring(colVersion, colEstado - colVersion).Trim();
        string estado;
        string macro = string.Empty;

        if (colMacro > colEstado && linea.Length > colMacro)
        {
            estado = linea.Substring(colEstado, colMacro - colEstado).Trim();
            macro = linea.Substring(colMacro).Trim();
        }
        else
        {
            estado = linea.Substring(colEstado).Trim();
        }

        if (string.IsNullOrWhiteSpace(fabricante) || string.IsNullOrWhiteSpace(estado) || estado.Contains(' ', StringComparison.Ordinal))
        {
            return null;
        }

        return new ModeloCatalogo(id, fabricante, nombre, ConvertirEstado(estado), version, macro);
    }

    private static ModeloCatalogo? IntentarPorExpresion(string linea)
    {
        Match coincidencia = _regexLinea.Match(linea);
        if (!coincidencia.Success || !int.TryParse(coincidencia.Groups["id"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || id <= 0)
        {
            return null;
        }

        string resto = coincidencia.Groups["resto"].Value.Trim();
        string[] partes = _regexDosEspacios.Split(resto, 2);
        string fabricante = partes[0].Trim();
        string nombre = partes.Length > 1 ? partes[1].Trim() : string.Empty;

        if (string.IsNullOrWhiteSpace(fabricante))
        {
            return null;
        }

        return new ModeloCatalogo(
            id,
            fabricante,
            nombre,
            ConvertirEstado(coincidencia.Groups["estado"].Value),
            coincidencia.Groups["version"].Value,
            coincidencia.Groups["macro"].Value);
    }

    /// <summary>
    /// Convierte el texto de estabilidad del motor al enumerado del dominio.
    /// </summary>
    /// <param name="texto">Texto (Stable, Beta, Alpha, Untested...).</param>
    /// <returns>Estabilidad.</returns>
    public static EstabilidadModelo ConvertirEstado(string texto)
    {
        return texto.Trim().ToUpperInvariant() switch
        {
            "STABLE" => EstabilidadModelo.Estable,
            "BETA" => EstabilidadModelo.Beta,
            "ALPHA" => EstabilidadModelo.Alfa,
            "UNTESTED" => EstabilidadModelo.SinProbar,
            _ => EstabilidadModelo.Desconocida
        };
    }
}
