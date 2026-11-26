namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Hamlib encontrado en la maquina.
/// </summary>
/// <param name="RutaRigctld">Ruta completa del demonio rigctld.</param>
/// <param name="RutaRigctl">Ruta completa de rigctl (para listar modelos y capacidades). Puede ser null.</param>
/// <param name="Origen">Descripcion de donde se encontro (variable de entorno, carpeta de la aplicacion, PATH, WSJT-X...).</param>
public sealed record InstalacionHamlib(string RutaRigctld, string? RutaRigctl, string Origen);

/// <summary>
/// Detecta si Hamlib esta instalado.
/// </summary>
public interface ILocalizadorHamlib
{
    /// <summary>Busca Hamlib en la maquina.</summary>
    /// <returns>La instalacion o null si no se encuentra.</returns>
    InstalacionHamlib? Localizar();
}

/// <summary>
/// Busca <c>rigctld</c> en este orden: variable <c>RADIOAFICIONADO_HAMLIB_DIR</c>, carpeta <c>hamlib</c> junto a la aplicacion,
/// el PATH y las carpetas habituales (copia de WSJT-X, instalador oficial de Hamlib).
/// </summary>
/// <remarks>
/// El ejecutable nunca se toma de datos que envie un cliente remoto: solo de esta lista fija y de la variable de entorno del propio equipo.
/// No descarga nada.
/// </remarks>
public sealed class LocalizadorHamlib : ILocalizadorHamlib
{
    /// <summary>Nombre de la variable de entorno que fija la carpeta de Hamlib.</summary>
    public const string VariableDirectorio = "RADIOAFICIONADO_HAMLIB_DIR";

    private static readonly string[] _nombresRigctld = { "rigctld", "rigctld-wsjtx" };
    private static readonly string[] _nombresRigctl = { "rigctl", "rigctl-wsjtx" };

    private readonly Func<string, string?> _leerEntorno;
    private readonly IReadOnlyList<(string Directorio, string Origen)> _extras;
    private readonly bool _incluirHabituales;
    private InstalacionHamlib? _cache;
    private bool _buscado;

    /// <summary>
    /// Crea el localizador con la configuracion por defecto.
    /// </summary>
    public LocalizadorHamlib() : this(null, null, true)
    {
    }

    /// <summary>
    /// Crea el localizador (los parametros permiten probarlo sin tocar el sistema real).
    /// </summary>
    /// <param name="directoriosExtra">Carpetas adicionales a mirar primero (pares carpeta y descripcion).</param>
    /// <param name="leerEntorno">Lector de variables de entorno (por defecto el del sistema).</param>
    /// <param name="incluirHabituales">True para mirar el PATH y las carpetas habituales.</param>
    public LocalizadorHamlib(
        IEnumerable<(string Directorio, string Origen)>? directoriosExtra,
        Func<string, string?>? leerEntorno,
        bool incluirHabituales)
    {
        _extras = directoriosExtra?.ToList() ?? new List<(string, string)>();
        _leerEntorno = leerEntorno ?? (nombre => Environment.GetEnvironmentVariable(nombre));
        _incluirHabituales = incluirHabituales;
    }

    /// <inheritdoc />
    public InstalacionHamlib? Localizar()
    {
        if (_buscado)
        {
            return _cache;
        }

        _cache = Buscar();
        _buscado = true;
        return _cache;
    }

    private InstalacionHamlib? Buscar()
    {
        foreach ((string directorio, string origen) in Candidatos())
        {
            InstalacionHamlib? encontrada = ProbarDirectorio(directorio, origen);
            if (encontrada is not null)
            {
                return encontrada;
            }
        }

        return null;
    }

    private IEnumerable<(string Directorio, string Origen)> Candidatos()
    {
        foreach ((string, string) extra in _extras)
        {
            yield return extra;
        }

        string? entorno = _leerEntorno(VariableDirectorio);
        if (!string.IsNullOrWhiteSpace(entorno))
        {
            yield return (entorno, $"variable {VariableDirectorio}");
        }

        if (!_incluirHabituales)
        {
            yield break;
        }

        yield return (Path.Combine(AppContext.BaseDirectory, "hamlib"), "carpeta hamlib de la aplicacion");
        yield return (Path.Combine(AppContext.BaseDirectory, "hamlib", "bin"), "carpeta hamlib de la aplicacion");

        string? path = _leerEntorno("PATH");
        if (!string.IsNullOrWhiteSpace(path))
        {
            foreach (string directorio in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                yield return (directorio.Trim().Trim('"'), "PATH del sistema");
            }
        }

        if (OperatingSystem.IsWindows())
        {
            yield return (@"C:\WSJT\wsjtx\bin", "copia de WSJT-X");
            string? archivos = _leerEntorno("ProgramFiles");
            if (!string.IsNullOrWhiteSpace(archivos))
            {
                yield return (Path.Combine(archivos, "wsjtx", "bin"), "copia de WSJT-X");
                foreach (string dir in SubdirectoriosSeguros(archivos, "hamlib*"))
                {
                    yield return (Path.Combine(dir, "bin"), "instalacion de Hamlib");
                }
            }

            string? c = _leerEntorno("SystemDrive");
            if (!string.IsNullOrWhiteSpace(c))
            {
                foreach (string dir in SubdirectoriosSeguros(c + Path.DirectorySeparatorChar, "hamlib*"))
                {
                    yield return (Path.Combine(dir, "bin"), "instalacion de Hamlib");
                }
            }
        }
        else
        {
            yield return ("/usr/local/bin", "instalacion del sistema");
            yield return ("/usr/bin", "instalacion del sistema");
            yield return ("/opt/homebrew/bin", "Homebrew");
        }
    }

    private static IEnumerable<string> SubdirectoriosSeguros(string raiz, string patron)
    {
        try
        {
            return Directory.Exists(raiz) ? Directory.GetDirectories(raiz, patron) : Array.Empty<string>();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    private static InstalacionHamlib? ProbarDirectorio(string directorio, string origen)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directorio) || !Directory.Exists(directorio))
            {
                return null;
            }

            string? rigctld = BuscarEjecutable(directorio, _nombresRigctld);
            if (rigctld is null)
            {
                return null;
            }

            string? rigctl = BuscarEjecutable(directorio, _nombresRigctl);
            return new InstalacionHamlib(rigctld, rigctl, origen);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? BuscarEjecutable(string directorio, string[] nombres)
    {
        string extension = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
        foreach (string nombre in nombres)
        {
            string ruta = Path.Combine(directorio, nombre + extension);
            if (File.Exists(ruta))
            {
                return ruta;
            }
        }

        return null;
    }
}
