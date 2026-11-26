using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using RadioAficionado.Servicio.Protocolo;

namespace RadioAficionado.Servicio.Tests.Protocolo;

/// <summary>
/// Validador de conformidad con el protocolo UDP de WSJT-X (NetworkMessage.hpp, esquemas 2 y 3): 34 casos de ida y vuelta
/// (cada uno de los 17 tipos con los dos esquemas), mensajes construidos a mano segun la especificacion (independientes del
/// escritor) y entrada hostil.
/// </summary>
public sealed class ConformidadProtocoloWsjtxTests
{
    private static MensajeWsjtxRecibido Leer(byte[] datos)
    {
        ResultadoAnalisisWsjtx resultado = AnalizadorMensajesWsjtx.Analizar(datos);
        resultado.Estado.Should().Be(EstadoAnalisisWsjtx.Valido, resultado.Motivo);
        return resultado.Mensaje!;
    }

    public static IEnumerable<object[]> TodosLosTipos()
    {
        foreach (uint esquema in new uint[] { 2, 3 })
        {
            yield return new object[] { "Heartbeat", esquema };
            yield return new object[] { "Status", esquema };
            yield return new object[] { "Decode", esquema };
            yield return new object[] { "Clear", esquema };
            yield return new object[] { "Reply", esquema };
            yield return new object[] { "QSOLogged", esquema };
            yield return new object[] { "Close", esquema };
            yield return new object[] { "Replay", esquema };
            yield return new object[] { "HaltTx", esquema };
            yield return new object[] { "FreeText", esquema };
            yield return new object[] { "WSPRDecode", esquema };
            yield return new object[] { "Location", esquema };
            yield return new object[] { "LoggedADIF", esquema };
            yield return new object[] { "HighlightCallsign", esquema };
            yield return new object[] { "SwitchConfiguration", esquema };
            yield return new object[] { "Configure", esquema };
            yield return new object[] { "AnnotationInfo", esquema };
        }
    }

    private static (byte[] Datos, object Esperado) Crear(string tipo, uint esquema)
    {
        DateTime fin = new(2025, 3, 2, 18, 31, 45, 250, DateTimeKind.Utc);
        DateTime inicio = new(2025, 3, 2, 18, 30, 15, 0, DateTimeKind.Utc);
        switch (tipo)
        {
            case "Heartbeat":
            {
                MensajeHeartbeat m = new("RadioAficionado", 3, "1.2.3", "abc123");
                return (EscritorMensajeWsjtx.SerializarHeartbeat(m, esquema), m);
            }

            case "Status":
            {
                MensajeStatus m = new("RadioAficionado", 14_074_000, "FT8", "DL1ABC", "-12", "FT8", true, false, true, 1500, 1600, "EA4TST", "IN80", "JO31", false, "", false, 0, uint.MaxValue, 15, "Default", "CQ EA4TST IN80");
                return (EscritorMensajeWsjtx.SerializarStatus(m, esquema), m);
            }

            case "Decode":
            {
                MensajeDecode m = new("RadioAficionado", true, 67_815_000, -10, 0.25, 1234, "~", "CQ DX DL1ABC JO31", false, false);
                return (EscritorMensajeWsjtx.SerializarDecode(m, esquema), m);
            }

            case "Clear":
            {
                MensajeClear m = new("RadioAficionado", 2);
                return (EscritorMensajeWsjtx.SerializarClear(m, esquema), m);
            }

            case "Reply":
            {
                MensajeReply m = new("WSJT-X", 67_815_000, -10, 0.25, 1234, "~", "CQ DL1ABC JO31", false, 0x02);
                return (EscritorMensajeWsjtx.SerializarReply(m, esquema), m);
            }

            case "QSOLogged":
            {
                MensajeQsoLogged m = new("RadioAficionado", fin, "DL1ABC", "JO31", 14_074_000, "FT8", "-10", "-12", "5", "comentario", "Hans", inicio, "EA4TST", "EA4TST", "IN80", "intercambio", "recibido", "F2");
                return (EscritorMensajeWsjtx.SerializarQsoLogged(m, esquema), m);
            }

            case "Close":
            {
                MensajeClose m = new("RadioAficionado");
                return (EscritorMensajeWsjtx.SerializarClose(m, esquema), m);
            }

            case "Replay":
            {
                MensajeReplay m = new("RadioAficionado");
                return (EscritorMensajeWsjtx.SerializarReplay(m, esquema), m);
            }

            case "HaltTx":
            {
                MensajeHaltTx m = new("RadioAficionado", true);
                return (EscritorMensajeWsjtx.SerializarHaltTx(m, esquema), m);
            }

            case "FreeText":
            {
                MensajeFreeText m = new("RadioAficionado", "73 DE EA4TST", true);
                return (EscritorMensajeWsjtx.SerializarFreeText(m, esquema), m);
            }

            case "WSPRDecode":
            {
                MensajeWsprDecode m = new("RadioAficionado", true, 3_600_000, -20, 0.5, 14_097_100, 1, "DL1ABC", "JO31", 37, false);
                return (EscritorMensajeWsjtx.SerializarWsprDecode(m, esquema), m);
            }

            case "Location":
            {
                MensajeLocation m = new("RadioAficionado", "IN80xx");
                return (EscritorMensajeWsjtx.SerializarLocation(m, esquema), m);
            }

            case "LoggedADIF":
            {
                MensajeLoggedAdif m = new("RadioAficionado", "<adif_ver:5>3.1.4<eoh><call:6>DL1ABC<eor>");
                return (EscritorMensajeWsjtx.SerializarLoggedAdif(m, esquema), m);
            }

            case "HighlightCallsign":
            {
                MensajeHighlightCallsign m = new("RadioAficionado", "DL1ABC", new ColorQt(true, 255, 128, 0), new ColorQt(true, 0, 0, 0), true);
                return (EscritorMensajeWsjtx.SerializarHighlightCallsign(m, esquema), m);
            }

            case "SwitchConfiguration":
            {
                MensajeSwitchConfiguration m = new("RadioAficionado", "FT4");
                return (EscritorMensajeWsjtx.SerializarSwitchConfiguration(m, esquema), m);
            }

            case "Configure":
            {
                MensajeConfigure m = new("RadioAficionado", "FT8", 50, "", false, 15, 1500, "DL1ABC", "JO31", true);
                return (EscritorMensajeWsjtx.SerializarConfigure(m, esquema), m);
            }

            default:
            {
                MensajeAnnotationInfo m = new("RadioAficionado", "DL1ABC", true, 7);
                return (EscritorMensajeWsjtx.SerializarAnnotationInfo(m, esquema), m);
            }
        }
    }

    [Theory]
    [MemberData(nameof(TodosLosTipos))]
    public void IdaYVuelta_CadaTipoYEsquema_ElLectorRecuperaElMensajeExacto(string tipo, uint esquema)
    {
        // Arrange
        (byte[] datos, object esperado) = Crear(tipo, esquema);

        // Act
        MensajeWsjtxRecibido leido = Leer(datos);

        // Assert
        leido.Esquema.Should().Be(esquema);
        leido.Tipo.ToString().Should().Be(tipo);
        leido.Carga.Should().BeEquivalentTo(esperado);
    }

    [Fact]
    public void Cabecera_EsMagiaEsquemaYTipoEnBigEndianSegunNetworkMessageHpp()
    {
        // Act
        byte[] datos = EscritorMensajeWsjtx.SerializarClose(new MensajeClose("A"), 3);

        // Assert
        datos.Take(12).Should().Equal(0xAD, 0xBC, 0xCB, 0xDA, 0, 0, 0, 3, 0, 0, 0, 6);
        datos.Skip(12).Should().Equal(0, 0, 0, 1, (byte)'A');
    }

    [Fact]
    public void QDateTime_FechaConocida_SeEscribeComoDiaJulianoMillisegundosYUtc()
    {
        // Arrange: 2025-03-02 18:30:15 UTC. Dia juliano (calendario gregoriano) = 2460737.
        EscritorMensajeWsjtx escritor = new();

        // Act
        escritor.EscribirDateTime(new DateTime(2025, 3, 2, 18, 30, 15, DateTimeKind.Utc));
        byte[] bytes = escritor.ObtenerBytes();

        // Assert
        BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(0, 8)).Should().Be(2_460_737);
        BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(8, 4)).Should().Be((18u * 3600 + 30 * 60 + 15) * 1000);
        bytes[12].Should().Be(1, "timespec UTC");
    }

    [Fact]
    public void Lector_DecodeConstruidoAManoSegunLaEspecificacion_SeInterpretaCorrectamente()
    {
        // Arrange: se arma el datagrama con BinaryPrimitives, sin usar el escritor de la aplicacion.
        using MemoryStream ms = new();
        void U32(uint v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); ms.Write(b); }
        void I32(int v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, v); ms.Write(b); }
        void Dbl(double v) { Span<byte> b = stackalloc byte[8]; BinaryPrimitives.WriteInt64BigEndian(b, BitConverter.DoubleToInt64Bits(v)); ms.Write(b); }
        void Utf8(string s) { byte[] c = Encoding.UTF8.GetBytes(s); U32((uint)c.Length); ms.Write(c); }

        U32(0xadbccbda);
        U32(3);
        U32(2);
        Utf8("WSJT-X");
        ms.WriteByte(1);
        U32(15 * 3600 * 1000 + 30_000);
        I32(-7);
        Dbl(0.3);
        U32(1500);
        Utf8("~");
        Utf8("CQ EA4ABC IN80");
        ms.WriteByte(0);
        ms.WriteByte(0);

        // Act
        MensajeWsjtxRecibido mensaje = Leer(ms.ToArray());

        // Assert
        MensajeDecode decode = (MensajeDecode)mensaje.Carga;
        mensaje.Id.Should().Be("WSJT-X");
        decode.New.Should().BeTrue();
        decode.TimeMs.Should().Be(54_030_000);
        decode.Snr.Should().Be(-7);
        decode.DeltaTime.Should().BeApproximately(0.3, 1e-9);
        decode.DeltaFrequency.Should().Be(1500);
        decode.Mode.Should().Be("~");
        decode.Message.Should().Be("CQ EA4ABC IN80");
    }

    [Fact]
    public void Lector_CamposNuevosAlFinal_SeIgnoranEnSilencio()
    {
        // Arrange: un Close con bytes de sobra (regla 2 del protocolo: extra data se ignora)
        byte[] cierre = EscritorMensajeWsjtx.SerializarClose(new MensajeClose("WSJT-X"), 3);
        byte[] conExtra = cierre.Concat(new byte[] { 1, 2, 3, 4, 5 }).ToArray();

        // Act
        ResultadoAnalisisWsjtx resultado = AnalizadorMensajesWsjtx.Analizar(conExtra);

        // Assert
        resultado.Estado.Should().Be(EstadoAnalisisWsjtx.Valido);
    }

    [Fact]
    public void Lector_HeartbeatSinEsquemaMaximo_AsumeElEsquema2()
    {
        // Arrange: heartbeat antiguo: cabecera + id y nada mas
        byte[] cierre = EscritorMensajeWsjtx.SerializarClose(new MensajeClose("WSJT-X"), 2);
        cierre[11] = 0; // tipo Heartbeat

        // Act
        MensajeHeartbeat latido = (MensajeHeartbeat)Leer(cierre).Carga;

        // Assert
        latido.MaxSchemaVersion.Should().Be(2);
    }

    [Fact]
    public void Lector_TipoDesconocido_SeIgnoraSinSerUnError()
    {
        // Arrange
        byte[] datos = EscritorMensajeWsjtx.SerializarClose(new MensajeClose("X"), 3);
        datos[11] = 99;

        // Act
        ResultadoAnalisisWsjtx resultado = AnalizadorMensajesWsjtx.Analizar(datos);

        // Assert
        resultado.Estado.Should().Be(EstadoAnalisisWsjtx.TipoDesconocido);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(99)]
    public void Lector_EsquemaNoSoportado_EsMalformado(uint esquema)
    {
        // Arrange
        byte[] datos = EscritorMensajeWsjtx.SerializarClose(new MensajeClose("X"), 3);
        BinaryPrimitives.WriteUInt32BigEndian(datos.AsSpan(4, 4), esquema);

        // Act
        ResultadoAnalisisWsjtx resultado = AnalizadorMensajesWsjtx.Analizar(datos);

        // Assert
        resultado.Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
    }

    [Fact]
    public void Lector_CampoDeTextoMayorQueElMaximo_SeDescarta()
    {
        // Arrange: Free Text con 600 caracteres (maximo 512)
        byte[] datos = EscritorMensajeWsjtx.SerializarFreeText(new MensajeFreeText("X", new string('a', 600), false), 3);

        // Act
        ResultadoAnalisisWsjtx resultado = AnalizadorMensajesWsjtx.Analizar(datos);

        // Assert
        resultado.Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
        resultado.Motivo.Should().Contain("largo");
    }

    [Fact]
    public void Lector_LongitudDeCadenaMayorQueElDatagrama_SeDescartaSinLeerFuera()
    {
        // Arrange: la longitud declarada (500) excede los bytes que hay
        byte[] datos = EscritorMensajeWsjtx.SerializarFreeText(new MensajeFreeText("X", "hola", false), 3);
        BinaryPrimitives.WriteUInt32BigEndian(datos.AsSpan(12 + 4 + 1, 4), 500);

        // Act
        ResultadoAnalisisWsjtx resultado = AnalizadorMensajesWsjtx.Analizar(datos);

        // Assert
        resultado.Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
    }

    [Fact]
    public void Lector_NumeroNoFinitoUHoraImposible_SeDescarta()
    {
        // Arrange
        byte[] nan = EscritorMensajeWsjtx.SerializarDecode(new MensajeDecode("X", true, 1000, 0, double.NaN, 1500, "~", "CQ", false, false), 3);
        byte[] hora = EscritorMensajeWsjtx.SerializarDecode(new MensajeDecode("X", true, 90_000_000, 0, 0.1, 1500, "~", "CQ", false, false), 3);
        byte[] snr = EscritorMensajeWsjtx.SerializarDecode(new MensajeDecode("X", true, 1000, 5000, 0.1, 1500, "~", "CQ", false, false), 3);

        // Act / Assert
        AnalizadorMensajesWsjtx.Analizar(nan).Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
        AnalizadorMensajesWsjtx.Analizar(hora).Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
        AnalizadorMensajesWsjtx.Analizar(snr).Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
    }

    [Fact]
    public void Lector_Utf8Invalido_SeDescarta()
    {
        // Arrange
        byte[] datos = EscritorMensajeWsjtx.SerializarLocation(new MensajeLocation("X", "abcd"), 3);
        datos[^1] = 0xFF;
        datos[^2] = 0xC3;

        // Act
        ResultadoAnalisisWsjtx resultado = AnalizadorMensajesWsjtx.Analizar(datos);

        // Assert
        resultado.Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
    }

    [Fact]
    public void Lector_BooleanoDistintoDeCeroOUno_SeDescarta()
    {
        // Arrange
        byte[] datos = EscritorMensajeWsjtx.SerializarHaltTx(new MensajeHaltTx("X", false), 3);
        datos[^1] = 7;

        // Act
        ResultadoAnalisisWsjtx resultado = AnalizadorMensajesWsjtx.Analizar(datos);

        // Assert
        resultado.Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
    }

    [Fact]
    public void Lector_QDateTimeConZonaHorariaOFueraDeRango_SeDescarta()
    {
        // Arrange: QSOLogged valido y despues se corrompe el timespec o el dia juliano
        MensajeQsoLogged qso = new("X", new DateTime(2025, 3, 2, 18, 0, 0, DateTimeKind.Utc), "DL1ABC", "JO31", 14_074_000, "FT8", "-10", "-12", "5", "", "", new DateTime(2025, 3, 2, 17, 59, 0, DateTimeKind.Utc), "A", "B", "C");
        byte[] conZona = EscritorMensajeWsjtx.SerializarQsoLogged(qso, 3);
        int posicionTimespec = 12 + 4 + 1 + 8 + 4;
        conZona[posicionTimespec] = 3;
        byte[] fueraDeRango = EscritorMensajeWsjtx.SerializarQsoLogged(qso, 3);
        BinaryPrimitives.WriteInt64BigEndian(fueraDeRango.AsSpan(12 + 4 + 1, 8), 5);

        // Act / Assert
        AnalizadorMensajesWsjtx.Analizar(conZona).Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
        AnalizadorMensajesWsjtx.Analizar(fueraDeRango).Estado.Should().Be(EstadoAnalisisWsjtx.Malformado);
    }

    [Fact]
    public void Lector_200DatagramasHostiles_NingunoLanzaYTodosSeClasifican()
    {
        // Arrange: aleatorios, truncados y con bits cambiados a partir de mensajes validos de todos los tipos
        Random azar = new(2026);
        List<byte[]> validos = TodosLosTipos().Select(c => Crear((string)c[0], (uint)c[1]).Datos).ToList();
        int hostiles = 0;
        int sinExcepcion = 0;

        // Act
        for (int i = 0; i < 200; i++)
        {
            byte[] datos;
            switch (i % 4)
            {
                case 0:
                    datos = new byte[azar.Next(0, 2500)];
                    azar.NextBytes(datos);
                    break;
                case 1:
                    byte[] original = validos[azar.Next(validos.Count)];
                    datos = original.Take(azar.Next(0, original.Length)).ToArray();
                    break;
                case 2:
                    datos = (byte[])validos[azar.Next(validos.Count)].Clone();
                    for (int k = 0; k < 4; k++)
                    {
                        datos[azar.Next(datos.Length)] ^= (byte)azar.Next(1, 256);
                    }

                    break;
                default:
                    datos = (byte[])validos[azar.Next(validos.Count)].Clone();
                    if (datos.Length > 20)
                    {
                        BinaryPrimitives.WriteUInt32BigEndian(datos.AsSpan(12, 4), uint.MaxValue - (uint)azar.Next(0, 5));
                    }

                    break;
            }

            hostiles++;
            ResultadoAnalisisWsjtx resultado = AnalizadorMensajesWsjtx.Analizar(datos);
            if (Enum.IsDefined(resultado.Estado))
            {
                sinExcepcion++;
            }
        }

        // Assert
        hostiles.Should().Be(200);
        sinExcepcion.Should().Be(200);
    }

    [Theory]
    [InlineData("FT8", "~")]
    [InlineData("FT4", "+")]
    [InlineData("JT65", "#")]
    [InlineData("JT9", "@")]
    [InlineData("MSK144", "&")]
    [InlineData("Q65", ":")]
    public void MapaModos_ModoYCaracter_SonEquivalentesEnAmbosSentidos(string modo, string caracter)
    {
        // Act
        RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion? porCaracter = MapaModosWsjtx.AModo(caracter);
        RadioAficionado.Dominio.ObjetosDeValor.ModoOperacion? porNombre = MapaModosWsjtx.AModo(modo);

        // Assert
        porCaracter.Should().Be(porNombre);
        MapaModosWsjtx.ACaracter(porNombre!.Value).Should().Be(caracter);
    }

    [Fact]
    public void Escritor_EsquemaFueraDeRango_SeAjustaAlRangoSoportado()
    {
        // Act
        byte[] alto = EscritorMensajeWsjtx.SerializarClose(new MensajeClose("X"), 9);
        byte[] bajo = EscritorMensajeWsjtx.SerializarClose(new MensajeClose("X"), 0);

        // Assert
        BinaryPrimitives.ReadUInt32BigEndian(alto.AsSpan(4, 4)).Should().Be(3);
        BinaryPrimitives.ReadUInt32BigEndian(bajo.AsSpan(4, 4)).Should().Be(2);
    }
}
