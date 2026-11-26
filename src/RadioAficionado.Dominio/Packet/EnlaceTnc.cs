using System.Text.Json.Serialization;

namespace RadioAficionado.Dominio.Packet;

/// <summary>Tipo de conexion con el TNC (en JSON se escribe como texto: <c>KissTcp</c>, <c>KissSerie</c> o <c>Agw</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TipoEnlaceTnc
{
    /// <summary>KISS por TCP (por ejemplo Direwolf en el puerto 8001).</summary>
    KissTcp = 0,

    /// <summary>KISS por puerto serie (TNC fisico).</summary>
    KissSerie = 1,

    /// <summary>AGW por TCP (por ejemplo Direwolf en el puerto 8000).</summary>
    Agw = 2
}

/// <summary>Estado del enlace con el TNC.</summary>
public enum EstadoEnlaceTnc
{
    /// <summary>Sin conexion y sin intento en curso.</summary>
    Desconectado = 0,

    /// <summary>Conectando por primera vez.</summary>
    Conectando = 1,

    /// <summary>Conectado: llegan y salen tramas.</summary>
    Conectado = 2,

    /// <summary>Se perdio la conexion y se reintenta con espera creciente.</summary>
    Reconectando = 3,

    /// <summary>Se dejo de reintentar (disyuntor abierto o causa que no se arregla sola, como un puerto serie ocupado).</summary>
    Fallido = 4
}

/// <summary>Causa por la que el enlace no conecta, para explicarla y recomendar una accion.</summary>
public enum CausaFalloTnc
{
    /// <summary>Sin fallo.</summary>
    Ninguna = 0,

    /// <summary>Nadie escucha en la direccion y puerto indicados (el TNC o Direwolf no esta en marcha).</summary>
    ConexionRechazada = 1,

    /// <summary>La direccion no se resuelve.</summary>
    DireccionInvalida = 2,

    /// <summary>El puerto serie esta abierto por otro programa.</summary>
    PuertoSerieOcupado = 3,

    /// <summary>El puerto serie no existe.</summary>
    PuertoSerieInexistente = 4,

    /// <summary>Se agoto el tiempo sin respuesta del TNC.</summary>
    SinRespuesta = 5,

    /// <summary>Se perdio la conexion estando conectado.</summary>
    ConexionPerdida = 6,

    /// <summary>Se alcanzo el limite de reintentos seguidos.</summary>
    LimiteDeReintentos = 7,

    /// <summary>Otro error.</summary>
    Otra = 8
}

/// <summary>
/// Configuracion del enlace con el TNC. Valores por defecto: Direwolf local con KISS por TCP.
/// </summary>
public sealed record ConfiguracionTnc
{
    /// <summary>Tipo de conexion.</summary>
    public TipoEnlaceTnc Tipo { get; init; } = TipoEnlaceTnc.KissTcp;

    /// <summary>Direccion del TNC por red.</summary>
    public string Host { get; init; } = "127.0.0.1";

    /// <summary>Puerto TCP (8001 KISS y 8000 AGW en Direwolf por defecto).</summary>
    public int Puerto { get; init; } = 8001;

    /// <summary>Nombre del puerto serie (COM3, /dev/ttyUSB0) del TNC fisico.</summary>
    public string PuertoSerie { get; init; } = string.Empty;

    /// <summary>Velocidad del puerto serie.</summary>
    public int Baudios { get; init; } = 9600;

    /// <summary>Puerto KISS del TNC (0 a 15, nibble alto del primer byte).</summary>
    public int PuertoKiss { get; init; }

    /// <summary>Puerto (canal) del TNC en AGW, 0 a 255.</summary>
    public int PuertoAgw { get; init; }

    /// <summary>True para reconectar solo tras una caida.</summary>
    public bool Reconectar { get; init; } = true;

    /// <summary>Primera espera de reconexion en segundos (se duplica en cada intento: 1, 2, 4, 8...).</summary>
    public int EsperaInicialSegundos { get; init; } = 1;

    /// <summary>Tope de la espera entre reintentos en segundos (15 por defecto: asi se reconecta o se avisa en menos de 30 s).</summary>
    public int EsperaMaximaSegundos { get; init; } = 15;

    /// <summary>Intentos seguidos fallidos tras los cuales se abre el disyuntor y se avisa (el usuario puede reintentar a mano).</summary>
    public int MaximoIntentosSeguidos { get; init; } = 8;

    /// <summary>Tamano maximo de trama aceptada en bytes (las mayores se descartan y se cuentan).</summary>
    public int MaximoBytesTrama { get; init; } = 1024;

    /// <summary>Maximo de tramas por segundo aceptadas en la entrada (las sobrantes se descartan y se cuentan).</summary>
    public int MaximoTramasPorSegundo { get; init; } = 50;

    /// <summary>Tiempo maximo de espera de la conexion o de la respuesta del TNC en segundos.</summary>
    public int TiempoEsperaSegundos { get; init; } = 5;
}

/// <summary>Contadores del enlace con el TNC.</summary>
/// <param name="TramasRecibidas">Tramas validas entregadas.</param>
/// <param name="TramasEnviadas">Tramas enviadas al TNC.</param>
/// <param name="TramasDescartadasTamano">Tramas descartadas por superar el tamano maximo.</param>
/// <param name="TramasDescartadasFrecuencia">Tramas descartadas por superar el limite por segundo.</param>
/// <param name="TramasDescartadasInvalidas">Tramas truncadas o con campos invalidos.</param>
/// <param name="Reconexiones">Reconexiones logradas.</param>
public sealed record EstadisticasEnlace(
    long TramasRecibidas,
    long TramasEnviadas,
    long TramasDescartadasTamano,
    long TramasDescartadasFrecuencia,
    long TramasDescartadasInvalidas,
    long Reconexiones);

/// <summary>
/// Enlace con un TNC (KISS por TCP o serie, o AGW): entrega las tramas AX.25 que oye y envia las que se le piden.
/// </summary>
/// <remarks>
/// <para><b>Para que sirve:</b> abstrae el transporte (ver <see cref="TipoEnlaceTnc"/>). Lo usa el APRS por radio y, en PRP futuros, el correo por
/// packet (winlink), las emergencias y el TNC Bluetooth del movil. Dueno del contrato: <c>prp-packet-kiss-direwolf</c>.</para>
/// <para><b>Contrato:</b> las tramas entregadas son AX.25 crudas, sin el encuadre KISS ni la cabecera AGW. El enlace reconecta solo con
/// espera creciente y tope. Si la entrada supera el tamano o la frecuencia configurados, descarta y cuenta. No transmite nada por si mismo:
/// quien quiera transmitir debe pasar por <c>IControladorTransmision</c>.</para>
/// <para><b>Implementaciones:</b> <c>ClienteKissTcp</c> y <c>ClienteAgw</c> (Infraestructura), <c>ClienteKissSerie</c> (Nativo.Packet).</para>
/// </remarks>
public interface IEnlaceTnc : IAsyncDisposable
{
    /// <summary>Estado actual del enlace.</summary>
    EstadoEnlaceTnc Estado { get; }

    /// <summary>Causa del ultimo fallo.</summary>
    CausaFalloTnc UltimaCausa { get; }

    /// <summary>Detalle tecnico del ultimo fallo (sin datos sensibles).</summary>
    string? UltimoDetalle { get; }

    /// <summary>Configuracion con la que se conecto (null si nunca se conecto).</summary>
    ConfiguracionTnc? Configuracion { get; }

    /// <summary>Contadores acumulados.</summary>
    EstadisticasEnlace Estadisticas { get; }

    /// <summary>Se dispara al cambiar el estado.</summary>
    event Action<EstadoEnlaceTnc>? EstadoCambiado;

    /// <summary>Se dispara por cada trama AX.25 cruda oida por radio.</summary>
    event Action<byte[]>? TramaRecibida;

    /// <summary>
    /// Conecta con el TNC. Si falla y la reconexion esta activa, sigue reintentando en segundo plano y devuelve false.
    /// </summary>
    /// <param name="configuracion">Configuracion del enlace.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si quedo conectado en el primer intento.</returns>
    Task<bool> ConectarAsync(ConfiguracionTnc configuracion, CancellationToken ct = default);

    /// <summary>Cierra la conexion y detiene los reintentos.</summary>
    Task DesconectarAsync();

    /// <summary>
    /// Entrega una trama AX.25 cruda al TNC para que la transmita. NO comprueba permisos: eso lo hace <c>IControladorTransmision</c>.
    /// </summary>
    /// <param name="trama">Trama AX.25 sin encuadre.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si se entrego al TNC.</returns>
    Task<bool> EnviarTramaAsync(byte[] trama, CancellationToken ct = default);
}
