using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Pruebas del proxy local del protocolo rigctl (radio compartido): solo loopback, conjunto cerrado de ordenes y PTT por el arbitro.
/// </summary>
public sealed class ServidorProxyRigctlTests : IAsyncDisposable
{
    private readonly TiempoFalsoPtt _reloj = new();
    private readonly ControlRigFalso _radio = new() { Conectado = true };
    private readonly CoordinadorPtt _coordinador;
    private readonly RegistroAuditoriaRemota _auditoria = new();
    private readonly ServidorProxyRigctl _proxy;
    private string? _rutaAjustes;

    public ServidorProxyRigctlTests()
    {
        _coordinador = new CoordinadorPtt(_reloj);
        _coordinador.Vincular(_radio);
        _proxy = Crear(new AjustesProxyRigctl(false, 0, true));
    }

    private ServidorProxyRigctl Crear(AjustesProxyRigctl ajustes, string? rutaAjustes = null)
    {
        return new ServidorProxyRigctl(() => _radio, _coordinador, ajustes, rutaAjustes, _auditoria, null, _reloj);
    }

    public async ValueTask DisposeAsync()
    {
        await _proxy.DisposeAsync();
        _coordinador.Dispose();
        if (_rutaAjustes is not null && File.Exists(_rutaAjustes))
        {
            File.Delete(_rutaAjustes);
        }
    }

    // ---------------------------------------------------------------- opt-in de PTT (H4)

    [Fact]
    public async Task ProcesarLineaAsync_PttSinOptIn_SeRechazaYNoTransmite()
    {
        // Arrange
        _proxy.EstablecerPermitirPtt(false);

        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("T 1", "proxy:1");

        // Assert
        respuesta.Should().Be("RPRT -9\n");
        _radio.Llamadas.Should().NotContain("PTT 1");
    }

    [Fact]
    public async Task ProcesarLineaAsync_SoltarPttSinOptIn_SigueSiendoSeguro()
    {
        // Arrange
        _proxy.EstablecerPermitirPtt(false);

        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("T 0", "proxy:1");

        // Assert
        respuesta.Should().Be("RPRT 0\n");
    }

    [Fact]
    public void AjustesPorDefecto_NoPermitenPtt()
    {
        // Assert
        AjustesProxyRigctl.PorDefecto.PermitirPtt.Should().BeFalse();
    }

    [Fact]
    public async Task EstablecerPermitirPtt_SeGuardaYSeConservaAlCambiarElPuerto()
    {
        // Arrange
        _rutaAjustes = Path.Combine(Path.GetTempPath(), "ra-proxy-" + Guid.NewGuid().ToString("N") + ".json");
        await using ServidorProxyRigctl proxy = Crear(AjustesProxyRigctl.PorDefecto with { Puerto = 0 }, _rutaAjustes);

        // Act
        proxy.EstablecerPermitirPtt(true);
        await proxy.EstablecerAsync(false, 0);

        // Assert
        AjustesProxyRigctl.Leer(_rutaAjustes).PermitirPtt.Should().BeTrue();
    }

    // ---------------------------------------------------------------- ordenes permitidas

    [Fact]
    public async Task ProcesarLineaAsync_LeerFrecuenciaYModo_DevuelveLosValoresDelRadio()
    {
        // Act
        string? frecuencia = await _proxy.ProcesarLineaAsync("f", "proxy:1");
        string? frecuenciaLarga = await _proxy.ProcesarLineaAsync("\\get_freq", "proxy:1");
        string? modo = await _proxy.ProcesarLineaAsync("m", "proxy:1");

        // Assert
        frecuencia.Should().Be("14074000\n");
        frecuenciaLarga.Should().Be("14074000\n");
        modo.Should().StartWith("USB\n");
    }

    [Fact]
    public async Task ProcesarLineaAsync_FijarFrecuenciaYModo_LlegaAlRadio()
    {
        // Act
        string? frecuencia = await _proxy.ProcesarLineaAsync("F 7074000.000000", "proxy:1");
        string? modo = await _proxy.ProcesarLineaAsync("M LSB 2400", "proxy:1");

        // Assert
        frecuencia.Should().Be("RPRT 0\n");
        modo.Should().Be("RPRT 0\n");
        _radio.Llamadas.Should().Contain("FREQ 7074000");
        _radio.Llamadas.Should().Contain(l => l.StartsWith("MODO"));
    }

    [Theory]
    [InlineData("F")]
    [InlineData("F abc")]
    [InlineData("F -5")]
    [InlineData("F 99999999999999")]
    [InlineData("M")]
    [InlineData("M USB;rm")]
    [InlineData("T 2")]
    public async Task ProcesarLineaAsync_ArgumentosInvalidos_SeRechazaConErrorDeArgumento(string linea)
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync(linea, "proxy:1");

        // Assert
        respuesta.Should().Be("RPRT -1\n");
        _radio.Llamadas.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\\set_conf serial_speed=9600")]
    [InlineData("\\set_level RFPOWER 1.0")]
    [InlineData("L RFPOWER 1.0")]
    [InlineData("\\set_func VOX 1")]
    [InlineData("\\set_powerstat 0")]
    [InlineData("\\send_cmd FA;")]
    [InlineData("\\set_split_vfo 1 VFOB")]
    [InlineData("S 1 VFOB")]
    [InlineData("\\power_off")]
    [InlineData("\\reset 1")]
    public async Task ProcesarLineaAsync_OrdenesQueCambianLaConfiguracion_SeRechazan(string linea)
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync(linea, "proxy:1");

        // Assert
        respuesta.Should().Be("RPRT -9\n");
        _radio.Llamadas.Should().BeEmpty("la orden no llega al radio");
        _auditoria.Ultimas(1).Single().CodigoHttp.Should().Be(403);
    }

    [Fact]
    public async Task ProcesarLineaAsync_OrdenDesconocida_DevuelveNoImplementada()
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("\\inventada", "proxy:1");

        // Assert
        respuesta.Should().Be("RPRT -4\n");
    }

    [Fact]
    public async Task ProcesarLineaAsync_Salir_CierraLaConexion()
    {
        (await _proxy.ProcesarLineaAsync("q", "proxy:1")).Should().BeNull();
        (await _proxy.ProcesarLineaAsync("\\quit", "proxy:1")).Should().BeNull();
    }

    [Fact]
    public async Task ProcesarLineaAsync_SinRadio_DevuelveNoDisponible()
    {
        // Arrange
        _radio.Conectado = false;

        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("f", "proxy:1");

        // Assert
        respuesta.Should().Be("RPRT -11\n");
    }

    // ---------------------------------------------------------------- PTT por el arbitro y el limite de 180 s

    [Fact]
    public async Task ProcesarLineaAsync_PttDeUnaAplicacionLocal_PasaPorElCoordinador()
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("T 1", "proxy:1");

        // Assert
        respuesta.Should().Be("RPRT 0\n");
        _coordinador.Titular.Should().Be("proxy:1");
    }

    [Fact]
    public async Task ProcesarLineaAsync_PttConOtroClienteTransmitiendo_SeRechaza()
    {
        // Arrange
        await _coordinador.ActivarAsync("web:a", true);

        // Act
        string? pedir = await _proxy.ProcesarLineaAsync("T 1", "proxy:1");
        string? soltar = await _proxy.ProcesarLineaAsync("T 0", "proxy:1");

        // Assert
        pedir.Should().Be("RPRT -9\n");
        soltar.Should().Be("RPRT -9\n");
        _coordinador.Titular.Should().Be("web:a");
    }

    [Fact]
    public async Task ElProxy_NoPermiteSaltarseElLimiteDe180Segundos()
    {
        // Arrange
        await _proxy.ProcesarLineaAsync("T 1", "proxy:1");

        // Act: la aplicacion local "se olvida" de soltar el PTT.
        _reloj.Avanzar(TimeSpan.FromSeconds(181));
        bool liberado = await _coordinador.VigilarAsync();
        string? pregunta = await _proxy.ProcesarLineaAsync("t", "proxy:1");

        // Assert
        liberado.Should().BeTrue();
        _coordinador.Titular.Should().BeNull();
        _radio.Llamadas.Should().Contain("PTT 0");
        pregunta.Should().Be("0\n");
    }

    [Fact]
    public async Task ElProxy_VolverAPedirElPttNoAmpliaElLimite()
    {
        // Arrange
        await _proxy.ProcesarLineaAsync("T 1", "proxy:1");
        _reloj.Avanzar(TimeSpan.FromSeconds(120));

        // Act
        await _proxy.ProcesarLineaAsync("T 1", "proxy:1");
        _reloj.Avanzar(TimeSpan.FromSeconds(61));
        bool liberado = await _coordinador.VigilarAsync();

        // Assert
        liberado.Should().BeTrue();
    }

    // ---------------------------------------------------------------- red: solo loopback

    [Fact]
    public async Task Iniciar_EscuchaSoloEnLoopbackYResponde()
    {
        // Arrange
        _proxy.Iniciar().Should().BeTrue();

        // Act
        using TcpClient cliente = new();
        await cliente.ConnectAsync(IPAddress.Loopback, _proxy.PuertoEscucha);
        NetworkStream flujo = cliente.GetStream();
        await flujo.WriteAsync(Encoding.ASCII.GetBytes("f\n"));
        string respuesta = await LeerLineaAsync(flujo);

        // Assert
        _proxy.Activo.Should().BeTrue();
        respuesta.Should().Be("14074000");
    }

    [Fact]
    public async Task Conexion_PeticionHttpPost_NoEjecutaNadaDelCuerpoYCierra()
    {
        // Arrange
        _proxy.Iniciar().Should().BeTrue();
        using TcpClient cliente = new();
        await cliente.ConnectAsync(IPAddress.Loopback, _proxy.PuertoEscucha);
        NetworkStream flujo = cliente.GetStream();

        // Act
        await flujo.WriteAsync(Encoding.ASCII.GetBytes("POST / HTTP/1.1\r\nHost: x\r\n\r\nT 1\nF 7074000\n"));
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(5));
        byte[] buffer = new byte[16];
        int leidos = -1;
        try
        {
            leidos = await flujo.ReadAsync(buffer, cts.Token);
        }
        catch (IOException)
        {
            leidos = 0;
        }

        // Assert
        leidos.Should().Be(0, "el servidor cierra la conexion sin responder");
        _coordinador.Titular.Should().BeNull();
        _radio.Llamadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Conexion_TresLineasInvalidas_CierraLaConexion()
    {
        // Arrange
        _proxy.Iniciar().Should().BeTrue();
        using TcpClient cliente = new();
        await cliente.ConnectAsync(IPAddress.Loopback, _proxy.PuertoEscucha);
        NetworkStream flujo = cliente.GetStream();

        // Act
        await flujo.WriteAsync(Encoding.ASCII.GetBytes("\\inventada1\n\\inventada2\n\\inventada3\nf\n"));
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(5));
        StringBuilder recibido = new();
        byte[] buffer = new byte[64];
        try
        {
            int n;
            while ((n = await flujo.ReadAsync(buffer, cts.Token)) > 0)
            {
                recibido.Append(Encoding.ASCII.GetString(buffer, 0, n));
            }
        }
        catch (IOException)
        {
            // Cierre abrupto del servidor.
        }

        // Assert
        recibido.ToString().Should().NotContain("14074000");
    }

    [Theory]
    [InlineData("POST / HTTP/1.1", true)]
    [InlineData("GET /x", true)]
    [InlineData("Host: localhost", true)]
    [InlineData("Origin: http://evil", true)]
    [InlineData("T 1", false)]
    [InlineData("F 14074000", false)]
    [InlineData("\\dump_state", false)]
    [InlineData("", false)]
    public void ParecePeticionHttp_Lineas_ClasificaCorrectamente(string linea, bool esperado)
    {
        ServidorProxyRigctl.ParecePeticionHttp(linea).Should().Be(esperado);
    }

    [Fact]
    public async Task Iniciar_NoAceptaConexionesPorLasDireccionesDeLaRed()
    {
        // Arrange
        _proxy.Iniciar().Should().BeTrue();
        int puerto = _proxy.PuertoEscucha;
        List<IPAddress> externas = NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
            .ToList();

        // Act + Assert: desde cualquier otra direccion del equipo, la conexion se rechaza.
        foreach (IPAddress direccion in externas)
        {
            using TcpClient cliente = new();
            Func<Task> conectar = async () => await cliente.ConnectAsync(direccion, puerto).WaitAsync(TimeSpan.FromSeconds(3));
            await conectar.Should().ThrowAsync<Exception>($"el proxy no escucha en {direccion}");
        }
    }

    [Fact]
    public async Task Conexion_AlCerrarseConElPttPuesto_SeLiberaElPtt()
    {
        // Arrange
        _proxy.Iniciar().Should().BeTrue();
        using TcpClient cliente = new();
        await cliente.ConnectAsync(IPAddress.Loopback, _proxy.PuertoEscucha);
        NetworkStream flujo = cliente.GetStream();
        await flujo.WriteAsync(Encoding.ASCII.GetBytes("T 1\n"));
        (await LeerLineaAsync(flujo)).Should().Be("RPRT 0");
        _coordinador.Titular.Should().StartWith("proxy:");

        // Act
        cliente.Close();
        await EsperarAsync(() => _coordinador.Titular is null);

        // Assert
        _coordinador.Titular.Should().BeNull();
    }

    [Fact]
    public async Task EstablecerAsync_ActivaYDesactiva_YGuardaElAjuste()
    {
        // Arrange
        _rutaAjustes = Path.Combine(Path.GetTempPath(), "ra-proxy-" + Guid.NewGuid().ToString("N") + ".json");
        await using ServidorProxyRigctl proxy = Crear(AjustesProxyRigctl.PorDefecto with { Puerto = 0 }, _rutaAjustes);

        // Act
        bool activado = await proxy.EstablecerAsync(true, 0);
        bool activoDespues = proxy.Activo;
        await proxy.EstablecerAsync(false);

        // Assert
        activado.Should().BeTrue();
        activoDespues.Should().BeTrue();
        proxy.Activo.Should().BeFalse();
        AjustesProxyRigctl.Leer(_rutaAjustes).Habilitado.Should().BeFalse();
    }

    [Fact]
    public async Task EstablecerAsync_ConPuertoOcupado_NoArrancaYExplicaElMotivo()
    {
        // Arrange
        _proxy.Iniciar().Should().BeTrue();
        await using ServidorProxyRigctl otro = Crear(new AjustesProxyRigctl(true, _proxy.PuertoEscucha));

        // Act
        bool arrancado = await otro.EstablecerAsync(true, _proxy.PuertoEscucha);

        // Assert
        arrancado.Should().BeFalse();
        otro.UltimoError.Should().Contain("ocupado");
        otro.Ajustes.Habilitado.Should().BeFalse();
    }

    [Theory]
    [InlineData(80)]
    [InlineData(70000)]
    public async Task EstablecerAsync_ConPuertoFueraDeRango_Rechaza(int puerto)
    {
        // Act
        bool resultado = await _proxy.EstablecerAsync(true, puerto);

        // Assert
        resultado.Should().BeFalse();
        _proxy.Activo.Should().BeFalse();
    }

    [Fact]
    public void AjustesProxyRigctl_PorDefecto_EstaDesactivadoEnElPuerto4533()
    {
        AjustesProxyRigctl.PorDefecto.Habilitado.Should().BeFalse();
        AjustesProxyRigctl.PorDefecto.Puerto.Should().Be(4533);
    }

    [Fact]
    public async Task EstablecerAsync_ActivarYDesactivarSeguidos_NuncaFallaPorLaCarreraDelBucleDeAceptacion()
    {
        // Arrange: causa raiz del fallo intermitente: si el listener se detenia antes de que el bucle llegara a AcceptTcpClientAsync,
        // el bucle caia con InvalidOperationException ("Not listening"), DetenerAsync la propagaba y el usuario veia un 500.
        for (int i = 0; i < 200; i++)
        {
            await using ServidorProxyRigctl proxy = Crear(new AjustesProxyRigctl(false, 0));

            // Act
            bool activado = await proxy.EstablecerAsync(true, 0);
            Func<Task<bool>> desactivar = () => proxy.EstablecerAsync(false);

            // Assert
            activado.Should().BeTrue();
            await desactivar.Should().NotThrowAsync();
            proxy.Activo.Should().BeFalse();
        }
    }

    private static async Task<string> LeerLineaAsync(NetworkStream flujo)
    {
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(5));
        StringBuilder texto = new();
        byte[] buffer = new byte[1];
        while (await flujo.ReadAsync(buffer, cts.Token) == 1)
        {
            if (buffer[0] == (byte)'\n')
            {
                break;
            }

            texto.Append((char)buffer[0]);
        }

        return texto.ToString();
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        for (int i = 0; i < 100 && !condicion(); i++)
        {
            await Task.Delay(50);
        }
    }
}
