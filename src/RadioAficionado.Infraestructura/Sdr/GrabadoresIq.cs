using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>Calculo del espacio que ocupa una grabacion y comprobacion previa del disco.</summary>
public static class EstimadorEspacioGrabacion
{
    /// <summary>Margen minimo de disco libre que se respeta (1 GB).</summary>
    public const long MinimoLibreBytes = 1L * 1024 * 1024 * 1024;

    /// <summary>Estima el espacio por hora y si el disco alcanza para una hora.</summary>
    /// <param name="tasaHz">Tasa de muestreo IQ.</param>
    /// <param name="bytesPorMuestraCompleja">Bytes por muestra compleja (8 en cf32, 4 en cs16).</param>
    /// <param name="bytesLibres">Bytes libres del disco de destino.</param>
    /// <param name="minimoLibre">Minimo de seguridad que debe quedar libre.</param>
    /// <returns>Estimacion.</returns>
    public static EstimacionEspacioGrabacion Estimar(double tasaHz, int bytesPorMuestraCompleja, long bytesLibres, long minimoLibre = MinimoLibreBytes)
    {
        long porHora = (long)(tasaHz * bytesPorMuestraCompleja * 3600.0);
        double horas = porHora > 0 ? bytesLibres / (double)porHora : double.PositiveInfinity;
        bool alcanza = bytesLibres - minimoLibre >= porHora;
        return new EstimacionEspacioGrabacion(porHora, bytesLibres, alcanza, horas);
    }

    /// <summary>Bytes libres de la unidad que contiene la ruta (0 si no se puede saber).</summary>
    /// <param name="ruta">Ruta de un archivo o carpeta.</param>
    /// <returns>Bytes libres.</returns>
    public static long LibresEn(string ruta)
    {
        try
        {
            string? raiz = Path.GetPathRoot(Path.GetFullPath(ruta));
            return string.IsNullOrWhiteSpace(raiz) ? 0 : new DriveInfo(raiz).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}

/// <summary>Base de los grabadores de IQ: cuota de disco con parada automatica y cierre integro.</summary>
public abstract class GrabadorIqBase : IGrabadorIq
{
    private readonly object _bloqueo = new();
    private readonly Func<string, long> _espacioLibre;
    private readonly long _minimoLibre;
    private long _bytesDesdeComprobacion;

    /// <summary>Flujo de datos abierto (null si no se graba).</summary>
    protected FileStream? Flujo { get; private set; }

    /// <summary>Metadatos de la grabacion en curso.</summary>
    protected MetadatosGrabacionIq? Metadatos { get; private set; }

    /// <summary>Ruta del archivo de datos.</summary>
    protected string RutaDatos { get; private set; } = string.Empty;

    /// <inheritdoc />
    public bool Grabando => Flujo is not null;

    /// <inheritdoc />
    public long Muestras { get; private set; }

    /// <inheritdoc />
    public string? MotivoParada { get; private set; }

    /// <summary>Crea el grabador.</summary>
    /// <param name="espacioLibre">Funcion que da los bytes libres de la ruta (null = disco real).</param>
    /// <param name="minimoLibreBytes">Minimo de disco libre; por debajo se detiene sola (1 GB por defecto).</param>
    protected GrabadorIqBase(Func<string, long>? espacioLibre = null, long minimoLibreBytes = EstimadorEspacioGrabacion.MinimoLibreBytes)
    {
        _espacioLibre = espacioLibre ?? EstimadorEspacioGrabacion.LibresEn;
        _minimoLibre = minimoLibreBytes;
    }

    /// <summary>Extension y ruta final del archivo de datos para una ruta base.</summary>
    /// <param name="rutaBase">Ruta base.</param>
    /// <returns>Ruta de datos.</returns>
    protected abstract string RutaDeDatos(string rutaBase);

    /// <summary>Bytes por muestra compleja que se escriben.</summary>
    protected abstract int BytesPorMuestra { get; }

    /// <summary>Se llama al abrir el archivo (escribe cabeceras y metadatos).</summary>
    protected abstract void AlAbrir();

    /// <summary>Tamano maximo del archivo de datos en bytes (por defecto sin limite).</summary>
    protected virtual long LimiteBytesArchivo => long.MaxValue;

    /// <summary>Convierte y escribe un bloque.</summary>
    /// <param name="bloque">Bloque.</param>
    protected abstract void EscribirBloque(BloqueIq bloque);

    /// <summary>Se llama al cerrar (completa cabeceras y metadatos).</summary>
    protected abstract void AlCerrar();

    /// <summary>Notifica un cambio de frecuencia central durante la grabacion.</summary>
    /// <param name="frecuenciaHz">Nueva frecuencia.</param>
    protected virtual void AlCambiarFrecuencia(double frecuenciaHz)
    {
    }

    /// <summary>Frecuencia central del ultimo bloque escrito.</summary>
    protected double UltimaFrecuenciaHz { get; private set; }

    /// <inheritdoc />
    public void Iniciar(string ruta, MetadatosGrabacionIq metadatos)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        ArgumentNullException.ThrowIfNull(metadatos);
        lock (_bloqueo)
        {
            if (Flujo is not null)
            {
                throw new InvalidOperationException("Ya hay una grabacion en curso.");
            }

            RutaDatos = RutaDeDatos(ruta);
            string? carpeta = Path.GetDirectoryName(Path.GetFullPath(RutaDatos));
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            long libres = _espacioLibre(RutaDatos);
            if (libres > 0 && libres < _minimoLibre)
            {
                throw new IOException($"Disco casi lleno: quedan {libres / (1024 * 1024)} MB y el minimo es {_minimoLibre / (1024 * 1024)} MB.");
            }

            Metadatos = metadatos;
            UltimaFrecuenciaHz = metadatos.FrecuenciaCentralHz;
            Muestras = 0;
            MotivoParada = null;
            _bytesDesdeComprobacion = 0;
            Flujo = new FileStream(RutaDatos, FileMode.Create, FileAccess.ReadWrite, FileShare.Read, 1 << 16);
            try
            {
                AlAbrir();
            }
            catch
            {
                // Si la apertura falla (cabecera, metadatos) no se deja el archivo bloqueado ni el grabador "ocupado".
                Flujo.Dispose();
                Flujo = null;
                throw;
            }
        }
    }

    /// <inheritdoc />
    public void Escribir(BloqueIq bloque)
    {
        lock (_bloqueo)
        {
            if (Flujo is null)
            {
                return;
            }

            if (Math.Abs(bloque.FrecuenciaCentralHz - UltimaFrecuenciaHz) > 0.5)
            {
                AlCambiarFrecuencia(bloque.FrecuenciaCentralHz);
                UltimaFrecuenciaHz = bloque.FrecuenciaCentralHz;
            }

            if (Flujo.Length + ((long)bloque.Muestras * BytesPorMuestra) > LimiteBytesArchivo)
            {
                CerrarInterno("Limite de tamano del archivo alcanzado (2 GB): grabacion detenida y archivo cerrado.");
                return;
            }

            try
            {
                EscribirBloque(bloque);
            }
            catch (IOException ex)
            {
                CerrarInterno($"Error de escritura: {ex.Message}");
                return;
            }

            Muestras += bloque.Muestras;
            _bytesDesdeComprobacion += (long)bloque.Muestras * BytesPorMuestra;
            if (_bytesDesdeComprobacion >= 4L * 1024 * 1024)
            {
                _bytesDesdeComprobacion = 0;
                long libres = _espacioLibre(RutaDatos);
                if (libres > 0 && libres < _minimoLibre)
                {
                    CerrarInterno($"Disco casi lleno (menos de {_minimoLibre / (1024 * 1024)} MB libres): grabacion detenida y archivo cerrado.");
                }
            }
        }
    }

    /// <inheritdoc />
    public ResultadoGrabacionIq Detener()
    {
        lock (_bloqueo)
        {
            if (Flujo is not null)
            {
                CerrarInterno(null);
            }

            return new ResultadoGrabacionIq(RutaDatos, Muestras, MotivoParada);
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Detener();
        return ValueTask.CompletedTask;
    }

    private void CerrarInterno(string? motivo)
    {
        MotivoParada = motivo;
        try
        {
            AlCerrar();
        }
        finally
        {
            Flujo?.Dispose();
            Flujo = null;
        }
    }
}

/// <summary>
/// Grabador de IQ en SigMF (formato abierto): <c>.sigmf-data</c> con cf32 little endian y <c>.sigmf-meta</c> con frecuencia, tasa, hora
/// y segmentos si la frecuencia cambia durante la grabacion. El archivo de datos es valido en todo momento (sin cabecera que completar).
/// </summary>
public sealed class GrabadorIqSigMf : GrabadorIqBase
{
    private readonly List<(long Inicio, double Frecuencia, DateTimeOffset Hora)> _segmentos = new();
    private byte[] _buffer = new byte[1 << 16];
    private string _rutaMeta = string.Empty;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el grabador.</summary>
    /// <param name="espacioLibre">Funcion de espacio libre (null = disco real).</param>
    /// <param name="minimoLibreBytes">Minimo libre en bytes.</param>
    /// <param name="reloj">Reloj inyectable (por defecto el del sistema); permite tests con reloj fijo.</param>
    public GrabadorIqSigMf(Func<string, long>? espacioLibre = null, long minimoLibreBytes = EstimadorEspacioGrabacion.MinimoLibreBytes, TimeProvider? reloj = null)
        : base(espacioLibre, minimoLibreBytes)
    {
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    protected override int BytesPorMuestra => 8;

    /// <inheritdoc />
    protected override string RutaDeDatos(string rutaBase)
    {
        string sinExtension = rutaBase.EndsWith(".sigmf-data", StringComparison.OrdinalIgnoreCase) ? rutaBase[..^11] : rutaBase;
        _rutaMeta = sinExtension + ".sigmf-meta";
        return sinExtension + ".sigmf-data";
    }

    /// <inheritdoc />
    protected override void AlAbrir()
    {
        _segmentos.Clear();
        _segmentos.Add((0, Metadatos!.FrecuenciaCentralHz, Metadatos.Inicio));
        EscribirMeta();
    }

    /// <inheritdoc />
    protected override void AlCambiarFrecuencia(double frecuenciaHz)
        => _segmentos.Add((Muestras, frecuenciaHz, _reloj.GetUtcNow()));

    /// <inheritdoc />
    protected override void EscribirBloque(BloqueIq bloque)
    {
        ReadOnlySpan<float> datos = bloque.Datos.Span;
        int bytes = datos.Length * 4;
        if (_buffer.Length < bytes)
        {
            _buffer = new byte[bytes];
        }

        for (int i = 0; i < datos.Length; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(_buffer.AsSpan(4 * i, 4), datos[i]);
        }

        Flujo!.Write(_buffer, 0, bytes);
    }

    /// <inheritdoc />
    protected override void AlCerrar()
    {
        Flujo?.Flush();
        EscribirMeta();
    }

    private void EscribirMeta()
    {
        MetadatosGrabacionIq m = Metadatos!;
        List<object> capturas = _segmentos
            .Select(s => (object)new Dictionary<string, object>
            {
                ["core:sample_start"] = s.Inicio,
                ["core:frequency"] = s.Frecuencia,
                ["core:datetime"] = s.Hora.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)
            })
            .ToList();
        Dictionary<string, object> global = new()
        {
            ["core:datatype"] = "cf32_le",
            ["core:sample_rate"] = m.TasaHz,
            ["core:version"] = "1.0.0",
            ["core:recorder"] = "RadioAficionado"
        };
        if (!string.IsNullOrWhiteSpace(m.Descripcion))
        {
            global["core:description"] = m.Descripcion;
        }

        if (!string.IsNullOrWhiteSpace(m.Fuente))
        {
            global["core:hw"] = m.Fuente;
        }

        Dictionary<string, object> meta = new()
        {
            ["global"] = global,
            ["captures"] = capturas,
            ["annotations"] = Array.Empty<object>()
        };
        File.WriteAllText(_rutaMeta, JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
    }
}

/// <summary>
/// Grabador de IQ en WAV de dos canales (I y Q) con fragmento <c>auxi</c> (hora de inicio y frecuencia central) como usan otros programas
/// de SDR. Por defecto PCM de 16 bits; <c>esFlotante</c> da float de 32 bits sin perdida. Las cabeceras se completan al cerrar.
/// </summary>
public sealed class GrabadorIqWav : GrabadorIqBase
{
    private readonly bool _esFlotante;
    private readonly long _limiteBytes;
    private byte[] _buffer = new byte[1 << 16];

    /// <summary>Crea el grabador.</summary>
    /// <param name="esFlotante">True para float32; false para PCM de 16 bits.</param>
    /// <param name="espacioLibre">Funcion de espacio libre (null = disco real).</param>
    /// <param name="minimoLibreBytes">Minimo libre en bytes.</param>
    /// <param name="limiteBytes">Tamano maximo del WAV (por defecto 2 GB, limite de las cabeceras RIFF de 32 bits).</param>
    public GrabadorIqWav(bool esFlotante = false, Func<string, long>? espacioLibre = null, long minimoLibreBytes = EstimadorEspacioGrabacion.MinimoLibreBytes, long limiteBytes = int.MaxValue)
        : base(espacioLibre, minimoLibreBytes)
    {
        _esFlotante = esFlotante;
        _limiteBytes = Math.Min(limiteBytes, int.MaxValue);
    }

    /// <inheritdoc />
    protected override long LimiteBytesArchivo => _limiteBytes;

    /// <inheritdoc />
    protected override int BytesPorMuestra => _esFlotante ? 8 : 4;

    /// <inheritdoc />
    protected override string RutaDeDatos(string rutaBase)
        => rutaBase.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? rutaBase : rutaBase + ".wav";

    /// <inheritdoc />
    protected override void AlAbrir()
    {
        MetadatosGrabacionIq m = Metadatos!;
        using MemoryStream ms = new();
        using BinaryWriter w = new(ms, Encoding.ASCII);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(0);
        w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt "));
        w.Write(16);
        w.Write((short)(_esFlotante ? 3 : 1));
        w.Write((short)2);
        w.Write((int)Math.Round(m.TasaHz));
        int bytesMuestra = _esFlotante ? 8 : 4;
        w.Write((int)Math.Round(m.TasaHz) * bytesMuestra);
        w.Write((short)bytesMuestra);
        w.Write((short)(_esFlotante ? 32 : 16));
        w.Write(Encoding.ASCII.GetBytes("auxi"));
        w.Write(164);
        EscribirSystemTime(w, m.Inicio.UtcDateTime);
        EscribirSystemTime(w, m.Inicio.UtcDateTime);
        w.Write((uint)Math.Round(m.FrecuenciaCentralHz));
        w.Write(0u);
        w.Write(0u);
        w.Write(0u);
        w.Write(0);
        w.Write(0);
        w.Write(0);
        w.Write(0);
        w.Write(0);
        w.Write(new byte[96]);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(0);
        w.Flush();
        Flujo!.Write(ms.ToArray());
    }

    /// <inheritdoc />
    protected override void EscribirBloque(BloqueIq bloque)
    {
        ReadOnlySpan<float> datos = bloque.Datos.Span;
        int tamanoValor = _esFlotante ? 4 : 2;
        int bytes = datos.Length * tamanoValor;
        if (_buffer.Length < bytes)
        {
            _buffer = new byte[bytes];
        }

        for (int i = 0; i < datos.Length; i++)
        {
            if (_esFlotante)
            {
                BinaryPrimitives.WriteSingleLittleEndian(_buffer.AsSpan(4 * i, 4), datos[i]);
            }
            else
            {
                short v = (short)Math.Clamp((int)Math.Round(datos[i] * 32767.0), short.MinValue, short.MaxValue);
                BinaryPrimitives.WriteInt16LittleEndian(_buffer.AsSpan(2 * i, 2), v);
            }
        }

        Flujo!.Write(_buffer, 0, bytes);
    }

    /// <inheritdoc />
    protected override void AlCerrar()
    {
        FileStream f = Flujo!;
        long total = f.Length;
        f.Flush();
        byte[] cuatro = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(cuatro, (int)Math.Min(int.MaxValue, total - 8));
        f.Position = 4;
        f.Write(cuatro);
        long inicioDatos = total - (Muestras * BytesPorMuestra);
        BinaryPrimitives.WriteInt32LittleEndian(cuatro, (int)Math.Min(int.MaxValue, Muestras * BytesPorMuestra));
        f.Position = inicioDatos - 4;
        f.Write(cuatro);
        f.Flush();
    }

    private static void EscribirSystemTime(BinaryWriter w, DateTime t)
    {
        w.Write((short)t.Year);
        w.Write((short)t.Month);
        w.Write((short)t.DayOfWeek);
        w.Write((short)t.Day);
        w.Write((short)t.Hour);
        w.Write((short)t.Minute);
        w.Write((short)t.Second);
        w.Write((short)t.Millisecond);
    }
}

/// <summary>Grabador de audio demodulado: WAV mono de 16 bits con cierre integro.</summary>
public sealed class GrabadorAudioDemodulado : IAsyncDisposable
{
    private readonly object _bloqueo = new();
    private FileStream? _flujo;
    private long _muestras;

    /// <summary>True si esta grabando.</summary>
    public bool Grabando => _flujo is not null;

    /// <summary>Muestras escritas.</summary>
    public long Muestras => _muestras;

    /// <summary>Empieza a grabar.</summary>
    /// <param name="ruta">Ruta del WAV.</param>
    /// <param name="tasaHz">Tasa del audio.</param>
    public void Iniciar(string ruta, int tasaHz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        lock (_bloqueo)
        {
            if (_flujo is not null)
            {
                // Un segundo Iniciar sin Detener cierra antes el anterior (no se filtra el flujo).
                DetenerInterno();
            }

            string? carpeta = Path.GetDirectoryName(Path.GetFullPath(ruta));
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            FileStream flujo = new(ruta, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
            try
            {
                using BinaryWriter w = new(flujo, Encoding.ASCII, true);
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(0);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(tasaHz);
                w.Write(tasaHz * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(0);
            }
            catch
            {
                flujo.Dispose();
                throw;
            }

            _flujo = flujo;
            _muestras = 0;
        }
    }

    /// <summary>Escribe audio float [-1, 1].</summary>
    /// <param name="audio">Muestras.</param>
    public void Escribir(ReadOnlySpan<float> audio)
    {
        lock (_bloqueo)
        {
            if (_flujo is null)
            {
                return;
            }

            if (36 + ((_muestras + audio.Length) * 2) > int.MaxValue)
            {
                // Limite de 2 GB de la cabecera RIFF: se cierra con cabecera valida en vez de dejar un WAV truncado.
                DetenerInterno();
                return;
            }

            byte[] bytes = new byte[audio.Length * 2];
            for (int i = 0; i < audio.Length; i++)
            {
                short v = (short)Math.Clamp((int)Math.Round(audio[i] * 32767.0), short.MinValue, short.MaxValue);
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2 * i, 2), v);
            }

            _flujo.Write(bytes);
            _muestras += audio.Length;
        }
    }

    /// <summary>Cierra completando la cabecera.</summary>
    /// <returns>Muestras guardadas.</returns>
    public long Detener()
    {
        lock (_bloqueo)
        {
            return DetenerInterno();
        }
    }

    private long DetenerInterno()
    {
        if (_flujo is null)
        {
            return _muestras;
        }

        byte[] cuatro = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(cuatro, (int)(36 + (_muestras * 2)));
        _flujo.Position = 4;
        _flujo.Write(cuatro);
        BinaryPrimitives.WriteInt32LittleEndian(cuatro, (int)(_muestras * 2));
        _flujo.Position = 40;
        _flujo.Write(cuatro);
        _flujo.Dispose();
        _flujo = null;
        return _muestras;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Detener();
        return ValueTask.CompletedTask;
    }
}
