using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.DxCluster;

namespace RadioAficionado.Infraestructura.Tests.DxCluster;

/// <summary>Cliente telnet del DX Cluster contra un servidor falso en loopback: validacion, login, spots, envio y perdida de conexion.</summary>
public sealed class ClienteDxClusterConexionTests : IAsyncDisposable
{
    private readonly TcpListener _servidor = new(IPAddress.Loopback, 0);
    private readonly ClienteDxCluster _cliente = new(NullLogger<ClienteDxCluster>.Instance);

    public ClienteDxClusterConexionTests()
    {
        _servidor.Start();
    }

    private int Puerto => ((IPEndPoint)_servidor.LocalEndpoint).Port;

    public async ValueTask DisposeAsync()
    {
        await _cliente.DisposeAsync();
        _servidor.Stop();
    }

    private static async Task<string> LeerLineaAsync(TcpClient conexion)
    {
        using CancellationTokenSource limite = new(TimeSpan.FromSeconds(5));
        StringBuilder texto = new();
        byte[] uno = new byte[1];
        NetworkStream flujo = conexion.GetStream();
        while (true)
        {
            int leidos = await flujo.ReadAsync(uno.AsMemory(), limite.Token);
            if (leidos == 0 || uno[0] == (byte)'\n')
            {
                return texto.ToString().TrimEnd('\r');
            }

            texto.Append((char)uno[0]);
        }
    }

    private static async Task EscribirAsync(TcpClient conexion, string linea)
    {
        await conexion.GetStream().WriteAsync(Encoding.ASCII.GetBytes(linea + "\r\n"));
    }

    private async Task<TcpClient> ConectarAsync()
    {
        Task<TcpClient> aceptar = _servidor.AcceptTcpClientAsync();
        await _cliente.ConectarAsync("127.0.0.1", Puerto, "ea1xyz");
        return await aceptar.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task ConectarAsync_ServidorVacio_Lanza()
    {
        // Act
        Func<Task> accion = () => _cliente.ConectarAsync(" ", 7300, "EA1XYZ");

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public async Task ConectarAsync_PuertoFueraDeRango_Lanza(int puerto)
    {
        // Act
        Func<Task> accion = () => _cliente.ConectarAsync("127.0.0.1", puerto, "EA1XYZ");

        // Assert
        await accion.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task ConectarAsync_IndicativoVacio_Lanza()
    {
        // Act
        Func<Task> accion = () => _cliente.ConectarAsync("127.0.0.1", 7300, "");

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task EnviarSpotAsync_SinConexion_Lanza()
    {
        // Arrange
        SpotDx spot = new("EA1XYZ", "K1ABC", Frecuencia.DesdeKHz(14074.0), "FT8", DateTime.UtcNow);

        // Act
        Func<Task> accion = () => _cliente.EnviarSpotAsync(spot);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("login:")]
    [InlineData("Please enter your call:")]
    [InlineData("Enter your callsign")]
    public async Task Login_ConCadaPrompt_EnviaElIndicativoEnMayusculas(string prompt)
    {
        // Arrange
        using TcpClient conexion = await ConectarAsync();

        // Act
        await EscribirAsync(conexion, prompt);
        string recibido = await LeerLineaAsync(conexion);

        // Assert
        recibido.Should().Be("EA1XYZ");
    }

    [Fact]
    public async Task SpotValido_DisparaElEvento()
    {
        // Arrange
        TaskCompletionSource<SpotDx> recibido = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _cliente.SpotRecibido += (_, spot) => recibido.TrySetResult(spot);
        using TcpClient conexion = await ConectarAsync();
        string hora = DateTime.UtcNow.ToString("HHmm") + "Z";

        // Act
        await EscribirAsync(conexion, $"DX de W3LPL:     14074.0  JA1ABC       FT8 -12 dB                   {hora}");
        SpotDx spot = await recibido.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        spot.Dx.Valor.Should().Be("JA1ABC");
    }

    [Fact]
    public async Task EnviarSpotAsync_ConConexion_MandaElComandoDx()
    {
        // Arrange
        using TcpClient conexion = await ConectarAsync();
        SpotDx spot = new("EA1XYZ", "K1ABC", Frecuencia.DesdeKHz(14074.0), "FT8 fuerte", DateTime.UtcNow);

        // Act
        await _cliente.EnviarSpotAsync(spot);
        string comando = await LeerLineaAsync(conexion);

        // Assert
        comando.Should().Be("DX 14074.0 K1ABC FT8 fuerte");
    }

    [Fact]
    public async Task ServidorCierra_DisparaConexionPerdida()
    {
        // Arrange
        TaskCompletionSource<string> perdida = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _cliente.ConexionPerdida += (_, motivo) => perdida.TrySetResult(motivo);
        using TcpClient conexion = await ConectarAsync();

        // Act
        conexion.Close();
        string motivo = await perdida.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        motivo.Should().Contain("127.0.0.1");
    }

    [Fact]
    public async Task TrasLaPerdida_ReconectaYDisparaReconectado()
    {
        // Arrange: la primera espera de reconexion es de 5 s.
        TaskCompletionSource reconectado = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _cliente.Reconectado += (_, _) => reconectado.TrySetResult();
        using TcpClient primera = await ConectarAsync();
        Task<TcpClient> segunda = _servidor.AcceptTcpClientAsync();

        // Act
        primera.Close();
        await reconectado.Task.WaitAsync(TimeSpan.FromSeconds(15));

        // Assert
        (await segunda.WaitAsync(TimeSpan.FromSeconds(5))).Connected.Should().BeTrue();
    }
}
