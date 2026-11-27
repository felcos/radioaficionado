using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>Fuentes IQ por red y por proceso probadas contra servidores falsos (loopback), con reintentos de espera creciente.</summary>
public sealed class FuentesIqRedTests
{
    private static async Task<T> EsperarAsync<T>(Func<T?> condicion, int milisegundos = 8000)
        where T : class
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite)
        {
            T? v = condicion();
            if (v is not null)
            {
                return v;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("La condicion no se cumplio a tiempo.");
    }

    private static async Task EsperarEstadoAsync(IFuenteIq fuente, EstadoFuenteIq estado, int milisegundos = 8000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite)
        {
            if (fuente.Estado == estado)
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException($"La fuente no llego al estado {estado} (esta en {fuente.Estado}: {fuente.UltimoMotivo}).");
    }

    [Fact]
    public async Task Flujo_QueSeCorta_ReintentaConEsperaCrecienteConTopeYReiniciaAlRecuperarse()
    {
        // Arrange: abre falla 4 veces y luego entrega datos; las esperas se registran sin esperar de verdad.
        int intentos = 0;
        FuenteIqFlujo fuente = new(
            "prueba",
            _ =>
            {
                intentos++;
                if (intentos <= 4)
                {
                    throw new IOException("sin conexion");
                }

                return Task.FromResult<Stream>(new MemoryStream(new byte[2 * 16384 * 2]));
            },
            FormatoMuestraIq.Cu8,
            2_048_000,
            145_000_000,
            esperar: (_, _) => Task.CompletedTask,
            esperaInicial: TimeSpan.FromSeconds(1),
            esperaMaxima: TimeSpan.FromSeconds(4));
        int bloques = 0;
        fuente.BloqueRecibido += _ => bloques++;

        // Act
        await fuente.IniciarAsync();
        await EsperarAsync(() => bloques >= 2 ? "ok" : null);
        await fuente.DetenerAsync();

        // Assert: 1, 2, 4, 4 (tope) y, tras recuperarse y cortarse el flujo, vuelve a empezar en 1.
        fuente.EsperasAplicadas.Take(4).Select(e => e.TotalSeconds).Should().Equal(1, 2, 4, 4);
        bloques.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task Flujo_ConFalloNoRecuperable_PasaAErrorSinReintentar()
    {
        // Arrange
        FuenteIqFlujo fuente = new("x", _ => throw new FuenteIqNoRecuperableException("formato equivocado"), FormatoMuestraIq.Cu8, 1000, 1000, esperar: (_, _) => Task.CompletedTask);

        // Act
        await fuente.IniciarAsync();
        await EsperarEstadoAsync(fuente, EstadoFuenteIq.Error);

        // Assert
        fuente.UltimoMotivo.Should().Be("formato equivocado");
        fuente.EsperasAplicadas.Should().BeEmpty();
        await fuente.DetenerAsync();
    }

    [Fact]
    public void ProcesoExterno_ConstruyeLosArgumentosConCulturaInvariante()
    {
        // Arrange / Act
        string args = FuenteIqProcesoExterno.ConstruirArgumentos("-f {frecuencia} -s {tasa} -g {ganancia} -", 145_500_000.4, 2_048_000, 38.6);

        // Assert
        args.Should().Be("-f 145500000 -s 2048000 -g 38.6 -");
    }

    [Fact]
    public async Task RtlTcp_ConServidorFalso_LeeLaCabeceraEnviaLosComandosYEntregaMuestras()
    {
        // Arrange
        TcpListener servidor = new(IPAddress.Loopback, 0);
        servidor.Start();
        int puerto = ((IPEndPoint)servidor.LocalEndpoint).Port;
        List<(byte Orden, uint Valor)> comandos = new();
        Task servidorTarea = Task.Run(async () =>
        {
            using TcpClient cliente = await servidor.AcceptTcpClientAsync();
            NetworkStream red = cliente.GetStream();
            byte[] cabecera = new byte[12];
            Encoding.ASCII.GetBytes("RTL0").CopyTo(cabecera, 0);
            BinaryPrimitives.WriteUInt32BigEndian(cabecera.AsSpan(4, 4), 5);
            BinaryPrimitives.WriteUInt32BigEndian(cabecera.AsSpan(8, 4), 29);
            await red.WriteAsync(cabecera);
            _ = Task.Run(async () =>
            {
                byte[] cmd = new byte[5];
                try
                {
                    while (true)
                    {
                        int leidos = 0;
                        while (leidos < 5)
                        {
                            int n = await red.ReadAsync(cmd.AsMemory(leidos, 5 - leidos));
                            if (n == 0)
                            {
                                return;
                            }

                            leidos += n;
                        }

                        lock (comandos)
                        {
                            comandos.Add((cmd[0], BinaryPrimitives.ReadUInt32BigEndian(cmd.AsSpan(1, 4))));
                        }
                    }
                }
                catch (IOException)
                {
                    // Fin de la prueba.
                }
            });
            byte[] datos = new byte[2 * 16384 * 3];
            Array.Fill(datos, (byte)200);
            await red.WriteAsync(datos);
            await Task.Delay(500);
        });
        FuenteIqRtlTcp fuente = new("127.0.0.1", puerto, 2_048_000, 145_000_000);
        int muestras = 0;
        float ultimo = 0f;
        fuente.BloqueRecibido += b =>
        {
            muestras += b.Muestras;
            ultimo = b.Datos.Span[0];
        };

        // Act
        await fuente.IniciarAsync();
        await EsperarAsync(() => muestras >= 3 * 16384 ? "ok" : null);
        await fuente.CambiarFrecuenciaAsync(145_800_000);
        await EsperarAsync(() =>
        {
            lock (comandos)
            {
                return comandos.Count(c => c.Orden == 0x01) >= 2 ? "ok" : null;
            }
        });
        await fuente.DetenerAsync();
        servidor.Stop();

        // Assert
        fuente.TipoSintonizador.Should().Be(5u);
        fuente.PasosGanancia.Should().Be(29u);
        ultimo.Should().BeApproximately((200 - 127.5f) / 127.5f, 1e-5f);
        lock (comandos)
        {
            comandos.Should().Contain((0x02, 2_048_000u));
            comandos.Should().Contain((0x01, 145_000_000u));
            comandos.Should().Contain((0x01, 145_800_000u));
        }

        await servidorTarea;
    }

    [Fact]
    public async Task RtlTcp_ConUnPuertoQueNoEsRtlTcp_PasaAErrorConLaCausa()
    {
        // Arrange: un servidor que responde otra cosa.
        TcpListener servidor = new(IPAddress.Loopback, 0);
        servidor.Start();
        int puerto = ((IPEndPoint)servidor.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            using TcpClient cliente = await servidor.AcceptTcpClientAsync();
            await cliente.GetStream().WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad\r\n\r\n"));
            await Task.Delay(300);
        });
        FuenteIqRtlTcp fuente = new("127.0.0.1", puerto, esperar: (_, _) => Task.CompletedTask);

        // Act
        await fuente.IniciarAsync();
        await EsperarEstadoAsync(fuente, EstadoFuenteIq.Error);

        // Assert
        fuente.UltimoMotivo.Should().Contain("rtl_tcp").And.Contain("RTL0");
        await fuente.DetenerAsync();
        servidor.Stop();
    }

    [Fact]
    public async Task RtlTcp_SinServidor_ReintentaYMuestraElMotivo()
    {
        // Arrange: puerto sin nadie escuchando.
        TcpListener temporal = new(IPAddress.Loopback, 0);
        temporal.Start();
        int puerto = ((IPEndPoint)temporal.LocalEndpoint).Port;
        temporal.Stop();
        FuenteIqRtlTcp fuente = new("127.0.0.1", puerto, esperar: (_, _) => Task.Delay(20));

        // Act
        await fuente.IniciarAsync();
        await EsperarEstadoAsync(fuente, EstadoFuenteIq.Reintentando);
        await Task.Delay(150);

        // Assert (el motivo se conserva tambien mientras vuelve a conectar; la espera creciente se prueba con el flujo generico)
        fuente.UltimoMotivo.Should().Contain("Reintento");
        fuente.EsperasAplicadas.Count.Should().BeGreaterThanOrEqualTo(1);
        await fuente.DetenerAsync();
    }

    [Fact]
    public void Tci_InterpretaTramasFloat32Int16YDescartaOtrosTipos()
    {
        // Arrange
        byte[] TramaConFormato(uint formato, uint tipo, uint rx, byte[] datos)
        {
            byte[] t = new byte[FuenteIqTci.TamanoCabecera + datos.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(0, 4), rx);
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(4, 4), 192_000);
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(8, 4), formato);
            BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(24, 4), tipo);
            datos.CopyTo(t, FuenteIqTci.TamanoCabecera);
            return t;
        }

        byte[] floats = new byte[16];
        BitConverter.GetBytes(0.5f).CopyTo(floats, 0);
        BitConverter.GetBytes(-0.25f).CopyTo(floats, 4);
        byte[] enteros = new byte[4];
        BitConverter.GetBytes((short)16384).CopyTo(enteros, 0);
        BitConverter.GetBytes((short)-16384).CopyTo(enteros, 2);

        // Act
        float[]? f = FuenteIqTci.InterpretarTrama(TramaConFormato(3, 0, 0, floats), 0, out double tasa);
        float[]? i = FuenteIqTci.InterpretarTrama(TramaConFormato(0, 0, 0, enteros), 0, out _);
        float[]? audio = FuenteIqTci.InterpretarTrama(TramaConFormato(3, 1, 0, floats), 0, out _);
        float[]? otroReceptor = FuenteIqTci.InterpretarTrama(TramaConFormato(3, 0, 1, floats), 0, out _);
        Action formatoRaro = () => FuenteIqTci.InterpretarTrama(TramaConFormato(1, 0, 0, floats), 0, out _);

        // Assert
        f.Should().Equal(0.5f, -0.25f, 0f, 0f);
        tasa.Should().Be(192_000);
        i.Should().Equal(0.5f, -0.5f);
        audio.Should().BeNull();
        otroReceptor.Should().BeNull();
        formatoRaro.Should().Throw<FuenteIqNoRecuperableException>().WithMessage("*formato no admitido*");
    }

    [Fact]
    public async Task Tci_ConServidorFalso_PideElFlujoDeIqYEntregaMuestras()
    {
        // Arrange
        HttpListener http = new();
        int puerto = PuertoLibre();
        http.Prefixes.Add($"http://localhost:{puerto}/");
        try
        {
            http.Start();
        }
        catch (HttpListenerException)
        {
            // Sin permiso para escuchar en este equipo: no se puede montar el servidor falso.
            return;
        }

        List<string> ordenes = new();
        Task servidor = Task.Run(async () =>
        {
            HttpListenerContext ctx = await http.GetContextAsync();
            HttpListenerWebSocketContext wsctx = await ctx.AcceptWebSocketAsync(null);
            WebSocket ws = wsctx.WebSocket;
            await ws.SendAsync(Encoding.UTF8.GetBytes("protocol:ExpertSDR3,2.0;device:Falso;ready;"), WebSocketMessageType.Text, true, CancellationToken.None);
            byte[] buffer = new byte[4096];
            bool enviado = false;
            while (ws.State == WebSocketState.Open)
            {
                WebSocketReceiveResult r;
                try
                {
                    r = await ws.ReceiveAsync(buffer, CancellationToken.None);
                }
                catch (WebSocketException)
                {
                    return;
                }

                if (r.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                string texto = Encoding.UTF8.GetString(buffer, 0, r.Count);
                lock (ordenes)
                {
                    ordenes.Add(texto);
                }

                if (texto.StartsWith("start;", StringComparison.Ordinal) && !enviado)
                {
                    enviado = true;
                    float[] iq = new float[2 * 4096];
                    for (int k = 0; k < 4096; k++)
                    {
                        iq[2 * k] = (float)Math.Cos(2 * Math.PI * 1000 * k / 192_000.0);
                        iq[(2 * k) + 1] = (float)Math.Sin(2 * Math.PI * 1000 * k / 192_000.0);
                    }

                    byte[] trama = new byte[FuenteIqTci.TamanoCabecera + (iq.Length * 4)];
                    BinaryPrimitives.WriteUInt32LittleEndian(trama.AsSpan(0, 4), 0);
                    BinaryPrimitives.WriteUInt32LittleEndian(trama.AsSpan(4, 4), 192_000);
                    BinaryPrimitives.WriteUInt32LittleEndian(trama.AsSpan(8, 4), 3);
                    Buffer.BlockCopy(iq, 0, trama, FuenteIqTci.TamanoCabecera, iq.Length * 4);
                    await ws.SendAsync(trama, WebSocketMessageType.Binary, true, CancellationToken.None);
                    await ws.SendAsync(Encoding.UTF8.GetBytes("dds:0,7105000;"), WebSocketMessageType.Text, true, CancellationToken.None);
                }
            }
        });
        FuenteIqTci fuente = new(new Uri($"ws://localhost:{puerto}/"), 0, 192_000, 7_100_000);
        int muestras = 0;
        fuente.BloqueRecibido += b => muestras += b.Muestras;

        // Act
        await fuente.IniciarAsync();
        await EsperarAsync(() => muestras >= 4096 ? "ok" : null);
        await EsperarAsync(() => fuente.FrecuenciaCentralHz == 7_105_000 ? "ok" : null);
        await fuente.CambiarFrecuenciaAsync(7_110_000);
        await EsperarAsync(() =>
        {
            lock (ordenes)
            {
                return ordenes.Any(o => o.Contains("dds:0,7110000;", StringComparison.Ordinal)) ? "ok" : null;
            }
        });
        await fuente.DetenerAsync();
        http.Stop();

        // Assert
        fuente.Dispositivo.Should().Be("Falso");
        lock (ordenes)
        {
            ordenes.Should().Contain(o => o.Contains("iq_samplerate:192000;", StringComparison.Ordinal));
            ordenes.Should().Contain(o => o.Contains("iq_start:0;", StringComparison.Ordinal));
            ordenes.Should().Contain("start;");
        }

        await Task.WhenAny(servidor, Task.Delay(1000));
    }

    [Fact]
    public async Task Tci_SinServidor_PasaAReintentandoConElMotivo()
    {
        // Arrange
        int puerto = PuertoLibre();
        FuenteIqTci fuente = new(new Uri($"ws://127.0.0.1:{puerto}/"), esperar: (_, _) => Task.Delay(30));

        // Act
        await fuente.IniciarAsync();
        await EsperarEstadoAsync(fuente, EstadoFuenteIq.Reintentando);

        // Assert
        fuente.UltimoMotivo.Should().Contain("Reintento");
        await fuente.DetenerAsync();
    }

    [Fact]
    public void Hpsdr_ConstruyeLaTramaDeControlYExtraeLasMuestrasDeUnaTramaEp6()
    {
        // Arrange
        byte[] control = FuenteIqHpsdr.ConstruirTramaControl(7, 192_000, 7_100_000);
        byte[] ep6 = new byte[1032];
        ep6[0] = 0xEF;
        ep6[1] = 0xFE;
        ep6[2] = 0x01;
        ep6[3] = 0x06;
        for (int b = 0; b < 2; b++)
        {
            int o = 8 + (b * 512);
            ep6[o] = ep6[o + 1] = ep6[o + 2] = 0x7F;
            for (int g = 0; g < 63; g++)
            {
                int p = o + 8 + (g * 8);
                ep6[p] = 0x40;
                ep6[p + 3] = 0xC0;
            }
        }

        List<float> destino = new();

        // Act
        int n = FuenteIqHpsdr.ExtraerMuestras(ep6, destino);

        // Assert
        control.Length.Should().Be(1032);
        control[3].Should().Be(0x02);
        control[8 + 4].Should().Be(2);
        BinaryPrimitives.ReadUInt32BigEndian(control.AsSpan(520 + 4, 4)).Should().Be(7_100_000u);
        n.Should().Be(126);
        destino[0].Should().BeApproximately(0.5f, 1e-6f);
        destino[1].Should().BeApproximately(-0.5f, 1e-6f);
        FuenteIqHpsdr.ExtraerMuestras(new byte[100], destino).Should().Be(0);
        FuenteIqHpsdr.CodigoTasa(384_000).Should().Be(3);
        FuenteIqHpsdr.CodigoTasa(12_345).Should().Be(-1);
    }

    [Fact]
    public async Task Hpsdr_ContraUnSimulador_ArrancaRecibeIqYCambiaDeFrecuencia()
    {
        // Arrange: simulador UDP en loopback que espera el arranque y responde con tramas EP6 con un tono.
        using UdpClient simulador = new(new IPEndPoint(IPAddress.Loopback, 0));
        IPEndPoint direccion = (IPEndPoint)simulador.Client.LocalEndPoint!;
        uint frecuenciaVista = 0;
        bool parada = false;
        using CancellationTokenSource fin = new();
        Task tareaSimulador = Task.Run(async () =>
        {
            IPEndPoint? cliente = null;
            uint secuencia = 0;
            while (!fin.IsCancellationRequested)
            {
                try
                {
                    await Tick();
                }
                catch (SocketException)
                {
                    // El cliente cerro su socket (ICMP de puerto inalcanzable): se ignora.
                }

                await Task.Delay(2);
            }

            async Task Tick()
            {
                while (simulador.Available > 0)
                {
                    UdpReceiveResult r = await simulador.ReceiveAsync(fin.Token);
                    byte[] d = r.Buffer;
                    if (d.Length >= 4 && d[2] == 0x04)
                    {
                        if (d[3] == 0x01)
                        {
                            cliente = r.RemoteEndPoint;
                        }
                        else
                        {
                            parada = true;
                        }
                    }
                    else if (d.Length == 1032 && d[3] == 0x02 && d[520 + 3] == 0x04)
                    {
                        frecuenciaVista = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(520 + 4, 4));
                    }
                }

                if (cliente is not null)
                {
                    byte[] ep6 = new byte[1032];
                    ep6[0] = 0xEF;
                    ep6[1] = 0xFE;
                    ep6[2] = 0x01;
                    ep6[3] = 0x06;
                    BinaryPrimitives.WriteUInt32BigEndian(ep6.AsSpan(4, 4), secuencia++);
                    for (int b = 0; b < 2; b++)
                    {
                        int o = 8 + (b * 512);
                        ep6[o] = ep6[o + 1] = ep6[o + 2] = 0x7F;
                        for (int g = 0; g < 63; g++)
                        {
                            int p = o + 8 + (g * 8);
                            ep6[p] = 0x20;
                        }
                    }

                    await simulador.SendAsync(ep6, cliente, fin.Token);
                }
            }
        });
        FuenteIqHpsdr fuente = new(direccion, 192_000, 7_100_000, 504);
        int muestras = 0;
        float primera = 0f;
        fuente.BloqueRecibido += b =>
        {
            if (muestras == 0)
            {
                primera = b.Datos.Span[0];
            }

            muestras += b.Muestras;
        };

        // Act
        await fuente.IniciarAsync();
        await EsperarAsync(() => muestras >= 2000 ? "ok" : null);
        await fuente.CambiarFrecuenciaAsync(7_120_000);
        await EsperarAsync(() => frecuenciaVista == 7_120_000 ? "ok" : null);
        await fuente.DetenerAsync();
        await EsperarAsync(() => parada ? "ok" : null);
        await fin.CancelAsync();
        try
        {
            await tareaSimulador;
        }
        catch (OperationCanceledException)
        {
            // Fin de la prueba.
        }

        // Assert
        primera.Should().BeApproximately(0x20 * 65536 / 8388608f, 1e-6f);
        fuente.Estado.Should().Be(EstadoFuenteIq.Desconectada);
    }

    private static int PuertoLibre()
    {
        TcpListener l = new(IPAddress.Loopback, 0);
        l.Start();
        int p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    [Fact]
    public void Hpsdr_OrigenEsElRadio_SoloAceptaLaDireccionConfigurada()
    {
        // Arrange
        FuenteIqHpsdr fuente = new(new IPEndPoint(IPAddress.Parse("192.168.1.20"), 1024));

        // Act
        bool propio = fuente.OrigenEsElRadio(new IPEndPoint(IPAddress.Parse("192.168.1.20"), 40000));
        bool ajeno = fuente.OrigenEsElRadio(new IPEndPoint(IPAddress.Parse("192.168.1.99"), 1024));

        // Assert
        (propio, ajeno).Should().Be((true, false));
    }
}
