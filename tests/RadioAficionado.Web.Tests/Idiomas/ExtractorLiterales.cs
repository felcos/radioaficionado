using System.Net;
using System.Text.RegularExpressions;

namespace RadioAficionado.Web.Tests.Idiomas;

/// <summary>
/// Un texto fijo (sin traducir) encontrado en una vista o en un script.
/// </summary>
/// <param name="Fichero">Ruta relativa al repositorio.</param>
/// <param name="Linea">Linea (1 a N).</param>
/// <param name="Texto">Texto encontrado.</param>
public sealed record LiteralEncontrado(string Fichero, int Linea, string Texto);

/// <summary>
/// Escaner de literales de texto visible: una vista Razor no debe llevar texto fijo (todo sale de recursos) y los
/// scripts no deben fijar textos de usuario (todo sale de <c>RA.i18n.t</c>). Las reglas de exclusion (unidades,
/// modos, alfabeto fonetico, marca) son las mismas que usa <c>scripts/i18n_vistas.py</c>.
/// </summary>
public static partial class ExtractorLiterales
{
    /// <summary>Tokens que no se traducen: unidades, modos, alfabeto fonetico OACI y marca.</summary>
    public static readonly IReadOnlySet<string> NoTraducibles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "mhz", "khz", "ghz", "hz", "km", "dbm", "mw", "kw", "db", "ssb", "usb", "lsb", "cw", "fm", "am",
        "alfa", "bravo", "charlie", "delta", "echo", "foxtrot", "golf", "hotel", "india", "juliet", "kilo",
        "lima", "mike", "november", "oscar", "papa", "quebec", "romeo", "sierra", "tango", "uniform",
        "victor", "whiskey", "ray", "yankee", "zulu", "aficionado", "radio"
    };

    /// <summary>Textos exactos que no se traducen (atributos tecnicos).</summary>
    public static readonly IReadOnlySet<string> ExactosNo = new HashSet<string>(StringComparer.Ordinal)
    {
        "Radio", "Aficionado", "breadcrumb"
    };

    [GeneratedRegex(@"[A-Za-zÁÉÍÓÚÜáéíóúüñÑ]{2,}")]
    private static partial Regex Palabra();

    [GeneratedRegex(@";|=>|\bMath\.|\bModel\.|\(int\)")]
    private static partial Regex Codigo();

    /// <summary>Direcciones de ejemplo (placeholders con URL): no son texto traducible.</summary>
    [GeneratedRegex(@"^(?:https?|wss?|ftp)://\S+$", RegexOptions.IgnoreCase)]
    private static partial Regex Direccion();

    [GeneratedRegex(@">([^<>]+)(?=<)")]
    private static partial Regex NodoTexto();

    [GeneratedRegex(@"(\s)(?:placeholder|title|aria-label|alt|data-msg-[a-z-]+|data-descripcion)=""([^""@]*)""")]
    private static partial Regex Atributo();

    /// <summary>
    /// Indica si un texto contiene alguna palabra traducible (con minusculas, no unidad ni marca).
    /// </summary>
    /// <param name="texto">Texto a evaluar.</param>
    /// <returns>true si hay que traducirlo.</returns>
    public static bool EsTraducible(string texto)
    {
        if (ExactosNo.Contains(texto) || Codigo().IsMatch(texto) || Direccion().IsMatch(texto))
        {
            return false;
        }

        foreach (Match palabra in Palabra().Matches(texto))
        {
            if (NoTraducibles.Contains(palabra.Value))
            {
                continue;
            }

            if (palabra.Value.Any(char.IsLower))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Busca los textos fijos de una vista .cshtml (texto entre etiquetas y atributos placeholder, title,
    /// aria-label, alt, data-msg-*, data-descripcion), ignorando scripts, estilos, comentarios, bloques
    /// <c>@{ }</c> y los textos que mezclan expresiones Razor (se migran con marcadores).
    /// </summary>
    /// <param name="contenido">Contenido de la vista.</param>
    /// <param name="fichero">Nombre del fichero para informar.</param>
    /// <returns>Literales encontrados.</returns>
    public static IReadOnlyList<LiteralEncontrado> BuscarEnVista(string contenido, string fichero)
    {
        string normalizado = contenido.Replace("\r\n", "\n", StringComparison.Ordinal);
        string mascara = Enmascarar(normalizado);
        List<(int Inicio, int Fin)> bloques = BloquesDeCodigo(mascara);
        List<LiteralEncontrado> resultado = new();

        foreach (Match m in NodoTexto().Matches(mascara))
        {
            int inicio = m.Groups[1].Index;
            int fin = inicio + m.Groups[1].Length;
            if (bloques.Any(b => inicio >= b.Inicio && inicio < b.Fin))
            {
                continue;
            }

            string crudo = normalizado[inicio..fin];
            if (crudo != mascara[inicio..fin] || crudo.IndexOfAny(new[] { '@', '{', '}' }) >= 0)
            {
                continue;
            }

            string decodificado = WebUtility.HtmlDecode(Regex.Replace(crudo, @"\s+", " ")).Trim();
            if (EsTraducible(decodificado))
            {
                resultado.Add(new LiteralEncontrado(fichero, LineaDe(normalizado, inicio), decodificado));
            }
        }

        foreach (Match m in Atributo().Matches(mascara))
        {
            int inicio = m.Groups[2].Index;
            int fin = inicio + m.Groups[2].Length;
            if (bloques.Any(b => inicio >= b.Inicio && inicio < b.Fin) || normalizado[inicio..fin] != mascara[inicio..fin])
            {
                continue;
            }

            string valor = WebUtility.HtmlDecode(normalizado[inicio..fin]).Trim();
            if (EsTraducible(valor))
            {
                resultado.Add(new LiteralEncontrado(fichero, LineaDe(normalizado, inicio), valor));
            }
        }

        // Titulos fijos: ViewData["Title"] = "texto"
        foreach (Match m in Regex.Matches(normalizado, @"ViewData\[""Title""\]\s*=\s*""([^""@]*)"""))
        {
            if (EsTraducible(m.Groups[1].Value.Trim()))
            {
                resultado.Add(new LiteralEncontrado(fichero, LineaDe(normalizado, m.Groups[1].Index), m.Groups[1].Value.Trim()));
            }
        }

        return resultado;
    }

    [GeneratedRegex(@"(?<q>['""`])(?<t>(?:\\.|(?!\k<q>).)*)\k<q>")]
    private static partial Regex LiteralDeCadena();

    /// <summary>
    /// Indica si el contenido de una cadena de JavaScript parece un texto de usuario: lleva palabras traducibles y
    /// empieza por mayuscula, lleva acentos o termina en puntos suspensivos o dos puntos. Las listas de clases CSS,
    /// identificadores, tipos MIME, URL y plantillas HTML sin texto no cuentan.
    /// </summary>
    /// <param name="cadena">Contenido de la cadena (sin comillas).</param>
    /// <returns>true si es un texto de usuario fijo.</returns>
    public static bool EsTextoDeUsuario(string cadena)
    {
        string t = cadena.Trim();
        if (t.Length < 3)
        {
            return false;
        }

        if (Regex.IsMatch(t, @"^(https?:|/|\.|#|[\w.-]+/[\w.+-]+$)"))
        {
            return false;
        }

        string plano = Regex.Replace(t, @"<[^>]*>?", " ");
        plano = Regex.Replace(plano, @"&\w+;", " ");
        plano = Regex.Replace(plano, @"\$\{[^}]*\}", " ");
        plano = plano.Trim();

        List<string> palabras = Palabra().Matches(plano)
            .Select(m => m.Value)
            .Where(p => p.Length >= 3 && !NoTraducibles.Contains(p) && p.Any(char.IsLower))
            .ToList();
        if (palabras.Count == 0)
        {
            return false;
        }

        bool terminaEnTexto = plano.EndsWith("...", StringComparison.Ordinal) || plano.EndsWith('…') || plano.EndsWith(':');
        bool conAcento = Regex.IsMatch(plano, "[áéíóúñÁÉÍÓÚÑ¿¡]");
        // Una sola palabra sin acento (CambiarPtt, Enter) es un identificador; varias palabras que empiezan por
        // mayuscula ("Servicio conectado") son un texto.
        bool variasPalabras = plano.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2;
        bool empiezaMayuscula = variasPalabras && Regex.IsMatch(plano, @"^[A-ZÁÉÍÓÚ]");
        return terminaEnTexto || conAcento || empiezaMayuscula;
    }

    /// <summary>
    /// Busca los textos de usuario fijos de un script, ignorando comentarios, <c>console.*</c> y <c>throw new Error</c>.
    /// </summary>
    /// <param name="contenido">Contenido del script.</param>
    /// <param name="fichero">Nombre del fichero para informar.</param>
    /// <returns>Literales encontrados.</returns>
    public static IReadOnlyList<LiteralEncontrado> BuscarEnScript(string contenido, string fichero)
    {
        List<LiteralEncontrado> resultado = new();
        string[] lineas = contenido.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        bool enBloque = false;
        for (int i = 0; i < lineas.Length; i++)
        {
            string linea = lineas[i];
            string recortada = linea.Trim();
            if (enBloque)
            {
                if (recortada.Contains("*/", StringComparison.Ordinal))
                {
                    enBloque = false;
                }

                continue;
            }

            if (recortada.StartsWith("/*", StringComparison.Ordinal))
            {
                enBloque = !recortada.Contains("*/", StringComparison.Ordinal);
                continue;
            }

            if (recortada.StartsWith("//", StringComparison.Ordinal) || recortada.StartsWith('*') ||
                linea.Contains("console.", StringComparison.Ordinal) || linea.Contains("throw new Error", StringComparison.Ordinal) ||
                recortada == "'use strict';")
            {
                continue;
            }

            string sinComentario = Regex.Replace(linea, @"(?<![:""'\\])\s//.*$", string.Empty);
            foreach (Match m in LiteralDeCadena().Matches(sinComentario))
            {
                if (EsTextoDeUsuario(m.Groups["t"].Value))
                {
                    resultado.Add(new LiteralEncontrado(fichero, i + 1, m.Groups["t"].Value));
                }
            }
        }

        return resultado;
    }

    private static int LineaDe(string texto, int posicion)
    {
        int linea = 1;
        for (int i = 0; i < posicion && i < texto.Length; i++)
        {
            if (texto[i] == '\n')
            {
                linea++;
            }
        }

        return linea;
    }

    private static string Enmascarar(string texto)
    {
        string resultado = texto;
        foreach (string patron in new[] { @"@\*.*?\*@", @"<!--.*?-->", @"<script\b.*?</script>", @"<style\b.*?</style>" })
        {
            resultado = Regex.Replace(resultado, patron, m => Regex.Replace(m.Value, @"[^\n]", " "),
                RegexOptions.Singleline | RegexOptions.IgnoreCase);
        }

        return resultado;
    }

    private static List<(int Inicio, int Fin)> BloquesDeCodigo(string texto)
    {
        List<(int, int)> rangos = new();
        foreach (Match m in Regex.Matches(texto, @"@\{"))
        {
            int nivel = 0;
            int i = m.Index + 1;
            while (i < texto.Length)
            {
                if (texto[i] == '{')
                {
                    nivel++;
                }
                else if (texto[i] == '}')
                {
                    nivel--;
                    if (nivel == 0)
                    {
                        break;
                    }
                }

                i++;
            }

            rangos.Add((m.Index, i + 1));
        }

        return rangos;
    }
}
