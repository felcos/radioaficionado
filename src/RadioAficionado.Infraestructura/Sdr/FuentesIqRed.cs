using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>
/// Fuente IQ por TCI (protocolo abierto de ExpertSDR y programas compatibles): WebSocket con comandos de texto terminados en <c>;</c> y
/// tramas binarias con una cabecera de 64 bytes (receptor, tasa, formato, codec, crc, longitud, tipo y 9 reservados, todos de 32 bits en
/// little endian) seguida de las muestras. Solo se pide el flujo de IQ de un receptor (recepcion): no se transmite nada.
/// </summary>
/// <remarks>
/// Verificacion: implementada contra la descripcion publica del protocolo TCI 1.9/2.0 y probada solo con un servidor falso; la prueba con
/// un receptor real queda anotada en PENDIENTES.md. Si el servidor no responde se reintenta con espera creciente.
/// </remarks>
public sealed class FuenteIqTci : FuenteIqConReintentos
{
    /// <summary>Tamano de la cabecera binaria de una trama TCI.</summary>
    public const int TamanoCabecera = 64;

    /// <summary>
    /// Tamano maximo de un mensaje WebSocket TCI (8 MiB, muy por encima de una trama real de IQ): un servidor roto u hostil que nunca marque
    /// el fin del mensaje no puede agotar la memoria; al superarlo se corta la sesion y se reintenta.
    /// </summary>
    public const int MaximoMensajeBytes = 8 * 1024 * 1024;

    private readonly Uri _uri;
    private readonly int _receptor;
    private readonly SemaphoreSlim _escritura = new(1, 1);
    private ClientWebSocket? _ws;

    /// <summary>Nombre del dispositivo que anuncia el servidor (null si no lo dijo).</summary>
    public string? Dispositivo { get; private set; }

    /// <summary>Crea la fuente.</summary>
    /// <param name="uri">Direccion <c>ws://host:50001</c> del servidor TCI.</param>
    /// <param name="receptor">Indice del receptor (0 por defecto).</param>
    /// <param name="tasaHz">Tasa de IQ pedida (48000, 96000, 192000 o 384000).</param>
    /// <param name="frecuenciaHz">Frecuencia central inicial.</param>
    /// <param name="esperar">Funcion de espera (null = Task.Delay).</param>
    public FuenteIqTci(Uri uri, int receptor = 0, double tasaHz = 192_000, double frecuenciaHz = 7_100_000, Func<TimeSpan, CancellationToken, Task>? esperar = null)
        : base($"TCI {uri.Host}:{uri.Port}", tasaHz, frecuenciaHz, esperar)
    {
        _uri = uri;
        _receptor = receptor;
    }

    /// <summary>Interpreta una trama binaria TCI y devuelve las muestras IQ entrelazadas (null si no es un flujo de IQ de este receptor).</summary>
    /// <param name="trama">Trama completa (cabecera y datos).</param>
    /// <param name="receptor">Receptor esperado.</param>
    /// <param name="tasaHz">Tasa anunciada en la cabecera.</param>
    /// <returns>Muestras en float o null.</returns>
    public static float[]? InterpretarTrama(ReadOnlySpan<byte> trama, int receptor, out double tasaHz)
    {
        tasaHz = 0.0;
        if (trama.Length < TamanoCabecera)
        {
            return null;
        }

        uint rx = BinaryPrimitives.ReadUInt32LittleEndian(trama[..4]);
        uint tasa = BinaryPrimitives.ReadUInt32LittleEndian(trama.Slice(4, 4));
        uint formato = BinaryPrimitives.ReadUInt32LittleEndian(trama.Slice(8, 4));
        uint tipo = BinaryPrimitives.ReadUInt32LittleEndian(trama.Slice(24, 4));
        if (tipo != 0 || rx != receptor)
        {
            return null;
        }

        tasaHz = tasa;
        ReadOnlySpan<byte> datos = trama[TamanoCabecera..];
        switch (formato)
        {
            case 3:
            {
                float[] f = new float[datos.Length / 4];
                for (int i = 0; i < f.Length; i++)
                {
                    f[i] = BinaryPrimitives.ReadSingleLittleEndian(datos.Slice(4 * i, 4));
                }

                return f;
            }

            case 0:
            {
                float[] f = new float[datos.Length / 2];
                for (int i = 0; i < f.Length; i++)
                {
                    f[i] = BinaryPrimitives.ReadInt16LittleEndian(datos.Slice(2 * i, 2)) / 32768f;
                }

                return f;
            }

            case 2:
            {
                float[] f = new float[datos.Length / 4];
                for (int i = 0; i < f.Length; i++)
                {
                    f[i] = BinaryPrimitives.ReadInt32LittleEndian(datos.Slice(4 * i, 4)) / 2147483648f;
                }

                return f;
            }

            default:
                throw new FuenteIqNoRecuperableException($"El servidor TCI envia IQ en un formato no admitido ({formato}). Configure float32, int16 o int32.");
        }
    }

    /// <inheritdoc />
    protected override async Task SesionAsync(CancellationToken ct)
    {
        using ClientWebSocket ws = new();
        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(5));
        await ws.ConnectAsync(_uri, limite.Token).ConfigureAwait(false);
        _ws = ws;
        try
        {
            await EnviarTextoAsync($"iq_samplerate:{(long)TasaHz};", ct).ConfigureAwait(false);
            await EnviarTextoAsync($"dds:{_receptor},{(long)FrecuenciaCentralHz};", ct).ConfigureAwait(false);
            await EnviarTextoAsync($"iq_start:{_receptor};", ct).ConfigureAwait(false);
            await EnviarTextoAsync("start;", ct).ConfigureAwait(false);

            byte[] buffer = new byte[1 << 16];
            using MemoryStream mensaje = new();
            while (!ct.IsCancellationRequested)
            {
                mensaje.SetLength(0);
                WebSocketReceiveResult r;
                do
                {
                    r = await ws.ReceiveAsync(buffer, ct).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close)
                    {
                        throw new IOException("El servidor TCI cerro la conexion.");
                    }

                    if (mensaje.Length + r.Count > MaximoMensajeBytes)
                    {
                        throw new InvalidDataException($"El servidor TCI envia un mensaje de mas de {MaximoMensajeBytes / (1024 * 1024)} MiB: se descarta la conexion.");
                    }

                    mensaje.Write(buffer, 0, r.Count);
                }
                while (!r.EndOfMessage);

                if (r.MessageType == WebSocketMessageType.Text)
                {
                    ProcesarTexto(Encoding.UTF8.GetString(mensaje.GetBuffer(), 0, (int)mensaje.Length));
                }
                else
                {
                    float[]? muestras = InterpretarTrama(mensaje.GetBuffer().AsSpan(0, (int)mensaje.Length), _receptor, out double tasa);
                    if (muestras is not null && muestras.Length >= 2)
                    {
                        if (tasa > 0 && Math.Abs(tasa - TasaHz) > 0.5)
                        {
                            EstablecerTasa(tasa);
                        }

                        EmitirBloque(muestras);
                    }
                }
            }
        }
        finally
        {
            _ws = null;
            if (ws.State == WebSocketState.Open)
            {
                try
                {
                    await EnviarTextoAsync($"iq_stop:{_receptor};", CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException or InvalidOperationException)
                {
                    // El servidor ya no esta.
                }
            }
        }
    }

    /// <inheritdoc />
    protected override Task AplicarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct)
        => EnviarTextoAsync($"dds:{_receptor},{(long)frecuenciaHz};", ct);

    private void ProcesarTexto(string texto)
    {
        foreach (string orden in texto.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int dosPuntos = orden.IndexOf(':', StringComparison.Ordinal);
            string nombre = dosPuntos < 0 ? orden : orden[..dosPuntos];
            string[] argumentos = dosPuntos < 0 ? Array.Empty<string>() : orden[(dosPuntos + 1)..].Split(',');
            if (nombre == "device" && argumentos.Length > 0)
            {
                Dispositivo = argumentos[0];
            }
            else if (nombre == "dds" && argumentos.Length >= 2
                && int.TryParse(argumentos[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rx) && rx == _receptor
                && double.TryParse(argumentos[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double f))
            {
                EstablecerFrecuencia(f);
            }
            else if (nombre == "iq_samplerate" && argumentos.Length >= 1
                && double.TryParse(argumentos[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double tasa) && tasa > 0)
            {
                EstablecerTasa(tasa);
            }
        }
    }

    private async Task EnviarTextoAsync(string texto, CancellationToken ct)
    {
        ClientWebSocket? ws = _ws;
        if (ws is null || ws.State != WebSocketState.Open)
        {
            return;
        }

        await _escritura.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await ws.SendAsync(Encoding.UTF8.GetBytes(texto), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
        }
        finally
        {
            _escritura.Release();
        }
    }
}

/// <summary>
/// Fuente IQ de un radio de la familia HPSDR (protocolo 1, UDP): arranque con <c>EF FE 04 01</c>, tramas EP6 de 1032 bytes con dos bloques
/// de 512 (sincronismo <c>7F 7F 7F</c>, cinco bytes de control y 63 muestras de I y Q de 24 bits y 16 bits de microfono) y tramas EP2 de
/// control para la tasa y la frecuencia del receptor 1. Solo recepcion.
/// </summary>
/// <remarks>
/// Verificacion: probada solo contra un simulador (el protocolo 2 y el descubrimiento por difusion no estan implementados: se indica la
/// direccion del radio). La prueba con un radio real queda anotada en PENDIENTES.md.
/// </remarks>
public sealed class FuenteIqHpsdr : FuenteIqConReintentos
{
    private readonly IPEndPoint _radio;
    private readonly int _muestrasPorBloque;
    private readonly TimeSpan _tiempoSinDatos;
    private UdpClient? _udp;
    private int _secuenciaControl;
    private double _tasaPedida;

    /// <summary>Crea la fuente.</summary>
    /// <param name="radio">Direccion UDP del radio (puerto 1024 por defecto).</param>
    /// <param name="tasaHz">Tasa: 48000, 96000, 192000 o 384000.</param>
    /// <param name="frecuenciaHz">Frecuencia del receptor 1.</param>
    /// <param name="muestrasPorBloque">Muestras por bloque entregado.</param>
    /// <param name="tiempoSinDatos">Tiempo sin tramas tras el cual se considera perdido el radio.</param>
    /// <param name="esperar">Funcion de espera (null = Task.Delay).</param>
    public FuenteIqHpsdr(IPEndPoint radio, double tasaHz = 192_000, double frecuenciaHz = 7_100_000, int muestrasPorBloque = 4096, TimeSpan? tiempoSinDatos = null, Func<TimeSpan, CancellationToken, Task>? esperar = null)
        : base($"HPSDR {radio}", tasaHz, frecuenciaHz, esperar)
    {
        if (CodigoTasa(tasaHz) < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tasaHz), "HPSDR admite 48000, 96000, 192000 y 384000.");
        }

        _radio = radio;
        _tasaPedida = tasaHz;
        _muestrasPorBloque = muestrasPorBloque;
        _tiempoSinDatos = tiempoSinDatos ?? TimeSpan.FromSeconds(3);
    }

    /// <summary>Codigo de tasa del protocolo 1 (bits 1:0 de C1) o -1 si no es valida.</summary>
    /// <param name="tasaHz">Tasa.</param>
    /// <returns>Codigo.</returns>
    public static int CodigoTasa(double tasaHz) => (int)tasaHz switch { 48_000 => 0, 96_000 => 1, 192_000 => 2, 384_000 => 3, _ => -1 };

    /// <summary>Construye una trama EP2 de control (dos bloques: general y frecuencia del receptor 1).</summary>
    /// <param name="secuencia">Numero de secuencia.</param>
    /// <param name="tasaHz">Tasa.</param>
    /// <param name="frecuenciaHz">Frecuencia del receptor 1.</param>
    /// <returns>Trama de 1032 bytes.</returns>
    public static byte[] ConstruirTramaControl(uint secuencia, double tasaHz, double frecuenciaHz)
    {
        byte[] t = new byte[1032];
        t[0] = 0xEF;
        t[1] = 0xFE;
        t[2] = 0x01;
        t[3] = 0x02;
        BinaryPrimitives.WriteUInt32BigEndian(t.AsSpan(4, 4), secuencia);
        for (int b = 0; b < 2; b++)
        {
            int o = 8 + (b * 512);
            t[o] = t[o + 1] = t[o + 2] = 0x7F;
        }

        // Bloque 0: general (C0 = 0x00): C1 = codigo de tasa.
        t[8 + 3] = 0x00;
        t[8 + 4] = (byte)CodigoTasa(tasaHz);
        // Bloque 1: frecuencia del receptor 1 (C0 = 0x04), 32 bits big endian.
        t[520 + 3] = 0x04;
        BinaryPrimitives.WriteUInt32BigEndian(t.AsSpan(520 + 4, 4), (uint)frecuenciaHz);
        return t;
    }

    /// <summary>Extrae las muestras IQ de una trama EP6 del radio (un solo receptor).</summary>
    /// <param name="trama">Trama de 1032 bytes.</param>
    /// <param name="destino">Destino entrelazado I/Q.</param>
    /// <returns>Numero de muestras complejas escritas, o 0 si la trama no es EP6 valida.</returns>
    public static int ExtraerMuestras(ReadOnlySpan<byte> trama, List<float> destino)
    {
        if (trama.Length != 1032 || trama[0] != 0xEF || trama[1] != 0xFE || trama[2] != 0x01 || trama[3] != 0x06)
        {
            return 0;
        }

        int total = 0;
        for (int b = 0; b < 2; b++)
        {
            int o = 8 + (b * 512);
            if (trama[o] != 0x7F || trama[o + 1] != 0x7F || trama[o + 2] != 0x7F)
            {
                continue;
            }

            for (int g = 0; g < 63; g++)
            {
                int p = o + 8 + (g * 8);
                destino.Add(Firmado24(trama.Slice(p, 3)) / 8388608f);
                destino.Add(Firmado24(trama.Slice(p + 3, 3)) / 8388608f);
                total++;
            }
        }

        return total;
    }

    /// <summary>Indica si un datagrama viene de la direccion del radio configurado (M12: no se acepta IQ de otros equipos de la red).</summary>
    /// <param name="origen">Origen del datagrama.</param>
    /// <returns>Verdadero si la direccion coincide.</returns>
    internal bool OrigenEsElRadio(IPEndPoint origen) => origen.Address.MapToIPv4().Equals(_radio.Address.MapToIPv4());

    /// <inheritdoc />
    protected override async Task SesionAsync(CancellationToken ct)
    {
        using UdpClient udp = new(new IPEndPoint(IPAddress.Any, 0));
        _udp = udp;
        try
        {
            await EnviarControlAsync(ct).ConfigureAwait(false);
            byte[] inicio = new byte[64];
            inicio[0] = 0xEF;
            inicio[1] = 0xFE;
            inicio[2] = 0x04;
            inicio[3] = 0x01;
            await udp.SendAsync(inicio, _radio, ct).ConfigureAwait(false);

            List<float> acumulado = new(2 * _muestrasPorBloque * 2);
            long ultimoControl = Stopwatch.GetTimestamp();
            while (!ct.IsCancellationRequested)
            {
                using CancellationTokenSource espera = CancellationTokenSource.CreateLinkedTokenSource(ct);
                espera.CancelAfter(_tiempoSinDatos);
                UdpReceiveResult r;
                try
                {
                    r = await udp.ReceiveAsync(espera.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new TimeoutException($"El radio HPSDR {_radio} no envia datos desde hace {_tiempoSinDatos.TotalSeconds:F0} s. Compruebe que esta encendido y en la misma red.");
                }

                if (!OrigenEsElRadio(r.RemoteEndPoint))
                {
                    continue;
                }

                ExtraerMuestras(r.Buffer, acumulado);
                if (acumulado.Count >= 2 * _muestrasPorBloque)
                {
                    float[] bloque = acumulado.ToArray();
                    acumulado.Clear();
                    EmitirBloque(bloque);
                }

                // Reloj monotono: un salto del reloj del sistema no debe detener (ni disparar en rafaga) el refresco de control.
                if (Stopwatch.GetElapsedTime(ultimoControl) > TimeSpan.FromSeconds(1))
                {
                    ultimoControl = Stopwatch.GetTimestamp();
                    await EnviarControlAsync(ct).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            try
            {
                byte[] parar = new byte[64];
                parar[0] = 0xEF;
                parar[1] = 0xFE;
                parar[2] = 0x04;
                parar[3] = 0x00;
                await udp.SendAsync(parar, _radio, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                // El radio ya no esta.
            }

            _udp = null;
        }
    }

    /// <inheritdoc />
    protected override Task AplicarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct) => EnviarControlAsync(ct);

    private async Task EnviarControlAsync(CancellationToken ct)
    {
        UdpClient? udp = _udp;
        if (udp is null)
        {
            return;
        }

        byte[] trama = ConstruirTramaControl(unchecked((uint)(Interlocked.Increment(ref _secuenciaControl) - 1)), _tasaPedida, FrecuenciaCentralHz);
        try
        {
            await udp.SendAsync(trama, _radio, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            // La sesion lo detecta por falta de datos.
        }
    }

    private static int Firmado24(ReadOnlySpan<byte> b)
    {
        int v = (b[0] << 16) | (b[1] << 8) | b[2];
        return (v & 0x800000) != 0 ? v - 0x1000000 : v;
    }
}
