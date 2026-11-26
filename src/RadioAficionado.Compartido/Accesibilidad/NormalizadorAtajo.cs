using System.Globalization;
using System.Text.RegularExpressions;

namespace RadioAficionado.Compartido.Accesibilidad;

/// <summary>
/// Motivo por el que un atajo de teclado no es valido.
/// </summary>
public enum MotivoAtajoInvalido
{
    /// <summary>El atajo es valido.</summary>
    Ninguno = 0,

    /// <summary>Vacio.</summary>
    Vacio = 1,

    /// <summary>No se entiende el formato.</summary>
    Formato = 2,

    /// <summary>Mas de dos acordes.</summary>
    DemasiadosAcordes = 3,

    /// <summary>Lo reservan el navegador o el sistema operativo y no se puede capturar.</summary>
    Reservado = 4
}

/// <summary>
/// Normaliza y valida atajos de teclado. Un atajo es una secuencia de uno o dos acordes separados por un espacio (por ejemplo <c>F1</c>,
/// <c>Ctrl+K</c> o <c>g o</c>); un acorde son modificadores (<c>Ctrl</c>, <c>Alt</c>, <c>Shift</c>, <c>Meta</c>) mas una tecla. La forma normal usa los
/// modificadores en ese orden, las letras en minuscula y los nombres de tecla canonicos, de modo que dos escrituras del mismo atajo se comparan
/// igual. Admite F1 a F24 (teclados programables) y el teclado numerico. El script <c>accesibilidad.js</c> construye la misma forma normal a
/// partir de <c>KeyboardEvent</c>.
/// </summary>
public static partial class NormalizadorAtajo
{
    private static readonly string[] _modificadores = { "Ctrl", "Alt", "Shift", "Meta" };

    private static readonly Dictionary<string, string> _nombresDeTecla = new(StringComparer.OrdinalIgnoreCase)
    {
        ["escape"] = "Escape", ["esc"] = "Escape", ["enter"] = "Enter", ["return"] = "Enter", ["tab"] = "Tab", ["space"] = "Space",
        ["spacebar"] = "Space", ["backspace"] = "Backspace", ["delete"] = "Delete", ["del"] = "Delete", ["insert"] = "Insert", ["home"] = "Home",
        ["end"] = "End", ["pageup"] = "PageUp", ["pagedown"] = "PageDown", ["arrowup"] = "ArrowUp", ["arrowdown"] = "ArrowDown",
        ["arrowleft"] = "ArrowLeft", ["arrowright"] = "ArrowRight", ["numpadadd"] = "NumpadAdd", ["numpadsubtract"] = "NumpadSubtract",
        ["numpadmultiply"] = "NumpadMultiply", ["numpaddivide"] = "NumpadDivide", ["numpaddecimal"] = "NumpadDecimal", ["numpadenter"] = "NumpadEnter"
    };

    private static readonly HashSet<string> _reservados = new(StringComparer.Ordinal)
    {
        "Ctrl+w", "Ctrl+t", "Ctrl+n", "Ctrl+q", "Ctrl+Shift+w", "Ctrl+Shift+t", "Ctrl+Shift+n", "Ctrl+Tab", "Ctrl+Shift+Tab", "Alt+F4", "Alt+Tab",
        "Ctrl+Alt+Delete", "F11", "F12", "Ctrl+Shift+i", "Ctrl+Shift+j", "Ctrl+l", "Ctrl+r", "Ctrl+Shift+r", "Alt+ArrowLeft", "Alt+ArrowRight"
    };

    [GeneratedRegex(@"^F(?:[1-9]|1\d|2[0-4])$", RegexOptions.CultureInvariant)]
    private static partial Regex TeclaDeFuncion();

    [GeneratedRegex(@"^Numpad[0-9]$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TeclaNumerica();

    /// <summary>
    /// Normaliza un atajo.
    /// </summary>
    /// <param name="atajo">Atajo escrito por el usuario o por el catalogo.</param>
    /// <returns>La forma normal, o null si no es valido (sin comprobar si esta reservado).</returns>
    public static string? Normalizar(string? atajo)
    {
        return Analizar(atajo, out _);
    }

    /// <summary>
    /// Valida un atajo completo (formato y reservas).
    /// </summary>
    /// <param name="atajo">Atajo.</param>
    /// <param name="normalizado">Forma normal si es valido.</param>
    /// <returns>El motivo del rechazo o <see cref="MotivoAtajoInvalido.Ninguno"/>.</returns>
    public static MotivoAtajoInvalido Validar(string? atajo, out string? normalizado)
    {
        normalizado = Analizar(atajo, out MotivoAtajoInvalido motivo);
        if (normalizado is null)
        {
            return motivo;
        }

        if (EsReservado(normalizado))
        {
            normalizado = null;
            return MotivoAtajoInvalido.Reservado;
        }

        return MotivoAtajoInvalido.Ninguno;
    }

    /// <summary>
    /// Indica si el atajo normalizado esta reservado por el navegador o el sistema (cualquier acorde con la tecla Meta o un acorde de la lista).
    /// </summary>
    /// <param name="normalizado">Atajo en forma normal.</param>
    /// <returns>True si esta reservado.</returns>
    public static bool EsReservado(string normalizado)
    {
        ArgumentNullException.ThrowIfNull(normalizado);
        return Acordes(normalizado).Any(a => _reservados.Contains(a) || a.StartsWith("Meta+", StringComparison.Ordinal));
    }

    /// <summary>
    /// Separa un atajo normalizado en sus acordes.
    /// </summary>
    /// <param name="normalizado">Atajo en forma normal.</param>
    /// <returns>Uno o dos acordes.</returns>
    public static IReadOnlyList<string> Acordes(string normalizado)
    {
        ArgumentNullException.ThrowIfNull(normalizado);
        return normalizado.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string? Analizar(string? atajo, out MotivoAtajoInvalido motivo)
    {
        motivo = MotivoAtajoInvalido.Ninguno;
        if (string.IsNullOrWhiteSpace(atajo))
        {
            motivo = MotivoAtajoInvalido.Vacio;
            return null;
        }

        string[] partes = atajo.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length > 2)
        {
            motivo = MotivoAtajoInvalido.DemasiadosAcordes;
            return null;
        }

        List<string> acordes = new();
        foreach (string parte in partes)
        {
            string? acorde = NormalizarAcorde(parte);
            if (acorde is null)
            {
                motivo = MotivoAtajoInvalido.Formato;
                return null;
            }

            acordes.Add(acorde);
        }

        return string.Join(' ', acordes);
    }

    private static string? NormalizarAcorde(string acorde)
    {
        string tecla;
        string[] mods;
        if (acorde == "+")
        {
            tecla = "+";
            mods = Array.Empty<string>();
        }
        else if (acorde.EndsWith("++", StringComparison.Ordinal))
        {
            tecla = "+";
            mods = acorde[..^2].Split('+', StringSplitOptions.RemoveEmptyEntries);
        }
        else
        {
            string[] trozos = acorde.Split('+');
            if (trozos.Any(string.IsNullOrEmpty))
            {
                return null;
            }

            tecla = trozos[^1];
            mods = trozos[..^1];
        }

        HashSet<string> modificadores = new(StringComparer.Ordinal);
        foreach (string mod in mods)
        {
            string? canonico = mod.ToLowerInvariant() switch
            {
                "ctrl" or "control" => "Ctrl",
                "alt" or "option" => "Alt",
                "shift" => "Shift",
                "meta" or "cmd" or "win" or "super" => "Meta",
                _ => null
            };

            if (canonico is null || !modificadores.Add(canonico))
            {
                return null;
            }
        }

        string? teclaCanonica = NormalizarTecla(tecla);
        if (teclaCanonica is null)
        {
            return null;
        }

        bool imprimibleNoLetra = teclaCanonica.Length == 1 && !char.IsLetter(teclaCanonica[0]);
        if (imprimibleNoLetra)
        {
            // Con un simbolo la tecla Shift ya va implicita en el caracter: no se distingue ("Shift+?" y "?" son lo mismo).
            modificadores.Remove("Shift");
        }

        List<string> ordenados = _modificadores.Where(modificadores.Contains).ToList();
        ordenados.Add(teclaCanonica);
        return string.Join('+', ordenados);
    }

    private static string? NormalizarTecla(string tecla)
    {
        if (tecla.Length == 1)
        {
            char c = tecla[0];
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                return null;
            }

            return char.ToLower(c, CultureInfo.InvariantCulture).ToString();
        }

        if (_nombresDeTecla.TryGetValue(tecla, out string? nombre))
        {
            return nombre;
        }

        string mayus = tecla.ToUpperInvariant();
        if (TeclaDeFuncion().IsMatch(mayus))
        {
            return mayus;
        }

        if (TeclaNumerica().IsMatch(tecla))
        {
            return "Numpad" + tecla[^1];
        }

        return null;
    }
}
