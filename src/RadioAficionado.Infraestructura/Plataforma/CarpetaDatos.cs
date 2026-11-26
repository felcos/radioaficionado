using System.Text;
using System.Text.Json;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>Ubicacion resuelta de la carpeta de datos.</summary>
/// <param name="Carpeta">Ruta de la carpeta.</param>
/// <param name="Origen"><c>entorno</c>, <c>puntero</c>, <c>portable</c> o <c>predeterminada</c>.</param>
/// <param name="Disponible">False si la carpeta elegida no esta accesible (por ejemplo una unidad externa desconectada).</param>
public sealed record UbicacionDatos(string Carpeta, string Origen, bool Disponible);

/// <summary>
/// Decide donde viven los datos del usuario: variable de entorno <c>RADIOAFICIONADO_DATOS</c>, puntero guardado junto a la carpeta predeterminada
/// (<c>ubicacion-datos.json</c>, porque <c>configuracion.json</c> vive dentro de la carpeta movida), modo portable (fichero <c>portable.flag</c> junto
/// al ejecutable: los datos van en <c>datos/</c> a su lado) o la carpeta predeterminada.
/// </summary>
public static class ResolutorCarpetaDatos
{
    /// <summary>Nombre del fichero puntero.</summary>
    public const string NombrePuntero = "ubicacion-datos.json";

    /// <summary>Nombre del fichero que activa el modo portable.</summary>
    public const string NombreMarcaPortable = "portable.flag";

    /// <summary>Variable de entorno que fuerza la carpeta de datos.</summary>
    public const string VariableEntorno = "RADIOAFICIONADO_DATOS";

    /// <summary>Resuelve la ubicacion.</summary>
    /// <param name="carpetaPredeterminada">Carpeta de datos de la plataforma (donde vive el puntero).</param>
    /// <param name="carpetaEjecutable">Carpeta del ejecutable (modo portable).</param>
    /// <param name="valorEntorno">Valor de la variable de entorno (nulo: se lee del proceso).</param>
    /// <returns>Ubicacion y si esta disponible.</returns>
    public static UbicacionDatos Resolver(string carpetaPredeterminada, string? carpetaEjecutable = null, string? valorEntorno = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaPredeterminada);
        string? entorno = valorEntorno ?? Environment.GetEnvironmentVariable(VariableEntorno);
        if (!string.IsNullOrWhiteSpace(entorno))
        {
            return Evaluar(entorno, "entorno");
        }

        string? puntero = LeerPuntero(carpetaPredeterminada);
        if (!string.IsNullOrWhiteSpace(puntero))
        {
            return Evaluar(puntero, "puntero");
        }

        if (!string.IsNullOrWhiteSpace(carpetaEjecutable) && File.Exists(Path.Combine(carpetaEjecutable, NombreMarcaPortable)))
        {
            return Evaluar(Path.Combine(carpetaEjecutable, "datos"), "portable");
        }

        return new UbicacionDatos(carpetaPredeterminada, "predeterminada", true);
    }

    /// <summary>Guarda el puntero a una carpeta personalizada (unidad externa, carpeta sincronizada).</summary>
    /// <param name="carpetaPredeterminada">Carpeta donde vive el puntero.</param>
    /// <param name="carpetaElegida">Carpeta elegida.</param>
    public static void GuardarPuntero(string carpetaPredeterminada, string carpetaElegida)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaPredeterminada);
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaElegida);
        FicheroJson.Escribir(Path.Combine(carpetaPredeterminada, NombrePuntero), new Puntero(Path.GetFullPath(carpetaElegida)));
    }

    /// <summary>Quita el puntero (vuelve a la carpeta predeterminada o portable).</summary>
    /// <param name="carpetaPredeterminada">Carpeta donde vive el puntero.</param>
    /// <returns>True si existia.</returns>
    public static bool QuitarPuntero(string carpetaPredeterminada)
    {
        string ruta = Path.Combine(carpetaPredeterminada, NombrePuntero);
        if (!File.Exists(ruta))
        {
            return false;
        }

        File.Delete(ruta);
        return true;
    }

    private static string? LeerPuntero(string carpetaPredeterminada) =>
        FicheroJson.Leer<Puntero?>(Path.Combine(carpetaPredeterminada, NombrePuntero), () => null)?.Carpeta;

    private static UbicacionDatos Evaluar(string carpeta, string origen)
    {
        string completa = Path.GetFullPath(carpeta);
        bool disponible = Directory.Exists(completa) || (Directory.Exists(Path.GetDirectoryName(completa) ?? string.Empty));
        return new UbicacionDatos(completa, origen, disponible);
    }

    private sealed record Puntero(string Carpeta);
}

/// <summary>
/// Bloqueo de la carpeta de datos compartida entre equipos (sincronizadores de ficheros, unidad externa): el primero que la abre escribe; el segundo ve un
/// aviso con quien la tiene y no escribe. El bloqueo se libera al cerrar el proceso o al desechar el objeto.
/// </summary>
public sealed class BloqueoCarpetaDatos : IDisposable
{
    /// <summary>Nombre del fichero de bloqueo.</summary>
    public const string NombreFichero = "datos.lock";

    private readonly FileStream _flujo;

    private BloqueoCarpetaDatos(FileStream flujo)
    {
        _flujo = flujo;
    }

    /// <summary>Intenta tomar el bloqueo de la carpeta.</summary>
    /// <param name="carpeta">Carpeta de datos.</param>
    /// <param name="ocupadoPor">Si esta ocupada, descripcion de quien la tiene (equipo y proceso).</param>
    /// <returns>El bloqueo, o nulo si otro lo tiene.</returns>
    public static BloqueoCarpetaDatos? Intentar(string carpeta, out string? ocupadoPor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpeta);
        Directory.CreateDirectory(carpeta);
        string ruta = Path.Combine(carpeta, NombreFichero);
        try
        {
            FileStream flujo = new(ruta, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            flujo.SetLength(0);
            byte[] info = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { equipo = Environment.MachineName, proceso = Environment.ProcessId, desde = DateTimeOffset.UtcNow }));
            flujo.Write(info, 0, info.Length);
            flujo.Flush();
            ocupadoPor = null;
            return new BloqueoCarpetaDatos(flujo);
        }
        catch (IOException)
        {
            ocupadoPor = LeerInfo(ruta);
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        string ruta = _flujo.Name;
        _flujo.Dispose();
        try
        {
            File.Delete(ruta);
        }
        catch (IOException)
        {
            // Otro equipo pudo tomarlo ya: no pasa nada.
        }
    }

    private static string LeerInfo(string ruta)
    {
        try
        {
            using FileStream f = new(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using StreamReader lector = new(f, Encoding.UTF8);
            string texto = lector.ReadToEnd();
            return string.IsNullOrWhiteSpace(texto) ? "desconocido" : texto;
        }
        catch (IOException)
        {
            return "desconocido";
        }
    }
}
