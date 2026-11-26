using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Nativo.Packet;

/// <summary>Proceso de TNC en marcha (real o simulado en las pruebas).</summary>
public interface IProcesoTnc : IDisposable
{
    /// <summary>Identificador del proceso.</summary>
    int Id { get; }

    /// <summary>True si el proceso ya termino.</summary>
    bool HaTerminado { get; }

    /// <summary>Se dispara por cada linea de salida (estandar o de error).</summary>
    event Action<string>? LineaSalida;

    /// <summary>Se dispara cuando el proceso termina, con su codigo de salida.</summary>
    event Action<int>? Terminado;

    /// <summary>Termina el proceso y sus hijos.</summary>
    void Terminar();
}

/// <summary>Fabrica de procesos de TNC.</summary>
public interface IFabricaProcesoTnc
{
    /// <summary>Inicia el proceso sin shell, con los argumentos como lista (nunca concatenados).</summary>
    /// <param name="ejecutable">Ruta del ejecutable.</param>
    /// <param name="argumentos">Argumentos.</param>
    /// <returns>El proceso en marcha.</returns>
    IProcesoTnc Iniciar(string ejecutable, IReadOnlyList<string> argumentos);
}

/// <summary>
/// Genera el fichero de configuracion de Direwolf a partir de los ajustes. Las claves siguen la documentacion de Direwolf que se recuerda
/// (ADEVICE, ACHANNELS, CHANNEL, MYCALL, MODEM, KISSPORT, AGWPORT, PTT): NO estan verificadas contra la version instalada (ver PENDIENTES.md).
/// </summary>
public static class GeneradorConfiguracionDirewolf
{
    /// <summary>Genera el texto de la configuracion.</summary>
    /// <param name="c">Ajustes de Direwolf.</param>
    /// <param name="indicativo">Indicativo propio.</param>
    /// <returns>Texto del fichero de configuracion.</returns>
    public static string Generar(ConfiguracionDirewolf c, string indicativo)
    {
        ArgumentNullException.ThrowIfNull(c);
        StringBuilder t = new();
        t.AppendLine("# Generado por RadioAficionado. No editar: se regenera en cada inicio.");
        if (!string.IsNullOrWhiteSpace(c.DispositivoEntrada) || !string.IsNullOrWhiteSpace(c.DispositivoSalida))
        {
            t.Append("ADEVICE ").Append(Entrecomillar(c.DispositivoEntrada)).Append(' ').AppendLine(Entrecomillar(c.DispositivoSalida));
        }

        t.AppendLine("ACHANNELS 1");
        t.AppendLine("CHANNEL 0");
        if (!string.IsNullOrWhiteSpace(indicativo))
        {
            t.Append("MYCALL ").AppendLine(LimpiarToken(indicativo));
        }

        t.AppendLine("MODEM 1200");
        t.Append("KISSPORT ").AppendLine(c.PuertoKiss.ToString(CultureInfo.InvariantCulture));
        // AGWPORT 0 desactiva el puerto AGW: solo se abre si el usuario lo pide (H5: superficie de ataque minima).
        t.Append("AGWPORT ").AppendLine((c.UsarAgw ? c.PuertoAgw : 0).ToString(CultureInfo.InvariantCulture));
        switch (c.MetodoPtt)
        {
            case "Serie" when !string.IsNullOrWhiteSpace(c.PuertoPtt):
                t.Append("PTT ").Append(LimpiarToken(c.PuertoPtt)).AppendLine(" RTS");
                break;
            case "Rigctld" when !string.IsNullOrWhiteSpace(c.DireccionRigctld):
                t.Append("PTT RIG 2 ").AppendLine(LimpiarToken(c.DireccionRigctld));
                break;
        }

        return t.ToString();
    }

    private static string Entrecomillar(string texto)
    {
        string limpio = new(texto.Where(ch => !char.IsControl(ch) && ch != '"').ToArray());
        return limpio.Contains(' ') ? "\"" + limpio + "\"" : (limpio.Length == 0 ? "default" : limpio);
    }

    private static string LimpiarToken(string texto)
    {
        return new string(texto.Where(ch => !char.IsControl(ch) && !char.IsWhiteSpace(ch)).ToArray());
    }
}

/// <summary>Fabrica real de procesos de Direwolf: sin shell, con <see cref="ProcessStartInfo.ArgumentList"/> y objeto de trabajo en Windows.</summary>
public sealed class FabricaProcesoDirewolf : IFabricaProcesoTnc
{
    /// <inheritdoc />
    public IProcesoTnc Iniciar(string ejecutable, IReadOnlyList<string> argumentos)
    {
        ProcessStartInfo info = new(ejecutable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(ejecutable) ?? AppContext.BaseDirectory
        };

        foreach (string argumento in argumentos)
        {
            info.ArgumentList.Add(argumento);
        }

        Process proceso = new() { StartInfo = info, EnableRaisingEvents = true };
        ProcesoReal envoltorio = new(proceso);
        proceso.Start();
        envoltorio.Arrancado();
        return envoltorio;
    }

    private sealed class ProcesoReal : IProcesoTnc
    {
        private readonly Process _proceso;
        private readonly ObjetoTrabajoProceso? _trabajo;

        public ProcesoReal(Process proceso)
        {
            _proceso = proceso;
            _proceso.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    LineaSalida?.Invoke(e.Data);
                }
            };
            _proceso.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    LineaSalida?.Invoke(e.Data);
                }
            };
            _proceso.Exited += (_, _) => Terminado?.Invoke(SeguroCodigoSalida());
            _trabajo = OperatingSystem.IsWindows() ? new ObjetoTrabajoProceso() : null;
        }

        public int Id => _proceso.Id;

        public bool HaTerminado
        {
            get
            {
                try
                {
                    return _proceso.HasExited;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            }
        }

        public event Action<string>? LineaSalida;

        public event Action<int>? Terminado;

        public void Arrancado()
        {
            _trabajo?.Asignar(_proceso);
            _proceso.BeginOutputReadLine();
            _proceso.BeginErrorReadLine();
        }

        public void Terminar()
        {
            try
            {
                if (!_proceso.HasExited)
                {
                    _proceso.Kill(entireProcessTree: true);
                }
            }
            catch (Exception excepcion) when (excepcion is InvalidOperationException or Win32Exception)
            {
                // Ya habia terminado.
            }
        }

        public void Dispose()
        {
            Terminar();
            _trabajo?.Dispose();
            _proceso.Dispose();
        }

        private int SeguroCodigoSalida()
        {
            try
            {
                return _proceso.ExitCode;
            }
            catch (InvalidOperationException)
            {
                return -1;
            }
        }
    }
}

/// <summary>
/// Objeto de trabajo de Windows con "matar al cerrar": si la aplicacion muere (incluso de golpe), el sistema termina los procesos asignados.
/// En otros sistemas no hace nada (se limpia por PID huerfano al arrancar).
/// </summary>
internal sealed class ObjetoTrabajoProceso : IDisposable
{
    private IntPtr _manejador;

    public ObjetoTrabajoProceso()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            _manejador = CreateJobObject(IntPtr.Zero, null);
            if (_manejador == IntPtr.Zero)
            {
                return;
            }

            JOBOBJECT_EXTENDED_LIMIT_INFORMATION info = new();
            info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            int longitud = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
            IntPtr puntero = Marshal.AllocHGlobal(longitud);
            try
            {
                Marshal.StructureToPtr(info, puntero, false);
                if (!SetInformationJobObject(_manejador, 9, puntero, (uint)longitud))
                {
                    CloseHandle(_manejador);
                    _manejador = IntPtr.Zero;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(puntero);
            }
        }
        catch (Exception excepcion) when (excepcion is DllNotFoundException or EntryPointNotFoundException)
        {
            _manejador = IntPtr.Zero;
        }
    }

    public void Asignar(Process proceso)
    {
        if (_manejador != IntPtr.Zero)
        {
            try
            {
                AssignProcessToJobObject(_manejador, proceso.Handle);
            }
            catch (Exception excepcion) when (excepcion is InvalidOperationException or Win32Exception)
            {
                // El proceso ya termino.
            }
        }
    }

    public void Dispose()
    {
        if (_manejador != IntPtr.Zero)
        {
            CloseHandle(_manejador);
            _manejador = IntPtr.Zero;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr atributos, string? nombre);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr trabajo, int clase, IntPtr informacion, uint longitud);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr trabajo, IntPtr proceso);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr manejador);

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

/// <summary>
/// Gestor de Direwolf como proceso externo: lo lanza a partir de una configuracion generada, vigila su estado y su salida, lo termina junto con la
/// aplicacion, limpia procesos huerfanos al arrancar y corta los reinicios en bucle (disyuntor). No incluye Direwolf ni lo descarga (licencia GPL:
/// es un programa de terceros que elige el usuario).
/// </summary>
public sealed class GestorProcesoDirewolf : IGestorProcesoTnc
{
    private const int LineasConservadas = 200;
    private static readonly TimeSpan _tiempoEstable = TimeSpan.FromSeconds(60);

    private readonly Func<IReadOnlyList<IPEndPoint>> _obtenerListeners;
    private readonly IFabricaProcesoTnc _fabrica;
    private readonly string _carpetaDatos;
    private readonly ILogger<GestorProcesoDirewolf>? _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly TimeProvider _reloj;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private readonly Queue<string> _salida = new();
    private readonly object _cerrojoSalida = new();
    private IProcesoTnc? _proceso;
    private ConfiguracionDirewolf? _configuracion;
    private string _indicativo = string.Empty;
    private EstadoProcesoTnc _estado = EstadoProcesoTnc.Detenido;
    private int _reiniciosSeguidos;
    private DateTime _inicioUtc;
    private bool _detencionPedida;
    private volatile bool _liberado;

    /// <summary>Crea el gestor.</summary>
    /// <param name="carpetaDatos">Carpeta local donde se escribe la configuracion generada y el archivo de PID.</param>
    /// <param name="fabrica">Fabrica de procesos (null: la real).</param>
    /// <param name="logger">Registro opcional.</param>
    /// <param name="esperar">Espera antes de reiniciar (null: la real, 2 s por reinicio).</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    /// <param name="obtenerListeners">Lista de listeners TCP activos (null: <c>IPGlobalProperties.GetActiveTcpListeners</c>); inyectable en pruebas.</param>
    public GestorProcesoDirewolf(
        string carpetaDatos,
        IFabricaProcesoTnc? fabrica = null,
        ILogger<GestorProcesoDirewolf>? logger = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null,
        TimeProvider? reloj = null,
        Func<IReadOnlyList<IPEndPoint>>? obtenerListeners = null)
    {
        _obtenerListeners = obtenerListeners ?? ListenersTcpDelSistema;
        _carpetaDatos = string.IsNullOrWhiteSpace(carpetaDatos) ? throw new ArgumentException("Falta la carpeta de datos.", nameof(carpetaDatos)) : carpetaDatos;
        _fabrica = fabrica ?? new FabricaProcesoDirewolf();
        _logger = logger;
        _esperar = esperar ?? ((t, ct) => Task.Delay(t, ct));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public EstadoProcesoTnc Estado
    {
        get
        {
            lock (_cerrojoSalida)
            {
                return _estado;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SalidaReciente
    {
        get
        {
            lock (_cerrojoSalida)
            {
                return _salida.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public event Action<EstadoProcesoTnc>? EstadoCambiado;

    /// <summary>Aviso de exposicion de puertos detectado tras el ultimo arranque (null si no hay).</summary>
    public string? AvisoExposicion { get; private set; }

    /// <summary>Se dispara cuando se detecta que KISS/AGW escuchan fuera de loopback.</summary>
    public event Action<string>? PuertosExpuestosDetectados;

    /// <summary>Listeners TCP reales del sistema.</summary>
    /// <returns>Lista de extremos en escucha.</returns>
    private static IReadOnlyList<IPEndPoint> ListenersTcpDelSistema()
    {
        return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
    }

    /// <summary>
    /// Devuelve los puertos pedidos que tienen un listener fuera de loopback (cualquier interfaz o una direccion de red).
    /// </summary>
    /// <param name="listeners">Listeners TCP activos.</param>
    /// <param name="puertos">Puertos a vigilar (KISS, AGW).</param>
    /// <returns>Puertos expuestos, sin repetir y ordenados.</returns>
    public static IReadOnlyList<int> PuertosExpuestos(IEnumerable<IPEndPoint> listeners, IEnumerable<int> puertos)
    {
        ArgumentNullException.ThrowIfNull(listeners);
        ArgumentNullException.ThrowIfNull(puertos);
        HashSet<int> vigilados = new(puertos.Where(p => p > 0));
        return listeners
            .Where(l => vigilados.Contains(l.Port) && !IPAddress.IsLoopback(l.Address))
            .Select(l => l.Port)
            .Distinct()
            .OrderBy(p => p)
            .ToArray();
    }

    /// <summary>
    /// Comprueba que los puertos KISS/AGW de Direwolf solo escuchan en loopback. Avisa (log, salida reciente, evento y
    /// <see cref="AvisoExposicion"/>) y, si la configuracion lo pide, detiene Direwolf.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si hay puertos expuestos.</returns>
    public async Task<bool> VerificarExposicionAsync(CancellationToken ct = default)
    {
        ConfiguracionDirewolf? configuracion = _configuracion;
        if (configuracion is null)
        {
            return false;
        }

        List<int> puertos = new() { configuracion.PuertoKiss };
        if (configuracion.UsarAgw)
        {
            puertos.Add(configuracion.PuertoAgw);
        }

        IReadOnlyList<int> expuestos;
        try
        {
            expuestos = PuertosExpuestos(_obtenerListeners(), puertos);
        }
        catch (Exception excepcion) when (excepcion is NetworkInformationException or PlatformNotSupportedException)
        {
            _logger?.LogDebug("No se pudo comprobar la exposicion de puertos de Direwolf: {Tipo}", excepcion.GetType().Name);
            return false;
        }

        if (expuestos.Count == 0)
        {
            AvisoExposicion = null;
            return false;
        }

        string aviso = "Direwolf escucha fuera de loopback en los puertos " + string.Join(", ", expuestos)
            + ": cualquier equipo de la red podria hacerlo transmitir sin pasar por el controlador de transmision.";
        AvisoExposicion = aviso;
        AnotarLinea("[AVISO] " + aviso);
        _logger?.LogWarning("Direwolf expone puertos fuera de loopback: {Puertos}", string.Join(", ", expuestos));
        PuertosExpuestosDetectados?.Invoke(aviso);

        if (configuracion.AbortarSiPuertosExpuestos)
        {
            AnotarLinea("[Se detiene Direwolf por exponer puertos fuera de loopback]");
            await DetenerAsync(ct).ConfigureAwait(false);
        }

        return true;
    }

    private async Task VerificarExposicionTrasArranqueAsync(IProcesoTnc proceso)
    {
        try
        {
            // Direwolf tarda un instante en abrir sus puertos.
            await _esperar(TimeSpan.FromSeconds(3), CancellationToken.None).ConfigureAwait(false);
            if (_detencionPedida || _liberado || !ReferenceEquals(proceso, _proceso))
            {
                return;
            }

            await VerificarExposicionAsync().ConfigureAwait(false);
        }
        catch (Exception excepcion) when (excepcion is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            // Se detuvo mientras se comprobaba.
        }
    }

    /// <summary>Ruta del archivo de PID usado para limpiar huerfanos.</summary>
    public string RutaArchivoPid => Path.Combine(_carpetaDatos, "direwolf.pid");

    /// <summary>Ruta de la configuracion generada.</summary>
    public string RutaConfiguracion => Path.Combine(_carpetaDatos, "direwolf.generado.conf");

    /// <summary>
    /// Comprueba que la ruta es un ejecutable valido de Direwolf: existe, es un fichero y (en Windows) tiene extension .exe.
    /// </summary>
    /// <param name="ruta">Ruta indicada por el usuario.</param>
    /// <returns>Codigo estable (<c>ok</c>, <c>ruta_vacia</c>, <c>ruta_inexistente</c>, <c>ruta_no_ejecutable</c>).</returns>
    public static string ValidarRuta(string? ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            return "ruta_vacia";
        }

        if (ruta.Any(char.IsControl) || ruta.IndexOfAny(new[] { '"', '<', '>', '|', '*', '?' }) >= 0)
        {
            return "ruta_no_ejecutable";
        }

        if (!Path.IsPathFullyQualified(ruta) || !File.Exists(ruta))
        {
            return "ruta_inexistente";
        }

        if (OperatingSystem.IsWindows() && !ruta.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return "ruta_no_ejecutable";
        }

        string nombre = Path.GetFileNameWithoutExtension(ruta);
        if (!nombre.Contains("direwolf", StringComparison.OrdinalIgnoreCase))
        {
            return "ruta_no_ejecutable";
        }

        return "ok";
    }

    /// <inheritdoc />
    public async Task<ResultadoProcesoTnc> IniciarAsync(ConfiguracionDirewolf configuracion, string indicativo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string codigo = ValidarRuta(configuracion.Ruta);
            if (codigo != "ok")
            {
                CambiarEstado(EstadoProcesoTnc.RutaInvalida);
                return new ResultadoProcesoTnc(EstadoProcesoTnc.RutaInvalida, codigo);
            }

            if (_proceso is { HaTerminado: false })
            {
                return new ResultadoProcesoTnc(EstadoProcesoTnc.EnMarcha, "ya_en_marcha", _proceso.Id.ToString(CultureInfo.InvariantCulture));
            }

            _configuracion = configuracion;
            _indicativo = indicativo;
            _reiniciosSeguidos = 0;
            _detencionPedida = false;
            return LanzarProceso();
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task DetenerAsync(CancellationToken ct = default)
    {
        if (_liberado)
        {
            return;
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _detencionPedida = true;
            IProcesoTnc? proceso = _proceso;
            _proceso = null;
            if (proceso is not null)
            {
                proceso.Terminar();
                proceso.Dispose();
            }

            BorrarArchivoPid();
            CambiarEstado(EstadoProcesoTnc.Detenido);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_liberado)
        {
            return;
        }

        await DetenerAsync().ConfigureAwait(false);
        _liberado = true;
        _candado.Dispose();
    }

    /// <summary>
    /// Termina un proceso de Direwolf que dejo una ejecucion anterior de la aplicacion (si su PID sigue vivo y su nombre es de Direwolf).
    /// </summary>
    /// <returns>True si se limpio un huerfano.</returns>
    public bool LimpiarHuerfano()
    {
        try
        {
            if (!File.Exists(RutaArchivoPid)
                || !int.TryParse(File.ReadAllText(RutaArchivoPid).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int pid))
            {
                return false;
            }

            using Process proceso = Process.GetProcessById(pid);
            if (proceso.ProcessName.Contains("direwolf", StringComparison.OrdinalIgnoreCase))
            {
                proceso.Kill(entireProcessTree: true);
                BorrarArchivoPid();
                return true;
            }

            BorrarArchivoPid();
            return false;
        }
        catch (Exception excepcion) when (excepcion is ArgumentException or InvalidOperationException or IOException or Win32Exception or UnauthorizedAccessException)
        {
            BorrarArchivoPid();
            return false;
        }
    }

    private ResultadoProcesoTnc LanzarProceso()
    {
        ConfiguracionDirewolf configuracion = _configuracion!;
        LimpiarHuerfano();
        try
        {
            Directory.CreateDirectory(_carpetaDatos);
            File.WriteAllText(RutaConfiguracion, GeneradorConfiguracionDirewolf.Generar(configuracion, _indicativo), new UTF8Encoding(false));
            CambiarEstado(EstadoProcesoTnc.Iniciando);

            // Banderas -c (fichero de configuracion) y -t 0 (sin colores): NO verificadas contra la version instalada (PENDIENTES.md).
            IProcesoTnc proceso = _fabrica.Iniciar(configuracion.Ruta, new[] { "-c", RutaConfiguracion, "-t", "0" });
            _proceso = proceso;
            _inicioUtc = _reloj.GetUtcNow().UtcDateTime;
            File.WriteAllText(RutaArchivoPid, proceso.Id.ToString(CultureInfo.InvariantCulture));
            proceso.LineaSalida += AnotarLinea;
            proceso.Terminado += codigo => _ = AlTerminarAsync(proceso, codigo);
            CambiarEstado(EstadoProcesoTnc.EnMarcha);
            _ = VerificarExposicionTrasArranqueAsync(proceso);
            return new ResultadoProcesoTnc(EstadoProcesoTnc.EnMarcha, "ok",proceso.Id.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception excepcion) when (excepcion is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            _logger?.LogWarning("No se pudo iniciar Direwolf: {Tipo}", excepcion.GetType().Name);
            CambiarEstado(EstadoProcesoTnc.Detenido);
            return new ResultadoProcesoTnc(EstadoProcesoTnc.Detenido, "error", excepcion.Message);
        }
    }

    private async Task AlTerminarAsync(IProcesoTnc proceso, int codigoSalida)
    {
        if (_detencionPedida || !ReferenceEquals(proceso, _proceso))
        {
            return;
        }

        AnotarLinea($"[Direwolf termino con codigo {codigoSalida}]");
        TimeSpan duracion = _reloj.GetUtcNow().UtcDateTime - _inicioUtc;
        await _candado.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_detencionPedida || !ReferenceEquals(proceso, _proceso))
            {
                return;
            }

            _reiniciosSeguidos = duracion >= _tiempoEstable ? 1 : _reiniciosSeguidos + 1;
            int maximo = _configuracion?.MaximoReinicios ?? 3;
            if (_reiniciosSeguidos > maximo)
            {
                _proceso = null;
                proceso.Dispose();
                BorrarArchivoPid();
                CambiarEstado(EstadoProcesoTnc.DetenidoPorBucle);
                AnotarLinea($"[Se detuvieron los reinicios tras {maximo} caidas seguidas]");
                return;
            }

            try
            {
                await _esperar(TimeSpan.FromSeconds(Math.Min(2 * _reiniciosSeguidos, 30)), CancellationToken.None).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (_detencionPedida)
            {
                return;
            }

            _proceso = null;
            proceso.Dispose();
            LanzarProceso();
        }
        finally
        {
            _candado.Release();
        }
    }

    private void AnotarLinea(string linea)
    {
        string limpia = new(linea.Where(ch => !char.IsControl(ch) || ch == '\t').ToArray());
        if (limpia.Length > 500)
        {
            limpia = limpia[..500];
        }

        lock (_cerrojoSalida)
        {
            _salida.Enqueue(limpia);
            while (_salida.Count > LineasConservadas)
            {
                _salida.Dequeue();
            }
        }
    }

    private void CambiarEstado(EstadoProcesoTnc nuevo)
    {
        lock (_cerrojoSalida)
        {
            if (_estado == nuevo)
            {
                return;
            }

            _estado = nuevo;
        }

        EstadoCambiado?.Invoke(nuevo);
    }

    private void BorrarArchivoPid()
    {
        try
        {
            if (File.Exists(RutaArchivoPid))
            {
                File.Delete(RutaArchivoPid);
            }
        }
        catch (IOException)
        {
            // Sin importancia: se vuelve a comprobar al arrancar.
        }
    }
}
