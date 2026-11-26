using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Nativo.Rig.Ptt;

namespace RadioAficionado.Infraestructura.Tests.Rig.Ptt;

/// <summary>
/// Pruebas de la deteccion de dispositivos de PTT, de la fabrica de controladores y de los proveedores de pines (sysfs con carpeta temporal).
/// </summary>
public sealed class CatalogoYProveedoresPttTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-gpio-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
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

    // ---------------------------------------------------------------- catalogo de dispositivos

    [Fact]
    public void Detectar_ListaLasTarjetasCompatiblesConSuRutaYChip()
    {
        // Arrange
        ProveedorHidFalso hid = new();
        hid.AnadirCm108("ruta-1", "DMK URI");
        hid.Dispositivos.Add(new InformacionHid("teclado", 0x046D, 0xC31C, "Teclado", null));
        CatalogoDispositivosHid catalogo = new(hid, () => "windows");

        // Act
        ListaDispositivosPtt lista = catalogo.Detectar();

        // Assert
        lista.Dispositivos.Should().ContainSingle();
        DispositivoPtt tarjeta = lista.Dispositivos[0];
        tarjeta.Ruta.Should().Be("ruta-1");
        tarjeta.Nombre.Should().Be("DMK URI");
        tarjeta.Chip.Should().Be("CM108B");
        tarjeta.PinesDisponibles.Should().Be(4);
        tarjeta.Estado.Should().Be(EstadoDispositivoPtt.Compatible);
        lista.GuiaPermisos.Should().BeEmpty();
    }

    [Fact]
    public void Detectar_DosTarjetasIguales_SeDistinguenPorSuRuta()
    {
        // Arrange
        ProveedorHidFalso hid = new();
        hid.AnadirCm108("usb-1", "USB Audio Device");
        hid.AnadirCm108("usb-2", "USB Audio Device");

        // Act
        ListaDispositivosPtt lista = new CatalogoDispositivosHid(hid, () => "linux").Detectar();

        // Assert
        lista.Dispositivos.Select(d => d.Ruta).Should().BeEquivalentTo("usb-1", "usb-2");
        lista.Dispositivos.Select(d => d.Nombre).Distinct().Should().ContainSingle();
    }

    [Fact]
    public void Detectar_IncluyendoNoVerificados_MarcaLosDesconocidosComoNoVerificada()
    {
        // Arrange
        ProveedorHidFalso hid = new();
        hid.Dispositivos.Add(new InformacionHid("raro", 0x1234, 0x0001, "Tarjeta rara", null));

        // Act
        ListaDispositivosPtt solo = new CatalogoDispositivosHid(hid).Detectar();
        ListaDispositivosPtt todos = new CatalogoDispositivosHid(hid).Detectar(incluirNoVerificados: true);

        // Assert
        solo.Dispositivos.Should().BeEmpty();
        todos.Dispositivos.Should().ContainSingle().Which.Estado.Should().Be(EstadoDispositivoPtt.NoVerificado);
    }

    [Theory]
    [InlineData("linux", "linux_hid")]
    [InlineData("macos", "macos_hid")]
    [InlineData("windows", "windows_hid")]
    public void Detectar_SinPermisos_LoMarcaInaccesibleYDaLaGuiaDelSistema(string sistema, string guia)
    {
        // Arrange
        ProveedorHidFalso hid = new();
        hid.AnadirCm108("ruta-1");
        hid.FallosApertura["ruta-1"] = new UnauthorizedAccessException();

        // Act
        ListaDispositivosPtt lista = new CatalogoDispositivosHid(hid, () => sistema).Detectar();

        // Assert
        lista.Dispositivos.Should().ContainSingle();
        lista.Dispositivos[0].Estado.Should().Be(EstadoDispositivoPtt.Inaccesible);
        lista.Dispositivos[0].Motivo.Should().Be(CatalogoDispositivosHid.MotivoSinPermisos);
        lista.GuiaPermisos.Should().Be(guia);
    }

    [Fact]
    public void Detectar_DispositivoOcupadoPorOtraAplicacion_LoMarcaOcupadoSinGuiaDePermisos()
    {
        // Arrange
        ProveedorHidFalso hid = new();
        hid.AnadirCm108("ruta-1");
        hid.FallosApertura["ruta-1"] = new IOException("ocupado");

        // Act
        ListaDispositivosPtt lista = new CatalogoDispositivosHid(hid, () => "windows").Detectar();

        // Assert
        lista.Dispositivos.Single().Motivo.Should().Be(CatalogoDispositivosHid.MotivoOcupado);
        lista.GuiaPermisos.Should().BeEmpty();
    }

    [Fact]
    public void Detectar_ElSistemaNoPuedeEnumerarHid_DevuelveElMotivoYListaVacia()
    {
        // Arrange
        ProveedorHidFalso hid = new() { MotivoNoDisponible = "no_se_puede_enumerar" };

        // Act
        ListaDispositivosPtt lista = new CatalogoDispositivosHid(hid).Detectar();

        // Assert
        lista.Dispositivos.Should().BeEmpty();
        lista.MotivoNoDisponible.Should().Be("no_se_puede_enumerar");
    }

    [Fact]
    public void Detectar_AlActualizar_VeLasTarjetasNuevasSinReiniciar()
    {
        // Arrange
        ProveedorHidFalso hid = new();
        CatalogoDispositivosHid catalogo = new(hid);
        int antes = catalogo.Detectar().Dispositivos.Count;

        // Act
        hid.AnadirCm108("ruta-nueva");
        int despues = catalogo.Detectar().Dispositivos.Count;

        // Assert
        antes.Should().Be(0);
        despues.Should().Be(1);
    }

    [Fact]
    public void Buscar_DevuelveElDispositivoPorRuta_YNullSiNoExiste()
    {
        // Arrange
        ProveedorHidFalso hid = new();
        hid.AnadirCm108("ruta-1");
        CatalogoDispositivosHid catalogo = new(hid);

        // Act / Assert
        catalogo.Buscar("ruta-1").Should().NotBeNull();
        catalogo.Buscar("otra").Should().BeNull();
        catalogo.Buscar(" ").Should().BeNull();
    }

    // ---------------------------------------------------------------- fabrica de controladores

    [Fact]
    public async Task Fabrica_CreaElControladorSegunElMetodo_YNullParaLosDemas()
    {
        // Arrange
        FabricaControladoresPtt fabrica = new(new ProveedorHidFalso(), new ProveedorGpioFalso(), new RelojInertePtt());

        // Act
        IControladorPtt? tarjeta = fabrica.CrearHardwarePropio(new PerfilRadio { MetodoPtt = MetodoPttPerfil.TarjetaCm108 });
        IControladorPtt? pin = fabrica.CrearHardwarePropio(new PerfilRadio { MetodoPtt = MetodoPttPerfil.PinGpio });
        IControladorPtt? orden = fabrica.CrearHardwarePropio(new PerfilRadio { MetodoPtt = MetodoPttPerfil.Cat });
        IControladorPtt? dtr = fabrica.CrearHardwarePropio(new PerfilRadio { MetodoPtt = MetodoPttPerfil.Dtr });

        // Assert
        tarjeta.Should().BeOfType<ControladorPttCm108>();
        pin.Should().BeOfType<ControladorPttGpio>();
        orden.Should().BeNull();
        dtr.Should().BeNull();
        await tarjeta!.DisposeAsync();
        await pin!.DisposeAsync();
    }

    // ---------------------------------------------------------------- sysfs (carpeta temporal, sin hardware)

    private string PrepararSysfs(int baseChip = 512)
    {
        string chip = Path.Combine(_carpeta, "gpiochip0");
        Directory.CreateDirectory(chip);
        File.WriteAllText(Path.Combine(chip, "base"), baseChip.ToString() + "\n");
        File.WriteAllText(Path.Combine(_carpeta, "export"), string.Empty);
        return _carpeta;
    }

    [Fact]
    public void Sysfs_Abrir_ExportaLaLineaGlobalYLaDeclaraSalidaYaEnSuNivelDeReposo()
    {
        // Arrange
        string raiz = PrepararSysfs(512);
        Directory.CreateDirectory(Path.Combine(raiz, "gpio529"));
        File.WriteAllText(Path.Combine(raiz, "gpio529", "value"), "0");
        ProveedorGpioSysfs proveedor = new(raiz);

        // Act
        using IPuertoGpio puerto = proveedor.Abrir("gpiochip0", 17, nivelInicial: false);

        // Assert: 512 + 17 = 529; "low" declara la salida ya en bajo, sin pulso.
        File.ReadAllText(Path.Combine(raiz, "gpio529", "direction")).Should().Be("low");
    }

    [Fact]
    public void Sysfs_ConNivelInicialAlto_DeclaraLaSalidaEnHigh()
    {
        // Arrange
        string raiz = PrepararSysfs(0);
        Directory.CreateDirectory(Path.Combine(raiz, "gpio4"));
        File.WriteAllText(Path.Combine(raiz, "gpio4", "value"), "1");
        ProveedorGpioSysfs proveedor = new(raiz);

        // Act
        using IPuertoGpio puerto = proveedor.Abrir("gpiochip0", 4, nivelInicial: true);

        // Assert
        File.ReadAllText(Path.Combine(raiz, "gpio4", "direction")).Should().Be("high");
    }

    [Fact]
    public void Sysfs_EscribirElNivel_EscribeUnoOCeroEnValue_YLoLeeDeVuelta()
    {
        // Arrange
        string raiz = PrepararSysfs(0);
        Directory.CreateDirectory(Path.Combine(raiz, "gpio4"));
        File.WriteAllText(Path.Combine(raiz, "gpio4", "value"), "0");
        using IPuertoGpio puerto = new ProveedorGpioSysfs(raiz).Abrir("gpiochip0", 4, false);

        // Act
        puerto.Nivel = true;
        bool alto = puerto.Nivel;
        puerto.Nivel = false;

        // Assert
        alto.Should().BeTrue();
        File.ReadAllText(Path.Combine(raiz, "gpio4", "value")).Should().Be("0");
    }

    [Fact]
    public void Sysfs_AlCerrar_NoDesexportaLaLinea_ParaQueUnPinFlotanteNoActiveElPtt()
    {
        // Arrange
        string raiz = PrepararSysfs(0);
        Directory.CreateDirectory(Path.Combine(raiz, "gpio4"));
        File.WriteAllText(Path.Combine(raiz, "gpio4", "value"), "0");
        IPuertoGpio puerto = new ProveedorGpioSysfs(raiz).Abrir("gpiochip0", 4, false);

        // Act
        puerto.Dispose();

        // Assert
        File.ReadAllText(Path.Combine(raiz, "export")).Should().BeEmpty("solo se exporta al abrir una linea que no estaba exportada; nunca se desexporta");
        Directory.Exists(Path.Combine(raiz, "gpio4")).Should().BeTrue();
    }

    [Fact]
    public void Sysfs_ListaLosChipsPresentes()
    {
        // Arrange
        PrepararSysfs();
        Directory.CreateDirectory(Path.Combine(_carpeta, "gpiochip504"));

        // Act
        IReadOnlyList<string> chips = new ProveedorGpioSysfs(_carpeta).ListarChips();

        // Assert
        chips.Should().Equal("gpiochip0", "gpiochip504");
    }

    [Theory]
    [InlineData("gpiochip0", true, 0)]
    [InlineData("gpiochip12", true, 12)]
    [InlineData("gpiochip", false, -1)]
    [InlineData("../etc", false, -1)]
    [InlineData("gpiochip1;rm", false, -1)]
    [InlineData("gpiochip99999999", false, -1)]
    [InlineData(null, false, -1)]
    public void Sysfs_NombreChipValido_SoloAceptaGpiochipN(string? nombre, bool esperado, int numero)
    {
        // Act
        bool valido = ProveedorGpioSysfs.NombreChipValido(nombre, out int n);

        // Assert
        valido.Should().Be(esperado);
        if (esperado)
        {
            n.Should().Be(numero);
        }
    }

    [Fact]
    public void Sysfs_ChipConNombreMalicioso_SeRechazaAntesDeTocarElSistemaDeArchivos()
    {
        // Arrange
        string raiz = PrepararSysfs();
        ProveedorGpioSysfs proveedor = new(raiz);

        // Act
        Action accion = () => proveedor.Abrir("../../etc", 1, false);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Sysfs_LineaFueraDeRango_Lanza()
    {
        // Arrange
        string raiz = PrepararSysfs();
        ProveedorGpioSysfs proveedor = new(raiz);

        // Act
        Action accion = () => proveedor.Abrir("gpiochip0", 600, false);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Sysfs_SinChips_NoEstaDisponible()
    {
        // Act
        ProveedorGpioSysfs proveedor = new(Path.Combine(_carpeta, "no-existe"));

        // Assert
        proveedor.MotivoNoDisponible.Should().Be("sin_chips_gpio");
    }

    [Fact]
    public void ProveedorGpioSistema_FueraDeLinux_InformaSoloLinuxYNoAbreNada()
    {
        // Arrange
        if (OperatingSystem.IsLinux())
        {
            return; // En Linux depende del equipo; el resto de caminos se prueba con sysfs y dobles.
        }

        ProveedorGpioSistema proveedor = new();

        // Act
        Action accion = () => proveedor.Abrir("gpiochip0", 1, false);

        // Assert
        proveedor.MotivoNoDisponible.Should().Be("solo_linux");
        proveedor.ListarChips().Should().BeEmpty();
        accion.Should().Throw<PlatformNotSupportedException>();
    }
}
