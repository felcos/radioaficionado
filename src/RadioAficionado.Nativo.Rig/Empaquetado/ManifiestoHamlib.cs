using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadioAficionado.Nativo.Rig.Empaquetado;

/// <summary>
/// Un archivo del paquete oficial de Hamlib que se distribuye con la aplicacion.
/// </summary>
/// <param name="Nombre">Nombre del archivo (sin carpetas: nunca se acepta una ruta).</param>
/// <param name="Sha256">Huella SHA-256 en hexadecimal (64 caracteres). Vacia mientras el manifiesto este sin rellenar.</param>
/// <param name="Obligatorio">True si el paquete no es valido sin este archivo.</param>
/// <param name="Nota">Texto libre para quien mantiene el manifiesto (por ejemplo, "verificar que existe").</param>
public sealed record ArchivoManifiestoHamlib(
    [property: JsonPropertyName("nombre")] string Nombre,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("obligatorio")] bool Obligatorio,
    [property: JsonPropertyName("nota")] string? Nota = null);

/// <summary>
/// Manifiesto del paquete de Hamlib: version y huella SHA-256 esperadas de cada archivo de la distribucion oficial (Art. 22).
/// </summary>
/// <remarks>
/// Los valores los rellena una persona a partir de la release OFICIAL de Hamlib; nunca se inventan ni se copian de una fuente que no sea
/// el repositorio oficial. Mientras falte algun valor obligatorio, la verificacion falla (seguro por defecto).
/// </remarks>
/// <param name="Formato">Identificador del formato.</param>
/// <param name="VersionManifiesto">Version del formato del manifiesto.</param>
/// <param name="VersionHamlib">Version de Hamlib esperada (por ejemplo, 4.6.1). Vacia mientras este sin rellenar.</param>
/// <param name="Plataforma">Plataforma del paquete (por ejemplo, windows-x64).</param>
/// <param name="Origen">Direccion de la release oficial de la que proceden los binarios.</param>
/// <param name="Archivos">Binarios que se distribuyen (ejecutables y bibliotecas).</param>
/// <param name="Licencias">Textos de licencia que viajan con los binarios (se distribuyen siempre).</param>
public sealed record ManifiestoHamlib(
    [property: JsonPropertyName("formato")] string Formato,
    [property: JsonPropertyName("versionManifiesto")] int VersionManifiesto,
    [property: JsonPropertyName("versionHamlib")] string VersionHamlib,
    [property: JsonPropertyName("plataforma")] string Plataforma,
    [property: JsonPropertyName("origen")] string Origen,
    [property: JsonPropertyName("archivos")] IReadOnlyList<ArchivoManifiestoHamlib> Archivos,
    [property: JsonPropertyName("licencias")] IReadOnlyList<ArchivoManifiestoHamlib> Licencias)
{
    /// <summary>Identificador del formato del manifiesto.</summary>
    public const string FormatoActual = "radioaficionado-hamlib-manifiesto";

    private static readonly JsonSerializerOptions _opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// Lee un manifiesto desde JSON.
    /// </summary>
    /// <param name="json">Contenido del archivo.</param>
    /// <returns>El manifiesto.</returns>
    /// <exception cref="FormatException">Si el JSON no es valido o no es un manifiesto de Hamlib.</exception>
    public static ManifiestoHamlib Leer(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException("El manifiesto esta vacio.");
        }

        ManifiestoHamlib? manifiesto;
        try
        {
            manifiesto = JsonSerializer.Deserialize<ManifiestoHamlib>(json, _opciones);
        }
        catch (JsonException ex)
        {
            throw new FormatException("El manifiesto no es un JSON valido.", ex);
        }

        if (manifiesto is null
            || !string.Equals(manifiesto.Formato, FormatoActual, StringComparison.Ordinal)
            || manifiesto.Archivos is null
            || manifiesto.Licencias is null)
        {
            throw new FormatException("El archivo no es un manifiesto de Hamlib de RadioAficionado.");
        }

        return manifiesto;
    }
}
