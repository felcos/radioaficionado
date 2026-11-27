using System.Net;
using System.Net.Sockets;
using RadioAficionado.Dominio.Configuracion;

namespace RadioAficionado.Servicio.Interoperabilidad;

/// <summary>
/// La aplicacion como "GridTracker" de WSJT-X, JTDX y MSHV: escucha sus mensajes de decodificacion, estado y contacto
/// registrado y los lleva al roster, al mapa y, los contactos, al logbook sin duplicados. Esta DESACTIVADO por defecto, escucha
/// solo en el propio equipo salvo decision explicita del usuario y limita el tamano y la frecuencia de los datagramas. Si el
/// puerto esta ocupado explica el conflicto y propone alternativas; nunca se detiene por un datagrama.
/// </summary>
public sealed class ReceptorUdpWsjtx : BackgroundService
{
    private static readonly TimeSpan _reintentoPuertoOcupado = TimeSpan.FromSeconds(30);

    private readonly ProveedorAjustesInterop _ajustes;
    private readonly ProcesadorMensajesUdp _procesador;
    private readonly MonitorUdp _monitor;
    private readonly ILogger<ReceptorUdpWsjtx> _logger;
    private readonly LimitadorFrecuencia _limitador = new();
    private readonly object _candado = new();
    private CancellationTokenSource? _espera;
    private UdpClient? _udpActual;

    /// <summary>Crea el receptor.</summary>
    public ReceptorUdpWsjtx(
        ProveedorAjustesInterop ajustes,
        ProcesadorMensajesUdp procesador,
        MonitorUdp monitor,
        ILogger<ReceptorUdpWsjtx> logger)
    {
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _procesador = procesador ?? throw new ArgumentNullException(nameof(procesador));
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Puerto en el que escucha ahora (0 si no escucha).</summary>
    public int PuertoEscuchando { get; private set; }

    /// <summary>
    /// Envia un datagrama desde el socket del receptor (el cliente WSJT-X escucha las respuestas en el puerto desde el que emite).
    /// </summary>
    /// <param name="destino">Direccion del cliente.</param>
    /// <param name="datos">Datagrama.</param>
    /// <param name="tipo">Tipo para el monitor.</param>
    /// <param name="resumen">Resumen para el monitor.</param>
    /// <returns>False si el receptor no esta escuchando.</returns>
    public async Task<bool> EnviarAsync(IPEndPoint destino, byte[] datos, string tipo, string resumen)
    {
        UdpClient? udp;
        lock (_candado)
        {
            udp = _udpActual;
        }

        if (udp is null)
        {
            return false;
        }

        try
        {
            await udp.SendAsync(datos, datos.Length, destino).ConfigureAwait(false);
            _monitor.Registrar("out", tipo, destino.ToString(), datos.Length, resumen, datos);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            _monitor.Registrar("info", "error", destino.ToString(), 0, $"fallo al enviar {tipo}: {ex.GetType().Name}");
            return false;
        }
    }

    /// <summary>Reproduce un datagrama grabado por el mismo camino que el trafico real (incluso con el receptor desactivado).</summary>
    /// <param name="datos">Datagrama.</param>
    /// <param name="origen">Origen registrado.</param>
    /// <param name="ct">Cancelacion.</param>
    public Task ProcesarGrabadoAsync(byte[] datos, IPEndPoint origen, CancellationToken ct)
    {
        return _procesador.ProcesarAsync(datos, origen, FuenteDatagrama.Reproduccion, ct);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _ajustes.RecargarAsync(stoppingToken).ConfigureAwait(false);
        _ajustes.Cambiado += AlCambiar;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    ConfiguracionUdpWsjtx config = _ajustes.Interop.Udp;
                    if (!config.ReceptorActivo)
                    {
                        PuertoEscuchando = 0;
                        _monitor.FijarDiagnostico("receptor", "desactivado", "El receptor UDP esta desactivado: no se escucha ni se procesa ningun mensaje de entrada.", "Activalo en Interoperabilidad > UDP para traer decodificaciones y contactos de WSJT-X, JTDX o MSHV.");
                        await EsperarAsync(Timeout.InfiniteTimeSpan, stoppingToken).ConfigureAwait(false);
                        continue;
                    }

                    await EscucharAsync(config, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    // Cambio de configuracion.
                }
                catch (SocketException ex) when (ex.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
                {
                    PuertoEscuchando = 0;
                    int puerto = _ajustes.Interop.Udp.PuertoReceptor;
                    _monitor.FijarDiagnostico(
                        "receptor",
                        "error",
                        $"El puerto UDP {puerto} esta ocupado por otra aplicacion (por ejemplo GridTracker o JTAlert).",
                        $"Elige otro puerto de entrada (por ejemplo {puerto + 1}) y anadelo como segundo destino UDP en WSJT-X, o activa el multicast para compartir el puerto. Se reintenta cada 30 s.");
                    _logger.LogWarning("Receptor UDP: el puerto {Puerto} esta ocupado.", puerto);
                    await EsperarAsync(_reintentoPuertoOcupado, stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    PuertoEscuchando = 0;
                    _logger.LogWarning(ex, "Error en el receptor UDP; se reintenta.");
                    _monitor.FijarDiagnostico("receptor", "error", "Fallo de red en el receptor: " + ex.GetType().Name, "Se reintenta automaticamente.");
                    await EsperarAsync(_reintentoPuertoOcupado, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _ajustes.Cambiado -= AlCambiar;
        }
    }

    /// <summary>Direccion en la que se escucha: toda la red solo si <c>EscucharEnRed</c>; si no, solo loopback (tambien en modo multicast, M12).</summary>
    /// <param name="config">Configuracion UDP.</param>
    /// <returns>Direccion de enlace.</returns>
    public static IPAddress DireccionDeEscucha(ConfiguracionUdpWsjtx config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config.EscucharEnRed ? IPAddress.Any : IPAddress.Loopback;
    }

    private async Task EscucharAsync(ConfiguracionUdpWsjtx config, CancellationToken ct)
    {
        IPAddress direccion = DireccionDeEscucha(config);
        using UdpClient udp = new(AddressFamily.InterNetwork);

        if (config.ReceptorMulticast)
        {
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            // M12: sin EscucharEnRed solo se escucha en loopback (y no se une al grupo multicast, que es trafico de red).
            udp.Client.Bind(new IPEndPoint(direccion, config.PuertoReceptor));
            if (config.EscucharEnRed && IPAddress.TryParse(config.GrupoMulticast, out IPAddress? grupo))
            {
                udp.JoinMulticastGroup(grupo);
            }
        }
        else
        {
            udp.ExclusiveAddressUse = true;
            udp.Client.Bind(new IPEndPoint(direccion, config.PuertoReceptor));
        }

        PuertoEscuchando = config.PuertoReceptor;
        lock (_candado)
        {
            _udpActual = udp;
        }

        string huella = ProveedorAjustesInterop.Huella(config);
        using CancellationTokenSource sesion = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void AlCambiarSesion(object? emisor, EventArgs argumentos)
        {
            if (ProveedorAjustesInterop.Huella(_ajustes.Interop.Udp) != huella)
            {
                sesion.Cancel();
            }
        }

        _ajustes.Cambiado += AlCambiarSesion;
        try
        {
            if (config.EscucharEnRed)
            {
                _monitor.FijarDiagnostico("receptor", "aviso", $"Escuchando en TODA la red local, puerto {config.PuertoReceptor}. Las ordenes de transmitir quedan desactivadas para esos origenes salvo permiso expreso.", "Si no lo necesitas, vuelve a limitar la escucha al propio equipo.");
            }
            else
            {
                _monitor.FijarDiagnostico("receptor", "correcto", $"Escuchando en 127.0.0.1:{config.PuertoReceptor} (solo el propio equipo).", string.Empty);
            }

            _logger.LogInformation("Receptor UDP de WSJT-X escuchando en el puerto {Puerto}.", config.PuertoReceptor);

            while (!sesion.IsCancellationRequested)
            {
                try
                {
                    UdpReceiveResult resultado = await udp.ReceiveAsync(sesion.Token).ConfigureAwait(false);
                    ConfiguracionUdpWsjtx actual = _ajustes.Interop.Udp;
                    if (_procesador.Admitir(resultado.Buffer, actual.MaxBytesDatagrama, actual.MaxDatagramasPorSegundo, _limitador, resultado.RemoteEndPoint))
                    {
                        await _procesador.ProcesarAsync(resultado.Buffer, resultado.RemoteEndPoint, FuenteDatagrama.Receptor, sesion.Token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (SocketException ex) when (ex.SocketErrorCode is SocketError.ConnectionReset or SocketError.MessageSize)
                {
                    _monitor.Registrar("info", "error", string.Empty, 0, "error de socket ignorado: " + ex.SocketErrorCode);
                }
            }
        }
        finally
        {
            _ajustes.Cambiado -= AlCambiarSesion;
            PuertoEscuchando = 0;
            lock (_candado)
            {
                _udpActual = null;
            }
        }

        ct.ThrowIfCancellationRequested();
    }

    private void AlCambiar(object? emisor, EventArgs argumentos)
    {
        CancellationTokenSource? espera;
        lock (_candado)
        {
            espera = _espera;
        }

        try
        {
            espera?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // La espera ya termino.
        }
    }

    private async Task EsperarAsync(TimeSpan duracion, CancellationToken ct)
    {
        using CancellationTokenSource enlazado = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (_candado)
        {
            _espera = enlazado;
        }

        try
        {
            await Task.Delay(duracion, enlazado.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Cambio de configuracion: se reevalua.
        }
        finally
        {
            lock (_candado)
            {
                _espera = null;
            }
        }
    }
}
