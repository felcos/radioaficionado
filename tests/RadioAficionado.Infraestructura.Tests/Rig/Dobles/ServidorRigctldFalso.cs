using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RadioAficionado.Infraestructura.Tests.Rig.Dobles;

/// <summary>
/// Doble de prueba de rigctld: escucha en loopback, anota los comandos recibidos y responde en el formato de texto de rigctld.
/// </summary>
public sealed class ServidorRigctldFalso : IAsyncDisposable
{
    private readonly TcpListener _escucha;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _tareaAceptar;
    private readonly ConcurrentBag<TcpClient> _clientes = new();

    /// <summary>Puerto TCP en el que escucha.</summary>
    public int Puerto { get; }

    /// <summary>Comandos recibidos, en orden.</summary>
    public ConcurrentQueue<string> Comandos { get; } = new();

    /// <summary>Respuestas personalizadas por comando exacto (cada elemento es una linea).</summary>
    public ConcurrentDictionary<string, string[]> Respuestas { get; } = new();

    /// <summary>Si es true, cierra la conexion en cuanto recibe el siguiente comando (simula que el motor cae).</summary>
    public volatile bool CerrarAlSiguienteComando;

    /// <summary>Crea y arranca el servidor en un puerto libre de loopback.</summary>
    public ServidorRigctldFalso()
    {
        _escucha = new TcpListener(IPAddress.Loopback, 0);
        _escucha.Start();
        Puerto = ((IPEndPoint)_escucha.LocalEndpoint).Port;
        _tareaAceptar = AceptarAsync(_cts.Token);
    }

    private async Task AceptarAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient cliente = await _escucha.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _clientes.Add(cliente);
                _ = AtenderAsync(cliente, ct);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // Servidor detenido.
        }
    }

    private async Task AtenderAsync(TcpClient cliente, CancellationToken ct)
    {
        try
        {
            using NetworkStream flujo = cliente.GetStream();
            using StreamReader lector = new(flujo, Encoding.UTF8, false, 1024, leaveOpen: true);
            using StreamWriter escritor = new(flujo, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };

            while (!ct.IsCancellationRequested)
            {
                string? comando = await lector.ReadLineAsync(ct).ConfigureAwait(false);
                if (comando is null)
                {
                    break;
                }

                Comandos.Enqueue(comando);

                if (CerrarAlSiguienteComando)
                {
                    cliente.Close();
                    break;
                }

                foreach (string linea in ResponderA(comando))
                {
                    await escritor.WriteLineAsync(linea.AsMemory(), ct).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException or SocketException)
        {
            // Cliente desconectado.
        }
    }

    private string[] ResponderA(string comando)
    {
        if (Respuestas.TryGetValue(comando, out string[]? personalizada))
        {
            return personalizada;
        }

        return comando switch
        {
            "f" => new[] { "14074000" },
            "m" => new[] { "USB", "2400" },
            "t" => new[] { "0" },
            "v" => new[] { "VFOA" },
            "s" => new[] { "0", "VFOA" },
            "l STRENGTH" => new[] { "-54" },
            "l RFPOWER" => new[] { "0.5" },
            _ when comando.Length > 0 && char.IsUpper(comando[0]) => new[] { "RPRT 0" },
            _ => new[] { "RPRT -11" }
        };
    }

    /// <summary>Espera hasta que se haya recibido un comando que cumpla la condicion (o se agote el tiempo).</summary>
    /// <param name="condicion">Condicion sobre la lista de comandos.</param>
    /// <param name="milisegundos">Tiempo maximo.</param>
    /// <returns>True si se cumplio.</returns>
    public async Task<bool> EsperarComandoAsync(Func<string, bool> condicion, int milisegundos = 3000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite)
        {
            if (Comandos.Any(condicion))
            {
                return true;
            }

            await Task.Delay(20).ConfigureAwait(false);
        }

        return false;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        _escucha.Stop();

        foreach (TcpClient cliente in _clientes)
        {
            cliente.Close();
        }

        try
        {
            await _tareaAceptar.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Ya detenido.
        }

        _cts.Dispose();
    }
}
