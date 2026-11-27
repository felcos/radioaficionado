namespace RadioAficionado.Servicio.Seguridad;

/// <summary>Resultado de comprobar donde escucha Kestrel frente al ajuste de acceso por red.</summary>
/// <param name="UrlsFueraDeLoopback">Direcciones de escucha que no son de loopback.</param>
/// <param name="AccesoRedActivo">Si el acceso por red (emergencias) esta activado.</param>
public sealed record ResultadoEscucha(IReadOnlyList<string> UrlsFueraDeLoopback, bool AccesoRedActivo)
{
    /// <summary>True si se escucha fuera de loopback con el acceso por red desactivado: configuracion incoherente que expone el servicio sin que el usuario lo haya decidido.</summary>
    public bool Incoherente => UrlsFueraDeLoopback.Count > 0 && !AccesoRedActivo;
}

/// <summary>
/// Comprobaciones de entorno al arrancar el Servicio: (a) Kestrel no debe escuchar fuera de loopback con el acceso por red desactivado
/// y (b) la carpeta de datos no deberia estar en una ruta sincronizada con la nube (OneDrive, Dropbox, Google Drive...), que puede subir
/// la base de datos, los tokens y las claves, y corromper SQLite con sincronizaciones a medias.
/// </summary>
public static class VerificadorEntornoServicio
{
    /// <summary>Ajuste (<c>Servicio:PermitirEscuchaFueraDeLoopback</c>) para tolerar la escucha en red con un aviso en lugar de abortar el arranque.</summary>
    public const string ClavePermitirEscuchaExterna = "Servicio:PermitirEscuchaFueraDeLoopback";

    private static readonly string[] _marcasSincronizacion =
    [
        "OneDrive", "Dropbox", "Google Drive", "GoogleDrive", "Google Drive File Stream", "iCloudDrive", "iCloud Drive", "pCloud Drive", "MEGA", "Box Sync"
    ];

    /// <summary>True si el host de la URL es de loopback (<c>localhost</c>, <c>127.x</c> o <c>[::1]</c>).</summary>
    /// <param name="host">Host sin puerto.</param>
    /// <returns>True si es de loopback.</returns>
    public static bool EsHostLoopback(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        string limpio = host.Trim().Trim('[', ']');
        if (string.Equals(limpio, "localhost", StringComparison.OrdinalIgnoreCase) || limpio.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return System.Net.IPAddress.TryParse(limpio, out System.Net.IPAddress? ip) && System.Net.IPAddress.IsLoopback(ip);
    }

    /// <summary>Devuelve las URLs de escucha que no son de loopback (comodines <c>+</c>, <c>*</c>, <c>0.0.0.0</c>, <c>[::]</c>, IP de red o nombres de host).</summary>
    /// <param name="urls">URLs de escucha (admite varias separadas por <c>;</c>).</param>
    /// <returns>Las URLs expuestas.</returns>
    public static IReadOnlyList<string> UrlsFueraDeLoopback(IEnumerable<string>? urls)
    {
        List<string> expuestas = [];
        foreach (string url in (urls ?? []).SelectMany(u => (u ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            string reemplazada = url.Replace("://+", "://comodin.invalido", StringComparison.Ordinal).Replace("://*", "://comodin.invalido", StringComparison.Ordinal);
            if (!Uri.TryCreate(reemplazada, UriKind.Absolute, out Uri? uri))
            {
                // Una URL que no se puede analizar no se da por segura.
                expuestas.Add(url);
                continue;
            }

            if (!EsHostLoopback(uri.Host))
            {
                expuestas.Add(url);
            }
        }

        return expuestas;
    }

    /// <summary>Evalua la escucha frente al ajuste de acceso por red.</summary>
    /// <param name="urls">URLs de escucha.</param>
    /// <param name="accesoRedActivo">Acceso por red activado.</param>
    /// <returns>El resultado.</returns>
    public static ResultadoEscucha EvaluarEscucha(IEnumerable<string>? urls, bool accesoRedActivo) => new(UrlsFueraDeLoopback(urls), accesoRedActivo);

    /// <summary>Resuelve la carpeta de datos del Servicio (<c>ControlRig:CarpetaDatos</c> o <c>%APPDATA%\RadioAficionado</c>).</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <returns>La ruta.</returns>
    public static string ResolverCarpetaDatos(Microsoft.Extensions.Configuration.IConfiguration? configuracion)
        => configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

    /// <summary>Detecta si una ruta cuelga de una carpeta sincronizada con la nube.</summary>
    /// <param name="ruta">Ruta a comprobar.</param>
    /// <param name="raicesExtra">Raices adicionales conocidas (por ejemplo las variables de entorno de OneDrive).</param>
    /// <returns>El nombre del servicio detectado o null.</returns>
    public static string? DetectarRutaSincronizada(string? ruta, IEnumerable<string?>? raicesExtra = null)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            return null;
        }

        string completa;
        try
        {
            completa = Path.GetFullPath(ruta);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        foreach (string? raiz in raicesExtra ?? [])
        {
            if (string.IsNullOrWhiteSpace(raiz))
            {
                continue;
            }

            string normalizada = Path.GetFullPath(raiz).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (completa.StartsWith(normalizada, StringComparison.OrdinalIgnoreCase))
            {
                return "OneDrive";
            }
        }

        string[] segmentos = completa.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, '\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string segmento in segmentos)
        {
            foreach (string marca in _marcasSincronizacion)
            {
                bool coincide = marca.Length <= 4
                    ? string.Equals(segmento, marca, StringComparison.OrdinalIgnoreCase)
                    : segmento.StartsWith(marca, StringComparison.OrdinalIgnoreCase);
                if (coincide)
                {
                    return marca.StartsWith("Google", StringComparison.OrdinalIgnoreCase) ? "Google Drive" : marca;
                }
            }
        }

        return null;
    }

    /// <summary>Raices de OneDrive segun las variables de entorno del sistema.</summary>
    /// <returns>Las raices definidas.</returns>
    public static IReadOnlyList<string?> RaicesOneDriveDelEntorno() =>
    [
        Environment.GetEnvironmentVariable("OneDrive"),
        Environment.GetEnvironmentVariable("OneDriveCommercial"),
        Environment.GetEnvironmentVariable("OneDriveConsumer")
    ];
}
