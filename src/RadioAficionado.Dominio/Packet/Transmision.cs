using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Packet;

/// <summary>Quien pide transmitir. Baliza, digipeater e iGate se pausan cuando otra funcion tiene la reserva.</summary>
public enum OrigenTransmision
{
    /// <summary>Baliza periodica propia.</summary>
    Baliza = 0,

    /// <summary>Retransmision del digipeater.</summary>
    Digipeater = 1,

    /// <summary>Respuesta del iGate (de Internet a radio).</summary>
    Igate = 2,

    /// <summary>Mensaje APRS del usuario (envio o reintento).</summary>
    Mensaje = 3,

    /// <summary>Accion manual del usuario (posicion, objeto, trama).</summary>
    Manual = 4,

    /// <summary>Otra funcion de la app que tiene una reserva de transmision (correo por packet, emergencias).</summary>
    Reserva = 5
}

/// <summary>Motivo por el que no se transmitio.</summary>
public enum MotivoDenegacionTransmision
{
    /// <summary>Se transmitio.</summary>
    Ninguno = 0,

    /// <summary>La transmision esta desactivada (la app solo escucha).</summary>
    Desactivada = 1,

    /// <summary>Falta aceptar el aviso legal de la region.</summary>
    SinAvisoLegal = 2,

    /// <summary>El indicativo propio no esta configurado.</summary>
    SinIndicativo = 3,

    /// <summary>La frecuencia del radio esta fuera del plan de bandas de packet y el usuario no lo confirmo.</summary>
    FueraDeBanda = 4,

    /// <summary>Otra funcion tiene reservada la transmision (se indica el propietario).</summary>
    Reservada = 5,

    /// <summary>El PTT lo tiene otro cliente.</summary>
    PttOcupado = 6,

    /// <summary>No hay enlace con el TNC.</summary>
    SinEnlace = 7,

    /// <summary>El modo bloqueo del PTT esta activo.</summary>
    PttBloqueado = 8,

    /// <summary>Se supero el limite de tramas por minuto.</summary>
    LimiteDeTasa = 9,

    /// <summary>El TNC no acepto la trama o fallo el PTT.</summary>
    Error = 10,

    /// <summary>La trama es invalida (vacia o demasiado grande).</summary>
    TramaInvalida = 11
}

/// <summary>Resultado de pedir una transmision.</summary>
/// <param name="Transmitida">True si la trama se entrego al TNC.</param>
/// <param name="Motivo">Motivo de la denegacion (Ninguno si se transmitio).</param>
/// <param name="Detalle">Explicacion para el usuario (como habilitarlo o que corregir).</param>
/// <param name="Propietario">Propietario de la reserva, si el motivo es <see cref="MotivoDenegacionTransmision.Reservada"/>.</param>
public sealed record ResultadoTransmision(bool Transmitida, MotivoDenegacionTransmision Motivo, string? Detalle = null, string? Propietario = null)
{
    /// <summary>Codigo del contrato de errores de la API.</summary>
    public int CodigoHttp => Motivo switch
    {
        MotivoDenegacionTransmision.Ninguno => 200,
        MotivoDenegacionTransmision.Desactivada or MotivoDenegacionTransmision.SinAvisoLegal or MotivoDenegacionTransmision.SinIndicativo
            or MotivoDenegacionTransmision.FueraDeBanda or MotivoDenegacionTransmision.PttBloqueado => 403,
        MotivoDenegacionTransmision.Reservada or MotivoDenegacionTransmision.PttOcupado => 409,
        MotivoDenegacionTransmision.SinEnlace => 503,
        MotivoDenegacionTransmision.LimiteDeTasa => 429,
        MotivoDenegacionTransmision.TramaInvalida => 400,
        _ => 500
    };
}

/// <summary>
/// Solicitud de transmision de una trama AX.25 ya codificada.
/// </summary>
/// <param name="Trama">Trama AX.25 cruda.</param>
/// <param name="Origen">Quien la pide.</param>
/// <param name="Texto">Forma de texto (TNC2) para el registro y el monitor.</param>
/// <param name="Motivo">Texto corto de por que se transmite (para la auditoria).</param>
public sealed record SolicitudTransmision(byte[] Trama, OrigenTransmision Origen, string Texto, string Motivo);

/// <summary>Reserva de la transmision para una funcion de la app. Se libera al desechar o al agotarse su tiempo maximo.</summary>
public interface IReservaTransmision : IDisposable
{
    /// <summary>Nombre del propietario (por ejemplo <c>winlink</c>).</summary>
    string Propietario { get; }

    /// <summary>Instante (UTC) en que la reserva caduca sola.</summary>
    DateTime CaducaUtc { get; }

    /// <summary>True mientras la reserva sigue vigente.</summary>
    bool Vigente { get; }
}

/// <summary>Estado publico de la transmision para la pantalla.</summary>
/// <param name="Activada">Si el usuario activo la transmision.</param>
/// <param name="AvisoLegalAceptado">Si acepto el aviso.</param>
/// <param name="PropietarioReserva">Quien tiene la reserva, si la hay.</param>
/// <param name="TramasUltimoMinuto">Tramas transmitidas en el ultimo minuto.</param>
/// <param name="EstaPttActivo">True si la app esta transmitiendo ahora.</param>
public sealed record EstadoTransmision(bool Activada, bool AvisoLegalAceptado, string? PropietarioReserva, int TramasUltimoMinuto, bool EstaPttActivo);

/// <summary>
/// Controlador unico de la transmision de packet y APRS: activacion expresa, aviso legal, plan de bandas, reserva para otras funciones,
/// PTT por el coordinador unico (<c>ICoordinadorPtt</c>) y registro auditado. Dueno del contrato <see cref="IReservaTransmision"/>:
/// <c>prp-packet-kiss-direwolf</c>.
/// </summary>
public interface IControladorTransmision
{
    /// <summary>Estado actual.</summary>
    EstadoTransmision Estado { get; }

    /// <summary>Se dispara cuando cambia el estado (reserva, activacion).</summary>
    event Action? EstadoCambiado;

    /// <summary>
    /// Reserva la transmision para una funcion de la app. Mientras dure, la baliza, el digipeater y las respuestas del iGate quedan en pausa.
    /// Si dos funciones piden a la vez, solo se concede a una.
    /// </summary>
    /// <param name="propietario">Nombre de quien reserva.</param>
    /// <param name="duracionMaxima">Tiempo maximo de la reserva (se libera sola).</param>
    /// <param name="ocupadoPor">Si se deniega, quien la tiene.</param>
    /// <returns>La reserva, o null si ya esta ocupada.</returns>
    IReservaTransmision? Reservar(string propietario, TimeSpan duracionMaxima, out string? ocupadoPor);

    /// <summary>
    /// Transmite una trama si todas las condiciones se cumplen (activada, aviso legal, indicativo, banda, reserva, PTT).
    /// </summary>
    /// <param name="solicitud">Solicitud.</param>
    /// <param name="reserva">Reserva del que llama (para <see cref="OrigenTransmision.Reserva"/>); null en el resto.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado, con el motivo si no se transmitio.</returns>
    Task<ResultadoTransmision> TransmitirAsync(SolicitudTransmision solicitud, IReservaTransmision? reserva = null, CancellationToken ct = default);

    /// <summary>
    /// Comprueba, sin transmitir, si una solicitud de ese origen se permitiria ahora (lo usan la baliza, el digipeater y el iGate para pausarse).
    /// </summary>
    /// <param name="origen">Origen.</param>
    /// <param name="reserva">Reserva del que pregunta, si la tiene.</param>
    /// <returns>Resultado de la comprobacion (Transmitida = true si se permitiria).</returns>
    ResultadoTransmision Comprobar(OrigenTransmision origen, IReservaTransmision? reserva = null);
}

/// <summary>
/// Datos de la estacion que necesita el controlador de transmision (los aporta el Servicio a partir de la configuracion y del radio).
/// </summary>
public interface IProveedorEstacionPacket
{
    /// <summary>Indicativo propio (vacio si no esta configurado).</summary>
    string Indicativo { get; }

    /// <summary>Region ITU de la estacion.</summary>
    RegionItu Region { get; }

    /// <summary>Nivel de licencia de la estacion (para el plan de bandas).</summary>
    NivelLicencia Nivel { get; }

    /// <summary>Potencia maxima de la estacion en vatios.</summary>
    double PotenciaMaximaVatios { get; }

    /// <summary>Latitud de la estacion en grados, si se conoce.</summary>
    double? Latitud { get; }

    /// <summary>Longitud de la estacion en grados, si se conoce.</summary>
    double? Longitud { get; }

    /// <summary>Frecuencia actual del radio en hercios, si hay radio conectado.</summary>
    long? FrecuenciaRadioHz { get; }
}

/// <summary>Estado de un mensaje APRS saliente.</summary>
public enum EstadoMensajeAprs
{
    /// <summary>Enviado, a la espera de confirmacion (con reintentos programados).</summary>
    Enviando = 0,

    /// <summary>Confirmado por el destinatario.</summary>
    Confirmado = 1,

    /// <summary>Se agotaron los intentos sin confirmacion.</summary>
    SinConfirmar = 2,

    /// <summary>El destinatario lo rechazo.</summary>
    Rechazado = 3,

    /// <summary>El usuario lo cancelo.</summary>
    Cancelado = 4,

    /// <summary>No se pudo transmitir (por ejemplo, transmision desactivada); no cuenta como intento.</summary>
    NoTransmitido = 5
}

/// <summary>Estado de un proceso de TNC gestionado (Direwolf).</summary>
public enum EstadoProcesoTnc
{
    /// <summary>No esta en marcha.</summary>
    Detenido = 0,

    /// <summary>Arrancando.</summary>
    Iniciando = 1,

    /// <summary>En marcha.</summary>
    EnMarcha = 2,

    /// <summary>Cayo en bucle y se detuvieron los reinicios.</summary>
    DetenidoPorBucle = 3,

    /// <summary>La ruta no es un ejecutable valido.</summary>
    RutaInvalida = 4
}

/// <summary>Resultado de iniciar o detener un TNC gestionado.</summary>
/// <param name="Estado">Estado resultante.</param>
/// <param name="Codigo">Codigo estable (para i18n): <c>ok</c>, <c>ruta_vacia</c>, <c>ruta_inexistente</c>, <c>ruta_no_ejecutable</c>, <c>ya_en_marcha</c>, <c>error</c>.</param>
/// <param name="Detalle">Detalle tecnico.</param>
public sealed record ResultadoProcesoTnc(EstadoProcesoTnc Estado, string Codigo, string? Detalle = null);

/// <summary>
/// Gestor de un TNC por software como proceso externo (Direwolf). No lo incluye ni lo descarga.
/// </summary>
public interface IGestorProcesoTnc : IAsyncDisposable
{
    /// <summary>Estado del proceso.</summary>
    EstadoProcesoTnc Estado { get; }

    /// <summary>Ultimas lineas de salida del proceso (para mostrarlas).</summary>
    IReadOnlyList<string> SalidaReciente { get; }

    /// <summary>Se dispara al cambiar el estado.</summary>
    event Action<EstadoProcesoTnc>? EstadoCambiado;

    /// <summary>Inicia el proceso con la configuracion indicada.</summary>
    /// <param name="configuracion">Ajustes de Direwolf.</param>
    /// <param name="indicativo">Indicativo propio para la configuracion generada.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoProcesoTnc> IniciarAsync(ConfiguracionDirewolf configuracion, string indicativo, CancellationToken ct = default);

    /// <summary>Detiene el proceso.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task DetenerAsync(CancellationToken ct = default);
}
