using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>
/// Fuente IQ que lee muestras en bruto de un flujo (TCP, salida de un proceso, un archivo crudo). Reintenta con espera creciente si el
/// flujo se corta. Base de <see cref="FuenteIqRtlTcp"/> y <see cref="FuenteIqProcesoExterno"/>.
/// </summary>
public class FuenteIqFlujo : FuenteIqConReintentos
{
    private readonly Func<CancellationToken, Task<Stream>>? _abrir;
    private readonly FormatoMuestraIq _formato;
    private readonly int _muestrasPorBloque;
    private Stream? _actual;
    private CancellationTokenSource? _reapertura;

    /// <summary>Crea la fuente.</summary>
    /// <param name="nombre">Nombre legible.</param>
    /// <param name="abrir">Abre el flujo (conecta, lanza el proceso...).</param>
    /// <param name="formato">Formato de las muestras.</param>
    /// <param name="tasaHz">Tasa de muestreo.</param>
    /// <param name="frecuenciaHz">Frecuencia central.</param>
    /// <param name="muestrasPorBloque">Muestras complejas por bloque.</param>
    /// <param name="esperar">Funcion de espera (null = Task.Delay).</param>
    /// <param name="esperaInicial">Primera espera.</param>
    /// <param name="esperaMaxima">Tope de la espera.</param>
    public FuenteIqFlujo(string nombre, Func<CancellationToken, Task<Stream>>? abrir, FormatoMuestraIq formato, double tasaHz, double frecuenciaHz, int muestrasPorBloque = 16384, Func<TimeSpan, CancellationToken, Task>? esperar = null, TimeSpan? esperaInicial = null, TimeSpan? esperaMaxima = null)
        : base(nombre, tasaHz, frecuenciaHz, esperar, esperaInicial, esperaMaxima)
    {
        _abrir = abrir;
        _formato = formato;
        _muestrasPorBloque = muestrasPorBloque;
    }

    /// <summary>Flujo abierto ahora (null si no hay sesion).</summary>
    protected Stream? FlujoActual => _actual;

    /// <summary>Cierra el flujo actual para que se reabra enseguida (por ejemplo tras cambiar los argumentos de un proceso).</summary>
    protected void ForzarReapertura()
    {
        try
        {
            _reapertura?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // La sesion ya termino.
        }
    }

    /// <summary>Abre el flujo de la sesion (conecta, lanza el proceso...). Por defecto usa la funcion pasada al constructor.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Flujo abierto.</returns>
    protected virtual Task<Stream> AbrirFlujoAsync(CancellationToken ct)
        => _abrir is null ? throw new InvalidOperationException("La fuente no tiene como abrir el flujo.") : _abrir(ct);

    /// <summary>Se llama tras abrir el flujo (enviar comandos iniciales).</summary>
    /// <param name="flujo">Flujo abierto.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    protected virtual Task AlAbrirAsync(Stream flujo, CancellationToken ct) => Task.CompletedTask;

    /// <inheritdoc />
    protected override async Task SesionAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (!await UnaAperturaAsync(ct).ConfigureAwait(false))
            {
                return;
            }
        }
    }

    /// <summary>Abre y lee un flujo. Devuelve true si hay que reabrir de inmediato (reapertura pedida) y false si termino.</summary>
    private async Task<bool> UnaAperturaAsync(CancellationToken ct)
    {
        using CancellationTokenSource reapertura = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _reapertura = reapertura;
        await using Stream flujo = await AbrirFlujoAsync(reapertura.Token).ConfigureAwait(false);
        _actual = flujo;
        try
        {
            await AlAbrirAsync(flujo, reapertura.Token).ConfigureAwait(false);
            int bytesPorMuestra = 2 * ConversorMuestrasIq.BytesPorComponente(_formato);
            byte[] bytes = new byte[_muestrasPorBloque * bytesPorMuestra];
            float[] floats = new float[2 * _muestrasPorBloque];
            while (!reapertura.IsCancellationRequested)
            {
                int leidos = 0;
                while (leidos < bytes.Length)
                {
                    int n = await flujo.ReadAsync(bytes.AsMemory(leidos), reapertura.Token).ConfigureAwait(false);
                    if (n == 0)
                    {
                        break;
                    }

                    leidos += n;
                }

                int completos = leidos / bytesPorMuestra;
                if (completos > 0)
                {
                    ConversorMuestrasIq.Convertir(bytes.AsSpan(0, completos * bytesPorMuestra), _formato, floats);
                    EmitirBloque(floats.AsMemory(0, 2 * completos));
                }

                if (leidos < bytes.Length)
                {
                    return false;
                }
            }

            return !ct.IsCancellationRequested;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Reapertura pedida: se vuelve a abrir enseguida, sin esperar al reintento largo.
            return true;
        }
        finally
        {
            _actual = null;
            _reapertura = null;
        }
    }
}

/// <summary>
/// Fuente IQ de un servidor <c>rtl_tcp</c> (RTL-SDR por red): cabecera <c>RTL0</c>, comandos de 5 bytes (orden y parametro de 32 bits en
/// big endian) y flujo de muestras de 8 bits sin signo. La aplicacion solo se conecta como cliente: no abre puertos de entrada.
/// </summary>
public sealed class FuenteIqRtlTcp : FuenteIqFlujo
{
    private const byte OrdenFrecuencia = 0x01;
    private const byte OrdenTasa = 0x02;
    private const byte OrdenModoGanancia = 0x03;
    private const byte OrdenGanancia = 0x04;
    private const byte OrdenCorreccionPpm = 0x05;
    private const byte OrdenModoAgc = 0x08;

    private readonly string _host;
    private readonly int _puerto;
    private readonly SemaphoreSlim _escritura = new(1, 1);
    private double _gananciaDb;
    private bool _gananciaAutomatica = true;
    private double _ppm;
    private NetworkStream? _red;

    /// <summary>Tipo de sintonizador anunciado por el servidor (0 si no se ha conectado).</summary>
    public uint TipoSintonizador { get; private set; }

    /// <summary>Numero de pasos de ganancia anunciado por el servidor.</summary>
    public uint PasosGanancia { get; private set; }

    /// <summary>Crea la fuente.</summary>
    /// <param name="host">Servidor rtl_tcp.</param>
    /// <param name="puerto">Puerto (1234 por defecto).</param>
    /// <param name="tasaHz">Tasa de muestreo (2 048 000 por defecto).</param>
    /// <param name="frecuenciaHz">Frecuencia central inicial.</param>
    /// <param name="esperar">Funcion de espera (null = Task.Delay).</param>
    public FuenteIqRtlTcp(string host, int puerto = 1234, double tasaHz = 2_048_000, double frecuenciaHz = 145_000_000, Func<TimeSpan, CancellationToken, Task>? esperar = null)
        : base($"rtl_tcp {host}:{puerto}", null, FormatoMuestraIq.Cu8, tasaHz, frecuenciaHz, 16384, esperar)
    {
        _host = host;
        _puerto = puerto;
    }

    /// <summary>Ajusta la correccion de desvio en partes por millon (se envia al servidor).</summary>
    /// <param name="ppm">Desvio en ppm.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task CambiarCorreccionPpmAsync(double ppm, CancellationToken ct = default)
    {
        _ppm = ppm;
        await EnviarAsync(OrdenCorreccionPpm, (uint)(int)Math.Round(ppm), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task<Stream> AbrirFlujoAsync(CancellationToken ct)
    {
        TcpClient cliente = new() { NoDelay = true };
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(5));
            await cliente.ConnectAsync(_host, _puerto, limite.Token).ConfigureAwait(false);
            NetworkStream red = cliente.GetStream();
            byte[] cabecera = new byte[12];
            int leidos = 0;
            while (leidos < 12)
            {
                int n = await red.ReadAsync(cabecera.AsMemory(leidos, 12 - leidos), limite.Token).ConfigureAwait(false);
                if (n == 0)
                {
                    throw new IOException("El servidor cerro la conexion antes de enviar la cabecera de rtl_tcp.");
                }

                leidos += n;
            }

            if (cabecera[0] != (byte)'R' || cabecera[1] != (byte)'T' || cabecera[2] != (byte)'L' || cabecera[3] != (byte)'0')
            {
                throw new FuenteIqNoRecuperableException($"El puerto {_host}:{_puerto} no responde como rtl_tcp (falta la cabecera RTL0). Compruebe host y puerto.");
            }

            TipoSintonizador = BinaryPrimitives.ReadUInt32BigEndian(cabecera.AsSpan(4, 4));
            PasosGanancia = BinaryPrimitives.ReadUInt32BigEndian(cabecera.AsSpan(8, 4));
            _red = red;
            await EnviarAsync(OrdenTasa, (uint)TasaHz, ct).ConfigureAwait(false);
            await EnviarAsync(OrdenFrecuencia, (uint)FrecuenciaCentralHz, ct).ConfigureAwait(false);
            await EnviarAsync(OrdenModoGanancia, _gananciaAutomatica ? 0u : 1u, ct).ConfigureAwait(false);
            if (!_gananciaAutomatica)
            {
                await EnviarAsync(OrdenGanancia, (uint)(_gananciaDb * 10.0), ct).ConfigureAwait(false);
            }

            await EnviarAsync(OrdenModoAgc, _gananciaAutomatica ? 1u : 0u, ct).ConfigureAwait(false);
            if (Math.Abs(_ppm) > 0.0)
            {
                await EnviarAsync(OrdenCorreccionPpm, (uint)(int)Math.Round(_ppm), ct).ConfigureAwait(false);
            }

            return new FlujoConCliente(red, cliente);
        }
        catch
        {
            cliente.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    protected override Task AplicarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct)
        => EnviarAsync(OrdenFrecuencia, (uint)frecuenciaHz, ct);

    /// <inheritdoc />
    protected override async Task AplicarGananciaAsync(double gananciaDb, CancellationToken ct)
    {
        _gananciaDb = gananciaDb;
        _gananciaAutomatica = false;
        await EnviarAsync(OrdenModoGanancia, 1u, ct).ConfigureAwait(false);
        await EnviarAsync(OrdenGanancia, (uint)(gananciaDb * 10.0), ct).ConfigureAwait(false);
    }

    private async Task EnviarAsync(byte orden, uint parametro, CancellationToken ct)
    {
        NetworkStream? red = _red;
        if (red is null)
        {
            return;
        }

        byte[] comando = new byte[5];
        comando[0] = orden;
        BinaryPrimitives.WriteUInt32BigEndian(comando.AsSpan(1, 4), parametro);
        await _escritura.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await red.WriteAsync(comando, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException)
        {
            // La conexion se cayo: la sesion lo detecta al leer y reintenta.
        }
        finally
        {
            _escritura.Release();
        }
    }

    private sealed class FlujoConCliente(NetworkStream red, TcpClient cliente) : Stream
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

        public override int Read(byte[] buffer, int offset, int count) => red.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => red.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                cliente.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

/// <summary>
/// Fuente IQ por proceso externo opcional (por ejemplo <c>rtl_sdr</c> o <c>rx_sdr</c>) cuya salida estandar son muestras en bruto. El
/// ejecutable es un programa aparte instalado por el usuario (no se distribuye ni se enlaza: sin copiar codigo de terceros). Los cambios de
/// frecuencia relanzan el proceso con los argumentos nuevos.
/// </summary>
public sealed class FuenteIqProcesoExterno : FuenteIqFlujo
{
    private readonly string _ejecutable;
    private readonly string _plantillaArgumentos;
    private double _gananciaDb;
    private Process? _proceso;

    /// <summary>Crea la fuente.</summary>
    /// <param name="ejecutable">Ruta del programa.</param>
    /// <param name="plantillaArgumentos">Argumentos con marcadores <c>{frecuencia}</c>, <c>{tasa}</c> y <c>{ganancia}</c> (por ejemplo <c>-f {frecuencia} -s {tasa} -g {ganancia} -</c>).</param>
    /// <param name="formato">Formato de salida del programa.</param>
    /// <param name="tasaHz">Tasa de muestreo.</param>
    /// <param name="frecuenciaHz">Frecuencia central inicial.</param>
    public FuenteIqProcesoExterno(string ejecutable, string plantillaArgumentos, FormatoMuestraIq formato, double tasaHz, double frecuenciaHz)
        : base($"Proceso externo ({Path.GetFileName(ejecutable)})", null, formato, tasaHz, frecuenciaHz)
    {
        _ejecutable = ejecutable;
        _plantillaArgumentos = plantillaArgumentos;
    }

    /// <summary>Construye los argumentos sustituyendo los marcadores con la cultura invariante.</summary>
    /// <param name="plantilla">Plantilla.</param>
    /// <param name="frecuenciaHz">Frecuencia.</param>
    /// <param name="tasaHz">Tasa.</param>
    /// <param name="gananciaDb">Ganancia.</param>
    /// <returns>Argumentos.</returns>
    public static string ConstruirArgumentos(string plantilla, double frecuenciaHz, double tasaHz, double gananciaDb)
        => plantilla
            .Replace("{frecuencia}", ((long)frecuenciaHz).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{tasa}", ((long)tasaHz).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{ganancia}", gananciaDb.ToString("0.#", CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <inheritdoc />
    protected override Task AplicarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct)
    {
        ReiniciarProceso();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task AplicarGananciaAsync(double gananciaDb, CancellationToken ct)
    {
        _gananciaDb = gananciaDb;
        ReiniciarProceso();
        return Task.CompletedTask;
    }

    private void ReiniciarProceso()
    {
        ForzarReapertura();
    }

    /// <inheritdoc />
    protected override Task<Stream> AbrirFlujoAsync(CancellationToken ct) => Task.FromResult(LanzarProceso(ct));

    private Stream LanzarProceso(CancellationToken ct)
    {
        ProcessStartInfo info = new(_ejecutable, ConstruirArgumentos(_plantillaArgumentos, FrecuenciaCentralHz, TasaHz, _gananciaDb))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        Process proceso = Process.Start(info) ?? throw new FuenteIqNoRecuperableException($"No se pudo lanzar {_ejecutable}. Compruebe la ruta y que el programa esta instalado.");
        RadioAficionado.Compartido.Procesos.ObjetoTrabajoProcesos.Compartido.Asignar(proceso);
        _proceso = proceso;
        ct.Register(() => Matar(proceso));
        return proceso.StandardOutput.BaseStream;
    }

    private static void Matar(Process proceso)
    {
        try
        {
            if (!proceso.HasExited)
            {
                proceso.Kill(true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Ya habia terminado.
        }
    }
}
