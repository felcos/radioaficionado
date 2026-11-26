using System.Text;

namespace RadioAficionado.Servicio.Protocolo;

/// <summary>
/// Serializa mensajes al formato binario QDataStream del protocolo WSJT-X UDP.
/// Big-endian. Strings: uint32 length + UTF-8 bytes (0xFFFFFFFF = null).
/// Referencia: NetworkMessage.hpp de WSJT-X.
/// </summary>
public sealed class EscritorMensajeWsjtx
{
    private readonly MemoryStream _stream;
    private readonly BinaryWriter _writer;
    private readonly uint _esquema;

    /// <summary>
    /// Crea un nuevo escritor de mensajes WSJT-X con el esquema por defecto.
    /// </summary>
    public EscritorMensajeWsjtx()
        : this(ProtocoloWsjtx.SchemaVersion)
    {
    }

    /// <summary>
    /// Crea un nuevo escritor de mensajes WSJT-X con el esquema negociado.
    /// </summary>
    /// <param name="esquema">Numero de esquema de la cabecera (2 o 3).</param>
    public EscritorMensajeWsjtx(uint esquema)
    {
        _stream = new MemoryStream();
        _writer = new BinaryWriter(_stream);
        _esquema = Math.Clamp(esquema, ProtocoloWsjtx.EsquemaMinimo, ProtocoloWsjtx.EsquemaMaximo);
    }

    /// <summary>Escribe el header del mensaje (magic + schema + tipo).</summary>
    public void EscribirHeader(TipoMensajeWsjtx tipo)
    {
        EscribirUInt32(ProtocoloWsjtx.Magic);
        EscribirUInt32(_esquema);
        EscribirUInt32((uint)tipo);
    }

    /// <summary>Escribe un uint32 big-endian.</summary>
    public void EscribirUInt32(uint valor)
    {
        byte[] bytes = BitConverter.GetBytes(valor);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(bytes);
        }
        _writer.Write(bytes);
    }

    /// <summary>Escribe un int32 big-endian.</summary>
    public void EscribirInt32(int valor)
    {
        byte[] bytes = BitConverter.GetBytes(valor);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(bytes);
        }
        _writer.Write(bytes);
    }

    /// <summary>Escribe un uint64 big-endian.</summary>
    public void EscribirUInt64(ulong valor)
    {
        byte[] bytes = BitConverter.GetBytes(valor);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(bytes);
        }
        _writer.Write(bytes);
    }

    /// <summary>Escribe un double big-endian (IEEE 754).</summary>
    public void EscribirDouble(double valor)
    {
        byte[] bytes = BitConverter.GetBytes(valor);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(bytes);
        }
        _writer.Write(bytes);
    }

    /// <summary>Escribe un bool como byte.</summary>
    public void EscribirBool(bool valor)
    {
        _writer.Write(valor ? (byte)1 : (byte)0);
    }

    /// <summary>Escribe un byte.</summary>
    public void EscribirByte(byte valor)
    {
        _writer.Write(valor);
    }

    /// <summary>Escribe un string QDataStream (uint32 length + UTF-8 bytes, 0xFFFFFFFF = null).</summary>
    public void EscribirString(string? valor)
    {
        if (valor is null)
        {
            EscribirUInt32(0xFFFFFFFF);
            return;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(valor);
        EscribirUInt32((uint)utf8.Length);
        _writer.Write(utf8);
    }

    /// <summary>Escribe un DateTime como QDateTime (date + time + timespec).</summary>
    public void EscribirDateTime(DateTime valor)
    {
        // QDate: Julian Day Number como int64
        // QTime: milliseconds since midnight como uint32
        // Timespec: 1 = UTC

        if (valor.Kind == DateTimeKind.Local)
        {
            valor = valor.ToUniversalTime();
        }

        long julianDay = CalcularDiaJuliano(valor);
        EscribirUInt64((ulong)julianDay);

        uint msDesdeMedianoche = (uint)(valor.Hour * 3600000 + valor.Minute * 60000 +
            valor.Second * 1000 + valor.Millisecond);
        EscribirUInt32(msDesdeMedianoche);
        EscribirByte(1); // UTC
    }

    /// <summary>Obtiene los bytes serializados.</summary>
    public byte[] ObtenerBytes()
    {
        _writer.Flush();
        return _stream.ToArray();
    }

    // ================================================================
    // MENSAJES COMPLETOS
    // ================================================================

    /// <summary>Serializa un mensaje Heartbeat.</summary>
    public static byte[] SerializarHeartbeat(MensajeHeartbeat heartbeat, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.Heartbeat);
        escritor.EscribirString(heartbeat.Id);
        escritor.EscribirUInt32(heartbeat.MaxSchemaVersion);
        escritor.EscribirString(heartbeat.Version);
        escritor.EscribirString(heartbeat.Revision);
        return escritor.ObtenerBytes();
    }

    /// <summary>Serializa un mensaje Status.</summary>
    public static byte[] SerializarStatus(MensajeStatus status, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.Status);
        escritor.EscribirString(status.Id);
        escritor.EscribirUInt64(status.FrecuenciaDialHz);
        escritor.EscribirString(status.Modo);
        escritor.EscribirString(status.DxCall);
        escritor.EscribirString(status.Report);
        escritor.EscribirString(status.TxMode);
        escritor.EscribirBool(status.TxEnabled);
        escritor.EscribirBool(status.Transmitting);
        escritor.EscribirBool(status.Decoding);
        escritor.EscribirUInt32(status.RxDF);
        escritor.EscribirUInt32(status.TxDF);
        escritor.EscribirString(status.DeCall);
        escritor.EscribirString(status.DeGrid);
        escritor.EscribirString(status.DxGrid);
        escritor.EscribirBool(status.TxWatchdog);
        escritor.EscribirString(status.SubMode);
        escritor.EscribirBool(status.FastMode);
        escritor.EscribirByte(status.SpecialOperationMode);
        escritor.EscribirUInt32(status.FrequencyTolerance);
        escritor.EscribirUInt32(status.TRPeriod);
        escritor.EscribirString(status.ConfigurationName);
        escritor.EscribirString(status.TxMessage);
        return escritor.ObtenerBytes();
    }

    /// <summary>Serializa un mensaje Decode.</summary>
    public static byte[] SerializarDecode(MensajeDecode decode, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.Decode);
        escritor.EscribirString(decode.Id);
        escritor.EscribirBool(decode.New);
        escritor.EscribirUInt32(decode.TimeMs);
        escritor.EscribirInt32(decode.Snr);
        escritor.EscribirDouble(decode.DeltaTime);
        escritor.EscribirUInt32(decode.DeltaFrequency);
        escritor.EscribirString(decode.Mode);
        escritor.EscribirString(decode.Message);
        escritor.EscribirBool(decode.LowConfidence);
        escritor.EscribirBool(decode.OffAir);
        return escritor.ObtenerBytes();
    }

    /// <summary>Serializa un mensaje QSO Logged.</summary>
    public static byte[] SerializarQsoLogged(MensajeQsoLogged qso, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.QSOLogged);
        escritor.EscribirString(qso.Id);
        escritor.EscribirDateTime(qso.DateTimeOff);
        escritor.EscribirString(qso.DxCall);
        escritor.EscribirString(qso.DxGrid);
        escritor.EscribirUInt64(qso.TxFrequencyHz);
        escritor.EscribirString(qso.Mode);
        escritor.EscribirString(qso.ReportSent);
        escritor.EscribirString(qso.ReportReceived);
        escritor.EscribirString(qso.TxPower);
        escritor.EscribirString(qso.Comments);
        escritor.EscribirString(qso.Name);
        escritor.EscribirDateTime(qso.DateTimeOn);
        escritor.EscribirString(qso.OperatorCall);
        escritor.EscribirString(qso.MyCall);
        escritor.EscribirString(qso.MyGrid);
        escritor.EscribirString(qso.ExchangeSent);
        escritor.EscribirString(qso.ExchangeReceived);
        escritor.EscribirString(qso.PropagationMode);
        return escritor.ObtenerBytes();
    }

    /// <summary>Serializa un string ADIF como mensaje LoggedADIF.</summary>
    public static byte[] SerializarAdif(string id, string adif, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.LoggedADIF);
        escritor.EscribirString(id);
        escritor.EscribirString(adif);
        return escritor.ObtenerBytes();
    }


    /// <summary>Escribe un QColor de Qt 5 (spec quint8 + 5 quint16: alfa, rojo, verde, azul y relleno).</summary>
    public void EscribirColor(ColorQt color)
    {
        EscribirByte(color.Valido ? (byte)1 : (byte)0);
        EscribirUInt16(color.Valido ? (ushort)0xFFFF : (ushort)0);
        EscribirUInt16(color.Valido ? (ushort)(color.Rojo * 257) : (ushort)0);
        EscribirUInt16(color.Valido ? (ushort)(color.Verde * 257) : (ushort)0);
        EscribirUInt16(color.Valido ? (ushort)(color.Azul * 257) : (ushort)0);
        EscribirUInt16(0);
    }

    /// <summary>Escribe un uint16 big-endian.</summary>
    public void EscribirUInt16(ushort valor)
    {
        _writer.Write((byte)(valor >> 8));
        _writer.Write((byte)(valor & 0xFF));
    }

    /// <summary>Serializa un mensaje Clear.</summary>
    public static byte[] SerializarClear(MensajeClear mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.Clear);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirByte(mensaje.Window);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje Reply.</summary>
    public static byte[] SerializarReply(MensajeReply mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.Reply);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirUInt32(mensaje.TimeMs);
        escritor.EscribirInt32(mensaje.Snr);
        escritor.EscribirDouble(mensaje.DeltaTime);
        escritor.EscribirUInt32(mensaje.DeltaFrequency);
        escritor.EscribirString(mensaje.Mode);
        escritor.EscribirString(mensaje.Message);
        escritor.EscribirBool(mensaje.LowConfidence);
        escritor.EscribirByte(mensaje.Modifiers);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje Close.</summary>
    public static byte[] SerializarClose(MensajeClose mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.Close);
        escritor.EscribirString(mensaje.Id);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje Replay.</summary>
    public static byte[] SerializarReplay(MensajeReplay mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.Replay);
        escritor.EscribirString(mensaje.Id);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje HaltTx.</summary>
    public static byte[] SerializarHaltTx(MensajeHaltTx mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.HaltTx);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirBool(mensaje.AutoTxOnly);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje FreeText.</summary>
    public static byte[] SerializarFreeText(MensajeFreeText mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.FreeText);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirString(mensaje.Text);
        escritor.EscribirBool(mensaje.Send);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje WsprDecode.</summary>
    public static byte[] SerializarWsprDecode(MensajeWsprDecode mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.WSPRDecode);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirBool(mensaje.New);
        escritor.EscribirUInt32(mensaje.TimeMs);
        escritor.EscribirInt32(mensaje.Snr);
        escritor.EscribirDouble(mensaje.DeltaTime);
        escritor.EscribirUInt64(mensaje.FrequencyHz);
        escritor.EscribirInt32(mensaje.Drift);
        escritor.EscribirString(mensaje.Callsign);
        escritor.EscribirString(mensaje.Grid);
        escritor.EscribirInt32(mensaje.PowerDbm);
        escritor.EscribirBool(mensaje.OffAir);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje Location.</summary>
    public static byte[] SerializarLocation(MensajeLocation mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.Location);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirString(mensaje.Location);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje SwitchConfiguration.</summary>
    public static byte[] SerializarSwitchConfiguration(MensajeSwitchConfiguration mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.SwitchConfiguration);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirString(mensaje.ConfigurationName);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje Configure.</summary>
    public static byte[] SerializarConfigure(MensajeConfigure mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.Configure);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirString(mensaje.Mode);
        escritor.EscribirUInt32(mensaje.FrequencyTolerance);
        escritor.EscribirString(mensaje.SubMode);
        escritor.EscribirBool(mensaje.FastMode);
        escritor.EscribirUInt32(mensaje.TrPeriod);
        escritor.EscribirUInt32(mensaje.RxDf);
        escritor.EscribirString(mensaje.DxCall);
        escritor.EscribirString(mensaje.DxGrid);
        escritor.EscribirBool(mensaje.GenerateMessages);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje AnnotationInfo.</summary>
    public static byte[] SerializarAnnotationInfo(MensajeAnnotationInfo mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.AnnotationInfo);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirString(mensaje.DxCall);
        escritor.EscribirBool(mensaje.SortOrderProvided);
        escritor.EscribirUInt32(mensaje.SortOrder);
        return escritor.ObtenerBytes();
    }
    /// <summary>Serializa un mensaje LoggedADIF a partir de su registro.</summary>
    public static byte[] SerializarLoggedAdif(MensajeLoggedAdif mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        return SerializarAdif(mensaje.Id, mensaje.Adif, esquema);
    }

    /// <summary>Serializa un mensaje HighlightCallsign.</summary>
    public static byte[] SerializarHighlightCallsign(MensajeHighlightCallsign mensaje, uint esquema = ProtocoloWsjtx.SchemaVersion)
    {
        EscritorMensajeWsjtx escritor = new(esquema);
        escritor.EscribirHeader(TipoMensajeWsjtx.HighlightCallsign);
        escritor.EscribirString(mensaje.Id);
        escritor.EscribirString(mensaje.Callsign);
        escritor.EscribirColor(mensaje.Fondo);
        escritor.EscribirColor(mensaje.Texto);
        escritor.EscribirBool(mensaje.HighlightLast);
        return escritor.ObtenerBytes();
    }

    private static long CalcularDiaJuliano(DateTime fecha)
    {
        int a = (14 - fecha.Month) / 12;
        int y = fecha.Year + 4800 - a;
        int m = fecha.Month + (12 * a) - 3;
        return fecha.Day + ((153 * m + 2) / 5) + (365 * y) + (y / 4) - (y / 100) + (y / 400) - 32045;
    }
}
