using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace RadioAficionado.Compartido.Plataforma;

/// <summary>
/// Reglas centralizadas para quitar secretos y datos privados de textos y JSON antes de ponerlos en un paquete de diagnostico o en un informe de fallo.
/// </summary>
/// <remarks>
/// Tres capas: (1) por nombre de campo JSON (contrasena, clave, token, secreto, hash, sal, frase...), (2) por patron en texto libre (cabeceras de
/// autorizacion, credenciales en URL, pares clave=valor, cadenas largas que parecen claves) y (3) por valores conocidos (los secretos que el sistema
/// conoce se sustituyen donde aparezcan). Ademas las rutas con el nombre del usuario se sustituyen por un marcador.
/// </remarks>
public sealed partial class SaneadorDiagnostico
{
    /// <summary>Marcador de un valor ocultado.</summary>
    public const string MarcadorOculto = "***OCULTO***";

    /// <summary>Marcador del nombre de usuario en una ruta.</summary>
    public const string MarcadorUsuario = "<usuario>";

    private readonly IReadOnlyList<string> _secretosConocidos;

    /// <summary>Crea el saneador.</summary>
    /// <param name="secretosConocidos">Valores secretos concretos que no deben aparecer en ningun sitio (se ignoran los vacios o de menos de 4 caracteres).</param>
    public SaneadorDiagnostico(IEnumerable<string>? secretosConocidos = null)
    {
        _secretosConocidos = (secretosConocidos ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s) && s.Length >= 4)
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(s => s.Length)
            .ToList();
    }

    /// <summary>Indica si un nombre de campo se considera secreto.</summary>
    /// <param name="nombre">Nombre de campo.</param>
    /// <returns>True si su valor debe ocultarse.</returns>
    public static bool EsCampoSecreto(string nombre) => !string.IsNullOrWhiteSpace(nombre) && NombreSecreto().IsMatch(nombre);

    /// <summary>Sanea un texto libre (registro, traza, mensaje).</summary>
    /// <param name="texto">Texto original.</param>
    /// <returns>Texto sin secretos ni nombres de usuario en rutas.</returns>
    public string SanearTexto(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return texto ?? string.Empty;
        }

        string resultado = texto;
        foreach (string secreto in _secretosConocidos)
        {
            resultado = resultado.Replace(secreto, MarcadorOculto, StringComparison.Ordinal);
        }

        resultado = CabeceraAutorizacion().Replace(resultado, "$1" + MarcadorOculto);
        resultado = CredencialEnUrl().Replace(resultado, "$1" + MarcadorOculto + "@");
        resultado = JsonClaveValor().Replace(resultado, "$1" + MarcadorOculto + "\"");
        resultado = ParClaveValor().Replace(resultado, "$1$2" + MarcadorOculto);
        resultado = CredencialRa().Replace(resultado, MarcadorOculto);
        resultado = CadenaLarga().Replace(resultado, MarcadorOculto);
        return SanearRutas(resultado);
    }

    /// <summary>Sustituye el nombre de usuario de las rutas por <see cref="MarcadorUsuario"/>.</summary>
    /// <param name="texto">Texto con rutas.</param>
    /// <returns>Texto saneado.</returns>
    public static string SanearRutas(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return texto ?? string.Empty;
        }

        string resultado = RutaWindows().Replace(texto, "$1" + MarcadorUsuario);
        resultado = RutaUnix().Replace(resultado, "$1" + MarcadorUsuario);
        return resultado;
    }

    /// <summary>Sanea un documento JSON: oculta los valores de los campos secretos y sanea el resto de textos.</summary>
    /// <param name="json">JSON original.</param>
    /// <returns>JSON saneado (o el texto saneado si no era JSON valido).</returns>
    public string SanearJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return json ?? string.Empty;
        }

        try
        {
            JsonNode? raiz = JsonNode.Parse(json);
            JsonNode? saneado = SanearNodo(raiz);
            return saneado?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "null";
        }
        catch (JsonException)
        {
            return SanearTexto(json);
        }
    }

    private JsonNode? SanearNodo(JsonNode? nodo)
    {
        switch (nodo)
        {
            case JsonObject objeto:
                JsonObject nuevo = [];
                foreach (KeyValuePair<string, JsonNode?> par in objeto)
                {
                    nuevo[par.Key] = EsCampoSecreto(par.Key) && par.Value is JsonValue
                        ? JsonValue.Create(MarcadorOculto)
                        : SanearNodo(par.Value);
                }

                return nuevo;
            case JsonArray lista:
                JsonArray nueva = [];
                foreach (JsonNode? elemento in lista)
                {
                    nueva.Add(SanearNodo(elemento));
                }

                return nueva;
            case JsonValue valor when valor.TryGetValue(out string? texto):
                return JsonValue.Create(SanearTexto(texto));
            case null:
                return null;
            default:
                return nodo.DeepClone();
        }
    }

    [GeneratedRegex("(contrase|passw|passwd|pwd|secret|secreto|token|apikey|api_key|api-key|clave|credencial|authorization|frase|passphrase|hash|salt|\\bsal\\b|\\bpin\\b|privad|signature|firma)", RegexOptions.IgnoreCase)]
    private static partial Regex NombreSecreto();

    [GeneratedRegex("((?:authorization|proxy-authorization)\\s*[:=]\\s*(?:bearer|basic)?\\s*)[^\\s\",;]+", RegexOptions.IgnoreCase)]
    private static partial Regex CabeceraAutorizacion();

    [GeneratedRegex("(://)[^/\\s:@]+:[^/\\s@]+@")]
    private static partial Regex CredencialEnUrl();

    [GeneratedRegex("((?:password|passwd|pwd|secret|token|apikey|api_key|api-key|clave|contrase.a|passphrase|frase)\\s*)([=:]\\s*)[^\\s&\",;*]+", RegexOptions.IgnoreCase)]
    private static partial Regex ParClaveValor();

    [GeneratedRegex("(\"(?:password|passwd|pwd|secret|secreto|token|apikey|api_key|clave|contrase.a|passphrase|frase)\"\\s*:\\s*\")[^\"]*\"", RegexOptions.IgnoreCase)]
    private static partial Regex JsonClaveValor();

    [GeneratedRegex("\\bra_[A-Za-z0-9_-]{16,}\\b")]
    private static partial Regex CredencialRa();

    [GeneratedRegex("(?<![A-Za-z0-9/\\\\._-])[A-Za-z0-9+/_-]{40,}={0,2}(?![A-Za-z0-9/\\\\._-])")]
    private static partial Regex CadenaLarga();

    [GeneratedRegex("([A-Za-z]:[\\\\/]+Users[\\\\/]+)[^\\\\/\\s\"']+", RegexOptions.IgnoreCase)]
    private static partial Regex RutaWindows();

    [GeneratedRegex("((?:/home|/Users)/)[^/\\s\"']+")]
    private static partial Regex RutaUnix();
}
