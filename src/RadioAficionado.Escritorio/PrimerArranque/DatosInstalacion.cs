using System.Text.Json;

namespace RadioAficionado.Escritorio.PrimerArranque;

/// <summary>
/// Datos que deja el instalador en <c>instalacion.json</c> junto al ejecutable: tema e idioma elegidos en el asistente
/// de instalacion y carpeta de WSJT-X si ya estaba instalado. Todos los campos son opcionales.
/// </summary>
/// <param name="Tema">Identificador de tema elegido (por ejemplo <c>azul-claro</c>) o nulo.</param>
/// <param name="Idioma">Codigo de idioma elegido (por ejemplo <c>es</c>) o nulo.</param>
/// <param name="CarpetaBinWsjtx">Carpeta <c>bin</c> de WSJT-X detectada por el instalador, o nulo.</param>
public sealed record DatosInstalacion(string? Tema, string? Idioma, string? CarpetaBinWsjtx)
{
    /// <summary>Nombre del fichero que escribe el instalador.</summary>
    public const string NombreFichero = "instalacion.json";

    /// <summary>Sin datos (no hay instalador o el fichero no es valido).</summary>
    public static DatosInstalacion Vacios { get; } = new(null, null, null);

    /// <summary>Lee el fichero del instalador. Si no existe o esta corrupto devuelve <see cref="Vacios"/> (degradacion elegante).</summary>
    /// <param name="carpeta">Carpeta de la aplicacion.</param>
    /// <returns>Los datos leidos o <see cref="Vacios"/>.</returns>
    public static DatosInstalacion Leer(string carpeta)
    {
        try
        {
            string ruta = Path.Combine(carpeta, NombreFichero);
            if (!File.Exists(ruta))
            {
                return Vacios;
            }

            using JsonDocument documento = JsonDocument.Parse(File.ReadAllText(ruta));
            JsonElement raiz = documento.RootElement;
            return raiz.ValueKind != JsonValueKind.Object
                ? Vacios
                : new DatosInstalacion(Texto(raiz, "tema"), Texto(raiz, "idioma"), Texto(raiz, "wsjtxCarpetaBin"));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return Vacios;
        }
    }

    private static string? Texto(JsonElement raiz, string nombre)
    {
        return raiz.TryGetProperty(nombre, out JsonElement valor) && valor.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(valor.GetString())
            ? valor.GetString()
            : null;
    }
}
