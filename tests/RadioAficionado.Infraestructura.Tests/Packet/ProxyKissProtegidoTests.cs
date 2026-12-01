using System.Net;
using System.Net.Sockets;
using FluentAssertions;
using Moq;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Nativo.Packet;

namespace RadioAficionado.Infraestructura.Tests.Packet;

/// <summary>Proxy KISS delante de Direwolf (H5): filtra comandos, consulta al coordinador de PTT y limita las tramas por minuto. Sockets reales en loopback.</summary>
public sealed class ProxyKissProtegidoTests : IAsyncDisposable
{
    private readonly TcpListener _falsoDirewolf = new(IPAddress.Loopback, 0);
    private readonly Mock<ICoordinadorPtt> _coordinador = new();
    private ProxyKissProtegido? _proxy;

    public ProxyKissProtegidoTests()
    {
        _falsoDirewolf.Start();
        _coordinador.Setup(c => c.Bloqueado).Returns(false);
        _coordinador.Setup(c => c.EstadoArranque).Returns(EstadoArranquePtt.Listo);
        _coordinador.Setup(c => c.LimiteTransmision).Returns(TimeSpan.FromSeconds(180));
        _coordinador
            .Setup(c => c.ActivarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RespuestaPtt(ResultadoPtt.Hecho, "proxy:kiss", string.Empty));
        _coordinador
            .Setup(c => c.LiberarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RespuestaPtt(ResultadoPtt.Hecho, null, string.Empty));
    }

    public async ValueTask DisposeAsync()
    {
        if (_proxy is not null)
        {
            await _proxy.DisposeAsync();
        }

        _falsoDirewolf.Stop();
    }

    private ProxyKissProtegido Crear(Action<OpcionesProxyKiss>? ajustar = null, TimeProvider? reloj = null)
    {
        OpcionesProxyKiss opciones = new()
        {
            PuertoEscucha = 0,
            PuertoAguas = ((IPEndPoint)_falsoDirewolf.LocalEndpoint).Port
        };
        ajustar?.Invoke(opciones);
        _proxy = new ProxyKissProtegido(_coordinador.Object, opciones, null, (_, _) => Task.CompletedTask, reloj);
        _proxy.Iniciar();
        return _proxy;
    }

    private async Task<(TcpClient Cliente, TcpClient Servidor)> ConectarAsync(ProxyKissProtegido proxy)
    {
        TcpClient cliente = new();
        Task<TcpClient> aceptar = _falsoDirewolf.AcceptTcpClientAsync();
        await cliente.ConnectAsync(IPAddress.Loopback, proxy.PuertoEscuchaReal);
        TcpClient servidor = await aceptar.WaitAsync(TimeSpan.FromSeconds(5));
        return (cliente, servidor);
    }

    private static async Task<byte[]> LeerAsync(TcpClient servidor, int esperados)
    {
        byte[] buffer = new byte[esperados];
        int total = 0;
        NetworkStream flujo = servidor.GetStream();
        using CancellationTokenSource limite = new(TimeSpan.FromSeconds(5));
        while (total < esperados)
        {
            int leidos = await flujo.ReadAsync(buffer.AsMemory(total), limite.Token);
            if (leidos == 0)
            {
                break;
            }

            total += leidos;
        }

        return buffer[..total];
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        for (int i = 0; i < 100 && !condicion(); i++)
        {
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task TramaDeDatos_SeReenviaAlTnc()
    {
        // Arrange
        ProxyKissProtegido proxy = Crear();
        (TcpClient cliente, TcpClient servidor) = await ConectarAsync(proxy);
        byte[] ax25 = { 1, 2, 3, 0xC0, 4 };
        byte[] esperada = CodificadorKiss.Codificar(ax25);

        // Act
        await cliente.GetStream().WriteAsync(esperada);
        byte[] recibida = await LeerAsync(servidor, esperada.Length);

        // Assert
        recibida.Should().Equal(esperada);
    }

    [Fact]
    public async Task ComandoNoDatos_SeDescartaYSeCuenta()
    {
        // Arrange
        ProxyKissProtegido proxy = Crear();
        (TcpClient cliente, TcpClient servidor) = await ConectarAsync(proxy);
        byte[] txDelay = CodificadorKiss.Codificar(new byte[] { 50 }, 0, 1);
        byte[] datos = CodificadorKiss.Codificar(new byte[] { 9, 9 });

        // Act
        await cliente.GetStream().WriteAsync(txDelay);
        await cliente.GetStream().WriteAsync(datos);
        byte[] recibida = await LeerAsync(servidor, datos.Length);

        // Assert
        recibida.Should().Equal(datos);
        proxy.ComandosFiltrados.Should().Be(1);
    }

    [Fact]
    public async Task ModoBloqueo_RechazaLaTramaSinTocarAlTnc()
    {
        // Arrange
        _coordinador.Setup(c => c.Bloqueado).Returns(true);
        ProxyKissProtegido proxy = Crear();
        (TcpClient cliente, TcpClient servidor) = await ConectarAsync(proxy);

        // Act
        await cliente.GetStream().WriteAsync(CodificadorKiss.Codificar(new byte[] { 1, 2 }));
        await EsperarAsync(() => proxy.TramasRechazadas > 0);

        // Assert
        proxy.TramasReenviadas.Should().Be(0);
        proxy.TramasRechazadas.Should().Be(1);
        servidor.Available.Should().Be(0);
    }

    [Fact]
    public async Task ArranqueFallido_RechazaLaTrama()
    {
        // Arrange
        _coordinador.Setup(c => c.EstadoArranque).Returns(EstadoArranquePtt.Fallido);
        ProxyKissProtegido proxy = Crear();
        (TcpClient cliente, _) = await ConectarAsync(proxy);

        // Act
        await cliente.GetStream().WriteAsync(CodificadorKiss.Codificar(new byte[] { 1, 2 }));
        await EsperarAsync(() => proxy.TramasRechazadas > 0);

        // Assert
        proxy.TramasRechazadas.Should().Be(1);
    }

    [Fact]
    public async Task LimitePorMinuto_RechazaLasTramasQueSobran()
    {
        // Arrange
        ProxyKissProtegido proxy = Crear(o => o.MaximoTramasPorMinuto = 2);
        (TcpClient cliente, TcpClient servidor) = await ConectarAsync(proxy);
        byte[] trama = CodificadorKiss.Codificar(new byte[] { 7, 7, 7 });

        // Act
        for (int i = 0; i < 4; i++)
        {
            await cliente.GetStream().WriteAsync(trama);
        }

        await LeerAsync(servidor, trama.Length * 2);
        await EsperarAsync(() => proxy.TramasRechazadas >= 2);

        // Assert
        proxy.TramasReenviadas.Should().Be(2);
        proxy.TramasRechazadas.Should().Be(2);
    }

    [Fact]
    public async Task ReservarPtt_ActivaYLiberaConElIdentificadorDelProxy()
    {
        // Arrange
        ProxyKissProtegido proxy = Crear(o => o.ReservarPtt = true);
        (TcpClient cliente, TcpClient servidor) = await ConectarAsync(proxy);
        byte[] trama = CodificadorKiss.Codificar(new byte[] { 1, 2, 3 });

        // Act
        await cliente.GetStream().WriteAsync(trama);
        await LeerAsync(servidor, trama.Length);
        await EsperarAsync(() => _coordinador.Invocations.Any(i => i.Method.Name == nameof(ICoordinadorPtt.LiberarAsync)));

        // Assert
        _coordinador.Verify(c => c.ActivarAsync("proxy:kiss", false, It.IsAny<CancellationToken>()), Times.Once);
        _coordinador.Verify(c => c.LiberarAsync("proxy:kiss", false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReservarPtt_ConPttOcupado_RechazaLaTrama()
    {
        // Arrange
        _coordinador
            .Setup(c => c.ActivarAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RespuestaPtt(ResultadoPtt.OcupadoPorOtro, "local:pantalla", "ocupado"));
        ProxyKissProtegido proxy = Crear(o => o.ReservarPtt = true);
        (TcpClient cliente, _) = await ConectarAsync(proxy);

        // Act
        await cliente.GetStream().WriteAsync(CodificadorKiss.Codificar(new byte[] { 1 }));
        await EsperarAsync(() => proxy.TramasRechazadas > 0);

        // Assert
        proxy.TramasReenviadas.Should().Be(0);
    }

    [Fact]
    public async Task LoQueLlegaDelTnc_PasaSinTocarAlCliente()
    {
        // Arrange
        ProxyKissProtegido proxy = Crear();
        (TcpClient cliente, TcpClient servidor) = await ConectarAsync(proxy);
        byte[] recibida = CodificadorKiss.Codificar(new byte[] { 5, 6, 7, 8 });

        // Act
        await servidor.GetStream().WriteAsync(recibida);
        byte[] leida = await LeerAsync(cliente, recibida.Length);

        // Assert
        leida.Should().Equal(recibida);
    }

    [Fact]
    public async Task AlCerrarElCliente_SeAvisaAlCoordinador()
    {
        // Arrange
        ProxyKissProtegido proxy = Crear();
        (TcpClient cliente, _) = await ConectarAsync(proxy);

        // Act
        cliente.Dispose();
        await EsperarAsync(() => _coordinador.Invocations.Any(i => i.Method.Name == nameof(ICoordinadorPtt.ClienteDesconectadoAsync)));

        // Assert
        _coordinador.Verify(c => c.ClienteDesconectadoAsync("proxy:kiss", It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public void Constructor_TncFueraDeLoopback_Lanza()
    {
        // Act
        Action accion = () => new ProxyKissProtegido(_coordinador.Object, new OpcionesProxyKiss { HostAguas = "192.168.1.50" });

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Escucha_SoloEnLoopback()
    {
        // Arrange
        ProxyKissProtegido proxy = Crear();

        // Act
        bool expuesto = IPGlobalProperties_Expuesto(proxy.PuertoEscuchaReal);

        // Assert
        expuesto.Should().BeFalse();
    }

    private static bool IPGlobalProperties_Expuesto(int puerto)
    {
        return System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
            .Any(l => l.Port == puerto && !IPAddress.IsLoopback(l.Address));
    }
}
