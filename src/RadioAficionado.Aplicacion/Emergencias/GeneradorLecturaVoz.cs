using System.Globalization;
using System.Text;

namespace RadioAficionado.Aplicacion.Emergencias;

/// <summary>Texto preparado para dictar un mensaje por voz: alfabeto fonetico para los indicativos, recuento de palabras y hora.</summary>
/// <param name="Texto">Texto para dictar.</param>
/// <param name="Palabras">Recuento de palabras del cuerpo.</param>
/// <param name="HoraUtc">Hora (UTC) en que se preparo.</param>
public sealed record LecturaVoz(string Texto, int Palabras, DateTimeOffset HoraUtc);

/// <summary>Genera el texto de lectura por voz: indicativos y numeros con alfabeto fonetico internacional (OACI/UIT), palabras contadas y hora UTC.</summary>
public static class GeneradorLecturaVoz
{
    private static readonly Dictionary<char, string> _letras = new()
    {
        ['A'] = "Alfa", ['B'] = "Bravo", ['C'] = "Charlie", ['D'] = "Delta", ['E'] = "Echo", ['F'] = "Foxtrot", ['G'] = "Golf",
        ['H'] = "Hotel", ['I'] = "India", ['J'] = "Juliett", ['K'] = "Kilo", ['L'] = "Lima", ['M'] = "Mike", ['N'] = "November",
        ['O'] = "Oscar", ['P'] = "Papa", ['Q'] = "Quebec", ['R'] = "Romeo", ['S'] = "Sierra", ['T'] = "Tango", ['U'] = "Uniform",
        ['V'] = "Victor", ['W'] = "Whiskey", ['X'] = "X-ray", ['Y'] = "Yankee", ['Z'] = "Zulu"
    };

    private static readonly Dictionary<char, string> _digitos = new()
    {
        ['0'] = "cero", ['1'] = "uno", ['2'] = "dos", ['3'] = "tres", ['4'] = "cuatro", ['5'] = "cinco", ['6'] = "seis", ['7'] = "siete", ['8'] = "ocho", ['9'] = "nueve"
    };

    private static readonly Dictionary<char, string> _digitosEn = new()
    {
        ['0'] = "zero", ['1'] = "one", ['2'] = "two", ['3'] = "three", ['4'] = "four", ['5'] = "five", ['6'] = "six", ['7'] = "seven", ['8'] = "eight", ['9'] = "nine"
    };

    /// <summary>Deletrea un texto con el alfabeto fonetico (letras y digitos; barra y guion se leen como palabras).</summary>
    /// <param name="texto">Texto (por ejemplo un indicativo).</param>
    /// <param name="ingles">True para digitos en ingles.</param>
    /// <returns>Palabras separadas por espacios.</returns>
    public static string Deletrear(string texto, bool ingles = false)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        List<string> palabras = new();
        foreach (char c in texto.Trim().ToUpperInvariant())
        {
            if (_letras.TryGetValue(c, out string? letra))
            {
                palabras.Add(letra);
            }
            else if ((ingles ? _digitosEn : _digitos).TryGetValue(c, out string? digito))
            {
                palabras.Add(digito);
            }
            else if (c == '/')
            {
                palabras.Add(ingles ? "stroke" : "barra");
            }
            else if (c == '-')
            {
                palabras.Add(ingles ? "dash" : "guion");
            }
        }

        return string.Join(' ', palabras);
    }

    /// <summary>Prepara el texto de lectura por voz de un mensaje ya formateado.</summary>
    /// <param name="numero">Numero del mensaje.</param>
    /// <param name="indicativoOrigen">Indicativo de la estacion que dicta (opcional).</param>
    /// <param name="cuerpo">Cuerpo del mensaje.</param>
    /// <param name="ahora">Hora actual (UTC).</param>
    /// <param name="ejercicio">True si es un ejercicio (se dice al principio y al final).</param>
    /// <param name="idioma">Idioma (<c>es</c> o <c>en</c>).</param>
    /// <returns>Lectura.</returns>
    public static LecturaVoz Preparar(string numero, string? indicativoOrigen, string cuerpo, DateTimeOffset ahora, bool ejercicio, string idioma)
    {
        bool ingles = idioma.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        int palabras = ServicioFormularios.ContarPalabras(cuerpo);
        DateTimeOffset utc = ahora.ToUniversalTime();
        StringBuilder texto = new();
        if (ejercicio)
        {
            texto.AppendLine(ingles ? "EXERCISE EXERCISE EXERCISE." : "EJERCICIO EJERCICIO EJERCICIO.");
        }

        texto.AppendLine(ingles
            ? $"Message number {Deletrear(numero, true)}, {palabras} words, time {utc.ToString("HHmm", CultureInfo.InvariantCulture)} UTC."
            : $"Mensaje numero {Deletrear(numero)}, {palabras} palabras, hora {utc.ToString("HHmm", CultureInfo.InvariantCulture)} UTC.");
        if (!string.IsNullOrWhiteSpace(indicativoOrigen))
        {
            texto.AppendLine((ingles ? "From " : "De ") + Deletrear(indicativoOrigen, ingles) + ".");
        }

        texto.AppendLine(cuerpo.Trim());
        texto.AppendLine(ingles ? "End of message." : "Fin del mensaje.");
        if (ejercicio)
        {
            texto.AppendLine(ingles ? "EXERCISE EXERCISE EXERCISE." : "EJERCICIO EJERCICIO EJERCICIO.");
        }

        return new LecturaVoz(texto.ToString().TrimEnd(), palabras, utc);
    }
}
