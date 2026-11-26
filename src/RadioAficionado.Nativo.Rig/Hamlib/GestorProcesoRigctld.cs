using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Gestiona el proceso <c>rigctld</c>: lo arranca solo en loopback y en un puerto libre, espera a que acepte conexiones,
/// lo vigila, lo reinicia con espera creciente, corta el bucle de reinicios con un disyuntor (5 fallos en 60 s) y lo detiene limpiamente.
/// </summary>
/// <remarks>
/// <para>Seguridad: el ejecutable es el que localiza <see cref="ILocalizadorHamlib"/> (nunca un dato del cliente), los argumentos van uno a uno
/// y siempre con <c>-T 127.0.0.1</c> (ver <see cref="ConstructorArgumentosRigctld"/>).</para>
/// <para>Procesos huerfanos: se guarda el identificador del proceso en un archivo y, al arrancar, se elimina el proceso anterior si seguia vivo y es un <c>rigctld</c>.
/// En Windows el hijo ademas muere con el padre gracias a un objeto de trabajo.</para>
/// </remarks>
public sealed class GestorProcesoRigctld : IGestorMotorRig
{
    private readonly ILocalizadorHamlib _localizador;
    private readonly IFabricaProcesoMotor _fabrica;
    private readonly DisyuntorMotor _disyuntor;
    private readonly TimeProvider _reloj;
    private readonly ILogger<GestorProcesoRigctld>? _logger;
    private readonly string? _rutaArchivoPid;
    private readonly TimeSpan _tiempoArranque;
    private readonly TimeSpan _esperaVerificacion;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly SemaphoreSlim _semaforo = new(1, 1);

    private IProcesoMotor? _proceso;
    private PerfilRadio? _perfil;
    private CancellationTokenSource? _ctsSupervision;
    private Task? _tareaSupervision;
    private bool _limpiezaHechaUnaVez;
    private bool _disposed;
    private EstadoMotorRig _estado = EstadoMotorRig.Detenido;

    /// <inheritdoc />
    public EstadoMotorRig Estado => _estado;

    /// <inheritdoc />
    public int? PuertoTcp { get; private set; }

    /// <inheritdoc />
    public string? UltimoError { get; private set; }

    /// <summary>Identificador del proceso del motor en marcha (null si no hay). Solo informativo y para pruebas.</summary>
    public int? IdProceso => _proceso is { HaSalido: false, Id: > 0 } proceso ? proceso.Id : null;

    /// <inheritdoc />
    public event EventHandler<EstadoMotorRig>? EstadoCambiado;

    /// <inheritdoc />
    public event EventHandler<int>? MotorReiniciado;

    /// <summary>
    /// Crea el gestor.
    /// </summary>
    /// <param name="localizador">Localizador de Hamlib.</param>
    /// <param name="fabrica">Fabrica de procesos (en pruebas, un doble).</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="disyuntor">Disyuntor (por defecto 5 fallos en 60 s).</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    /// <param name="rutaArchivoPid">Archivo donde se guarda el PID del motor para limpiar huerfanos (null para no usarlo).</param>
    /// <param name="tiempoArranque">Tiempo maximo hasta que el motor acepta conexiones (por defecto 5 s).</param>
    /// <param name="esperar">Funcion de espera entre reintentos (en pruebas, instantanea).</param>
    /// <param name="esperaVerificacion">Espera tras aceptar la primera conexion para leer si el motor fallo al abrir el radio (por defecto 300 ms).</param>
    public GestorProcesoRigctld(
        ILocalizadorHamlib localizador,
        IFabricaProcesoMotor fabrica,
        ILogger<GestorProcesoRigctld>? logger = null,
        DisyuntorMotor? disyuntor = null,
        TimeProvider? reloj = null,
        string? rutaArchivoPid = null,
        TimeSpan? tiempoArranque = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null,
        TimeSpan? esperaVerificacion = null)
    {
        _localizador = localizador ?? throw new ArgumentNullException(nameof(localizador));
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _logger = logger;
        _disyuntor = disyuntor ?? new DisyuntorMotor();
        _reloj = reloj ?? TimeProvider.System;
        _rutaArchivoPid = rutaArchivoPid;
        _tiempoArranque = tiempoArranque ?? TimeSpan.FromSeconds(5);
        _esperaVerificacion = esperaVerificacion ?? TimeSpan.FromMilliseconds(300);
        _esperar = esperar ?? ((espera, ct) => Task.Delay(espera, ct));
    }

    /// <inheritdoc />
    public async Task<ResultadoArranqueMotor> IniciarAsync(PerfilRadio perfil, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _semaforo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await DetenerInternoAsync().ConfigureAwait(false);
            LimpiarHuerfanosUnaVez();

            _disyuntor.Reiniciar();
            UltimoError = null;
            _perfil = perfil;

            InstalacionHamlib? instalacion = _localizador.Localizar();
            if (instalacion is null)
            {
                UltimoError = "Hamlib no esta instalado en este equipo.";
                CambiarEstado(EstadoMotorRig.NoDisponible);
                return ResultadoArranqueMotor.Fallido(UltimoError);
            }

            CambiarEstado(EstadoMotorRig.Arrancando);
            ResultadoArranqueMotor resultado = await ArrancarProcesoAsync(instalacion, perfil, ct).ConfigureAwait(false);

            if (!resultado.Exito)
            {
                _disyuntor.RegistrarFallo(_reloj.GetUtcNow());
                UltimoError = resultado.Motivo;
                CambiarEstado(EstadoMotorRig.Detenido);
                return resultado;
            }

            PuertoTcp = resultado.Puerto;
            CambiarEstado(EstadoMotorRig.Funcionando);

            _ctsSupervision = new CancellationTokenSource();
            _tareaSupervision = SupervisarAsync(instalacion, perfil, _ctsSupervision.Token);
            return resultado;
        }
        finally
        {
            _semaforo.Release();
        }
    }

    /// <inheritdoc />
    public async Task DetenerAsync(CancellationToken ct = default)
    {
        await _semaforo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await DetenerInternoAsync().ConfigureAwait(false);
        }
        finally
        {
            _semaforo.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await DetenerAsync().ConfigureAwait(false);
        _disposed = true;
        _semaforo.Dispose();
    }

    private async Task DetenerInternoAsync()
    {
        CancellationTokenSource? cts = _ctsSupervision;
        Task? tarea = _tareaSupervision;
        _ctsSupervision = null;
        _tareaSupervision = null;

        if (cts is not null)
        {
            await cts.CancelAsync().ConfigureAwait(false);
        }

        if (tarea is not null)
        {
            try
            {
                await tarea.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Esperado al detener la supervision.
            }
        }

        cts?.Dispose();
        PararProceso();
        PuertoTcp = null;

        if (_estado != EstadoMotorRig.NoDisponible)
        {
            CambiarEstado(EstadoMotorRig.Detenido);
        }
    }

    private void PararProceso()
    {
        IProcesoMotor? proceso = _proceso;
        _proceso = null;

        if (proceso is not null)
        {
            proceso.Matar();
            try
            {
                using CancellationTokenSource limite = new(TimeSpan.FromSeconds(3));
                proceso.EsperarSalidaAsync(limite.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                _logger?.LogWarning("El motor no termino en 3 s tras pedirle que se detuviera.");
            }

            proceso.Dispose();
        }

        BorrarArchivoPid();
    }

    private async Task<ResultadoArranqueMotor> ArrancarProcesoAsync(InstalacionHamlib instalacion, PerfilRadio perfil, CancellationToken ct)
    {
        int puerto = ObtenerPuertoLibre();
        IReadOnlyList<string> argumentos;

        try
        {
            argumentos = ConstructorArgumentosRigctld.Construir(perfil, puerto);
        }
        catch (ArgumentException ex)
        {
            return ResultadoArranqueMotor.Fallido($"Configuracion no valida para el motor: {ex.Message}");
        }

        IProcesoMotor proceso;
        try
        {
            proceso = _fabrica.Iniciar(instalacion.RutaRigctld, argumentos);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            _logger?.LogError(ex, "No se pudo lanzar el motor de control.");
            return ResultadoArranqueMotor.Fallido($"No se pudo lanzar el motor: {ex.Message}");
        }

        _proceso = proceso;
        GuardarArchivoPid(proceso.Id);

        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(_tiempoArranque);

        try
        {
            while (!limite.IsCancellationRequested)
            {
                if (proceso.HaSalido)
                {
                    string detalle = ResumirSalida(proceso);
                    PararProceso();
                    return ResultadoArranqueMotor.Fallido(InterpretarFallo(detalle));
                }

                if (await PuedeConectarAsync(puerto, limite.Token).ConfigureAwait(false))
                {
                    // rigctld sigue escuchando aunque no consiga abrir el radio (puerto inexistente u ocupado): solo lo dice por su salida.
                    if (_esperaVerificacion > TimeSpan.Zero)
                    {
                        await Task.Delay(_esperaVerificacion, limite.Token).ConfigureAwait(false);
                    }

                    if (proceso.HaSalido || DetectarFalloDeApertura(proceso.UltimasLineas) is not null)
                    {
                        string detalleFallo = ResumirSalida(proceso);
                        PararProceso();
                        return ResultadoArranqueMotor.Fallido(InterpretarFallo(detalleFallo));
                    }

                    return ResultadoArranqueMotor.Correcto(puerto);
                }

                await Task.Delay(100, limite.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Se agoto el tiempo de arranque.
        }

        string salida = ResumirSalida(proceso);
        PararProceso();

        if (ct.IsCancellationRequested)
        {
            ct.ThrowIfCancellationRequested();
        }

        return ResultadoArranqueMotor.Fallido(
            $"El motor no acepto conexiones en {_tiempoArranque.TotalSeconds:F0} s. {salida}".Trim());
    }

    private async Task SupervisarAsync(InstalacionHamlib instalacion, PerfilRadio perfil, CancellationToken ct)
    {
        int fallosSeguidos = 0;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                IProcesoMotor? proceso = _proceso;
                if (proceso is null)
                {
                    return;
                }

                await proceso.EsperarSalidaAsync(ct).ConfigureAwait(false);

                string detalle = ResumirSalida(proceso);
                _logger?.LogWarning("El motor de control se detuvo de forma inesperada. {Detalle}", detalle);
                PararProceso();
                PuertoTcp = null;

                bool restablecido = false;
                while (!restablecido && !ct.IsCancellationRequested)
                {
                    fallosSeguidos++;
                    bool abierto = _disyuntor.RegistrarFallo(_reloj.GetUtcNow());
                    UltimoError = InterpretarFallo(detalle);

                    if (abierto)
                    {
                        UltimoError = $"El motor fallo {_disyuntor.MaximoFallos} veces seguidas en {_disyuntor.Ventana.TotalSeconds:F0} s: motor no disponible. {UltimoError}".Trim();
                        _logger?.LogError("Disyuntor abierto: {Error}", UltimoError);
                        CambiarEstado(EstadoMotorRig.NoDisponible);
                        return;
                    }

                    CambiarEstado(EstadoMotorRig.Reiniciando);
                    await _esperar(DisyuntorMotor.EsperaCreciente(fallosSeguidos), ct).ConfigureAwait(false);

                    ResultadoArranqueMotor resultado = await ArrancarProcesoAsync(instalacion, perfil, ct).ConfigureAwait(false);
                    if (resultado.Exito)
                    {
                        restablecido = true;
                        PuertoTcp = resultado.Puerto;
                        CambiarEstado(EstadoMotorRig.Funcionando);
                        MotorReiniciado?.Invoke(this, resultado.Puerto);
                    }
                    else
                    {
                        detalle = resultado.Motivo;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Supervision detenida a proposito.
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error inesperado en la supervision del motor.");
            UltimoError = ex.Message;
            CambiarEstado(EstadoMotorRig.NoDisponible);
        }
    }

    private void CambiarEstado(EstadoMotorRig nuevo)
    {
        if (_estado == nuevo)
        {
            return;
        }

        _estado = nuevo;
        EstadoCambiado?.Invoke(this, nuevo);
    }

    private static readonly System.Text.RegularExpressions.Regex _regexAperturaFallida = new(
        @"rig_open returning\d*\(-\d+\)", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly string[] _frasesDeFallo =
    {
        "does not exist", "no such file", "access is denied", "resource busy", "device or resource busy",
        "permission denied", "unable to open", "io error"
    };

    /// <summary>
    /// Mira la salida del motor y devuelve la linea que indica que no pudo abrir el radio (verificado con Hamlib 4.6.1:
    /// <c>serial_open: serial port COM997 does not exist</c> y <c>rig_open returning2(-6) IO error</c>), o null si no hay fallo.
    /// </summary>
    /// <param name="lineas">Ultimas lineas que escribio el motor.</param>
    /// <returns>La linea que revela el fallo, o null.</returns>
    public static string? DetectarFalloDeApertura(IReadOnlyList<string> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);

        foreach (string linea in lineas)
        {
            if (_regexAperturaFallida.IsMatch(linea))
            {
                return linea;
            }

            string minusculas = linea.ToLowerInvariant();
            if (_frasesDeFallo.Any(frase => minusculas.Contains(frase, StringComparison.Ordinal)))
            {
                return linea;
            }
        }

        return null;
    }

    private static string ResumirSalida(IProcesoMotor proceso)
    {
        IReadOnlyList<string> lineas = proceso.UltimasLineas;
        return lineas.Count == 0 ? string.Empty : string.Join(" | ", lineas.TakeLast(3));
    }

    private static string InterpretarFallo(string detalle)
    {
        if (string.IsNullOrWhiteSpace(detalle))
        {
            return "El motor termino sin dar motivo.";
        }

        string minusculas = detalle.ToLowerInvariant();
        if (minusculas.Contains("busy", StringComparison.Ordinal)
            || minusculas.Contains("access is denied", StringComparison.Ordinal)
            || minusculas.Contains("permission denied", StringComparison.Ordinal)
            || minusculas.Contains("resource busy", StringComparison.Ordinal))
        {
            return $"El puerto esta ocupado por otro programa o no se puede abrir. {detalle}";
        }

        return detalle;
    }

    private static int ObtenerPuertoLibre()
    {
        TcpListener escucha = new(IPAddress.Loopback, 0);
        escucha.Start();
        try
        {
            return ((IPEndPoint)escucha.LocalEndpoint).Port;
        }
        finally
        {
            escucha.Stop();
        }
    }

    private static async Task<bool> PuedeConectarAsync(int puerto, CancellationToken ct)
    {
        using TcpClient cliente = new();
        try
        {
            using CancellationTokenSource corto = CancellationTokenSource.CreateLinkedTokenSource(ct);
            corto.CancelAfter(TimeSpan.FromMilliseconds(300));
            await cliente.ConnectAsync(IPAddress.Loopback, puerto, corto.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            return false;
        }
    }

    private void GuardarArchivoPid(int pid)
    {
        if (string.IsNullOrWhiteSpace(_rutaArchivoPid) || pid <= 0)
        {
            return;
        }

        try
        {
            string? carpeta = Path.GetDirectoryName(_rutaArchivoPid);
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            File.WriteAllText(_rutaArchivoPid, pid.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo guardar el PID del motor.");
        }
    }

    private void BorrarArchivoPid()
    {
        if (string.IsNullOrWhiteSpace(_rutaArchivoPid))
        {
            return;
        }

        try
        {
            if (File.Exists(_rutaArchivoPid))
            {
                File.Delete(_rutaArchivoPid);
            }
        }
        catch (Exception)
        {
            // No es critico: la proxima limpieza lo ignorara si el PID ya no existe.
        }
    }

    /// <summary>
    /// Elimina un rigctld que quedo vivo de una ejecucion anterior (huerfano). Solo mata procesos cuyo nombre empieza por rigctld.
    /// </summary>
    private void LimpiarHuerfanosUnaVez()
    {
        if (_limpiezaHechaUnaVez || string.IsNullOrWhiteSpace(_rutaArchivoPid))
        {
            return;
        }

        _limpiezaHechaUnaVez = true;

        try
        {
            if (!File.Exists(_rutaArchivoPid))
            {
                return;
            }

            string texto = File.ReadAllText(_rutaArchivoPid).Trim();
            if (int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) && pid > 0)
            {
                try
                {
                    using Process antiguo = Process.GetProcessById(pid);
                    if (antiguo.ProcessName.StartsWith("rigctld", StringComparison.OrdinalIgnoreCase))
                    {
                        _logger?.LogWarning("Se elimina un motor huerfano (PID {Pid}) de una ejecucion anterior.", pid);
                        antiguo.Kill(entireProcessTree: true);
                    }
                }
                catch (ArgumentException)
                {
                    // El proceso ya no existe.
                }
            }

            BorrarArchivoPid();
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo limpiar un posible motor huerfano.");
        }
    }
}
