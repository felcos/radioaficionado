using FluentAssertions;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Dominio.Tests.Packet;

/// <summary>Identificadores de APRS, mensajes con confirmacion, Mic-E, meteorologia, telemetria y estado.</summary>
public sealed class InterpreteAprsTests
{
    [Theory]
    [InlineData("EA4ABC-9", "EA4ABC", 9)]
    [InlineData("EA4ABC", "EA4ABC", 0)]
    [InlineData("BLN1", "BLN1", 0)]
    [InlineData("NWS-TOR", "NWS-TOR", 0)]
    [InlineData("ansrvr", "ANSRVR", 0)]
    [InlineData("EA4ABC-15", "EA4ABC", 15)]
    public void IdentificadorAprs_TryParse_AceptaIndicativosConVarianteYNombresLibres(string texto, string nombre, int variante)
    {
        // Act
        bool valido = IdentificadorAprs.TryParse(texto, out IdentificadorAprs identificador);

        // Assert
        valido.Should().BeTrue();
        identificador.Nombre.Should().Be(nombre);
        identificador.Variante.Should().Be(variante);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("DEMASIADOLARGO")]
    [InlineData("EA4:ABC")]
    [InlineData("EA4 ABC")]
    public void IdentificadorAprs_TryParse_RechazaLoQueNoEsUnNombreValido(string texto)
    {
        // Act
        bool valido = IdentificadorAprs.TryParse(texto, out _);

        // Assert
        valido.Should().BeFalse();
    }

    [Fact]
    public void IdentificadorAprs_Texto_NoPoneLaVarianteCeroYMarcaElRepetido()
    {
        // Assert
        new IdentificadorAprs("EA4ABC").Texto.Should().Be("EA4ABC");
        new IdentificadorAprs("EA4ABC", 9, true).ToString().Should().Be("EA4ABC-9*");
    }

    [Fact]
    public void ParsearMensaje_ConNumero_DevuelveDestinatarioTextoYNumero()
    {
        // Act
        MensajeAprsInterpretado? m = InterpreteAprs.ParsearMensaje(":EA4XYZ-7 :Hola que tal{123");

        // Assert
        m.Should().NotBeNull();
        m!.Destinatario.Texto.Should().Be("EA4XYZ-7");
        m.Texto.Should().Be("Hola que tal");
        m.Numero.Should().Be("123");
        m.Tipo.Should().Be(TipoMensajeAprs.Mensaje);
    }

    [Fact]
    public void ParsearMensaje_ConConfirmacionEnLineaDelFormatoNuevo_UsaElNumeroAntesDeLaLlaveDeCierre()
    {
        // Act
        MensajeAprsInterpretado? m = InterpreteAprs.ParsearMensaje(":EA4XYZ   :Texto{12}34");

        // Assert
        m!.Numero.Should().Be("12");
    }

    [Theory]
    [InlineData(":EA4ABC-9 :ack123", TipoMensajeAprs.Confirmacion, "123")]
    [InlineData(":EA4ABC-9 :rej7", TipoMensajeAprs.Rechazo, "7")]
    public void ParsearMensaje_ConAckORej_DevuelveElNumeroConfirmado(string contenido, TipoMensajeAprs tipo, string numero)
    {
        // Act
        MensajeAprsInterpretado? m = InterpreteAprs.ParsearMensaje(contenido);

        // Assert
        m!.Tipo.Should().Be(tipo);
        m.NumeroConfirmado.Should().Be(numero);
    }

    [Fact]
    public void ParsearMensaje_ConUnTextoQueEmpiezaPorAckPeroTieneEspacios_EsUnMensajeNormal()
    {
        // Act
        MensajeAprsInterpretado? m = InterpreteAprs.ParsearMensaje(":EA4ABC   :ack me ahora");

        // Assert
        m!.Tipo.Should().Be(TipoMensajeAprs.Mensaje);
    }

    [Theory]
    [InlineData("")]
    [InlineData(":corto")]
    [InlineData("!4025.00N/00341.00W>")]
    [InlineData(":EA4ABC   sin dos puntos")]
    public void ParsearMensaje_ConFormatoInvalido_DevuelveNull(string contenido)
    {
        // Act / Assert
        InterpreteAprs.ParsearMensaje(contenido).Should().BeNull();
    }

    [Fact]
    public void ParsearMensaje_ConDestinatarioBoletin_EsBoletin()
    {
        // Act
        MensajeAprsInterpretado? m = InterpreteAprs.ParsearMensaje(":BLN1     :Boletin de prueba");

        // Assert
        m!.Tipo.Should().Be(TipoMensajeAprs.Boletin);
    }

    [Fact]
    public void DecodificarMicE_ConElVectorDeReferencia_DaCoordenadasRumboYVelocidad()
    {
        // Arrange: 33 25.64 N, 112 07.74 W, 20 nudos, rumbo 251
        string destino = "332UV4";
        string info = "`(#f\u001e\u001eO>/";

        // Act
        PosicionAprs? p = InterpreteAprs.DecodificarMicE(destino, info);

        // Assert
        p.Should().NotBeNull();
        p!.Coordenadas.Latitud.Should().BeApproximately(33.0 + (25.64 / 60.0), 0.0001);
        p.Coordenadas.Longitud.Should().BeApproximately(-(112.0 + (7.74 / 60.0)), 0.0001);
        p.Velocidad.Should().Be(20);
        p.Rumbo.Should().Be(251);
        p.Simbolo.Should().Be('>');
        p.Tabla.Should().Be('/');
    }

    [Fact]
    public void DecodificarMicE_ConSurYEste_CambiaLosSignos()
    {
        // Act
        PosicionAprs? p = InterpreteAprs.DecodificarMicE("33256T", "`(#f\u001e\u001eO>/");

        // Assert
        p!.Coordenadas.Latitud.Should().BeApproximately(-(33.0 + (25.64 / 60.0)), 0.0001);
        p.Coordenadas.Longitud.Should().BeApproximately(12.0 + (7.74 / 60.0), 0.0001);
    }

    [Fact]
    public void DecodificarMicE_ConLongitudDeUnaCifra_AplicaLaRegla190()
    {
        // Act
        PosicionAprs? p = InterpreteAprs.DecodificarMicE("33256T", "`ß:\u001c\u001e\u001eO>/");

        // Assert
        p!.Coordenadas.Longitud.Should().BeApproximately(5.5, 0.0001);
    }

    [Fact]
    public void DecodificarMicE_ConVelocidadYRumboQueDesbordan_LosNormaliza()
    {
        // Act
        PosicionAprs? velocidad = InterpreteAprs.DecodificarMicE("332UV4", "`(#fn\u001eO>/");
        PosicionAprs? rumbo = InterpreteAprs.DecodificarMicE("332UV4", "`(#f\u001e\"O>/");

        // Assert
        velocidad!.Velocidad.Should().Be(20);
        velocidad.Rumbo.Should().Be(251);
        rumbo!.Rumbo.Should().Be(251);
    }

    [Fact]
    public void DecodificarMicE_ConAltitudEnElComentario_LaLeeYLaQuitaDelComentario()
    {
        // Act
        PosicionAprs? p = InterpreteAprs.DecodificarMicE("332UV4", "`(#f\u001e\u001eO>/\"3r}Hola");

        // Assert
        p!.Altitud.Should().Be(0);
        p.Comentario.Should().Be("Hola");
    }

    [Theory]
    [InlineData("MNOPQR", "`(#f\u001e\u001eO>/")]
    [InlineData("332UV4", "!4025.00N/00341.00W>")]
    [InlineData("332UV", "`(#f\u001e\u001eO>/")]
    [InlineData("332UV4", "`(#f")]
    public void EsMicE_ConUnaFormaQueNoLoEs_DevuelveFalse(string destino, string info)
    {
        // Act / Assert
        InterpreteAprs.EsMicE(destino, info).Should().BeFalse();
    }

    [Fact]
    public void ParsearMeteorologia_SinPosicion_LeeTodosLosCampos()
    {
        // Act
        MeteorologiaAprs? w = InterpreteAprs.ParsearMeteorologia("_10090556c220s004g005t077r000p000P000h50b09900");

        // Assert
        w.Should().NotBeNull();
        w!.DireccionVientoGrados.Should().Be(220);
        w.VelocidadVientoMph.Should().Be(4);
        w.RachaMph.Should().Be(5);
        w.TemperaturaF.Should().Be(77);
        w.TemperaturaC.Should().Be(25);
        w.HumedadPorcentaje.Should().Be(50);
        w.PresionHpa.Should().Be(990.0);
        w.Coordenadas.Should().BeNull();
    }

    [Fact]
    public void ParsearMeteorologia_ConPosicion_LeeLaPosicionYElVientoConBarra()
    {
        // Act
        MeteorologiaAprs? w = InterpreteAprs.ParsearMeteorologia("!4120.10N/00210.20E_220/004g005t077r000p000P000h50b09900");

        // Assert
        w!.Coordenadas!.Value.Latitud.Should().BeApproximately(41.33497, 0.0001);
        w.DireccionVientoGrados.Should().Be(220);
        w.VelocidadVientoMph.Should().Be(4);
    }

    [Fact]
    public void ParsearMeteorologia_ConHumedadCeroYTemperaturaNegativa_Interpreta100YElSigno()
    {
        // Act
        MeteorologiaAprs? w = InterpreteAprs.ParsearMeteorologia("_10090556c000s000g000t-05r000p000P000h00b10132");

        // Assert
        w!.HumedadPorcentaje.Should().Be(100);
        w.TemperaturaF.Should().Be(-5);
        w.PresionHpa.Should().Be(1013.2);
    }

    [Fact]
    public void ParsearMeteorologia_ConCamposNoDisponibles_LosDejaNulos()
    {
        // Act
        MeteorologiaAprs? w = InterpreteAprs.ParsearMeteorologia("_10090556c...s...g...t068r...p...P...h..b.....");

        // Assert
        w!.TemperaturaF.Should().Be(68);
        w.DireccionVientoGrados.Should().BeNull();
        w.PresionHpa.Should().BeNull();
    }

    [Fact]
    public void ParsearMeteorologia_ConUnaPosicionQueNoEsMeteorologia_DevuelveNull()
    {
        // Act / Assert
        InterpreteAprs.ParsearMeteorologia("!4025.00N/00341.00W>Prueba").Should().BeNull();
    }

    [Fact]
    public void ParsearTelemetria_ConUnaTramaCompleta_LeeSecuenciaAnalogicosYBits()
    {
        // Act
        TelemetriaAprs? t = InterpreteAprs.ParsearTelemetria("T#005,199,000,255,073,123,01101001");

        // Assert
        t!.Secuencia.Should().Be("005");
        t.Analogicos.Should().Equal(199, 0, 255, 73, 123);
        t.Bits.Should().Be("01101001");
    }

    [Theory]
    [InlineData("T#005,199,000,255,073")]
    [InlineData("T#005,199,000,255,073,999,01101001")]
    [InlineData("T#005,199,000,255,073,123,0110100x")]
    [InlineData("X#005,1,2,3,4,5,00000000")]
    public void ParsearTelemetria_ConFormatoInvalido_DevuelveNull(string contenido)
    {
        // Act / Assert
        InterpreteAprs.ParsearTelemetria(contenido).Should().BeNull();
    }

    [Fact]
    public void ParsearEstado_ConMarcaDeHora_LaSeparaDelTexto()
    {
        // Act
        EstadoAprs? e = InterpreteAprs.ParsearEstado(">092345zEn ruta");

        // Assert
        e!.Hora.Should().Be("092345z");
        e.Texto.Should().Be("En ruta");
    }

    [Fact]
    public void ParsearEstado_SinMarcaDeHora_DevuelveSoloElTexto()
    {
        // Act
        EstadoAprs? e = InterpreteAprs.ParsearEstado(">Disponible");

        // Assert
        e!.Hora.Should().BeNull();
        e.Texto.Should().Be("Disponible");
    }

    [Fact]
    public void ValidadorConfiguracionPacket_ConLosValoresPorDefecto_NoDaProblemas()
    {
        // Act
        IReadOnlyList<ProblemaConfiguracion> problemas = ValidadorConfiguracionPacket.Validar(new ConfiguracionPacket());

        // Assert
        problemas.Should().BeEmpty();
    }

    [Fact]
    public void ConfiguracionPacket_PorDefecto_TodoLoQueTransmiteEstaDesactivado()
    {
        // Act
        ConfiguracionPacket c = new();

        // Assert
        c.Transmision.Activada.Should().BeFalse();
        c.Transmision.AvisoLegalAceptado.Should().BeFalse();
        c.Baliza.Activa.Should().BeFalse();
        c.Digipeater.Activo.Should().BeFalse();
        c.Igate.Activo.Should().BeFalse();
        c.ConectarAlArrancar.Should().BeFalse();
        c.Baliza.IntervaloMinimoMinutos.Should().Be(10);
    }

    [Theory]
    [InlineData("tnc.puerto")]
    [InlineData("tnc.host")]
    [InlineData("tnc.puertoSerie")]
    [InlineData("baliza.ambiguedad")]
    [InlineData("baliza.ruta")]
    [InlineData("digipeater.alias")]
    public void ValidadorConfiguracionPacket_ConValoresMalos_SenalaElCampo(string campo)
    {
        // Arrange
        ConfiguracionPacket c = new();
        switch (campo)
        {
            case "tnc.puerto":
                c.Tnc = new ConfiguracionTnc { Puerto = 70000 };
                break;
            case "tnc.host":
                c.Tnc = new ConfiguracionTnc { Host = "a b;c" };
                break;
            case "tnc.puertoSerie":
                c.Tnc = new ConfiguracionTnc { Tipo = TipoEnlaceTnc.KissSerie, PuertoSerie = "../etc/passwd" };
                break;
            case "baliza.ambiguedad":
                c.Baliza.Ambiguedad = 9;
                break;
            case "baliza.ruta":
                c.Baliza.Ruta = "WIDE1-1,TRESMASDESEISX";
                break;
            case "digipeater.alias":
                c.Digipeater.Alias = new List<string> { "WIDE1-1" };
                break;
        }

        // Act
        IReadOnlyList<ProblemaConfiguracion> problemas = ValidadorConfiguracionPacket.Validar(c);

        // Assert
        problemas.Should().Contain(p => p.Campo == campo);
    }
}
