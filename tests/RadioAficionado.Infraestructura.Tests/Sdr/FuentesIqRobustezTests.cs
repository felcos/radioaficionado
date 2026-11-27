using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using FluentAssertions;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>
/// Regresiones de la auditoria de codigo 2026-11-26 (M-7): un suscriptor roto no mata el bucle de lectura, una excepcion inesperada
/// se reintenta, dos arranques seguidos no duplican el bucle y TCI no acepta mensajes sin tope.
/// </summary>
public sealed class FuentesIqRobustezTests
{
    /// <summary>Flujo que no entrega nada y espera a que se cancele (una fuente viva y silenciosa).</summary>
    private sealed class FlujoSilencioso : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static async Task EsperarAsync(Func<bool> condicion, int milisegundos = 8000)
    {
        DateTime limite = DateTime.UtcNow.AddMilliseconds(milisegundos);
        while (DateTime.UtcNow < limite)
        {
            if (condicion())
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("La condicion no se cumplio a tiempo.");
    }

    private static int PuertoLibre()
    {
        TcpListener l = new(IPAddress.Loopback, 0);
        l.Start();
        int puerto = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return puerto;
    }

    [Fact]
    public async Task Flujo_UnSuscriptorLanzaUnaExcepcion_NoMataElBucleNiPrivaAlRestoDeSuscriptores()
    {
        // Arrange: tres bloques de 16384 muestras complejas (CU8).
        FuenteIqFlujo fuente = new(
            "prueba",
            _ => Task.FromResult<Stream>(new MemoryStream(new byte[2 * 16384 * 3])),
            FormatoMuestraIq.Cu8,
            2_048_000,
            145_000_000,
            esperar: (_, ct) => Task.Delay(Timeout.Infinite, ct));
        int recibidosPorElBueno = 0;
        fuente.BloqueRecibido += _ => throw new NullReferenceException("suscriptor roto");
        fuente.BloqueRecibido += _ => recibidosPorElBueno++;

        // Act
        await fuente.IniciarAsync();
        await EsperarAsync(() => Volatile.Read(ref recibidosPorElBueno) >= 3);

        // Assert
        recibidosPorElBueno.Should().Be(3);
        fuente.ErroresDeSuscriptores.Should().Be(3);
        fuente.Estado.Should().NotBe(EstadoFuenteIq.Error);
        await fuente.DetenerAsync();
    }

    [Fact]
    public async Task Flujo_ConUnaExcepcionInesperadaDeLaSesion_ReintentaEnVezDeMorir()
    {
        // Arrange: NullReferenceException (antes fuera del filtro) en los dos primeros intentos y datos al tercero.
        int intentos = 0;
        FuenteIqFlujo fuente = new(
            "prueba",
            _ =>
            {
                intentos++;
                if (intentos <= 2)
                {
                    throw new NullReferenceException("fallo inesperado");
                }

                return Task.FromResult<Stream>(new MemoryStream(new byte[2 * 16384 * 2]));
            },
            FormatoMuestraIq.Cu8,
            2_048_000,
            145_000_000,
            esperar: (_, _) => Task.CompletedTask);
        int bloques = 0;
        fuente.BloqueRecibido += _ => bloques++;

        // Act
        await fuente.IniciarAsync();
        await EsperarAsync(() => Volatile.Read(ref bloques) >= 2);
        await fuente.DetenerAsync();

        // Assert
        fuente.EsperasAplicadas.Count.Should().BeGreaterThanOrEqualTo(2);
        bloques.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task Iniciar_DosVecesSeguidasEnParalelo_ArrancaUnSoloBucle()
    {
        // Arrange
        int aperturas = 0;
        FuenteIqFlujo fuente = new(
            "prueba",
            _ =>
            {
                Interlocked.Increment(ref aperturas);
                return Task.FromResult<Stream>(new FlujoSilencioso());
            },
            FormatoMuestraIq.Cu8,
            2_048_000,
            145_000_000,
            esperar: (_, _) => Task.CompletedTask);

        // Act
        await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => fuente.IniciarAsync())));
        await EsperarAsync(() => Volatile.Read(ref aperturas) >= 1);
        await Task.Delay(200);

        // Assert
        aperturas.Should().Be(1);
        await fuente.DetenerAsync();
        fuente.Estado.Should().Be(EstadoFuenteIq.Desconectada);
    }

    [Fact]
    public async Task Detener_YVolverAIniciar_ArrancaUnBucleNuevo()
    {
        // Arrange
        int aperturas = 0;
        FuenteIqFlujo fuente = new(
            "prueba",
            _ =>
            {
                Interlocked.Increment(ref aperturas);
                return Task.FromResult<Stream>(new FlujoSilencioso());
            },
            FormatoMuestraIq.Cu8,
            2_048_000,
            145_000_000,
            esperar: (_, _) => Task.CompletedTask);
        await fuente.IniciarAsync();
        await EsperarAsync(() => Volatile.Read(ref aperturas) >= 1);
        await fuente.DetenerAsync();

        // Act
        await fuente.IniciarAsync();
        await EsperarAsync(() => Volatile.Read(ref aperturas) >= 2);

        // Assert
        aperturas.Should().Be(2);
        await fuente.DetenerAsync();
    }

    [Fact]
    public async Task Tci_ConUnMensajeQueNuncaTerminaYSuperaElTope_CortaLaSesionYReintenta()
    {
        // Arrange: servidor TCI hostil que manda fragmentos sin marcar nunca el fin del mensaje.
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

        Task servidor = Task.Run(async () =>
        {
            HttpListenerContext ctx = await http.GetContextAsync();
            HttpListenerWebSocketContext wsctx = await ctx.AcceptWebSocketAsync(null);
            WebSocket ws = wsctx.WebSocket;
            byte[] fragmento = new byte[64 * 1024];
            try
            {
                for (int i = 0; i < (FuenteIqTci.MaximoMensajeBytes / fragmento.Length) + 8 && ws.State == WebSocketState.Open; i++)
                {
                    await ws.SendAsync(fragmento, WebSocketMessageType.Binary, false, CancellationToken.None);
                }
            }
            catch (WebSocketException)
            {
                // El cliente corto la conexion: es lo esperado.
            }
        });
        FuenteIqTci fuente = new(new Uri($"ws://localhost:{puerto}/"), 0, 192_000, 7_100_000, esperar: (_, _) => Task.Delay(30));

        // Act
        await fuente.IniciarAsync();
        await EsperarAsync(() => fuente.UltimoMotivo?.Contains("MiB", StringComparison.Ordinal) == true);

        // Assert
        fuente.UltimoMotivo.Should().Contain("MiB").And.Contain("Reintento");
        await fuente.DetenerAsync();
        http.Stop();
        await Task.WhenAny(servidor, Task.Delay(1000));
    }
}
