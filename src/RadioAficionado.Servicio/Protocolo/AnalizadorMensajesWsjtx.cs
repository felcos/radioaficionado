using System.Text;

namespace RadioAficionado.Servicio.Protocolo;

/// <summary>Clasificacion del resultado de analizar un datagrama.</summary>
public enum EstadoAnalisisWsjtx
{
    /// <summary>El datagrama es un mensaje valido y conocido.</summary>
    Valido,

    /// <summary>Cabecera correcta pero tipo de mensaje desconocido: se ignora en silencio (regla 1 de compatibilidad del protocolo).</summary>
    TipoDesconocido,

    /// <summary>El datagrama no cumple el formato (se descarta y se cuenta).</summary>
    Malformado
}

/// <summary>Mensaje del protocolo ya interpretado.</summary>
/// <param name="Esquema">Esquema de la cabecera.</param>
/// <param name="Tipo">Tipo de mensaje.</param>
/// <param name="Id">Identificador de la aplicacion emisora.</param>
/// <param name="Carga">Registro con los campos (por ejemplo <see cref="MensajeDecode"/>).</param>
public sealed record MensajeWsjtxRecibido(uint Esquema, TipoMensajeWsjtx Tipo, string Id, object Carga);

/// <summary>Resultado de analizar un datagrama.</summary>
/// <param name="Estado">Clasificacion.</param>
/// <param name="Mensaje">Mensaje, solo si es valido.</param>
/// <param name="Motivo">Motivo del descarte o de la ignorancia.</param>
public sealed record ResultadoAnalisisWsjtx(EstadoAnalisisWsjtx Estado, MensajeWsjtxRecibido? Mensaje, string? Motivo);

/// <summary>
/// Lector estricto del protocolo UDP de WSJT-X para la entrada de datos NO confiable. Valida cada campo (longitudes de texto,
/// rangos, valores finitos, horas y fechas razonables), nunca lee fuera del datagrama, tolera campos nuevos al final (regla 2 del
/// protocolo) y no ejecuta nada a partir del contenido. Cualquier incumplimiento se resuelve con un resultado "malformado".
/// Referencia verificada: NetworkMessage.hpp de WSJT-X (esquemas 2 y 3).
/// </summary>
public static class AnalizadorMensajesWsjtx
{
    private const int LongitudMaximaId = 128;
    private const long DiaJulianoEpocaUnix = 2440588;
    private const long DiaJulianoMinimo = 2451545; // 2000-01-01
    private const long DiaJulianoMaximo = 2488070; // 2100-01-01
    private const uint MilisegundosPorDia = 86_400_000;

    private sealed class Cursor
    {
        private readonly byte[] _datos;
        private int _posicion;

        public Cursor(byte[] datos)
        {
            _datos = datos;
        }

        public bool HayMas => _posicion < _datos.Length;

        public byte[] Tomar(int cantidad)
        {
            if (cantidad < 0 || _posicion + cantidad > _datos.Length)
            {
                throw new FormatException("datagrama truncado");
            }

            byte[] resultado = new byte[cantidad];
            Array.Copy(_datos, _posicion, resultado, 0, cantidad);
            _posicion += cantidad;
            return resultado;
        }

        public uint UInt32()
        {
            byte[] b = Tomar(4);
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }

        public int Int32() => unchecked((int)UInt32());

        public ulong UInt64()
        {
            ulong alto = UInt32();
            ulong bajo = UInt32();
            return (alto << 32) | bajo;
        }

        public long Int64() => unchecked((long)UInt64());

        public ushort UInt16()
        {
            byte[] b = Tomar(2);
            return (ushort)((b[0] << 8) | b[1]);
        }

        public byte Byte() => Tomar(1)[0];

        public bool Bool()
        {
            byte valor = Byte();
            if (valor > 1)
            {
                throw new FormatException("booleano invalido");
            }

            return valor == 1;
        }

        public double Double()
        {
            long bits = Int64();
            double valor = BitConverter.Int64BitsToDouble(bits);
            if (!double.IsFinite(valor))
            {
                throw new FormatException("numero no finito");
            }

            return valor;
        }

        public string Texto(int maximo)
        {
            uint longitud = UInt32();
            if (longitud == 0xFFFFFFFF)
            {
                return string.Empty;
            }

            if (longitud > (uint)maximo)
            {
                throw new FormatException("campo de texto demasiado largo");
            }

            byte[] bytes = Tomar((int)longitud);
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (ArgumentException)
            {
                throw new FormatException("texto UTF-8 invalido");
            }
        }

        public uint HoraQTime()
        {
            uint ms = UInt32();
            if (ms >= MilisegundosPorDia)
            {
                throw new FormatException("hora fuera de rango");
            }

            return ms;
        }

        public DateTime FechaHoraQDateTime()
        {
            long dia = Int64();
            if (dia < DiaJulianoMinimo || dia > DiaJulianoMaximo)
            {
                throw new FormatException("fecha fuera de rango");
            }

            uint ms = HoraQTime();
            byte especificacion = Byte();
            int desfaseSegundos = 0;
            if (especificacion == 2)
            {
                desfaseSegundos = Int32();
                if (Math.Abs(desfaseSegundos) > 14 * 3600)
                {
                    throw new FormatException("desfase horario fuera de rango");
                }
            }
            else if (especificacion > 2)
            {
                throw new FormatException("zona horaria no soportada");
            }

            DateTime fecha = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(dia - DiaJulianoEpocaUnix).AddMilliseconds(ms);
            return fecha.AddSeconds(-desfaseSegundos);
        }

        public ColorQt Color()
        {
            byte especificacion = Byte();
            ushort alfa = UInt16();
            ushort rojo = UInt16();
            ushort verde = UInt16();
            ushort azul = UInt16();
            UInt16();
            if (especificacion != 1)
            {
                return ColorQt.Invalido;
            }

            _ = alfa;
            return new ColorQt(true, (byte)(rojo >> 8), (byte)(verde >> 8), (byte)(azul >> 8));
        }
    }

    /// <summary>Analiza un datagrama recibido.</summary>
    /// <param name="datos">Bytes del datagrama.</param>
    public static ResultadoAnalisisWsjtx Analizar(byte[] datos)
    {
        if (datos is null || datos.Length < 12)
        {
            return Malformado("datagrama demasiado corto");
        }

        Cursor c = new(datos);
        try
        {
            if (c.UInt32() != ProtocoloWsjtx.Magic)
            {
                return Malformado("numero magico incorrecto");
            }

            uint esquema = c.UInt32();
            if (esquema is < ProtocoloWsjtx.EsquemaMinimo or > ProtocoloWsjtx.EsquemaMaximo)
            {
                return Malformado($"esquema no soportado ({esquema})");
            }

            uint tipoNumero = c.UInt32();
            if (tipoNumero > (uint)TipoMensajeWsjtx.AnnotationInfo)
            {
                return new ResultadoAnalisisWsjtx(EstadoAnalisisWsjtx.TipoDesconocido, null, $"tipo desconocido ({tipoNumero})");
            }

            TipoMensajeWsjtx tipo = (TipoMensajeWsjtx)tipoNumero;
            string id = c.Texto(LongitudMaximaId);
            object carga = LeerCarga(tipo, id, c);
            return new ResultadoAnalisisWsjtx(EstadoAnalisisWsjtx.Valido, new MensajeWsjtxRecibido(esquema, tipo, id, carga), null);
        }
        catch (FormatException ex)
        {
            return Malformado(ex.Message);
        }
    }

    private static ResultadoAnalisisWsjtx Malformado(string motivo)
    {
        return new ResultadoAnalisisWsjtx(EstadoAnalisisWsjtx.Malformado, null, motivo);
    }

    private static object LeerCarga(TipoMensajeWsjtx tipo, string id, Cursor c)
    {
        int t = ProtocoloWsjtx.LongitudMaximaTexto;
        switch (tipo)
        {
            case TipoMensajeWsjtx.Heartbeat:
            {
                // Sin el campo de esquema maximo (clientes antiguos) se asume el esquema 2.
                uint maximo = c.HayMas ? c.UInt32() : 2;
                string version = c.HayMas ? c.Texto(t) : string.Empty;
                string revision = c.HayMas ? c.Texto(t) : string.Empty;
                return new MensajeHeartbeat(id, maximo, version, revision);
            }

            case TipoMensajeWsjtx.Status:
            {
                ulong frecuencia = c.UInt64();
                string modo = c.Texto(t);
                string dxCall = c.Texto(t);
                string report = c.Texto(t);
                string txMode = c.Texto(t);
                bool txEnabled = c.Bool();
                bool transmitting = c.Bool();
                bool decoding = c.Bool();
                uint rxDf = c.UInt32();
                uint txDf = c.UInt32();
                string deCall = c.Texto(t);
                string deGrid = c.Texto(t);
                string dxGrid = c.Texto(t);
                bool txWatchdog = c.Bool();
                string subMode = c.Texto(t);
                bool fast = c.Bool();
                byte especial = c.HayMas ? c.Byte() : (byte)0;
                uint tolerancia = c.HayMas ? c.UInt32() : uint.MaxValue;
                uint periodo = c.HayMas ? c.UInt32() : uint.MaxValue;
                string configuracion = c.HayMas ? c.Texto(t) : string.Empty;
                string txMessage = c.HayMas ? c.Texto(t) : string.Empty;
                return new MensajeStatus(id, frecuencia, modo, dxCall, report, txMode, txEnabled, transmitting, decoding, rxDf, txDf, deCall, deGrid, dxGrid, txWatchdog, subMode, fast, especial, tolerancia, periodo, configuracion, txMessage);
            }

            case TipoMensajeWsjtx.Decode:
            {
                bool nuevo = c.Bool();
                uint hora = c.HoraQTime();
                int snr = c.Int32();
                double dt = c.Double();
                uint df = c.UInt32();
                string modo = c.Texto(t);
                string mensaje = c.Texto(t);
                bool baja = c.Bool();
                bool fuera = c.HayMas && c.Bool();
                ValidarSnr(snr);
                return new MensajeDecode(id, nuevo, hora, snr, dt, df, modo, mensaje, baja, fuera);
            }

            case TipoMensajeWsjtx.Clear:
                return new MensajeClear(id, c.HayMas ? c.Byte() : (byte)0);

            case TipoMensajeWsjtx.Reply:
            {
                uint hora = c.HoraQTime();
                int snr = c.Int32();
                double dt = c.Double();
                uint df = c.UInt32();
                string modo = c.Texto(t);
                string mensaje = c.Texto(t);
                bool baja = c.Bool();
                byte modificadores = c.HayMas ? c.Byte() : (byte)0;
                ValidarSnr(snr);
                return new MensajeReply(id, hora, snr, dt, df, modo, mensaje, baja, modificadores);
            }

            case TipoMensajeWsjtx.QSOLogged:
            {
                DateTime fin = c.FechaHoraQDateTime();
                string dxCall = c.Texto(t);
                string dxGrid = c.Texto(t);
                ulong frecuencia = c.UInt64();
                string modo = c.Texto(t);
                string enviado = c.Texto(t);
                string recibido = c.Texto(t);
                string potencia = c.Texto(t);
                string comentarios = c.Texto(t);
                string nombre = c.Texto(t);
                DateTime inicio = c.FechaHoraQDateTime();
                string operador = c.HayMas ? c.Texto(t) : string.Empty;
                string miIndicativo = c.HayMas ? c.Texto(t) : string.Empty;
                string miGrid = c.HayMas ? c.Texto(t) : string.Empty;
                string intercambioEnviado = c.HayMas ? c.Texto(t) : string.Empty;
                string intercambioRecibido = c.HayMas ? c.Texto(t) : string.Empty;
                string propagacion = c.HayMas ? c.Texto(t) : string.Empty;
                return new MensajeQsoLogged(id, fin, dxCall, dxGrid, frecuencia, modo, enviado, recibido, potencia, comentarios, nombre, inicio, operador, miIndicativo, miGrid, intercambioEnviado, intercambioRecibido, propagacion);
            }

            case TipoMensajeWsjtx.Close:
                return new MensajeClose(id);

            case TipoMensajeWsjtx.Replay:
                return new MensajeReplay(id);

            case TipoMensajeWsjtx.HaltTx:
                return new MensajeHaltTx(id, c.Bool());

            case TipoMensajeWsjtx.FreeText:
            {
                string texto = c.Texto(t);
                bool enviar = c.Bool();
                return new MensajeFreeText(id, texto, enviar);
            }

            case TipoMensajeWsjtx.WSPRDecode:
            {
                bool nuevo = c.Bool();
                uint hora = c.HoraQTime();
                int snr = c.Int32();
                double dt = c.Double();
                ulong frecuencia = c.UInt64();
                int deriva = c.Int32();
                string indicativo = c.Texto(t);
                string grid = c.Texto(t);
                int potencia = c.Int32();
                bool fuera = c.HayMas && c.Bool();
                ValidarSnr(snr);
                return new MensajeWsprDecode(id, nuevo, hora, snr, dt, frecuencia, deriva, indicativo, grid, potencia, fuera);
            }

            case TipoMensajeWsjtx.Location:
                return new MensajeLocation(id, c.Texto(t));

            case TipoMensajeWsjtx.LoggedADIF:
                return new MensajeLoggedAdif(id, c.Texto(ProtocoloWsjtx.LongitudMaximaAdif));

            case TipoMensajeWsjtx.HighlightCallsign:
            {
                string indicativo = c.Texto(t);
                ColorQt fondo = c.Color();
                ColorQt texto = c.Color();
                bool ultimo = c.HayMas && c.Bool();
                return new MensajeHighlightCallsign(id, indicativo, fondo, texto, ultimo);
            }

            case TipoMensajeWsjtx.SwitchConfiguration:
                return new MensajeSwitchConfiguration(id, c.Texto(t));

            case TipoMensajeWsjtx.Configure:
            {
                string modo = c.Texto(t);
                uint tolerancia = c.UInt32();
                string subModo = c.Texto(t);
                bool rapido = c.Bool();
                uint periodo = c.UInt32();
                uint rxDf = c.UInt32();
                string dxCall = c.Texto(t);
                string dxGrid = c.Texto(t);
                bool generar = c.Bool();
                return new MensajeConfigure(id, modo, tolerancia, subModo, rapido, periodo, rxDf, dxCall, dxGrid, generar);
            }

            case TipoMensajeWsjtx.AnnotationInfo:
            {
                string dxCall = c.Texto(t);
                bool proporcionado = c.Bool();
                uint orden = c.UInt32();
                return new MensajeAnnotationInfo(id, dxCall, proporcionado, orden);
            }

            default:
                throw new FormatException("tipo no soportado");
        }
    }

    private static void ValidarSnr(int snr)
    {
        if (snr is < -300 or > 300)
        {
            throw new FormatException("relacion senal ruido fuera de rango");
        }
    }
}
