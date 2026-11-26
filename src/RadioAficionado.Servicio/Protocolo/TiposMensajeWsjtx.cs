namespace RadioAficionado.Servicio.Protocolo;

/// <summary>
/// Tipos de mensaje del protocolo UDP de WSJT-X.
/// Referencia: NetworkMessage.hpp de WSJT-X.
/// </summary>
public enum TipoMensajeWsjtx : uint
{
    /// <summary>Heartbeat — emitido periodicamente.</summary>
    Heartbeat = 0,
    /// <summary>Status — estado actual de la operacion.</summary>
    Status = 1,
    /// <summary>Decode — mensaje decodificado.</summary>
    Decode = 2,
    /// <summary>Clear — solicitud de limpiar decodificaciones (recibido).</summary>
    Clear = 3,
    /// <summary>Reply — respuesta a una decodificacion (recibido).</summary>
    Reply = 4,
    /// <summary>QSO Logged — QSO registrado en el logbook.</summary>
    QSOLogged = 5,
    /// <summary>Close — la aplicacion se esta cerrando.</summary>
    Close = 6,
    /// <summary>Replay — solicitud de reenviar decodificaciones.</summary>
    Replay = 7,
    /// <summary>Halt TX — detener transmision (recibido).</summary>
    HaltTx = 8,
    /// <summary>Free Text — texto libre (recibido).</summary>
    FreeText = 9,
    /// <summary>WSPR Decode — spot WSPR decodificado.</summary>
    WSPRDecode = 10,
    /// <summary>Location — ubicacion de la estacion.</summary>
    Location = 11,
    /// <summary>Logged ADIF — QSO en formato ADIF.</summary>
    LoggedADIF = 12,
    /// <summary>Highlight Callsign — resaltar un indicativo (recibido).</summary>
    HighlightCallsign = 13,
    /// <summary>Switch Configuration — cambiar configuracion (recibido).</summary>
    SwitchConfiguration = 14,
    /// <summary>Configure — configuracion actual.</summary>
    Configure = 15,
    /// <summary>Annotation Info — orden de clasificacion para el modo Fox (recibido).</summary>
    AnnotationInfo = 16
}

/// <summary>
/// Magic number del protocolo WSJT-X UDP.
/// </summary>
public static class ProtocoloWsjtx
{
    /// <summary>Magic number: 0xADBCCBDA.</summary>
    public const uint Magic = 0xADBCCBDA;

    /// <summary>Version del esquema por defecto de los serializadores (2: la mas compatible; ver NetworkMessage.hpp).</summary>
    public const uint SchemaVersion = 2;

    /// <summary>Esquema mas bajo que se acepta.</summary>
    public const uint EsquemaMinimo = 2;

    /// <summary>Esquema mas alto que se acepta y se ofrece (3 = Qt 5.4; verificado en NetworkMessage.hpp).</summary>
    public const uint EsquemaMaximo = 3;

    /// <summary>Longitud maxima de un campo de texto aceptado en la entrada.</summary>
    public const int LongitudMaximaTexto = 512;

    /// <summary>Longitud maxima del texto ADIF aceptado en la entrada.</summary>
    public const int LongitudMaximaAdif = 2048;

    /// <summary>Puerto UDP por defecto.</summary>
    public const int PuertoDefecto = 2237;

    /// <summary>Identificador de la aplicacion.</summary>
    public const string IdAplicacion = "RadioAficionado";
}

/// <summary>
/// Mensaje Heartbeat del protocolo WSJT-X.
/// </summary>
/// <param name="Id">Identificador de la aplicacion.</param>
/// <param name="MaxSchemaVersion">Version maxima del esquema soportada.</param>
/// <param name="Version">Version de la aplicacion.</param>
/// <param name="Revision">Revision del codigo.</param>
public sealed record MensajeHeartbeat(
    string Id,
    uint MaxSchemaVersion,
    string Version,
    string Revision);

/// <summary>
/// Mensaje Status del protocolo WSJT-X.
/// </summary>
public sealed record MensajeStatus(
    string Id,
    ulong FrecuenciaDialHz,
    string Modo,
    string DxCall,
    string Report,
    string TxMode,
    bool TxEnabled,
    bool Transmitting,
    bool Decoding,
    uint RxDF,
    uint TxDF,
    string DeCall,
    string DeGrid,
    string DxGrid,
    bool TxWatchdog,
    string SubMode,
    bool FastMode,
    byte SpecialOperationMode,
    uint FrequencyTolerance,
    uint TRPeriod,
    string ConfigurationName,
    string TxMessage = "");

/// <summary>
/// Mensaje Decode del protocolo WSJT-X.
/// </summary>
public sealed record MensajeDecode(
    string Id,
    bool New,
    uint TimeMs,
    int Snr,
    double DeltaTime,
    uint DeltaFrequency,
    string Mode,
    string Message,
    bool LowConfidence,
    bool OffAir);

/// <summary>
/// Mensaje QSO Logged del protocolo WSJT-X.
/// </summary>
public sealed record MensajeQsoLogged(
    string Id,
    DateTime DateTimeOff,
    string DxCall,
    string DxGrid,
    ulong TxFrequencyHz,
    string Mode,
    string ReportSent,
    string ReportReceived,
    string TxPower,
    string Comments,
    string Name,
    DateTime DateTimeOn,
    string OperatorCall,
    string MyCall,
    string MyGrid,
    string ExchangeSent = "",
    string ExchangeReceived = "",
    string PropagationMode = "");

/// <summary>Mensaje Clear. Window solo se envia de servidor a cliente (0 actividad de banda, 1 frecuencia de RX, 2 ambas).</summary>
public sealed record MensajeClear(string Id, byte Window = 0);

/// <summary>Mensaje Reply: iniciar un QSO respondiendo a una decodificacion previa.</summary>
public sealed record MensajeReply(
    string Id,
    uint TimeMs,
    int Snr,
    double DeltaTime,
    uint DeltaFrequency,
    string Mode,
    string Message,
    bool LowConfidence,
    byte Modifiers);

/// <summary>Mensaje Close.</summary>
public sealed record MensajeClose(string Id);

/// <summary>Mensaje Replay.</summary>
public sealed record MensajeReplay(string Id);

/// <summary>Mensaje HaltTx.</summary>
public sealed record MensajeHaltTx(string Id, bool AutoTxOnly);

/// <summary>Mensaje FreeText.</summary>
public sealed record MensajeFreeText(string Id, string Text, bool Send);

/// <summary>Mensaje WSPRDecode.</summary>
public sealed record MensajeWsprDecode(
    string Id,
    bool New,
    uint TimeMs,
    int Snr,
    double DeltaTime,
    ulong FrequencyHz,
    int Drift,
    string Callsign,
    string Grid,
    int PowerDbm,
    bool OffAir);

/// <summary>Mensaje Location.</summary>
public sealed record MensajeLocation(string Id, string Location);

/// <summary>Mensaje LoggedADIF.</summary>
public sealed record MensajeLoggedAdif(string Id, string Adif);

/// <summary>Color Qt (QColor) simplificado: invalido o RGB de 8 bits.</summary>
/// <param name="Valido">False si el cliente envio un color invalido (cancela el resaltado).</param>
/// <param name="Rojo">Componente roja (0 a 255).</param>
/// <param name="Verde">Componente verde (0 a 255).</param>
/// <param name="Azul">Componente azul (0 a 255).</param>
public sealed record ColorQt(bool Valido, byte Rojo, byte Verde, byte Azul)
{
    /// <summary>Color invalido.</summary>
    public static ColorQt Invalido { get; } = new(false, 0, 0, 0);
}

/// <summary>Mensaje HighlightCallsign.</summary>
public sealed record MensajeHighlightCallsign(string Id, string Callsign, ColorQt Fondo, ColorQt Texto, bool HighlightLast);

/// <summary>Mensaje SwitchConfiguration.</summary>
public sealed record MensajeSwitchConfiguration(string Id, string ConfigurationName);

/// <summary>Mensaje Configure.</summary>
public sealed record MensajeConfigure(
    string Id,
    string Mode,
    uint FrequencyTolerance,
    string SubMode,
    bool FastMode,
    uint TrPeriod,
    uint RxDf,
    string DxCall,
    string DxGrid,
    bool GenerateMessages);

/// <summary>Mensaje AnnotationInfo.</summary>
public sealed record MensajeAnnotationInfo(string Id, string DxCall, bool SortOrderProvided, uint SortOrder);
