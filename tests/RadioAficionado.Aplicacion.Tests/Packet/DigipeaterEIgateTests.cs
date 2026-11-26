using FluentAssertions;
using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Aplicacion.Tests.Interoperabilidad;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Tests.Packet;

/// <summary>Reglas del digipeater y del iGate: solo lo permitido, una vez, sin bucles y respetando lo que no es pasable.</summary>
public sealed class DigipeaterEIgateTests
{
    private readonly RelojFalso _reloj = new(AyudantesPacket.Inicio);
    private readonly EstacionFalsa _estacion = new();
    private readonly ControladorFalso _controlador = new();
    private readonly EmisorFalso _emisor = new();
    private ConfiguracionPacket _config = AyudantesPacket.ConfiguracionActiva();

    private ServicioDigipeater CrearDigipeater(bool activo = true, params string[] alias)
    {
        _config.Digipeater.Activo = activo;
        if (alias.Length > 0)
        {
            _config.Digipeater.Alias = alias.ToList();
        }

        return new ServicioDigipeater(() => _config, _estacion, _controlador, _reloj);
    }

    // ---------------------------------------------------------------- digipeater

    [Theory]
    [InlineData("EB1OTR>APRS,WIDE1-1:!4025.00N/00341.00W>x", "EB1OTR>APRS,EA4ABC*:!4025.00N/00341.00W>x")]
    [InlineData("EB1OTR>APRS,WIDE1-1,WIDE2-1:!4025.00N/00341.00W>x", "EB1OTR>APRS,EA4ABC*,WIDE2-1:!4025.00N/00341.00W>x")]
    [InlineData("EB1OTR>APRS,DIGI1*,WIDE1-1:!4025.00N/00341.00W>x", "EB1OTR>APRS,DIGI1,EA4ABC*:!4025.00N/00341.00W>x")]
    [InlineData("EB1OTR>APRS,EA4ABC:!4025.00N/00341.00W>x", "EB1OTR>APRS,EA4ABC*:!4025.00N/00341.00W>x")]
    public void Decidir_ConUnaRutaAplicable_RetransmiteConLaRutaActualizada(string entrada, string esperada)
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater();

        // Act
        DecisionDigipeater d = digipeater.Decidir(AyudantesPacket.TramaAx(entrada));

        // Assert
        d.Retransmitir.Should().BeTrue();
        ConversorAx25.ATexto(d.Trama!).Should().Be(esperada);
    }

    [Fact]
    public void Decidir_ConWide2Dos_InsertaElIndicativoPropioYDecrementa()
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater(true, "WIDE1", "WIDE2");

        // Act
        DecisionDigipeater d = digipeater.Decidir(AyudantesPacket.TramaAx("EB1OTR>APRS,WIDE2-2:!4025.00N/00341.00W>x"));

        // Assert
        ConversorAx25.ATexto(d.Trama!).Should().Be("EB1OTR>APRS,EA4ABC*,WIDE2-1:!4025.00N/00341.00W>x");
    }

    [Fact]
    public void Decidir_ConElDigipeaterDesactivado_NuncaRetransmite()
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater(activo: false);

        // Act
        DecisionDigipeater d = digipeater.Decidir(AyudantesPacket.TramaAx("EB1OTR>APRS,WIDE1-1:!4025.00N/00341.00W>x"));

        // Assert
        d.Retransmitir.Should().BeFalse();
        d.Motivo.Should().Be("desactivado");
    }

    [Fact]
    public void Decidir_ConLaTramaYaRetransmitidaEnLosUltimos30Segundos_NoLaRepite()
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater();
        TramaAx25 trama = AyudantesPacket.TramaAx("EB1OTR>APRS,WIDE1-1:!4025.00N/00341.00W>x");
        digipeater.Decidir(trama);

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(29));
        DecisionDigipeater dentro = digipeater.Decidir(trama);
        _reloj.Avanzar(TimeSpan.FromSeconds(2));
        DecisionDigipeater fuera = digipeater.Decidir(trama);

        // Assert
        dentro.Retransmitir.Should().BeFalse();
        dentro.Motivo.Should().Be("duplicada");
        fuera.Retransmitir.Should().BeTrue();
    }

    [Fact]
    public void Decidir_ConLaMismaInformacionPorOtraRuta_LaTrataComoDuplicada()
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater();
        digipeater.Decidir(AyudantesPacket.TramaAx("EB1OTR>APRS,WIDE1-1:!4025.00N/00341.00W>x"));

        // Act
        DecisionDigipeater d = digipeater.Decidir(AyudantesPacket.TramaAx("EB1OTR>APRS,WIDE1-1,WIDE2-1:!4025.00N/00341.00W>x"));

        // Assert
        d.Motivo.Should().Be("duplicada");
    }

    [Fact]
    public void Decidir_ConLaRutaQueYaIncluyeElIndicativoPropioComoUsado_NoRetransmite()
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater();

        // Act
        DecisionDigipeater d = digipeater.Decidir(AyudantesPacket.TramaAx("EB1OTR>APRS,EA4ABC*,WIDE2-1:!4025.00N/00341.00W>x"));

        // Assert
        d.Retransmitir.Should().BeFalse();
        d.Motivo.Should().Be("ya_repetida_por_mi");
    }

    [Theory]
    [InlineData("EA4ABC>APRS,WIDE1-1:!4025.00N/00341.00W>x", "propia")]
    [InlineData("EB1OTR>APRS:!4025.00N/00341.00W>x", "ruta_completa")]
    [InlineData("EB1OTR>APRS,WIDE1*:!4025.00N/00341.00W>x", "ruta_completa")]
    [InlineData("EB1OTR>APRS,RELAY-1:!4025.00N/00341.00W>x", "sin_alias")]
    [InlineData("EB1OTR>APRS,WIDE2-1:!4025.00N/00341.00W>x", "sin_alias")]
    [InlineData("EB1OTR>APRS,WIDE1-0:!4025.00N/00341.00W>x", "sin_alias")]
    public void Decidir_ConTramasQueNoDebenRetransmitirse_ExplicaElMotivo(string entrada, string motivo)
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater();

        // Act
        DecisionDigipeater d = digipeater.Decidir(AyudantesPacket.TramaAx(entrada));

        // Assert
        d.Retransmitir.Should().BeFalse();
        d.Motivo.Should().Be(motivo);
    }

    [Fact]
    public void Decidir_ConUnaRutaAbusiva_NoLaRetransmite()
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater(true, "WIDE1", "WIDE7");

        // Act
        DecisionDigipeater d = digipeater.Decidir(AyudantesPacket.TramaAx("EB1OTR>APRS,WIDE7-7:!4025.00N/00341.00W>x"));

        // Assert
        d.Motivo.Should().Be("ruta_abusiva");
    }

    [Fact]
    public void Decidir_ConMasTramasQueElLimitePorMinuto_DescartaLasSobrantes()
    {
        // Arrange
        _config.Digipeater.MaximoPorMinuto = 2;
        ServicioDigipeater digipeater = CrearDigipeater();

        // Act
        List<DecisionDigipeater> decisiones = Enumerable.Range(0, 4)
            .Select(i => digipeater.Decidir(AyudantesPacket.TramaAx("EB1OT" + (char)('A' + i) + ">APRS,WIDE1-1:!4025.00N/00341.00W>x")))
            .ToList();

        // Assert
        decisiones.Select(d => d.Retransmitir).Should().Equal(true, true, false, false);
        decisiones[2].Motivo.Should().Be("limite_por_minuto");
    }

    [Fact]
    public async Task ProcesarAsync_ConUnaTramaAplicable_LaRetransmiteUnaSolaVezPorElControlador()
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater();
        byte[] bytes = AyudantesPacket.Trama("EB1OTR>APRS,WIDE1-1:!4025.00N/00341.00W>x");

        // Act
        DecisionDigipeater primera = await digipeater.ProcesarAsync(bytes);
        DecisionDigipeater segunda = await digipeater.ProcesarAsync(bytes);

        // Assert
        primera.Retransmitir.Should().BeTrue();
        segunda.Retransmitir.Should().BeFalse();
        _controlador.Transmitidas.Should().ContainSingle().Which.Origen.Should().Be(OrigenTransmision.Digipeater);
        digipeater.Retransmitidas.Should().Be(1);
    }

    [Fact]
    public async Task ProcesarAsync_ConLaTransmisionNoPermitida_NoRetransmiteNada()
    {
        // Arrange
        ServicioDigipeater digipeater = CrearDigipeater();
        _controlador.Permiso = new ResultadoTransmision(false, MotivoDenegacionTransmision.Desactivada);

        // Act
        DecisionDigipeater d = await digipeater.ProcesarAsync(AyudantesPacket.Trama("EB1OTR>APRS,WIDE1-1:!4025.00N/00341.00W>x"));

        // Assert
        d.Retransmitir.Should().BeFalse();
        _controlador.Transmitidas.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- iGate

    private ServicioIgate CrearIgate(bool activo = true, ConcentradorAprs? concentrador = null)
    {
        _config.Igate.Activo = activo;
        return new ServicioIgate(() => _config, _estacion, concentrador ?? new ConcentradorAprs(new InterpreteFalso(), () => _config, _reloj), _emisor, _controlador, _reloj);
    }

    [Fact]
    public void DecidirRadioAInternet_ConUnaTramaPasable_ConstruyeLaLineaQarConElIgate()
    {
        // Arrange
        ServicioIgate igate = CrearIgate();

        // Act
        DecisionIgate d = igate.DecidirRadioAInternet(AyudantesPacket.TramaAx("EB1OTR-9>APRS,DIGI1*,WIDE2-1:!4025.00N/00341.00W>x"));

        // Assert
        d.Pasar.Should().BeTrue();
        d.Linea.Should().Be("EB1OTR-9>APRS,DIGI1*,qAR,EA4ABC-10:!4025.00N/00341.00W>x");
    }

    [Fact]
    public void DecidirRadioAInternet_ConElIgateDesactivado_NoPasaNada()
    {
        // Arrange
        ServicioIgate igate = CrearIgate(activo: false);

        // Act
        DecisionIgate d = igate.DecidirRadioAInternet(AyudantesPacket.TramaAx("EB1OTR>APRS:!4025.00N/00341.00W>x"));

        // Assert
        d.Pasar.Should().BeFalse();
        d.Motivo.Should().Be("desactivado");
    }

    public static IEnumerable<object[]> VeinteCasosNoPasables()
    {
        string[] marcas = { "TCPIP", "TCPXX", "NOGATE", "RFONLY" };
        for (int i = 0; i < marcas.Length; i++)
        {
            yield return new object[] { "EB1OTR>APRS," + marcas[i] + ":!4025.00N/00341.00W>x" };
            yield return new object[] { "EB1OTR>APRS,WIDE1-1," + marcas[i] + ":!4025.00N/00341.00W>x" };
            yield return new object[] { "EB1OTR>APRS,DIGI1*," + marcas[i].ToLowerInvariant() + ":!4025.00N/00341.00W>x" };
            yield return new object[] { "EB1OTR>APRS," + marcas[i] + "*,WIDE2-1:>estado" };
            yield return new object[] { "EB1OTR-7>" + marcas[i] + ":!4025.00N/00341.00W>x" };
        }
    }

    [Fact]
    public void VeinteCasosNoPasables_SonVeinteYDistintos()
    {
        // Act
        List<string> casos = VeinteCasosNoPasables().Select(c => (string)c[0]).ToList();

        // Assert
        casos.Should().HaveCount(20);
        casos.Distinct().Should().HaveCount(20);
    }

    [Theory]
    [MemberData(nameof(VeinteCasosNoPasables))]
    public void DecidirRadioAInternet_ConLasMarcasDeNoPasable_NoPasaALaRed(string entrada)
    {
        // Arrange
        ServicioIgate igate = CrearIgate();

        // Act
        DecisionIgate d = igate.DecidirRadioAInternet(AyudantesPacket.TramaAx(entrada));

        // Assert
        d.Pasar.Should().BeFalse();
        d.Motivo.Should().Be("no_pasable");
        d.Linea.Should().BeNull();
    }

    [Theory]
    [InlineData("EB1OTR>APRS:}EA1XYZ>APRS,TCPIP,IGATE*:!4025.00N/00341.00W>x", "terceros")]
    [InlineData("EA4ABC-10>APRS:!4025.00N/00341.00W>x", "propia")]
    public void DecidirRadioAInternet_ConTercerosOTramaPropia_NoLaPasa(string entrada, string motivo)
    {
        // Arrange
        ServicioIgate igate = CrearIgate();

        // Act
        DecisionIgate d = igate.DecidirRadioAInternet(AyudantesPacket.TramaAx(entrada));

        // Assert
        d.Pasar.Should().BeFalse();
        d.Motivo.Should().Be(motivo);
    }

    [Fact]
    public void DecidirRadioAInternet_ConMasTramasQueElLimitePorMinuto_DescartaLasSobrantes()
    {
        // Arrange
        _config.Igate.MaximoPorMinuto = 2;
        ServicioIgate igate = CrearIgate();

        // Act
        List<bool> pasadas = Enumerable.Range(0, 4).Select(i => igate.DecidirRadioAInternet(AyudantesPacket.TramaAx("EB1OTR>APRS:>estado" + i)).Pasar).ToList();

        // Assert
        pasadas.Should().Equal(true, true, false, false);
    }

    private static PaqueteAprs PaqueteInternet(string origen, string contenido)
    {
        return new PaqueteAprs(new Indicativo(origen), "APRS", new[] { "TCPIP*" }, TipoPaqueteAprs.Mensaje, contenido, DateTime.UtcNow, null, FuentePaquete.Internet);
    }

    private ConcentradorAprs ConcentradorConEstacionLocal(string origen, int? ssid)
    {
        ConcentradorAprs concentrador = new(new InterpreteFalso(), () => _config, _reloj);
        concentrador.Procesar(new PaqueteAprs(new Indicativo(origen), "APRS", Array.Empty<string>(), TipoPaqueteAprs.Posicion, "x", DateTime.UtcNow, ssid, FuentePaquete.Radio));
        return concentrador;
    }

    [Fact]
    public void DecidirInternetARadio_ConUnMensajeParaUnaEstacionOidaPorRadio_LoPasaComoTerceros()
    {
        // Arrange
        ServicioIgate igate = CrearIgate(concentrador: ConcentradorConEstacionLocal("EA4XYZ", 7));
        PaqueteAprs paquete = PaqueteInternet("EB1OTR", ":EA4XYZ-7 :Hola{3");

        // Act
        DecisionIgate d = igate.DecidirInternetARadio(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido));

        // Assert
        d.Pasar.Should().BeTrue();
        d.Linea.Should().Be("}EB1OTR>APRS,TCPIP,EA4ABC-10*::EA4XYZ-7 :Hola{3");
    }

    [Fact]
    public void DecidirInternetARadio_ConUnMensajeParaUnaEstacionNoOidaLocalmente_NoLoPasa()
    {
        // Arrange
        ServicioIgate igate = CrearIgate(concentrador: ConcentradorConEstacionLocal("EA4XYZ", 7));
        PaqueteAprs paquete = PaqueteInternet("EB1OTR", ":EC9NOP-1 :Hola{3");

        // Act
        DecisionIgate d = igate.DecidirInternetARadio(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido));

        // Assert
        d.Pasar.Should().BeFalse();
        d.Motivo.Should().Be("no_local");
    }

    [Fact]
    public void DecidirInternetARadio_ConLaEstacionOidaHaceMasDeLaVentana_NoLoPasa()
    {
        // Arrange
        ServicioIgate igate = CrearIgate(concentrador: ConcentradorConEstacionLocal("EA4XYZ", 7));
        _reloj.Avanzar(TimeSpan.FromMinutes(31));
        PaqueteAprs paquete = PaqueteInternet("EB1OTR", ":EA4XYZ-7 :Hola{3");

        // Act
        DecisionIgate d = igate.DecidirInternetARadio(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido));

        // Assert
        d.Motivo.Should().Be("no_local");
    }

    [Fact]
    public void DecidirInternetARadio_ConUnPaqueteQueNoEsMensaje_NoLoPasa()
    {
        // Arrange
        ServicioIgate igate = CrearIgate(concentrador: ConcentradorConEstacionLocal("EA4XYZ", 7));

        // Act
        DecisionIgate d = igate.DecidirInternetARadio(PaqueteInternet("EB1OTR", "!4025.00N/00341.00W>x"), null);

        // Assert
        d.Motivo.Should().Be("no_mensaje");
    }

    [Fact]
    public void DecidirInternetARadio_ConElRemitenteTambienOidoPorRadio_NoLoPasa()
    {
        // Arrange
        ConcentradorAprs concentrador = ConcentradorConEstacionLocal("EA4XYZ", 7);
        concentrador.Procesar(new PaqueteAprs(new Indicativo("EB1OTR"), "APRS", Array.Empty<string>(), TipoPaqueteAprs.Posicion, "x", DateTime.UtcNow, null, FuentePaquete.Radio));
        ServicioIgate igate = CrearIgate(concentrador: concentrador);
        PaqueteAprs paquete = PaqueteInternet("EB1OTR", ":EA4XYZ-7 :Hola{3");

        // Act
        DecisionIgate d = igate.DecidirInternetARadio(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido));

        // Assert
        d.Motivo.Should().Be("origen_local");
    }

    [Fact]
    public void DecidirInternetARadio_ConInternetARadioDesactivado_NoPasaNada()
    {
        // Arrange
        _config.Igate.InternetARadio = false;
        ServicioIgate igate = CrearIgate(concentrador: ConcentradorConEstacionLocal("EA4XYZ", 7));
        PaqueteAprs paquete = PaqueteInternet("EB1OTR", ":EA4XYZ-7 :Hola{3");

        // Act
        DecisionIgate d = igate.DecidirInternetARadio(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido));

        // Assert
        d.Pasar.Should().BeFalse();
    }

    [Fact]
    public async Task ProcesarInternetARadioAsync_ConUnMensajeLocal_TransmitePorElEmisorConOrigenIgateYSinRuta()
    {
        // Arrange
        ServicioIgate igate = CrearIgate(concentrador: ConcentradorConEstacionLocal("EA4XYZ", 7));
        PaqueteAprs paquete = PaqueteInternet("EB1OTR", ":EA4XYZ-7 :Hola{3");

        // Act
        DecisionIgate d = await igate.ProcesarInternetARadioAsync(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido));

        // Assert
        d.Pasar.Should().BeTrue();
        _emisor.Peticiones.Should().ContainSingle();
        _emisor.Peticiones[0].Origen.Should().Be(OrigenTransmision.Igate);
        _emisor.Peticiones[0].Ruta.Should().BeEmpty();
        _emisor.Peticiones[0].Ssid.Should().Be(10);
        igate.PasadasARadio.Should().Be(1);
    }

    [Fact]
    public async Task ProcesarInternetARadioAsync_ConLaTransmisionNoPermitida_NoTransmite()
    {
        // Arrange
        ServicioIgate igate = CrearIgate(concentrador: ConcentradorConEstacionLocal("EA4XYZ", 7));
        _controlador.Permiso = new ResultadoTransmision(false, MotivoDenegacionTransmision.Desactivada);
        PaqueteAprs paquete = PaqueteInternet("EB1OTR", ":EA4XYZ-7 :Hola{3");

        // Act
        DecisionIgate d = await igate.ProcesarInternetARadioAsync(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido));

        // Assert
        d.Pasar.Should().BeFalse();
        _emisor.Peticiones.Should().BeEmpty();
    }
}
