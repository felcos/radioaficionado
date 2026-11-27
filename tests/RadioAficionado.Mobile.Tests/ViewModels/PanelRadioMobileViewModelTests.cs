using System.Globalization;
using FluentAssertions;
using Moq;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Mobile.Remoto;
using RadioAficionado.Mobile.Tests.Remoto;
using RadioAficionado.Mobile.ViewModels;

namespace RadioAficionado.Mobile.Tests.ViewModels;

/// <summary>Panel de radio remoto: estado, ordenes, perfiles y sobre todo el PTT seguro (armado, latido, liberacion garantizada).</summary>
public sealed class PanelRadioMobileViewModelTests
{
    private sealed class Entorno
    {
        public RelayFalso Relay { get; } = new();

        public RelojManual Reloj { get; } = new();

        public AlmacenLocalEnMemoria Almacen { get; } = new();

        public ServicioAjustesMovil Ajustes { get; }

        public RegistroTransmisionesLocal Registro { get; }

        public ServicioAlertasMovil Alertas { get; }

        public Mock<IConfirmacionBiometrica> Biometria { get; } = new();

        public Mock<IVibracion> Vibracion { get; } = new();

        public PanelRadioMobileViewModel Panel { get; }

        public Entorno(bool avisoAceptado = true, IServicioTemas? temas = null)
        {
            Ajustes = new ServicioAjustesMovil(Almacen);
            Ajustes.Actuales.AvisoRemotoAceptado = avisoAceptado;
            Registro = new RegistroTransmisionesLocal(Almacen);
            Alertas = new ServicioAlertasMovil(Reloj, Vibracion.Object, Ajustes);
            Biometria.SetupGet(b => b.Disponible).Returns(true);
            Biometria.Setup(b => b.ConfirmarAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            Panel = new PanelRadioMobileViewModel(
                Relay, new TextosMovil(), Ajustes, Registro, Alertas, Biometria.Object, Vibracion.Object, new PantallaEncendidaNula(), new HiloUiInmediato(), Reloj, temas);
            Relay.Responder = (tipo, _) => tipo == TipoComandoRig.CambiarPtt
                ? RespuestaRemotoRig.Exito(Guid.NewGuid(), new Dictionary<string, string> { ["titular"] = "movil", ["limiteSegundos"] = "180" })
                : RespuestaRemotoRig.Exito(Guid.NewGuid());
            Panel.Refrescar();
        }

        public IEnumerable<string> ValoresPtt() => Relay.Comandos.Where(c => c.Tipo == TipoComandoRig.CambiarPtt).Select(c => c.Payload!["valor"]);

        public async Task TransmitirAsync()
        {
            await Panel.ArmarPttAsync();
            await Panel.PulsarPttAsync();
        }
    }

    // ------------------------------------------------------------------ Estado

    [Fact]
    public void Estado_ConRadioConectada_MuestraFrecuenciaModoYMedidores()
    {
        // Arrange
        Entorno e = new();

        // Act
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, swr: 1.4));

        // Assert
        e.Panel.Frecuencia.Should().Be("14.074.000");
        e.Panel.Modo.Should().Be("USB");
        e.Panel.Swr.Should().Be("1.4");
        e.Panel.RadioDisponible.Should().BeTrue();
        e.Panel.PttVisible.Should().BeTrue();
    }

    [Fact]
    public void Estado_AppDeCasaDesconectada_MuestraRadioNoDisponibleYNoOfreceTransmitir()
    {
        // Arrange
        Entorno e = new();

        // Act
        e.Relay.EmitirServicio(false);

        // Assert
        e.Panel.RadioDisponible.Should().BeFalse();
        e.Panel.PttVisible.Should().BeFalse();
        e.Panel.EstadoConexionTexto.Should().Contain("Radio no disponible");
    }

    [Fact]
    public void Estado_SinConexion_MuestraUltimoEstadoConHoraYSinControles()
    {
        // Arrange
        Entorno e = new();

        // Act
        e.Relay.CambiarEstado(EstadoConexionRelay.Reconectando);

        // Assert
        e.Panel.SinConexion.Should().BeTrue();
        e.Panel.ControlesHabilitados.Should().BeFalse();
        e.Panel.PttVisible.Should().BeFalse();
        e.Panel.EstadoConexionTexto.Should().Contain("12:00:00");
        e.Panel.Frecuencia.Should().Be("14.074.000");
    }

    [Theory]
    [InlineData(EstadoConexionRelay.VersionAntigua, "Actualiza la app")]
    [InlineData(EstadoConexionRelay.SesionCaducada, "sesión ha terminado")]
    [InlineData(EstadoConexionRelay.Pausado, "Reintentar")]
    public void Estado_EstadosDegradados_TienenTextoDeAyuda(EstadoConexionRelay estado, string fragmento)
    {
        // Arrange
        Entorno e = new();

        // Act
        e.Relay.CambiarEstado(estado);

        // Assert
        e.Panel.EstadoConexionTexto.Should().Contain(fragmento);
    }

    [Fact]
    public void Estado_Demo_SeMarcaClaramente()
    {
        // Arrange
        Entorno e = new();
        e.Relay.EsDemo = true;

        // Act
        e.Panel.Refrescar();

        // Assert
        e.Panel.EsDemo.Should().BeTrue();
        e.Panel.EstadoConexionTexto.Should().StartWith("DEMO");
    }

    [Fact]
    public void Estado_ElPttSeOcultaSiElServidorNoOfreceLatido()
    {
        // Arrange
        Entorno e = new();
        e.Relay.Funciones.Remove("latido-ptt");

        // Act
        e.Panel.Refrescar();

        // Assert
        e.Panel.PttVisible.Should().BeFalse();
    }

    [Fact]
    public void Satelite_SeMuestraSoloLecturaConAzimutYElevacion()
    {
        // Arrange
        Entorno e = new();

        // Act
        e.Relay.EmitirSeguimiento(new EstadoSeguimientoRemotoDto("siguiendo", "RS-44", 123.4, 45.6, 300, 0, true, false));

        // Assert
        e.Panel.EstadoSatelite.Should().Contain("RS-44").And.Contain("123").And.Contain("solo lectura");
    }

    // ------------------------------------------------------------------ Ordenes

    [Theory]
    [InlineData("14.074", 14_074_000L)]
    [InlineData("14074k", 14_074_000L)]
    [InlineData("14074 kHz", 14_074_000L)]
    [InlineData("14.074.000", 14_074_000L)]
    [InlineData("7,074 MHz", 7_074_000L)]
    [InlineData("145500000", 145_500_000L)]
    public async Task Sintonizar_FrecuenciaEscrita_EnviaLosHerciosCorrectos(string texto, long esperado)
    {
        // Arrange
        Entorno e = new();
        e.Panel.FrecuenciaEntrada = texto;

        // Act
        await e.Panel.SintonizarAsync();

        // Assert
        e.Relay.Comandos.Should().ContainSingle(c => c.Tipo == TipoComandoRig.CambiarFrecuencia)
            .Which.Payload!["valor"].Should().Be(esperado.ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("0")]
    [InlineData("99999999999999")]
    public async Task Sintonizar_FrecuenciaNoValida_NoEnviaNadaYExplica(string texto)
    {
        // Arrange
        Entorno e = new();
        e.Panel.FrecuenciaEntrada = texto;

        // Act
        await e.Panel.SintonizarAsync();

        // Assert
        e.Relay.Comandos.Should().BeEmpty();
        e.Panel.Mensaje.Should().Contain("no válida");
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    [InlineData(100_000)]
    public async Task SubirYBajar_MuevenLaFrecuenciaElPasoElegido(int paso)
    {
        // Arrange
        Entorno e = new();
        e.Panel.PasoSeleccionado = paso;

        // Act
        await e.Panel.SubirAsync();
        await e.Panel.BajarAsync();

        // Assert
        List<string> valores = e.Relay.Comandos.Where(c => c.Tipo == TipoComandoRig.CambiarFrecuencia).Select(c => c.Payload!["valor"]).ToList();
        valores.Should().Equal((14_074_000L + paso).ToString(CultureInfo.InvariantCulture), (14_074_000L - paso).ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task OrdenRechazada_MuestraElMotivoYPideElEstadoRealDeLaRadio()
    {
        // Arrange
        Entorno e = new();
        e.Relay.Responder = (tipo, _) => tipo == TipoComandoRig.CambiarModo
            ? RespuestaRemotoRig.ErrorConCodigo(Guid.NewGuid(), 400, "Modo no valido.", "peticion_invalida")
            : RespuestaRemotoRig.Exito(Guid.NewGuid());
        e.Panel.ModoSeleccionado = "FT8";

        // Act
        await e.Panel.AplicarModoAsync();

        // Assert
        e.Panel.Mensaje.Should().Contain("Modo no valido.");
        e.Relay.Comandos.Select(c => c.Tipo).Should().Contain(TipoComandoRig.ObtenerEstado);
    }

    [Fact]
    public async Task OrdenSinRespuesta_ExplicaQueLaRadioNoRespondio()
    {
        // Arrange
        Entorno e = new();
        e.Relay.Responder = (_, _) => RespuestaRemotoRig.ErrorConCodigo(Guid.NewGuid(), 504, "Sin respuesta", "sin_respuesta");

        // Act
        await e.Panel.AlternarSplitAsync();

        // Assert
        e.Panel.Mensaje.Should().Contain("no respondió");
    }

    [Fact]
    public async Task SplitVfoYPotencia_EnvianLosComandosEsperados()
    {
        // Arrange
        Entorno e = new();
        e.Panel.PotenciaDeseada = 37.6;

        // Act
        await e.Panel.AlternarSplitAsync();
        await e.Panel.AlternarVfoAsync();
        await e.Panel.AplicarPotenciaAsync();

        // Assert
        e.Relay.Comandos.Select(c => c.Tipo).Should().Equal(TipoComandoRig.CambiarSplit, TipoComandoRig.CambiarVfo, TipoComandoRig.CambiarPotencia);
        e.Relay.Comandos[0].Payload!["valor"].Should().Be("True");
        e.Relay.Comandos[1].Payload!["valor"].Should().Be("B");
        e.Relay.Comandos[2].Payload!["valor"].Should().Be("38");
    }

    // ------------------------------------------------------------------ SWR

    [Fact]
    public void Swr_SuperaElUmbral_AvisaConTextoAlertaUnaSolaVezPorCruce()
    {
        // Arrange
        Entorno e = new();

        // Act
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, true, 3.4));
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, true, 3.6));

        // Assert
        e.Panel.SwrAlto.Should().BeTrue();
        e.Panel.AvisoSwr.Should().Contain("SWR alto");
        e.Alertas.Alertas.Should().ContainSingle(a => a.Texto.Contains("SWR"));
    }

    [Fact]
    public void Swr_ElUmbralEsConfigurable()
    {
        // Arrange
        Entorno e = new();
        e.Ajustes.Actuales.UmbralSwr = 2.0;

        // Act
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, false, 2.5));

        // Assert
        e.Panel.SwrAlto.Should().BeTrue();
    }

    [Fact]
    public void Swr_Normal_NoAvisa()
    {
        // Arrange
        Entorno e = new();

        // Act
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, false, 1.5));

        // Assert
        e.Panel.SwrAlto.Should().BeFalse();
        e.Alertas.Alertas.Should().BeEmpty();
    }

    // ------------------------------------------------------------------ PTT

    [Fact]
    public async Task Ptt_SinArmar_PulsarNoTransmiteYExplicaComoArmarlo()
    {
        // Arrange
        Entorno e = new();

        // Act
        await e.Panel.PulsarPttAsync();

        // Assert
        e.ValoresPtt().Should().BeEmpty();
        e.Panel.PttActivo.Should().BeFalse();
        e.Panel.Mensaje.Should().Contain("arma el PTT");
    }

    [Fact]
    public async Task Ptt_Armado_MantenerPulsadoTransmiteYSoltarLoLibera()
    {
        // Arrange
        Entorno e = new();

        // Act
        await e.TransmitirAsync();
        bool activoMientrasSePulsa = e.Panel.PttActivo;
        await e.Panel.SoltarPttAsync();

        // Assert
        activoMientrasSePulsa.Should().BeTrue();
        e.Panel.PttActivo.Should().BeFalse();
        e.ValoresPtt().Should().Equal("true", "false");
    }

    [Fact]
    public async Task Ptt_Pulsado_EnviaLatidoCada500msYDejaDeEnviarloAlSoltar()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();

        // Act
        e.Reloj.Avanzar(TimeSpan.FromSeconds(2));
        int mientras = e.Relay.Latidos;
        await e.Panel.SoltarPttAsync();
        e.Reloj.Avanzar(TimeSpan.FromSeconds(2));

        // Assert
        mientras.Should().Be(4);
        e.Relay.Latidos.Should().Be(4);
        e.Reloj.Activos.Should().Be(0);
    }

    [Fact]
    public async Task Ptt_MuestraContadorYLimite()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();

        // Act
        e.Reloj.Avanzar(TimeSpan.FromSeconds(10));

        // Assert
        e.Panel.SegundosTransmitidos.Should().Be(10);
        e.Panel.LimiteSegundos.Should().Be(180);
        e.Panel.PttEstadoTexto.Should().Contain("TRANSMITIENDO").And.Contain("180");
    }

    [Fact]
    public async Task Ptt_TerminadaLaTransmision_QuedaEnElRegistroLocalConDuracionYCausa()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();
        e.Reloj.Avanzar(TimeSpan.FromSeconds(7));

        // Act
        await e.Panel.SoltarPttAsync();

        // Assert
        RegistroTransmision entrada = e.Registro.Entradas.Should().ContainSingle().Subject;
        entrada.DuracionSegundos.Should().BeApproximately(7, 0.5);
        entrada.Causa.Should().Be("usuario");
    }

    [Fact]
    public async Task Ptt_SoltarAntesDeQueLlegueLaRespuesta_TambienSeLibera()
    {
        // Arrange
        Entorno e = new();
        e.Relay.Responder = (_, _) => RespuestaRemotoRig.Exito(Guid.NewGuid(), new Dictionary<string, string> { ["limiteSegundos"] = "180" });
        await e.Panel.ArmarPttAsync();

        // Act
        Task pulsar = e.Panel.PulsarPttAsync();
        await e.Panel.SoltarPttAsync();
        await pulsar;

        // Assert
        e.Panel.PttActivo.Should().BeFalse();
        e.ValoresPtt().Last().Should().Be("false");
        e.ValoresPtt().Count().Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Ptt_PerderLaConexionTransmitiendo_SeDaPorLiberadoSinEnviarNadaYSeDesarma()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();
        int comandosAntes = e.Relay.Comandos.Count;

        // Act
        e.Relay.PerderConexion();

        // Assert
        e.Panel.PttActivo.Should().BeFalse();
        e.Panel.PttArmado.Should().BeFalse();
        e.Relay.Comandos.Count.Should().Be(comandosAntes);
        e.Registro.Entradas.Should().ContainSingle().Which.Causa.Should().Be("red");
        e.Alertas.Alertas.Should().Contain(a => a.Texto.Contains("PTT liberado"));
    }

    [Fact]
    public async Task Ptt_AlReconectar_NoSeReanudaNiSeRearma()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();
        e.Relay.PerderConexion();

        // Act
        e.Relay.CambiarEstado(EstadoConexionRelay.Conectado);
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000));

        // Assert
        e.Panel.PttActivo.Should().BeFalse();
        e.Panel.PttArmado.Should().BeFalse();
        e.ValoresPtt().Should().Equal("true");
    }

    [Fact]
    public async Task Ptt_SegundoPlanoOPantallaBloqueada_SeLiberaAntesDeSuspenderseYSeDesarma()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();

        // Act
        await e.Panel.AlPasarASegundoPlanoAsync();

        // Assert
        e.Panel.PttActivo.Should().BeFalse();
        e.Panel.PttArmado.Should().BeFalse();
        e.ValoresPtt().Should().Equal("true", "false");
        e.Registro.Entradas.Should().ContainSingle().Which.Causa.Should().Be("segundo-plano");
    }

    [Fact]
    public async Task Ptt_LaAppDeCasaLoSueltaPorLimite_ElPanelLoRefleja()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();
        e.Reloj.Avanzar(TimeSpan.FromSeconds(180));

        // Act
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, transmitiendo: false));

        // Assert
        e.Panel.PttActivo.Should().BeFalse();
        e.Registro.Entradas.Should().ContainSingle().Which.Causa.Should().Be("limite");
        e.Panel.UltimaLiberacion.Should().Contain("límite");
    }

    [Fact]
    public async Task Ptt_LaAppDeCasaLoSueltaPorFaltaDeLatido_ElPanelLoRefleja()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();
        e.Reloj.Avanzar(TimeSpan.FromSeconds(5));

        // Act
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, transmitiendo: false));

        // Assert
        e.Panel.PttActivo.Should().BeFalse();
        e.Registro.Entradas.Should().ContainSingle().Which.Causa.Should().Be("latido");
    }

    [Fact]
    public async Task Ptt_OtroClienteTransmite_ElBotonSeDeshabilitaYNoSeEnviaNada()
    {
        // Arrange
        Entorno e = new();
        await e.Panel.ArmarPttAsync();
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, transmitiendo: true));

        // Act
        await e.Panel.PulsarPttAsync();

        // Assert
        e.Panel.PttOcupado.Should().BeTrue();
        e.ValoresPtt().Should().BeEmpty();
        e.Panel.PttEstadoTexto.Should().Contain("Otro cliente");
    }

    [Fact]
    public async Task Ptt_ElServidorRechazaPorOcupado_SeExplica()
    {
        // Arrange
        Entorno e = new();
        e.Relay.Responder = (_, _) => RespuestaRemotoRig.ErrorConCodigo(Guid.NewGuid(), 423, "Lo tiene otro cliente", "ptt_ocupado");
        await e.Panel.ArmarPttAsync();

        // Act
        await e.Panel.PulsarPttAsync();

        // Assert
        e.Panel.PttActivo.Should().BeFalse();
        e.Panel.PttOcupado.Should().BeTrue();
        e.Reloj.Activos.Should().Be(0);
    }

    [Fact]
    public async Task Ptt_Biometria_SiFallaElPttSigueSinArmar()
    {
        // Arrange
        Entorno e = new();
        e.Ajustes.Actuales.BiometriaParaArmar = true;
        e.Biometria.Setup(b => b.ConfirmarAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        await e.Panel.ArmarPttAsync();

        // Assert
        e.Panel.PttArmado.Should().BeFalse();
        e.Panel.Mensaje.Should().Contain("sigue sin armar");
    }

    [Fact]
    public async Task Ptt_Biometria_SiSeConfirmaSeArma()
    {
        // Arrange
        Entorno e = new();
        e.Ajustes.Actuales.BiometriaParaArmar = true;

        // Act
        await e.Panel.ArmarPttAsync();

        // Assert
        e.Panel.PttArmado.Should().BeTrue();
        e.Biometria.Verify(b => b.ConfirmarAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Ptt_BiometriaActivadaPeroNoDisponible_NoSePuedeArmar()
    {
        // Arrange
        Entorno e = new();
        e.Ajustes.Actuales.BiometriaParaArmar = true;
        e.Biometria.SetupGet(b => b.Disponible).Returns(false);

        // Act
        await e.Panel.ArmarPttAsync();

        // Assert
        e.Panel.PttArmado.Should().BeFalse();
    }

    [Fact]
    public async Task Ptt_PrimeraVez_ExigeAceptarElAvisoDeOperacionRemotaYLoRecuerda()
    {
        // Arrange
        Entorno e = new(avisoAceptado: false);

        // Act
        await e.Panel.ArmarPttAsync();
        bool avisoVisible = e.Panel.AvisoRemotoVisible;
        bool armadoSinAceptar = e.Panel.PttArmado;
        await e.Panel.AceptarAvisoRemotoAsync();

        // Assert
        avisoVisible.Should().BeTrue();
        armadoSinAceptar.Should().BeFalse();
        e.Panel.PttArmado.Should().BeTrue();
        e.Ajustes.Actuales.AvisoRemotoAceptado.Should().BeTrue();
        new ServicioAjustesMovil(e.Almacen).Actuales.AvisoRemotoAceptado.Should().BeTrue();
    }

    [Fact]
    public async Task Ptt_RechazarElAviso_NoSeArma()
    {
        // Arrange
        Entorno e = new(avisoAceptado: false);
        await e.Panel.ArmarPttAsync();

        // Act
        e.Panel.RechazarAvisoRemoto();

        // Assert
        e.Panel.PttArmado.Should().BeFalse();
        e.Panel.AvisoRemotoVisible.Should().BeFalse();
    }

    [Fact]
    public async Task Ptt_Desarmar_SueltaSiEstabaTransmitiendo()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();

        // Act
        await e.Panel.DesarmarPttAsync();

        // Assert
        e.Panel.PttActivo.Should().BeFalse();
        e.Panel.PttArmado.Should().BeFalse();
        e.ValoresPtt().Last().Should().Be("false");
    }

    [Fact]
    public async Task Ptt_SiElPrimerIntentoDeSoltarFalla_ReintentaUnaVez()
    {
        // Arrange
        Entorno e = new();
        await e.TransmitirAsync();
        int soltar = 0;
        e.Relay.Responder = (tipo, payload) => tipo == TipoComandoRig.CambiarPtt && payload!["valor"] == "false" && soltar++ == 0
            ? RespuestaRemotoRig.ErrorConCodigo(Guid.NewGuid(), 503, "Sin conexion", "sin_conexion")
            : RespuestaRemotoRig.Exito(Guid.NewGuid());

        // Act
        await e.Panel.SoltarPttAsync();

        // Assert
        e.ValoresPtt().Count(v => v == "false").Should().Be(2);
        e.Panel.PttActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Ptt_VibraConPatronesDistintosAlTransmitirYAlSoltar()
    {
        // Arrange
        Entorno e = new();
        List<int[]> patrones = new();
        e.Vibracion.Setup(v => v.Vibrar(It.IsAny<IReadOnlyList<int>>())).Callback<IReadOnlyList<int>>(p => patrones.Add(p.ToArray()));

        // Act
        await e.TransmitirAsync();
        await e.Panel.SoltarPttAsync();

        // Assert
        patrones.Should().HaveCount(2);
        patrones[0].Should().NotEqual(patrones[1]);
    }

    // ------------------------------------------------------------------ Perfiles

    private const string JsonPerfiles = """
        {"perfiles":[
          {"id":"11111111-1111-1111-1111-111111111111","nombre":"IC-7300","descripcionModelo":"Icom IC-7300","estado":"Aprobado","esActivable":true},
          {"id":"22222222-2222-2222-2222-222222222222","nombre":"Nuevo","descripcionModelo":"Kenwood","estado":"Pendiente","esActivable":false}],
         "activoId":"11111111-1111-1111-1111-111111111111"}
        """;

    private static Entorno ConPerfiles()
    {
        Entorno e = new();
        e.Relay.Responder = (tipo, _) => tipo == TipoComandoRig.ListarPerfiles
            ? RespuestaRemotoRig.Exito(Guid.NewGuid(), new Dictionary<string, string> { ["json"] = JsonPerfiles })
            : RespuestaRemotoRig.Exito(Guid.NewGuid());
        return e;
    }

    [Fact]
    public void LeerPerfiles_InterpretaListaYPerfilActivo()
    {
        // Act
        List<PerfilMovil> perfiles = PanelRadioMobileViewModel.LeerPerfiles(JsonPerfiles);

        // Assert
        perfiles.Should().HaveCount(2);
        perfiles[0].Activo.Should().BeTrue();
        perfiles[1].Activable.Should().BeFalse();
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("{}")]
    [InlineData("{\"perfiles\":5}")]
    public void LeerPerfiles_JsonInvalido_DevuelveListaVacia(string json)
    {
        // Act
        List<PerfilMovil> perfiles = PanelRadioMobileViewModel.LeerPerfiles(json);

        // Assert
        perfiles.Should().BeEmpty();
    }

    [Fact]
    public async Task Perfiles_Cargar_RellenaLaLista()
    {
        // Arrange
        Entorno e = ConPerfiles();

        // Act
        await e.Panel.CargarPerfilesAsync();

        // Assert
        e.Panel.Perfiles.Should().HaveCount(2);
        e.Panel.HayPerfiles.Should().BeTrue();
    }

    [Fact]
    public async Task Perfiles_PendienteDeAprobar_NoSePuedeActivarDesdeElMovil()
    {
        // Arrange
        Entorno e = ConPerfiles();
        await e.Panel.CargarPerfilesAsync();
        PerfilMovil pendiente = e.Panel.Perfiles[1];

        // Act
        await e.Panel.ActivarPerfilAsync(pendiente);

        // Assert
        e.Relay.Comandos.Should().NotContain(c => c.Tipo == TipoComandoRig.ActivarPerfil);
        e.Panel.Mensaje.Should().Contain("PC de casa");
    }

    [Fact]
    public async Task Perfiles_Aprobado_SeActivaYSeRecargaLaLista()
    {
        // Arrange
        Entorno e = ConPerfiles();
        await e.Panel.CargarPerfilesAsync();

        // Act
        await e.Panel.ActivarPerfilAsync(e.Panel.Perfiles[0]);

        // Assert
        e.Relay.Comandos.Should().ContainSingle(c => c.Tipo == TipoComandoRig.ActivarPerfil)
            .Which.Payload!["perfilId"].Should().Be("11111111-1111-1111-1111-111111111111");
        e.Panel.Mensaje.Should().Contain("Perfil activado");
    }

    [Fact]
    public async Task Perfiles_TransmitiendoPideConfirmacionYSoloSigueSiSeConfirma()
    {
        // Arrange
        Entorno e = ConPerfiles();
        await e.Panel.CargarPerfilesAsync();
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, transmitiendo: true));

        // Act
        await e.Panel.ActivarPerfilAsync(e.Panel.Perfiles[0]);
        bool pedida = e.Panel.ConfirmacionVisible;
        int antes = e.Relay.Comandos.Count(c => c.Tipo == TipoComandoRig.ActivarPerfil);
        await e.Panel.ConfirmarCambioPerfilAsync();

        // Assert
        pedida.Should().BeTrue();
        antes.Should().Be(0);
        e.Relay.Comandos.Should().ContainSingle(c => c.Tipo == TipoComandoRig.ActivarPerfil).Which.Payload!["confirmado"].Should().Be("true");
    }

    [Fact]
    public async Task Perfiles_CancelarLaConfirmacion_NoEnviaNada()
    {
        // Arrange
        Entorno e = ConPerfiles();
        await e.Panel.CargarPerfilesAsync();
        e.Relay.EmitirEstado(RelayFalso.EstadoRig(14_074_000, transmitiendo: true));
        await e.Panel.ActivarPerfilAsync(e.Panel.Perfiles[0]);

        // Act
        e.Panel.CancelarCambioPerfil();

        // Assert
        e.Panel.ConfirmacionVisible.Should().BeFalse();
        e.Relay.Comandos.Should().NotContain(c => c.Tipo == TipoComandoRig.ActivarPerfil);
    }

    [Fact]
    public async Task Perfiles_ElServidorPideConfirmar_SeMuestraLaConfirmacion()
    {
        // Arrange
        Entorno e = ConPerfiles();
        await e.Panel.CargarPerfilesAsync();
        e.Relay.Responder = (tipo, _) => tipo == TipoComandoRig.ActivarPerfil
            ? RespuestaRemotoRig.ErrorConCodigo(Guid.NewGuid(), 409, "Confirma", "confirmar_activar")
            : RespuestaRemotoRig.Exito(Guid.NewGuid());

        // Act
        await e.Panel.ActivarPerfilAsync(e.Panel.Perfiles[0]);

        // Assert
        e.Panel.ConfirmacionVisible.Should().BeTrue();
    }

    [Fact]
    public void NoExisteNingunComandoParaAprobarPerfilesDesdeElMovil()
    {
        // Act
        string[] nombres = Enum.GetNames<TipoComandoRig>();

        // Assert
        nombres.Should().NotContain(n => n.Contains("Aprobar", StringComparison.OrdinalIgnoreCase));
    }

    // ------------------------------------------------------------------ Favoritas, ajustes y modos

    [Fact]
    public async Task Favoritas_GuardarLaActual_QuedaPersistidaYSeSintonizaConUnToque()
    {
        // Arrange
        Entorno e = new();
        e.Panel.NombreFavorita = "FT8 20m";

        // Act
        e.Panel.GuardarFavorita();
        FrecuenciaFavorita favorita = e.Panel.Favoritas.Single();
        await e.Panel.SintonizarFavoritaAsync(favorita);

        // Assert
        favorita.FrecuenciaHz.Should().Be(14_074_000);
        favorita.Modo.Should().Be("USB");
        new ServicioAjustesMovil(e.Almacen).Actuales.Favoritas.Should().ContainSingle().Which.Nombre.Should().Be("FT8 20m");
        e.Relay.Comandos.Select(c => c.Tipo).Should().Equal(TipoComandoRig.CambiarFrecuencia, TipoComandoRig.CambiarModo);
    }

    [Fact]
    public void Favoritas_Quitar_SeBorraDeLaListaYDelAlmacen()
    {
        // Arrange
        Entorno e = new();
        e.Panel.GuardarFavorita();

        // Act
        e.Panel.QuitarFavorita(e.Panel.Favoritas.Single());

        // Assert
        e.Panel.Favoritas.Should().BeEmpty();
        new ServicioAjustesMovil(e.Almacen).Actuales.Favoritas.Should().BeEmpty();
    }

    [Fact]
    public void ModoUnaMano_AgrupaLosControlesEnElLadoElegido()
    {
        // Arrange
        Entorno e = new();

        // Act
        e.Ajustes.Actuales.UnaMano = "izquierda";
        e.Ajustes.Guardar();

        // Assert
        e.Panel.AlineacionControles.Should().Be(Avalonia.Layout.HorizontalAlignment.Left);
    }

    [Fact]
    public void ModoPortatil_AplicaAltoContrasteYBotonesGrandes_YAlDesactivarRestauraElTema()
    {
        // Arrange
        Mock<IServicioTemas> temas = new();
        temas.SetupGet(t => t.Preferencia).Returns(CatalogoTemas.IdOscuro);
        Entorno e = new(temas: temas.Object);

        // Act
        e.Ajustes.Actuales.ModoPortatil = true;
        e.Ajustes.Guardar();
        double alturaPortatil = e.Panel.AlturaBoton;
        e.Ajustes.Actuales.ModoPortatil = false;
        e.Ajustes.Guardar();

        // Assert
        alturaPortatil.Should().BeGreaterThan(48);
        e.Panel.AlturaBoton.Should().Be(48);
        temas.Verify(t => t.CambiarTemaAsync(CatalogoTemas.IdContrasteOscuro, It.IsAny<CancellationToken>()), Times.Once);
        temas.Verify(t => t.CambiarTemaAsync(CatalogoTemas.IdOscuro, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Ajustes_PantallaEncendida_SeAplicaAlSistema()
    {
        // Arrange
        Mock<IPantallaEncendida> pantalla = new();
        Entorno e = new();
        PanelRadioMobileViewModel panel = new(
            e.Relay, new TextosMovil(), e.Ajustes, e.Registro, e.Alertas, e.Biometria.Object, e.Vibracion.Object, pantalla.Object, new HiloUiInmediato(), e.Reloj);

        // Act
        e.Ajustes.Actuales.PantallaEncendida = true;
        e.Ajustes.Guardar();

        // Assert
        pantalla.Verify(p => p.Establecer(true), Times.AtLeastOnce);
        panel.Should().NotBeNull();
    }

    [Fact]
    public void Textos_CambiarElIdioma_ActualizaElTextoDeEstado()
    {
        // Arrange
        Entorno e = new();
        e.Relay.EmitirServicio(false);
        string enEspanol = e.Panel.EstadoConexionTexto;

        // Act
        e.Panel.Textos.Idioma = "en";

        // Assert
        enEspanol.Should().Contain("Radio no disponible");
        e.Panel.EstadoConexionTexto.Should().Contain("Radio unavailable");
    }

    [Fact]
    public void Constructor_ArgumentosNulos_Lanza()
    {
        // Act
        Action accion = () => new PanelRadioMobileViewModel(null!, new TextosMovil(), null!, null!, null!, null!, null!, null!, null!, TimeProvider.System);

        // Assert
        accion.Should().Throw<ArgumentNullException>();
    }
}
