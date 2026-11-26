using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Nativo.Packet;

namespace RadioAficionado.Infraestructura.Tests.Packet;

/// <summary>Reloj de marcas de tiempo controlable (milisegundos) para el limite de tramas por segundo.</summary>
internal sealed class RelojManual : TimeProvider
{
    public long Milisegundos { get; set; }

    public override long TimestampFrequency => 1000;

    public override long GetTimestamp() => Milisegundos;
}

/// <summary>
/// TNC simulado en loopback (puerto efimero): acepta una conexion, guarda lo que recibe y permite enviar bytes. Nunca transmite nada por radio.
/// </summary>
internal sealed class ServidorTncFalso : IAsyncDisposable
{
    private readonly TcpListener _escucha;
    private readonly List<byte> _recibido = new();
    private readonly object _cerrojo = new();
    private TcpClient? _cliente;
    private readonly TaskCompletionSource<bool> _conectado = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _cancelacion = new();
    private Task? _lector;

    public ServidorTncFalso()
    {
        _escucha = new TcpListener(IPAddress.Loopback, 0);
        _escucha.Start();
        Puerto = ((IPEndPoint)_escucha.LocalEndpoint).Port;
        _ = AceptarAsync();
    }

    public int Puerto { get; }

    public byte[] Recibido
    {
        get
        {
            lock (_cerrojo)
            {
                return _recibido.ToArray();
            }
        }
    }

    private async Task AceptarAsync()
    {
        try
        {
            _cliente = await _escucha.AcceptTcpClientAsync(_cancelacion.Token).ConfigureAwait(false);
            _conectado.TrySetResult(true);
            _lector = LeerAsync(_cliente.GetStream());
        }
        catch (Exception excepcion) when (excepcion is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            _conectado.TrySetResult(false);
        }
    }

    private async Task LeerAsync(NetworkStream flujo)
    {
        byte[] buffer = new byte[4096];
        try
        {
            while (true)
            {
                int n = await flujo.ReadAsync(buffer.AsMemory(), _cancelacion.Token).ConfigureAwait(false);
                if (n == 0)
                {
                    return;
                }

                lock (_cerrojo)
                {
                    _recibido.AddRange(buffer.AsSpan(0, n).ToArray());
                }
            }
        }
        catch (Exception excepcion) when (excepcion is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // Cierre normal.
        }
    }

    public async Task EsperarConexionAsync()
    {
        await _conectado.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
    }

    public async Task EnviarAsync(byte[] datos)
    {
        await EsperarConexionAsync().ConfigureAwait(false);
        NetworkStream flujo = _cliente!.GetStream();
        await flujo.WriteAsync(datos).ConfigureAwait(false);
        await flujo.FlushAsync().ConfigureAwait(false);
    }

    public void CerrarConexion()
    {
        _cliente?.Dispose();
    }

    public async Task<bool> EsperarAsync(Func<bool> condicion, int milisegundos = 5000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite)
        {
            if (condicion())
            {
                return true;
            }

            await Task.Delay(10).ConfigureAwait(false);
        }

        return condicion();
    }

    public async ValueTask DisposeAsync()
    {
        await _cancelacion.CancelAsync().ConfigureAwait(false);
        _cliente?.Dispose();
        _escucha.Stop();
        if (_lector is not null)
        {
            try
            {
                await _lector.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (Exception excepcion) when (excepcion is TimeoutException or OperationCanceledException)
            {
                // Sin importancia en las pruebas.
            }
        }

        _cancelacion.Dispose();
    }
}

/// <summary>Transporte guionizado para probar la maquina de estados del enlace sin sockets: cada intento sigue el guion.</summary>
internal sealed class EnlaceDePrueba : EnlaceTncBase
{
    /// <summary>Resultado de cada intento de apertura: null = abre bien; una excepcion = falla.</summary>
    public Queue<Exception?> Guion { get; } = new();

    /// <summary>Cuantas lecturas terminan solas tras abrir bien (el TNC cierra la conexion); las siguientes se quedan esperando.</summary>
    public int LecturasQueTerminan { get; set; }

    public int Aperturas { get; private set; }

    public List<byte[]> Escritas { get; } = new();

    public List<TimeSpan> Esperas { get; }

    public EnlaceDePrueba(TimeProvider? reloj = null)
        : this(new List<TimeSpan>(), reloj)
    {
    }

    private EnlaceDePrueba(List<TimeSpan> esperas, TimeProvider? reloj)
        : base(NullLogger.Instance, (t, ct) => { esperas.Add(t); return Task.CompletedTask; }, reloj)
    {
        Esperas = esperas;
    }

    public void Entregar(byte[] trama) => EntregarTrama(trama);

    protected override Task AbrirAsync(ConfiguracionTnc configuracion, CancellationToken ct)
    {
        Aperturas++;
        Exception? fallo = Guion.Count > 0 ? Guion.Dequeue() : null;
        return fallo is null ? Task.CompletedTask : Task.FromException(fallo);
    }

    protected override async Task LeerAsync(ConfiguracionTnc configuracion, CancellationToken ct)
    {
        if (LecturasQueTerminan > 0)
        {
            LecturasQueTerminan--;
            return;
        }

        await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
    }

    protected override Task EscribirAsync(ConfiguracionTnc configuracion, byte[] ax25, CancellationToken ct)
    {
        Escritas.Add(ax25);
        return Task.CompletedTask;
    }

    protected override void CerrarTransporte()
    {
    }
}

/// <summary>Registro que guarda todo lo escrito (para comprobar que no aparece ningun secreto).</summary>
internal sealed class RegistroCapturador<T> : ILogger<T>
{
    public List<string> Mensajes { get; } = new();

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (Mensajes)
        {
            Mensajes.Add(formatter(state, exception) + (exception is null ? string.Empty : " | " + exception));
        }
    }
}
