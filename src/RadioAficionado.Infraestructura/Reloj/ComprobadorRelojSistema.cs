using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Infraestructura.Reloj;

/// <summary>Transporte SNTP (UDP 123): envia la peticion y devuelve los 48 bytes de la respuesta.</summary>
public interface IClienteSntp
{
    /// <summary>Consulta un servidor de hora.</summary>
    /// <param name="servidor">Nombre o direccion del servidor.</param>
    /// <param name="tiempoMaximo">Tiempo maximo de espera.</param>
    /// <param name="peticion">Paquete de 48 bytes a enviar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Respuesta de 48 bytes.</returns>
    Task<byte[]> ConsultarAsync(string servidor, TimeSpan tiempoMaximo, byte[] peticion, CancellationToken ct);
}

/// <summary>Cliente SNTP real sobre UDP.</summary>
public sealed class ClienteSntpUdp : IClienteSntp
{
    /// <inheritdoc />
    public async Task<byte[]> ConsultarAsync(string servidor, TimeSpan tiempoMaximo, byte[] peticion, CancellationToken ct)
    {
        using UdpClient cliente = new();
        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(tiempoMaximo);
        cliente.Connect(servidor, 123);
        await cliente.SendAsync(peticion, limite.Token).ConfigureAwait(false);
        UdpReceiveResult resultado = await cliente.ReceiveAsync(limite.Token).ConfigureAwait(false);
        return resultado.Buffer;
    }
}

/// <summary>
/// Comprobador del reloj del equipo contra un servidor de hora (SNTP). Solo envia el paquete estandar de hora: ningun dato de
/// la estacion. Se desactiva dejando vacio el servidor. Lo reutilizan otros modulos con su propio umbral de desfase.
/// </summary>
public sealed class ComprobadorRelojSistema : IComprobadorRelojSistema
{
    private static readonly DateTime _epocaNtp = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly Func<string> _servidor;
    private readonly TimeProvider _reloj;
    private readonly IClienteSntp _cliente;
    private readonly ILogger<ComprobadorRelojSistema>? _logger;

    /// <summary>Crea el comprobador.</summary>
    /// <param name="servidor">Funcion que devuelve el servidor configurado (vacio = desactivado).</param>
    /// <param name="reloj">Reloj del sistema.</param>
    /// <param name="cliente">Transporte SNTP.</param>
    /// <param name="logger">Registro opcional.</param>
    public ComprobadorRelojSistema(Func<string> servidor, TimeProvider? reloj = null, IClienteSntp? cliente = null, ILogger<ComprobadorRelojSistema>? logger = null)
    {
        _servidor = servidor ?? throw new ArgumentNullException(nameof(servidor));
        _reloj = reloj ?? TimeProvider.System;
        _cliente = cliente ?? new ClienteSntpUdp();
        _logger = logger;
    }

    /// <summary>
    /// Construye la peticion SNTP (version 4, modo cliente) con la hora de salida en el campo de transmision.
    /// </summary>
    /// <param name="ahoraUtc">Hora de salida.</param>
    /// <returns>Paquete de 48 bytes.</returns>
    public static byte[] CrearPeticion(DateTime ahoraUtc)
    {
        byte[] paquete = new byte[48];
        paquete[0] = 0x23; // LI 0, version 4, modo 3 (cliente)
        EscribirTimestamp(paquete, 40, ahoraUtc);
        return paquete;
    }

    /// <summary>
    /// Calcula el desfase del reloj del equipo a partir de una respuesta SNTP (algoritmo estandar de cuatro marcas de tiempo).
    /// </summary>
    /// <param name="respuesta">Respuesta de 48 bytes.</param>
    /// <param name="salidaUtc">Hora local de salida de la peticion (T1).</param>
    /// <param name="llegadaUtc">Hora local de llegada de la respuesta (T4).</param>
    /// <returns>Desfase: positivo si el reloj del equipo va adelantado respecto del servidor.</returns>
    /// <exception cref="InvalidDataException">Si la respuesta es invalida (corta, modo incorrecto o servidor sin sincronizar).</exception>
    public static TimeSpan CalcularDesfase(byte[] respuesta, DateTime salidaUtc, DateTime llegadaUtc)
    {
        ArgumentNullException.ThrowIfNull(respuesta);
        if (respuesta.Length < 48)
        {
            throw new InvalidDataException("Respuesta SNTP demasiado corta.");
        }

        int modo = respuesta[0] & 0x07;
        int estrato = respuesta[1];
        int alarma = respuesta[0] >> 6;
        if ((modo != 4 && modo != 5) || estrato == 0 || estrato > 15 || alarma == 3)
        {
            throw new InvalidDataException("Respuesta SNTP no valida (servidor sin sincronizar o modo incorrecto).");
        }

        DateTime t2 = LeerTimestamp(respuesta, 32);
        DateTime t3 = LeerTimestamp(respuesta, 40);
        TimeSpan desfaseServidorMenosLocal = ((t2 - salidaUtc) + (t3 - llegadaUtc)) / 2.0;
        return -desfaseServidorMenosLocal;
    }

    /// <inheritdoc />
    public async Task<ResultadoReloj> ComprobarAsync(CancellationToken ct = default)
    {
        string servidor = _servidor()?.Trim() ?? string.Empty;
        if (servidor.Length == 0)
        {
            return new ResultadoReloj(false, null, null, "desactivado");
        }

        try
        {
            DateTime salida = _reloj.GetUtcNow().UtcDateTime;
            byte[] respuesta = await _cliente.ConsultarAsync(servidor, TimeSpan.FromSeconds(3), CrearPeticion(salida), ct).ConfigureAwait(false);
            DateTime llegada = _reloj.GetUtcNow().UtcDateTime;
            return new ResultadoReloj(true, CalcularDesfase(respuesta, salida, llegada), servidor, null);
        }
        catch (Exception ex) when (ex is SocketException or InvalidDataException or OperationCanceledException or IOException && !ct.IsCancellationRequested)
        {
            _logger?.LogInformation(ex, "No se pudo comprobar la hora con {Servidor}; se omite la comprobacion.", servidor);
            return new ResultadoReloj(false, null, servidor, "sin_respuesta");
        }
    }

    private static void EscribirTimestamp(byte[] destino, int posicion, DateTime fechaUtc)
    {
        double segundos = (fechaUtc - _epocaNtp).TotalSeconds;
        uint enteros = (uint)segundos;
        uint fraccion = (uint)((segundos - enteros) * 4294967296.0);
        for (int i = 0; i < 4; i++)
        {
            destino[posicion + i] = (byte)(enteros >> (24 - 8 * i));
            destino[posicion + 4 + i] = (byte)(fraccion >> (24 - 8 * i));
        }
    }

    private static DateTime LeerTimestamp(byte[] origen, int posicion)
    {
        ulong enteros = 0;
        ulong fraccion = 0;
        for (int i = 0; i < 4; i++)
        {
            enteros = (enteros << 8) | origen[posicion + i];
            fraccion = (fraccion << 8) | origen[posicion + 4 + i];
        }

        double segundos = enteros + fraccion / 4294967296.0;
        return _epocaNtp.AddSeconds(segundos);
    }
}
