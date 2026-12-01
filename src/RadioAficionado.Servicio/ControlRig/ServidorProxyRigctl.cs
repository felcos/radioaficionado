using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>
/// Ajustes del radio compartido (proxy rigctl local). Se guardan en <c>ajustes-control-rig.json</c> junto a los perfiles.
/// </summary>
/// <param name="Habilitado">True si el proxy esta activo ("compartir radio").</param>
/// <param name="Puerto">Puerto TCP local (4533 por defecto; el de rigctld estandar es 4532).</param>
/// <param name="PermitirPtt">
/// True para que las aplicaciones locales puedan accionar el PTT por el proxy (opt-in, H4 de la auditoria 2026-11-26). Por defecto false:
/// cualquier proceso del equipo puede abrir el puerto loopback, asi que transmitir exige haberlo permitido de forma explicita.
/// </param>
public sealed record AjustesProxyRigctl(bool Habilitado, int Puerto, bool PermitirPtt = false)
{
    /// <summary>Puerto por defecto del proxy.</summary>
    public const int PuertoPorDefecto = 4533;

    /// <summary>Ajustes por defecto: desactivado.</summary>
    public static AjustesProxyRigctl PorDefecto { get; } = new(false, PuertoPorDefecto);

    /// <summary>Lee los ajustes (o los de por defecto si no hay archivo o esta danado).</summary>
    /// <param name="ruta">Archivo.</param>
    /// <returns>Ajustes.</returns>
    public static AjustesProxyRigctl Leer(string ruta)
    {
        try
        {
            if (!File.Exists(ruta))
            {
                return PorDefecto;
            }

            AjustesProxyRigctl? ajustes = JsonSerializer.Deserialize<AjustesProxyRigctl>(File.ReadAllText(ruta));
            return ajustes is null ? PorDefecto : ajustes with { Puerto = PuertoValido(ajustes.Puerto) ? ajustes.Puerto : PuertoPorDefecto };
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return PorDefecto;
        }
    }

    /// <summary>Guarda los ajustes.</summary>
    /// <param name="ruta">Archivo.</param>
    public void Guardar(string ruta)
    {
        string? carpeta = Path.GetDirectoryName(ruta);
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        File.WriteAllText(ruta, JsonSerializer.Serialize(this));
    }

    /// <summary>Un puerto es valido si esta entre 1024 y 65535.</summary>
    /// <param name="puerto">Puerto.</param>
    /// <returns>True si es valido.</returns>
    public static bool PuertoValido(int puerto) => puerto is >= 1024 and <= 65535;
}

/// <summary>
/// Proxy local del protocolo de texto de <c>rigctld</c>: permite que otras aplicaciones del mismo equipo (loggers, scripts, programas de
/// modos digitales) lean y cambien la frecuencia y el modo del radio compartido sin abrir el puerto serie por su cuenta.
/// </summary>
/// <remarks>
/// <para>Seguridad: escucha SOLO en 127.0.0.1 y cierra cualquier conexion que no venga de loopback. Reenvia un conjunto cerrado de
/// ordenes (leer y fijar frecuencia, modo y PTT, leer el VFO); toda orden que cambie la configuracion del radio se rechaza.</para>
/// <para>Todo PTT pasa por <see cref="ICoordinadorPtt"/>, de modo que el limite de 180 s y el titular unico valen tambien aqui;
/// al cerrarse la conexion se libera el PTT de ese cliente.</para>
/// <para>Compatibilidad con el cliente de red de Hamlib (<c>NET rigctl</c>, modelo 2): responde a <c>\chk_vfo</c>, <c>\dump_state</c>
/// (version de protocolo 1, tabla fija y conservadora, ver <see cref="RespuestasHamlibEstaticas"/>), <c>\dump_caps</c>, <c>\get_powerstat</c>,
/// <c>\get_split_vfo</c>, <c>\get_rit</c> y <c>\get_xit</c>. Sin protocolo extendido (<c>+</c>, <c>;</c>).</para>
/// </remarks>
public sealed class ServidorProxyRigctl : IHostedService, IAsyncDisposable
{
    private const int LongitudMaximaLinea = 256;
    private const int MaximoConexiones = 8;
    private static readonly TimeSpan _vigenciaEstado = TimeSpan.FromMilliseconds(150);

    private static readonly HashSet<string> _ordenesDeConfiguracion = new(StringComparer.Ordinal)
    {
        "\\set_conf", "\\set_level", "\\set_func", "\\set_parm", "\\set_powerstat", "\\power_on", "\\power_off", "\\send_cmd",
        "\\set_split_vfo", "\\set_split_freq", "\\set_split_mode", "\\set_vfo", "\\set_rit", "\\set_xit", "\\set_ts", "\\set_ant",
        "\\set_trn", "\\vfo_op", "\\scan", "\\set_channel", "\\set_mem", "\\set_bank", "\\set_ctcss_tone", "\\set_dcs_code",
        "\\reset", "\\send_morse", "\\send_voice_mem", "\\set_clock",
        "C", "L", "U", "P", "w", "W", "S", "V", "R", "J", "Z", "N", "A", "x", "G", "E", "H", "B", "g", "I"
    };

    private readonly Func<IControlRig?> _obtenerControl;
    private readonly ICoordinadorPtt _coordinador;
    private readonly IAuditoriaRemota? _auditoria;
    private readonly ILogger<ServidorProxyRigctl>? _logger;
    private readonly TimeProvider _reloj;
    private readonly string? _rutaAjustes;
    private readonly object _candado = new();
    private readonly List<Task> _conexiones = new();

    private TcpListener? _escucha;
    private CancellationTokenSource? _cts;
    private Task? _bucle;
    private AjustesProxyRigctl _ajustes;
    private EstadoRig? _ultimoEstado;
    private long _marcaEstado;
    private int _contadorClientes;
    private bool _liberado;

    /// <summary>
    /// Crea el proxy.
    /// </summary>
    /// <param name="obtenerControl">Devuelve el control del radio activo (o null si no hay).</param>
    /// <param name="coordinador">Arbitro de PTT.</param>
    /// <param name="ajustes">Ajustes iniciales.</param>
    /// <param name="rutaAjustes">Archivo donde guardar los cambios de ajustes (null para no guardar).</param>
    /// <param name="auditoria">Auditoria (opcional).</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    public ServidorProxyRigctl(
        Func<IControlRig?> obtenerControl,
        ICoordinadorPtt coordinador,
        AjustesProxyRigctl ajustes,
        string? rutaAjustes = null,
        IAuditoriaRemota? auditoria = null,
        ILogger<ServidorProxyRigctl>? logger = null,
        TimeProvider? reloj = null)
    {
        _obtenerControl = obtenerControl ?? throw new ArgumentNullException(nameof(obtenerControl));
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _rutaAjustes = rutaAjustes;
        _auditoria = auditoria;
        _logger = logger;
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>True si el proxy esta escuchando.</summary>
    public bool Activo => _escucha is not null;

    /// <summary>Puerto en el que escucha (0 si esta parado). Con puerto 0 en los ajustes, el que asigno el sistema.</summary>
    public int PuertoEscucha => _escucha?.LocalEndpoint is IPEndPoint punto ? punto.Port : 0;

    /// <summary>Ajustes actuales.</summary>
    public AjustesProxyRigctl Ajustes => _ajustes;

    /// <summary>Ultimo error al arrancar (por ejemplo, puerto ocupado), para mostrarlo al usuario.</summary>
    public string? UltimoError { get; private set; }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_ajustes.Habilitado)
        {
            Iniciar();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => DetenerAsync();

    /// <summary>
    /// Activa o desactiva "compartir radio" y guarda el ajuste.
    /// </summary>
    /// <param name="habilitado">True para activarlo.</param>
    /// <param name="puerto">Puerto local (null conserva el actual).</param>
    /// <returns>True si quedo en el estado pedido; false si no se pudo arrancar (ver <see cref="UltimoError"/>).</returns>
    public async Task<bool> EstablecerAsync(bool habilitado, int? puerto = null)
    {
        await DetenerAsync().ConfigureAwait(false);

        int nuevoPuerto = puerto ?? _ajustes.Puerto;
        if (!AjustesProxyRigctl.PuertoValido(nuevoPuerto) && nuevoPuerto != 0)
        {
            UltimoError = "El puerto debe estar entre 1024 y 65535.";
            return false;
        }

        _ajustes = new AjustesProxyRigctl(habilitado, nuevoPuerto, _ajustes.PermitirPtt);
        bool arrancado = !habilitado || Iniciar();
        if (!arrancado)
        {
            _ajustes = _ajustes with { Habilitado = false };
        }

        if (_rutaAjustes is not null)
        {
            try
            {
                _ajustes.Guardar(_rutaAjustes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger?.LogWarning(ex, "No se pudieron guardar los ajustes del radio compartido.");
            }
        }

        return arrancado;
    }

    /// <summary>Permite o impide que las aplicaciones locales accionen el PTT por el proxy, y guarda el ajuste.</summary>
    /// <param name="permitir">True para permitirlo.</param>
    public void EstablecerPermitirPtt(bool permitir)
    {
        _ajustes = _ajustes with { PermitirPtt = permitir };
        _auditoria?.Registrar("proxy", "PermitirPtt", permitir ? "activado" : "desactivado", 200, string.Empty);
        if (_rutaAjustes is not null)
        {
            try
            {
                _ajustes.Guardar(_rutaAjustes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger?.LogWarning(ex, "No se pudieron guardar los ajustes del radio compartido.");
            }
        }
    }

    /// <summary>Arranca la escucha en loopback.</summary>
    /// <returns>True si arranco.</returns>
    public bool Iniciar()
    {
        if (_escucha is not null)
        {
            return true;
        }

        try
        {
            // Solo loopback: nunca IPAddress.Any.
            TcpListener escucha = new(IPAddress.Loopback, _ajustes.Puerto);
            escucha.Start(8);
            _escucha = escucha;
            UltimoError = null;
            CancellationTokenSource cts = new();
            _cts = cts;
            // Se captura el token ANTES de lanzar la tarea: la lambda leia el campo _cts, que DetenerAsync pone a null, y si el radio
            // compartido se activaba y desactivaba seguido la tarea fallaba con NullReferenceException (causa raiz del fallo intermitente).
            CancellationToken token = cts.Token;
            _bucle = Task.Run(() => AceptarAsync(escucha, token));
            _logger?.LogInformation("Radio compartido activo en 127.0.0.1:{Puerto}.", PuertoEscucha);
            return true;
        }
        catch (SocketException ex)
        {
            UltimoError = ex.SocketErrorCode == SocketError.AddressAlreadyInUse
                ? $"El puerto {_ajustes.Puerto} esta ocupado por otro programa."
                : ex.Message;
            _logger?.LogWarning(ex, "No se pudo activar el radio compartido.");
            _escucha = null;
            return false;
        }
    }

    /// <summary>Detiene la escucha y cierra las conexiones (soltando el PTT de sus clientes).</summary>
    /// <returns>Tarea.</returns>
    public async Task DetenerAsync()
    {
        TcpListener? escucha = _escucha;
        CancellationTokenSource? cts = _cts;
        _escucha = null;
        _cts = null;

        if (escucha is null)
        {
            return;
        }

        cts?.Cancel();
        escucha.Stop();

        Task[] pendientes;
        lock (_candado)
        {
            pendientes = _conexiones.ToArray();
        }

        try
        {
            if (_bucle is not null)
            {
                await _bucle.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }

            await Task.WhenAll(pendientes).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            _logger?.LogDebug("El cierre del radio compartido no espero a todas las conexiones.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or SocketException or IOException or ObjectDisposedException)
        {
            // Una conexion o el bucle de aceptacion terminaron con un fallo de red al cerrar: detener nunca debe fallar por eso.
            _logger?.LogDebug(ex, "El cierre del radio compartido encontro un fallo de red ya irrelevante.");
        }

        cts?.Dispose();
    }

    private async Task AceptarAsync(TcpListener escucha, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient cliente;
            try
            {
                cliente = await escucha.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException or InvalidOperationException)
            {
                // InvalidOperationException: el listener se detuvo ("Not listening") antes de que el bucle llegara a aceptar. Pasaba si se
                // activaba y desactivaba el radio compartido seguidos: el bucle caia con la excepcion sin controlar, DetenerAsync la propagaba
                // y el usuario veia un 500 (era el fallo intermitente de ServidorProxyRigctlTests y ControlRigApiControllerTests).
                return;
            }

            IPEndPoint? origen = cliente.Client.RemoteEndPoint as IPEndPoint;
            if (origen is null || !IPAddress.IsLoopback(origen.Address) || Volatile.Read(ref _contadorClientes) >= MaximoConexiones)
            {
                _auditoria?.Registrar("proxy", "ConexionRechazada", "rechazado", 403, "conexion al radio compartido rechazada");
                cliente.Dispose();
                continue;
            }

            Task tarea = AtenderAsync(cliente, ct);
            lock (_candado)
            {
                _conexiones.RemoveAll(t => t.IsCompleted);
                _conexiones.Add(tarea);
            }
        }
    }

    private async Task AtenderAsync(TcpClient cliente, CancellationToken ct)
    {
        Interlocked.Increment(ref _contadorClientes);
        int numero = Interlocked.Increment(ref _contadorGlobal);
        string clienteId = $"proxy:{numero.ToString(CultureInfo.InvariantCulture)}";

        try
        {
            using (cliente)
            await using (NetworkStream flujo = cliente.GetStream())
            {
                using StreamReader lector = new(flujo, Encoding.ASCII, false, 512, leaveOpen: true);
                int lineasInvalidas = 0;
                while (!ct.IsCancellationRequested)
                {
                    string? linea = await LeerLineaAsync(lector, ct).ConfigureAwait(false);
                    if (linea is null)
                    {
                        break;
                    }

                    // Defensa contra ataques cross-protocol (formulario POST desde una web hostil): una linea con aspecto HTTP cierra la
                    // conexion sin ejecutar nada de lo que venga detras (H4 de la auditoria de seguridad 2026-11-26).
                    if (ParecePeticionHttp(linea))
                    {
                        _auditoria?.Registrar("proxy", "ConexionRechazada", "rechazado", 400, "trafico HTTP en el radio compartido");
                        break;
                    }

                    string? respuesta = await ProcesarLineaAsync(linea, clienteId, ct).ConfigureAwait(false);
                    if (respuesta is null)
                    {
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(linea) || respuesta == "RPRT -4\n")
                    {
                        lineasInvalidas++;
                        if (lineasInvalidas >= MaximoLineasInvalidas)
                        {
                            break;
                        }
                    }

                    byte[] bytes = Encoding.ASCII.GetBytes(respuesta);
                    await flujo.WriteAsync(bytes, ct).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // El cliente se fue o se esta cerrando el servidor.
        }
        finally
        {
            Interlocked.Decrement(ref _contadorClientes);

            // Si esta aplicacion mantenia el PTT, se suelta al cerrarse su conexion.
            try
            {
                await _coordinador.ClienteDesconectadoAsync(clienteId).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo soltar el PTT del cliente {Cliente}.", clienteId);
            }
        }
    }

    private static int _contadorGlobal;

    private const int MaximoLineasInvalidas = 3;

    private static readonly string[] _verbosHttp =
    {
        "GET", "POST", "PUT", "DELETE", "HEAD", "OPTIONS", "PATCH", "CONNECT", "TRACE"
    };

    /// <summary>
    /// Indica si una linea parece parte de una peticion HTTP (verbo HTTP, <c>HTTP/</c>, cabeceras <c>Host:</c>/<c>Origin:</c>).
    /// </summary>
    /// <param name="linea">Linea recibida.</param>
    /// <returns>True si parece HTTP.</returns>
    public static bool ParecePeticionHttp(string linea)
    {
        string recortada = (linea ?? string.Empty).Trim();
        if (recortada.Length == 0)
        {
            return false;
        }

        if (recortada.Contains("HTTP/", StringComparison.OrdinalIgnoreCase)
            || recortada.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)
            || recortada.StartsWith("Origin:", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string primera = recortada.Split(' ', 2)[0];
        return _verbosHttp.Contains(primera, StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<string?> LeerLineaAsync(StreamReader lector, CancellationToken ct)
    {
        StringBuilder acumulado = new();
        char[] caracter = new char[1];
        while (true)
        {
            int leidos = await lector.ReadAsync(caracter.AsMemory(), ct).ConfigureAwait(false);
            if (leidos == 0)
            {
                return acumulado.Length == 0 ? null : acumulado.ToString();
            }

            if (caracter[0] == '\n')
            {
                return acumulado.ToString().TrimEnd('\r');
            }

            acumulado.Append(caracter[0]);
            if (acumulado.Length > LongitudMaximaLinea)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Procesa una orden del protocolo de texto de rigctld y devuelve la respuesta (con sus saltos de linea), o null si hay que cerrar la conexion.
    /// </summary>
    /// <param name="linea">Linea recibida.</param>
    /// <param name="clienteId">Identificador del cliente (<c>proxy:N</c>), para el arbitro de PTT.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Respuesta o null para cerrar.</returns>
    public async Task<string?> ProcesarLineaAsync(string linea, string clienteId, CancellationToken ct = default)
    {
        string[] partes = (linea ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 0)
        {
            return "RPRT -1\n";
        }

        string orden = partes[0];
        if (orden is "q" or "Q" or "\\quit")
        {
            return null;
        }

        if (_ordenesDeConfiguracion.Contains(orden))
        {
            // Una aplicacion local no puede cambiar la configuracion del radio.
            _auditoria?.Registrar("proxy", "OrdenRechazada", "rechazado", 403, "orden de configuracion rechazada en el radio compartido");
            return "RPRT -9\n";
        }

        try
        {
            switch (orden)
            {
                case "f":
                case "\\get_freq":
                {
                    EstadoRig? estado = await LeerEstadoAsync(ct).ConfigureAwait(false);
                    return estado is null ? "RPRT -11\n" : $"{estado.Frecuencia.Hz.ToString(CultureInfo.InvariantCulture)}\n";
                }

                case "m":
                case "\\get_mode":
                {
                    EstadoRig? estado = await LeerEstadoAsync(ct).ConfigureAwait(false);
                    if (estado is null)
                    {
                        return "RPRT -11\n";
                    }

                    string modo = MapeadorModos.HaciaRigctld(estado.Modo, estado.SubModo);
                    int ancho = estado.AnchoDeBandaHz > 0 ? estado.AnchoDeBandaHz : 0;
                    return $"{modo}\n{ancho.ToString(CultureInfo.InvariantCulture)}\n";
                }

                case "t":
                case "\\get_ptt":
                {
                    EstadoRig? estado = await LeerEstadoAsync(ct).ConfigureAwait(false);
                    return estado is null ? "RPRT -11\n" : (estado.Transmitiendo ? "1\n" : "0\n");
                }

                case "v":
                case "\\get_vfo":
                {
                    EstadoRig? estado = await LeerEstadoAsync(ct).ConfigureAwait(false);
                    return estado is null ? "RPRT -11\n" : $"VFO{estado.VfoActivo}\n";
                }

                case "\\chk_vfo":
                    return "0\n";

                case "\\dump_state":
                    return RespuestasHamlibEstaticas.DumpState;

                case "\\dump_caps":
                    return RespuestasHamlibEstaticas.DumpCaps;

                case "\\get_powerstat":
                    return ControlConectado() is null ? "0\n" : "1\n";

                case "s":
                case "\\get_split_vfo":
                    return "0\nVFOA\n";

                case "j":
                case "\\get_rit":
                case "z":
                case "\\get_xit":
                    return "0\n";

                case "F":
                case "\\set_freq":
                    return await FijarFrecuenciaAsync(partes, ct).ConfigureAwait(false);

                case "M":
                case "\\set_mode":
                    return await FijarModoAsync(partes, ct).ConfigureAwait(false);

                case "T":
                case "\\set_ptt":
                    return await FijarPttAsync(partes, clienteId, ct).ConfigureAwait(false);

                default:
                    return "RPRT -4\n";
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException)
        {
            _logger?.LogDebug(ex, "Orden del radio compartido fallida.");
            return "RPRT -6\n";
        }
    }

    private async Task<string> FijarFrecuenciaAsync(string[] partes, CancellationToken ct)
    {
        IControlRig? control = ControlConectado();
        if (control is null)
        {
            return "RPRT -11\n";
        }

        if (partes.Length < 2
            || !double.TryParse(partes[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double hz)
            || hz is < 1 or > 1e12)
        {
            return "RPRT -1\n";
        }

        await control.CambiarFrecuenciaAsync(Frecuencia.DesdeHz((long)Math.Round(hz)), ct).ConfigureAwait(false);
        _ultimoEstado = null;
        return "RPRT 0\n";
    }

    private async Task<string> FijarModoAsync(string[] partes, CancellationToken ct)
    {
        IControlRig? control = ControlConectado();
        if (control is null)
        {
            return "RPRT -11\n";
        }

        if (partes.Length < 2 || partes[1].Length > 12 || !partes[1].All(char.IsLetterOrDigit))
        {
            return "RPRT -1\n";
        }

        MapeadorModos.ResultadoModo modo = MapeadorModos.DesdeRigctld(partes[1]);
        await control.CambiarModoAsync(modo.Modo, modo.SubModo, ct).ConfigureAwait(false);
        _ultimoEstado = null;
        return "RPRT 0\n";
    }

    private async Task<string> FijarPttAsync(string[] partes, string clienteId, CancellationToken ct)
    {
        if (partes.Length < 2 || partes[1] is not ("0" or "1"))
        {
            return "RPRT -1\n";
        }

        if (partes[1] == "1" && !_ajustes.PermitirPtt)
        {
            _auditoria?.Registrar("proxy", "Ptt", "rechazado", 403, "PTT por el radio compartido no permitido (opt-in)");
            return "RPRT -9\n";
        }

        RespuestaPtt respuesta = partes[1] == "1"
            ? await _coordinador.ActivarAsync(clienteId, false, ct).ConfigureAwait(false)
            : await _coordinador.LiberarAsync(clienteId, false, ct).ConfigureAwait(false);

        if (!respuesta.Exito)
        {
            _auditoria?.Registrar("proxy", "Ptt", "rechazado", respuesta.CodigoHttp, respuesta.Motivo);
            return respuesta.Resultado == ResultadoPtt.SinRadio ? "RPRT -11\n" : "RPRT -9\n";
        }

        _ultimoEstado = null;
        return "RPRT 0\n";
    }

    private IControlRig? ControlConectado()
    {
        IControlRig? control = _obtenerControl();
        return control is not null && control.EstaConectado ? control : null;
    }

    private async Task<EstadoRig?> LeerEstadoAsync(CancellationToken ct)
    {
        IControlRig? control = ControlConectado();
        if (control is null)
        {
            return null;
        }

        EstadoRig? cache = _ultimoEstado;
        if (cache is not null && _reloj.GetElapsedTime(Interlocked.Read(ref _marcaEstado)) < _vigenciaEstado)
        {
            return cache;
        }

        EstadoRig estado = await control.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        _ultimoEstado = estado;
        Interlocked.Exchange(ref _marcaEstado, _reloj.GetTimestamp());
        return estado;
    }

    /// <summary>Detiene el proxy.</summary>
    /// <returns>Tarea.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_liberado)
        {
            return;
        }

        _liberado = true;
        await DetenerAsync().ConfigureAwait(false);
    }
}
