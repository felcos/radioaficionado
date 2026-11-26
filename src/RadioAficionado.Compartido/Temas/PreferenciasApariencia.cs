using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Preferencias de apariencia de un usuario (clave <c>preferencias_ui</c> de la Web y campos de
/// <c>ConfiguracionGeneral</c> en la app de casa). Claves JSON: <c>tema</c>, <c>tamanoTexto</c>,
/// <c>densidad</c>, <c>movimiento</c>. El objeto lo comparte el PRP de i18n (clave <c>idioma</c>), por eso
/// al guardar se conservan las claves desconocidas.
/// </summary>
public static class PreferenciasApariencia
{
    /// <summary>Nombre de la cookie que lleva la preferencia de tema en la Web (para pintar sin parpadeo).</summary>
    public const string NombreCookieTema = "ra_tema";

    /// <summary>Tamano maximo en bytes del objeto de preferencias (4 KB).</summary>
    public const int TamanoMaximoBytes = 4096;

    /// <summary>Tamano de texto minimo, en porcentaje.</summary>
    public const int TamanoTextoMinimo = 100;

    /// <summary>Tamano de texto maximo, en porcentaje.</summary>
    public const int TamanoTextoMaximo = 200;

    /// <summary>Valor de densidad comoda (por defecto).</summary>
    public const string DensidadComoda = "comoda";

    /// <summary>Valor de densidad compacta.</summary>
    public const string DensidadCompacta = "compacta";

    /// <summary>Movimiento segun el sistema (por defecto).</summary>
    public const string MovimientoSistema = "sistema";

    /// <summary>Reducir movimiento aunque el sistema no lo pida.</summary>
    public const string MovimientoReducir = "reducir";

    /// <summary>Animaciones normales aunque el sistema pida reducirlas.</summary>
    public const string MovimientoNormal = "normal";

    /// <summary>Claves JSON que gestiona este modulo.</summary>
    public static readonly IReadOnlyList<string> Claves = new[] { "tema", "tamanoTexto", "densidad", "movimiento" };

    /// <summary>
    /// Valida un campo de apariencia. Devuelve el motivo del fallo o null si es valido.
    /// </summary>
    /// <param name="campo">Nombre del campo (<c>tema</c>, <c>tamanoTexto</c>, <c>densidad</c>, <c>movimiento</c>).</param>
    /// <param name="valor">Valor a validar (texto o numero convertido a texto).</param>
    /// <returns>Mensaje "campo: motivo" o null.</returns>
    public static string? ValidarCampo(string campo, string? valor)
    {
        switch (campo)
        {
            case "tema":
                // Vacio = "sin elegir" (vuelve al tema de partida).
                return string.IsNullOrEmpty(valor) || CatalogoTemas.EsPreferenciaValida(valor)
                    ? null
                    : $"tema: valor desconocido '{Truncar(valor)}'";
            case "tamanoTexto":
                return int.TryParse(valor, out int tamano) && tamano >= TamanoTextoMinimo && tamano <= TamanoTextoMaximo
                    ? null
                    : $"tamanoTexto: debe ser un entero entre {TamanoTextoMinimo} y {TamanoTextoMaximo}";
            case "densidad":
                return valor is DensidadComoda or DensidadCompacta
                    ? null
                    : $"densidad: debe ser '{DensidadComoda}' o '{DensidadCompacta}'";
            case "movimiento":
                return valor is MovimientoSistema or MovimientoReducir or MovimientoNormal
                    ? null
                    : $"movimiento: debe ser '{MovimientoSistema}', '{MovimientoReducir}' o '{MovimientoNormal}'";
            default:
                return $"{Truncar(campo)}: campo desconocido";
        }
    }

    /// <summary>
    /// Valida un objeto JSON de preferencias recibido de un cliente. Solo admite las claves de
    /// apariencia (los demas modulos escriben las suyas por otra via).
    /// </summary>
    /// <param name="json">Cuerpo JSON.</param>
    /// <param name="valores">Valores validados (clave a texto) si es valido.</param>
    /// <returns>Lista de errores "campo: motivo"; vacia si es valido.</returns>
    public static IReadOnlyList<string> ValidarJson(string json, out IReadOnlyDictionary<string, string> valores)
    {
        Dictionary<string, string> resultado = new();
        List<string> errores = new();
        valores = resultado;

        JsonNode? nodo;
        try
        {
            nodo = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            errores.Add("cuerpo: no es un JSON valido");
            return errores;
        }

        if (nodo is not JsonObject objeto)
        {
            errores.Add("cuerpo: debe ser un objeto JSON");
            return errores;
        }

        foreach (KeyValuePair<string, JsonNode?> par in objeto)
        {
            string? texto = par.Value is JsonValue valor ? valor.ToString() : null;
            string? error = ValidarCampo(par.Key, texto);
            if (error is not null)
            {
                errores.Add(error);
            }
            else
            {
                resultado[par.Key] = texto ?? string.Empty;
            }
        }

        return errores;
    }

    /// <summary>
    /// Fusiona valores validados sobre el JSON existente de <c>preferencias_ui</c>, conservando
    /// las claves que no son de apariencia (por ejemplo <c>idioma</c>).
    /// </summary>
    /// <param name="jsonExistente">JSON actual (puede ser null o invalido: se parte de un objeto vacio).</param>
    /// <param name="valores">Valores validados a escribir.</param>
    /// <returns>Nuevo JSON.</returns>
    public static string Fusionar(string? jsonExistente, IReadOnlyDictionary<string, string> valores)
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
                // JSON corrupto: se descarta y se reescribe solo con lo validado.
            }
        }

        foreach (KeyValuePair<string, string> par in valores)
        {
            if (par.Key == "tamanoTexto")
            {
                objeto[par.Key] = int.Parse(par.Value, System.Globalization.CultureInfo.InvariantCulture);
            }
            else
            {
                objeto[par.Key] = par.Value;
            }
        }

        return objeto.ToJsonString();
    }

    /// <summary>
    /// Extrae el tema de un JSON de <c>preferencias_ui</c>. Devuelve null si no hay o no es valido.
    /// </summary>
    /// <param name="json">JSON almacenado.</param>
    /// <returns>Preferencia de tema valida o null.</returns>
    public static string? ExtraerTema(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            JsonNode? nodo = JsonNode.Parse(json);
            string? tema = nodo?["tema"]?.GetValue<string>();
            return CatalogoTemas.EsPreferenciaValida(tema) ? tema!.Trim().ToLowerInvariant() : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static string Truncar(string? texto)
    {
        string valor = texto ?? string.Empty;
        return valor.Length <= 40 ? valor : valor[..40] + "...";
    }
}
