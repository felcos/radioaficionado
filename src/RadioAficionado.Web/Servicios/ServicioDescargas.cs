using System.Text.Json;

namespace RadioAficionado.Web.Servicios;

/// <summary>Un instalador publicado en la carpeta de descargas del sitio.</summary>
/// <param name="Sistema">Clave del sistema: <c>windows</c>, <c>linux-appimage</c>, <c>linux-deb</c> o <c>macos</c>.</param>
/// <param name="Archivo">Nombre del fichero (sin ruta).</param>
/// <param name="Version">Version del instalador.</param>
/// <param name="Tamano">Tamano en bytes (leido del fichero real).</param>
/// <param name="Sha256">Huella SHA-256 en hexadecimal minusculas.</param>
public sealed record DescargaDisponible(string Sistema, string Archivo, string Version, long Tamano, string Sha256);

/// <summary>
/// Lista los instaladores realmente presentes en la carpeta de descargas, segun su <c>manifiesto.json</c>.
/// Solo se ofrece lo que existe en disco: ningun boton apunta a un fichero que dara 404.
/// </summary>
/// <param name="carpeta">Carpeta de descargas (fuera de wwwroot, configurable en <c>Sitio:RutaDescargas</c>).</param>
public sealed class ServicioDescargas(string carpeta)
{
    /// <summary>Nombre del manifiesto dentro de la carpeta.</summary>
    public const string NombreManifiesto = "manifiesto.json";

    private static readonly HashSet<string> _sistemasValidos = new(StringComparer.Ordinal) { "windows", "linux-appimage", "linux-deb", "macos" };

    /// <summary>Carpeta fisica de descargas.</summary>
    public string Carpeta { get; } = carpeta;

    /// <summary>Instaladores disponibles. Un manifiesto ausente o corrupto devuelve una lista vacia.</summary>
    /// <returns>Lista (posiblemente vacia) de descargas con fichero existente y nombre seguro.</returns>
    public IReadOnlyList<DescargaDisponible> Listar()
    {
        try
        {
            string ruta = Path.Combine(Carpeta, NombreManifiesto);
            if (!File.Exists(ruta))
            {
                return [];
            }

            using JsonDocument documento = JsonDocument.Parse(File.ReadAllText(ruta));
            string version = documento.RootElement.TryGetProperty("version", out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
            if (!documento.RootElement.TryGetProperty("archivos", out JsonElement archivos) || archivos.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            List<DescargaDisponible> resultado = [];
            foreach (JsonElement entrada in archivos.EnumerateArray())
            {
                string? archivo = Texto(entrada, "archivo");
                string? sistema = Texto(entrada, "sistema");
                string? sha = Texto(entrada, "sha256");
                if (archivo is null || sistema is null || sha is null || !_sistemasValidos.Contains(sistema)
                    || archivo != Path.GetFileName(archivo) || archivo.StartsWith('.') || !EsHexadecimal(sha, 64))
                {
                    continue;
                }

                FileInfo fisico = new(Path.Combine(Carpeta, archivo));
                if (fisico.Exists)
                {
                    resultado.Add(new DescargaDisponible(sistema, archivo, version, fisico.Length, sha.ToLowerInvariant()));
                }
            }

            return resultado;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Deduce el sistema recomendado a partir del User-Agent del navegador.</summary>
    /// <param name="userAgent">Cabecera User-Agent.</param>
    /// <returns><c>windows</c>, <c>linux</c>, <c>macos</c> o nulo si no se reconoce.</returns>
    public static string? SistemaDelNavegador(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return null;
        }

        if (userAgent.Contains("Windows", StringComparison.OrdinalIgnoreCase))
        {
            return "windows";
        }

        if (userAgent.Contains("Android", StringComparison.OrdinalIgnoreCase) || userAgent.Contains("iPhone", StringComparison.OrdinalIgnoreCase) || userAgent.Contains("iPad", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (userAgent.Contains("Macintosh", StringComparison.OrdinalIgnoreCase) || userAgent.Contains("Mac OS X", StringComparison.OrdinalIgnoreCase))
        {
            return "macos";
        }

        return userAgent.Contains("Linux", StringComparison.OrdinalIgnoreCase) || userAgent.Contains("X11", StringComparison.OrdinalIgnoreCase) ? "linux" : null;
    }

    private static string? Texto(JsonElement e, string nombre)
    {
        return e.TryGetProperty(nombre, out JsonElement valor) && valor.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(valor.GetString()) ? valor.GetString() : null;
    }

    private static bool EsHexadecimal(string texto, int longitud)
    {
        return texto.Length == longitud && texto.All(Uri.IsHexDigit);
    }
}
