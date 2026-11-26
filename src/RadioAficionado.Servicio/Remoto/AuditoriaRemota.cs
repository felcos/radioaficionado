using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace RadioAficionado.Servicio.Remoto;

/// <summary>
/// Una anotacion de la auditoria de los comandos que llegan por la web o el movil.
/// </summary>
/// <param name="Hora">Hora UTC.</param>
/// <param name="UsuarioId">Usuario que origina el comando.</param>
/// <param name="Accion">Tipo de comando.</param>
/// <param name="Resultado">"ok", "rechazado" o "error".</param>
/// <param name="CodigoHttp">Codigo del contrato de errores.</param>
/// <param name="Detalle">Detalle sin claves ni credenciales ni direcciones IP.</param>
public sealed record EntradaAuditoriaRemota(DateTimeOffset Hora, string UsuarioId, string Accion, string Resultado, int CodigoHttp, string Detalle);

/// <summary>
/// Registro de auditoria de los comandos remotos del radio.
/// </summary>
/// <remarks>
/// El registro NO contiene claves, credenciales ni IP: solo usuario, hora, accion, resultado y un detalle corto
/// (nombre de perfil, campo rechazado). El detalle se limpia de saltos de linea para impedir la inyeccion de lineas falsas en el log.
/// </remarks>
public interface IAuditoriaRemota
{
    /// <summary>Anota un comando remoto.</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="accion">Tipo de comando.</param>
    /// <param name="resultado">"ok", "rechazado" o "error".</param>
    /// <param name="codigoHttp">Codigo del contrato de errores.</param>
    /// <param name="detalle">Detalle (se limpia y se acorta).</param>
    void Registrar(string usuarioId, string accion, string resultado, int codigoHttp, string detalle);

    /// <summary>Devuelve las ultimas anotaciones, de la mas reciente a la mas antigua.</summary>
    /// <param name="maximo">Numero maximo.</param>
    /// <returns>Anotaciones.</returns>
    IReadOnlyList<EntradaAuditoriaRemota> Ultimas(int maximo = 100);
}

/// <summary>
/// Auditoria en memoria (ultimas 500 anotaciones) que ademas escribe cada una en el log del Servicio.
/// </summary>
public sealed class RegistroAuditoriaRemota : IAuditoriaRemota
{
    private const int Capacidad = 500;
    private const int LongitudMaximaDetalle = 200;

    private readonly ConcurrentQueue<EntradaAuditoriaRemota> _entradas = new();
    private readonly ILogger<RegistroAuditoriaRemota>? _logger;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el registro.</summary>
    /// <param name="logger">Registro del Servicio (opcional).</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    public RegistroAuditoriaRemota(ILogger<RegistroAuditoriaRemota>? logger = null, TimeProvider? reloj = null)
    {
        _logger = logger;
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public void Registrar(string usuarioId, string accion, string resultado, int codigoHttp, string detalle)
    {
        EntradaAuditoriaRemota entrada = new(
            _reloj.GetUtcNow(), Limpiar(usuarioId, 64), Limpiar(accion, 40), Limpiar(resultado, 12), codigoHttp, Limpiar(detalle, LongitudMaximaDetalle));

        _entradas.Enqueue(entrada);
        while (_entradas.Count > Capacidad && _entradas.TryDequeue(out _))
        {
        }

        _logger?.LogInformation(
            "Auditoria remota: usuario {Usuario} accion {Accion} resultado {Resultado} codigo {Codigo} detalle {Detalle}",
            entrada.UsuarioId, entrada.Accion, entrada.Resultado, entrada.CodigoHttp, entrada.Detalle);
    }

    /// <inheritdoc />
    public IReadOnlyList<EntradaAuditoriaRemota> Ultimas(int maximo = 100)
    {
        return _entradas.Reverse().Take(Math.Clamp(maximo, 1, Capacidad)).ToList();
    }

    /// <summary>Quita saltos de linea y caracteres de control y acorta el texto.</summary>
    /// <param name="texto">Texto original.</param>
    /// <param name="maximo">Longitud maxima.</param>
    /// <returns>Texto limpio.</returns>
    public static string Limpiar(string? texto, int maximo)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        char[] limpio = texto.Select(c => char.IsControl(c) ? ' ' : c).ToArray();
        string resultado = new string(limpio).Trim();
        return resultado.Length <= maximo ? resultado : resultado[..maximo];
    }
}

/// <summary>
/// Limitador de comandos remotos: como mucho 20 por segundo por usuario (ventana deslizante).
/// </summary>
public sealed class LimitadorComandosRemotos
{
    private readonly TimeProvider _reloj;
    private readonly int _maximoPorSegundo;
    private readonly ConcurrentDictionary<string, Queue<long>> _ventanas = new(StringComparer.Ordinal);

    /// <summary>Crea el limitador.</summary>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    /// <param name="maximoPorSegundo">Comandos permitidos por segundo y usuario (20 por defecto).</param>
    public LimitadorComandosRemotos(TimeProvider? reloj = null, int maximoPorSegundo = 20)
    {
        _reloj = reloj ?? TimeProvider.System;
        _maximoPorSegundo = Math.Max(1, maximoPorSegundo);
    }

    /// <summary>Comandos permitidos por segundo y usuario.</summary>
    public int MaximoPorSegundo => _maximoPorSegundo;

    /// <summary>Cuenta un comando y dice si se puede ejecutar.</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <returns>True si esta dentro del limite; false si hay que rechazarlo (429).</returns>
    public bool Permitir(string usuarioId)
    {
        Queue<long> ventana = _ventanas.GetOrAdd(usuarioId ?? string.Empty, _ => new Queue<long>());
        long ahora = _reloj.GetTimestamp();

        lock (ventana)
        {
            while (ventana.Count > 0 && _reloj.GetElapsedTime(ventana.Peek(), ahora) >= TimeSpan.FromSeconds(1))
            {
                ventana.Dequeue();
            }

            if (ventana.Count >= _maximoPorSegundo)
            {
                return false;
            }

            ventana.Enqueue(ahora);
            return true;
        }
    }
}

/// <summary>
/// Usuario propietario de esta estacion (el de la clave de API con la que se conecta el Servicio a la web). Los comandos remotos
/// de cualquier otro usuario se rechazan.
/// </summary>
public sealed class PropietarioEstacion
{
    private string? _usuarioId;

    /// <summary>Crea el propietario (opcionalmente fijado por configuracion).</summary>
    /// <param name="usuarioId">Usuario propietario si ya se conoce.</param>
    /// <param name="fijadoPorConfiguracion">True si viene de la configuracion y la web no puede cambiarlo.</param>
    public PropietarioEstacion(string? usuarioId = null, bool fijadoPorConfiguracion = false)
    {
        _usuarioId = string.IsNullOrWhiteSpace(usuarioId) ? null : usuarioId;
        FijadoPorConfiguracion = fijadoPorConfiguracion && _usuarioId is not null;
    }

    /// <summary>Identificador del propietario (null si todavia no se conoce).</summary>
    public string? UsuarioId => Volatile.Read(ref _usuarioId);

    /// <summary>True si el propietario viene de la configuracion y no se puede cambiar desde la web.</summary>
    public bool FijadoPorConfiguracion { get; }

    /// <summary>
    /// Establece el propietario que comunica la web al conectarse. Si ya esta fijado por configuracion, se ignora.
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <returns>True si se acepto.</returns>
    public bool Establecer(string? usuarioId)
    {
        if (FijadoPorConfiguracion || string.IsNullOrWhiteSpace(usuarioId))
        {
            return false;
        }

        Volatile.Write(ref _usuarioId, usuarioId);
        return true;
    }
}
