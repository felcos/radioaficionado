using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace RadioAficionado.Compartido.Procesos;

/// <summary>
/// Agrupa procesos hijo (Pat, Direwolf, ARDOP, rigctld, rotctld...) para que mueran con el proceso que los lanzo, aunque ese proceso
/// termine de forma brusca. En Windows usa un objeto de trabajo con <c>KILL_ON_JOB_CLOSE</c>; en Linux y macOS no hace nada
/// (<see cref="Disponible"/> es falso y <see cref="Asignar"/> devuelve falso) y el cierre limpio sigue a cargo de cada gestor.
/// </summary>
public interface IObjetoTrabajoProcesos
{
    /// <summary>Hay un mecanismo real de "matar con el padre" en esta plataforma y se pudo crear.</summary>
    bool Disponible { get; }

    /// <summary>Ata un proceso al objeto de trabajo. Nunca lanza excepciones.</summary>
    /// <param name="proceso">Proceso recien arrancado.</param>
    /// <returns>True si quedo atado; false si no hay soporte, ya habia terminado o fallo.</returns>
    bool Asignar(Process proceso);
}

/// <summary>Operaciones del sistema que necesita el objeto de trabajo (separadas para poder sustituirlas en las pruebas).</summary>
public interface IApiObjetoTrabajo
{
    /// <summary>La plataforma admite objetos de trabajo.</summary>
    bool Soportado { get; }

    /// <summary>Crea un objeto de trabajo con "matar todo al cerrar".</summary>
    /// <returns>Identificador opaco del objeto de trabajo, o <see cref="IntPtr.Zero"/> si no se pudo.</returns>
    IntPtr CrearConMatarAlCerrar();

    /// <summary>Ata un proceso al objeto de trabajo.</summary>
    /// <param name="trabajo">Identificador devuelto por <see cref="CrearConMatarAlCerrar"/>.</param>
    /// <param name="proceso">Proceso.</param>
    /// <returns>True si se ato.</returns>
    bool Asignar(IntPtr trabajo, Process proceso);

    /// <summary>Cierra el objeto de trabajo (en Windows mata los procesos atados).</summary>
    /// <param name="trabajo">Identificador.</param>
    void Cerrar(IntPtr trabajo);
}

/// <summary>Implementacion de <see cref="IObjetoTrabajoProcesos"/> sobre <see cref="IApiObjetoTrabajo"/>; perezosa y con degradacion sin excepciones.</summary>
public sealed class ObjetoTrabajoProcesos : IObjetoTrabajoProcesos, IDisposable
{
    private readonly IApiObjetoTrabajo _api;
    private readonly object _candado = new();
    private IntPtr _trabajo = IntPtr.Zero;
    private bool _intentado;
    private bool _liberado;

    /// <summary>Crea el objeto con la API real de la plataforma.</summary>
    public ObjetoTrabajoProcesos() : this(ApiObjetoTrabajoSistema.Instancia)
    {
    }

    /// <summary>Crea el objeto con una API concreta (pruebas).</summary>
    /// <param name="api">API del sistema.</param>
    public ObjetoTrabajoProcesos(IApiObjetoTrabajo api)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
    }

    /// <summary>Instancia compartida por todos los gestores de procesos del programa (un unico objeto de trabajo).</summary>
    public static ObjetoTrabajoProcesos Compartido { get; } = new();

    /// <inheritdoc />
    public bool Disponible => ObtenerTrabajo() != IntPtr.Zero;

    /// <inheritdoc />
    public bool Asignar(Process proceso)
    {
        if (proceso is null)
        {
            return false;
        }

        try
        {
            IntPtr trabajo = ObtenerTrabajo();
            return trabajo != IntPtr.Zero && _api.Asignar(trabajo, proceso);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or DllNotFoundException or EntryPointNotFoundException)
        {
            // Sin objeto de trabajo el gestor sigue parando el proceso con su cierre limpio.
            return false;
        }
    }

    /// <summary>Cierra el objeto de trabajo: en Windows termina los procesos atados.</summary>
    public void Dispose()
    {
        lock (_candado)
        {
            if (_liberado)
            {
                return;
            }

            _liberado = true;
            if (_trabajo != IntPtr.Zero)
            {
                _api.Cerrar(_trabajo);
                _trabajo = IntPtr.Zero;
            }
        }
    }

    private IntPtr ObtenerTrabajo()
    {
        lock (_candado)
        {
            if (_intentado || _liberado)
            {
                return _trabajo;
            }

            _intentado = true;
            if (!_api.Soportado)
            {
                return IntPtr.Zero;
            }

            try
            {
                _trabajo = _api.CrearConMatarAlCerrar();
            }
            catch (Exception ex) when (ex is Win32Exception or DllNotFoundException or EntryPointNotFoundException)
            {
                _trabajo = IntPtr.Zero;
            }

            return _trabajo;
        }
    }
}

/// <summary>API real: P/Invoke de kernel32 con un manejador seguro (<see cref="SafeHandle"/>) por objeto de trabajo.</summary>
internal sealed class ApiObjetoTrabajoSistema : IApiObjetoTrabajo
{
    private const int ClaseLimiteExtendido = 9;
    private const uint LimiteMatarAlCerrar = 0x2000;

    private readonly Dictionary<IntPtr, ManejadorTrabajo> _manejadores = new();

    private ApiObjetoTrabajoSistema()
    {
    }

    /// <summary>Instancia unica.</summary>
    public static ApiObjetoTrabajoSistema Instancia { get; } = new();

    /// <inheritdoc />
    public bool Soportado => OperatingSystem.IsWindows();

    /// <inheritdoc />
    public IntPtr CrearConMatarAlCerrar()
    {
        if (!OperatingSystem.IsWindows())
        {
            return IntPtr.Zero;
        }

        return CrearWindows();
    }

    /// <inheritdoc />
    public bool Asignar(IntPtr trabajo, Process proceso)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        return AsignarWindows(trabajo, proceso);
    }

    /// <inheritdoc />
    public void Cerrar(IntPtr trabajo)
    {
        ManejadorTrabajo? manejador;
        lock (_manejadores)
        {
            _manejadores.Remove(trabajo, out manejador);
        }

        manejador?.Dispose();
    }

    [SupportedOSPlatform("windows")]
    private bool AsignarWindows(IntPtr trabajo, Process proceso)
    {
        ManejadorTrabajo? manejador;
        lock (_manejadores)
        {
            _manejadores.TryGetValue(trabajo, out manejador);
        }

        return manejador is not null && !manejador.IsInvalid && !manejador.IsClosed && AssignProcessToJobObject(manejador, proceso.SafeHandle);
    }

    [SupportedOSPlatform("windows")]
    private IntPtr CrearWindows()
    {
        ManejadorTrabajo trabajo = CreateJobObject(IntPtr.Zero, null);
        if (trabajo.IsInvalid)
        {
            trabajo.Dispose();
            return IntPtr.Zero;
        }

        JOBOBJECT_EXTENDED_LIMIT_INFORMATION limites = new();
        limites.BasicLimitInformation.LimitFlags = LimiteMatarAlCerrar;
        int tamano = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        IntPtr memoria = Marshal.AllocHGlobal(tamano);
        try
        {
            Marshal.StructureToPtr(limites, memoria, false);
            if (!SetInformationJobObject(trabajo, ClaseLimiteExtendido, memoria, (uint)tamano))
            {
                trabajo.Dispose();
                return IntPtr.Zero;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(memoria);
        }

        IntPtr clave = trabajo.DangerousGetHandle();
        lock (_manejadores)
        {
            _manejadores[clave] = trabajo;
        }

        return clave;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ManejadorTrabajo CreateJobObject(IntPtr atributos, string? nombre);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(ManejadorTrabajo trabajo, int clase, IntPtr informacion, uint tamano);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(ManejadorTrabajo trabajo, SafeProcessHandle proceso);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr manejador);

    /// <summary>Manejador seguro de un objeto de trabajo: se cierra con <c>CloseHandle</c>.</summary>
    private sealed class ManejadorTrabajo : SafeHandleZeroOrMinusOneIsInvalid
    {
        public ManejadorTrabajo() : base(true)
        {
        }

        protected override bool ReleaseHandle() => CloseHandle(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }
}
