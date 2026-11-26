using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadioAficionado.Compartido.Plataforma;

/// <summary>Un fichero dentro de un paquete de configuracion.</summary>
/// <param name="Ruta">Ruta relativa dentro del paquete (con barras, sin salir de el).</param>
/// <param name="Sha256">Suma SHA-256 en hexadecimal minusculas.</param>
/// <param name="Tamano">Tamano en bytes.</param>
public sealed record FicheroPaquete(string Ruta, string Sha256, long Tamano);

/// <summary>Un area del paquete (configuracion, accesibilidad, perfiles...) y sus ficheros.</summary>
/// <param name="Id">Identificador del area.</param>
/// <param name="Ficheros">Ficheros del area.</param>
public sealed record AreaPaquete(string Id, IReadOnlyList<FicheroPaquete> Ficheros);

/// <summary>
/// Manifiesto de un paquete de configuracion (<c>manifiesto.json</c> en la raiz del zip).
/// </summary>
/// <param name="Esquema">Version de esquema del formato del paquete.</param>
/// <param name="VersionApp">Version de la aplicacion que lo creo.</param>
/// <param name="CreadoEn">Fecha de creacion (UTC).</param>
/// <param name="Areas">Areas incluidas.</param>
/// <param name="IncluyeSecretos">True si hay un fichero de secretos cifrado con frase de paso.</param>
public sealed record ManifiestoPaquete(int Esquema, string VersionApp, DateTimeOffset CreadoEn, IReadOnlyList<AreaPaquete> Areas, bool IncluyeSecretos)
{
    /// <summary>Version de esquema que sabe leer esta version.</summary>
    public const int EsquemaActual = 1;

    /// <summary>Extension recomendada del paquete.</summary>
    public const string Extension = ".rapaquete";

    /// <summary>Nombre del manifiesto dentro del zip.</summary>
    public const string NombreManifiesto = "manifiesto.json";

    /// <summary>Nombre del fichero de secretos cifrado dentro del zip.</summary>
    public const string NombreSecretos = "secretos.cifrado";

    /// <summary>Tope de tamano de un paquete que se importa (200 MB).</summary>
    public const long TamanoMaximo = 200L * 1024 * 1024;

    private static readonly JsonSerializerOptions _json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    /// <summary>Serializa el manifiesto.</summary>
    /// <returns>JSON.</returns>
    public string ALJson() => JsonSerializer.Serialize(this, _json);

    /// <summary>Lee un manifiesto.</summary>
    /// <param name="json">Texto JSON.</param>
    /// <returns>Manifiesto, o nulo si no es valido.</returns>
    public static ManifiestoPaquete? DesdeJson(string json)
    {
        try
        {
            ManifiestoPaquete? m = JsonSerializer.Deserialize<ManifiestoPaquete>(json, _json);
            return m is null || m.Areas is null || m.Esquema < 1 ? null : m;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
