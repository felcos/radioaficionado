using FluentAssertions;
using Moq;
using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Aplicacion.Tests.Interoperabilidad;
using RadioAficionado.Dominio.Compliance;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Tests.Packet;

/// <summary>
/// Transmision controlada: activacion expresa, aviso legal, indicativo, plan de bandas, reserva para otras funciones, PTT por el coordinador
/// unico, limite por minuto y registro auditado. Con TNC simulado: nunca se transmite de verdad.
/// </summary>
public sealed class ControladorTransmisionTests
{
    private readonly EnlaceFalso _enlace = new();
    private readonly EstacionFalsa _estacion = new();
    private readonly RegistroFalso _registro = new();
    private readonly RelojFalso _reloj = new(AyudantesPacket.Inicio);
    private readonly List<string> _orden = new();
    private readonly Mock<ICoordinadorPtt> _ptt;
    private ConfiguracionPacket _config = AyudantesPacket.ConfiguracionActiva();

    public ControladorTransmisionTests()
    {
        _enlace.Orden = _orden;
        _ptt = AyudantesPacket.Ptt(_orden);
    }

    private ControladorTransmision Crear(IServicioCompliance? compliance = null)
    {
        return new ControladorTransmision(() => _config, _estacion, _enlace, _ptt.Object, compliance, _registro, _reloj, null, (t, ct) => Task.CompletedTask);
    }

    private static SolicitudTransmision Solicitud(OrigenTransmision origen = OrigenTransmision.Manual)
    {
        return new SolicitudTransmision(AyudantesPacket.Trama("EA4ABC>APRS:!4025.00N/00341.00W>x"), origen, "EA4ABC>APRS:!4025.00N/00341.00W>x", "prueba");
    }

    [Theory]
    [InlineData(OrigenTransmision.Baliza)]
    [InlineData(OrigenTransmision.Digipeater)]
    [InlineData(OrigenTransmision.Igate)]
    [InlineData(OrigenTransmision.Mensaje)]
    [InlineData(OrigenTransmision.Manual)]
    public async Task TransmitirAsync_ConLaTransmisionDesactivada_NoTransmiteNadaDeNingunOrigen(OrigenTransmision origen)
    {
        // Arrange
        _config.Transmision.Activada = false;
        ControladorTransmision controlador = Crear();

        // Act
        ResultadoTransmision resultado = await controlador.TransmitirAsync(Solicitud(origen));

        // Assert
        resultado.Transmitida.Should().BeFalse();
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.Desactivada);
        resultado.CodigoHttp.Should().Be(403);
        _enlace.Enviadas.Should().BeEmpty();
        _ptt.Verify(p => p.ActivarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TransmitirAsync_ConLaTransmisionDesactivadaPorDefecto_NoHayConfiguracionQueTransmita()
    {
        // Arrange
        _config = new ConfiguracionPacket();
        ControladorTransmision controlador = Crear();

        // Act
        ResultadoTransmision resultado = await controlador.TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.Desactivada);
        _enlace.Enviadas.Should().BeEmpty();
    }

    [Fact]
    public async Task TransmitirAsync_SinAvisoLegalAceptado_Deniega()
    {
        // Arrange
        _config.Transmision.AvisoLegalAceptado = false;

        // Act
        ResultadoTransmision resultado = await Crear().TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.SinAvisoLegal);
        _enlace.Enviadas.Should().BeEmpty();
    }

    [Fact]
    public async Task TransmitirAsync_ConUnAvisoAceptadoParaOtraRegion_Deniega()
    {
        // Arrange
        _estacion.Region = RegionItu.Region2;

        // Act
        ResultadoTransmision resultado = await Crear().TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.SinAvisoLegal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("DEMASIADOLARGO")]
    public async Task TransmitirAsync_SinIndicativoValido_DenegaYExplicaPorQue(string indicativo)
    {
        // Arrange
        _estacion.Indicativo = indicativo;

        // Act
        ResultadoTransmision resultado = await Crear().TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.SinIndicativo);
        resultado.Detalle.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task TransmitirAsync_ConTodoPermitido_PideElPttEnviaLaTramaYSueltaElPtt()
    {
        // Arrange
        ControladorTransmision controlador = Crear();

        // Act
        ResultadoTransmision resultado = await controlador.TransmitirAsync(Solicitud(OrigenTransmision.Mensaje));

        // Assert
        resultado.Transmitida.Should().BeTrue();
        _orden.Should().Equal("ptt-on", "enviar", "ptt-off");
        _enlace.Enviadas.Should().HaveCount(1);
        _ptt.Verify(p => p.ActivarAsync(ControladorTransmision.ClientePtt, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TransmitirAsync_CuandoSeTransmite_QuedaEnElRegistroConFechaRutaYMotivo()
    {
        // Act
        await Crear().TransmitirAsync(Solicitud(OrigenTransmision.Baliza));

        // Assert
        RegistroTrama registro = _registro.Todas.Should().ContainSingle().Subject;
        registro.Sentido.Should().Be(SentidoTrama.Transmitida);
        registro.Texto.Should().Contain("EA4ABC>APRS");
        registro.Detalle.Should().Contain("Baliza").And.Contain("prueba");
        registro.FechaUtc.Should().Be(AyudantesPacket.Inicio.UtcDateTime);
    }

    [Fact]
    public async Task TransmitirAsync_SiElTncNoAceptaLaTrama_SueltaElPttDeTodosModos()
    {
        // Arrange
        _enlace.AceptaTramas = false;

        // Act
        ResultadoTransmision resultado = await Crear().TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.Error);
        _orden.Should().Equal("ptt-on", "enviar", "ptt-off");
        _registro.Todas.Should().BeEmpty();
    }

    [Fact]
    public async Task TransmitirAsync_ConElPttOcupadoPorOtroCliente_NoEnviaNada()
    {
        // Arrange
        Mock<ICoordinadorPtt> ocupado = AyudantesPacket.Ptt(_orden, ResultadoPtt.OcupadoPorOtro, "web:usuario");
        ControladorTransmision controlador = new(() => _config, _estacion, _enlace, ocupado.Object, null, _registro, _reloj, null, (t, ct) => Task.CompletedTask);

        // Act
        ResultadoTransmision resultado = await controlador.TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.PttOcupado);
        resultado.CodigoHttp.Should().Be(409);
        _enlace.Enviadas.Should().BeEmpty();
    }

    [Fact]
    public async Task TransmitirAsync_ConElModoBloqueoDelPtt_Deniega()
    {
        // Arrange
        Mock<ICoordinadorPtt> bloqueado = AyudantesPacket.Ptt(_orden, ResultadoPtt.Bloqueado);
        ControladorTransmision controlador = new(() => _config, _estacion, _enlace, bloqueado.Object, null, _registro, _reloj, null, (t, ct) => Task.CompletedTask);

        // Act
        ResultadoTransmision resultado = await controlador.TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.PttBloqueado);
    }

    [Fact]
    public async Task TransmitirAsync_ConPttDelTnc_NoTocaElPttPeroRespetaQueOtroTransmita()
    {
        // Arrange
        _config.Transmision.PttPorCoordinador = false;
        _ptt.SetupGet(p => p.Transmitiendo).Returns(true);
        _ptt.SetupGet(p => p.Titular).Returns("web:usuario");

        // Act
        ResultadoTransmision resultado = await Crear().TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.PttOcupado);
        _ptt.Verify(p => p.ActivarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TransmitirAsync_ConPttDelTncYNadieTransmitiendo_EnviaSinPedirElPtt()
    {
        // Arrange
        _config.Transmision.PttPorCoordinador = false;
        _ptt.SetupGet(p => p.Transmitiendo).Returns(false);

        // Act
        ResultadoTransmision resultado = await Crear().TransmitirAsync(Solicitud());

        // Assert
        resultado.Transmitida.Should().BeTrue();
        _orden.Should().Equal("enviar");
    }

    [Fact]
    public async Task TransmitirAsync_SinEnlaceConElTnc_Deniega()
    {
        // Arrange
        _enlace.Estado = EstadoEnlaceTnc.Desconectado;

        // Act
        ResultadoTransmision resultado = await Crear().TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.SinEnlace);
        resultado.CodigoHttp.Should().Be(503);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3, 4, 5 })]
    public async Task TransmitirAsync_ConUnaTramaInvalida_Deniega(byte[] trama)
    {
        // Act
        ResultadoTransmision resultado = await Crear().TransmitirAsync(new SolicitudTransmision(trama, OrigenTransmision.Manual, "x", "x"));

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.TramaInvalida);
    }

    [Fact]
    public async Task TransmitirAsync_ConMasTramasPorMinutoQueElLimite_DenegaYReanudaAlPasarElMinuto()
    {
        // Arrange
        _config.Transmision.MaximoTramasPorMinuto = 2;
        ControladorTransmision controlador = Crear();

        // Act
        ResultadoTransmision a = await controlador.TransmitirAsync(Solicitud());
        ResultadoTransmision b = await controlador.TransmitirAsync(Solicitud());
        ResultadoTransmision c = await controlador.TransmitirAsync(Solicitud());
        _reloj.Avanzar(TimeSpan.FromSeconds(61));
        ResultadoTransmision d = await controlador.TransmitirAsync(Solicitud());

        // Assert
        a.Transmitida.Should().BeTrue();
        b.Transmitida.Should().BeTrue();
        c.Motivo.Should().Be(MotivoDenegacionTransmision.LimiteDeTasa);
        c.CodigoHttp.Should().Be(429);
        d.Transmitida.Should().BeTrue();
    }

    // ---------------------------------------------------------------- plan de bandas

    private static Mock<IServicioCompliance> Compliance(bool permitido)
    {
        Mock<IServicioCompliance> mock = new();
        mock.Setup(c => c.Verificar(It.IsAny<Frecuencia>(), It.IsAny<ModoOperacion>(), It.IsAny<LicenciaOperador>(), It.IsAny<double?>()))
            .Returns(permitido ? ResultadoCompliance.Permitido() : ResultadoCompliance.FueraDeBanda("segmento no permitido para packet"));
        return mock;
    }

    [Fact]
    public async Task TransmitirAsync_ConElRadioFueraDelPlanDeBandas_AvisaYNoTransmiteSinConfirmacion()
    {
        // Arrange
        _estacion.FrecuenciaRadioHz = 7_074_000;
        ControladorTransmision controlador = Crear(Compliance(false).Object);

        // Act
        ResultadoTransmision resultado = await controlador.TransmitirAsync(Solicitud());

        // Assert
        resultado.Motivo.Should().Be(MotivoDenegacionTransmision.FueraDeBanda);
        resultado.Detalle.Should().Contain("7.074");
        _enlace.Enviadas.Should().BeEmpty();
    }

    [Fact]
    public async Task TransmitirAsync_FueraDeBandaPeroConfirmadoExpresamente_Transmite()
    {
        // Arrange
        _estacion.FrecuenciaRadioHz = 7_074_000;
        _config.Transmision.ConfirmarFueraDeBanda = true;

        // Act
        ResultadoTransmision resultado = await Crear(Compliance(false).Object).TransmitirAsync(Solicitud());

        // Assert
        resultado.Transmitida.Should().BeTrue();
    }

    [Fact]
    public async Task TransmitirAsync_ConElRadioEnBanda_Transmite()
    {
        // Arrange
        _estacion.FrecuenciaRadioHz = 144_800_000;

        // Act
        ResultadoTransmision resultado = await Crear(Compliance(true).Object).TransmitirAsync(Solicitud());

        // Assert
        resultado.Transmitida.Should().BeTrue();
    }

    // ---------------------------------------------------------------- reserva

    [Fact]
    public async Task Reservar_MientrasOtraFuncionLaTiene_PausaBalizaDigipeaterEIgateYMuestraElPropietario()
    {
        // Arrange
        ControladorTransmision controlador = Crear();
        using IReservaTransmision? reserva = controlador.Reservar("winlink", TimeSpan.FromMinutes(5), out string? ocupado);

        // Act
        ResultadoTransmision baliza = controlador.Comprobar(OrigenTransmision.Baliza);
        ResultadoTransmision digipeater = controlador.Comprobar(OrigenTransmision.Digipeater);
        ResultadoTransmision igate = controlador.Comprobar(OrigenTransmision.Igate);
        ResultadoTransmision manual = await controlador.TransmitirAsync(Solicitud(OrigenTransmision.Manual));

        // Assert
        reserva.Should().NotBeNull();
        ocupado.Should().BeNull();
        new[] { baliza, digipeater, igate }.Should().OnlyContain(r => r.Motivo == MotivoDenegacionTransmision.Reservada && r.Propietario == "winlink");
        manual.Motivo.Should().Be(MotivoDenegacionTransmision.Reservada);
        controlador.Estado.PropietarioReserva.Should().Be("winlink");
        _enlace.Enviadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Reservar_ElPropietarioPuedeTransmitirConSuReserva()
    {
        // Arrange
        ControladorTransmision controlador = Crear();
        using IReservaTransmision? reserva = controlador.Reservar("winlink", TimeSpan.FromMinutes(5), out _);

        // Act
        ResultadoTransmision resultado = await controlador.TransmitirAsync(Solicitud(OrigenTransmision.Reserva), reserva);

        // Assert
        resultado.Transmitida.Should().BeTrue();
    }

    [Fact]
    public void Reservar_ConDosFuncionesAlaVez_SoloSeConcedeAUnaYLaOtraRecibeElNombreDelPropietario()
    {
        // Arrange
        ControladorTransmision controlador = Crear();

        // Act
        IReservaTransmision? primera = controlador.Reservar("winlink", TimeSpan.FromMinutes(5), out string? ocupadoPrimera);
        IReservaTransmision? segunda = controlador.Reservar("emergencias", TimeSpan.FromMinutes(5), out string? ocupadoSegunda);

        // Assert
        primera.Should().NotBeNull();
        ocupadoPrimera.Should().BeNull();
        segunda.Should().BeNull();
        ocupadoSegunda.Should().Be("winlink");
        primera!.Dispose();
    }

    [Fact]
    public void Reservar_AlLiberarla_SeReanudanSolasLasFunciones()
    {
        // Arrange
        ControladorTransmision controlador = Crear();
        IReservaTransmision reserva = controlador.Reservar("winlink", TimeSpan.FromMinutes(5), out _)!;
        int avisos = 0;
        controlador.EstadoCambiado += () => avisos++;

        // Act
        reserva.Dispose();

        // Assert
        controlador.Comprobar(OrigenTransmision.Baliza).Transmitida.Should().BeTrue();
        controlador.Estado.PropietarioReserva.Should().BeNull();
        avisos.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Reservar_AlAgotarseSuTiempoMaximo_SeLiberaSola()
    {
        // Arrange
        ControladorTransmision controlador = Crear();
        IReservaTransmision reserva = controlador.Reservar("winlink", TimeSpan.FromSeconds(30), out _)!;

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(31));

        // Assert
        reserva.Vigente.Should().BeFalse();
        controlador.Comprobar(OrigenTransmision.Baliza).Transmitida.Should().BeTrue();
        controlador.Reservar("otra", TimeSpan.FromSeconds(30), out string? ocupado).Should().NotBeNull();
        ocupado.Should().BeNull();
    }

    [Fact]
    public void Reservar_ConUnaDuracionMayorQueElMaximoConfigurado_SeRecorta()
    {
        // Arrange
        _config.Transmision.ReservaMaximaSegundos = 60;
        ControladorTransmision controlador = Crear();

        // Act
        IReservaTransmision reserva = controlador.Reservar("winlink", TimeSpan.FromHours(5), out _)!;

        // Assert
        (reserva.CaducaUtc - AyudantesPacket.Inicio.UtcDateTime).Should().Be(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void Reservar_SinNombre_Lanza()
    {
        // Act
        Action accion = () => Crear().Reservar(" ", TimeSpan.FromMinutes(1), out _);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }
}
