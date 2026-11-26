using System.Net.Sockets;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Pruebas;

namespace RadioAficionado.PruebasHardware.Simulacion;

/// <summary>Una trama KISS decodificada.</summary>
/// <param name="Puerto">Puerto del TNC (0 a 15).</param>
/// <param name="Comando">Comando (0 = datos).</param>
/// <param name="Datos">Datos sin marco ni escapes.</param>
public sealed record TramaKiss(int Puerto, int Comando, byte[] Datos);

/// <summary>Codec KISS: marcos FEND (0xC0) y escapes FESC (0xDB), TFEND (0xDC), TFESC (0xDD).</summary>
public static class CodecKiss
{
    /// <summary>Delimitador de trama.</summary>
    public const byte Fend = 0xC0;

    /// <summary>Escape.</summary>
    public const byte Fesc = 0xDB;

    /// <summary>FEND transpuesto.</summary>
    public const byte Tfend = 0xDC;

    /// <summary>FESC transpuesto.</summary>
    public const byte Tfesc = 0xDD;

    /// <summary>Codifica una trama KISS.</summary>
    /// <param name="datos">Datos.</param>
    /// <param name="puerto">Puerto 0 a 15.</param>
    /// <param name="comando">Comando 0 a 15 (0 = datos).</param>
    /// <returns>Bytes con marco.</returns>
    public static byte[] Codificar(byte[] datos, int puerto = 0, int comando = 0)
    {
        ArgumentNullException.ThrowIfNull(datos);
        List<byte> salida = new(datos.Length + 4) { Fend, (byte)(((puerto & 0x0F) << 4) | (comando & 0x0F)) };
        foreach (byte b in datos)
        {
            if (b == Fend)
            {
                salida.Add(Fesc);
                salida.Add(Tfend);
            }
            else if (b == Fesc)
            {
                salida.Add(Fesc);
                salida.Add(Tfesc);
            }
            else
            {
                salida.Add(b);
            }
        }

        salida.Add(Fend);
        return salida.ToArray();
    }

    /// <summary>Decodifica un flujo con cero o mas tramas KISS.</summary>
    /// <param name="flujo">Bytes recibidos.</param>
    /// <returns>Tramas completas (las incompletas se descartan).</returns>
    public static IReadOnlyList<TramaKiss> Decodificar(byte[] flujo)
    {
        ArgumentNullException.ThrowIfNull(flujo);
        List<TramaKiss> tramas = new();
        List<byte> actual = new();
        bool dentro = false;
        bool escape = false;

        foreach (byte b in flujo)
        {
            if (b == Fend)
            {
                if (dentro && actual.Count >= 1)
                {
                    byte cabecera = actual[0];
                    tramas.Add(new TramaKiss(cabecera >> 4, cabecera & 0x0F, actual.Skip(1).ToArray()));
                }

                actual.Clear();
                dentro = true;
                escape = false;
                continue;
            }

            if (!dentro)
            {
                continue;
            }

            if (escape)
            {
                actual.Add(b == Tfend ? Fend : b == Tfesc ? Fesc : b);
                escape = false;
            }
            else if (b == Fesc)
            {
                escape = true;
            }
            else
            {
                actual.Add(b);
            }
        }

        return tramas;
    }
}

/// <summary>TNC KISS simulado en memoria: devuelve cada trama de datos que recibe (bucle), sin transmitir nada ni abrir ningun socket.</summary>
public sealed class SimuladorTncKiss
{
    /// <summary>Tramas de datos procesadas.</summary>
    public int TramasProcesadas { get; private set; }

    /// <summary>Procesa bytes KISS y devuelve la respuesta del TNC (la misma trama de datos).</summary>
    /// <param name="flujo">Bytes enviados al TNC.</param>
    /// <returns>Bytes que devuelve el TNC.</returns>
    public byte[] Procesar(byte[] flujo)
    {
        List<byte> salida = new();
        foreach (TramaKiss t in CodecKiss.Decodificar(flujo))
        {
            if (t.Comando == 0)
            {
                TramasProcesadas++;
                salida.AddRange(CodecKiss.Codificar(t.Datos, t.Puerto, 0));
            }
        }

        return salida.ToArray();
    }
}

/// <summary>Adaptador de <see cref="SimuladorTncKiss"/> a <see cref="ITncKiss"/>.</summary>
public sealed class TncKissSimulado : ITncKiss
{
    private readonly SimuladorTncKiss _tnc;

    /// <summary>Crea el adaptador.</summary>
    /// <param name="tnc">TNC simulado.</param>
    public TncKissSimulado(SimuladorTncKiss tnc)
    {
        _tnc = tnc;
    }

    /// <inheritdoc />
    public bool EsReal => false;

    /// <inheritdoc />
    public Task<byte[]?> BucleAsync(byte[] trama, CancellationToken ct)
    {
        byte[] respuesta = _tnc.Procesar(CodecKiss.Codificar(trama));
        IReadOnlyList<TramaKiss> tramas = CodecKiss.Decodificar(respuesta);
        return Task.FromResult<byte[]?>(tramas.Count == 0 ? null : tramas[0].Datos);
    }

    /// <inheritdoc />
    public Task<string?> EscucharAsync(TimeSpan duracion, IReloj reloj, CancellationToken ct) => Task.FromResult<string?>(null);
}

/// <summary>TNC real por TCP KISS (por ejemplo Direwolf): solo se conecta y escucha, nunca envia tramas (no transmite).</summary>
public sealed class TncKissTcp : ITncKiss
{
    private readonly string _host;
    private readonly int _puerto;

    /// <summary>Crea el cliente.</summary>
    /// <param name="host">Host del TNC.</param>
    /// <param name="puerto">Puerto KISS TCP.</param>
    public TncKissTcp(string host, int puerto)
    {
        _host = host;
        _puerto = puerto;
    }

    /// <inheritdoc />
    public bool EsReal => true;

    /// <inheritdoc />
    public Task<byte[]?> BucleAsync(byte[] trama, CancellationToken ct) => Task.FromResult<byte[]?>(null);

    /// <inheritdoc />
    public async Task<string?> EscucharAsync(TimeSpan duracion, IReloj reloj, CancellationToken ct)
    {
        try
        {
            using TcpClient cliente = new();
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(3));
            await cliente.ConnectAsync(_host, _puerto, limite.Token).ConfigureAwait(false);
            await reloj.EsperarAsync(duracion, ct).ConfigureAwait(false);
            return cliente.Connected ? null : "conexion cerrada";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return "tiempo agotado al conectar";
        }
        catch (SocketException ex)
        {
            return ex.SocketErrorCode == SocketError.AddressAlreadyInUse ? "ocupado" : ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ex.Message;
        }
    }
}
