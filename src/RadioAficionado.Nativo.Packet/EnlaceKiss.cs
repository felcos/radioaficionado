using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Nativo.Packet;

/// <summary>
/// Enlace KISS sobre un flujo de bytes (TCP o puerto serie): delimita con FEND, escapa y filtra por el puerto KISS configurado.
/// Solo las tramas de datos (comando 0) llegan a los suscriptores; los comandos de configuracion del TNC se ignoran.
/// </summary>
public abstract class EnlaceKiss : EnlaceTncBase
{
    private Stream? _flujo;

    /// <summary>Crea el enlace.</summary>
    /// <param name="logger">Registro.</param>
    /// <param name="esperar">Espera entre reintentos (null: la real).</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    protected EnlaceKiss(ILogger logger, Func<TimeSpan, CancellationToken, Task>? esperar = null, TimeProvider? reloj = null)
        : base(logger, esperar, reloj)
    {
    }

    /// <summary>Abre el flujo del transporte (conexion TCP o puerto serie).</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Flujo de lectura y escritura.</returns>
    protected abstract Task<Stream> AbrirFlujoAsync(ConfiguracionTnc configuracion, CancellationToken ct);

    /// <summary>Libera los recursos propios del transporte (socket, puerto serie). Se llama desde <see cref="CerrarTransporte"/>.</summary>
    protected abstract void LiberarTransporte();

    /// <inheritdoc />
    protected sealed override async Task AbrirAsync(ConfiguracionTnc configuracion, CancellationToken ct)
    {
        _flujo = await AbrirFlujoAsync(configuracion, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected sealed override async Task LeerAsync(ConfiguracionTnc configuracion, CancellationToken ct)
    {
        Stream? flujo = _flujo;
        if (flujo is null)
        {
            return;
        }

        DecodificadorKiss decodificador = new(configuracion.MaximoBytesTrama);
        byte[] buffer = new byte[2048];
        long tamanoPrevio = 0;
        long invalidasPrevio = 0;

        while (!ct.IsCancellationRequested)
        {
            int leidos = await flujo.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
            if (leidos == 0)
            {
                return;
            }

            foreach (TramaKiss trama in decodificador.Alimentar(buffer.AsSpan(0, leidos)))
            {
                if (trama.Comando == CodificadorKiss.ComandoDatos && trama.Puerto == configuracion.PuertoKiss)
                {
                    EntregarTrama(trama.Datos);
                }
            }

            SumarDescartes(decodificador.DescartadasPorTamano - tamanoPrevio, decodificador.DescartadasInvalidas - invalidasPrevio);
            tamanoPrevio = decodificador.DescartadasPorTamano;
            invalidasPrevio = decodificador.DescartadasInvalidas;
        }
    }

    /// <inheritdoc />
    protected sealed override async Task EscribirAsync(ConfiguracionTnc configuracion, byte[] ax25, CancellationToken ct)
    {
        Stream flujo = _flujo ?? throw new IOException("sin conexion");
        byte[] kiss = CodificadorKiss.Codificar(ax25, configuracion.PuertoKiss);
        await flujo.WriteAsync(kiss.AsMemory(), ct).ConfigureAwait(false);
        await flujo.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected sealed override void CerrarTransporte()
    {
        Stream? flujo = _flujo;
        _flujo = null;
        try
        {
            flujo?.Dispose();
        }
        catch (Exception excepcion) when (excepcion is IOException or ObjectDisposedException or InvalidOperationException)
        {
            Logger.LogDebug(excepcion, "Error al cerrar el flujo KISS");
        }

        LiberarTransporte();
    }
}

/// <summary>
/// KISS por TCP (por ejemplo Direwolf, que escucha por defecto en el puerto 8001).
/// </summary>
public sealed class ClienteKissTcp : EnlaceKiss
{
    private TcpClient? _cliente;

    /// <summary>Crea el cliente.</summary>
    /// <param name="logger">Registro.</param>
    /// <param name="esperar">Espera entre reintentos (null: la real).</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    public ClienteKissTcp(ILogger<ClienteKissTcp> logger, Func<TimeSpan, CancellationToken, Task>? esperar = null, TimeProvider? reloj = null)
        : base(logger, esperar, reloj)
    {
    }

    /// <inheritdoc />
    protected override async Task<Stream> AbrirFlujoAsync(ConfiguracionTnc configuracion, CancellationToken ct)
    {
        TcpClient cliente = new() { NoDelay = true };
        try
        {
            await cliente.ConnectAsync(configuracion.Host, configuracion.Puerto, ct).ConfigureAwait(false);
        }
        catch
        {
            cliente.Dispose();
            throw;
        }

        cliente.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        _cliente = cliente;
        return cliente.GetStream();
    }

    /// <inheritdoc />
    protected override void LiberarTransporte()
    {
        TcpClient? cliente = _cliente;
        _cliente = null;
        cliente?.Dispose();
    }
}

/// <summary>
/// KISS por puerto serie (TNC fisico). El puerto se abre de forma exclusiva: si otro programa lo tiene abierto el fallo se explica como
/// <see cref="CausaFalloTnc.PuertoSerieOcupado"/> y la aplicacion no se bloquea.
/// </summary>
public sealed class ClienteKissSerie : EnlaceKiss
{
    private readonly Func<ConfiguracionTnc, Stream>? _fabricaFlujo;
    private System.IO.Ports.SerialPort? _puerto;

    /// <summary>Crea el cliente.</summary>
    /// <param name="logger">Registro.</param>
    /// <param name="fabricaFlujo">Fabrica de flujo (null: abre el puerto serie real); las pruebas aportan un flujo simulado.</param>
    /// <param name="esperar">Espera entre reintentos (null: la real).</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    public ClienteKissSerie(
        ILogger<ClienteKissSerie> logger,
        Func<ConfiguracionTnc, Stream>? fabricaFlujo = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null,
        TimeProvider? reloj = null)
        : base(logger, esperar, reloj)
    {
        _fabricaFlujo = fabricaFlujo;
    }

    /// <inheritdoc />
    protected override Task<Stream> AbrirFlujoAsync(ConfiguracionTnc configuracion, CancellationToken ct)
    {
        if (_fabricaFlujo is not null)
        {
            return Task.FromResult(_fabricaFlujo(configuracion));
        }

        System.IO.Ports.SerialPort puerto = new(configuracion.PuertoSerie, configuracion.Baudios, System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One)
        {
            ReadTimeout = System.IO.Ports.SerialPort.InfiniteTimeout,
            WriteTimeout = Math.Max(1, configuracion.TiempoEsperaSegundos) * 1000,
            Handshake = System.IO.Ports.Handshake.None,
            DtrEnable = false,
            RtsEnable = false
        };

        try
        {
            puerto.Open();
        }
        catch
        {
            puerto.Dispose();
            throw;
        }

        _puerto = puerto;
        return Task.FromResult(puerto.BaseStream);
    }

    /// <inheritdoc />
    protected override void LiberarTransporte()
    {
        System.IO.Ports.SerialPort? puerto = _puerto;
        _puerto = null;
        if (puerto is null)
        {
            return;
        }

        try
        {
            if (puerto.IsOpen)
            {
                puerto.Close();
            }
        }
        catch (Exception excepcion) when (excepcion is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Logger.LogDebug(excepcion, "Error al cerrar el puerto serie");
        }
        finally
        {
            puerto.Dispose();
        }
    }

    /// <inheritdoc />
    protected override (CausaFalloTnc Causa, string Detalle) Clasificar(Exception excepcion)
    {
        return excepcion switch
        {
            UnauthorizedAccessException u => (CausaFalloTnc.PuertoSerieOcupado, u.Message),
            FileNotFoundException f => (CausaFalloTnc.PuertoSerieInexistente, f.Message),
            DirectoryNotFoundException d => (CausaFalloTnc.PuertoSerieInexistente, d.Message),
            ArgumentException a => (CausaFalloTnc.PuertoSerieInexistente, a.Message),
            InvalidOperationException i => (CausaFalloTnc.PuertoSerieOcupado, i.Message),
            _ => base.Clasificar(excepcion)
        };
    }
}
