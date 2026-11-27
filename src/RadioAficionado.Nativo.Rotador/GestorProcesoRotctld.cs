using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Nativo.Rotador;

/// <summary>Estado del proceso <c>rotctld</c> gestionado por la aplicacion.</summary>
public enum EstadoMotorRotor
{
    /// <summary>Detenido (no se ha pedido arrancarlo).</summary>
    Detenido = 0,

    /// <summary>Arrancando y esperando que abra el puerto.</summary>
    Iniciando = 1,

    /// <summary>En marcha y aceptando conexiones en loopback.</summary>
    Activo = 2,

    /// <summary>No se encontro <c>rotctld</c> (degradacion elegante: el rotor es opcional).</summary>
    NoDisponible = 3,

    /// <summary>Arranco pero termino o no abrio el puerto.</summary>
    Fallo = 4
}

/// <summary>Resultado de arrancar <c>rotctld</c>.</summary>
/// <param name="Estado">Estado resultante.</param>
/// <param name="Codigo">Codigo de mensaje estable para i18n.</param>
/// <param name="Detalle">Detalle no localizado (ruta, puerto).</param>
public sealed record ResultadoMotorRotor(EstadoMotorRotor Estado, string Codigo, string? Detalle = null)
{
    /// <summary>El motor esta activo.</summary>
    public bool Activo => Estado == EstadoMotorRotor.Activo;
}

/// <summary>Proceso hijo de <c>rotctld</c> (abstraccion para poder probar sin el ejecutable real).</summary>
public interface IProcesoRotctld : IDisposable
{
    /// <summary>Identificador del proceso.</summary>
    int Id { get; }

    /// <summary>Indica si el proceso ya termino.</summary>
    bool HaTerminado { get; }

    /// <summary>Termina el proceso y sus hijos.</summary>
    void Terminar();
}

/// <summary>Fabrica de procesos de <c>rotctld</c>.</summary>
public interface IFabricaProcesoRotctld
{
    /// <summary>Arranca el proceso sin shell, con los argumentos como lista.</summary>
    /// <param name="ejecutable">Ruta del ejecutable.</param>
    /// <param name="argumentos">Argumentos (cada uno como elemento, sin interpretacion de shell).</param>
    /// <returns>Proceso arrancado.</returns>
    IProcesoRotctld Iniciar(string ejecutable, IReadOnlyList<string> argumentos);
}

/// <summary>Fabrica real basada en <see cref="Process"/>.</summary>
public sealed class FabricaProcesoRotctld : IFabricaProcesoRotctld
{
    /// <inheritdoc />
    public IProcesoRotctld Iniciar(string ejecutable, IReadOnlyList<string> argumentos)
    {
        ProcessStartInfo info = new(ejecutable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argumento in argumentos)
        {
            info.ArgumentList.Add(argumento);
        }

        Process proceso = Process.Start(info) ?? throw new InvalidOperationException("No se pudo arrancar rotctld.");
        RadioAficionado.Compartido.Procesos.ObjetoTrabajoProcesos.Compartido.Asignar(proceso);
        proceso.OutputDataReceived += static (_, _) => { };
        proceso.ErrorDataReceived += static (_, _) => { };
        proceso.BeginOutputReadLine();
        proceso.BeginErrorReadLine();
        return new ProcesoReal(proceso);
    }

    private sealed class ProcesoReal : IProcesoRotctld
    {
        private readonly Process _proceso;

        public ProcesoReal(Process proceso)
        {
            _proceso = proceso;
        }

        public int Id => _proceso.Id;

        public bool HaTerminado => _proceso.HasExited;

        public void Terminar()
        {
            try
            {
                if (!_proceso.HasExited)
                {
                    _proceso.Kill(true);
                }
            }
            catch (InvalidOperationException)
            {
                // Ya habia terminado.
            }
        }

        public void Dispose()
        {
            _proceso.Dispose();
        }
    }
}

/// <summary>
/// Construye los argumentos de <c>rotctld</c>. La escucha SIEMPRE se limita a 127.0.0.1 (opcion <c>-T</c>): <c>rotctld</c> no
/// autentica, de modo que cualquiera que llegue al puerto moveria el rotor. El perfil no puede cambiar la direccion de escucha.
/// </summary>
public static class ConstructorArgumentosRotctld
{
    /// <summary>Direccion de escucha, fija.</summary>
    public const string DireccionEscucha = "127.0.0.1";

    /// <summary>
    /// Construye la lista de argumentos para un perfil.
    /// </summary>
    /// <param name="perfil">Perfil del rotor.</param>
    /// <returns>Argumentos, cada uno como elemento independiente.</returns>
    public static IReadOnlyList<string> Construir(PerfilRotor perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        List<string> argumentos = new()
        {
            "-m", perfil.ModeloHamlib.ToString(CultureInfo.InvariantCulture),
            "-T", DireccionEscucha,
            "-t", perfil.PuertoTcp.ToString(CultureInfo.InvariantCulture)
        };

        if (!string.IsNullOrWhiteSpace(perfil.PuertoSerie) && EsPuertoSerieSeguro(perfil.PuertoSerie))
        {
            argumentos.Add("-r");
            argumentos.Add(perfil.PuertoSerie.Trim());
        }

        if (perfil.Baudios > 0)
        {
            argumentos.Add("-s");
            argumentos.Add(perfil.Baudios.ToString(CultureInfo.InvariantCulture));
        }

        return argumentos;
    }

    /// <summary>
    /// Un puerto serie valido es COMn, /dev/tty*, /dev/serial/* o /dev/cu.*: sin espacios ni caracteres de control.
    /// </summary>
    /// <param name="puerto">Texto del puerto.</param>
    /// <returns>True si es seguro pasarlo como argumento.</returns>
    public static bool EsPuertoSerieSeguro(string puerto)
    {
        string p = puerto.Trim();
        if (p.Length == 0 || p.Length > 64 || p.StartsWith('-') || p.Any(char.IsControl) || p.Contains(' '))
        {
            return false;
        }

        return p.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("/dev/tty", StringComparison.Ordinal)
            || p.StartsWith("/dev/serial/", StringComparison.Ordinal)
            || p.StartsWith("/dev/cu.", StringComparison.Ordinal);
    }
}

/// <summary>
/// Gestor del proceso <c>rotctld</c>: lo localiza, lo arranca en loopback con <c>ArgumentList</c> (sin shell), espera a que abra
/// el puerto y lo detiene. Si el ejecutable no existe, el rotor queda como funcion opcional (<see cref="EstadoMotorRotor.NoDisponible"/>)
/// con instrucciones para el usuario. Un archivo de PID permite terminar un proceso huerfano tras una caida.
/// </summary>
public sealed class GestorProcesoRotctld : IAsyncDisposable
{
    private readonly IFabricaProcesoRotctld _fabrica;
    private readonly Func<IEnumerable<string>> _candidatos;
    private readonly string? _archivoPid;
    private readonly ILogger<GestorProcesoRotctld>? _logger;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private IProcesoRotctld? _proceso;

    /// <summary>Crea el gestor.</summary>
    /// <param name="fabrica">Fabrica de procesos (null para la real).</param>
    /// <param name="candidatos">Rutas candidatas del ejecutable en orden de preferencia (null para las habituales).</param>
    /// <param name="archivoPid">Ruta del archivo de PID para limpiar huerfanos (null para no usarlo).</param>
    /// <param name="logger">Registro opcional.</param>
    public GestorProcesoRotctld(
        IFabricaProcesoRotctld? fabrica = null,
        Func<IEnumerable<string>>? candidatos = null,
        string? archivoPid = null,
        ILogger<GestorProcesoRotctld>? logger = null)
    {
        _fabrica = fabrica ?? new FabricaProcesoRotctld();
        _candidatos = candidatos ?? RutasHabituales;
        _archivoPid = archivoPid;
        _logger = logger;
    }

    /// <summary>Estado actual.</summary>
    public EstadoMotorRotor Estado { get; private set; } = EstadoMotorRotor.Detenido;

    /// <summary>Puerto TCP en el que escucha el motor activo.</summary>
    public int? Puerto { get; private set; }

    /// <summary>
    /// Rutas habituales de <c>rotctld</c>: carpeta hamlib de la aplicacion, variable RADIOAFICIONADO_HAMLIB_DIR y PATH.
    /// </summary>
    /// <returns>Rutas candidatas.</returns>
    public static IEnumerable<string> RutasHabituales()
    {
        string nombre = OperatingSystem.IsWindows() ? "rotctld.exe" : "rotctld";
        yield return Path.Combine(AppContext.BaseDirectory, "hamlib", nombre);
        yield return Path.Combine(AppContext.BaseDirectory, "hamlib", "bin", nombre);
        string? entorno = Environment.GetEnvironmentVariable("RADIOAFICIONADO_HAMLIB_DIR");
        if (!string.IsNullOrWhiteSpace(entorno))
        {
            yield return Path.Combine(entorno, nombre);
        }

        string? path = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(path))
        {
            foreach (string directorio in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                yield return Path.Combine(directorio.Trim().Trim('"'), nombre);
            }
        }
    }

    /// <summary>
    /// Arranca <c>rotctld</c> para el perfil.
    /// </summary>
    /// <param name="perfil">Perfil del rotor (modelo, puerto y puerto TCP).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado con el estado y un codigo de mensaje.</returns>
    public async Task<ResultadoMotorRotor> IniciarAsync(PerfilRotor perfil, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_proceso is { HaTerminado: false })
            {
                return new ResultadoMotorRotor(EstadoMotorRotor.Activo, "ya_activo", Puerto?.ToString(CultureInfo.InvariantCulture));
            }

            if (perfil.ModeloHamlib <= 0 || perfil.PuertoTcp < 1 || perfil.PuertoTcp > 65535)
            {
                Estado = EstadoMotorRotor.Fallo;
                return new ResultadoMotorRotor(EstadoMotorRotor.Fallo, "perfil_incompleto");
            }

            string? ejecutable = Localizar(perfil);
            if (ejecutable is null)
            {
                Estado = EstadoMotorRotor.NoDisponible;
                _logger?.LogWarning("No se encontro rotctld: el rotor queda como funcion opcional no disponible.");
                return new ResultadoMotorRotor(EstadoMotorRotor.NoDisponible, "rotctld_no_encontrado");
            }

            LimpiarHuerfano();
            Estado = EstadoMotorRotor.Iniciando;
            IReadOnlyList<string> argumentos = ConstructorArgumentosRotctld.Construir(perfil);
            try
            {
                _proceso = _fabrica.Iniciar(ejecutable, argumentos);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
            {
                Estado = EstadoMotorRotor.Fallo;
                _logger?.LogWarning(ex, "No se pudo arrancar rotctld ({Ruta}).", ejecutable);
                return new ResultadoMotorRotor(EstadoMotorRotor.Fallo, "arranque_fallido", ejecutable);
            }

            EscribirPid(_proceso.Id);
            bool escucha = await EsperarPuertoAsync(perfil.PuertoTcp, TimeSpan.FromSeconds(4), () => _proceso.HaTerminado, ct).ConfigureAwait(false);
            if (!escucha || _proceso.HaTerminado)
            {
                _proceso.Terminar();
                _proceso.Dispose();
                _proceso = null;
                Estado = EstadoMotorRotor.Fallo;
                return new ResultadoMotorRotor(EstadoMotorRotor.Fallo, "sin_respuesta_puerto", perfil.PuertoTcp.ToString(CultureInfo.InvariantCulture));
            }

            Puerto = perfil.PuertoTcp;
            Estado = EstadoMotorRotor.Activo;
            return new ResultadoMotorRotor(EstadoMotorRotor.Activo, "ok", perfil.PuertoTcp.ToString(CultureInfo.InvariantCulture));
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>
    /// Detiene el motor y borra el archivo de PID.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task DetenerAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_proceso is not null)
            {
                _proceso.Terminar();
                _proceso.Dispose();
                _proceso = null;
            }

            BorrarPid();
            Puerto = null;
            if (Estado is EstadoMotorRotor.Activo or EstadoMotorRotor.Iniciando)
            {
                Estado = EstadoMotorRotor.Detenido;
            }
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await DetenerAsync().ConfigureAwait(false);
        _candado.Dispose();
    }

    private string? Localizar(PerfilRotor perfil)
    {
        if (!string.IsNullOrWhiteSpace(perfil.RutaEjecutable) && File.Exists(perfil.RutaEjecutable))
        {
            return perfil.RutaEjecutable;
        }

        foreach (string candidato in _candidatos())
        {
            if (File.Exists(candidato))
            {
                return candidato;
            }
        }

        return null;
    }

    private static async Task<bool> EsperarPuertoAsync(int puerto, TimeSpan maximo, Func<bool> haTerminado, CancellationToken ct)
    {
        DateTime limite = DateTime.UtcNow + maximo;
        while (DateTime.UtcNow < limite && !haTerminado())
        {
            try
            {
                using TcpClient cliente = new();
                await cliente.ConnectAsync(IPAddress.Loopback, puerto, ct).ConfigureAwait(false);
                return true;
            }
            catch (SocketException)
            {
                await Task.Delay(100, ct).ConfigureAwait(false);
            }
        }

        return false;
    }

    private void EscribirPid(int pid)
    {
        if (_archivoPid is null)
        {
            return;
        }

        try
        {
            string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_archivoPid));
            if (!string.IsNullOrEmpty(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            File.WriteAllText(_archivoPid, pid.ToString(CultureInfo.InvariantCulture));
        }
        catch (IOException ex)
        {
            _logger?.LogDebug(ex, "No se pudo escribir el archivo de PID de rotctld.");
        }
    }

    private void BorrarPid()
    {
        if (_archivoPid is not null && File.Exists(_archivoPid))
        {
            try
            {
                File.Delete(_archivoPid);
            }
            catch (IOException ex)
            {
                _logger?.LogDebug(ex, "No se pudo borrar el archivo de PID de rotctld.");
            }
        }
    }

    private void LimpiarHuerfano()
    {
        if (_archivoPid is null || !File.Exists(_archivoPid))
        {
            return;
        }

        try
        {
            if (int.TryParse(File.ReadAllText(_archivoPid).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid))
            {
                using Process huerfano = Process.GetProcessById(pid);
                if (huerfano.ProcessName.StartsWith("rotctld", StringComparison.OrdinalIgnoreCase))
                {
                    huerfano.Kill(true);
                    _logger?.LogWarning("Terminado un rotctld huerfano (PID {Pid}) de una ejecucion anterior.", pid);
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            // El proceso ya no existe o no se puede consultar: se ignora.
        }
        finally
        {
            BorrarPid();
        }
    }
}
