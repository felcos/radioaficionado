using System.Text;
using FluentAssertions;
using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Infraestructura.Aprs;

namespace RadioAficionado.Infraestructura.Tests.Aprs;

/// <summary>
/// 60 tramas APRS de referencia (posicion normal y comprimida, Mic-E, mensajes, confirmaciones, rechazos, objetos, elementos, meteorologia,
/// estado, telemetria y estaciones con variante): todas se interpretan, tambien las de estaciones con identificador de variante.
/// </summary>
public sealed class TramasReferenciaAprsTests
{
    private static readonly InterpretePaqueteAprs _interprete = new();

    /// <summary>Una trama de referencia: linea de texto, clase esperada y valores a comprobar.</summary>
    public sealed record Referencia(string Linea, string Clase, double? Lat = null, double? Lon = null, string? Dato = null, double? Numero = null);

    private static string Mice(string destino, string info) => "EA4ABC-9>" + destino + ":" + info;

    public static IEnumerable<Referencia> Todas()
    {
        // Posicion normal (10)
        yield return new("EA4ABC-9>APRS,WIDE1-1*:!4025.00N/00341.00W>Prueba", "pos", 40.41667, -3.68333);
        yield return new("N0CALL>APRS:=3412.50N/11812.25W-Home", "pos", 34.20833, -118.20417);
        yield return new("W1AW>APRS,TCPIP*:!4140.00N/07245.50W#Digi", "pos", 41.66667, -72.75833);
        yield return new("VK2ABC-7>APRS:/092345z3351.25S/15112.50E>mobile", "pos", -33.85417, 151.20833);
        yield return new("LU1ABC>APRS:@092345z3436.00S/05822.00W-Buenos", "pos", -34.6, -58.36667);
        yield return new("EA1XYZ-15>APRS:!4300.00N/00800.00W-", "pos", 43.0, -8.0);
        yield return new("JA1ABC>APRS:!3541.00N/13946.00E-Tokyo", "pos", 35.68333, 139.76667);
        yield return new("EA4ABC-9>APRS:!4025.00N/00341.00W>090/005Velocidad", "pos", 40.41667, -3.68333, "090/005");
        yield return new("EA4ABC-9>APRS:!4025.00N/00341.00W>Alt /A=001000", "pos", 40.41667, -3.68333, "/A=001000");
        yield return new("ZS1ABC-1>APRS:=3358.00S/01825.00E-Cape", "pos", -33.96667, 18.41667);

        // Posicion comprimida (3 fijas; otras 3 salen del propio constructor, ver prueba aparte)
        yield return new("EA4ABC-9>APRS:!/5L!!<*e7>7P[", "comp", 49.5, -72.75);
        yield return new("EA4ABC-9>APRS:=/5L!!<*e7>7P[", "comp", 49.5, -72.75);
        yield return new("EA4ABC-9>APRS:!/5L!!<*e7>7P[Comentario", "comp", 49.5, -72.75);
        foreach ((double lat, double lon) in new[] { (40.4168, -3.7038), (-34.6037, -58.3816), (35.6895, 139.6917) })
        {
            yield return new("EA4ABC-9>APRS:" + ConstructorPaquetesAprs.Posicion(new Coordenadas(lat, lon), '>', '/', "c", 0, true), "comp", lat, lon);
        }

        // Mic-E (6)
        yield return new(Mice("332UV4", "`(#f\u001e\u001eO>/"), "mice", 33.42733, -112.129, null, 20);
        yield return new(Mice("33256T", "`(#f\u001e\u001eO>/"), "mice", -33.42733, 12.129, null, 20);
        yield return new(Mice("33256T", "`ß:\u001c\u001e\u001eO>/"), "mice", -33.42733, 5.5, null, 20);
        yield return new(Mice("332UV4", "`(#f\u001e\u001eO>/\"3r}"), "mice", 33.42733, -112.129, null, 20);
        yield return new(Mice("332UV4", "`(#fn\u001eO>/"), "mice", 33.42733, -112.129, null, 20);
        yield return new(Mice("332UV4", "`(#f\u001e\"O>/"), "mice", 33.42733, -112.129, null, 20);

        // Mensajes (6)
        yield return new("EA4ABC-9>APRS::EA4XYZ-7 :Hola que tal{123", "msg", null, null, "EA4XYZ-7|123|Hola que tal");
        yield return new("EA1ABC>APRS::EA4XYZ   :Sin numero", "msg", null, null, "EA4XYZ||Sin numero");
        yield return new("EA1ABC>APRS::BLN1     :Boletin de prueba", "bln", null, null, "BLN1||Boletin de prueba");
        yield return new("EA1ABC>APRS::NWS-TOR  :Aviso{5", "msg", null, null, "NWS-TOR|5|Aviso");
        yield return new("EA1ABC>APRS::EA4XYZ-15:Con ssid quince{99999", "msg", null, null, "EA4XYZ-15|99999|Con ssid quince");
        yield return new("EA1ABC>APRS::ANSRVR   :CQ HOTG hola{1", "msg", null, null, "ANSRVR|1|CQ HOTG hola");

        // Confirmaciones y rechazos (5)
        yield return new("EA4XYZ-7>APRS::EA4ABC-9 :ack123", "ack", null, null, "123");
        yield return new("EA4XYZ-7>APRS::EA4ABC-9 :ack1", "ack", null, null, "1");
        yield return new("EA4XYZ-7>APRS::EA4ABC   :ackAB12", "ack", null, null, "AB12");
        yield return new("EA4XYZ-7>APRS::EA4ABC-9 :rej123", "rej", null, null, "123");
        yield return new("EA4XYZ-7>APRS::EA4ABC-9 :rej7", "rej", null, null, "7");

        // Objetos (5)
        yield return new("EA4ABC>APRS:;REFUGIO  *092345z4025.00N/00341.00Wh Refugio", "obj", 40.41667, -3.68333, "REFUGIO|1");
        yield return new("EA4ABC>APRS:;REFUGIO  _092345z4025.00N/00341.00Wh", "obj", 40.41667, -3.68333, "REFUGIO|0");
        yield return new("EA4ABC>APRS:;PUNTO1   *092345z3412.50N/11812.25W/Reunion", "obj", 34.20833, -118.20417, "PUNTO1|1");
        yield return new("EA4ABC>APRS:;LEADER   *092345z4130.00N/00540.00W>Lider", "obj", 41.5, -5.66667, "LEADER|1");
        yield return new("EA4ABC>APRS:;INCIDENT *092345z3351.25S/15112.50E!Incidente", "obj", -33.85417, 151.20833, "INCIDENT|1");

        // Elementos (3)
        yield return new("EA4ABC>APRS:)REFUGIO!4025.00N/00341.00Wh", "item", 40.41667, -3.68333, "REFUGIO|1");
        yield return new("EA4ABC>APRS:)PUNTO_4025.00N/00341.00Wh", "item", 40.41667, -3.68333, "PUNTO|0");
        yield return new("EA4ABC>APRS:)AID #2!4025.00N/00341.00W+Ayuda", "item", 40.41667, -3.68333, "AID #2|1");

        // Meteorologia (7)
        yield return new("EA3QRP-7>APRS:_10090556c220s004g005t077r000p000P000h50b09900", "meteo", null, null, null, 25);
        yield return new("EA3QRP-7>APRS:!4120.10N/00210.20E_220/004g005t077r000p000P000h50b09900", "meteo", 41.335, 2.17, null, 25);
        yield return new("EA3QRP-7>APRS:=4120.10N/00210.20E_090/010g015t032r001p002P003h00b10132", "meteo", 41.335, 2.17, null, 0);
        yield return new("EA3QRP-7>APRS:@092345z4120.10N/00210.20E_180/008g012t059r000p000P000h72b10105", "meteo", 41.335, 2.17, null, 15);
        yield return new("EA3QRP-7>APRS:_10090556c000s000g000t-05r000p000P000h90b10200", "meteo", null, null, null, -20.6);
        yield return new("EA3QRP-7>APRS:_10090556c...s...g...t068r...p...P...h..b.....", "meteo", null, null, null, 20);
        yield return new("EA3QRP-7>APRS:=4120.10N/00210.20E_000/000t068", "meteo", 41.335, 2.17, null, 20);

        // Estado (4)
        yield return new("EA4ABC-9>APRS:>En ruta a casa", "estado", null, null, "En ruta a casa");
        yield return new("EA4ABC-9>APRS:>092345zEstado con hora", "estado", null, null, "Estado con hora");
        yield return new("EA4ABC-9>APRS:>Disponible en 144.800", "estado", null, null, "Disponible en 144.800");
        yield return new("EA4ABC-9>APRS:>", "estado", null, null, string.Empty);

        // Telemetria (4)
        yield return new("EA4ABC-9>APRS:T#005,199,000,255,073,123,01101001", "telem", null, null, "005|01101001");
        yield return new("EA4ABC-9>APRS:T#MIC,100,200,050,010,255,00000000", "telem", null, null, "MIC|00000000");
        yield return new("EA4ABC-9>APRS:T#123,001,002,003,004,005,11111111", "telem", null, null, "123|11111111");
        yield return new("EA4ABC-9>APRS:T#999,000,000,000,000,000,00000000", "telem", null, null, "999|00000000");

        // Estaciones con variante (4)
        yield return new("EA4ABC-0>APRS:!4025.00N/00341.00W>x", "var", 40.41667, -3.68333, "EA4ABC|0");
        yield return new("K1ABC-15>APRS,WIDE2-2:!4140.00N/07245.50W>x", "var", 41.66667, -72.75833, "K1ABC|15");
        yield return new("EB4XYZ-1>APRS:!4025.00N/00341.00W>x", "var", 40.41667, -3.68333, "EB4XYZ|1");
        yield return new("EA4ABC-9>APZRAF,qAR,EA4XYZ-10:!4025.00N/00341.00W>desde igate", "var", 40.41667, -3.68333, "EA4ABC|9");
    }

    public static IEnumerable<object[]> TodasComoDatos() => Todas().Select(r => new object[] { r });

    [Fact]
    public void Referencias_SonSesentaYDistintas()
    {
        // Act
        List<Referencia> todas = Todas().ToList();

        // Assert
        todas.Should().HaveCount(60);
        todas.Select(r => r.Linea).Distinct().Should().HaveCount(60);
    }

    [Theory]
    [MemberData(nameof(TodasComoDatos))]
    public void Interpretar_ConLaTramaDeReferencia_DaLosValoresEsperados(Referencia r)
    {
        // Arrange
        PaqueteAprs? paquete = ParserAprs.ParsearPaquete(r.Linea);

        // Act
        paquete.Should().NotBeNull("la trama de referencia se debe leer entera, tambien con variante: " + r.Linea);
        InterpretacionAprs i = _interprete.Interpretar(paquete!);

        // Assert
        switch (r.Clase)
        {
            case "pos":
            case "comp":
            case "mice":
            case "var":
                i.Posicion.Should().NotBeNull(r.Linea);
                i.Posicion!.Coordenadas.Latitud.Should().BeApproximately(r.Lat!.Value, 0.001);
                i.Posicion.Coordenadas.Longitud.Should().BeApproximately(r.Lon!.Value, 0.001);
                i.EsMicE.Should().Be(r.Clase == "mice");
                if (r.Clase == "mice")
                {
                    i.Posicion.Velocidad.Should().Be(r.Numero);
                }

                if (r.Dato is not null && r.Clase == "var")
                {
                    string[] partes = r.Dato.Split('|');
                    paquete!.Origen.Valor.Should().Be(partes[0]);
                    (paquete.Ssid ?? 0).Should().Be(int.Parse(partes[1]));
                }

                if (r.Dato == "090/005")
                {
                    i.Posicion.Rumbo.Should().Be(90);
                    i.Posicion.Velocidad.Should().Be(5);
                }

                if (r.Dato == "/A=001000")
                {
                    i.Posicion.Altitud.Should().BeApproximately(304.8, 0.1);
                }

                break;
            case "msg":
            case "bln":
                i.Mensaje.Should().NotBeNull();
                string[] m = r.Dato!.Split('|');
                i.Mensaje!.Destinatario.Texto.Should().Be(m[0]);
                (i.Mensaje.Numero ?? string.Empty).Should().Be(m[1]);
                i.Mensaje.Texto.Should().Be(m[2]);
                i.Mensaje.Tipo.Should().Be(r.Clase == "bln" ? TipoMensajeAprs.Boletin : TipoMensajeAprs.Mensaje);
                break;
            case "ack":
                i.Mensaje!.Tipo.Should().Be(TipoMensajeAprs.Confirmacion);
                i.Mensaje.NumeroConfirmado.Should().Be(r.Dato);
                break;
            case "rej":
                i.Mensaje!.Tipo.Should().Be(TipoMensajeAprs.Rechazo);
                i.Mensaje.NumeroConfirmado.Should().Be(r.Dato);
                break;
            case "obj":
            case "item":
                i.Objeto.Should().NotBeNull(r.Linea);
                string[] o = r.Dato!.Split('|');
                i.Objeto!.Nombre.Should().Be(o[0]);
                i.Objeto.Vivo.Should().Be(o[1] == "1");
                i.Objeto.Coordenadas.Latitud.Should().BeApproximately(r.Lat!.Value, 0.001);
                i.Objeto.Coordenadas.Longitud.Should().BeApproximately(r.Lon!.Value, 0.001);
                i.Posicion.Should().BeNull("la posicion de un objeto no es la de la estacion que lo emite");
                break;
            case "meteo":
                i.Meteorologia.Should().NotBeNull(r.Linea);
                i.Meteorologia!.TemperaturaC.Should().BeApproximately(r.Numero!.Value, 0.1);
                if (r.Lat is not null)
                {
                    i.Meteorologia.Coordenadas!.Value.Latitud.Should().BeApproximately(r.Lat.Value, 0.001);
                }

                break;
            case "estado":
                i.Estado.Should().NotBeNull();
                i.Estado!.Texto.Should().Be(r.Dato);
                break;
            case "telem":
                i.Telemetria.Should().NotBeNull();
                string[] t = r.Dato!.Split('|');
                i.Telemetria!.Secuencia.Should().Be(t[0]);
                i.Telemetria.Bits.Should().Be(t[1]);
                break;
            default:
                throw new InvalidOperationException("Clase desconocida " + r.Clase);
        }
    }

    [Fact]
    public void Interpretar_ConUnaPosicionFueraDeRango_MarcaLaPosicionComoInvalidaSinLanzar()
    {
        // Arrange
        PaqueteAprs paquete = ParserAprs.ParsearPaquete("EA4ABC-9>APRS:!9959.00N/19959.00W>x")!;

        // Act
        InterpretacionAprs i = _interprete.Interpretar(paquete);

        // Assert
        i.Posicion.Should().BeNull();
        i.PosicionInvalida.Should().BeTrue();
    }

    [Fact]
    public void Interpretar_ConUnFormatoDesconocido_DevuelveVaciaYElTextoSeConservaEnElPaquete()
    {
        // Arrange
        PaqueteAprs paquete = ParserAprs.ParsearPaquete("EA4ABC-9>APRS:Zformato que nadie conoce")!;

        // Act
        InterpretacionAprs i = _interprete.Interpretar(paquete);

        // Assert
        i.Should().Be(InterpretacionAprs.Vacia);
        paquete.Contenido.Should().Be("Zformato que nadie conoce");
    }

    [Theory]
    [InlineData("!4025.00N/00341.0")]
    [InlineData(";REFUGIO")]
    [InlineData(")AB")]
    [InlineData("T#12,1,2")]
    [InlineData("_1009")]
    [InlineData(":corto")]
    public void Interpretar_ConTramasTruncadas_NoLanzaNada(string contenido)
    {
        // Arrange
        PaqueteAprs paquete = new(new Indicativo("EA4ABC"), "APRS", Array.Empty<string>(), TipoPaqueteAprs.Estado, contenido, DateTime.UtcNow);

        // Act
        Func<InterpretacionAprs> accion = () => _interprete.Interpretar(paquete);

        // Assert
        accion.Should().NotThrow();
    }

    [Fact]
    public void Constructor_PosicionComprimida_SeLeeDeVueltaConElParser()
    {
        // Arrange
        string info = ConstructorPaquetesAprs.Posicion(new Coordenadas(40.4168, -3.7038), '>', '/', "x", 0, true);

        // Act
        PosicionAprs? posicion = ParserAprs.ParsearPosicion(info);

        // Assert
        posicion!.Coordenadas.Latitud.Should().BeApproximately(40.4168, 0.0001);
        posicion.Coordenadas.Longitud.Should().BeApproximately(-3.7038, 0.0001);
    }

    [Fact]
    public void Constructor_PosicionConAmbiguedad_SeLeeDeVueltaConElParserComoCentroDelCuadro()
    {
        // Arrange: con la ambiguedad 4 los digitos ocultos son espacios y el parser (sin ambiguedad) no los lee: se descarta, no se rompe
        string info = ConstructorPaquetesAprs.Posicion(new Coordenadas(40.4168, -3.7038), '>', '/', "x", 4);

        // Act
        Func<PosicionAprs?> accion = () => ParserAprs.ParsearPosicion(info);

        // Assert
        accion.Should().NotThrow();
        info.Should().StartWith("=40  .  N/003  .  W");
    }

    [Fact]
    public void Conversion_DeUnaTramaDeRadioATexto_ConservaLaRutaYElParserLaLeeConSuVariante()
    {
        // Arrange
        TramaAx25 trama = TramaAx25.CrearUi(
            new DireccionAx25("APRS"),
            new DireccionAx25("EA4ABC", 9),
            new[] { new DireccionAx25("DIGI", 0, true), new DireccionAx25("WIDE2", 1) },
            Encoding.Latin1.GetBytes("!4025.00N/00341.00W>x"));

        // Act
        PaqueteAprs? paquete = ParserAprs.ParsearPaquete(ConversorAx25.ATexto(trama));

        // Assert
        paquete.Should().NotBeNull();
        paquete!.Ssid.Should().Be(9);
        paquete.Ruta.Should().Equal("DIGI*", "WIDE2-1");
    }
}
