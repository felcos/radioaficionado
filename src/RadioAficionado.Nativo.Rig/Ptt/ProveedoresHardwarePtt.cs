using System.Device.Gpio;
using System.Device.Gpio.Drivers;
using System.Globalization;
using HidSharp;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Ptt;

/// <summary>
/// Acceso real a los dispositivos HID con la biblioteca HidSharp (Apache-2.0; Windows, Linux por hidraw y macOS).
/// </summary>
/// <remarks>
/// No se ha podido probar sin una tarjeta real: la comprobacion queda en <c>PENDIENTES.md</c> (HW-PTT-01).
/// </remarks>
public sealed class ProveedorHidSharp : IProveedorHid
{
    /// <inheritdoc />
    public string? MotivoNoDisponible => null;

    /// <inheritdoc />
    public IReadOnlyList<InformacionHid> Listar()
    {
        List<InformacionHid> lista = new();
        foreach (HidDevice dispositivo in DeviceList.Local.GetHidDevices())
        {
            lista.Add(new InformacionHid(
                dispositivo.DevicePath,
                dispositivo.VendorID,
                dispositivo.ProductID,
                LeerTexto(dispositivo.GetProductName),
                LeerTexto(dispositivo.GetSerialNumber) is { Length: > 0 } serie ? serie : null));
        }

        return lista;
    }

    /// <inheritdoc />
    public IDispositivoHid Abrir(string ruta)
    {
        HidDevice? dispositivo = DeviceList.Local.GetHidDevices().FirstOrDefault(d => string.Equals(d.DevicePath, ruta, StringComparison.Ordinal));
        if (dispositivo is null)
        {
            throw new IOException("El dispositivo ya no esta conectado.");
        }

        HidStream flujo = dispositivo.Open();
        return new DispositivoHidSharp(dispositivo, flujo);
    }

    private static string LeerTexto(Func<string> origen)
    {
        try
        {
            return origen() ?? string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private sealed class DispositivoHidSharp : IDispositivoHid
    {
        private readonly HidDevice _dispositivo;
        private readonly HidStream _flujo;
        private bool _cerrado;

        public DispositivoHidSharp(HidDevice dispositivo, HidStream flujo)
        {
            _dispositivo = dispositivo;
            _flujo = flujo;
            _flujo.Closed += (_, _) => _cerrado = true;
        }

        public bool EstaPresente
        {
            get
            {
                if (_cerrado)
                {
                    return false;
                }

                try
                {
                    return DeviceList.Local.GetHidDevices(_dispositivo.VendorID, _dispositivo.ProductID)
                        .Any(d => string.Equals(d.DevicePath, _dispositivo.DevicePath, StringComparison.Ordinal));
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public int LongitudInformeSalida => Math.Max(InformeCm108.LongitudInforme, SafeMaxSalida());

        public void Escribir(ReadOnlySpan<byte> informe)
        {
            _flujo.Write(informe.ToArray());
        }

        public void Dispose()
        {
            _cerrado = true;
            _flujo.Dispose();
        }

        private int SafeMaxSalida()
        {
            try
            {
                return _dispositivo.GetMaxOutputReportLength();
            }
            catch (Exception)
            {
                return InformeCm108.LongitudInforme;
            }
        }
    }
}

/// <summary>
/// Acceso a los pines GPIO de Linux: libgpiod por <c>System.Device.Gpio</c> y, si no esta disponible, <c>/sys/class/gpio</c> (sysfs).
/// </summary>
/// <remarks>
/// <para>En otros sistemas informa <c>solo_linux</c> y no abre nada. sysfs esta obsoleto en el nucleo pero sigue presente en muchas
/// distribuciones de placas; se usa solo como ultimo recurso. Al cerrar, la linea NO se desexporta ni se libera: se deja como salida
/// en su nivel de reposo para que un pin flotante no active el PTT.</para>
/// <para>No se ha podido probar con una placa real: HW-PTT-02 en <c>PENDIENTES.md</c>.</para>
/// </remarks>
public sealed class ProveedorGpioSistema : IProveedorGpio
{
    private readonly ProveedorGpioSysfs _sysfs;
    private readonly ILogger? _logger;
    private readonly string _directorioDev;

    /// <summary>
    /// Crea el proveedor.
    /// </summary>
    /// <param name="sysfs">Proveedor de respaldo por sysfs (por defecto el real).</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="directorioDev">Directorio con los <c>gpiochipN</c> (por defecto <c>/dev</c>; las pruebas lo cambian).</param>
    public ProveedorGpioSistema(ProveedorGpioSysfs? sysfs = null, ILogger? logger = null, string directorioDev = "/dev")
    {
        _sysfs = sysfs ?? new ProveedorGpioSysfs();
        _logger = logger;
        _directorioDev = directorioDev;
    }

    /// <inheritdoc />
    public string? MotivoNoDisponible
    {
        get
        {
            if (!OperatingSystem.IsLinux())
            {
                return "solo_linux";
            }

            return ListarChips().Count == 0 ? "sin_chips_gpio" : null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> ListarChips()
    {
        if (!OperatingSystem.IsLinux())
        {
            return Array.Empty<string>();
        }

        SortedSet<string> chips = new(StringComparer.Ordinal);
        try
        {
            if (Directory.Exists(_directorioDev))
            {
                foreach (string ruta in Directory.GetFileSystemEntries(_directorioDev, "gpiochip*"))
                {
                    chips.Add(Path.GetFileName(ruta));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogDebug(ex, "No se pudieron listar los chips GPIO de {Directorio}.", _directorioDev);
        }

        foreach (string chip in _sysfs.ListarChips())
        {
            chips.Add(chip);
        }

        return chips.ToList();
    }

    /// <inheritdoc />
    public IPuertoGpio Abrir(string chip, int linea, bool nivelInicial)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("El PTT por pin solo esta disponible en Linux.");
        }

        if (!ProveedorGpioSysfs.NombreChipValido(chip, out int numeroChip))
        {
            throw new ArgumentException("El chip debe tener la forma gpiochipN.", nameof(chip));
        }

        try
        {
            GpioController controlador = new(new LibGpiodDriver(numeroChip));
            controlador.OpenPin(linea, PinMode.Output, nivelInicial ? PinValue.High : PinValue.Low);
            return new PuertoGpioSystemDevice(controlador, linea);
        }
        catch (UnauthorizedAccessException)
        {
            throw;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or PlatformNotSupportedException or IOException or InvalidOperationException or NotSupportedException)
        {
            _logger?.LogWarning(ex, "libgpiod no disponible o fallo al abrir {Chip}:{Linea}; se prueba sysfs.", chip, linea);
            return _sysfs.Abrir(chip, linea, nivelInicial);
        }
    }

    private sealed class PuertoGpioSystemDevice : IPuertoGpio
    {
        private readonly GpioController _controlador;
        private readonly int _linea;

        public PuertoGpioSystemDevice(GpioController controlador, int linea)
        {
            _controlador = controlador;
            _linea = linea;
        }

        public bool Nivel
        {
            get => _controlador.Read(_linea) == PinValue.High;
            set => _controlador.Write(_linea, value ? PinValue.High : PinValue.Low);
        }

        public void Dispose() => _controlador.Dispose();
    }
}

/// <summary>
/// Acceso a GPIO por <c>/sys/class/gpio</c> (interfaz obsoleta, ultimo recurso). La ruta base es configurable para poder probarlo con una carpeta temporal.
/// </summary>
public sealed class ProveedorGpioSysfs : IProveedorGpio
{
    private readonly string _raiz;

    /// <summary>Crea el proveedor.</summary>
    /// <param name="raiz">Raiz de sysfs GPIO (por defecto <c>/sys/class/gpio</c>).</param>
    public ProveedorGpioSysfs(string raiz = "/sys/class/gpio")
    {
        _raiz = raiz;
    }

    /// <inheritdoc />
    public string? MotivoNoDisponible => ListarChips().Count == 0 ? "sin_chips_gpio" : null;

    /// <summary>Comprueba el nombre <c>gpiochipN</c> y devuelve N.</summary>
    /// <param name="chip">Nombre.</param>
    /// <param name="numero">Numero de chip.</param>
    /// <returns>True si es valido.</returns>
    public static bool NombreChipValido(string? chip, out int numero)
    {
        numero = -1;
        return chip is not null
            && chip.StartsWith("gpiochip", StringComparison.Ordinal)
            && chip.Length > 8
            && chip.Length <= 14
            && int.TryParse(chip.AsSpan(8), NumberStyles.None, CultureInfo.InvariantCulture, out numero);
    }

    /// <inheritdoc />
    public IReadOnlyList<string> ListarChips()
    {
        try
        {
            if (!Directory.Exists(_raiz))
            {
                return Array.Empty<string>();
            }

            return Directory.GetDirectories(_raiz, "gpiochip*").Select(d => Path.GetFileName(d)).Order(StringComparer.Ordinal).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    /// <inheritdoc />
    public IPuertoGpio Abrir(string chip, int linea, bool nivelInicial)
    {
        if (!NombreChipValido(chip, out _))
        {
            throw new ArgumentException("El chip debe tener la forma gpiochipN.", nameof(chip));
        }

        if (linea is < 0 or > 511)
        {
            throw new ArgumentOutOfRangeException(nameof(linea), linea, "La linea debe estar entre 0 y 511.");
        }

        string directorioChip = Path.Combine(_raiz, chip);
        if (!Directory.Exists(directorioChip))
        {
            throw new IOException("El chip GPIO no existe.");
        }

        // Numeracion global = base del chip + linea.
        int baseChip = 0;
        string archivoBase = Path.Combine(directorioChip, "base");
        if (File.Exists(archivoBase) && int.TryParse(File.ReadAllText(archivoBase).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int leida))
        {
            baseChip = leida;
        }

        int global = baseChip + linea;
        string directorioLinea = Path.Combine(_raiz, "gpio" + global.ToString(CultureInfo.InvariantCulture));
        if (!Directory.Exists(directorioLinea))
        {
            File.WriteAllText(Path.Combine(_raiz, "export"), global.ToString(CultureInfo.InvariantCulture));
        }

        // Fijar el nivel de reposo ANTES de declarar la salida evita un pulso: con "high" o "low" la linea nace ya en ese nivel.
        File.WriteAllText(Path.Combine(directorioLinea, "direction"), nivelInicial ? "high" : "low");
        return new PuertoGpioSysfs(Path.Combine(directorioLinea, "value"));
    }

    private sealed class PuertoGpioSysfs : IPuertoGpio
    {
        private readonly string _archivoValor;

        public PuertoGpioSysfs(string archivoValor)
        {
            _archivoValor = archivoValor;
        }

        public bool Nivel
        {
            get => File.ReadAllText(_archivoValor).Trim() == "1";
            set => File.WriteAllText(_archivoValor, value ? "1" : "0");
        }

        public void Dispose()
        {
            // La linea no se desexporta: se deja como salida en su ultimo nivel (el controlador la deja en reposo antes de cerrar).
        }
    }
}
