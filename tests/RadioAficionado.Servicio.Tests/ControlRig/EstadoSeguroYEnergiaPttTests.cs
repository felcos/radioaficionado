using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Infraestructura.Tests.Rig.Ptt;
using RadioAficionado.Nativo.Rig.Ptt;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Pruebas del estado seguro (liberar al arrancar y al parar), de la liberacion por suspension del sistema, del buffer de avisos
/// y de la disponibilidad de metodos. Ninguna prueba emite PTT real.
/// </summary>
public sealed class EstadoSeguroYEnergiaPttTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-seguro-" + Guid.NewGuid().ToString("N"));
    private readonly TiempoFalsoPtt _reloj = new();
    private readonly ControlRigFalso _radio = new() { Conectado = true };
    private readonly CoordinadorPtt _coordinador;
    private readonly RepositorioPerfilesRadioJson _repositorio;

    public EstadoSeguroYEnergiaPttTests()
    {
        _coordinador = new CoordinadorPtt(_reloj);
        _coordinador.Vincular(_radio);
        _repositorio = new RepositorioPerfilesRadioJson(Path.Combine(_carpeta, "perfiles-radio.json"));
    }

    public void Dispose()
    {
        _coordinador.Dispose();
        try
        {
            if (Directory.Exists(_carpeta))
            {
                Directory.Delete(_carpeta, true);
            }
        }
        catch (IOException)
        {
            // Limpieza de temporales.
        }
    }

    private async Task<PerfilRadio> GuardarAsync(string nombre, MetodoPttPerfil metodo, ConfiguracionPtt? ptt = null)
    {
        PerfilRadio perfil = EntornoConexionRig.PerfilHamlib(nombre) with { MetodoPtt = metodo, Ptt = ptt ?? new ConfiguracionPtt() };
        await _repositorio.GuardarAsync(perfil);
        return perfil;
    }

    // ---------------------------------------------------------------- liberar al arrancar

    [Fact]
    public async Task Arrancar_LiberaLaSalidaDeCadaPerfilConHardwarePropio_YAnotaElArranqueCorrecto()
    {
        // Arrange
        FabricaControladoresPttFalsa fabrica = new();
        await GuardarAsync("Tarjeta", MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { Dispositivo = "hid-1" });
        await GuardarAsync("Pin", MetodoPttPerfil.PinGpio, new ConfiguracionPtt { ChipGpio = "gpiochip0", LineaGpio = 17 });
        await GuardarAsync("Orden", MetodoPttPerfil.Cat);
        ServicioEstadoSeguroPtt servicio = new(_repositorio, fabrica, _coordinador);

        // Act
        await servicio.StartAsync(default);

        // Assert
        fabrica.Creados.Should().HaveCount(2);
        fabrica.Creados.Should().OnlyContain(c => c.Llamadas.SequenceEqual(new[] { "LIBERAR", "DISPOSE" }));
        _coordinador.EstadoArranque.Should().Be(EstadoArranquePtt.Listo);
    }

    [Fact]
    public async Task Arrancar_DosPerfilesConLaMismaSalida_SoloSeLiberaUnaVez()
    {
        // Arrange
        FabricaControladoresPttFalsa fabrica = new();
        ConfiguracionPtt ptt = new() { Dispositivo = "hid-1", PinTarjeta = 3 };
        await GuardarAsync("A", MetodoPttPerfil.TarjetaCm108, ptt);
        await GuardarAsync("B", MetodoPttPerfil.TarjetaCm108, ptt);
        ServicioEstadoSeguroPtt servicio = new(_repositorio, fabrica, _coordinador);

        // Act
        await servicio.StartAsync(default);

        // Assert
        fabrica.Creados.Should().ContainSingle();
    }

    [Fact]
    public async Task Arrancar_ConUnaLiberacionQueFalla_NoSePermiteTransmitirHastaConfirmar()
    {
        // Arrange
        FabricaControladoresPttFalsa fabrica = new() { Preparar = c => c.Fallos["LIBERAR"] = new UnauthorizedAccessException("sin permisos") };
        await GuardarAsync("Tarjeta", MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { Dispositivo = "hid-1" });
        ServicioEstadoSeguroPtt servicio = new(_repositorio, fabrica, _coordinador);
        List<AvisoPtt> avisos = new();
        _coordinador.AvisoEmitido += (_, a) => avisos.Add(a);

        // Act
        bool correcto = await servicio.LiberarAlArrancarAsync();
        RespuestaPtt bloqueada = await _coordinador.ActivarAsync("local:a");
        _coordinador.ConfirmarArranque();
        RespuestaPtt permitida = await _coordinador.ActivarAsync("local:a");

        // Assert
        correcto.Should().BeFalse();
        bloqueada.Resultado.Should().Be(ResultadoPtt.Bloqueado);
        permitida.Exito.Should().BeTrue();
        avisos.Should().ContainSingle(a => a.Tipo == TipoAvisoPtt.ArranqueFallido);
        fabrica.Creados.Single().Liberado.Should().BeTrue("el controlador se cierra aunque falle");
    }

    [Fact]
    public async Task Arrancar_ElMetodoNoEstaDisponibleEnEsteSistema_NoSeCuentaComoFallo()
    {
        // Arrange
        FabricaControladoresPttFalsa fabrica = new() { Preparar = c => c.Fallos["LIBERAR"] = new PlatformNotSupportedException("solo Linux") };
        await GuardarAsync("Pin", MetodoPttPerfil.PinGpio, new ConfiguracionPtt { ChipGpio = "gpiochip0" });
        ServicioEstadoSeguroPtt servicio = new(_repositorio, fabrica, _coordinador);

        // Act
        bool correcto = await servicio.LiberarAlArrancarAsync();

        // Assert
        correcto.Should().BeTrue();
    }

    [Fact]
    public async Task Arrancar_SinPerfiles_QuedaListoSinTocarNada()
    {
        // Arrange
        FabricaControladoresPttFalsa fabrica = new();
        ServicioEstadoSeguroPtt servicio = new(_repositorio, fabrica, _coordinador);

        // Act
        bool correcto = await servicio.LiberarAlArrancarAsync();

        // Assert
        correcto.Should().BeTrue();
        fabrica.Creados.Should().BeEmpty();
    }

    [Fact]
    public async Task Arrancar_SinFabricaDeHardware_NoHayNadaQueLiberar()
    {
        // Arrange
        await GuardarAsync("Tarjeta", MetodoPttPerfil.TarjetaCm108);
        ServicioEstadoSeguroPtt servicio = new(_repositorio, null, _coordinador);

        // Act
        bool correcto = await servicio.LiberarAlArrancarAsync();

        // Assert
        correcto.Should().BeTrue();
    }

    [Fact]
    public async Task Arrancar_UnaLiberacionQueSeCuelga_SeCortaA3sYSeBloqueaHastaConfirmar()
    {
        // Arrange
        LentoPorCancelacion fabrica = new();
        await GuardarAsync("Tarjeta", MetodoPttPerfil.TarjetaCm108);
        ServicioEstadoSeguroPtt servicio = new(_repositorio, fabrica, _coordinador, null, TimeSpan.FromMilliseconds(300));

        // Act
        bool correcto = await servicio.LiberarAlArrancarAsync();

        // Assert
        correcto.Should().BeFalse();
        _coordinador.EstadoArranque.Should().Be(EstadoArranquePtt.Fallido);
    }

    private sealed class LentoPorCancelacion : IFabricaControladoresPtt
    {
        public IControladorPtt? CrearHardwarePropio(PerfilRadio perfil) => new ColgadoSinResponder();
    }

    private sealed class ColgadoSinResponder : IControladorPtt
    {
        public CapacidadesControladorPtt Capacidades => new(MetodoPttPerfil.TarjetaCm108, false, true, "colgado");

        public bool EstaActivo => false;

        public event EventHandler<string>? DispositivoDesconectado
        {
            add { }
            remove { }
        }

        public Task PonerEnReposoAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task ActivarAsync(CancellationToken ct = default) => Task.CompletedTask;

        public async Task LiberarAsync(CancellationToken ct = default) => await Task.Delay(Timeout.Infinite, ct);

        public Task<bool?> LeerActivoAsync(CancellationToken ct = default) => Task.FromResult<bool?>(null);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Arrancar_ConControladoresRealesYDoblesDeHid_EscribeElInformeDeReposo_YUnaTarjetaDesenchufadaNoEsFallo()
    {
        // Arrange
        ProveedorHidFalso hid = new();
        hid.AnadirCm108("hid-1");
        FabricaControladoresPtt fabrica = new(hid, new ProveedorGpioFalso(), new RelojInertePtt());
        await GuardarAsync("Conectada", MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { Dispositivo = "hid-1", PinTarjeta = 3 });
        await GuardarAsync("Ausente", MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { Dispositivo = "hid-2", PinTarjeta = 3 });
        ServicioEstadoSeguroPtt servicio = new(_repositorio, fabrica, _coordinador);

        // Act
        bool correcto = await servicio.LiberarAlArrancarAsync();

        // Assert
        correcto.Should().BeTrue();
        hid.Instancia("hid-1").Informes.Should().NotBeEmpty();
        hid.Instancia("hid-1").Informes.First().Should().Equal(0x00, 0x00, 0x00, 0x04, 0x00);
    }

    [Fact]
    public async Task Arrancar_ConUnaTarjetaSinPermisos_ElArranqueQuedaFallido()
    {
        // Arrange
        ProveedorHidFalso hid = new();
        hid.AnadirCm108("hid-1");
        hid.FallosApertura["hid-1"] = new UnauthorizedAccessException();
        FabricaControladoresPtt fabrica = new(hid, new ProveedorGpioFalso(), new RelojInertePtt());
        await GuardarAsync("Tarjeta", MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { Dispositivo = "hid-1" });
        ServicioEstadoSeguroPtt servicio = new(_repositorio, fabrica, _coordinador);

        // Act
        bool correcto = await servicio.LiberarAlArrancarAsync();

        // Assert
        correcto.Should().BeFalse();
        _coordinador.EstadoArranque.Should().Be(EstadoArranquePtt.Fallido);
    }

    [Fact]
    public async Task Parar_SueltaElPttActivo_AntesDeSalir()
    {
        // Arrange
        ServicioEstadoSeguroPtt servicio = new(_repositorio, null, _coordinador);
        await _coordinador.ActivarAsync("local:a");

        // Act
        await servicio.StopAsync(default);

        // Assert
        _coordinador.Transmitiendo.Should().BeFalse();
        _radio.Llamadas.Last().Should().Be("PTT 0");
    }

    // ---------------------------------------------------------------- suspension del sistema

    private sealed class FuenteEnergiaFalsa : IFuenteEventosEnergia
    {
        public event Action? Suspendiendo;

        public void Suspender() => Suspendiendo?.Invoke();
    }

    [Fact]
    public async Task Suspension_ElEventoDelSistemaLiberaElPttAntesDeSuspender()
    {
        // Arrange
        FuenteEnergiaFalsa fuente = new();
        using VigilanteEnergiaPtt vigilante = new(_coordinador, fuente, _reloj);
        await vigilante.StartAsync(default);
        await _coordinador.ActivarAsync("local:a");
        List<LiberacionPtt> liberaciones = new();
        _coordinador.PttLiberado += (_, l) => liberaciones.Add(l);

        // Act
        fuente.Suspender();

        // Assert
        _coordinador.Transmitiendo.Should().BeFalse();
        liberaciones.Should().ContainSingle().Which.Motivo.Should().Be(MotivoLiberacionPtt.Suspension);
    }

    [Fact]
    public async Task Suspension_UnSaltoDeRelojGrandeAlReanudar_LiberaElPtt()
    {
        // Arrange
        using VigilanteEnergiaPtt vigilante = new(_coordinador, null, _reloj);
        await _coordinador.ActivarAsync("local:a");

        // Act
        _reloj.Avanzar(TimeSpan.FromMinutes(30));
        bool liberado = await vigilante.ComprobarSaltoDeRelojAsync();

        // Assert
        liberado.Should().BeTrue();
        _coordinador.Transmitiendo.Should().BeFalse();
    }

    [Fact]
    public async Task Suspension_ElPasoNormalDelTiempo_NoLiberaNada()
    {
        // Arrange
        using VigilanteEnergiaPtt vigilante = new(_coordinador, null, _reloj);
        await _coordinador.ActivarAsync("local:a");

        // Act
        _reloj.Avanzar(TimeSpan.FromSeconds(1));
        bool liberado = await vigilante.ComprobarSaltoDeRelojAsync();

        // Assert
        liberado.Should().BeFalse();
        _coordinador.Transmitiendo.Should().BeTrue();
    }

    // ---------------------------------------------------------------- avisos y disponibilidad

    [Fact]
    public async Task BufferAvisos_GuardaLosAvisosConNumeroYDevuelveSoloLosNuevos()
    {
        // Arrange
        using BufferAvisosPtt buffer = new(_coordinador, _reloj);

        // Act
        await _coordinador.EstablecerBloqueoAsync(true, "local");
        await _coordinador.EstablecerBloqueoAsync(false, "local");
        long ultimo = buffer.Ultimo;
        _coordinador.RegistrarArranque(false, "x");

        // Assert
        ultimo.Should().Be(2);
        buffer.Desde(0).Should().HaveCount(3);
        buffer.Desde(ultimo).Should().ContainSingle().Which.Aviso.Tipo.Should().Be(TipoAvisoPtt.ArranqueFallido);
    }

    [Fact]
    public void BufferAvisos_ConservaComoMaximo50()
    {
        // Arrange
        using BufferAvisosPtt buffer = new(_coordinador, _reloj);

        // Act
        for (int i = 0; i < 80; i++)
        {
            _coordinador.RegistrarArranque(false, "x");
        }

        // Assert
        buffer.Desde(0).Should().HaveCount(50);
        buffer.Ultimo.Should().Be(80);
    }

    [Fact]
    public void Disponibilidad_SeisMetodos_ConElMotivoCuandoNoEstaDisponible()
    {
        // Arrange
        ProveedorHidFalso hid = new();
        ProveedorGpioFalso gpio = new() { Motivo = "solo_linux" };

        // Act
        IReadOnlyList<DisponibilidadMetodoPtt> metodos = DisponibilidadMetodosPtt.Obtener(hid, gpio);

        // Assert
        metodos.Select(m => m.Metodo).Should().BeEquivalentTo(Enum.GetValues<MetodoPttPerfil>());
        metodos.Single(m => m.Metodo == MetodoPttPerfil.PinGpio).Should().Be(new DisponibilidadMetodoPtt(MetodoPttPerfil.PinGpio, false, "solo_linux"));
        metodos.Single(m => m.Metodo == MetodoPttPerfil.TarjetaCm108).Disponible.Should().BeTrue();
        metodos.Where(m => m.Metodo is MetodoPttPerfil.Cat or MetodoPttPerfil.Dtr or MetodoPttPerfil.Rts or MetodoPttPerfil.Vox).Should().OnlyContain(m => m.Disponible);
    }

    [Fact]
    public void Disponibilidad_HidNoDisponible_LaTarjetaAparecePorSuMotivo()
    {
        // Act
        IReadOnlyList<DisponibilidadMetodoPtt> metodos = DisponibilidadMetodosPtt.Obtener(new ProveedorHidFalso { MotivoNoDisponible = "no_se_puede_enumerar" }, new ProveedorGpioFalso());

        // Assert
        metodos.Single(m => m.Metodo == MetodoPttPerfil.TarjetaCm108).Motivo.Should().Be("no_se_puede_enumerar");
        metodos.Single(m => m.Metodo == MetodoPttPerfil.PinGpio).Disponible.Should().BeTrue();
    }
}
