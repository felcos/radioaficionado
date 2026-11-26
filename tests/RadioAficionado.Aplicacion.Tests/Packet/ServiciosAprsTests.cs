using System.Text;
using FluentAssertions;
using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Aplicacion.Tests.Interoperabilidad;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Tests.Packet;

/// <summary>Constructor de paquetes, baliza, mensajes con confirmacion, concentrador y reproductor de capturas.</summary>
public sealed class ServiciosAprsTests
{
    private readonly RelojFalso _reloj = new(AyudantesPacket.Inicio);
    private readonly EstacionFalsa _estacion = new();
    private ConfiguracionPacket _config = AyudantesPacket.ConfiguracionActiva();

    // ---------------------------------------------------------------- constructor de paquetes

    [Fact]
    public void Posicion_ConPrecisionExacta_GeneraElFormatoAprs()
    {
        // Act
        string info = ConstructorPaquetesAprs.Posicion(new Coordenadas(40.4168, -3.7038), '>', '/', "Prueba");

        // Assert
        info.Should().Be("=4025.01N/00342.23W>Prueba");
    }

    [Theory]
    [InlineData(1, "=4025.0 N/00342.2 W>")]
    [InlineData(2, "=4025.  N/00342.  W>")]
    [InlineData(3, "=402 .  N/0034 .  W>")]
    [InlineData(4, "=40  .  N/003  .  W>")]
    public void Posicion_ConAmbiguedad_OcultaLosDigitosMenosSignificativos(int ambiguedad, string esperado)
    {
        // Act
        string info = ConstructorPaquetesAprs.Posicion(new Coordenadas(40.4168, -3.7038), '>', '/', null, ambiguedad);

        // Assert
        info.Should().Be(esperado);
    }

    [Fact]
    public void Posicion_ConAmbiguedadFueraDeRango_Lanza()
    {
        // Act
        Action accion = () => ConstructorPaquetesAprs.Posicion(new Coordenadas(1, 1), '>', '/', null, 5);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Posicion_ConHemisferiosSurYOeste_UsaSYW()
    {
        // Act
        string info = ConstructorPaquetesAprs.Posicion(new Coordenadas(-33.8542, 151.2083), '>', '/', null);

        // Assert
        info.Should().Be("=3351.25S/15112.50E>");
    }

    [Fact]
    public void Posicion_ComprimidaConPrecisionExacta_LlevaElFormatoBase91DeTrece()
    {
        // Act
        string info = ConstructorPaquetesAprs.Posicion(new Coordenadas(49.5, -72.75), '>', '/', "x", comprimida: true);

        // Assert
        info.Should().StartWith("=/5L!!<*e7>");
    }

    [Fact]
    public void Mensaje_RellenaElDestinatarioANueveCaracteresYAnadeElNumero()
    {
        // Act
        string info = ConstructorPaquetesAprs.Mensaje(new IdentificadorAprs("EA4XYZ", 7), "Hola", "12");

        // Assert
        info.Should().Be(":EA4XYZ-7 :Hola{12");
    }

    [Fact]
    public void Mensaje_ConTextoLargoYCaracteresReservados_LoRecortaYLoLimpia()
    {
        // Arrange
        string texto = "a|b~c" + new string('x', 100);

        // Act
        string info = ConstructorPaquetesAprs.Mensaje(new IdentificadorAprs("EA4XYZ"), texto, null);

        // Assert
        info.Should().NotContain("|").And.NotContain("~").And.NotContain("{");
        info.Length.Should().Be(11 + ConstructorPaquetesAprs.MaximoTextoMensaje);
    }

    [Fact]
    public void Confirmacion_GeneraAckConElNumero()
    {
        // Act / Assert
        ConstructorPaquetesAprs.Confirmacion(new IdentificadorAprs("EA4XYZ", 7), "12").Should().Be(":EA4XYZ-7 :ack12");
    }

    [Fact]
    public void Objeto_GeneraNombreDeNueveEstadoHoraYPosicion()
    {
        // Act
        string info = ConstructorPaquetesAprs.Objeto("REFUGIO", true, new DateTime(2026, 11, 25, 9, 23, 45, DateTimeKind.Utc), new Coordenadas(40.4168, -3.7038), 'h', '/', "Refugio");

        // Assert
        info.Should().Be(";REFUGIO  *250923z4025.01N/00342.23Wh" + "Refugio");
    }

    [Fact]
    public void Objeto_ConNombreVacioOLargo_Lanza()
    {
        // Act
        Action accion = () => ConstructorPaquetesAprs.Objeto("DEMASIADOLARGO", true, DateTime.UtcNow, new Coordenadas(0, 0), 'h', '/', null);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void PresetsFrecuenciaAprs_DaLaFrecuenciaDeCadaRegionYDetectaSiElRadioEstaEnOtra()
    {
        // Assert
        PresetsFrecuenciaAprs.Principal(RegionItu.Region1).FrecuenciaHz.Should().Be(144_800_000);
        PresetsFrecuenciaAprs.Principal(RegionItu.Region2).FrecuenciaHz.Should().Be(144_390_000);
        PresetsFrecuenciaAprs.CoincideConRegion(144_800_000, RegionItu.Region1).Should().BeTrue();
        PresetsFrecuenciaAprs.CoincideConRegion(144_390_000, RegionItu.Region1).Should().BeFalse();
    }

    // ---------------------------------------------------------------- baliza

    [Fact]
    public void IntervaloEfectivo_ConUnIntervaloMenorQueElMinimo_AplicaElMinimoYAvisa()
    {
        // Arrange
        ConfiguracionBaliza b = new() { IntervaloMinutos = 3, IntervaloMinimoMinutos = 10 };

        // Act
        TimeSpan intervalo = ServicioBaliza.IntervaloEfectivo(b, out bool minimo);

        // Assert
        intervalo.Should().Be(TimeSpan.FromMinutes(10));
        minimo.Should().BeTrue();
    }

    [Fact]
    public void IntervaloEfectivo_ConUnIntervaloMayor_LoRespeta()
    {
        // Act
        TimeSpan intervalo = ServicioBaliza.IntervaloEfectivo(new ConfiguracionBaliza { IntervaloMinutos = 30 }, out bool minimo);

        // Assert
        intervalo.Should().Be(TimeSpan.FromMinutes(30));
        minimo.Should().BeFalse();
    }

    private (ServicioBaliza Baliza, EmisorFalso Emisor, ControladorFalso Controlador) CrearBaliza()
    {
        EmisorFalso emisor = new();
        ControladorFalso controlador = new();
        ServicioBaliza baliza = new(() => _config, _estacion, emisor, controlador, _reloj);
        return (baliza, emisor, controlador);
    }

    [Fact]
    public async Task TickAsync_ConLaBalizaDesactivada_NoEmiteNada()
    {
        // Arrange
        (ServicioBaliza baliza, EmisorFalso emisor, _) = CrearBaliza();

        // Act
        ResultadoBaliza resultado = await baliza.TickAsync();

        // Assert
        resultado.Should().Be(ResultadoBaliza.NoActiva);
        emisor.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task TickAsync_ConLaBalizaActiva_EmiteConElIntervaloConfigurado()
    {
        // Arrange
        _config.Baliza.Activa = true;
        _config.Baliza.IntervaloMinutos = 15;
        (ServicioBaliza baliza, EmisorFalso emisor, _) = CrearBaliza();

        // Act
        ResultadoBaliza primera = await baliza.TickAsync();
        _reloj.Avanzar(TimeSpan.FromMinutes(14));
        ResultadoBaliza antes = await baliza.TickAsync();
        _reloj.Avanzar(TimeSpan.FromMinutes(1));
        ResultadoBaliza despues = await baliza.TickAsync();

        // Assert
        primera.Should().Be(ResultadoBaliza.Emitida);
        antes.Should().Be(ResultadoBaliza.AunNoToca);
        despues.Should().Be(ResultadoBaliza.Emitida);
        emisor.Peticiones.Should().HaveCount(2);
        emisor.Peticiones[0].Origen.Should().Be(OrigenTransmision.Baliza);
    }

    [Fact]
    public async Task TickAsync_ConUnIntervaloMenorQueElMinimo_NuncaEmiteAntesDelMinimo()
    {
        // Arrange
        _config.Baliza.Activa = true;
        _config.Baliza.IntervaloMinutos = 1;
        _config.Baliza.IntervaloMinimoMinutos = 10;
        (ServicioBaliza baliza, EmisorFalso emisor, _) = CrearBaliza();

        // Act
        await baliza.TickAsync();
        for (int minuto = 1; minuto < 10; minuto++)
        {
            _reloj.Avanzar(TimeSpan.FromMinutes(1));
            await baliza.TickAsync();
        }

        // Assert
        emisor.Peticiones.Should().HaveCount(1);
    }

    [Fact]
    public async Task EmitirAhoraAsync_ConLaUltimaBalizaReciente_RespetaElIntervaloMinimo()
    {
        // Arrange
        _config.Baliza.Activa = true;
        (ServicioBaliza baliza, EmisorFalso emisor, _) = CrearBaliza();
        await baliza.TickAsync();
        _reloj.Avanzar(TimeSpan.FromMinutes(2));

        // Act
        ResultadoBaliza resultado = await baliza.EmitirAhoraAsync();

        // Assert
        resultado.Should().Be(ResultadoBaliza.AunNoToca);
        emisor.Peticiones.Should().HaveCount(1);
    }

    [Fact]
    public async Task TickAsync_ConLaTransmisionNoPermitida_QuedaPausadaYNoEmite()
    {
        // Arrange
        _config.Baliza.Activa = true;
        (ServicioBaliza baliza, EmisorFalso emisor, ControladorFalso controlador) = CrearBaliza();
        controlador.Permiso = new ResultadoTransmision(false, MotivoDenegacionTransmision.Desactivada);

        // Act
        ResultadoBaliza resultado = await baliza.TickAsync();

        // Assert
        resultado.Should().Be(ResultadoBaliza.Pausada);
        emisor.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task TickAsync_TrasUnaPausaLarga_EmiteUnaSolaBalizaAlReanudarYNoLasAtrasadas()
    {
        // Arrange
        _config.Baliza.Activa = true;
        _config.Baliza.IntervaloMinutos = 10;
        (ServicioBaliza baliza, EmisorFalso emisor, ControladorFalso controlador) = CrearBaliza();
        await baliza.TickAsync();
        controlador.Permiso = new ResultadoTransmision(false, MotivoDenegacionTransmision.Reservada, null, "winlink");
        _reloj.Avanzar(TimeSpan.FromHours(2));
        await baliza.TickAsync();

        // Act
        controlador.Permiso = new ResultadoTransmision(true, MotivoDenegacionTransmision.Ninguno);
        ResultadoBaliza primera = await baliza.TickAsync();
        ResultadoBaliza segunda = await baliza.TickAsync();

        // Assert
        primera.Should().Be(ResultadoBaliza.Emitida);
        segunda.Should().Be(ResultadoBaliza.AunNoToca);
        emisor.Peticiones.Should().HaveCount(2);
    }

    [Fact]
    public async Task TickAsync_SinPosicionDeEstacionNiFija_NoEmite()
    {
        // Arrange
        _config.Baliza.Activa = true;
        _estacion.Latitud = null;
        _estacion.Longitud = null;
        (ServicioBaliza baliza, EmisorFalso emisor, _) = CrearBaliza();

        // Act
        ResultadoBaliza resultado = await baliza.TickAsync();

        // Assert
        resultado.Should().Be(ResultadoBaliza.SinPosicion);
        emisor.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public void ConstruirInformacion_ConPrecisionReducida_OcultaLosDigitosEmitidos()
    {
        // Arrange
        _config.Baliza.Ambiguedad = 2;
        _config.Baliza.Latitud = 40.4168;
        _config.Baliza.Longitud = -3.7038;
        (ServicioBaliza baliza, _, _) = CrearBaliza();

        // Act
        string? info = baliza.ConstruirInformacion();

        // Assert
        info.Should().StartWith("=4025.  N/00342.  W");
    }

    // ---------------------------------------------------------------- mensajes

    private (GestorMensajesAprs Gestor, EmisorFalso Emisor, AlmacenMemoria Almacen) CrearGestor(AlmacenMemoria? almacen = null)
    {
        EmisorFalso emisor = new();
        AlmacenMemoria memoria = almacen ?? new AlmacenMemoria();
        GestorMensajesAprs gestor = new(emisor, memoria, () => _config, () => new IdentificadorAprs("EA4ABC", 9), _reloj);
        return (gestor, emisor, memoria);
    }

    private static PaqueteAprs PaqueteDe(string origen, int? ssid, string contenido, FuentePaquete fuente = FuentePaquete.Radio)
    {
        return new PaqueteAprs(new Indicativo(origen), "APRS", Array.Empty<string>(), TipoPaqueteAprs.Mensaje, contenido, DateTime.UtcNow, ssid, fuente);
    }

    [Fact]
    public async Task EnviarAsync_ConUnMensajeValido_QuedaEnviandoConNumeroYPrimerIntento()
    {
        // Arrange
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();

        // Act
        ResultadoEnvioMensaje r = await gestor.EnviarAsync("ea4xyz-7", "Hola");

        // Assert
        r.Error.Should().BeNull();
        r.Mensaje!.Estado.Should().Be(EstadoMensajeAprs.Enviando);
        r.Mensaje.Intentos.Should().Be(1);
        r.Mensaje.Numero.Should().Be("1");
        r.Mensaje.Destinatario.Should().Be("EA4XYZ-7");
        emisor.Peticiones.Should().ContainSingle().Which.Informacion.Should().Be(":EA4XYZ-7 :Hola{1");
    }

    [Fact]
    public async Task EnviarAsync_VariosMensajes_NumeraCadaUnoDistintoYPersisteElContador()
    {
        // Arrange
        (GestorMensajesAprs gestor, _, AlmacenMemoria almacen) = CrearGestor();

        // Act
        ResultadoEnvioMensaje a = await gestor.EnviarAsync("EA4XYZ", "uno");
        ResultadoEnvioMensaje b = await gestor.EnviarAsync("EA4XYZ", "dos");

        // Assert
        a.Mensaje!.Numero.Should().Be("1");
        b.Mensaje!.Numero.Should().Be("2");
        almacen.Guardado.UltimoNumero.Should().Be(2);
    }

    [Theory]
    [InlineData("", "hola", "destinatario_invalido")]
    [InlineData("DESTINATARIOLARGO", "hola", "destinatario_invalido")]
    [InlineData("EA4XYZ", "   ", "texto_vacio")]
    public async Task EnviarAsync_ConDatosInvalidos_DevuelveElCodigoDeError(string destinatario, string texto, string error)
    {
        // Arrange
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();

        // Act
        ResultadoEnvioMensaje r = await gestor.EnviarAsync(destinatario, texto);

        // Assert
        r.Error.Should().Be(error);
        emisor.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task ProcesarRecibidoAsync_ConLaConfirmacion_PasaElMensajeAConfirmado()
    {
        // Arrange
        (GestorMensajesAprs gestor, _, _) = CrearGestor();
        ResultadoEnvioMensaje enviado = await gestor.EnviarAsync("EA4XYZ-7", "Hola");
        PaqueteAprs ack = PaqueteDe("EA4XYZ", 7, ":EA4ABC-9 :ack1");

        // Act
        await gestor.ProcesarRecibidoAsync(ack, InterpreteAprs.ParsearMensaje(ack.Contenido)!);

        // Assert
        gestor.Salientes().Single(m => m.Id == enviado.Mensaje!.Id).Estado.Should().Be(EstadoMensajeAprs.Confirmado);
    }

    [Fact]
    public async Task ProcesarRecibidoAsync_ConElRechazo_PasaElMensajeARechazado()
    {
        // Arrange
        (GestorMensajesAprs gestor, _, _) = CrearGestor();
        ResultadoEnvioMensaje enviado = await gestor.EnviarAsync("EA4XYZ-7", "Hola");
        PaqueteAprs rej = PaqueteDe("EA4XYZ", 7, ":EA4ABC-9 :rej1");

        // Act
        await gestor.ProcesarRecibidoAsync(rej, InterpreteAprs.ParsearMensaje(rej.Contenido)!);

        // Assert
        gestor.Salientes().Single(m => m.Id == enviado.Mensaje!.Id).Estado.Should().Be(EstadoMensajeAprs.Rechazado);
    }

    [Fact]
    public async Task ProcesarRecibidoAsync_ConUnaConfirmacionDeOtraEstacion_NoTocaElMensaje()
    {
        // Arrange
        (GestorMensajesAprs gestor, _, _) = CrearGestor();
        await gestor.EnviarAsync("EA4XYZ-7", "Hola");
        PaqueteAprs ack = PaqueteDe("EB1OTR", null, ":EA4ABC-9 :ack1");

        // Act
        await gestor.ProcesarRecibidoAsync(ack, InterpreteAprs.ParsearMensaje(ack.Contenido)!);

        // Assert
        gestor.Salientes().Single().Estado.Should().Be(EstadoMensajeAprs.Enviando);
    }

    [Fact]
    public async Task ProcesarVencimientosAsync_SinConfirmacion_ReintentaConEsperaCrecienteYAlAgotarQuedaSinConfirmar()
    {
        // Arrange
        _config.Mensajes.MaximoIntentos = 3;
        _config.Mensajes.EsperaInicialSegundos = 30;
        _config.Mensajes.EsperaMaximaSegundos = 300;
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();
        await gestor.EnviarAsync("EA4XYZ-7", "Hola");

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(29));
        await gestor.ProcesarVencimientosAsync();
        int tras29 = emisor.Peticiones.Count;
        _reloj.Avanzar(TimeSpan.FromSeconds(1));
        await gestor.ProcesarVencimientosAsync();
        int tras30 = emisor.Peticiones.Count;
        _reloj.Avanzar(TimeSpan.FromSeconds(59));
        await gestor.ProcesarVencimientosAsync();
        int tras89 = emisor.Peticiones.Count;
        _reloj.Avanzar(TimeSpan.FromSeconds(1));
        await gestor.ProcesarVencimientosAsync();
        int tras90 = emisor.Peticiones.Count;
        _reloj.Avanzar(TimeSpan.FromSeconds(121));
        await gestor.ProcesarVencimientosAsync();

        // Assert
        tras29.Should().Be(1);
        tras30.Should().Be(2);
        tras89.Should().Be(2);
        tras90.Should().Be(3);
        emisor.Peticiones.Should().HaveCount(3);
        gestor.Salientes().Single().Estado.Should().Be(EstadoMensajeAprs.SinConfirmar);
    }

    [Fact]
    public async Task ProcesarVencimientosAsync_ConConfirmacionTardiaTrasAgotar_ElMensajePasaAConfirmado()
    {
        // Arrange
        _config.Mensajes.MaximoIntentos = 1;
        (GestorMensajesAprs gestor, _, _) = CrearGestor();
        await gestor.EnviarAsync("EA4XYZ-7", "Hola");
        _reloj.Avanzar(TimeSpan.FromMinutes(10));
        await gestor.ProcesarVencimientosAsync();
        PaqueteAprs ack = PaqueteDe("EA4XYZ", 7, ":EA4ABC-9 :ack1");

        // Act
        await gestor.ProcesarRecibidoAsync(ack, InterpreteAprs.ParsearMensaje(ack.Contenido)!);

        // Assert
        gestor.Salientes().Single().Estado.Should().Be(EstadoMensajeAprs.Confirmado);
    }

    [Fact]
    public async Task EnviarAsync_ConLaTransmisionDenegada_QuedaNoTransmitidoSinGastarIntentosYSePuedeReintentar()
    {
        // Arrange
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();
        emisor.Resultado = new ResultadoTransmision(false, MotivoDenegacionTransmision.Desactivada, "La transmision esta desactivada.");

        // Act
        ResultadoEnvioMensaje r = await gestor.EnviarAsync("EA4XYZ", "Hola");
        emisor.Resultado = new ResultadoTransmision(true, MotivoDenegacionTransmision.Ninguno);
        ResultadoEnvioMensaje? reintento = await gestor.ReintentarAsync(r.Mensaje!.Id);

        // Assert
        r.Mensaje.Estado.Should().Be(EstadoMensajeAprs.NoTransmitido);
        r.Mensaje.Intentos.Should().Be(0);
        r.Transmision!.Motivo.Should().Be(MotivoDenegacionTransmision.Desactivada);
        reintento!.Mensaje!.Estado.Should().Be(EstadoMensajeAprs.Enviando);
        reintento.Mensaje.Intentos.Should().Be(1);
    }

    [Fact]
    public async Task ProcesarVencimientosAsync_ConUnaDenegacionTemporal_AplazaSinGastarElIntento()
    {
        // Arrange
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();
        await gestor.EnviarAsync("EA4XYZ", "Hola");
        emisor.Resultado = new ResultadoTransmision(false, MotivoDenegacionTransmision.Reservada, "reservada", "winlink");
        _reloj.Avanzar(TimeSpan.FromSeconds(31));

        // Act
        await gestor.ProcesarVencimientosAsync();

        // Assert
        MensajeAprsSaliente m = gestor.Salientes().Single();
        m.Estado.Should().Be(EstadoMensajeAprs.Enviando);
        m.Intentos.Should().Be(1);
        m.ProximoIntentoUtc.Should().BeAfter(_reloj.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task Cancelar_UnMensajeEnviando_PasaACanceladoYNoSeReintenta()
    {
        // Arrange
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();
        ResultadoEnvioMensaje r = await gestor.EnviarAsync("EA4XYZ", "Hola");

        // Act
        bool cancelado = gestor.Cancelar(r.Mensaje!.Id);
        _reloj.Avanzar(TimeSpan.FromMinutes(10));
        await gestor.ProcesarVencimientosAsync();

        // Assert
        cancelado.Should().BeTrue();
        emisor.Peticiones.Should().HaveCount(1);
        gestor.Salientes().Single().Estado.Should().Be(EstadoMensajeAprs.Cancelado);
    }

    [Fact]
    public async Task ProcesarRecibidoAsync_ConUnMensajeParaElUsuario_LoGuardaAvisaYEnviaLaConfirmacion()
    {
        // Arrange
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();
        List<MensajeAprsEntrante> avisos = new();
        gestor.MensajeRecibido += avisos.Add;
        PaqueteAprs paquete = PaqueteDe("EA4XYZ", 7, ":EA4ABC-9 :Hola desde la radio{45");

        // Act
        await gestor.ProcesarRecibidoAsync(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido)!);

        // Assert
        gestor.Entrantes().Should().ContainSingle().Which.Texto.Should().Be("Hola desde la radio");
        gestor.SinLeer().Should().Be(1);
        avisos.Should().ContainSingle();
        emisor.Peticiones.Should().ContainSingle().Which.Informacion.Should().Be(":EA4XYZ-7 :ack45");
    }

    [Fact]
    public async Task ProcesarRecibidoAsync_ConUnaRepeticionDelMensaje_ConfirmaDeNuevoPeroNoLoGuardaDosVeces()
    {
        // Arrange
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();
        PaqueteAprs paquete = PaqueteDe("EA4XYZ", 7, ":EA4ABC-9 :Hola{45");
        MensajeAprsInterpretado m = InterpreteAprs.ParsearMensaje(paquete.Contenido)!;

        // Act
        await gestor.ProcesarRecibidoAsync(paquete, m);
        await gestor.ProcesarRecibidoAsync(paquete, m);

        // Assert
        gestor.Entrantes().Should().HaveCount(1);
        emisor.Peticiones.Should().HaveCount(2);
    }

    [Fact]
    public async Task ProcesarRecibidoAsync_ConUnMensajeParaOtraEstacion_LoIgnora()
    {
        // Arrange
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();
        PaqueteAprs paquete = PaqueteDe("EA4XYZ", 7, ":EB1OTR   :Hola{45");

        // Act
        await gestor.ProcesarRecibidoAsync(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido)!);

        // Assert
        gestor.Entrantes().Should().BeEmpty();
        emisor.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task ProcesarRecibidoAsync_ConUnBoletin_LoGuardaSinConfirmar()
    {
        // Arrange
        (GestorMensajesAprs gestor, EmisorFalso emisor, _) = CrearGestor();
        PaqueteAprs paquete = PaqueteDe("EA4XYZ", null, ":BLN1     :Reunion el sabado");

        // Act
        await gestor.ProcesarRecibidoAsync(paquete, InterpreteAprs.ParsearMensaje(paquete.Contenido)!);

        // Assert
        gestor.Entrantes().Should().ContainSingle().Which.EsBoletin.Should().BeTrue();
        gestor.SinLeer().Should().Be(0);
        emisor.Peticiones.Should().BeEmpty();
    }

    [Fact]
    public async Task Gestor_AlRecrearseConElMismoAlmacen_ConservaLosMensajes()
    {
        // Arrange
        AlmacenMemoria almacen = new();
        (GestorMensajesAprs primero, _, _) = CrearGestor(almacen);
        await primero.EnviarAsync("EA4XYZ", "Hola");

        // Act
        (GestorMensajesAprs segundo, _, _) = CrearGestor(almacen);

        // Assert
        segundo.Salientes().Should().ContainSingle().Which.Texto.Should().Be("Hola");
    }

    // ---------------------------------------------------------------- concentrador

    private static PaqueteAprs PaquetePosicion(string origen, int? ssid, string contenido, FuentePaquete fuente)
    {
        return new PaqueteAprs(new Indicativo(origen), "APRS", Array.Empty<string>(), TipoPaqueteAprs.Posicion, contenido, DateTime.UtcNow, ssid, fuente);
    }

    private static InterpretacionAprs ConPosicion(double lat, double lon)
    {
        return InterpretacionAprs.Vacia with { Posicion = new PosicionAprs(new Coordenadas(lat, lon), '>', '/', null, null, null, null) };
    }

    [Fact]
    public void Procesar_LaMismaEstacionPorRadioYPorInternet_AparecaUnaVezConLasDosFuentes()
    {
        // Arrange
        InterpreteFalso interprete = new();
        interprete.PorContenido["a"] = ConPosicion(40, -3);
        ConcentradorAprs concentrador = new(interprete, () => _config, _reloj);

        // Act
        concentrador.Procesar(PaquetePosicion("EA4ABC", 9, "a", FuentePaquete.Radio));
        ResultadoConcentrador segundo = concentrador.Procesar(PaquetePosicion("EA4ABC", 9, "a", FuentePaquete.Internet));

        // Assert
        concentrador.Estaciones().Should().ContainSingle();
        EstacionAprs e = concentrador.Estaciones().Single();
        e.PorRadio.Should().BeTrue();
        e.PorInternet.Should().BeTrue();
        e.PaquetesRadio.Should().Be(1);
        e.PaquetesInternet.Should().Be(1);
        segundo.EraNueva.Should().BeFalse();
        e.Identificador.Should().Be("EA4ABC-9");
    }

    [Fact]
    public void Estaciones_ConElFiltroSoloRadio_OcultaLasQueSoloLlegaronPorInternet()
    {
        // Arrange
        ConcentradorAprs concentrador = new(new InterpreteFalso(), () => _config, _reloj);
        concentrador.Procesar(PaquetePosicion("EA4ABC", 9, "x", FuentePaquete.Radio));
        concentrador.Procesar(PaquetePosicion("EB1OTR", null, "y", FuentePaquete.Internet));

        // Act
        IReadOnlyList<EstacionAprs> soloRadio = concentrador.Estaciones(FiltroFuenteAprs.SoloRadio);
        IReadOnlyList<EstacionAprs> soloInternet = concentrador.Estaciones(FiltroFuenteAprs.SoloInternet);

        // Assert
        soloRadio.Should().ContainSingle().Which.Identificador.Should().Be("EA4ABC-9");
        soloInternet.Should().ContainSingle().Which.Identificador.Should().Be("EB1OTR");
        concentrador.Estaciones().Should().HaveCount(2);
    }

    [Fact]
    public void Procesar_ConUnaPosicionInvalida_MuestraLaEstacionSinPosicion()
    {
        // Arrange
        InterpreteFalso interprete = new();
        interprete.PorContenido["mala"] = InterpretacionAprs.Vacia with { PosicionInvalida = true };
        ConcentradorAprs concentrador = new(interprete, () => _config, _reloj);

        // Act
        ResultadoConcentrador r = concentrador.Procesar(PaquetePosicion("EA4ABC", null, "mala", FuentePaquete.Radio));

        // Assert
        r.Estacion.Posicion.Should().BeNull();
        r.Estacion.PosicionInvalida.Should().BeTrue();
    }

    [Fact]
    public void Procesar_ConUnFormatoDesconocido_ConservaElTextoCrudo()
    {
        // Arrange
        ConcentradorAprs concentrador = new(new InterpreteFalso(), () => _config, _reloj);

        // Act
        ResultadoConcentrador r = concentrador.Procesar(PaquetePosicion("EA4ABC", null, "Zformato raro", FuentePaquete.Radio));

        // Assert
        r.Estacion.UltimoContenido.Should().Be("Zformato raro");
    }

    [Fact]
    public void Estaciones_TrasLaCaducidad_DescartaLasAntiguas()
    {
        // Arrange
        _config.CaducidadEstacionMinutos = 10;
        ConcentradorAprs concentrador = new(new InterpreteFalso(), () => _config, _reloj);
        concentrador.Procesar(PaquetePosicion("EA4ABC", null, "x", FuentePaquete.Radio));

        // Act
        _reloj.Avanzar(TimeSpan.FromMinutes(11));

        // Assert
        concentrador.Estaciones().Should().BeEmpty();
    }

    [Fact]
    public void OidaPorRadioRecientemente_SoloCuentaLaRadioDentroDeLaVentana()
    {
        // Arrange
        ConcentradorAprs concentrador = new(new InterpreteFalso(), () => _config, _reloj);
        concentrador.Procesar(PaquetePosicion("EA4ABC", 9, "x", FuentePaquete.Radio));
        concentrador.Procesar(PaquetePosicion("EB1OTR", null, "y", FuentePaquete.Internet));

        // Act
        bool radio = concentrador.OidaPorRadioRecientemente("EA4ABC-9", TimeSpan.FromMinutes(30));
        bool internet = concentrador.OidaPorRadioRecientemente("EB1OTR", TimeSpan.FromMinutes(30));
        _reloj.Avanzar(TimeSpan.FromMinutes(31));
        bool tarde = concentrador.OidaPorRadioRecientemente("EA4ABC-9", TimeSpan.FromMinutes(30));

        // Assert
        radio.Should().BeTrue();
        internet.Should().BeFalse();
        tarde.Should().BeFalse();
    }

    [Fact]
    public void Procesar_ConMasEstacionesQueElTope_ExpulsaLasMasAntiguas()
    {
        // Arrange
        _config.MaximoEstaciones = 10;
        ConcentradorAprs concentrador = new(new InterpreteFalso(), () => _config, _reloj);

        // Act
        for (int i = 0; i < 15; i++)
        {
            concentrador.Procesar(PaquetePosicion("EA4A" + (char)('A' + i), null, "x", FuentePaquete.Radio));
            _reloj.Avanzar(TimeSpan.FromSeconds(1));
        }

        // Assert
        concentrador.Cantidad.Should().Be(10);
        concentrador.Buscar("EA4AA").Should().BeNull();
    }

    // ---------------------------------------------------------------- reproductor de capturas

    [Fact]
    public void Cargar_ConElFormatoDelRegistro_ConservaLosTiemposRelativosYOmiteLasTx()
    {
        // Arrange
        string[] lineas =
        {
            "2026-11-25T10:00:00.0000000Z RX EA4ABC-9>APRS,WIDE1-1*:!4025.00N/00341.00W>uno",
            "2026-11-25T10:00:05.5000000Z TX EA4ABC>APRS:!4025.00N/00341.00W>propia | Baliza: baliza periodica",
            "2026-11-25T10:00:10.0000000Z RX EB1OTR>APRS:>dos"
        };

        // Act
        CapturaTramas captura = ReproductorTramas.Cargar(lineas);

        // Assert
        captura.Lineas.Should().HaveCount(2);
        captura.Lineas[0].Desplazamiento.Should().Be(TimeSpan.Zero);
        captura.Lineas[1].Desplazamiento.Should().Be(TimeSpan.FromSeconds(10));
        captura.Invalidas.Should().Be(0);
    }

    [Fact]
    public void Cargar_ConLineasInvalidas_LasOmiteYLasCuenta()
    {
        // Arrange
        string[] lineas = { "# comentario", string.Empty, "basura sin formato", "EA4ABC>APRS:>ok", "EA4ABCDEFG>APRS:>origen largo", "2026-99-99T10:00:00Z RX x" };

        // Act
        CapturaTramas captura = ReproductorTramas.Cargar(lineas);

        // Assert
        captura.Lineas.Should().ContainSingle().Which.Texto.Should().Be("EA4ABC>APRS:>ok");
        captura.Invalidas.Should().Be(3);
    }

    [Fact]
    public async Task ReproducirAsync_RespetaLosTiemposRelativosDivididosPorLaVelocidad()
    {
        // Arrange
        CapturaTramas captura = new(new[] { new LineaCaptura(TimeSpan.Zero, "a"), new LineaCaptura(TimeSpan.FromSeconds(10), "b"), new LineaCaptura(TimeSpan.FromSeconds(30), "c") }, 0);
        List<TimeSpan> esperas = new();
        List<string> entregadas = new();

        // Act
        int total = await ReproductorTramas.ReproducirAsync(captura, t => { entregadas.Add(t); return Task.CompletedTask; }, 10.0, (t, ct) => { esperas.Add(t); return Task.CompletedTask; });

        // Assert
        total.Should().Be(3);
        entregadas.Should().Equal("a", "b", "c");
        esperas.Should().Equal(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Trama_DeUnTextoDeCaptura_SeConvierteABytesValidos()
    {
        // Act
        byte[] bytes = AyudantesPacket.Trama("EA4ABC-9>APRS,WIDE1-1*:!4025.00N/00341.00W>uno");

        // Assert
        Encoding.Latin1.GetString(ConversorAx25.Decodificar(bytes)!.Informacion).Should().Be("!4025.00N/00341.00W>uno");
    }
}
