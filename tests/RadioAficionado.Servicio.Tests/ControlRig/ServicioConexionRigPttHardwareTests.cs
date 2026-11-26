using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Ptt;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Integracion de la tarjeta CM108 y del pin de la placa con la conexion del radio y el coordinador (PRP ptt-gpio-cm108):
/// todo PTT pasa por el coordinador, se libera al fallar o desconectar y la prueba nunca transmite sin pasar por el.
/// Siempre con controladores de prueba: ninguna prueba emite PTT real.
/// </summary>
public sealed class ServicioConexionRigPttHardwareTests : IDisposable
{
    private readonly TiempoFalsoPtt _reloj = new();
    private readonly CoordinadorPtt _coordinador;
    private readonly FabricaControladoresPttFalsa _fabricaPtt = new();
    private readonly RegistroTransmisionesMemoria _registro = new();

    public ServicioConexionRigPttHardwareTests()
    {
        _coordinador = new CoordinadorPtt(_reloj, null, null, _registro, new AlmacenBloqueoMemoria());
    }

    public void Dispose() => _coordinador.Dispose();

    private EntornoConexionRig Entorno(bool conFabrica = true) => new(_coordinador, conFabrica ? _fabricaPtt : null);

    private static PerfilRadio PerfilTarjeta(ConfiguracionPtt? ptt = null) => EntornoConexionRig.PerfilHamlib("Tarjeta") with
    {
        MetodoPtt = MetodoPttPerfil.TarjetaCm108,
        Ptt = ptt ?? new ConfiguracionPtt { Dispositivo = "hid-1", PinTarjeta = 3 }
    };

    [Fact]
    public async Task Activar_ConTarjeta_PonePttEnReposoAntesDeUsarlo_YElMotorNoActivaElPtt()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeTrue();
        _fabricaPtt.Creados.Should().ContainSingle().Which.Llamadas.Should().Equal("REPOSO");
        entorno.Motor.Arrancados.Single().MetodoPtt.Should().Be(MetodoPttPerfil.TarjetaCm108);
    }

    [Fact]
    public async Task Pttpor_Tarjeta_PasaPorElCoordinador_LaOrdenVaAlControladorYNuncaALaRadio()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        ControladorPttFalso controlador = _fabricaPtt.Creados.Single();

        // Act
        RespuestaPtt activar = await _coordinador.ActivarAsync("local:a");
        RespuestaPtt soltar = await _coordinador.LiberarAsync("local:a");

        // Assert
        activar.Exito.Should().BeTrue();
        soltar.Exito.Should().BeTrue();
        controlador.Llamadas.Should().Equal("REPOSO", "ACTIVAR", "LIBERAR");
        entorno.Fabrica.Creados.Single().Control.Llamadas.Should().NotContain(l => l.StartsWith("PTT"));
        _registro.Anotadas.Should().ContainSingle().Which.Metodo.Should().Be(MetodoPttPerfil.TarjetaCm108);
    }

    [Fact]
    public async Task Ptt_DelCodigoInterno_TambienPasaPorElCoordinador_ConElLimiteDelPerfil()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta(new ConfiguracionPtt { LimiteSegundos = 20 }));
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Act
        await entorno.Servicio.ControlRig!.CambiarPttAsync(true);
        _reloj.Avanzar(TimeSpan.FromSeconds(21));
        bool liberado = await _coordinador.VigilarAsync();

        // Assert
        liberado.Should().BeTrue();
        _coordinador.LimiteTransmision.Should().Be(TimeSpan.FromSeconds(20));
        _fabricaPtt.Creados.Single().Llamadas.Last().Should().Be("LIBERAR");
        _registro.Anotadas.Single().Causa.Should().Be(MotivoLiberacionPtt.LimiteDeTiempo);
    }

    [Fact]
    public async Task Ptt_ConElModoBloqueoActivo_ElCodigoInternoNoPuedeTransmitir()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        await _coordinador.EstablecerBloqueoAsync(true, "local");

        // Act
        Func<Task> accion = () => entorno.Servicio.ControlRig!.CambiarPttAsync(true);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>().WithMessage("*bloqueado*");
        _fabricaPtt.Creados.Single().Llamadas.Should().NotContain("ACTIVAR");
    }

    [Fact]
    public async Task Activar_ConPin_UsaElControladorDeHardware()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta(new ConfiguracionPtt { ChipGpio = "gpiochip0", LineaGpio = 17 }) with { MetodoPtt = MetodoPttPerfil.PinGpio, Nombre = "Pin" });

        // Act: en Windows el validador rechaza el pin; el sistema real de la prueba puede ser Linux o no.
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        if (OperatingSystem.IsLinux())
        {
            resultado.Exito.Should().BeTrue();
            _fabricaPtt.Creados.Single().Metodo.Should().Be(MetodoPttPerfil.PinGpio);
        }
        else
        {
            resultado.Exito.Should().BeFalse();
            resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PerfilInvalido);
            resultado.Mensaje.Texto.Should().Contain("Linux");
            _fabricaPtt.Creados.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Activar_SinFabricaDeHardware_FallaConUnMensajeClaro_NoSeSustituyePorLaOrdenGenerica()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno(conFabrica: false);
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PttHardwareFallo);
        entorno.Servicio.Conectado.Should().BeFalse();
        entorno.Motor.Paradas.Should().BeGreaterThan(0);
        entorno.Fabrica.Creados.Single().Control.Liberado.Should().BeTrue();
    }

    [Fact]
    public async Task Activar_LaTarjetaNoSePuedePonerEnReposo_NoSeActivaElPerfil_YSeExplicaElMotivo()
    {
        // Arrange
        _fabricaPtt.Preparar = c => c.Fallos["REPOSO"] = new UnauthorizedAccessException("permiso denegado");
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());

        // Act
        ResultadoActivacionRig resultado = await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PttHardwareFallo);
        resultado.Mensaje.Texto.Should().Contain("CM108").And.Contain("permiso denegado");
        _fabricaPtt.Creados.Single().Liberado.Should().BeTrue();
        entorno.Servicio.Conectado.Should().BeFalse();
    }

    [Fact]
    public async Task Desconectar_SueltaElPttYDejaLaSalidaEnReposoAlCerrar()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        await _coordinador.ActivarAsync("local:a");
        ControladorPttFalso controlador = _fabricaPtt.Creados.Single();

        // Act
        await entorno.Servicio.DesconectarAsync();

        // Assert
        controlador.Llamadas.Should().ContainInOrder("ACTIVAR", "LIBERAR", "DISPOSE");
        _coordinador.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task CambioDePerfil_TransmitiendoConConfirmacion_SueltaAntesDeCambiar()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio tarjeta = await entorno.GuardarAsync(PerfilTarjeta());
        PerfilRadio otro = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("Otro"));
        await entorno.Servicio.ActivarPerfilAsync(tarjeta.Id);
        await _coordinador.ActivarAsync("local:a");
        ControladorPttFalso controlador = _fabricaPtt.Creados.Single();

        // Act
        await entorno.Servicio.ActivarPerfilAsync(otro.Id, confirmado: true);

        // Assert
        controlador.Llamadas.Should().ContainInOrder("ACTIVAR", "LIBERAR", "DISPOSE");
        _registro.Anotadas.Should().ContainSingle();
    }

    [Fact]
    public async Task DispositivoDesconectado_TransmitiendoSeDaElPttPorLiberadoYSeAvisa()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        List<AvisoPtt> avisos = new();
        _coordinador.AvisoEmitido += (_, a) => avisos.Add(a);
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        await _coordinador.ActivarAsync("local:a");

        // Act
        _fabricaPtt.Creados.Single().SimularDesconexion("tarjeta USB");
        await Task.Delay(200);

        // Assert
        _coordinador.Transmitiendo.Should().BeFalse();
        avisos.Should().Contain(a => a.Tipo == TipoAvisoPtt.DispositivoDesconectado);
        _registro.Anotadas.Single().Causa.Should().Be(MotivoLiberacionPtt.DispositivoDesconectado);
    }

    // ---------------------------------------------------------------- prueba de PTT

    [Fact]
    public async Task ProbarPtt_ConTarjetaYPerfilSinActivar_PasaPorElCoordinador_TransmiteComoMaximo2sYLiberaSiempre()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(perfil, 60_000, default);

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.PttLiberado.Should().BeTrue();
        ControladorPttFalso controlador = _fabricaPtt.Creados.Single();
        controlador.Llamadas.Should().ContainInOrder("REPOSO", "ACTIVAR", "LIBERAR", "DISPOSE");
        _registro.Anotadas.Should().ContainSingle("la prueba tambien queda en el historial");
        _coordinador.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task ProbarPtt_ConElModoBloqueoActivo_SeRechazaSinActivarNingunaLinea()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());
        await _coordinador.EstablecerBloqueoAsync(true, "local");

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(perfil);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PttBloqueado);
        _fabricaPtt.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task ProbarPtt_FallaAlActivar_LiberaIgualmenteYMuestraElMotivo()
    {
        // Arrange
        _fabricaPtt.Preparar = c => c.Fallos["ACTIVAR"] = new IOException("tarjeta no responde");
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(perfil);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.PttLiberado.Should().BeTrue();
        resultado.Mensaje.Texto.Should().Contain("tarjeta no responde");
        _fabricaPtt.Creados.Single().Llamadas.Should().Contain("LIBERAR");
        _coordinador.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task ProbarPtt_NoSePuedeConfirmarLaLiberacion_SeDesconectaPorSeguridad()
    {
        // Arrange
        _fabricaPtt.Preparar = c => c.Fallos["LIBERAR"] = new IOException("no suelta");
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(perfil, 100);

        // Assert
        resultado.PttLiberado.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PttNoLiberado);
        entorno.Servicio.Conectado.Should().BeFalse();
    }

    [Fact]
    public async Task ProbarPttEnSeco_ActivaYLibera_SinAudio_YLeeElEstadoDeLaSalida()
    {
        // Arrange
        _fabricaPtt.Preparar = c => c.Lectura = false;
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(perfil, 500, default, enSeco: true);

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.EnSeco.Should().BeTrue();
        resultado.EstadoLeidoActivo.Should().BeTrue();
        resultado.EstadoLeidoLiberado.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PruebaPttSecoCorrecta);
    }

    [Fact]
    public async Task ProbarPttEnSeco_ConUnDispositivoQueNoSePuedeLeer_DevuelveEstadoLeidoNulo()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = await entorno.GuardarAsync(PerfilTarjeta());

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(perfil, 500, default, enSeco: true);

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.EstadoLeidoActivo.Should().BeNull();
        resultado.EstadoLeidoLiberado.Should().BeNull();
    }

    [Fact]
    public async Task ProbarPtt_ConVox_NoHayNadaQueProbar_YNoTocaElCoordinador()
    {
        // Arrange
        await using EntornoConexionRig entorno = Entorno();
        PerfilRadio perfil = EntornoConexionRig.PerfilHamlib("Vox") with { MetodoPtt = MetodoPttPerfil.Vox };

        // Act
        ResultadoPruebaPtt resultado = await entorno.Servicio.ProbarPttAsync(perfil);

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Mensaje.Codigo.Should().Be(TextosControlRig.Codigos.PruebaPttVox);
    }
}
