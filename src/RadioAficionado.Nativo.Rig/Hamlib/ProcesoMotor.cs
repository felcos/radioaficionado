using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Proceso hijo del motor (abstraccion para poder probar el gestor sin lanzar el proceso real).
/// </summary>
public interface IProcesoMotor : IDisposable
{
    /// <summary>Identificador del proceso en el sistema (0 si no aplica).</summary>
    int Id { get; }

    /// <summary>True si el proceso ya termino.</summary>
    bool HaSalido { get; }

    /// <summary>Ultimas lineas que escribio el proceso (salida estandar y de error), para explicar fallos.</summary>
    IReadOnlyList<string> UltimasLineas { get; }

    /// <summary>Espera a que el proceso termine.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task EsperarSalidaAsync(CancellationToken ct);

    /// <summary>Termina el proceso (y sus hijos) sin esperar.</summary>
    void Matar();
}

/// <summary>
/// Crea procesos del motor.
/// </summary>
public interface IFabricaProcesoMotor
{
    /// <summary>Lanza el ejecutable con los argumentos dados (uno a uno, sin shell).</summary>
    /// <param name="rutaEjecutable">Ruta completa del ejecutable (fija, nunca de un cliente remoto).</param>
    /// <param name="argumentos">Argumentos.</param>
    /// <returns>El proceso lanzado.</returns>
    IProcesoMotor Iniciar(string rutaEjecutable, IReadOnlyList<string> argumentos);
}

/// <summary>
/// Lanza el proceso real con <see cref="Process"/>, sin shell, y en Windows lo ata a un objeto de trabajo
/// para que muera con la aplicacion aunque esta se cierre de golpe.
/// </summary>
public sealed class FabricaProcesoRigctld : IFabricaProcesoMotor
{
    /// <inheritdoc />
    public IProcesoMotor Iniciar(string rutaEjecutable, IReadOnlyList<string> argumentos)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rutaEjecutable);
        ArgumentNullException.ThrowIfNull(argumentos);

        ProcessStartInfo info = new()
        {
            FileName = rutaEjecutable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (string argumento in argumentos)
        {
            info.ArgumentList.Add(argumento);
        }

        return new ProcesoMotorReal(info);
    }

    private sealed class ProcesoMotorReal : IProcesoMotor
    {
        private const int MaximoLineas = 50;
        private readonly Process _proceso;
        private readonly ConcurrentQueue<string> _lineas = new();
        private readonly TaskCompletionSource _salida = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ProcesoMotorReal(ProcessStartInfo info)
        {
            _proceso = new Process { StartInfo = info, EnableRaisingEvents = true };
            _proceso.OutputDataReceived += (_, e) => Guardar(e.Data);
            _proceso.ErrorDataReceived += (_, e) => Guardar(e.Data);
            _proceso.Exited += (_, _) => _salida.TrySetResult();
            _proceso.Start();
            _proceso.BeginOutputReadLine();
            _proceso.BeginErrorReadLine();

            if (OperatingSystem.IsWindows())
            {
                ObjetoTrabajoWindows.Asignar(_proceso);
            }

            // Si el proceso ya habia terminado antes de enganchar el evento.
            if (_proceso.HasExited)
            {
                _salida.TrySetResult();
            }
        }

        public int Id => _proceso.Id;

        public bool HaSalido => _salida.Task.IsCompleted || _proceso.HasExited;

        public IReadOnlyList<string> UltimasLineas => _lineas.ToArray();

        public async Task EsperarSalidaAsync(CancellationToken ct)
        {
            await _salida.Task.WaitAsync(ct).ConfigureAwait(false);
        }

        public void Matar()
        {
            try
            {
                if (!_proceso.HasExited)
                {
                    _proceso.Kill(entireProcessTree: true);
                }
            }
            catch (Exception)
            {
                // Ya termino o no hay permiso: el objeto de trabajo lo recogera al cerrar la aplicacion.
            }
        }

        public void Dispose()
        {
            _proceso.Dispose();
        }

        private void Guardar(string? linea)
        {
            if (string.IsNullOrWhiteSpace(linea))
            {
                return;
            }

            _lineas.Enqueue(linea.Trim());
            while (_lineas.Count > MaximoLineas && _lineas.TryDequeue(out _))
            {
            }
        }
    }
}

/// <summary>
/// Objeto de trabajo de Windows con KILL_ON_JOB_CLOSE: todos los procesos asignados mueren cuando se cierra
/// el proceso padre, aunque sea de forma brusca (evita rigctld huerfanos con el puerto serie ocupado).
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ObjetoTrabajoWindows
{
    private const int ClaseLimiteExtendido = 9;
    private const uint LimiteMatarAlCerrar = 0x2000;

    private static readonly object _candado = new();
    private static IntPtr _trabajo = IntPtr.Zero;
    private static bool _intentado;

    /// <summary>Asigna el proceso al objeto de trabajo (si se pudo crear). No lanza excepciones.</summary>
    /// <param name="proceso">Proceso a vigilar.</param>
    public static void Asignar(Process proceso)
    {
        try
        {
            IntPtr trabajo = ObtenerTrabajo();
            if (trabajo != IntPtr.Zero)
            {
                AssignProcessToJobObject(trabajo, proceso.Handle);
            }
        }
        catch (Exception)
        {
            // Sin objeto de trabajo el motor se detiene igualmente con la parada limpia y se limpia al arrancar.
        }
    }

    private static IntPtr ObtenerTrabajo()
    {
        lock (_candado)
        {
            if (_intentado)
            {
                return _trabajo;
            }

            _intentado = true;
            IntPtr trabajo = CreateJobObject(IntPtr.Zero, null);
            if (trabajo == IntPtr.Zero)
            {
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
                    return IntPtr.Zero;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(memoria);
            }

            _trabajo = trabajo;
            return _trabajo;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr atributos, string? nombre);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr trabajo, int clase, IntPtr informacion, uint tamano);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr trabajo, IntPtr proceso);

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
