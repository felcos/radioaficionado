using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Nativo.Packet;

/// <summary>Ajustes del proxy KISS protegido.</summary>
public sealed class OpcionesProxyKiss
{
    /// <summary>Puerto de escucha del proxy en loopback (0: uno libre, util en pruebas).</summary>
    public int PuertoEscucha { get; set; } = 8011;

    /// <summary>Direccion del TNC aguas abajo (Direwolf). Debe ser loopback.</summary>
    public string HostAguas { get; set; } = "127.0.0.1";

    /// <summary>Puerto KISS del TNC aguas abajo.</summary>
    public int PuertoAguas { get; set; } = 8001;

    /// <summary>
    /// True para reservar el PTT en el coordinador durante el tiempo en el aire de cada trama (el TNC no tiene PTT propio).
    /// False (por defecto) solo vigila: el TNC acciona el PTT por <c>PTT RIG</c> hacia el proxy rigctl, que ya pasa por el coordinador,
    /// y reservarlo aqui lo bloquearia a el mismo.
    /// </summary>
    public bool ReservarPtt { get; set; }

    /// <summary>Tramas de datos por minuto que se aceptan de todos los clientes juntos (limite de transmision de la red local).</summary>
    public int MaximoTramasPorMinuto { get; set; } = 30;

    /// <summary>Tamano maximo del contenido de una trama KISS.</summary>
    public int MaximoBytesTrama { get; set; } = 1024;

    /// <summary>Velocidad del enlace de radio en baudios, para estimar el tiempo en el aire.</summary>
    public int BaudiosAire { get; set; } = 1200;

    /// <summary>Identificador del cliente ante el coordinador de PTT.</summary>
    public string ClienteId { get; set; } = "proxy:kiss";

    /// <summary>Clientes simultaneos admitidos.</summary>
    public int MaximoClientes { get; set; } = 4;
}

/// <summary>
/// Proxy TCP KISS en loopback delante de Direwolf (auditoria 2026-11-26, H5). Los programas hablan con el proxy y el proxy con Direwolf, que
/// puede quedarse sin exponer su puerto a nadie mas. Solo se reenvian las tramas de datos (se descartan TxDelay, Persistencia, Return...);
/// cada trama pasa antes por el <see cref="ICoordinadorPtt"/>: se rechaza con el modo bloqueo, tras un arranque fallido o por encima del limite
/// por minuto, y con <see cref="OpcionesProxyKiss.ReservarPtt"/> se reserva el PTT durante la emision. Lo que llega de Direwolf pasa sin tocar.
/// </summary>
public sealed class ProxyKissProtegido : IAsyncDisposable
{
    private readonly ICoordinadorPtt _coordinador;
    private readonly OpcionesProxyKiss _opciones;
    private readonly ILogger? _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly TimeProvider _reloj;
    private readonly object _cerrojo = new();
    private readonly Queue<DateTimeOffset> _ventana = new();
    private readonly List<Task> _conexiones = new();
    private CancellationTokenSource? _cancelacion;
    private TcpListener? _escucha;
    private Task? _aceptador;
    private int _clientes;
    private long _reenviadas;
    private long _rechazadas;
    private long _filtradas;

    /// <summary>Crea el proxy.</summary>
    /// <param name="coordinador">Coordinador de PTT.</param>
    /// <param name="opciones">Ajustes.</param>
    /// <param name="logger">Registro opcional.</param>
    /// <param name="esperar">Espera del tiempo en el aire (null: la real).</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    public ProxyKissProtegido(
        ICoordinadorPtt coordinador,
        OpcionesProxyKiss opciones,
        ILogger? logger = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null,
        TimeProvider? reloj = null)
    {
        ArgumentNullException.ThrowIfNull(coordinador);
        ArgumentNullException.ThrowIfNull(opciones);
        if (!IPAddress.TryParse(opciones.HostAguas, out IPAddress? aguas) || !IPAddress.IsLoopback(aguas))
        {
            throw new ArgumentException("El TNC aguas abajo debe estar en loopback.", nameof(opciones));
        }

        _coordinador = coordinador;
        _opciones = opciones;
        _logger = logger;
        _esperar = esperar ?? ((t, ct) => Task.Delay(t, ct));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Puerto en el que escucha el proxy (0 si aun no se inicio).</summary>
    public int PuertoEscuchaReal => (_escucha?.LocalEndpoint as IPEndPoint)?.Port ?? 0;

    /// <summary>Tramas de datos reenviadas al TNC.</summary>
    public long TramasReenviadas => Interlocked.Read(ref _reenviadas);

    /// <summary>Tramas de datos rechazadas (bloqueo, arranque fallido, limite o PTT ocupado).</summary>
    public long TramasRechazadas => Interlocked.Read(ref _rechazadas);

    /// <summary>Tramas de comando KISS descartadas (no son datos).</summary>
    public long ComandosFiltrados => Interlocked.Read(ref _filtradas);

    /// <summary>Abre el puerto de escucha solo en loopback.</summary>
    public void Iniciar()
    {
        if (_escucha is not null)
        {
            return;
        }

        _escucha = new TcpListener(IPAddress.Loopback, _opciones.PuertoEscucha);
        _escucha.Start();
        _cancelacion = new CancellationTokenSource();
        _aceptador = AceptarAsync(_cancelacion.Token);
    }

    /// <summary>Detiene el proxy y cierra las conexiones.</summary>
    /// <returns>Tarea de cierre.</returns>
    public async Task DetenerAsync()
    {
        CancellationTokenSource? cancelacion = _cancelacion;
        TcpListener? escucha = _escucha;
        _cancelacion = null;
        _escucha = null;
        if (cancelacion is null)
        {
            return;
        }

        await cancelacion.CancelAsync().ConfigureAwait(false);
        escucha?.Stop();
        Task[] pendientes;
        lock (_cerrojo)
        {
            pendientes = _conexiones.ToArray();
        }

        try
        {
            await Task.WhenAll(pendientes.Append(_aceptador ?? Task.CompletedTask)).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }
        catch (Exception excepcion) when (excepcion is OperationCanceledException or TimeoutException or ObjectDisposedException or SocketException)
        {
            // Cierre forzado.
        }

        cancelacion.Dispose();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await DetenerAsync().ConfigureAwait(false);
    }

    private async Task AceptarAsync(CancellationToken ct)
    {
        TcpListener? escucha = _escucha;
        while (escucha is not null && !ct.IsCancellationRequested)
        {
            TcpClient cliente;
            try
            {
                cliente = await escucha.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (Exception excepcion) when (excepcion is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            if (Interlocked.Increment(ref _clientes) > _opciones.MaximoClientes)
            {
                Interlocked.Decrement(ref _clientes);
                cliente.Dispose();
                continue;
            }

            Task tarea = AtenderAsync(cliente, ct);
            lock (_cerrojo)
            {
                _conexiones.RemoveAll(t => t.IsCompleted);
                _conexiones.Add(tarea);
            }
        }
    }

    private async Task AtenderAsync(TcpClient cliente, CancellationToken ct)
    {
        using TcpClient entrante = cliente;
        using TcpClient aguas = new() { NoDelay = true };
        entrante.NoDelay = true;
        try
        {
            await aguas.ConnectAsync(_opciones.HostAguas, _opciones.PuertoAguas, ct).ConfigureAwait(false);
            using CancellationTokenSource enlace = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Task haciaCliente = CopiarAsync(aguas.GetStream(), entrante.GetStream(), enlace.Token);
            Task haciaAguas = FiltrarAsync(entrante.GetStream(), aguas.GetStream(), enlace.Token);
            await Task.WhenAny(haciaCliente, haciaAguas).ConfigureAwait(false);
            await enlace.CancelAsync().ConfigureAwait(false);
            try
            {
                await Task.WhenAll(haciaCliente, haciaAguas).ConfigureAwait(false);
            }
            catch (Exception excepcion) when (excepcion is OperationCanceledException or IOException or ObjectDisposedException)
            {
                // Una de las dos partes cerro.
            }
        }
        catch (Exception excepcion) when (excepcion is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
        {
            _logger?.LogDebug("Conexion del proxy KISS cerrada: {Tipo}", excepcion.GetType().Name);
        }
        finally
        {
            Interlocked.Decrement(ref _clientes);
            try
            {
                await _coordinador.ClienteDesconectadoAsync(_opciones.ClienteId).ConfigureAwait(false);
            }
            catch (Exception excepcion) when (excepcion is InvalidOperationException or ObjectDisposedException)
            {
                // El coordinador ya no esta.
            }
        }
    }

    private static async Task CopiarAsync(Stream origen, Stream destino, CancellationToken ct)
    {
        byte[] buffer = new byte[2048];
        while (!ct.IsCancellationRequested)
        {
            int leidos = await origen.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (leidos == 0)
            {
                return;
            }

            await destino.WriteAsync(buffer.AsMemory(0, leidos), ct).ConfigureAwait(false);
            await destino.FlushAsync(ct).ConfigureAwait(false);
        }
    }

    private async Task FiltrarAsync(Stream cliente, Stream aguas, CancellationToken ct)
    {
        DecodificadorKiss decodificador = new(_opciones.MaximoBytesTrama);
        byte[] buffer = new byte[2048];
        while (!ct.IsCancellationRequested)
        {
            int leidos = await cliente.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (leidos == 0)
            {
                return;
            }

            foreach (TramaKiss trama in decodificador.Alimentar(buffer.AsSpan(0, leidos)))
            {
                if (trama.Comando != CodificadorKiss.ComandoDatos)
                {
                    Interlocked.Increment(ref _filtradas);
                    continue;
                }

                if (!await AutorizarAsync(trama, ct).ConfigureAwait(false))
                {
                    Interlocked.Increment(ref _rechazadas);
                    continue;
                }

                byte[] saliente = CodificadorKiss.Codificar(trama.Datos, trama.Puerto);
                await aguas.WriteAsync(saliente.AsMemory(), ct).ConfigureAwait(false);
                await aguas.FlushAsync(ct).ConfigureAwait(false);
                Interlocked.Increment(ref _reenviadas);
                if (_opciones.ReservarPtt)
                {
                    await _esperar(TiempoEnElAire(trama.Datos.Length), ct).ConfigureAwait(false);
                    await _coordinador.LiberarAsync(_opciones.ClienteId, false, CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
    }

    private async Task<bool> AutorizarAsync(TramaKiss trama, CancellationToken ct)
    {
        if (_coordinador.Bloqueado || _coordinador.EstadoArranque == EstadoArranquePtt.Fallido)
        {
            return false;
        }

        if (!ReservarCupo())
        {
            return false;
        }

        if (!_opciones.ReservarPtt)
        {
            return true;
        }

        RespuestaPtt respuesta = await _coordinador.ActivarAsync(_opciones.ClienteId, false, ct).ConfigureAwait(false);
        return respuesta.Exito;
    }

    private bool ReservarCupo()
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        lock (_cerrojo)
        {
            while (_ventana.Count > 0 && ahora - _ventana.Peek() >= TimeSpan.FromMinutes(1))
            {
                _ventana.Dequeue();
            }

            if (_ventana.Count >= _opciones.MaximoTramasPorMinuto)
            {
                return false;
            }

            _ventana.Enqueue(ahora);
            return true;
        }
    }

    private TimeSpan TiempoEnElAire(int bytesAx25)
    {
        // Bytes de datos mas bandera, FCS y relleno aproximados, mas 0,5 s de TxDelay.
        double segundos = ((bytesAx25 + 8) * 10.0 / Math.Max(1, _opciones.BaudiosAire)) + 0.5;
        TimeSpan estimado = TimeSpan.FromSeconds(segundos);
        TimeSpan limite = _coordinador.LimiteTransmision;
        return limite > TimeSpan.Zero && estimado > limite ? limite : estimado;
    }
}
