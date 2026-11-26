using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Lee y escribe la clave <c>idioma</c> del JSON <c>preferencias_ui</c> del usuario, conservando el resto de claves.
/// </summary>
public static class PreferenciaIdioma
{
    /// <summary>Nombre de la clave dentro del JSON de preferencias.</summary>
    public const string Clave = "idioma";

    /// <summary>
    /// Extrae el idioma guardado en el perfil si esta registrado; null si no hay o no es valido.
    /// </summary>
    /// <param name="json">JSON de preferencias.</param>
    /// <param name="registro">Registro de idiomas.</param>
    /// <returns>Codigo registrado o null.</returns>
    public static string? Extraer(string? json, RegistroIdiomas registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            string? valor = (JsonNode.Parse(json) as JsonObject)?[Clave]?.GetValue<string>();
            return registro.Soporta(valor) ? registro.Resolver(valor) : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Escribe el idioma en el JSON de preferencias sin tocar las demas claves.
    /// </summary>
    /// <param name="jsonExistente">JSON actual (null o invalido: se parte de uno vacio).</param>
    /// <param name="codigo">Codigo ya validado.</param>
    /// <returns>JSON resultante.</returns>
    public static string Fusionar(string? jsonExistente, string codigo)
    {
        JsonObject objeto = new();
        if (!string.IsNullOrWhiteSpace(jsonExistente))
        {
            try
            {
                if (JsonNode.Parse(jsonExistente) is JsonObject existente)
                {
                    objeto = existente;
                }
            }
            catch (JsonException)
            {
                // JSON corrupto: se reescribe solo con el idioma.
            }
        }

        objeto[Clave] = codigo;
        return objeto.ToJsonString();
    }
}
