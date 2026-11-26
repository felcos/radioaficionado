using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Nativo.Packet;

/// <summary>Cabecera AGW de 36 bytes.</summary>
/// <param name="Puerto">Puerto (canal) del TNC.</param>
/// <param name="Tipo">Tipo de dato (un caracter: <c>K</c> trama cruda, <c>G</c> puertos, <c>C</c> conectar, <c>D</c> datos, <c>d</c> desconectar...).</param>
/// <param name="Pid">PID del protocolo.</param>
/// <param name="Origen">Indicativo de origen (hasta 10 caracteres).</param>
/// <param name="Destino">Indicativo de destino (hasta 10 caracteres).</param>
/// <param name="LongitudDatos">Longitud de los datos que siguen a la cabecera.</param>
public sealed record CabeceraAgw(byte Puerto, char Tipo, byte Pid, string Origen, string Destino, int LongitudDatos);

/// <summary>Evento de una sesion de packet conectada a traves de AGW (el TNC lleva la maquina de estados de AX.25).</summary>
/// <param name="Tipo">Tipo: <c>C</c> conectada, <c>D</c> datos, <c>d</c> desconectada.</param>
/// <param name="Origen">Indicativo de origen.</param>
/// <param name="Destino">Indicativo de destino.</param>
/// <param name="Datos">Datos recibidos (vacio en <c>C</c> y <c>d</c>).</param>
/// <param name="Texto">Texto del aviso del TNC (<c>*** CONNECTED With Station X</c>) o los datos como texto.</param>
public sealed record EventoSesionAgw(char Tipo, string Origen, string Destino, byte[] Datos, string Texto);

/// <summary>Codec del protocolo AGW (cabecera de 36 bytes).</summary>
/// <remarks>Basado en la descripcion publica del protocolo AGWPE y en el comportamiento de Direwolf; ver PENDIENTES.md (sin contrastar con un TNC real).</remarks>
public static class CodificadorAgw
{
    /// <summary>Tamano de la cabecera.</summary>
    public const int TamanoCabecera = 36;

    /// <summary>Longitud maxima de datos aceptada de un TNC (proteccion frente a cabeceras corruptas).</summary>
    public const int MaximoDatos = 65536;

    /// <summary>Construye una trama AGW completa.</summary>
    /// <param name="puerto">Puerto del TNC.</param>
    /// <param name="tipo">Tipo de dato.</param>
    /// <param name="pid">PID.</param>
    /// <param name="origen">Indicativo de origen (hasta 9 caracteres utiles).</param>
    /// <param name="destino">Indicativo de destino.</param>
    /// <param name="datos">Datos.</param>
    /// <returns>Bytes de la trama.</returns>
    public static byte[] Construir(byte puerto, char tipo, byte pid, string origen, string destino, ReadOnlySpan<byte> datos)
    {
        byte[] trama = new byte[TamanoCabecera + datos.Length];
        trama[0] = puerto;
        trama[4] = (byte)tipo;
        trama[6] = pid;
        EscribirTexto(trama.AsSpan(8, 10), origen);
        EscribirTexto(trama.AsSpan(18, 10), destino);
        BinaryPrimitives.WriteInt32LittleEndian(trama.AsSpan(28, 4), datos.Length);
        datos.CopyTo(trama.AsSpan(TamanoCabecera));
        return trama;
    }

    /// <summary>Interpreta una cabecera de 36 bytes.</summary>
    /// <param name="bytes">Bytes de la cabecera.</param>
    /// <returns>La cabecera, o null si la longitud de datos es negativa o supera <see cref="MaximoDatos"/>.</returns>
    public static CabeceraAgw? LeerCabecera(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < TamanoCabecera)
        {
            return null;
        }

        int longitud = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(28, 4));
        if (longitud is < 0 or > MaximoDatos)
        {
            return null;
        }

        return new CabeceraAgw(bytes[0], (char)bytes[4], bytes[6], LeerTexto(bytes.Slice(8, 10)), LeerTexto(bytes.Slice(18, 10)), longitud);
    }

    private static void EscribirTexto(Span<byte> destino, string texto)
    {
        byte[] ascii = Encoding.ASCII.GetBytes(texto ?? string.Empty);
        int n = Math.Min(ascii.Length, destino.Length - 1);
        ascii.AsSpan(0, n).CopyTo(destino);
    }

    private static string LeerTexto(ReadOnlySpan<byte> bytes)
    {
        int fin = bytes.IndexOf((byte)0);
        if (fin < 0)
        {
            fin = bytes.Length;
        }

        return Encoding.ASCII.GetString(bytes[..fin]).Trim();
    }
}

/// <summary>
/// Enlace AGW por TCP (por ejemplo Direwolf, puerto 8000): recibe tramas crudas AX.25 monitorizadas, envia tramas, lista los puertos del TNC
/// y abre sesiones de packet conectadas (el TNC lleva la maquina de estados).
/// </summary>
public sealed class ClienteAgw : EnlaceTncBase
{
    private readonly SemaphoreSlim _cerrojoFlujo = new(1, 1);
    private TcpClient? _cliente;
    private NetworkStream? _flujo;
    private TaskCompletionSource<IReadOnlyList<string>>? _esperaPuertos;

    /// <summary>Crea el cliente.</summary>
    /// <param name="logger">Registro.</param>
    /// <param name="esperar">Espera entre reintentos (null: la real).</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    public ClienteAgw(ILogger<ClienteAgw> logger, Func<TimeSpan, CancellationToken, Task>? esperar = null, TimeProvider? reloj = null)
        : base(logger, esperar, reloj)
    {
    }

    /// <summary>Se dispara con los eventos de las sesiones de packet conectadas.</summary>
    public event Action<EventoSesionAgw>? SesionEvento;

    /// <inheritdoc />
    protected override async Task AbrirAsync(ConfiguracionTnc configuracion, CancellationToken ct)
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

        _cliente = cliente;
        _flujo = cliente.GetStream();

        // 'k': activa la recepcion de tramas AX.25 crudas.
        await EscribirTramaAgwAsync('k', 0, 0, string.Empty, string.Empty, ReadOnlyMemory<byte>.Empty, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task LeerAsync(ConfiguracionTnc configuracion, CancellationToken ct)
    {
        NetworkStream? flujo = _flujo;
        if (flujo is null)
        {
            return;
        }

        byte[] cabecera = new byte[CodificadorAgw.TamanoCabecera];
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await flujo.ReadExactlyAsync(cabecera.AsMemory(), ct).ConfigureAwait(false);
            }
            catch (EndOfStreamException)
            {
                return;
            }

            CabeceraAgw? datosCabecera = CodificadorAgw.LeerCabecera(cabecera);
            if (datosCabecera is null)
            {
                SumarDescartes(0, 1);
                throw new IOException("cabecera AGW invalida: se cierra la conexion");
            }

            byte[] datos = new byte[datosCabecera.LongitudDatos];
            if (datos.Length > 0)
            {
                try
                {
                    await flujo.ReadExactlyAsync(datos.AsMemory(), ct).ConfigureAwait(false);
                }
                catch (EndOfStreamException)
                {
                    return;
                }
            }

            ProcesarTrama(configuracion, datosCabecera, datos);
        }
    }

    /// <inheritdoc />
    protected override async Task EscribirAsync(ConfiguracionTnc configuracion, byte[] ax25, CancellationToken ct)
    {
        // 'K': trama AX.25 cruda, precedida de un byte de puerto KISS (0).
        byte[] datos = new byte[ax25.Length + 1];
        ax25.CopyTo(datos, 1);
        await EscribirTramaAgwAsync('K', (byte)configuracion.PuertoAgw, 0, string.Empty, string.Empty, datos, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override void CerrarTransporte()
    {
        NetworkStream? flujo = _flujo;
        TcpClient? cliente = _cliente;
        _flujo = null;
        _cliente = null;
        _esperaPuertos?.TrySetCanceled();
        try
        {
            flujo?.Dispose();
        }
        catch (Exception excepcion) when (excepcion is IOException or ObjectDisposedException)
        {
            Logger.LogDebug(excepcion, "Error al cerrar el flujo AGW");
        }

        cliente?.Dispose();
    }

    /// <summary>Pide al TNC la lista de sus puertos (canales).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Descripcion de cada puerto, o null si el TNC no respondio en el tiempo limite (la causa queda en <see cref="EnlaceTncBase.UltimaCausa"/>).</returns>
    public async Task<IReadOnlyList<string>?> ObtenerPuertosAsync(CancellationToken ct = default)
    {
        ConfiguracionTnc? configuracion = Configuracion;
        if (configuracion is null || Estado != EstadoEnlaceTnc.Conectado)
        {
            return null;
        }

        TaskCompletionSource<IReadOnlyList<string>> espera = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _esperaPuertos = espera;
        if (!await EnviarOrdenAsync('G', 0, 0, string.Empty, string.Empty, ReadOnlyMemory<byte>.Empty, ct).ConfigureAwait(false))
        {
            return null;
        }

        try
        {
            return await espera.Task.WaitAsync(TimeSpan.FromSeconds(Math.Max(1, configuracion.TiempoEsperaSegundos)), ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            UltimaCausa = CausaFalloTnc.SinRespuesta;
            UltimoDetalle = "el TNC no respondio a la peticion de puertos";
            return null;
        }
        catch (TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>Registra un indicativo en el TNC para poder recibir y abrir sesiones conectadas con el.</summary>
    /// <param name="indicativo">Indicativo (con variante).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si la orden se envio.</returns>
    public Task<bool> RegistrarIndicativoAsync(string indicativo, CancellationToken ct = default)
    {
        return EnviarOrdenAsync('X', 0, 0, indicativo, string.Empty, ReadOnlyMemory<byte>.Empty, ct);
    }

    /// <summary>Pide abrir una sesion de packet conectada. El resultado llega como <see cref="SesionEvento"/> de tipo <c>C</c>.</summary>
    /// <param name="desde">Indicativo propio (registrado).</param>
    /// <param name="hacia">Estacion a la que conectar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si la orden se envio.</returns>
    public Task<bool> ConectarEstacionAsync(string desde, string hacia, CancellationToken ct = default)
    {
        ConfiguracionTnc? c = Configuracion;
        return EnviarOrdenAsync('C', (byte)(c?.PuertoAgw ?? 0), 0xF0, desde, hacia, ReadOnlyMemory<byte>.Empty, ct);
    }

    /// <summary>Envia datos por una sesion conectada.</summary>
    /// <param name="desde">Indicativo propio.</param>
    /// <param name="hacia">Estacion remota.</param>
    /// <param name="datos">Datos.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si se enviaron.</returns>
    public Task<bool> EnviarDatosSesionAsync(string desde, string hacia, byte[] datos, CancellationToken ct = default)
    {
        ConfiguracionTnc? c = Configuracion;
        return EnviarOrdenAsync('D', (byte)(c?.PuertoAgw ?? 0), 0xF0, desde, hacia, datos, ct);
    }

    /// <summary>Cierra una sesion conectada.</summary>
    /// <param name="desde">Indicativo propio.</param>
    /// <param name="hacia">Estacion remota.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si la orden se envio.</returns>
    public Task<bool> DesconectarEstacionAsync(string desde, string hacia, CancellationToken ct = default)
    {
        ConfiguracionTnc? c = Configuracion;
        return EnviarOrdenAsync('d', (byte)(c?.PuertoAgw ?? 0), 0xF0, desde, hacia, ReadOnlyMemory<byte>.Empty, ct);
    }

    private async Task<bool> EnviarOrdenAsync(char tipo, byte puerto, byte pid, string origen, string destino, ReadOnlyMemory<byte> datos, CancellationToken ct)
    {
        if (Estado != EstadoEnlaceTnc.Conectado)
        {
            return false;
        }

        try
        {
            await EscribirTramaAgwAsync(tipo, puerto, pid, origen, destino, datos, ct).ConfigureAwait(false);
            return true;
        }
        catch (Exception excepcion) when (excepcion is IOException or ObjectDisposedException or InvalidOperationException or SocketException)
        {
            (CausaFalloTnc causa, string detalle) = Clasificar(excepcion);
            UltimaCausa = causa;
            UltimoDetalle = detalle;
            return false;
        }
    }

    private async Task EscribirTramaAgwAsync(char tipo, byte puerto, byte pid, string origen, string destino, ReadOnlyMemory<byte> datos, CancellationToken ct)
    {
        NetworkStream flujo = _flujo ?? throw new IOException("sin conexion");
        byte[] trama = CodificadorAgw.Construir(puerto, tipo, pid, origen, destino, datos.Span);
        await _cerrojoFlujo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await flujo.WriteAsync(trama.AsMemory(), ct).ConfigureAwait(false);
            await flujo.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _cerrojoFlujo.Release();
        }
    }

    private void ProcesarTrama(ConfiguracionTnc configuracion, CabeceraAgw cabecera, byte[] datos)
    {
        switch (cabecera.Tipo)
        {
            case 'K':
                if (cabecera.Puerto == configuracion.PuertoAgw && datos.Length > 1)
                {
                    // El primer byte es el de puerto KISS; el resto es la trama AX.25.
                    EntregarTrama(datos.AsSpan(1).ToArray());
                }

                break;
            case 'G':
                _esperaPuertos?.TrySetResult(InterpretarPuertos(datos));
                break;
            case 'C':
            case 'D':
            case 'd':
                string texto = Encoding.Latin1.GetString(datos).TrimEnd('\0', '\r', '\n');
                byte[] contenido = cabecera.Tipo == 'D' ? datos : Array.Empty<byte>();
                try
                {
                    SesionEvento?.Invoke(new EventoSesionAgw(cabecera.Tipo, cabecera.Origen, cabecera.Destino, contenido, texto));
                }
                catch (Exception excepcion)
                {
                    Logger.LogError(excepcion, "Error en un suscriptor de SesionEvento");
                }

                break;
            default:
                // R (version), y y otros: no interesan.
                break;
        }
    }

    /// <summary>Interpreta la respuesta a la peticion de puertos: <c>N;Puerto1 ...;Puerto2 ...;</c>.</summary>
    /// <param name="datos">Datos de la respuesta.</param>
    /// <returns>Descripcion de cada puerto.</returns>
    public static IReadOnlyList<string> InterpretarPuertos(ReadOnlySpan<byte> datos)
    {
        string texto = Encoding.ASCII.GetString(datos).TrimEnd('\0');
        string[] partes = texto.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 0 || !int.TryParse(partes[0], out int cantidad) || cantidad < 0)
        {
            return Array.Empty<string>();
        }

        return partes.Skip(1).Take(Math.Min(cantidad, 255)).Select(x => x.Trim()).ToList().AsReadOnly();
    }
}
