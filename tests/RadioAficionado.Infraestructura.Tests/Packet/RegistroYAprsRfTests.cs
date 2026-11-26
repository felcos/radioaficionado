using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Infraestructura.Aprs;
using RadioAficionado.Infraestructura.Packet;

namespace RadioAficionado.Infraestructura.Tests.Packet;

/// <summary>Registro rotativo de tramas, bandeja de mensajes, APRS por radio y caracterizacion del APRS-IS que ya existia.</summary>
public sealed class RegistroYAprsRfTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-pkt-" + Guid.NewGuid().ToString("N"));

    public RegistroYAprsRfTests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, true);
        }
    }

    private static RegistroTrama Trama(string texto, SentidoTrama sentido = SentidoTrama.Recibida, string? detalle = null)
    {
        return new RegistroTrama(new DateTime(2026, 11, 25, 10, 20, 30, DateTimeKind.Utc), sentido, texto, detalle, 20);
    }

    // ---------------------------------------------------------------- registro rotativo

    [Fact]
    public void Registrar_EscribeUnaLineaPorTramaYConservaLaMemoriaReciente()
    {
        // Arrange
        GrabadorTramas grabador = new(_carpeta, () => new ConfiguracionRegistroTramas());

        // Act
        grabador.Registrar(Trama("EA4ABC>APRS:>uno"));
        grabador.Registrar(Trama("EA4ABC>APRS:>dos", SentidoTrama.Transmitida, "Baliza: baliza periodica"));

        // Assert
        string[] lineas = File.ReadAllLines(grabador.RutaActiva);
        lineas.Should().HaveCount(2);
        lineas[0].Should().Be("2026-11-25T10:20:30.0000000Z RX EA4ABC>APRS:>uno");
        lineas[1].Should().Be("2026-11-25T10:20:30.0000000Z TX EA4ABC>APRS:>dos | Baliza: baliza periodica");
        grabador.Recientes(10).Select(r => r.Texto).Should().Equal("EA4ABC>APRS:>dos", "EA4ABC>APRS:>uno");
    }

    [Fact]
    public void Registrar_ConElRegistroDeshabilitado_SoloGuardaEnMemoria()
    {
        // Arrange
        GrabadorTramas grabador = new(_carpeta, () => new ConfiguracionRegistroTramas { Habilitado = false });

        // Act
        grabador.Registrar(Trama("EA4ABC>APRS:>uno"));

        // Assert
        File.Exists(grabador.RutaActiva).Should().BeFalse();
        grabador.Recientes(5).Should().HaveCount(1);
    }

    [Fact]
    public void Registrar_ConSaltosDeLineaEnLaTrama_NoRompeElFormatoDeUnaLineaPorTrama()
    {
        // Arrange
        GrabadorTramas grabador = new(_carpeta, () => new ConfiguracionRegistroTramas());

        // Act
        grabador.Registrar(Trama("EA4ABC>APRS:>uno\r\nFALSA LINEA"));

        // Assert
        File.ReadAllLines(grabador.RutaActiva).Should().HaveCount(1);
    }

    [Fact]
    public void Registrar_AlSuperarElTamanoMaximo_RotaYConservaSoloElNumeroDeFicherosElegido()
    {
        // Arrange
        ConfiguracionRegistroTramas config = new() { TamanoMaximoMb = 1, Ficheros = 3 };
        GrabadorTramas grabador = new(_carpeta, () => config);
        byte[] relleno = new byte[1024 * 1024 + 10];

        // Act
        for (int vuelta = 1; vuelta <= 4; vuelta++)
        {
            File.WriteAllBytes(grabador.RutaActiva, relleno);
            grabador.Registrar(Trama("EA4ABC>APRS:>vuelta" + vuelta));
        }

        // Assert
        IReadOnlyList<string> ficheros = grabador.Ficheros();
        ficheros.Should().HaveCount(3);
        File.ReadAllText(ficheros[0]).Should().Contain("vuelta4");
        Directory.GetFiles(_carpeta, "tramas*.log").Should().HaveCount(3);
    }

    [Fact]
    public void Registrar_AvisaALosSuscriptoresDelMonitor()
    {
        // Arrange
        GrabadorTramas grabador = new(_carpeta, () => new ConfiguracionRegistroTramas());
        List<RegistroTrama> vistas = new();
        grabador.Registrada += vistas.Add;

        // Act
        grabador.Registrar(Trama("EA4ABC>APRS:>uno"));

        // Assert
        vistas.Should().ContainSingle();
    }

    [Fact]
    public void Formatear_YElReproductor_UsanElMismoFormato()
    {
        // Arrange
        string linea = GrabadorTramas.Formatear(Trama("EA4ABC-9>APRS,WIDE1-1*:!4025.00N/00341.00W>x"));

        // Act
        Aplicacion.Packet.CapturaTramas captura = Aplicacion.Packet.ReproductorTramas.Cargar(new[] { linea });

        // Assert
        captura.Lineas.Should().ContainSingle().Which.Texto.Should().Be("EA4ABC-9>APRS,WIDE1-1*:!4025.00N/00341.00W>x");
    }

    // ---------------------------------------------------------------- bandeja de mensajes

    [Fact]
    public void AlmacenMensajes_GuardaYCargaConEscrituraAtomica()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "mensajes-aprs.json");
        AlmacenMensajesAprsJson almacen = new(ruta);
        ContenidoMensajesAprs contenido = new() { UltimoNumero = 7 };
        contenido.Salientes.Add(new MensajeAprsSaliente { Numero = "7", Destinatario = "EA4XYZ-7", Texto = "Hola", Estado = EstadoMensajeAprs.Confirmado });

        // Act
        almacen.Guardar(contenido);
        ContenidoMensajesAprs leido = almacen.Cargar();

        // Assert
        File.Exists(ruta + ".tmp").Should().BeFalse();
        leido.UltimoNumero.Should().Be(7);
        leido.Salientes.Should().ContainSingle().Which.Estado.Should().Be(EstadoMensajeAprs.Confirmado);
    }

    [Fact]
    public void AlmacenMensajes_ConElFicheroDanado_ConservaUnaCopiaYEmpiezaVacio()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "mensajes-aprs.json");
        File.WriteAllText(ruta, "{ esto no es json");
        AlmacenMensajesAprsJson almacen = new(ruta);

        // Act
        ContenidoMensajesAprs leido = almacen.Cargar();

        // Assert
        leido.Salientes.Should().BeEmpty();
        Directory.GetFiles(_carpeta, "mensajes-aprs.json.danado-*").Should().HaveCount(1);
    }

    // ---------------------------------------------------------------- APRS por radio

    private static (ClienteAprsRf Cliente, Mock<IEnlaceTnc> Enlace, Mock<IEmisorAprs> Emisor) CrearRf()
    {
        Mock<IEnlaceTnc> enlace = new();
        Mock<IEmisorAprs> emisor = new();
        emisor.Setup(e => e.EnviarAsync(It.IsAny<string>(), It.IsAny<OrigenTransmision>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<IReservaTransmision?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoTransmision(true, MotivoDenegacionTransmision.Ninguno));
        return (new ClienteAprsRf(enlace.Object, emisor.Object), enlace, emisor);
    }

    [Fact]
    public void ClienteAprsRf_ConUnaTramaDeRadio_EntregaUnPaqueteMarcadoComoRadioConLaVariante()
    {
        // Arrange
        (ClienteAprsRf cliente, Mock<IEnlaceTnc> enlace, _) = CrearRf();
        List<PaqueteAprs> paquetes = new();
        cliente.PaqueteRecibido += paquetes.Add;
        byte[] trama = ConversorAx25.Codificar(ConversorAx25.DeTexto("EA4ABC-9>APRS,WIDE1-1*:!4025.00N/00341.00W>Prueba")!);

        // Act
        enlace.Raise(e => e.TramaRecibida += null, trama);

        // Assert
        PaqueteAprs paquete = paquetes.Should().ContainSingle().Subject;
        paquete.Fuente.Should().Be(FuentePaquete.Radio);
        paquete.Origen.Valor.Should().Be("EA4ABC");
        paquete.Ssid.Should().Be(9);
        paquete.Ruta.Should().Equal("WIDE1-1*");
    }

    [Fact]
    public void ClienteAprsRf_ConUnOrigenQueNoEsNombreValidoDeAprs_LoDescartaYLoCuenta()
    {
        // Arrange
        (ClienteAprsRf cliente, Mock<IEnlaceTnc> enlace, _) = CrearRf();
        List<PaqueteAprs> paquetes = new();
        List<TramaRadioOida> oidas = new();
        cliente.PaqueteRecibido += paquetes.Add;
        cliente.TramaOida += oidas.Add;
        byte[] trama = ConversorAx25.Codificar(ConversorAx25.DeTexto("QQQ>APRS:>hola")!);

        // Act
        enlace.Raise(e => e.TramaRecibida += null, trama);

        // Assert
        paquetes.Should().BeEmpty();
        oidas.Should().ContainSingle().Which.Paquete.Should().BeNull();
        cliente.DescartadasOrigenInvalido.Should().Be(1);
    }

    [Fact]
    public void ClienteAprsRf_ConUnaTramaTruncada_NoEntregaNada()
    {
        // Arrange
        (ClienteAprsRf cliente, Mock<IEnlaceTnc> enlace, _) = CrearRf();
        int llamadas = 0;
        cliente.TramaOida += _ => llamadas++;

        // Act
        enlace.Raise(e => e.TramaRecibida += null, new byte[] { 1, 2, 3 });

        // Assert
        llamadas.Should().Be(0);
    }

    [Fact]
    public async Task ClienteAprsRf_AlEnviarUnMensaje_LoHaceSiemprePorElEmisorControlado()
    {
        // Arrange
        (ClienteAprsRf cliente, _, Mock<IEmisorAprs> emisor) = CrearRf();

        // Act
        await cliente.EnviarMensajeAsync(new Indicativo("EA4XYZ"), "Hola");

        // Assert
        emisor.Verify(e => e.EnviarAsync(":EA4XYZ   :Hola", OrigenTransmision.Mensaje, It.IsAny<string>(), null, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ClienteAprsRf_ConLaTransmisionDenegada_LanzaConElMotivo()
    {
        // Arrange
        (ClienteAprsRf cliente, _, Mock<IEmisorAprs> emisor) = CrearRf();
        emisor.Setup(e => e.EnviarAsync(It.IsAny<string>(), It.IsAny<OrigenTransmision>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<IReservaTransmision?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResultadoTransmision(false, MotivoDenegacionTransmision.Desactivada, "La transmision esta desactivada."));

        // Act
        Func<Task> accion = () => cliente.EnviarPosicionAsync(new Coordenadas(40, -3), "x");

        // Assert
        (await accion.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*desactivada*");
    }

    [Fact]
    public async Task ClienteAprsRf_ConectarSinConfiguracionDelTnc_ExplicaQueHayQueConfigurarlo()
    {
        // Arrange
        (ClienteAprsRf cliente, _, _) = CrearRf();

        // Act
        Func<Task> accion = () => cliente.ConectarAsync(new ConfiguracionAprs("x", 1, "EA4ABC", 1, null));

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    // ---------------------------------------------------------------- caracterizacion de APRS-IS (comportamiento que ya existia)

    private sealed class ServidorAprsIsFalso : IAsyncDisposable
    {
        private readonly TcpListener _escucha = new(IPAddress.Loopback, 0);
        private readonly TaskCompletionSource<string> _login = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<string> _recibidas = new();
        private readonly string _respuestaLogin;
        private readonly string[] _lineasAEnviar;
        private TcpClient? _cliente;

        public ServidorAprsIsFalso(string respuestaLogin, params string[] lineasAEnviar)
        {
            _respuestaLogin = respuestaLogin;
            _lineasAEnviar = lineasAEnviar;
            _escucha.Start();
            Puerto = ((IPEndPoint)_escucha.LocalEndpoint).Port;
            _ = AtenderAsync();
        }

        public int Puerto { get; }

        public Task<string> Login => _login.Task;

        public IReadOnlyList<string> Recibidas
        {
            get
            {
                lock (_recibidas)
                {
                    return _recibidas.ToList();
                }
            }
        }

        private async Task AtenderAsync()
        {
            try
            {
                _cliente = await _escucha.AcceptTcpClientAsync().ConfigureAwait(false);
                StreamReader lector = new(_cliente.GetStream(), Encoding.ASCII);
                StreamWriter escritor = new(_cliente.GetStream(), Encoding.ASCII) { AutoFlush = true, NewLine = "\r\n" };
                await escritor.WriteLineAsync("# aprsc 2.1.15 test").ConfigureAwait(false);
                string? login = await lector.ReadLineAsync().ConfigureAwait(false);
                _login.TrySetResult(login ?? string.Empty);
                await escritor.WriteLineAsync(_respuestaLogin).ConfigureAwait(false);
                foreach (string linea in _lineasAEnviar)
                {
                    await escritor.WriteLineAsync(linea).ConfigureAwait(false);
                }

                while (await lector.ReadLineAsync().ConfigureAwait(false) is { } entrada)
                {
                    lock (_recibidas)
                    {
                        _recibidas.Add(entrada);
                    }
                }
            }
            catch (Exception excepcion) when (excepcion is IOException or ObjectDisposedException or SocketException)
            {
                // Cierre normal de la prueba.
            }
        }

        public async ValueTask DisposeAsync()
        {
            _cliente?.Dispose();
            _escucha.Stop();
            await Task.CompletedTask;
        }
    }

    [Fact]
    public async Task ClienteAprsIs_AlConectar_HaceElLoginYLeeLosPaquetesIncluidosLosDeEstacionesConVariante()
    {
        // Arrange
        await using ServidorAprsIsFalso servidor = new("# logresp EA4ABC verified, server TEST", "EA4XYZ-7>APRS,TCPIP*,qAC,T2TEST:!4025.00N/00341.00W>Hola", "# comentario del servidor");
        using ClienteAprsIs cliente = new(NullLogger<ClienteAprsIs>.Instance);
        List<PaqueteAprs> paquetes = new();
        cliente.PaqueteRecibido += paquetes.Add;

        // Act
        await cliente.ConectarAsync(new ConfiguracionAprs("127.0.0.1", servidor.Puerto, "EA4ABC", 12345, "r/40/-3/100"));
        string login = await servidor.Login.WaitAsync(TimeSpan.FromSeconds(5));
        DateTime limite = DateTime.UtcNow.AddSeconds(5);
        while (paquetes.Count < 1 && DateTime.UtcNow < limite)
        {
            await Task.Delay(10);
        }

        // Assert
        login.Should().Be("user EA4ABC pass 12345 vers RadioAficionado 1.0 filter r/40/-3/100");
        cliente.LoginVerificado.Should().BeTrue();
        paquetes.Should().ContainSingle();
        paquetes[0].Fuente.Should().Be(FuentePaquete.Internet);
        paquetes[0].Ssid.Should().Be(7);
    }

    [Fact]
    public async Task ClienteAprsIs_AlEnviarPosicionYMensaje_UsaLaRutaDeInternetYNumeraLosMensajes()
    {
        // Arrange
        await using ServidorAprsIsFalso servidor = new("# logresp EA4ABC verified, server TEST");
        using ClienteAprsIs cliente = new(NullLogger<ClienteAprsIs>.Instance);
        await cliente.ConectarAsync(new ConfiguracionAprs("127.0.0.1", servidor.Puerto, "EA4ABC", 12345, null));

        // Act
        await cliente.EnviarPosicionAsync(new Coordenadas(40.4168, -3.7038), "Prueba");
        await cliente.EnviarMensajeAsync(new Indicativo("EA4XYZ"), "Uno");
        await cliente.EnviarMensajeAsync(new Indicativo("EA4XYZ"), "Dos");
        DateTime limite = DateTime.UtcNow.AddSeconds(5);
        while (servidor.Recibidas.Count < 3 && DateTime.UtcNow < limite)
        {
            await Task.Delay(10);
        }

        // Assert
        servidor.Recibidas[0].Should().Be("EA4ABC>APRS,TCPIP*:=4025.01N/00342.23W-Prueba");
        servidor.Recibidas[1].Should().Be("EA4ABC>APRS,TCPIP*::EA4XYZ   :Uno{001");
        servidor.Recibidas[2].Should().Be("EA4ABC>APRS,TCPIP*::EA4XYZ   :Dos{002");
    }

    [Fact]
    public async Task ClienteAprsIs_ConUnLoginNoVerificado_LoMarca()
    {
        // Arrange
        await using ServidorAprsIsFalso servidor = new("# logresp EA4ABC unverified, server TEST");
        using ClienteAprsIs cliente = new(NullLogger<ClienteAprsIs>.Instance);

        // Act
        await cliente.ConectarAsync(new ConfiguracionAprs("127.0.0.1", servidor.Puerto, "EA4ABC", 1, null));

        // Assert
        cliente.LoginVerificado.Should().BeFalse();
    }

    [Fact]
    public async Task ClienteAprsIs_ElCodigoDeAccesoNuncaApareceEnLosRegistros()
    {
        // Arrange
        await using ServidorAprsIsFalso servidor = new("# logresp EA4ABC verified, server TEST", "EA4XYZ-7>APRS:>Hola");
        RegistroCapturador<ClienteAprsIs> registro = new();
        using ClienteAprsIs cliente = new(registro);

        // Act
        await cliente.ConectarAsync(new ConfiguracionAprs("127.0.0.1", servidor.Puerto, "EA4ABC", 31337, null));
        await servidor.Login.WaitAsync(TimeSpan.FromSeconds(5));
        await cliente.EnviarPosicionAsync(new Coordenadas(40, -3), "x");
        await cliente.DesconectarAsync();

        // Assert
        registro.Mensajes.Should().NotBeEmpty();
        registro.Mensajes.Should().OnlyContain(m => !m.Contains("31337") && !m.Contains("pass "));
    }

    [Theory]
    [InlineData("EA4ABC>APRS:>x")]
    [InlineData("sin dos puntos")]
    [InlineData("EA4ABC>APRS\r\n:>x")]
    [InlineData("")]
    public async Task ClienteAprsIs_EnviarLineaCruda_RechazaLoQueNoTieneLaFormaDeUnPaquete(string linea)
    {
        // Arrange
        await using ServidorAprsIsFalso servidor = new("# logresp EA4ABC verified, server TEST");
        using ClienteAprsIs cliente = new(NullLogger<ClienteAprsIs>.Instance);
        await cliente.ConectarAsync(new ConfiguracionAprs("127.0.0.1", servidor.Puerto, "EA4ABC", 1, null));

        // Act
        bool enviada = await cliente.EnviarLineaCrudaAsync(linea);

        // Assert
        enviada.Should().Be(linea == "EA4ABC>APRS:>x");
    }

    [Fact]
    public async Task ClienteAprsIs_EnviarLineaCruda_SinConexion_DevuelveFalse()
    {
        // Arrange
        using ClienteAprsIs cliente = new(NullLogger<ClienteAprsIs>.Instance);

        // Act
        bool enviada = await cliente.EnviarLineaCrudaAsync("EA4ABC>APRS:>x");

        // Assert
        enviada.Should().BeFalse();
    }

    [Theory]
    [InlineData("# logresp EA4ABC verified, server T", true)]
    [InlineData("# logresp EA4ABC unverified, server T", false)]
    [InlineData("# otra cosa", null)]
    [InlineData("", null)]
    public void InterpretarRespuestaLogin_ReconoceVerifiedYUnverified(string respuesta, bool? esperado)
    {
        // Act / Assert
        ClienteAprsIs.InterpretarRespuestaLogin(respuesta).Should().Be(esperado);
    }
}
