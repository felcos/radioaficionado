using System.Collections;
using System.Globalization;
using System.Resources;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Diccionario de textos para los scripts: se genera desde las claves de recurso con prefijo <c>js.</c>, se
/// serializa SIEMPRE con el serializador del framework (nunca se concatena texto en la pagina) y lleva una
/// version para ETag. Un texto con comillas, barras o saltos de linea llega intacto.
/// </summary>
public static class DiccionarioJs
{
    private static readonly JsonSerializerOptions _opciones = new() { WriteIndented = false };

    /// <summary>
    /// Lee todas las cadenas de un idioma concreto de un conjunto de recursos, sin recorrer culturas padre.
    /// Devuelve un diccionario vacio si el idioma no tiene fichero de textos.
    /// </summary>
    /// <param name="recursos">Gestor de recursos (por ejemplo el de <c>RecursoWeb</c>).</param>
    /// <param name="codigo">Codigo de idioma.</param>
    /// <returns>Pares clave y texto.</returns>
    public static IReadOnlyDictionary<string, string> LeerIdioma(ResourceManager recursos, string codigo)
    {
        ArgumentNullException.ThrowIfNull(recursos);
        Dictionary<string, string> resultado = new(StringComparer.Ordinal);
        try
        {
            ResourceSet? conjunto = recursos.GetResourceSet(CultureInfo.GetCultureInfo(codigo), createIfNotExists: true, tryParents: false);
            if (conjunto is null)
            {
                return resultado;
            }

            IDictionaryEnumerator enumerador = conjunto.GetEnumerator();
            while (enumerador.MoveNext())
            {
                if (enumerador.Key is string clave && enumerador.Value is string valor)
                {
                    resultado[clave] = valor;
                }
            }
        }
        catch (Exception ex) when (ex is MissingManifestResourceException or MissingSatelliteAssemblyException or CultureNotFoundException)
        {
            // Idioma sin fichero de textos: cae al idioma por defecto al combinar.
        }

        return resultado;
    }

    /// <summary>
    /// Combina las claves <c>js.</c> del idioma de referencia con las del idioma pedido: el texto del idioma
    /// pedido gana si no esta vacio; si falta, sale el de referencia (nunca una clave ni un texto vacio).
    /// </summary>
    /// <param name="referencia">Textos del idioma por defecto.</param>
    /// <param name="idioma">Textos del idioma pedido (puede estar vacio).</param>
    /// <returns>Diccionario ordenado por clave.</returns>
    public static IReadOnlyDictionary<string, string> Combinar(
        IReadOnlyDictionary<string, string> referencia, IReadOnlyDictionary<string, string>? idioma)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        SortedDictionary<string, string> resultado = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> par in referencia)
        {
            if (par.Key.StartsWith(IdiomasDisponibles.PrefijoJs, StringComparison.Ordinal))
            {
                resultado[par.Key] = par.Value;
            }
        }

        if (idioma is not null)
        {
            foreach (KeyValuePair<string, string> par in idioma)
            {
                if (par.Key.StartsWith(IdiomasDisponibles.PrefijoJs, StringComparison.Ordinal) &&
                    !string.IsNullOrWhiteSpace(par.Value))
                {
                    resultado[par.Key] = par.Value;
                }
            }
        }

        return resultado;
    }

    /// <summary>
    /// Construye el diccionario completo de un idioma para los scripts: claves <c>js.</c> con respaldo al
    /// idioma por defecto, mas los nombres antiguos (<paramref name="mapaLegado"/>: nombre antiguo a clave de recurso)
    /// resueltos con la misma cadena de respaldo. Un codigo desconocido se resuelve al idioma por defecto.
    /// </summary>
    /// <param name="recursos">Gestor de recursos de la aplicacion.</param>
    /// <param name="registro">Registro de idiomas.</param>
    /// <param name="codigo">Idioma pedido (ya validado contra el registro por el llamador).</param>
    /// <param name="versionAplicacion">Version de la aplicacion (entra en el ETag).</param>
    /// <param name="mapaLegado">Nombres antiguos de <c>window.i18n</c>, opcional.</param>
    /// <returns>JSON, version y codigo efectivo.</returns>
    public static DiccionarioConstruido Construir(ResourceManager recursos, RegistroIdiomas registro, string codigo,
        string versionAplicacion, IReadOnlyDictionary<string, string>? mapaLegado = null)
    {
        ArgumentNullException.ThrowIfNull(recursos);
        ArgumentNullException.ThrowIfNull(registro);

        string efectivo = registro.Resolver(codigo);
        IReadOnlyDictionary<string, string> referencia = LeerIdioma(recursos, registro.CodigoPorDefecto);
        IReadOnlyDictionary<string, string> propio = efectivo == registro.CodigoPorDefecto
            ? referencia
            : LeerIdioma(recursos, efectivo);

        IReadOnlyDictionary<string, string> textos = Combinar(referencia, propio);

        Dictionary<string, string> legado = new(StringComparer.Ordinal);
        if (mapaLegado is not null)
        {
            foreach (KeyValuePair<string, string> par in mapaLegado)
            {
                if (propio.TryGetValue(par.Value, out string? valor) && !string.IsNullOrWhiteSpace(valor))
                {
                    legado[par.Key] = valor;
                }
                else if (referencia.TryGetValue(par.Value, out string? respaldo))
                {
                    legado[par.Key] = respaldo;
                }
            }
        }

        string json = Serializar(efectivo, textos, legado);
        return new DiccionarioConstruido(efectivo, json, CalcularVersion(json, versionAplicacion));
    }

    /// <summary>
    /// Serializa el diccionario como JSON: <c>{"cultura":"es","textos":{...},"legado":{...}}</c>.
    /// </summary>
    /// <param name="codigo">Codigo del idioma entregado.</param>
    /// <param name="textos">Textos con prefijo <c>js.</c>.</param>
    /// <param name="legado">Textos con nombres antiguos (<c>window.i18n</c> del Servicio), opcional.</param>
    /// <returns>JSON seguro para incrustar o servir.</returns>
    public static string Serializar(string codigo, IReadOnlyDictionary<string, string> textos,
        IReadOnlyDictionary<string, string>? legado = null)
    {
        ArgumentNullException.ThrowIfNull(textos);
        Dictionary<string, object> raiz = new()
        {
            ["cultura"] = codigo,
            ["textos"] = textos,
            ["legado"] = legado ?? new Dictionary<string, string>()
        };
        return JsonSerializer.Serialize(raiz, _opciones);
    }

    /// <summary>
    /// Convierte el JSON en un script que lo asigna a <c>window.RA_I18N</c> (carga sincrona antes de los demas scripts).
    /// </summary>
    /// <param name="json">JSON de <see cref="Serializar"/>.</param>
    /// <returns>Codigo JavaScript.</returns>
    public static string EnvolverComoScript(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return "window.RA_I18N=" + json + ";";
    }

    /// <summary>
    /// Calcula la version (para ETag): hash del contenido mas la version de la aplicacion, de modo que una
    /// actualizacion invalida la cache del navegador.
    /// </summary>
    /// <param name="contenido">Contenido servido.</param>
    /// <param name="versionAplicacion">Version del ensamblado.</param>
    /// <returns>16 caracteres hexadecimales.</returns>
    public static string CalcularVersion(string contenido, string versionAplicacion)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(versionAplicacion + "|" + contenido));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}
