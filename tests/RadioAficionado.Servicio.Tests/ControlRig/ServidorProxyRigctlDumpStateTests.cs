using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Pruebas del protocolo de descubrimiento del cliente <c>NET rigctl</c> de Hamlib (<c>\chk_vfo</c>, <c>\dump_state</c>,
/// <c>\dump_caps</c>, <c>\get_powerstat</c>) con un cliente TCP de prueba, sin hardware.
/// </summary>
public sealed class ServidorProxyRigctlDumpStateTests : IAsyncDisposable
{
    private readonly TiempoFalsoPtt _reloj = new();
    private readonly ControlRigFalso _radio = new() { Conectado = true };
    private readonly CoordinadorPtt _coordinador;
    private readonly ServidorProxyRigctl _proxy;

    public ServidorProxyRigctlDumpStateTests()
    {
        _coordinador = new CoordinadorPtt(_reloj);
        _coordinador.Vincular(_radio);
        _proxy = new ServidorProxyRigctl(() => _radio, _coordinador, new AjustesProxyRigctl(false, 0), null, null, null, _reloj);
    }

    public async ValueTask DisposeAsync()
    {
        await _proxy.DisposeAsync();
        _coordinador.Dispose();
    }

    [Fact]
    public async Task DumpState_ConTablaFija_TieneLaEstructuraQueLeeNetRigctl()
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("\\dump_state", "proxy:1");

        // Assert
        string[] lineas = respuesta!.TrimEnd('\n').Split('\n');
        lineas[0].Should().Be("1");
        lineas[1].Should().Be("2");
        lineas[2].Should().Be("0");
        AnalizarComoNetRigctl(lineas).Should().BeTrue("la estructura debe consumirse entera sin lineas sobrantes ni faltantes");
    }

    [Fact]
    public async Task DumpState_ConTablaFija_NoAnunciaFuncionesNiNivelesNiParametros()
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("\\dump_state", "proxy:1");

        // Assert
        string[] lineas = respuesta!.TrimEnd('\n').Split('\n');
        lineas.TakeLast(6).Should().OnlyContain(l => l == "0x0");
    }

    [Fact]
    public async Task DumpState_ConElRadioDesconectado_RespondeIgual()
    {
        // Arrange
        _radio.Conectado = false;

        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("\\dump_state", "proxy:1");

        // Assert
        respuesta.Should().Be(RespuestasHamlibEstaticas.DumpState);
    }

    [Fact]
    public async Task DumpState_DosClientes_DevuelveElMismoContenido()
    {
        // Act
        string? primera = await _proxy.ProcesarLineaAsync("\\dump_state", "proxy:1");
        string? segunda = await _proxy.ProcesarLineaAsync("\\dump_state", "proxy:2");

        // Assert
        segunda.Should().Be(primera);
    }

    [Fact]
    public async Task DumpCaps_Responde_TerminaEnRprtCero()
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("\\dump_caps", "proxy:1");

        // Assert
        respuesta.Should().StartWith("Caps dump for model: 2").And.EndWith("RPRT 0\n");
    }

    [Fact]
    public async Task DumpCaps_NoPermiteConfigurarElRadio()
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("\\dump_caps", "proxy:1");

        // Assert
        respuesta.Should().Contain("Can set Conf:\tN").And.Contain("Can set Level:\tN");
    }

    [Fact]
    public async Task GetPowerstat_ConRadioConectado_DevuelveUno()
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("\\get_powerstat", "proxy:1");

        // Assert
        respuesta.Should().Be("1\n");
    }

    [Fact]
    public async Task GetPowerstat_SinRadio_DevuelveCero()
    {
        // Arrange
        _radio.Conectado = false;

        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("\\get_powerstat", "proxy:1");

        // Assert
        respuesta.Should().Be("0\n");
    }

    [Theory]
    [InlineData("s", "0\nVFOA\n")]
    [InlineData("\\get_split_vfo", "0\nVFOA\n")]
    [InlineData("j", "0\n")]
    [InlineData("z", "0\n")]
    public async Task OrdenesDeLecturaSimples_DevuelvenValoresNeutros(string orden, string esperado)
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync(orden, "proxy:1");

        // Assert
        respuesta.Should().Be(esperado);
    }

    [Fact]
    public async Task SetPowerstat_SigueRechazado()
    {
        // Act
        string? respuesta = await _proxy.ProcesarLineaAsync("\\set_powerstat 0", "proxy:1");

        // Assert
        respuesta.Should().Be("RPRT -9\n");
    }

    [Fact]
    public async Task ClienteTcp_SecuenciaDeNetRigctl_ConectaSinErrores()
    {
        // Arrange: lo que hace el modelo 2 de Hamlib al abrir: \chk_vfo, \dump_state y despues sondea f.
        _proxy.Iniciar().Should().BeTrue();
        using TcpClient cliente = new();
        await cliente.ConnectAsync(IPAddress.Loopback, _proxy.PuertoEscucha);
        NetworkStream flujo = cliente.GetStream();

        // Act
        await flujo.WriteAsync(Encoding.ASCII.GetBytes("\\chk_vfo\n"));
        string chk = await LeerLineaAsync(flujo);
        await flujo.WriteAsync(Encoding.ASCII.GetBytes("\\dump_state\n"));
        List<string> lineas = new();
        int esperadas = RespuestasHamlibEstaticas.DumpState.TrimEnd('\n').Split('\n').Length;
        for (int i = 0; i < esperadas; i++)
        {
            lineas.Add(await LeerLineaAsync(flujo));
        }

        await flujo.WriteAsync(Encoding.ASCII.GetBytes("f\n"));
        string frecuencia = await LeerLineaAsync(flujo);

        // Assert
        chk.Should().Be("0");
        AnalizarComoNetRigctl(lineas.ToArray()).Should().BeTrue();
        frecuencia.Should().Be("14074000");
    }

    [Fact]
    public async Task ClienteTcp_DumpStateSeguidoDeOrdenInvalida_NoCierraLaConexion()
    {
        // Arrange
        _proxy.Iniciar().Should().BeTrue();
        using TcpClient cliente = new();
        await cliente.ConnectAsync(IPAddress.Loopback, _proxy.PuertoEscucha);
        NetworkStream flujo = cliente.GetStream();
        int esperadas = RespuestasHamlibEstaticas.DumpState.TrimEnd('\n').Split('\n').Length;

        // Act
        await flujo.WriteAsync(Encoding.ASCII.GetBytes("\\dump_state\n\\inventada\n"));
        for (int i = 0; i < esperadas; i++)
        {
            await LeerLineaAsync(flujo);
        }

        string respuesta = await LeerLineaAsync(flujo);

        // Assert
        respuesta.Should().Be("RPRT -4");
    }

    /// <summary>
    /// Replica el analisis de <c>netrigctl_open</c> (Hamlib 4.6, protocolo 1) sobre las lineas de <c>\dump_state</c>: tras los tres primeros
    /// valores, dos listas de rangos (RX y TX) terminadas en una fila de ceros, pasos de sintonia y filtros terminados en "0 0", cuatro
    /// valores de RIT, XIT, IF-shift y anuncios, preamplificadores, atenuadores y seis mascaras.
    /// </summary>
    private static bool AnalizarComoNetRigctl(string[] lineas)
    {
        int i = 3;

        for (int lista = 0; lista < 2; lista++)
        {
            while (i < lineas.Length && !FilaDeCeros(lineas[i]))
            {
                if (!RangoValido(lineas[i]))
                {
                    return false;
                }

                i++;
            }

            i++;
        }

        for (int lista = 0; lista < 2; lista++)
        {
            while (i < lineas.Length && lineas[i] != "0 0")
            {
                i++;
            }

            i++;
        }

        i += 4 + 2 + 6;
        return i == lineas.Length;
    }

    private static bool FilaDeCeros(string linea)
    {
        return linea.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(p => p == "0");
    }

    private static bool RangoValido(string linea)
    {
        string[] partes = linea.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return partes.Length == 7
            && double.TryParse(partes[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double minimo)
            && double.TryParse(partes[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double maximo)
            && minimo < maximo
            && partes[2].StartsWith("0x", StringComparison.Ordinal);
    }

    private static async Task<string> LeerLineaAsync(NetworkStream flujo)
    {
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(5));
        StringBuilder sb = new();
        byte[] uno = new byte[1];
        while (true)
        {
            int leidos = await flujo.ReadAsync(uno, cts.Token);
            if (leidos == 0 || uno[0] == (byte)'\n')
            {
                return sb.ToString().TrimEnd('\r');
            }

            sb.Append((char)uno[0]);
        }
    }
}
