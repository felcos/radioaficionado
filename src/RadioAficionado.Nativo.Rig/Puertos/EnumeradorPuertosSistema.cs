using System.IO.Ports;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Puertos;

/// <summary>
/// Datos de un puerto leidos del sistema operativo (sin normalizar).
/// </summary>
/// <param name="Nombre">Nombre del puerto (COM3, /dev/ttyUSB0).</param>
/// <param name="Descripcion">Descripcion del dispositivo.</param>
/// <param name="Fabricante">Fabricante.</param>
/// <param name="IdUsb">Identificador USB (VID:PID).</param>
public sealed record InfoPuertoCrudo(string Nombre, string Descripcion, string Fabricante, string IdUsb);

/// <summary>
/// Fuente de nombres de dispositivo de los puertos (registro de Windows, sysfs de Linux...). Se puede sustituir en pruebas.
/// </summary>
public interface IFuenteInfoPuertos
{
    /// <summary>Lee la informacion de los dispositivos con puerto serie que conoce el sistema.</summary>
    /// <returns>Lista (puede estar vacia).</returns>
    IReadOnlyList<InfoPuertoCrudo> Leer();
}

/// <summary>
/// Lee el nombre de los dispositivos USB-serie desde el registro de Windows (Enum\USB y Enum\FTDIBUS).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class FuenteInfoPuertosWindows : IFuenteInfoPuertos
{
    private static readonly Regex _regexVidPid = new(@"VID_(?<vid>[0-9A-Fa-f]{4})[&+]PID_(?<pid>[0-9A-Fa-f]{4})", RegexOptions.Compiled);

    /// <inheritdoc />
    public IReadOnlyList<InfoPuertoCrudo> Leer()
    {
        List<InfoPuertoCrudo> resultado = new();

        foreach (string raiz in new[] { @"SYSTEM\CurrentControlSet\Enum\USB", @"SYSTEM\CurrentControlSet\Enum\FTDIBUS" })
        {
            try
            {
                using RegistryKey? claveRaiz = Registry.LocalMachine.OpenSubKey(raiz);
                if (claveRaiz is null)
                {
                    continue;
                }

                foreach (string dispositivo in claveRaiz.GetSubKeyNames())
                {
                    using RegistryKey? claveDispositivo = claveRaiz.OpenSubKey(dispositivo);
                    if (claveDispositivo is null)
                    {
                        continue;
                    }

                    Match vidPid = _regexVidPid.Match(dispositivo);
                    string idUsb = vidPid.Success ? $"{vidPid.Groups["vid"].Value}:{vidPid.Groups["pid"].Value}".ToUpperInvariant() : string.Empty;

                    foreach (string instancia in claveDispositivo.GetSubKeyNames())
                    {
                        InfoPuertoCrudo? info = LeerInstancia(claveDispositivo, instancia, idUsb);
                        if (info is not null)
                        {
                            resultado.Add(info);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Sin permisos o clave ausente: se devuelve lo que se haya leido.
            }
        }

        return resultado;
    }

    private static InfoPuertoCrudo? LeerInstancia(RegistryKey claveDispositivo, string instancia, string idUsb)
    {
        try
        {
            using RegistryKey? claveInstancia = claveDispositivo.OpenSubKey(instancia);
            using RegistryKey? parametros = claveInstancia?.OpenSubKey("Device Parameters");
            string? puerto = parametros?.GetValue("PortName") as string;
            if (claveInstancia is null || string.IsNullOrWhiteSpace(puerto))
            {
                return null;
            }

            string descripcion = LimpiarDescripcion(claveInstancia.GetValue("FriendlyName") as string, puerto)
                ?? LimpiarDescripcion(claveInstancia.GetValue("DeviceDesc") as string, puerto)
                ?? string.Empty;
            string fabricante = LimpiarFabricante(claveInstancia.GetValue("Mfg") as string);

            return new InfoPuertoCrudo(puerto, descripcion, fabricante, idUsb);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Quita el sufijo " (COMn)" y el prefijo de recurso de una descripcion.</summary>
    /// <param name="texto">Texto del registro.</param>
    /// <param name="puerto">Nombre del puerto.</param>
    /// <returns>Descripcion limpia o null.</returns>
    public static string? LimpiarDescripcion(string? texto, string puerto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        string limpio = texto;
        int separador = limpio.LastIndexOf(';');
        if (limpio.StartsWith('@') && separador >= 0)
        {
            limpio = limpio[(separador + 1)..];
        }

        limpio = limpio.Replace($"({puerto})", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        return limpio.Length == 0 ? null : limpio;
    }

    /// <summary>Extrae el nombre del fabricante de un valor de registro como "@oem12.inf,%mfg%;Silicon Laboratories".</summary>
    /// <param name="texto">Valor del registro.</param>
    /// <returns>Nombre del fabricante, o vacio.</returns>
    public static string LimpiarFabricante(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        int separador = texto.LastIndexOf(';');
        return (separador >= 0 ? texto[(separador + 1)..] : texto).Trim();
    }
}

/// <summary>
/// Lee el nombre de los dispositivos USB-serie desde sysfs en Linux (<c>/sys/class/tty/*/device</c>).
/// </summary>
public sealed class FuenteInfoPuertosLinux : IFuenteInfoPuertos
{
    private readonly string _raizSysfs;

    /// <summary>Crea la fuente.</summary>
    /// <param name="raizSysfs">Raiz de sysfs (por defecto <c>/sys</c>).</param>
    public FuenteInfoPuertosLinux(string raizSysfs = "/sys")
    {
        _raizSysfs = raizSysfs;
    }

    /// <inheritdoc />
    public IReadOnlyList<InfoPuertoCrudo> Leer()
    {
        List<InfoPuertoCrudo> resultado = new();
        string carpetaTty = Path.Combine(_raizSysfs, "class", "tty");

        try
        {
            if (!Directory.Exists(carpetaTty))
            {
                return resultado;
            }

            foreach (string dir in Directory.GetDirectories(carpetaTty))
            {
                string nombre = Path.GetFileName(dir);
                if (!nombre.StartsWith("ttyUSB", StringComparison.Ordinal) && !nombre.StartsWith("ttyACM", StringComparison.Ordinal))
                {
                    continue;
                }

                string? usb = BuscarCarpetaUsb(Path.Combine(dir, "device"));
                if (usb is null)
                {
                    continue;
                }

                string fabricante = LeerTexto(Path.Combine(usb, "manufacturer"));
                string producto = LeerTexto(Path.Combine(usb, "product"));
                string vid = LeerTexto(Path.Combine(usb, "idVendor"));
                string pid = LeerTexto(Path.Combine(usb, "idProduct"));
                string idUsb = vid.Length > 0 && pid.Length > 0 ? $"{vid}:{pid}".ToUpperInvariant() : string.Empty;

                resultado.Add(new InfoPuertoCrudo("/dev/" + nombre, producto, fabricante, idUsb));
            }
        }
        catch (Exception)
        {
            // Sin acceso a sysfs: se devuelve lo leido.
        }

        return resultado;
    }

    private static string? BuscarCarpetaUsb(string dispositivo)
    {
        try
        {
            DirectoryInfo? actual = new DirectoryInfo(dispositivo);
            string? destino = actual.ResolveLinkTarget(true)?.FullName;
            actual = destino is null ? actual : new DirectoryInfo(destino);

            for (int i = 0; i < 6 && actual is not null; i++)
            {
                if (File.Exists(Path.Combine(actual.FullName, "idVendor")))
                {
                    return actual.FullName;
                }

                actual = actual.Parent;
            }
        }
        catch (Exception)
        {
            // Enlace roto: sin informacion.
        }

        return null;
    }

    private static string LeerTexto(string ruta)
    {
        try
        {
            return File.Exists(ruta) ? File.ReadAllText(ruta).Trim() : string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }
}

/// <summary>
/// Lista los puertos serie de la maquina con el nombre del dispositivo cuando el sistema lo conoce.
/// </summary>
public sealed class EnumeradorPuertosSistema : IEnumeradorPuertos
{
    private readonly IFuenteInfoPuertos? _fuente;
    private readonly Func<IReadOnlyList<string>> _nombres;

    /// <summary>Crea el enumerador con las fuentes reales del sistema.</summary>
    public EnumeradorPuertosSistema() : this(CrearFuentePorDefecto(), null)
    {
    }

    /// <summary>
    /// Crea el enumerador (los parametros permiten probarlo).
    /// </summary>
    /// <param name="fuente">Fuente de nombres de dispositivo (null para no usarla).</param>
    /// <param name="nombres">Funcion que lista los nombres de puerto (por defecto <c>SerialPort.GetPortNames</c>).</param>
    public EnumeradorPuertosSistema(IFuenteInfoPuertos? fuente, Func<IReadOnlyList<string>>? nombres)
    {
        _fuente = fuente;
        _nombres = nombres ?? (() => SerialPort.GetPortNames());
    }

    private static IFuenteInfoPuertos? CrearFuentePorDefecto()
    {
        if (OperatingSystem.IsWindows())
        {
            return new FuenteInfoPuertosWindows();
        }

        return OperatingSystem.IsLinux() ? new FuenteInfoPuertosLinux() : null;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<PuertoDisponible>> ListarAsync(CancellationToken ct = default)
    {
        IReadOnlyList<PuertoDisponible> lista = Listar();
        return Task.FromResult(lista);
    }

    /// <summary>
    /// Lista los puertos de forma sincrona.
    /// </summary>
    /// <returns>Puertos ordenados por nombre (orden natural: COM2 antes que COM10).</returns>
    public IReadOnlyList<PuertoDisponible> Listar()
    {
        IReadOnlyList<string> nombres;
        try
        {
            nombres = _nombres();
        }
        catch (Exception)
        {
            nombres = Array.Empty<string>();
        }

        Dictionary<string, InfoPuertoCrudo> info = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (InfoPuertoCrudo item in _fuente?.Leer() ?? Array.Empty<InfoPuertoCrudo>())
            {
                info[item.Nombre] = item;
            }
        }
        catch (Exception)
        {
            // Sin informacion de dispositivos: solo nombres.
        }

        return nombres
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, new ComparadorNatural())
            .Select(n => info.TryGetValue(n, out InfoPuertoCrudo? datos)
                ? new PuertoDisponible(n, datos.Descripcion, datos.Fabricante, datos.IdUsb)
                : new PuertoDisponible(n, string.Empty, string.Empty, string.Empty))
            .ToList();
    }

    private sealed class ComparadorNatural : IComparer<string>
    {
        private static readonly Regex _numero = new(@"\d+", RegexOptions.Compiled);

        public int Compare(string? x, string? y)
        {
            string a = x ?? string.Empty;
            string b = y ?? string.Empty;
            string prefijoA = _numero.Replace(a, string.Empty);
            string prefijoB = _numero.Replace(b, string.Empty);
            int porPrefijo = string.Compare(prefijoA, prefijoB, StringComparison.OrdinalIgnoreCase);
            if (porPrefijo != 0)
            {
                return porPrefijo;
            }

            Match ma = _numero.Match(a);
            Match mb = _numero.Match(b);
            if (ma.Success && mb.Success && long.TryParse(ma.Value, out long na) && long.TryParse(mb.Value, out long nb))
            {
                return na.CompareTo(nb);
            }

            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}

/// <summary>
/// Comprueba si un puerto serie se puede abrir (si lo tiene otra aplicacion, se detecta y no se abre dos veces).
/// </summary>
public sealed class ComprobadorPuertoSerie : IComprobadorPuertoSerie
{
    /// <inheritdoc />
    public string? ComprobarLibre(string puerto)
    {
        if (string.IsNullOrWhiteSpace(puerto))
        {
            return "No se ha indicado el puerto.";
        }

        try
        {
            // DTR y RTS en baja antes de abrir: en muchas interfaces RTS o DTR manejan el PTT y no debe haber una transmision por probar el puerto.
            using SerialPort prueba = new(puerto) { DtrEnable = false, RtsEnable = false };
            prueba.Open();
            prueba.Close();
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return $"El puerto {puerto} esta ocupado por otro programa (o no hay permiso para usarlo). Cierre la otra aplicacion e intentelo de nuevo.";
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or PlatformNotSupportedException)
        {
            return $"El puerto {puerto} no existe o no se puede abrir: {ex.Message}";
        }
    }
}
