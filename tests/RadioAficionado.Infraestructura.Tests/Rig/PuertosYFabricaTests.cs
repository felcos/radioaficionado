using System.IO.Ports;
using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Nativo.Rig.Conexion;
using RadioAficionado.Nativo.Rig.Puertos;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas de enumeracion de puertos con nombre de dispositivo, comprobacion de puerto libre, fabrica de clientes
/// y traduccion de perfil a configuracion.
/// </summary>
public sealed class PuertosYFabricaTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-puertos-" + Guid.NewGuid().ToString("N"));

    private sealed class FuenteFalsa : IFuenteInfoPuertos
    {
        private readonly IReadOnlyList<InfoPuertoCrudo> _datos;

        public FuenteFalsa(params InfoPuertoCrudo[] datos) => _datos = datos;

        public IReadOnlyList<InfoPuertoCrudo> Leer() => _datos;
    }

    private sealed class FuenteQueFalla : IFuenteInfoPuertos
    {
        public IReadOnlyList<InfoPuertoCrudo> Leer() => throw new UnauthorizedAccessException("sin permisos");
    }

    [Fact]
    public async Task Listar_PuertoConDispositivoConocido_MuestraSuNombre()
    {
        // Arrange
        EnumeradorPuertosSistema enumerador = new(
            new FuenteFalsa(new InfoPuertoCrudo("COM3", "Silicon Labs CP210x USB to UART Bridge", "Silicon Laboratories", "10C4:EA60")),
            () => new[] { "COM3" });

        // Act
        IReadOnlyList<PuertoDisponible> puertos = await enumerador.ListarAsync();

        // Assert
        puertos.Should().ContainSingle();
        puertos[0].Descripcion.Should().Be("Silicon Labs CP210x USB to UART Bridge");
        puertos[0].Fabricante.Should().Be("Silicon Laboratories");
        puertos[0].IdUsb.Should().Be("10C4:EA60");
        puertos[0].Etiqueta.Should().Be("COM3 - Silicon Labs CP210x USB to UART Bridge");
    }

    [Fact]
    public async Task Listar_PuertoSinInformacion_MuestraSoloElNombre()
    {
        // Arrange
        EnumeradorPuertosSistema enumerador = new(new FuenteFalsa(), () => new[] { "COM1" });

        // Act
        IReadOnlyList<PuertoDisponible> puertos = await enumerador.ListarAsync();

        // Assert
        puertos[0].Etiqueta.Should().Be("COM1");
    }

    [Fact]
    public async Task Listar_OrdenNatural_Com2AntesQueCom10()
    {
        // Arrange
        EnumeradorPuertosSistema enumerador = new(null, () => new[] { "COM10", "COM2", "COM1", "COM2" });

        // Act
        IReadOnlyList<PuertoDisponible> puertos = await enumerador.ListarAsync();

        // Assert
        puertos.Select(p => p.Nombre).Should().Equal("COM1", "COM2", "COM10");
    }

    [Fact]
    public async Task Listar_LaFuenteFalla_SigueDevolviendoLosNombres()
    {
        // Arrange
        EnumeradorPuertosSistema enumerador = new(new FuenteQueFalla(), () => new[] { "COM4" });

        // Act
        IReadOnlyList<PuertoDisponible> puertos = await enumerador.ListarAsync();

        // Assert
        puertos.Should().ContainSingle().Which.Nombre.Should().Be("COM4");
    }

    [Fact]
    public async Task Listar_SinPuertos_DevuelveListaVacia()
    {
        // Arrange
        EnumeradorPuertosSistema enumerador = new(new FuenteFalsa(), () => Array.Empty<string>());

        // Act & Assert
        (await enumerador.ListarAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Listar_SistemaReal_NoLanza()
    {
        // Arrange
        EnumeradorPuertosSistema enumerador = new();

        // Act
        Func<Task> accion = async () => await enumerador.ListarAsync();

        // Assert
        await accion.Should().NotThrowAsync();
    }

    [Theory]
    [InlineData("USB Serial Port (COM3)", "COM3", "USB Serial Port")]
    [InlineData("@oem12.inf,%cp210x%;Silicon Labs CP210x (COM5)", "COM5", "Silicon Labs CP210x")]
    public void Windows_LimpiarDescripcion_QuitaElSufijoDelPuertoYElPrefijoDeRecurso(string texto, string puerto, string esperado)
    {
        // Act & Assert
        FuenteInfoPuertosWindows.LimpiarDescripcion(texto, puerto).Should().Be(esperado);
    }

    [Fact]
    public void Windows_LimpiarDescripcion_Vacia_DevuelveNull()
    {
        // Act & Assert
        FuenteInfoPuertosWindows.LimpiarDescripcion("  ", "COM1").Should().BeNull();
        FuenteInfoPuertosWindows.LimpiarDescripcion("(COM1)", "COM1").Should().BeNull();
    }

    [Theory]
    [InlineData("@oem12.inf,%mfg%;Silicon Laboratories", "Silicon Laboratories")]
    [InlineData("FTDI", "FTDI")]
    [InlineData(null, "")]
    public void Windows_LimpiarFabricante_ExtraeElNombre(string? texto, string esperado)
    {
        // Act & Assert
        FuenteInfoPuertosWindows.LimpiarFabricante(texto).Should().Be(esperado);
    }

    [Fact]
    public void Linux_Sysfs_LeeFabricanteProductoYVidPid()
    {
        // Arrange: /sys/class/tty/ttyUSB0/device con los datos del dispositivo USB.
        string tty = Path.Combine(_carpeta, "class", "tty", "ttyUSB0");
        Directory.CreateDirectory(Path.Combine(tty, "device"));

        // El enlace simbolico no siempre se puede crear sin privilegios (y en Windows no hay sysfs): se usa una carpeta real que contiene idVendor.
        File.WriteAllText(Path.Combine(tty, "device", "idVendor"), "0403\n");
        File.WriteAllText(Path.Combine(tty, "device", "idProduct"), "6001\n");
        File.WriteAllText(Path.Combine(tty, "device", "manufacturer"), "FTDI\n");
        File.WriteAllText(Path.Combine(tty, "device", "product"), "FT232R USB UART\n");

        FuenteInfoPuertosLinux fuente = new(_carpeta);

        // Act
        IReadOnlyList<InfoPuertoCrudo> info = fuente.Leer();

        // Assert
        info.Should().ContainSingle();
        info[0].Nombre.Should().Be("/dev/ttyUSB0");
        info[0].Fabricante.Should().Be("FTDI");
        info[0].Descripcion.Should().Be("FT232R USB UART");
        info[0].IdUsb.Should().Be("0403:6001");
    }

    [Fact]
    public void Linux_SinSysfs_DevuelveListaVacia()
    {
        // Act & Assert
        new FuenteInfoPuertosLinux(Path.Combine(_carpeta, "no-existe")).Leer().Should().BeEmpty();
    }

    [Fact]
    public void ComprobadorPuerto_PuertoInexistente_DaUnMotivo()
    {
        // Arrange
        ComprobadorPuertoSerie comprobador = new();

        // Act
        string? motivo = comprobador.ComprobarLibre("COM997");

        // Assert
        motivo.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void ComprobadorPuerto_PuertoVacio_DaUnMotivo()
    {
        // Act & Assert
        new ComprobadorPuertoSerie().ComprobarLibre("  ").Should().NotBeNullOrWhiteSpace();
    }

    // ---------------------------------------------------------------- fabrica y configuracion

    [Fact]
    public void ConfiguracionDesdePerfil_Rigctld_UsaPollingYPotencia()
    {
        // Arrange
        PerfilRadio perfil = new() { IntervaloPollingMs = 300, PotenciaMaximaVatios = 10 };

        // Act
        ConfiguracionRig config = ConfiguracionDesdePerfil.ParaRigctld(perfil);

        // Assert
        config.IntervaloPollingMs.Should().Be(300);
        config.PotenciaMaximaVatios.Should().Be(10);
    }

    [Fact]
    public void ConfiguracionDesdePerfil_CatNativo_TraduceElPuertoSerie()
    {
        // Arrange
        PerfilRadio perfil = new()
        {
            Puerto = "COM8",
            Baudios = 19200,
            BitsDeDatos = 7,
            BitsDeParada = 2,
            Paridad = ParidadSerie.Par,
            ControlFlujo = ControlFlujoSerie.Hardware,
            EstadoDtr = EstadoLineaSerie.Alta,
            EstadoRts = EstadoLineaSerie.Baja,
            ModeloNativo = "IcomIc7300",
            IntervaloPollingMs = 200
        };

        // Act
        ConfiguracionPuertoSerie config = ConfiguracionDesdePerfil.ParaCatNativo(perfil);

        // Assert
        config.PuertoSerie.Should().Be("COM8");
        config.VelocidadBaudios.Should().Be(19200);
        config.BitsDeDatos.Should().Be(7);
        config.BitsDeParada.Should().Be(StopBits.Two);
        config.Paridad.Should().Be(Parity.Even);
        config.ControlFlujo.Should().Be(Handshake.RequestToSend);
        config.DtrEnable.Should().BeTrue();
        config.RtsEnable.Should().BeFalse();
        config.Modelo.Should().Be(ModeloRadio.IcomIc7300);
    }

    [Theory]
    [InlineData(Handshake.None)]
    [InlineData(Handshake.RequestToSend)]
    [InlineData(Handshake.XOnXOff)]
    [InlineData(Handshake.RequestToSendXOnXOff)]
    public void CrearPuertoSerie_CualquierControlDeFlujo_NoLanzaYAplicaElFlujo(Handshake flujo)
    {
        // Arrange: con RTS/CTS .NET lanza InvalidOperationException si se fija RtsEnable ademas del handshake.
        ConfiguracionPuertoSerie config = new() { PuertoSerie = "COM3", ControlFlujo = flujo, RtsEnable = true, DtrEnable = true };

        // Act
        using SerialPort puerto = ClienteCatSerial.CrearPuertoSerie(config);

        // Assert
        puerto.Handshake.Should().Be(flujo);
        puerto.DtrEnable.Should().BeTrue();
    }

    [Fact]
    public void CrearPuertoSerie_SinFlujoPorRts_RespetaRtsEnable()
    {
        // Arrange
        ConfiguracionPuertoSerie config = new() { PuertoSerie = "COM3", ControlFlujo = Handshake.None, RtsEnable = false };

        // Act
        using SerialPort puerto = ClienteCatSerial.CrearPuertoSerie(config);

        // Assert
        puerto.RtsEnable.Should().BeFalse();
    }

    [Theory]
    [InlineData("YaesuFt891", true)]
    [InlineData("Automatico", true)]
    [InlineData("Flex6400", false)]
    [InlineData("ModeloQueNoExiste", false)]
    [InlineData(null, false)]
    public void PuedeUsarCatNativo_SegunElModeloNativo(string? modelo, bool esperado)
    {
        // Arrange
        FabricaClientesRig fabrica = new();

        // Act & Assert
        fabrica.PuedeUsarCatNativo(new PerfilRadio { ModeloNativo = modelo }).Should().Be(esperado);
    }

    [Fact]
    public async Task Fabrica_CrearRigctld_DevuelveUnClienteRigctldSinConectar()
    {
        // Arrange
        FabricaClientesRig fabrica = new();

        // Act
        await using IControlRig cliente = fabrica.CrearRigctld(new PerfilRadio());

        // Assert
        cliente.Should().BeOfType<ClienteRigctld>();
        cliente.EstaConectado.Should().BeFalse();
    }

    [Fact]
    public async Task ClienteRigctld_Diagnostico_PublicaOrdenesYRespuestas()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = new(new ConfiguracionRig { IntervaloPollingMs = 60_000 });
        List<IntercambioCat> intercambios = new();
        cliente.IntercambioRealizado += (_, i) => intercambios.Add(i);
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        await cliente.CambiarFrecuenciaAsync(RadioAficionado.Dominio.ObjetosDeValor.Frecuencia.DesdeHz(7_074_000));

        // Assert
        intercambios.Should().ContainSingle();
        intercambios[0].Orden.Should().Be("F 7074000");
        intercambios[0].Respuesta.Should().Be("RPRT 0");
        intercambios[0].Origen.Should().Be("rigctld");
        intercambios[0].EsError.Should().BeFalse();
    }

    [Fact]
    public async Task ClienteRigctld_Diagnostico_MarcaLosErrores()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        servidor.Respuestas["F 7074000"] = new[] { "RPRT -1" };
        await using ClienteRigctld cliente = new(new ConfiguracionRig { IntervaloPollingMs = 60_000 });
        List<IntercambioCat> intercambios = new();
        cliente.IntercambioRealizado += (_, i) => intercambios.Add(i);
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        Func<Task> accion = async () => await cliente.CambiarFrecuenciaAsync(RadioAficionado.Dominio.ObjetosDeValor.Frecuencia.DesdeHz(7_074_000));
        await accion.Should().ThrowAsync<InvalidOperationException>();

        // Assert
        intercambios.Single().EsError.Should().BeTrue();
    }

    [Fact]
    public async Task ClienteRigctld_Diagnostico_UnSuscriptorQueFallaNoRompeElControl()
    {
        // Arrange
        await using ServidorRigctldFalso servidor = new();
        await using ClienteRigctld cliente = new(new ConfiguracionRig { IntervaloPollingMs = 60_000 });
        cliente.IntercambioRealizado += (_, _) => throw new InvalidOperationException("suscriptor roto");
        await cliente.ConectarAsync("127.0.0.1", servidor.Puerto);

        // Act
        Func<Task> accion = async () => await cliente.CambiarFrecuenciaAsync(RadioAficionado.Dominio.ObjetosDeValor.Frecuencia.DesdeHz(7_074_000));

        // Assert
        await accion.Should().NotThrowAsync();
    }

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
            // Limpieza de temporales: no es critico.
        }
    }
}
