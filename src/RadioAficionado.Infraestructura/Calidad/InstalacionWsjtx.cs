using System.Globalization;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Calidad;

/// <summary>Instalacion de WSJT-X encontrada en el equipo del usuario (se usa solo como programas aparte).</summary>
/// <param name="Carpeta">Carpeta con los ejecutables.</param>
/// <param name="Jt9">Ruta de <c>jt9</c> (o nulo si no esta).</param>
/// <param name="Wsprd">Ruta de <c>wsprd</c> (o nulo).</param>
/// <param name="Ft8code">Ruta de <c>ft8code</c> (o nulo).</param>
/// <param name="Version">Version detectada (o nulo).</param>
public sealed record InstalacionWsjtx(string Carpeta, string? Jt9, string? Wsprd, string? Ft8code, string? Version);

/// <summary>Valida la ruta de un ejecutable externo: nombre exacto, ruta local absoluta (nunca de red ni relativa) y existencia.</summary>
public static class ValidadorRutaMotor
{
    /// <summary>Valida una ruta de ejecutable.</summary>
    /// <param name="ruta">Ruta propuesta.</param>
    /// <param name="nombreEsperado">Nombre de fichero exacto sin extension (por ejemplo <c>jt9</c>).</param>
    /// <returns>Disponibilidad con el motivo si no es valida.</returns>
    public static EstadoDisponibilidad Validar(string? ruta, string nombreEsperado)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            return EstadoDisponibilidad.No("ruta_vacia");
        }

        if (ruta.StartsWith(@"\\", StringComparison.Ordinal) || ruta.StartsWith("//", StringComparison.Ordinal))
        {
            return EstadoDisponibilidad.No("ruta_de_red_no_permitida");
        }

        if (ruta.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(ruta))
        {
            return EstadoDisponibilidad.No("ruta_no_absoluta");
        }

        string nombre = Path.GetFileNameWithoutExtension(ruta);
        string extension = Path.GetExtension(ruta);
        bool extensionValida = OperatingSystem.IsWindows()
            ? string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase)
            : extension.Length == 0;
        StringComparison comparacion = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.Equals(nombre, nombreEsperado, comparacion) || !extensionValida)
        {
            return EstadoDisponibilidad.No("nombre_de_fichero_no_valido");
        }

        return File.Exists(ruta) ? EstadoDisponibilidad.Si : EstadoDisponibilidad.No("no_existe");
    }
}

/// <summary>Busca la instalacion de WSJT-X del usuario en las carpetas habituales y en una ruta configurada.</summary>
public sealed class DetectorInstalacionWsjtx
{
    private static readonly Regex _version = new(@"WSJT-X\s+([0-9][0-9A-Za-z.\-]*)", RegexOptions.Compiled);

    private readonly IEjecutorProcesos _ejecutor;
    private readonly Func<string?> _carpetaConfigurada;
    private readonly bool _incluirHabituales;

    /// <summary>Crea el detector.</summary>
    /// <param name="ejecutor">Ejecutor de procesos (para leer la version).</param>
    /// <param name="carpetaConfigurada">Funcion con la carpeta configurada por el usuario (opcional).</param>
    /// <param name="incluirHabituales">False para mirar solo la carpeta configurada (pruebas herméticas).</param>
    public DetectorInstalacionWsjtx(IEjecutorProcesos ejecutor, Func<string?>? carpetaConfigurada = null, bool incluirHabituales = true)
    {
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        _carpetaConfigurada = carpetaConfigurada ?? (() => null);
        _incluirHabituales = incluirHabituales;
    }

    /// <summary>Carpetas candidatas, la configurada primero.</summary>
    /// <returns>Rutas de carpetas.</returns>
    public IReadOnlyList<string> Candidatas()
    {
        List<string> lista = new();
        string? configurada = _carpetaConfigurada();
        if (!string.IsNullOrWhiteSpace(configurada))
        {
            lista.Add(configurada);
        }

        if (!_incluirHabituales)
        {
            return lista;
        }

        if (OperatingSystem.IsWindows())
        {
            foreach (string baseRuta in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"C:\WSJT" })
            {
                if (string.IsNullOrWhiteSpace(baseRuta) || !Directory.Exists(baseRuta))
                {
                    continue;
                }

                lista.Add(Path.Combine(baseRuta, "wsjtx", "bin"));
                try
                {
                    foreach (string sub in Directory.EnumerateDirectories(baseRuta, "wsjtx*"))
                    {
                        lista.Add(Path.Combine(sub, "bin"));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Carpeta no legible: se ignora como candidata.
                }
            }
        }
        else
        {
            lista.AddRange(new[] { "/usr/bin", "/usr/local/bin", "/opt/wsjtx/bin", "/Applications/wsjtx.app/Contents/MacOS" });
        }

        return lista.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Detecta la instalacion: la primera carpeta candidata con <c>jt9</c> valido.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Instalacion, o nulo si no hay ninguna.</returns>
    public async Task<InstalacionWsjtx?> DetectarAsync(CancellationToken ct = default)
    {
        foreach (string carpeta in Candidatas())
        {
            if (!Path.IsPathFullyQualified(carpeta) || carpeta.StartsWith(@"\\", StringComparison.Ordinal))
            {
                continue;
            }

            string sufijo = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
            string jt9 = Path.Combine(carpeta, "jt9" + sufijo);
            if (!ValidadorRutaMotor.Validar(jt9, "jt9").Disponible)
            {
                continue;
            }

            string wsprd = Path.Combine(carpeta, "wsprd" + sufijo);
            string ft8code = Path.Combine(carpeta, "ft8code" + sufijo);
            string version = Path.Combine(carpeta, "wsjtx_app_version" + sufijo);
            string? textoVersion = null;
            if (File.Exists(version))
            {
                ResultadoProceso r = await _ejecutor.EjecutarAsync(version, new[] { "-v" }, carpeta, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
                textoVersion = ParsearVersion(r.Salida);
            }

            return new InstalacionWsjtx(
                carpeta,
                jt9,
                ValidadorRutaMotor.Validar(wsprd, "wsprd").Disponible ? wsprd : null,
                ValidadorRutaMotor.Validar(ft8code, "ft8code").Disponible ? ft8code : null,
                textoVersion);
        }

        return null;
    }

    /// <summary>Extrae la version de la salida de <c>wsjtx_app_version</c> ("WSJT-X 2.7.0").</summary>
    /// <param name="salida">Salida del programa.</param>
    /// <returns>Version o nulo.</returns>
    public static string? ParsearVersion(string? salida)
    {
        if (string.IsNullOrWhiteSpace(salida))
        {
            return null;
        }

        Match m = _version.Match(salida);
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }
}

/// <summary>Interpreta la salida de <c>jt9</c> y <c>wsprd</c>.</summary>
public static class ParserSalidaWsjtx
{
    private static readonly Regex _lineaJt9 = new(@"^(\d{6})\s+(-?\d+)\s+(-?\d+\.\d)\s+(\d+)\s+(\S+)\s+(.*?)\s*$", RegexOptions.Compiled);
    private static readonly Regex _lineaWsprd = new(@"^(\d{4})\s+(-?\d+)\s+(-?\d+\.\d+)\s+(\d+\.\d+)\s+(-?\d+)\s+(\S.*?)\s*$", RegexOptions.Compiled);
    private static readonly Regex _marcaAp = new(@"\s{2,}(a\d|\?)\s*$", RegexOptions.Compiled);

    /// <summary>Resultado de interpretar la salida: mensajes, lineas no reconocidas y si termino correctamente.</summary>
    /// <param name="Mensajes">Mensajes validos.</param>
    /// <param name="LineasNoReconocidas">Lineas que no son ni mensaje ni marcas conocidas.</param>
    /// <param name="Terminado">True si aparece la marca de fin de decodificacion.</param>
    public sealed record Resultado(IReadOnlyList<MensajeReferencia> Mensajes, int LineasNoReconocidas, bool Terminado);

    /// <summary>Interpreta la salida de <c>jt9</c> de un fichero.</summary>
    /// <param name="salida">Salida estandar.</param>
    /// <param name="idPeriodo">Periodo <c>YYMMDD_HHMMSS</c> del fichero decodificado.</param>
    /// <param name="modo">Modo.</param>
    /// <param name="origen">Origen para los mensajes.</param>
    /// <returns>Mensajes y estado.</returns>
    public static Resultado ParsearJt9(string salida, string idPeriodo, ModoOperacion modo, string origen = "jt9")
    {
        string hora = idPeriodo.Length >= 13 ? idPeriodo.Substring(7, 6) : string.Empty;
        List<MensajeReferencia> mensajes = new();
        int noReconocidas = 0;
        bool terminado = false;
        foreach (string linea in salida.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string limpia = linea.TrimEnd('\r');
            if (limpia.StartsWith("<DecodeFinished>", StringComparison.Ordinal))
            {
                terminado = true;
                continue;
            }

            Match m = _lineaJt9.Match(limpia);
            if (!m.Success || m.Groups[1].Value != hora)
            {
                noReconocidas++;
                continue;
            }

            string texto = _marcaAp.Replace(m.Groups[6].Value, string.Empty).Trim();
            if (texto.Length == 0)
            {
                noReconocidas++;
                continue;
            }

            mensajes.Add(new MensajeReferencia(
                idPeriodo,
                modo,
                texto,
                int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                origen));
        }

        return new Resultado(mensajes, noReconocidas, terminado);
    }

    /// <summary>
    /// Interpreta la salida de <c>wsprd</c> (formato documentado <c>HHMM snr dt frecuenciaMHz deriva indicativo localizador dBm</c>;
    /// no verificado con senales reales en este equipo).
    /// </summary>
    /// <param name="salida">Salida estandar.</param>
    /// <param name="idPeriodo">Periodo <c>YYMMDD_HHMMSS</c>.</param>
    /// <param name="frecuenciaDialMHz">Frecuencia de dial pasada a <c>wsprd</c>.</param>
    /// <returns>Mensajes y estado.</returns>
    public static Resultado ParsearWsprd(string salida, string idPeriodo, double frecuenciaDialMHz)
    {
        List<MensajeReferencia> mensajes = new();
        int noReconocidas = 0;
        bool terminado = false;
        foreach (string linea in salida.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string limpia = linea.TrimEnd('\r');
            if (limpia.StartsWith("<DecodeFinished>", StringComparison.Ordinal))
            {
                terminado = true;
                continue;
            }

            Match m = _lineaWsprd.Match(limpia);
            if (!m.Success)
            {
                noReconocidas++;
                continue;
            }

            double frecuenciaMHz = double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
            int audio = (int)Math.Round(((frecuenciaMHz - frecuenciaDialMHz) * 1_000_000.0) + 1500.0);
            mensajes.Add(new MensajeReferencia(
                idPeriodo,
                ModoOperacion.WSPR,
                m.Groups[6].Value.Trim(),
                audio,
                int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                "wsprd"));
        }

        return new Resultado(mensajes, noReconocidas, terminado);
    }
}
