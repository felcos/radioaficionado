using System.Diagnostics;
using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Nativo.Rig.Ptt;

namespace RadioAficionado.Infraestructura.Tests.Rig.Ptt;

/// <summary>
/// Pruebas del informe HID de las tarjetas CM108 y de los controladores de PTT por tarjeta y por pin. Todo con dobles: nunca se emite PTT real.
/// </summary>
public sealed class ControladoresHardwarePttTests
{
    // ---------------------------------------------------------------- informe HID

    [Fact]
    public void InformeCm108_Pin3Alto_EscribeElBitDosEnDatosYEnDireccion()
    {
        // Act: GPIO3 es el bit 2 (ptt_bitnum = 2 en Hamlib), igual que el informe de Hamlib y de Direwolf.
        byte[] informe = InformeCm108.Construir(3, true);

        // Assert
        informe.Should().Equal(0x00, 0x00, 0x04, 0x04, 0x00);
    }

    [Fact]
    public void InformeCm108_Pin3Bajo_DejaLosDatosAcero_ConLaDireccionDeSalida()
    {
        // Act
        byte[] informe = InformeCm108.Construir(3, false);

        // Assert
        informe.Should().Equal(0x00, 0x00, 0x00, 0x04, 0x00);
    }

    [Theory]
    [InlineData(1, 0x01)]
    [InlineData(2, 0x02)]
    [InlineData(4, 0x08)]
    [InlineData(8, 0x80)]
    public void InformeCm108_CadaPinOcupaSuPropioBit(int pin, byte mascara)
    {
        // Act
        byte[] informe = InformeCm108.Construir(pin, true);

        // Assert
        informe[2].Should().Be(mascara);
        informe[3].Should().Be(mascara);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(-1)]
    public void InformeCm108_PinFueraDeRango_Lanza(int pin)
    {
        // Act
        Action accion = () => InformeCm108.Construir(pin, true);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(0x0D8C, 0x0008, "CM108/CM109/CM119", 4)]
    [InlineData(0x0D8C, 0x000F, "CM108/CM109/CM119", 4)]
    [InlineData(0x0D8C, 0x0012, "CM108B", 4)]
    [InlineData(0x0D8C, 0x0013, "CM119B", 8)]
    [InlineData(0x0D8C, 0x013A, "CM119A", 8)]
    [InlineData(0x0C76, 0x1605, "SSS1621/SSS1623", 2)]
    [InlineData(0x0C76, 0x160B, "SSS1621/SSS1623", 2)]
    [InlineData(0x1209, 0x7388, "AIOC", 4)]
    public void InformeCm108_Reconocer_ListaLasTarjetasConocidas(int fabricante, int producto, string chip, int pines)
    {
        // Act
        (string Chip, int Pines)? reconocida = InformeCm108.Reconocer(fabricante, producto);

        // Assert
        reconocida.Should().NotBeNull();
        reconocida!.Value.Chip.Should().Be(chip);
        reconocida.Value.Pines.Should().Be(pines);
    }

    [Theory]
    [InlineData(0x046D, 0xC31C)]
    [InlineData(0x0D8C, 0x0100)]
    [InlineData(0x0C76, 0x0001)]
    public void InformeCm108_Reconocer_UnDispositivoDesconocidoNoSeReconoce(int fabricante, int producto)
    {
        // Act / Assert
        InformeCm108.Reconocer(fabricante, producto).Should().BeNull();
    }

    // ---------------------------------------------------------------- controlador de tarjeta

    private static (ControladorPttCm108 Controlador, ProveedorHidFalso Proveedor, HidFalso Hid) CrearCm108(ConfiguracionPtt? configuracion = null)
    {
        ProveedorHidFalso proveedor = new();
        string ruta = proveedor.AnadirCm108("hid-1");
        ConfiguracionPtt ajustes = configuracion ?? new ConfiguracionPtt { Dispositivo = ruta, PinTarjeta = 3 };
        ControladorPttCm108 controlador = new(proveedor, ajustes, new RelojInertePtt());
        return (controlador, proveedor, proveedor.Instancia(ruta));
    }

    [Fact]
    public async Task Cm108_Activar_EscribeElInformeDeSalidaActiva()
    {
        // Arrange
        (ControladorPttCm108 controlador, _, HidFalso hid) = CrearCm108();

        // Act
        await controlador.ActivarAsync();

        // Assert
        hid.Informes.Should().ContainSingle().Which.Should().Equal(0x00, 0x00, 0x04, 0x04, 0x00);
        controlador.EstaActivo.Should().BeTrue();
    }

    [Fact]
    public async Task Cm108_Liberar_EscribeElInformeDeSalidaEnReposo()
    {
        // Arrange
        (ControladorPttCm108 controlador, _, HidFalso hid) = CrearCm108();
        await controlador.ActivarAsync();

        // Act
        await controlador.LiberarAsync();

        // Assert
        hid.Informes.Last().Should().Equal(0x00, 0x00, 0x00, 0x04, 0x00);
        controlador.EstaActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Cm108_PolaridadInvertida_ElReposoEsAltoYElPttActivoEsBajo()
    {
        // Arrange
        (ControladorPttCm108 controlador, _, HidFalso hid) = CrearCm108(new ConfiguracionPtt { Dispositivo = "hid-1", PinTarjeta = 3, PolaridadInvertida = true });

        // Act
        await controlador.PonerEnReposoAsync();
        await controlador.ActivarAsync();
        await controlador.LiberarAsync();

        // Assert
        hid.Informes[0].Should().Equal(0x00, 0x00, 0x04, 0x04, 0x00);
        hid.Informes[1].Should().Equal(0x00, 0x00, 0x00, 0x04, 0x00);
        hid.Informes[2].Should().Equal(0x00, 0x00, 0x04, 0x04, 0x00);
    }

    [Fact]
    public async Task Cm108_SinDispositivoElegido_UsaLaPrimeraTarjetaCompatible()
    {
        // Arrange
        ProveedorHidFalso proveedor = new();
        proveedor.Dispositivos.Add(new InformacionHid("teclado", 0x046D, 0xC31C, "Teclado", null));
        proveedor.AnadirCm108("tarjeta-a");
        ControladorPttCm108 controlador = new(proveedor, new ConfiguracionPtt(), new RelojInertePtt());

        // Act
        await controlador.ActivarAsync();

        // Assert
        proveedor.Instancia("tarjeta-a").Informes.Should().ContainSingle();
        proveedor.Instancia("teclado").Informes.Should().BeEmpty();
    }

    [Fact]
    public async Task Cm108_DosTarjetasIguales_SeUsaLaElegidaPorSuRuta()
    {
        // Arrange
        ProveedorHidFalso proveedor = new();
        proveedor.AnadirCm108("ruta-usb-1");
        proveedor.AnadirCm108("ruta-usb-2");
        ControladorPttCm108 controlador = new(proveedor, new ConfiguracionPtt { Dispositivo = "ruta-usb-2" }, new RelojInertePtt());

        // Act
        await controlador.ActivarAsync();

        // Assert
        proveedor.Instancia("ruta-usb-2").Informes.Should().ContainSingle();
        proveedor.Instancia("ruta-usb-1").Informes.Should().BeEmpty();
    }

    [Fact]
    public async Task Cm108_ActivarSinTarjeta_LanzaConUnMensajeClaro_YNoQuedaActivo()
    {
        // Arrange
        ControladorPttCm108 controlador = new(new ProveedorHidFalso(), new ConfiguracionPtt(), new RelojInertePtt());

        // Act
        Func<Task> accion = () => controlador.ActivarAsync();

        // Assert
        (await accion.Should().ThrowAsync<IOException>()).WithMessage("*tarjeta compatible*");
        controlador.EstaActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Cm108_FaltanPermisos_ActivarLanzaUnauthorizedAccess()
    {
        // Arrange
        ProveedorHidFalso proveedor = new();
        proveedor.AnadirCm108("hid-1");
        proveedor.FallosApertura["hid-1"] = new UnauthorizedAccessException();
        ControladorPttCm108 controlador = new(proveedor, new ConfiguracionPtt { Dispositivo = "hid-1" }, new RelojInertePtt());

        // Act
        Func<Task> accion = () => controlador.ActivarAsync();

        // Assert
        await accion.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Cm108_LiberarSinTarjetaConectada_NoLanza_PorqueSinTarjetaNoHayPtt()
    {
        // Arrange: tras un cierre brusco la tarjeta ya no esta enchufada.
        ControladorPttCm108 controlador = new(new ProveedorHidFalso(), new ConfiguracionPtt(), new RelojInertePtt());

        // Act
        Func<Task> accion = () => controlador.LiberarAsync();

        // Assert
        await accion.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Cm108_LiberarSinHaberAbierto_DejaLaSalidaEnReposo_ParaElEstadoSeguroDelArranque()
    {
        // Arrange
        ProveedorHidFalso proveedor = new();
        proveedor.AnadirCm108("hid-1");
        ControladorPttCm108 controlador = new(proveedor, new ConfiguracionPtt { Dispositivo = "hid-1" }, new RelojInertePtt());

        // Act
        await controlador.LiberarAsync();

        // Assert
        proveedor.Instancia("hid-1").Informes.Should().ContainSingle().Which.Should().Equal(0x00, 0x00, 0x00, 0x04, 0x00);
    }

    [Fact]
    public async Task Cm108_LiberarConLaTarjetaDesenchufadaTrasActivar_NoLanzaYLaDaPorLiberada()
    {
        // Arrange
        (ControladorPttCm108 controlador, _, HidFalso hid) = CrearCm108();
        await controlador.ActivarAsync();
        hid.Presente = false;

        // Act
        Func<Task> accion = () => controlador.LiberarAsync();

        // Assert
        await accion.Should().NotThrowAsync();
        controlador.EstaActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Cm108_SeDesenchufaMientrasTransmite_AvisaUnaSolaVez_YDaElPttPorLiberado()
    {
        // Arrange
        (ControladorPttCm108 controlador, _, HidFalso hid) = CrearCm108();
        List<string> avisos = new();
        controlador.DispositivoDesconectado += (_, detalle) => avisos.Add(detalle);
        await controlador.ActivarAsync();

        // Act
        hid.Presente = false;
        controlador.ComprobarPresencia();
        controlador.ComprobarPresencia();

        // Assert
        avisos.Should().ContainSingle();
        controlador.EstaActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Cm108_SinTransmitir_NoAvisaDeDesconexion()
    {
        // Arrange
        (ControladorPttCm108 controlador, _, HidFalso hid) = CrearCm108();
        List<string> avisos = new();
        controlador.DispositivoDesconectado += (_, detalle) => avisos.Add(detalle);
        await controlador.PonerEnReposoAsync();

        // Act
        hid.Presente = false;
        controlador.ComprobarPresencia();

        // Assert
        avisos.Should().BeEmpty();
    }

    [Fact]
    public async Task Cm108_AlCerrar_DejaLaSalidaEnReposoYCierraElDispositivo()
    {
        // Arrange
        (ControladorPttCm108 controlador, _, HidFalso hid) = CrearCm108();
        await controlador.ActivarAsync();

        // Act
        await controlador.DisposeAsync();

        // Assert
        hid.Informes.Last().Should().Equal(0x00, 0x00, 0x00, 0x04, 0x00);
        hid.Cerrado.Should().BeTrue();
    }

    [Fact]
    public async Task Cm108_UnInformeMasLargoQueElMinimo_SeRellenaConCeros()
    {
        // Arrange
        (ControladorPttCm108 controlador, _, HidFalso hid) = CrearCm108();
        hid.Longitud = 9;

        // Act
        await controlador.ActivarAsync();

        // Assert
        hid.Informes.Single().Should().HaveCount(9);
        hid.Informes.Single().Take(5).Should().Equal(0x00, 0x00, 0x04, 0x04, 0x00);
    }

    [Fact]
    public async Task Cm108_LaEscrituraQueSeCuelga_SeCortaA1sYFalla()
    {
        // Arrange
        (ControladorPttCm108 controlador, _, HidFalso hid) = CrearCm108();
        hid.RetardoEscrituraMs = 3000;
        Stopwatch reloj = Stopwatch.StartNew();

        // Act
        Func<Task> accion = () => controlador.ActivarAsync();

        // Assert
        await accion.Should().ThrowAsync<IOException>();
        reloj.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2.5));
    }

    [Fact]
    public async Task Cm108_PinFueraDeRangoEnLaConfiguracion_LoRechazaElConstructor()
    {
        // Act
        Action accion = () => _ = new ControladorPttCm108(new ProveedorHidFalso(), new ConfiguracionPtt { PinTarjeta = 9 }, new RelojInertePtt());

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Cm108_LiberarCincuentaVeces_ElPercentil95EstaPorDebajoDe100ms()
    {
        // Arrange: criterio de exito del PRP (latencia de liberacion local) medido con dispositivo simulado.
        (ControladorPttCm108 controlador, _, _) = CrearCm108();
        List<double> muestras = new();

        // Act
        for (int i = 0; i < 50; i++)
        {
            await controlador.ActivarAsync();
            long inicio = Stopwatch.GetTimestamp();
            await controlador.LiberarAsync();
            muestras.Add(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
        }

        // Assert
        muestras.Sort();
        muestras[(int)Math.Ceiling(muestras.Count * 0.95) - 1].Should().BeLessThan(100);
    }

    // ---------------------------------------------------------------- controlador de pin

    [Fact]
    public async Task Gpio_AbreLaLineaYaEnReposo_PorqueAbrirNuncaDebeDispararElPtt()
    {
        // Arrange
        ProveedorGpioFalso proveedor = new();
        ControladorPttGpio controlador = new(proveedor, new ConfiguracionPtt { ChipGpio = "gpiochip0", LineaGpio = 17 });

        // Act
        await controlador.PonerEnReposoAsync();

        // Assert
        proveedor.Abiertas.Should().ContainSingle();
        proveedor.Abiertas[0].Linea.Should().Be(17);
        proveedor.Abiertas[0].NivelInicial.Should().BeFalse();
    }

    [Fact]
    public async Task Gpio_PolaridadInvertida_AbreEnAltoYElPttActivoEsBajo()
    {
        // Arrange
        ProveedorGpioFalso proveedor = new();
        ControladorPttGpio controlador = new(proveedor, new ConfiguracionPtt { ChipGpio = "gpiochip0", LineaGpio = 4, PolaridadInvertida = true });

        // Act
        await controlador.PonerEnReposoAsync();
        await controlador.ActivarAsync();
        await controlador.LiberarAsync();

        // Assert
        proveedor.Abiertas[0].NivelInicial.Should().BeTrue();
        proveedor.Abiertas[0].Puerto.Niveles.Should().Equal(true, true, false, true);
    }

    [Fact]
    public async Task Gpio_ActivarYLiberar_CambianElNivelYSeLeeElEstadoReal()
    {
        // Arrange
        ProveedorGpioFalso proveedor = new();
        ControladorPttGpio controlador = new(proveedor, new ConfiguracionPtt { ChipGpio = "gpiochip0", LineaGpio = 17 });

        // Act
        await controlador.ActivarAsync();
        bool? activo = await controlador.LeerActivoAsync();
        await controlador.LiberarAsync();
        bool? liberado = await controlador.LeerActivoAsync();

        // Assert
        activo.Should().BeTrue();
        liberado.Should().BeFalse();
        controlador.EstaActivo.Should().BeFalse();
    }

    [Fact]
    public async Task Gpio_ChipSinIndicar_UsaGpiochip0()
    {
        // Arrange
        ProveedorGpioFalso proveedor = new();
        ControladorPttGpio controlador = new(proveedor, new ConfiguracionPtt { LineaGpio = 5 });

        // Act
        await controlador.ActivarAsync();

        // Assert
        proveedor.Abiertas.Single().Chip.Should().Be("gpiochip0");
    }

    [Fact]
    public async Task Gpio_FueraDeLinux_ActivarLanzaPlatformNotSupported_ConElMotivo()
    {
        // Arrange
        ProveedorGpioFalso proveedor = new() { Motivo = "solo_linux" };
        ControladorPttGpio controlador = new(proveedor, new ConfiguracionPtt { LineaGpio = 5 });

        // Act
        Func<Task> accion = () => controlador.ActivarAsync();

        // Assert
        (await accion.Should().ThrowAsync<PlatformNotSupportedException>()).WithMessage("*solo_linux*");
    }

    [Fact]
    public async Task Gpio_FaltanPermisos_ActivarLanzaUnauthorizedAccess()
    {
        // Arrange
        ProveedorGpioFalso proveedor = new() { FalloApertura = new UnauthorizedAccessException() };
        ControladorPttGpio controlador = new(proveedor, new ConfiguracionPtt { LineaGpio = 5 });

        // Act
        Func<Task> accion = () => controlador.ActivarAsync();

        // Assert
        await accion.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Gpio_AlCerrar_DejaLaLineaEnReposoAntesDeSoltarla()
    {
        // Arrange
        ProveedorGpioFalso proveedor = new();
        ControladorPttGpio controlador = new(proveedor, new ConfiguracionPtt { LineaGpio = 5 });
        await controlador.ActivarAsync();

        // Act
        await controlador.DisposeAsync();

        // Assert
        PuertoGpioFalso puerto = proveedor.Abiertas.Single().Puerto;
        puerto.Niveles.Last().Should().BeFalse();
        puerto.Cerrado.Should().BeTrue();
    }

    [Fact]
    public async Task Gpio_LiberarCincuentaVeces_ElPercentil95EstaPorDebajoDe100ms()
    {
        // Arrange
        ProveedorGpioFalso proveedor = new();
        ControladorPttGpio controlador = new(proveedor, new ConfiguracionPtt { LineaGpio = 5 });
        List<double> muestras = new();

        // Act
        for (int i = 0; i < 50; i++)
        {
            await controlador.ActivarAsync();
            long inicio = Stopwatch.GetTimestamp();
            await controlador.LiberarAsync();
            muestras.Add(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
        }

        // Assert
        muestras.Sort();
        muestras[(int)Math.Ceiling(muestras.Count * 0.95) - 1].Should().BeLessThan(100);
    }
}
