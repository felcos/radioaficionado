namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Datos del entorno que usa <see cref="DetectorTqsl"/> para localizar TQSL. Se pueden sustituir en los tests.
/// </summary>
/// <param name="ExisteArchivo">Función que indica si un fichero existe.</param>
/// <param name="ProgramFiles">Valor de %ProgramFiles% (Windows).</param>
/// <param name="ProgramFilesX86">Valor de %ProgramFiles(x86)% (Windows).</param>
/// <param name="VariablePath">Valor de la variable de entorno PATH.</param>
/// <param name="EsWindows">True en Windows.</param>
/// <param name="EsMac">True en macOS.</param>
public sealed record EntornoDeteccionTqsl(
    Func<string, bool> ExisteArchivo,
    string? ProgramFiles,
    string? ProgramFilesX86,
    string? VariablePath,
    bool EsWindows,
    bool EsMac)
{
    /// <summary>
    /// Crea el entorno del sistema actual.
    /// </summary>
    /// <returns>Entorno real de la máquina.</returns>
    public static EntornoDeteccionTqsl Actual()
    {
        return new EntornoDeteccionTqsl(
            File.Exists,
            Environment.GetEnvironmentVariable("ProgramFiles"),
            Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
            Environment.GetEnvironmentVariable("PATH"),
            OperatingSystem.IsWindows(),
            OperatingSystem.IsMacOS());
    }
}

/// <summary>
/// Localiza el ejecutable de TQSL: ruta configurada, rutas habituales de instalación y, por último, el PATH.
/// </summary>
public static class DetectorTqsl
{
    /// <summary>
    /// Devuelve la ruta del ejecutable de TQSL o null si no se encuentra.
    /// </summary>
    /// <param name="rutaConfigurada">Ruta indicada por el usuario (puede ser null o no existir).</param>
    /// <param name="entorno">Entorno donde buscar.</param>
    /// <returns>Ruta del ejecutable, o null.</returns>
    public static string? Detectar(string? rutaConfigurada, EntornoDeteccionTqsl entorno)
    {
        ArgumentNullException.ThrowIfNull(entorno);

        if (!string.IsNullOrWhiteSpace(rutaConfigurada) && entorno.ExisteArchivo(rutaConfigurada))
        {
            return rutaConfigurada;
        }

        foreach (string ruta in ObtenerRutasHabituales(entorno))
        {
            if (entorno.ExisteArchivo(ruta))
            {
                return ruta;
            }
        }

        return BuscarEnPath(entorno);
    }

    /// <summary>
    /// Devuelve las rutas de instalación habituales según el sistema operativo.
    /// </summary>
    /// <param name="entorno">Entorno donde buscar.</param>
    /// <returns>Rutas candidatas en orden de preferencia.</returns>
    public static IReadOnlyList<string> ObtenerRutasHabituales(EntornoDeteccionTqsl entorno)
    {
        ArgumentNullException.ThrowIfNull(entorno);

        List<string> rutas = new();
        if (entorno.EsWindows)
        {
            AgregarSiHay(rutas, entorno.ProgramFilesX86);
            AgregarSiHay(rutas, entorno.ProgramFiles);
        }
        else if (entorno.EsMac)
        {
            rutas.Add("/Applications/TQSL.app/Contents/MacOS/tqsl");
            rutas.Add("/Applications/tqsl.app/Contents/MacOS/tqsl");
        }
        else
        {
            rutas.Add("/usr/bin/tqsl");
            rutas.Add("/usr/local/bin/tqsl");
        }

        return rutas;
    }

    private static void AgregarSiHay(List<string> rutas, string? baseProgramas)
    {
        if (!string.IsNullOrWhiteSpace(baseProgramas))
        {
            rutas.Add(Path.Combine(baseProgramas, "TrustedQSL", "tqsl.exe"));
        }
    }

    private static string? BuscarEnPath(EntornoDeteccionTqsl entorno)
    {
        if (string.IsNullOrWhiteSpace(entorno.VariablePath))
        {
            return null;
        }

        string[] nombres = entorno.EsWindows ? new[] { "tqsl.exe" } : new[] { "tqsl" };
        foreach (string carpeta in entorno.VariablePath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (string nombre in nombres)
            {
                string candidata = Path.Combine(carpeta, nombre);
                if (entorno.ExisteArchivo(candidata))
                {
                    return candidata;
                }
            }
        }

        return null;
    }
}
