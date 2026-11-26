using System.Text.RegularExpressions;

namespace RadioAficionado.PruebasHardware.Seguridad;

/// <summary>Resultado de filtrar un texto.</summary>
/// <param name="Texto">Texto sin secretos.</param>
/// <param name="Sustituciones">Numero de datos sustituidos por una marca.</param>
/// <param name="Categorias">Categorias de lo sustituido (clave, token, ip, correo, indicativo...).</param>
public sealed record ResultadoFiltro(string Texto, int Sustituciones, IReadOnlyList<string> Categorias)
{
    /// <summary>True si se sustituyo algo (hay que avisar al usuario).</summary>
    public bool HuboSustituciones => Sustituciones > 0;
}

/// <summary>
/// Filtro de secretos: todo texto que acaba en un informe, en un bloque de PENDIENTES.md o en un paquete exportado pasa por aqui.
/// Sustituye contrasenas, claves, tokens, cabeceras de autorizacion, claves privadas, direcciones IP, correos y (opcional) el indicativo
/// del usuario por una marca, y lo cuenta para avisar (Art. 6).
/// </summary>
public sealed class FiltroSecretos
{
    /// <summary>Marca que sustituye a un secreto.</summary>
    public const string MarcaSecreto = "[SECRETO]";

    /// <summary>Marca que sustituye a una direccion IP.</summary>
    public const string MarcaIp = "[IP]";

    /// <summary>Marca que sustituye a un correo.</summary>
    public const string MarcaCorreo = "[CORREO]";

    /// <summary>Marca que sustituye al indicativo del usuario (cuando no acepto incluirlo).</summary>
    public const string MarcaIndicativo = "[INDICATIVO]";

    private const string NombresSecretos =
        "password|passwd|pwd|pass|contrasena|contraseña|clave|secret|secreto|token|apikey|api_key|api-key|credencial|credential|authorization|cookie|private_key|access_key|clientsecret";

    private static readonly Regex _clavePrivada = new(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?(?:-----END [A-Z ]*PRIVATE KEY-----|$)", RegexOptions.Compiled);
    private static readonly Regex _bearer = new(@"(?i)\b(?:bearer|basic)\s+[A-Za-z0-9\-._~+/]{8,}=*", RegexOptions.Compiled);
    private static readonly Regex _jwt = new(@"\beyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]*", RegexOptions.Compiled);
    private static readonly Regex _pareja = new(
        "(?i)([\"']?\\b(?:" + NombresSecretos + ")\\b[\"']?\\s*[:=]\\s*)(\"[^\"]*\"|'[^']*'|[^\\s,;&}\\]]+)", RegexOptions.Compiled);
    private static readonly Regex _correo = new(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled);
    private static readonly Regex _ipv4 = new(@"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b", RegexOptions.Compiled);
    private static readonly Regex _ipv6Completa = new(@"(?<![\w:])(?:[A-Fa-f0-9]{1,4}:){7}[A-Fa-f0-9]{1,4}(?![\w:])", RegexOptions.Compiled);
    private static readonly Regex _ipv6Comprimida = new(@"(?<![\w:])(?:[A-Fa-f0-9]{1,4}:){0,6}:(?::?[A-Fa-f0-9]{1,4}){1,7}(?![\w:])", RegexOptions.Compiled);
    private static readonly Regex _tokenLargo = new(
        @"\b(?=[A-Za-z0-9_\-+]*[A-Z])(?=[A-Za-z0-9_\-+]*[a-z])(?=[A-Za-z0-9_\-+]*\d)[A-Za-z0-9_\-+]{40,}={0,2}", RegexOptions.Compiled);

    private readonly IReadOnlyList<string> _indicativos;

    /// <summary>Crea el filtro.</summary>
    /// <param name="indicativosAOcultar">Indicativos propios que se deben sustituir (vacio si el usuario acepto incluirlos).</param>
    public FiltroSecretos(IEnumerable<string>? indicativosAOcultar = null)
    {
        _indicativos = (indicativosAOcultar ?? Array.Empty<string>())
            .Where(i => !string.IsNullOrWhiteSpace(i))
            .Select(i => i.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Filtra un texto.</summary>
    /// <param name="texto">Texto original.</param>
    /// <returns>Texto filtrado y recuento.</returns>
    public ResultadoFiltro Filtrar(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return new ResultadoFiltro(string.Empty, 0, Array.Empty<string>());
        }

        int total = 0;
        HashSet<string> categorias = new();
        string actual = texto;

        actual = Sustituir(actual, _clavePrivada, MarcaSecreto, "clave_privada", categorias, ref total);
        actual = Sustituir(actual, _jwt, MarcaSecreto, "token", categorias, ref total);
        actual = Sustituir(actual, _bearer, MarcaSecreto, "autorizacion", categorias, ref total);

        int antes = total;
        actual = _pareja.Replace(actual, coincidencia =>
        {
            string valor = coincidencia.Groups[2].Value;
            if (valor == MarcaSecreto || valor.StartsWith("[SECRETO", StringComparison.Ordinal))
            {
                return coincidencia.Value;
            }

            total++;
            return coincidencia.Groups[1].Value + MarcaSecreto;
        });
        if (total > antes)
        {
            categorias.Add("clave");
        }

        actual = Sustituir(actual, _correo, MarcaCorreo, "correo", categorias, ref total);
        actual = Sustituir(actual, _ipv4, MarcaIp, "ip", categorias, ref total);
        actual = Sustituir(actual, _ipv6Completa, MarcaIp, "ip", categorias, ref total);
        actual = Sustituir(actual, _ipv6Comprimida, MarcaIp, "ip", categorias, ref total);
        actual = Sustituir(actual, _tokenLargo, MarcaSecreto, "token", categorias, ref total);

        foreach (string indicativo in _indicativos)
        {
            Regex regex = new(@"(?<![A-Za-z0-9])" + Regex.Escape(indicativo) + @"(?![A-Za-z0-9])", RegexOptions.IgnoreCase);
            actual = Sustituir(actual, regex, MarcaIndicativo, "indicativo", categorias, ref total);
        }

        return new ResultadoFiltro(actual, total, categorias.OrderBy(c => c, StringComparer.Ordinal).ToList());
    }

    private static string Sustituir(string texto, Regex regex, string marca, string categoria, HashSet<string> categorias, ref int total)
    {
        int contador = 0;
        string resultado = regex.Replace(texto, _ =>
        {
            contador++;
            return marca;
        });

        if (contador > 0)
        {
            total += contador;
            categorias.Add(categoria);
        }

        return resultado;
    }
}
