using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Packet;

/// <summary>Sentido de una trama en el monitor y el registro.</summary>
public enum SentidoTrama
{
    /// <summary>Oida por radio.</summary>
    Recibida = 0,

    /// <summary>Transmitida por radio.</summary>
    Transmitida = 1
}

/// <summary>Una linea del monitor y del registro rotativo de tramas.</summary>
/// <param name="FechaUtc">Instante UTC.</param>
/// <param name="Sentido">Recibida o transmitida.</param>
/// <param name="Texto">Trama en texto de APRS (TNC2): origen, destino, ruta y contenido.</param>
/// <param name="Detalle">En tramas transmitidas, quien la pidio y por que (auditoria); en recibidas, nota de interpretacion si la hay.</param>
/// <param name="Bytes">Tamano de la trama AX.25.</param>
public sealed record RegistroTrama(DateTime FechaUtc, SentidoTrama Sentido, string Texto, string? Detalle, int Bytes);

/// <summary>Registro de tramas: memoria reciente para el monitor y fichero rotativo exportable.</summary>
public interface IRegistroTramas
{
    /// <summary>Se dispara por cada trama registrada (el hub del monitor se suscribe).</summary>
    event Action<RegistroTrama>? Registrada;

    /// <summary>Registra una trama.</summary>
    /// <param name="registro">Trama.</param>
    void Registrar(RegistroTrama registro);

    /// <summary>Ultimas tramas, de la mas reciente a la mas antigua.</summary>
    /// <param name="maximo">Maximo de tramas.</param>
    /// <returns>Lista.</returns>
    IReadOnlyList<RegistroTrama> Recientes(int maximo);

    /// <summary>Rutas de los ficheros del registro, del mas reciente al mas antiguo.</summary>
    /// <returns>Rutas existentes.</returns>
    IReadOnlyList<string> Ficheros();
}

/// <summary>Emite informacion APRS por radio (siempre a traves de <see cref="IControladorTransmision"/>).</summary>
public interface IEmisorAprs
{
    /// <summary>
    /// Construye una trama UI con el indicativo propio como origen y la transmite.
    /// </summary>
    /// <param name="informacion">Campo de informacion de APRS.</param>
    /// <param name="origen">Quien lo pide.</param>
    /// <param name="motivo">Motivo corto para la auditoria.</param>
    /// <param name="destino">Destino (tocall); null usa el de la baliza.</param>
    /// <param name="ruta">Ruta de repetidores separada por comas; null usa la de la baliza; cadena vacia: sin ruta.</param>
    /// <param name="ssid">Variante propia; null usa la de la baliza.</param>
    /// <param name="reserva">Reserva del que llama, si la tiene.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la transmision.</returns>
    Task<ResultadoTransmision> EnviarAsync(
        string informacion,
        OrigenTransmision origen,
        string motivo,
        string? destino = null,
        string? ruta = null,
        int? ssid = null,
        IReservaTransmision? reserva = null,
        CancellationToken ct = default);
}

/// <summary>Resultado de interpretar un paquete APRS completo.</summary>
/// <param name="Posicion">Posicion (normal, comprimida o Mic-E), si la lleva y es valida.</param>
/// <param name="PosicionInvalida">True si traia una posicion pero fuera de rango o mal formada (se muestra la estacion sin colocarla).</param>
/// <param name="Meteorologia">Meteorologia, si la lleva.</param>
/// <param name="Estado">Estado, si es un informe de estado.</param>
/// <param name="Telemetria">Telemetria, si la lleva.</param>
/// <param name="Mensaje">Mensaje, confirmacion o rechazo, si es un mensaje.</param>
/// <param name="Objeto">Objeto o elemento, si lo es.</param>
/// <param name="EsMicE">True si la posicion venia en formato Mic-E.</param>
public sealed record InterpretacionAprs(
    PosicionAprs? Posicion,
    bool PosicionInvalida,
    MeteorologiaAprs? Meteorologia,
    EstadoAprs? Estado,
    TelemetriaAprs? Telemetria,
    MensajeAprsInterpretado? Mensaje,
    ObjetoAprs? Objeto,
    bool EsMicE)
{
    /// <summary>Interpretacion vacia (formato desconocido: se muestra como texto crudo sin perderlo).</summary>
    public static InterpretacionAprs Vacia { get; } = new(null, false, null, null, null, null, null, false);
}

/// <summary>Interpreta el contenido de un paquete APRS con todos los formatos admitidos. Implementacion en Infraestructura.</summary>
public interface IInterpretePaqueteAprs
{
    /// <summary>Interpreta un paquete.</summary>
    /// <param name="paquete">Paquete a interpretar.</param>
    /// <returns>Interpretacion; nunca lanza por datos invalidos.</returns>
    InterpretacionAprs Interpretar(PaqueteAprs paquete);
}

/// <summary>Mensaje APRS saliente guardado en la bandeja.</summary>
public sealed class MensajeAprsSaliente
{
    /// <summary>Identificador interno.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Numero de seguimiento enviado tras la llave (1 a 99999).</summary>
    public string Numero { get; set; } = "1";

    /// <summary>Destinatario (indicativo con variante o nombre libre).</summary>
    public string Destinatario { get; set; } = string.Empty;

    /// <summary>Texto del mensaje.</summary>
    public string Texto { get; set; } = string.Empty;

    /// <summary>Estado.</summary>
    public EstadoMensajeAprs Estado { get; set; } = EstadoMensajeAprs.Enviando;

    /// <summary>Intentos de transmision ya hechos.</summary>
    public int Intentos { get; set; }

    /// <summary>Instante de creacion (UTC).</summary>
    public DateTime CreadoUtc { get; set; }

    /// <summary>Instante del ultimo intento (UTC).</summary>
    public DateTime? UltimoIntentoUtc { get; set; }

    /// <summary>Instante del proximo reintento (UTC), si esta enviando.</summary>
    public DateTime? ProximoIntentoUtc { get; set; }

    /// <summary>Explicacion del ultimo problema (transmision denegada, rechazo...).</summary>
    public string? Detalle { get; set; }
}

/// <summary>Mensaje APRS recibido, dirigido al usuario o boletin.</summary>
public sealed class MensajeAprsEntrante
{
    /// <summary>Identificador interno.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Instante de llegada (UTC).</summary>
    public DateTime FechaUtc { get; set; }

    /// <summary>Estacion que lo envia.</summary>
    public string Origen { get; set; } = string.Empty;

    /// <summary>Texto.</summary>
    public string Texto { get; set; } = string.Empty;

    /// <summary>Numero de seguimiento recibido, si lo lleva.</summary>
    public string? Numero { get; set; }

    /// <summary>Via por la que llego.</summary>
    public FuentePaquete Fuente { get; set; }

    /// <summary>True si es un boletin (no dirigido al usuario).</summary>
    public bool EsBoletin { get; set; }

    /// <summary>True si el usuario ya lo vio.</summary>
    public bool Leido { get; set; }
}

/// <summary>Contenido persistido de la bandeja de mensajes (<c>mensajes-aprs.json</c>).</summary>
public sealed class ContenidoMensajesAprs
{
    /// <summary>Ultimo numero de seguimiento usado (se persiste para no repetirlo tras reiniciar).</summary>
    public int UltimoNumero { get; set; }

    /// <summary>Mensajes salientes.</summary>
    public List<MensajeAprsSaliente> Salientes { get; set; } = new();

    /// <summary>Mensajes entrantes.</summary>
    public List<MensajeAprsEntrante> Entrantes { get; set; } = new();
}

/// <summary>Almacen de la bandeja de mensajes APRS (JSON local con escritura atomica).</summary>
public interface IAlmacenMensajesAprs
{
    /// <summary>Carga el contenido (vacio si no existe o esta danado).</summary>
    /// <returns>Contenido.</returns>
    ContenidoMensajesAprs Cargar();

    /// <summary>Guarda el contenido de forma atomica.</summary>
    /// <param name="contenido">Contenido a guardar.</param>
    void Guardar(ContenidoMensajesAprs contenido);
}

/// <summary>
/// Conexion con APRS-IS con envio de lineas crudas: la usa el iGate. Amplia <see cref="IServicioAprs"/>.
/// </summary>
public interface IPasarelaAprsIs : IServicioAprs
{
    /// <summary>True si el servidor acepto el login como verificado (necesario para pasar paquetes a Internet).</summary>
    bool? LoginVerificado { get; }

    /// <summary>Envia una linea cruda (<c>ORIGEN&gt;DESTINO,RUTA,qAR,IGATE:contenido</c>) al servidor.</summary>
    /// <param name="linea">Linea sin salto final.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si se envio.</returns>
    Task<bool> EnviarLineaCrudaAsync(string linea, CancellationToken ct = default);
}

/// <summary>Frecuencia de APRS propuesta para una region.</summary>
/// <param name="Nombre">Nombre corto (<c>Europa</c>, <c>Norteamerica</c>...).</param>
/// <param name="Region">Region ITU.</param>
/// <param name="FrecuenciaHz">Frecuencia en hercios.</param>
/// <param name="Nota">Nota para el usuario.</param>
public sealed record PresetFrecuenciaAprs(string Nombre, RegionItu Region, long FrecuenciaHz, string Nota);
