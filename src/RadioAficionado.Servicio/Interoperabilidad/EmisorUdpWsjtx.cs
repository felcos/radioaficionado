using System.Net;
using System.Net.Sockets;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Adif;
using RadioAficionado.Servicio.Protocolo;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Interoperabilidad;

/// <summary>
/// La aplicacion como "WSJT-X" para otras aplicaciones (GridTracker, JTAlert, loggers): emite latido, estado, decodificaciones,
/// contacto registrado, contacto en ADIF y cierre segun el protocolo, hacia los destinos configurados. Usa un puerto efimero
/// (no ocupa el 2237 en el que escuchan las demas aplicaciones), recibe las respuestas y ordenes en ese mismo socket y negocia
/// el esquema con cada destino. No se detiene ante un fallo de red: reintenta con espera creciente.
/// </summary>
public sealed class EmisorUdpWsjtx : BackgroundService
{
    private const int MaximoDecodificacionesParaReplay = 200;
    private static readonly TimeSpan _intervaloLatido = TimeSpan.FromSeconds(15);

    private readonly ProveedorAjustesInterop _ajustes;
    private readonly ServicioEstadoOperacion _estadoOperacion;
    private readonly IServicioOperacionDigital _operacion;
    private readonly IRegistroDecodificadores _decodificadores;
    private readonly IPublicadorQsoGuardado _publicador;
    private readonly MonitorUdp _monitor;
    private readonly ProcesadorMensajesUdp _procesador;
    private readonly RegistroModoDemo _demo;
    private readonly ILogger<EmisorUdpWsjtx> _logger;
    private readonly LimitadorFrecuencia _limitador = new();
    private readonly RegistradorEntregas? _registrador;
    private readonly object _candado = new();
    private readonly Dictionary<string, uint> _esquemaPorDestino = new(StringComparer.Ordinal);
    private readonly Queue<MensajeDecode> _recientes = new();
    private readonly List<(IDecodificadorDigital Decodificador, EventHandler<MensajeDecodificado> Manejador)> _suscripciones = new();
    private UdpClient? _udp;
    private List<IPEndPoint> _destinos = new();
    private CancellationTokenSource? _sesion;
    private MensajeStatus? _ultimoEstado;
    private volatile bool _suscrito;

    /// <summary>Crea el emisor.</summary>
    public EmisorUdpWsjtx(
        ProveedorAjustesInterop ajustes,
        ServicioEstadoOperacion estadoOperacion,
        IServicioOperacionDigital operacion,
        IRegistroDecodificadores decodificadores,
        IPublicadorQsoGuardado publicador,
        MonitorUdp monitor,
        ProcesadorMensajesUdp procesador,
        RegistroModoDemo demo,
        ILogger<EmisorUdpWsjtx> logger,
        RegistradorEntregas? registrador = null)
    {
        _registrador = registrador;
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _estadoOperacion = estadoOperacion ?? throw new ArgumentNullException(nameof(estadoOperacion));
        _operacion = operacion ?? throw new ArgumentNullException(nameof(operacion));
        _decodificadores = decodificadores ?? throw new ArgumentNullException(nameof(decodificadores));
        _publicador = publicador ?? throw new ArgumentNullException(nameof(publicador));
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _procesador = procesador ?? throw new ArgumentNullException(nameof(procesador));
        _demo = demo ?? throw new ArgumentNullException(nameof(demo));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Puerto local efimero del socket del emisor (0 si no esta activo).</summary>
    public int PuertoLocal
    {
        get
        {
            lock (_candado)
            {
                return _udp?.Client.LocalEndPoint is IPEndPoint punto ? punto.Port : 0;
            }
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _ajustes.RecargarAsync(stoppingToken).ConfigureAwait(false);
        _ajustes.Cambiado += AlCambiarAjustes;
        _procesador.ReplaySolicitado += AlSolicitarReplay;
        TimeSpan espera = TimeSpan.FromSeconds(1);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (!_ajustes.Interop.Udp.EmisorActivo)
                    {
                        _monitor.FijarDiagnostico("emisor", "desactivado", "El emisor UDP esta desactivado.", "Activalo en Interoperabilidad > UDP.");
                        await EsperarCambioAsync(stoppingToken).ConfigureAwait(false);
                        continue;
                    }

                    await EjecutarSesionAsync(stoppingToken).ConfigureAwait(false);
                    espera = TimeSpan.FromSeconds(1);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    // Cambio de configuracion: se reinicia la sesion sin esperar.
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error en el emisor UDP de WSJT-X; se reintenta en {Segundos} s.", (int)espera.TotalSeconds);
                    _monitor.FijarDiagnostico("emisor", "error", "Fallo de red en el emisor: " + ex.GetType().Name, "Se reintenta automaticamente. Revisa el cortafuegos y las direcciones de destino.");
                    await Task.Delay(espera, stoppingToken).ConfigureAwait(false);
                    espera = TimeSpan.FromSeconds(Math.Min(30, espera.TotalSeconds * 2));
                }
            }
        }
        finally
        {
            _ajustes.Cambiado -= AlCambiarAjustes;
            _procesador.ReplaySolicitado -= AlSolicitarReplay;
        }
    }

    private async Task EsperarCambioAsync(CancellationToken ct)
    {
        using CancellationTokenSource enlazado = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (_candado)
        {
            _sesion = enlazado;
        }

        try
        {
            await Task.Delay(Timeout.Infinite, enlazado.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Cambio de configuracion.
        }
        finally
        {
            lock (_candado)
            {
                _sesion = null;
            }
        }
    }

    private async Task EjecutarSesionAsync(CancellationToken ct)
    {
        ConfiguracionUdpWsjtx config = _ajustes.Interop.Udp;
        List<IPEndPoint> destinos = ResolverDestinos(config);
        if (destinos.Count == 0)
        {
            _monitor.FijarDiagnostico("emisor", "aviso", "No hay destinos configurados.", "Anade un destino (por ejemplo 127.0.0.1:2237) en Interoperabilidad > UDP.");
            await EsperarCambioAsync(ct).ConfigureAwait(false);
            return;
        }

        bool todosLocales = destinos.All(d => IPAddress.IsLoopback(d.Address));
        using UdpClient udp = new(new IPEndPoint(todosLocales ? IPAddress.Loopback : IPAddress.Any, 0));
        udp.EnableBroadcast = true;
        QuitarReinicioPorPuertoCerrado(udp);

        using CancellationTokenSource sesion = CancellationTokenSource.CreateLinkedTokenSource(ct);
        string huella = ProveedorAjustesInterop.Huella(config);
        void AlCambiar(object? emisor, EventArgs argumentos)
        {
            if (ProveedorAjustesInterop.Huella(_ajustes.Interop.Udp) != huella)
            {
                sesion.Cancel();
            }
        }

        _ajustes.Cambiado += AlCambiar;
        lock (_candado)
        {
            _udp = udp;
            _destinos = destinos;
            _sesion = sesion;
            _esquemaPorDestino.Clear();
            foreach (IPEndPoint destino in destinos)
            {
                _esquemaPorDestino[destino.ToString()] = Math.Clamp((uint)config.EsquemaMaximo, ProtocoloWsjtx.EsquemaMinimo, ProtocoloWsjtx.EsquemaMaximo);
            }
        }

        SuscribirEventos();
        string aviso = todosLocales ? string.Empty : " Hay destinos fuera de este equipo.";
        _monitor.FijarDiagnostico("emisor", "correcto", $"Emitiendo a {destinos.Count} destino(s) desde el puerto local {PuertoLocal}.{aviso}", string.Empty);
        _logger.LogInformation("Emisor UDP de WSJT-X activo hacia {Destinos} destino(s).", destinos.Count);

        try
        {
            await EmitirLatidoAsync(sesion.Token).ConfigureAwait(false);
            await EmitirEstadoAsync(true, sesion.Token).ConfigureAwait(false);

            Task escucha = EscucharAsync(udp, sesion.Token);
            Task latidos = BucleLatidosAsync(sesion.Token);
            await Task.WhenAny(escucha, latidos).ConfigureAwait(false);
            sesion.Cancel();
            await Task.WhenAll(escucha.ContinueWith(_ => { }, TaskScheduler.Default), latidos.ContinueWith(_ => { }, TaskScheduler.Default)).ConfigureAwait(false);
        }
        finally
        {
            _ajustes.Cambiado -= AlCambiar;
            await EmitirCierreAsync().ConfigureAwait(false);
            lock (_candado)
            {
                _udp = null;
                _sesion = null;
            }
        }

        ct.ThrowIfCancellationRequested();
    }

    private void AlCambiarAjustes(object? emisor, EventArgs argumentos)
    {
        // Solo atiende el caso "emisor desactivado y a la espera": si se activa, se despierta el bucle principal.
        CancellationTokenSource? espera;
        lock (_candado)
        {
            espera = _udp is null ? _sesion : null;
        }

        if (espera is not null)
        {
            try
            {
                espera.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // La espera ya termino.
            }
        }
    }

    private async Task BucleLatidosAsync(CancellationToken ct)
    {
        using PeriodicTimer temporizador = new(_intervaloLatido);
        while (await temporizador.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            await EmitirLatidoAsync(ct).ConfigureAwait(false);
        }
    }

    private async Task EscucharAsync(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                UdpReceiveResult resultado = await udp.ReceiveAsync(ct).ConfigureAwait(false);
                NegociarEsquema(resultado.Buffer, resultado.RemoteEndPoint);
                ConfiguracionUdpWsjtx config = _ajustes.Interop.Udp;
                if (_procesador.Admitir(resultado.Buffer, config.MaxBytesDatagrama, config.MaxDatagramasPorSegundo, _limitador, resultado.RemoteEndPoint))
                {
                    await _procesador.ProcesarAsync(resultado.Buffer, resultado.RemoteEndPoint, FuenteDatagrama.Emisor, ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException ex) when (ex.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused)
            {
                // El destino no escucha (ICMP puerto inalcanzable): es normal si GridTracker o JTAlert no estan abiertos.
                _monitor.FijarDiagnostico("emisor", "aviso", "Ninguna aplicacion escucha todavia en un destino (puerto cerrado).", "Abre GridTracker, JTAlert u otra aplicacion que escuche en esa direccion y puerto.");
            }
            catch (ObjectDisposedException)
            {
                break;
            }
        }
    }

    private void NegociarEsquema(byte[] datos, IPEndPoint remoto)
    {
        if (datos.Length < 8)
        {
            return;
        }

        uint magia = (uint)((datos[0] << 24) | (datos[1] << 16) | (datos[2] << 8) | datos[3]);
        uint esquema = (uint)((datos[4] << 24) | (datos[5] << 16) | (datos[6] << 8) | datos[7]);
        if (magia != ProtocoloWsjtx.Magic || esquema < ProtocoloWsjtx.EsquemaMinimo || esquema > ProtocoloWsjtx.EsquemaMaximo)
        {
            return;
        }

        lock (_candado)
        {
            string clave = remoto.ToString();
            if (_esquemaPorDestino.TryGetValue(clave, out uint actual) && esquema < actual)
            {
                // El destino responde con un esquema menor: desde ahora se emite con ese (nunca con uno mayor).
                _esquemaPorDestino[clave] = esquema;
            }
        }
    }

    private static void QuitarReinicioPorPuertoCerrado(UdpClient udp)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            // SIO_UDP_CONNRESET: sin esto Windows lanza una excepcion en la siguiente lectura cuando el destino no escucha.
            udp.Client.IOControl((IOControlCode)(-1744830452), new byte[] { 0, 0, 0, 0 }, null);
        }
        catch (Exception)
        {
            // No es esencial: la lectura ya tolera ese error.
        }
    }

    /// <summary>Convierte los destinos configurados en direcciones, ignorando los invalidos.</summary>
    /// <param name="config">Ajustes UDP.</param>
    public static List<IPEndPoint> ResolverDestinos(ConfiguracionUdpWsjtx config)
    {
        ArgumentNullException.ThrowIfNull(config);
        List<IPEndPoint> destinos = new();
        foreach (string texto in config.Destinos)
        {
            if (DestinoUdp.IntentarAnalizar(texto, out IPEndPoint destino) && !destinos.Contains(destino))
            {
                destinos.Add(destino);
            }
        }

        if (config.MulticastActivo && IPAddress.TryParse(config.GrupoMulticast, out IPAddress? grupo))
        {
            IPEndPoint multicast = new(grupo, 2237);
            if (!destinos.Contains(multicast))
            {
                destinos.Add(multicast);
            }
        }

        return destinos;
    }

    private string IdAplicacion()
    {
        string id = string.IsNullOrWhiteSpace(_ajustes.Interop.Udp.IdAplicacion) ? ProtocoloWsjtx.IdAplicacion : _ajustes.Interop.Udp.IdAplicacion.Trim();
        return _demo.Activo ? id + "-DEMO" : id;
    }

    private bool PuedeEmitirDatosDeContactos()
    {
        return !_demo.Activo || _ajustes.Interop.Udp.PermitirEmisionDeDemo;
    }

    private async Task EmitirLatidoAsync(CancellationToken ct)
    {
        MensajeHeartbeat latido = new(IdAplicacion(), Math.Clamp((uint)_ajustes.Interop.Udp.EsquemaMaximo, ProtocoloWsjtx.EsquemaMinimo, ProtocoloWsjtx.EsquemaMaximo), VersionDeLaAplicacion(), string.Empty);
        await EmitirAsync("Heartbeat", esquema => EscritorMensajeWsjtx.SerializarHeartbeat(latido, esquema), "latido", ct).ConfigureAwait(false);
    }

    private async Task EmitirEstadoAsync(bool forzar, CancellationToken ct)
    {
        MensajeStatus estado = CrearEstado();
        lock (_candado)
        {
            if (!forzar && _ultimoEstado == estado)
            {
                return;
            }

            _ultimoEstado = estado;
        }

        await EmitirAsync("Status", esquema => EscritorMensajeWsjtx.SerializarStatus(estado, esquema), $"{estado.FrecuenciaDialHz} Hz {estado.Modo}", ct).ConfigureAwait(false);
    }

    private MensajeStatus CrearEstado()
    {
        EstadoSecuencia secuencia = _operacion.EstadoActual;
        ModoOperacion? modo = MapaModosWsjtx.AModo(_estadoOperacion.ModoActual);
        string nombreModo = modo?.ToString() ?? _estadoOperacion.ModoActual;
        uint periodo = modo.HasValue ? MapaModosWsjtx.PeriodoSegundos(modo.Value) : uint.MaxValue;
        long frecuencia = Math.Max(0, _estadoOperacion.FrecuenciaHz);

        return new MensajeStatus(
            IdAplicacion(),
            (ulong)frecuencia,
            nombreModo,
            secuencia.IndicativoDx ?? string.Empty,
            secuencia.ReporteEnviado?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            nombreModo,
            secuencia.TxHabilitado,
            _estadoOperacion.Transmitiendo || secuencia.TransmitiendoAhora,
            false,
            1500,
            1500,
            _ajustes.IndicativoPropio,
            _ajustes.LocalizadorPropio,
            secuencia.GridDx ?? string.Empty,
            false,
            string.Empty,
            false,
            0,
            uint.MaxValue,
            periodo,
            "Default",
            secuencia.MensajeTxActual ?? string.Empty);
    }

    private async Task EmitirDecodificacionAsync(MensajeDecode decode, CancellationToken ct)
    {
        await EmitirAsync("Decode", esquema => EscritorMensajeWsjtx.SerializarDecode(decode, esquema), $"{decode.Snr} dB {decode.Message}", ct).ConfigureAwait(false);
    }

    private async Task EmitirCierreAsync()
    {
        MensajeClose cierre = new(IdAplicacion());
        using CancellationTokenSource limite = new(TimeSpan.FromSeconds(2));
        await EmitirAsync("Close", esquema => EscritorMensajeWsjtx.SerializarClose(cierre, esquema), "cierre de la aplicacion", limite.Token).ConfigureAwait(false);
    }

    private async Task EmitirContactoAsync(Qso qso, CancellationToken ct)
    {
        string id = IdAplicacion();
        DateTime fin = (qso.FechaHoraFin ?? qso.FechaHoraInicio).UtcDateTime;
        MensajeQsoLogged mensaje = new(
            id,
            fin,
            qso.IndicativoContacto.Valor,
            qso.LocalizadorContacto?.Valor ?? string.Empty,
            (ulong)Math.Max(0, qso.Frecuencia.Hz),
            qso.Modo.ToString(),
            qso.SenalEnviada,
            qso.SenalRecibida,
            qso.Potencia?.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            qso.Notas ?? string.Empty,
            string.Empty,
            qso.FechaHoraInicio.UtcDateTime,
            qso.IndicativoPropio.Valor,
            qso.IndicativoPropio.Valor,
            _ajustes.LocalizadorPropio);

        await EmitirAsync("QSOLogged", esquema => EscritorMensajeWsjtx.SerializarQsoLogged(mensaje, esquema), $"{qso.IndicativoContacto.Valor} {qso.Modo}", ct).ConfigureAwait(false);

        string adif = GeneradorAdif.Generar(new[] { ConvertidorAdifQso.ConvertirAAdif(qso) }, "RadioAficionado");
        await EmitirAsync("LoggedADIF", esquema => EscritorMensajeWsjtx.SerializarAdif(id, adif, esquema), $"ADIF de {qso.IndicativoContacto.Valor}", ct).ConfigureAwait(false);

        if (_registrador is not null)
        {
            bool alMenosUno;
            lock (_candado)
            {
                alMenosUno = _udp is not null && _destinos.Count > 0;
            }

            await _registrador.RegistrarAsync(qso.Id, DestinoEntrega.AdifUdp, alMenosUno, alMenosUno ? null : "sin destinos UDP activos").ConfigureAwait(false);
        }
    }

    private async Task EmitirAsync(string tipo, Func<uint, byte[]> construir, string resumen, CancellationToken ct)
    {
        UdpClient? udp;
        List<IPEndPoint> destinos;
        lock (_candado)
        {
            udp = _udp;
            destinos = _destinos.ToList();
        }

        if (udp is null)
        {
            return;
        }

        foreach (IPEndPoint destino in destinos)
        {
            uint esquema;
            lock (_candado)
            {
                esquema = _esquemaPorDestino.GetValueOrDefault(destino.ToString(), ProtocoloWsjtx.EsquemaMinimo);
            }

            byte[] datos = construir(esquema);
            try
            {
                await udp.SendAsync(datos, datos.Length, destino).WaitAsync(ct).ConfigureAwait(false);
                _monitor.Registrar("out", tipo, destino.ToString(), datos.Length, resumen, datos);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (SocketException ex)
            {
                string causa = ex.SocketErrorCode is SocketError.NetworkUnreachable or SocketError.HostUnreachable
                    ? "destino inalcanzable"
                    : ex.SocketErrorCode.ToString();
                _monitor.FijarDiagnostico("emisor", "aviso", $"No se pudo emitir a {destino}: {causa}.", "Comprueba la direccion de destino y la red.");
                _monitor.Registrar("info", "error", destino.ToString(), 0, $"fallo al emitir {tipo}: {causa}");
            }
            catch (ObjectDisposedException)
            {
                return;
            }
        }
    }

    private void SuscribirEventos()
    {
        if (_suscrito)
        {
            return;
        }

        _suscrito = true;
        foreach (IDecodificadorDigital decodificador in _decodificadores.ObtenerTodos())
        {
            EventHandler<MensajeDecodificado> manejador = (_, mensaje) => _ = AlDecodificarAsync(mensaje);
            decodificador.MensajeDecodificadoRecibido += manejador;
            _suscripciones.Add((decodificador, manejador));
        }

        _estadoOperacion.EstadoCambiado += (_, _) => _ = EmitirSinFalloAsync(() => EmitirEstadoAsync(false, CancellationToken.None));
        _operacion.EstadoCambiado += (_, _) => _ = EmitirSinFalloAsync(() => EmitirEstadoAsync(false, CancellationToken.None));
        _publicador.QsoGuardado += (_, argumentos) =>
        {
            // Un contacto que entro por UDP no se devuelve como eco a las aplicaciones conectadas.
            if (argumentos.Origen != "udp" && PuedeEmitirDatosDeContactos())
            {
                _ = EmitirSinFalloAsync(() => EmitirContactoAsync(argumentos.Qso, CancellationToken.None));
            }
        };
    }

    private async Task AlDecodificarAsync(MensajeDecodificado mensaje)
    {
        if (!PuedeEmitirDatosDeContactos())
        {
            return;
        }

        MensajeDecode decode = new(
            IdAplicacion(),
            true,
            (uint)mensaje.MarcaDeTiempo.UtcDateTime.TimeOfDay.TotalMilliseconds,
            mensaje.Snr,
            mensaje.DeltaTiempo,
            (uint)Math.Max(0, mensaje.FrecuenciaAudioHz),
            MapaModosWsjtx.ACaracter(mensaje.Modo),
            mensaje.Texto,
            false,
            false);

        lock (_candado)
        {
            _recientes.Enqueue(decode);
            while (_recientes.Count > MaximoDecodificacionesParaReplay)
            {
                _recientes.Dequeue();
            }
        }

        await EmitirSinFalloAsync(() => EmitirDecodificacionAsync(decode, CancellationToken.None)).ConfigureAwait(false);
    }

    private void AlSolicitarReplay(object? emisor, EventArgs argumentos)
    {
        _ = EmitirSinFalloAsync(ReemitirAsync);
    }

    private async Task ReemitirAsync()
    {
        List<MensajeDecode> copia;
        lock (_candado)
        {
            copia = _recientes.ToList();
        }

        foreach (MensajeDecode decode in copia)
        {
            await EmitirDecodificacionAsync(decode with { New = false }, CancellationToken.None).ConfigureAwait(false);
        }

        await EmitirEstadoAsync(true, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task EmitirSinFalloAsync(Func<Task> accion)
    {
        try
        {
            await accion().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogDebug(ex, "Fallo al emitir un mensaje UDP.");
        }
    }

    private static string VersionDeLaAplicacion()
    {
        return typeof(EmisorUdpWsjtx).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        foreach ((IDecodificadorDigital decodificador, EventHandler<MensajeDecodificado> manejador) in _suscripciones)
        {
            decodificador.MensajeDecodificadoRecibido -= manejador;
        }

        _suscripciones.Clear();
        base.Dispose();
    }
}
