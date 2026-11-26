using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace RadioAficionado.Servicio.Interoperabilidad;

/// <summary>
/// Graba el trafico UDP (entrante y saliente) a un fichero de texto para pruebas y demostraciones sin radio. Formato: una linea
/// JSON por datagrama (<c>{"t":ms,"d":"in","r":"127.0.0.1:2237","b":"base64"}</c>) tras una cabecera con el formato y la version.
/// Los ficheros se guardan siempre en la carpeta de grabaciones del usuario; el nombre se sanea.
/// </summary>
public sealed class GrabadorUdp : IDisposable
{
    /// <summary>Extension de los ficheros de grabacion.</summary>
    public const string Extension = ".rudp";

    /// <summary>Tamano maximo de una grabacion (proteccion de disco).</summary>
    public const long MaximoBytes = 50L * 1024 * 1024;

    private static readonly JsonSerializerOptions _opciones = new() { WriteIndented = false };
    private readonly MonitorUdp _monitor;
    private readonly TimeProvider _reloj;
    private readonly string _carpeta;
    private readonly object _candado = new();
    private StreamWriter? _escritor;
    private DateTimeOffset _inicio;
    private long _bytes;

    /// <summary>Crea el grabador.</summary>
    /// <param name="monitor">Monitor del que se toman los datagramas.</param>
    /// <param name="carpeta">Carpeta de grabaciones; null para la carpeta por defecto del usuario.</param>
    /// <param name="reloj">Reloj.</param>
    public GrabadorUdp(MonitorUdp monitor, string? carpeta = null, TimeProvider? reloj = null)
    {
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _reloj = reloj ?? TimeProvider.System;
        _carpeta = carpeta ?? CarpetaPorDefecto();
        _monitor.EntradaRegistrada += AlRegistrar;
    }

    /// <summary>Carpeta de grabaciones.</summary>
    public string Carpeta => _carpeta;

    /// <summary>Indica si se esta grabando.</summary>
    public bool Grabando
    {
        get
        {
            lock (_candado)
            {
                return _escritor is not null;
            }
        }
    }

    /// <summary>Nombre del fichero que se esta grabando.</summary>
    public string? NombreActual { get; private set; }

    /// <summary>Datagramas grabados en la sesion actual.</summary>
    public int Registros { get; private set; }

    /// <summary>Carpeta por defecto: %APPDATA%/RadioAficionado/grabaciones-udp.</summary>
    public static string CarpetaPorDefecto()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado", "grabaciones-udp");
    }

    /// <summary>Convierte un nombre escrito por el usuario en un nombre de fichero seguro (sin rutas ni caracteres especiales).</summary>
    /// <param name="nombre">Nombre pedido.</param>
    public static string SanearNombre(string? nombre)
    {
        string baseNombre = Path.GetFileNameWithoutExtension(nombre ?? string.Empty);
        StringBuilder sb = new();
        foreach (char c in baseNombre)
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                sb.Append(c);
            }
        }

        string limpio = sb.ToString();
        if (limpio.Length == 0)
        {
            limpio = "grabacion";
        }

        return (limpio.Length > 60 ? limpio[..60] : limpio) + Extension;
    }

    /// <summary>Ruta completa de una grabacion de la carpeta a partir de su nombre.</summary>
    /// <param name="nombre">Nombre del fichero.</param>
    public string RutaDe(string nombre)
    {
        return Path.Combine(_carpeta, SanearNombre(nombre));
    }

    /// <summary>Empieza a grabar.</summary>
    /// <param name="nombre">Nombre del fichero (se sanea).</param>
    /// <returns>Nombre final del fichero.</returns>
    public string Iniciar(string? nombre)
    {
        lock (_candado)
        {
            if (_escritor is not null)
            {
                throw new InvalidOperationException("Ya se esta grabando.");
            }

            Directory.CreateDirectory(_carpeta);
            string final = SanearNombre(nombre);
            _escritor = new StreamWriter(Path.Combine(_carpeta, final), append: false, new UTF8Encoding(false));
            _inicio = _reloj.GetUtcNow();
            _bytes = 0;
            Registros = 0;
            NombreActual = final;
            _escritor.WriteLine(JsonSerializer.Serialize(new { formato = "rudp", version = 1, inicio = _inicio.ToString("O", CultureInfo.InvariantCulture) }, _opciones));
            _escritor.Flush();
            return final;
        }
    }

    /// <summary>Detiene la grabacion.</summary>
    public void Detener()
    {
        lock (_candado)
        {
            _escritor?.Dispose();
            _escritor = null;
        }
    }

    /// <summary>Lista las grabaciones de la carpeta (nombre, tamano y fecha).</summary>
    public IReadOnlyList<(string Nombre, long Bytes, DateTimeOffset Fecha)> Listar()
    {
        if (!Directory.Exists(_carpeta))
        {
            return Array.Empty<(string, long, DateTimeOffset)>();
        }

        return new DirectoryInfo(_carpeta).GetFiles("*" + Extension)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(200)
            .Select(f => (f.Name, f.Length, new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero)))
            .ToList();
    }

    private void AlRegistrar(object? emisor, EntradaMonitorUdp entrada)
    {
        if (entrada.Datos is null || entrada.Direccion is not ("in" or "out"))
        {
            return;
        }

        lock (_candado)
        {
            if (_escritor is null)
            {
                return;
            }

            string linea = JsonSerializer.Serialize(
                new
                {
                    t = (long)(entrada.Hora - _inicio).TotalMilliseconds,
                    d = entrada.Direccion,
                    r = entrada.Remoto,
                    b = Convert.ToBase64String(entrada.Datos)
                },
                _opciones);

            _bytes += linea.Length + 2;
            if (_bytes > MaximoBytes)
            {
                _escritor.Dispose();
                _escritor = null;
                return;
            }

            _escritor.WriteLine(linea);
            _escritor.Flush();
            Registros++;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _monitor.EntradaRegistrada -= AlRegistrar;
        Detener();
    }
}

/// <summary>Una linea de una grabacion ya validada.</summary>
/// <param name="Milisegundos">Tiempo relativo desde el inicio de la grabacion.</param>
/// <param name="Direccion">"in" o "out".</param>
/// <param name="Remoto">Origen o destino.</param>
/// <param name="Datos">Bytes del datagrama.</param>
public sealed record DatagramaGrabado(long Milisegundos, string Direccion, IPEndPoint Remoto, byte[] Datos);

/// <summary>Resultado de leer una grabacion.</summary>
/// <param name="Correcta">El fichero es valido.</param>
/// <param name="Error">Motivo (con la linea) si no es valido.</param>
/// <param name="Datagramas">Datagramas leidos.</param>
public sealed record ResultadoLecturaGrabacion(bool Correcta, string? Error, IReadOnlyList<DatagramaGrabado> Datagramas);

/// <summary>
/// Reproduce una grabacion de trafico UDP: los mensajes entrantes llegan al roster, al mapa y al logbook con sus tiempos
/// relativos originales (ajustables con un factor de velocidad). Primero valida todo el fichero: si esta danado no se altera
/// ningun dato.
/// </summary>
public sealed class ReproductorUdp
{
    private readonly ReceptorUdpWsjtx _receptor;
    private readonly MonitorUdp _monitor;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly object _candado = new();
    private CancellationTokenSource? _actual;

    /// <summary>Crea el reproductor.</summary>
    /// <param name="receptor">Receptor por el que se inyectan los datagramas.</param>
    /// <param name="monitor">Monitor.</param>
    /// <param name="esperar">Espera entre mensajes (se inyecta para probar sin esperar).</param>
    public ReproductorUdp(ReceptorUdpWsjtx receptor, MonitorUdp monitor, Func<TimeSpan, CancellationToken, Task>? esperar = null)
    {
        _receptor = receptor ?? throw new ArgumentNullException(nameof(receptor));
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _esperar = esperar ?? ((intervalo, ct) => Task.Delay(intervalo, ct));
    }

    /// <summary>Indica si hay una reproduccion en curso.</summary>
    public bool Reproduciendo
    {
        get
        {
            lock (_candado)
            {
                return _actual is not null;
            }
        }
    }

    /// <summary>Lee y valida un fichero de grabacion sin efectos.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <param name="ct">Cancelacion.</param>
    public static async Task<ResultadoLecturaGrabacion> LeerAsync(string ruta, CancellationToken ct)
    {
        if (!File.Exists(ruta))
        {
            return new ResultadoLecturaGrabacion(false, "no se encuentra la grabacion", Array.Empty<DatagramaGrabado>());
        }

        FileInfo info = new(ruta);
        if (info.Length > GrabadorUdp.MaximoBytes + 4096)
        {
            return new ResultadoLecturaGrabacion(false, "la grabacion es demasiado grande", Array.Empty<DatagramaGrabado>());
        }

        List<DatagramaGrabado> lista = new();
        string[] lineas = await File.ReadAllLinesAsync(ruta, ct).ConfigureAwait(false);
        if (lineas.Length == 0)
        {
            return new ResultadoLecturaGrabacion(false, "la grabacion esta vacia", lista);
        }

        try
        {
            using (JsonDocument cabecera = JsonDocument.Parse(lineas[0]))
            {
                if (cabecera.RootElement.GetProperty("formato").GetString() != "rudp" || cabecera.RootElement.GetProperty("version").GetInt32() != 1)
                {
                    return new ResultadoLecturaGrabacion(false, "linea 1: formato o version no soportados", lista);
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return new ResultadoLecturaGrabacion(false, "linea 1: cabecera no valida", lista);
        }

        long anterior = -1;
        for (int i = 1; i < lineas.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lineas[i]))
            {
                continue;
            }

            if (lineas[i].Length > 100_000)
            {
                return new ResultadoLecturaGrabacion(false, $"linea {i + 1}: demasiado larga", lista);
            }

            try
            {
                using JsonDocument documento = JsonDocument.Parse(lineas[i]);
                JsonElement raiz = documento.RootElement;
                long milisegundos = raiz.GetProperty("t").GetInt64();
                string direccion = raiz.GetProperty("d").GetString() ?? string.Empty;
                string remoto = raiz.GetProperty("r").GetString() ?? string.Empty;
                byte[] datos = Convert.FromBase64String(raiz.GetProperty("b").GetString() ?? string.Empty);

                if (milisegundos < 0 || milisegundos < anterior || direccion is not ("in" or "out") || datos.Length > 65_507)
                {
                    return new ResultadoLecturaGrabacion(false, $"linea {i + 1}: valores no validos", lista);
                }

                if (!IPEndPoint.TryParse(remoto, out IPEndPoint? punto))
                {
                    punto = new IPEndPoint(IPAddress.Loopback, 0);
                }

                anterior = milisegundos;
                lista.Add(new DatagramaGrabado(milisegundos, direccion, punto, datos));
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                return new ResultadoLecturaGrabacion(false, $"linea {i + 1}: no se pudo interpretar", lista);
            }
        }

        return new ResultadoLecturaGrabacion(true, null, lista);
    }

    /// <summary>Reproduce una grabacion.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <param name="velocidad">Factor de velocidad (0,1 a 100; 1 = tiempos originales).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la lectura y numero de mensajes reproducidos.</returns>
    public async Task<(ResultadoLecturaGrabacion Lectura, int Reproducidos)> ReproducirAsync(string ruta, double velocidad, CancellationToken ct)
    {
        ResultadoLecturaGrabacion lectura = await LeerAsync(ruta, ct).ConfigureAwait(false);
        if (!lectura.Correcta)
        {
            _monitor.Registrar("info", "grabacion", string.Empty, 0, "grabacion no reproducida: " + lectura.Error);
            return (lectura, 0);
        }

        CancellationTokenSource propia = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (_candado)
        {
            if (_actual is not null)
            {
                propia.Dispose();
                throw new InvalidOperationException("Ya hay una reproduccion en curso.");
            }

            _actual = propia;
        }

        double factor = Math.Clamp(velocidad, 0.1, 100);
        int reproducidos = 0;
        long previo = 0;
        try
        {
            _monitor.Registrar("info", "grabacion", string.Empty, 0, $"reproduccion iniciada ({lectura.Datagramas.Count} datagramas, velocidad x{factor.ToString("0.#", CultureInfo.InvariantCulture)})");
            foreach (DatagramaGrabado d in lectura.Datagramas.Where(d => d.Direccion == "in"))
            {
                propia.Token.ThrowIfCancellationRequested();
                long hueco = Math.Min(30_000, d.Milisegundos - previo);
                if (hueco > 0)
                {
                    await _esperar(TimeSpan.FromMilliseconds(hueco / factor), propia.Token).ConfigureAwait(false);
                }

                previo = d.Milisegundos;
                await _receptor.ProcesarGrabadoAsync(d.Datos, d.Remoto, propia.Token).ConfigureAwait(false);
                reproducidos++;
            }

            _monitor.Registrar("info", "grabacion", string.Empty, 0, $"reproduccion terminada ({reproducidos} mensajes)");
        }
        catch (OperationCanceledException)
        {
            _monitor.Registrar("info", "grabacion", string.Empty, 0, $"reproduccion detenida ({reproducidos} mensajes)");
        }
        finally
        {
            lock (_candado)
            {
                _actual = null;
            }

            propia.Dispose();
        }

        return (lectura, reproducidos);
    }

    /// <summary>Detiene la reproduccion en curso.</summary>
    public void Detener()
    {
        lock (_candado)
        {
            _actual?.Cancel();
        }
    }
}
