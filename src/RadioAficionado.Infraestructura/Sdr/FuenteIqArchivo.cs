using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>Ritmo de entrega de una fuente de archivo.</summary>
public enum RitmoReproduccionIq
{
    /// <summary>Solo entrega cuando se llama a <see cref="FuenteIqArchivo.EmitirSiguienteBloque"/> (pruebas deterministas).</summary>
    Manual = 0,

    /// <summary>Al ritmo real de la grabacion (por la tasa de muestreo).</summary>
    TiempoReal = 1
}

/// <summary>
/// Fuente IQ que reproduce una grabacion (SigMF o WAV de dos canales) como si fuese un receptor real: se puede pausar, avanzar y volver
/// atras. Si el archivo esta incompleto o danado se reproduce hasta donde es valido y se indica en <see cref="ArchivoIncompleto"/>.
/// </summary>
/// <remarks>
/// Cómo se usa: <see cref="Abrir"/> con la ruta (<c>.sigmf-meta</c>, <c>.sigmf-data</c> o <c>.wav</c>) y luego <see cref="IniciarAsync"/>.
/// La reproduccion de una grabacion da el mismo espectro y las mismas decodificaciones que en directo (los bloques son identicos).
/// </remarks>
public sealed class FuenteIqArchivo : IFuenteIqReproducible
{
    private readonly object _bloqueo = new();
    private readonly RitmoReproduccionIq _ritmo;
    private readonly TimeProvider _reloj;
    private readonly int _muestrasPorBloque;
    private readonly double _velocidad;
    private readonly bool _bucle;
    private readonly List<(long Inicio, double Frecuencia)> _capturas = new();
    private FileStream? _flujo;
    private long _inicioDatosBytes;
    private long _totalMuestras;
    private int _bytesPorMuestra;
    private FormatoMuestraIq _formato;
    private bool _wavEntero16;
    private bool _wavEntero32;
    private long _indice;
    private long _secuencia;
    private CancellationTokenSource? _cancelacion;
    private Task? _tarea;
    private volatile bool _pausada;
    private byte[] _bytes = Array.Empty<byte>();
    private float[] _floats = Array.Empty<float>();

    /// <inheritdoc />
    public string Nombre { get; private set; } = "Archivo de grabacion";

    /// <inheritdoc />
    public EstadoFuenteIq Estado { get; private set; } = EstadoFuenteIq.Desconectada;

    /// <inheritdoc />
    public string? UltimoMotivo { get; private set; }

    /// <inheritdoc />
    public double TasaHz { get; private set; }

    /// <inheritdoc />
    public double FrecuenciaCentralHz => FrecuenciaEn(_indice);

    /// <inheritdoc />
    public bool AdmiteCambiarFrecuencia => false;

    /// <inheritdoc />
    public TimeSpan Duracion => TasaHz > 0 ? TimeSpan.FromSeconds(_totalMuestras / TasaHz) : TimeSpan.Zero;

    /// <inheritdoc />
    public TimeSpan Posicion => TasaHz > 0 ? TimeSpan.FromSeconds(_indice / TasaHz) : TimeSpan.Zero;

    /// <inheritdoc />
    public bool ArchivoIncompleto { get; private set; }

    /// <inheritdoc />
    public event Action<BloqueIq>? BloqueRecibido;

    /// <inheritdoc />
    public event Action<CambioEstadoFuenteIq>? EstadoCambiado;

    /// <summary>Crea la fuente.</summary>
    /// <param name="ritmo">Ritmo de entrega.</param>
    /// <param name="muestrasPorBloque">Muestras por bloque.</param>
    /// <param name="velocidad">Factor de velocidad en tiempo real (1 = ritmo real).</param>
    /// <param name="bucle">True para reiniciar al llegar al final.</param>
    /// <param name="reloj">Reloj inyectable (por defecto el del sistema); permite tests con reloj fijo.</param>
    public FuenteIqArchivo(RitmoReproduccionIq ritmo = RitmoReproduccionIq.TiempoReal, int muestrasPorBloque = 8192, double velocidad = 1.0, bool bucle = false, TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _ritmo = ritmo;
        _muestrasPorBloque = muestrasPorBloque;
        _velocidad = velocidad > 0 ? velocidad : 1.0;
        _bucle = bucle;
    }

    /// <summary>Abre el archivo y lee sus metadatos (no empieza a entregar).</summary>
    /// <param name="ruta">Ruta del <c>.sigmf-meta</c>, del <c>.sigmf-data</c> o del <c>.wav</c>.</param>
    /// <exception cref="InvalidDataException">Si el archivo no es una grabacion valida (se indica el motivo).</exception>
    public void Abrir(string ruta)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        if (!File.Exists(ruta))
        {
            throw new FileNotFoundException("No existe el archivo de grabacion.", ruta);
        }

        lock (_bloqueo)
        {
            _flujo?.Dispose();
            _capturas.Clear();
            ArchivoIncompleto = false;
            _indice = 0;
            Nombre = $"Archivo: {Path.GetFileName(ruta)}";
            string extension = Path.GetExtension(ruta).ToLowerInvariant();
            if (extension is ".sigmf-meta" or ".sigmf-data")
            {
                AbrirSigMf(ruta[..ruta.LastIndexOf('.')]);
            }
            else if (extension == ".wav")
            {
                AbrirWav(ruta);
            }
            else
            {
                throw new InvalidDataException($"Formato no reconocido: {extension}. Se admiten .sigmf-meta, .sigmf-data y .wav.");
            }

            _bytes = new byte[_muestrasPorBloque * _bytesPorMuestra];
            _floats = new float[2 * _muestrasPorBloque];
        }
    }

    /// <inheritdoc />
    public Task IniciarAsync(CancellationToken ct = default)
    {
        if (_flujo is null)
        {
            Cambiar(EstadoFuenteIq.Error, "No se abrio ningun archivo.");
            return Task.CompletedTask;
        }

        Cambiar(EstadoFuenteIq.Activa, null);
        if (_ritmo == RitmoReproduccionIq.TiempoReal && _tarea is null)
        {
            _cancelacion = new CancellationTokenSource();
            CancellationToken token = _cancelacion.Token;
            _tarea = Task.Factory.StartNew(() => Bucle(token), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task DetenerAsync(CancellationToken ct = default)
    {
        CancellationTokenSource? cancelacion = _cancelacion;
        Task? tarea = _tarea;
        _cancelacion = null;
        _tarea = null;
        if (cancelacion is not null)
        {
            await cancelacion.CancelAsync().ConfigureAwait(false);
        }

        if (tarea is not null)
        {
            try
            {
                await tarea.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Parada normal.
            }
        }

        cancelacion?.Dispose();
        Cambiar(EstadoFuenteIq.Desconectada, null);
    }

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CambiarGananciaAsync(double gananciaDb, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public void Pausar()
    {
        _pausada = true;
        Cambiar(EstadoFuenteIq.Pausada, null);
    }

    /// <inheritdoc />
    public void Reanudar()
    {
        _pausada = false;
        Cambiar(EstadoFuenteIq.Activa, null);
    }

    /// <inheritdoc />
    public void Saltar(TimeSpan posicion)
    {
        lock (_bloqueo)
        {
            long destino = (long)(posicion.TotalSeconds * TasaHz);
            _indice = Math.Clamp(destino, 0, _totalMuestras);
        }
    }

    /// <summary>Emite el siguiente bloque (lo usa el bucle de tiempo real y las pruebas deterministas).</summary>
    /// <returns>False si se llego al final.</returns>
    public bool EmitirSiguienteBloque()
    {
        BloqueIq bloque;
        lock (_bloqueo)
        {
            if (_flujo is null || _indice >= _totalMuestras)
            {
                if (_bucle && _flujo is not null && _totalMuestras > 0)
                {
                    _indice = 0;
                }
                else
                {
                    return false;
                }
            }

            long restantes = _totalMuestras - _indice;
            int n = (int)Math.Min(_muestrasPorBloque, restantes);
            double fc = FrecuenciaEn(_indice);
            long siguienteCaptura = _capturas.Where(c => c.Inicio > _indice).Select(c => c.Inicio).DefaultIfEmpty(long.MaxValue).Min();
            if (siguienteCaptura - _indice < n)
            {
                n = (int)(siguienteCaptura - _indice);
            }

            _flujo.Position = _inicioDatosBytes + (_indice * _bytesPorMuestra);
            int leidos = _flujo.Read(_bytes, 0, n * _bytesPorMuestra);
            int muestrasLeidas = leidos / _bytesPorMuestra;
            if (muestrasLeidas < n)
            {
                // Archivo mas corto de lo que decian sus metadatos: se reproduce hasta donde es valido.
                ArchivoIncompleto = true;
                _totalMuestras = _indice + muestrasLeidas;
                if (muestrasLeidas == 0)
                {
                    return false;
                }
            }

            Convertir(muestrasLeidas);
            bloque = new BloqueIq(_floats.AsMemory(0, 2 * muestrasLeidas), fc, TasaHz, _secuencia++, _reloj.GetUtcNow());
            _indice += muestrasLeidas;
        }

        BloqueRecibido?.Invoke(bloque);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await DetenerAsync().ConfigureAwait(false);
        lock (_bloqueo)
        {
            _flujo?.Dispose();
            _flujo = null;
        }
    }

    private double FrecuenciaEn(long indice)
    {
        double f = 0.0;
        foreach ((long inicio, double frecuencia) in _capturas)
        {
            if (inicio <= indice)
            {
                f = frecuencia;
            }
        }

        return f;
    }

    private void Convertir(int muestras)
    {
        int valores = 2 * muestras;
        if (_wavEntero16)
        {
            for (int i = 0; i < valores; i++)
            {
                _floats[i] = BinaryPrimitives.ReadInt16LittleEndian(_bytes.AsSpan(2 * i, 2)) / 32768f;
            }
        }
        else if (_wavEntero32)
        {
            for (int i = 0; i < valores; i++)
            {
                _floats[i] = BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(4 * i, 4)) / 2147483648f;
            }
        }
        else
        {
            ConversorMuestrasIq.Convertir(_bytes.AsSpan(0, valores * ConversorMuestrasIq.BytesPorComponente(_formato)), _formato, _floats);
        }
    }

    private void Bucle(CancellationToken ct)
    {
        System.Diagnostics.Stopwatch reloj = System.Diagnostics.Stopwatch.StartNew();
        double emitidoS = 0.0;
        double pausadoS = 0.0;
        while (!ct.IsCancellationRequested)
        {
            if (_pausada)
            {
                Thread.Sleep(10);
                pausadoS = reloj.Elapsed.TotalSeconds - (emitidoS / _velocidad);
                continue;
            }

            double debido = (emitidoS / _velocidad) + pausadoS;
            double espera = debido - reloj.Elapsed.TotalSeconds;
            if (espera > 0.001)
            {
                Thread.Sleep(TimeSpan.FromSeconds(Math.Min(espera, 0.05)));
                continue;
            }

            long antes = _indice;
            if (!EmitirSiguienteBloque())
            {
                Cambiar(EstadoFuenteIq.Finalizada, ArchivoIncompleto ? "El archivo estaba incompleto: se reprodujo hasta donde era valido." : null);
                return;
            }

            // Tras un salto, el reloj se recalcula para no emitir de golpe.
            emitidoS += (_indice - antes) / Math.Max(TasaHz, 1.0);
        }
    }

    private void Cambiar(EstadoFuenteIq estado, string? motivo)
    {
        Estado = estado;
        UltimoMotivo = motivo;
        EstadoCambiado?.Invoke(new CambioEstadoFuenteIq(estado, motivo));
    }

    private void AbrirSigMf(string rutaBase)
    {
        string meta = rutaBase + ".sigmf-meta";
        string datos = rutaBase + ".sigmf-data";
        if (!File.Exists(meta) || !File.Exists(datos))
        {
            throw new InvalidDataException("SigMF necesita los dos archivos: .sigmf-meta y .sigmf-data en la misma carpeta.");
        }

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(meta));
        if (!doc.RootElement.TryGetProperty("global", out JsonElement global))
        {
            throw new InvalidDataException("El archivo .sigmf-meta no tiene la seccion global.");
        }

        string tipo = global.TryGetProperty("core:datatype", out JsonElement t) ? t.GetString() ?? string.Empty : string.Empty;
        _formato = tipo switch
        {
            "cf32_le" => FormatoMuestraIq.Cf32,
            "ci16_le" => FormatoMuestraIq.Cs16,
            "ci8" => FormatoMuestraIq.Cs8,
            "cu8" => FormatoMuestraIq.Cu8,
            _ => throw new InvalidDataException($"Tipo de dato SigMF no admitido: '{tipo}'. Se admiten cf32_le, ci16_le, ci8 y cu8.")
        };
        TasaHz = global.TryGetProperty("core:sample_rate", out JsonElement sr) ? sr.GetDouble() : throw new InvalidDataException("Falta core:sample_rate.");
        if (doc.RootElement.TryGetProperty("captures", out JsonElement capturas))
        {
            foreach (JsonElement c in capturas.EnumerateArray())
            {
                long inicio = c.TryGetProperty("core:sample_start", out JsonElement ss) ? ss.GetInt64() : 0;
                double frecuencia = c.TryGetProperty("core:frequency", out JsonElement fr) ? fr.GetDouble() : 0.0;
                _capturas.Add((inicio, frecuencia));
            }
        }

        if (_capturas.Count == 0)
        {
            _capturas.Add((0, 0.0));
        }

        _bytesPorMuestra = 2 * ConversorMuestrasIq.BytesPorComponente(_formato);
        _flujo = new FileStream(datos, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        _inicioDatosBytes = 0;
        _totalMuestras = _flujo.Length / _bytesPorMuestra;
        if (_flujo.Length % _bytesPorMuestra != 0)
        {
            ArchivoIncompleto = true;
        }
    }

    private void AbrirWav(string ruta)
    {
        _flujo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using BinaryReader r = new(_flujo, Encoding.ASCII, true);
        if (_flujo.Length < 44 || Encoding.ASCII.GetString(r.ReadBytes(4)) != "RIFF")
        {
            throw new InvalidDataException("El archivo no es un WAV valido (falta la cabecera RIFF).");
        }

        r.ReadInt32();
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "WAVE")
        {
            throw new InvalidDataException("El archivo no es un WAV valido (falta WAVE).");
        }

        short formato = 0;
        short canales = 0;
        int bits = 0;
        double frecuencia = 0.0;
        bool tieneDatos = false;
        while (_flujo.Position + 8 <= _flujo.Length)
        {
            string id = Encoding.ASCII.GetString(r.ReadBytes(4));
            long tamano = r.ReadUInt32();
            long inicio = _flujo.Position;
            if (id == "fmt ")
            {
                formato = r.ReadInt16();
                canales = r.ReadInt16();
                TasaHz = r.ReadInt32();
                r.ReadInt32();
                r.ReadInt16();
                bits = r.ReadInt16();
            }
            else if (id == "auxi" && tamano >= 36)
            {
                _flujo.Position = inicio + 32;
                frecuencia = r.ReadUInt32();
            }
            else if (id == "data")
            {
                _inicioDatosBytes = inicio;
                long restante = _flujo.Length - inicio;
                if (tamano == 0 || tamano > restante)
                {
                    ArchivoIncompleto = true;
                    tamano = restante;
                }

                _bytesPorMuestra = canales * (bits / 8);
                _totalMuestras = tamano / Math.Max(_bytesPorMuestra, 1);
                tieneDatos = true;
                break;
            }

            _flujo.Position = inicio + tamano + (tamano & 1);
        }

        if (!tieneDatos || canales != 2)
        {
            throw new InvalidDataException("El WAV debe tener dos canales (I y Q) y un fragmento de datos.");
        }

        (_formato, _wavEntero16, _wavEntero32) = (formato, bits) switch
        {
            (3, 32) => (FormatoMuestraIq.Cf32, false, false),
            (1, 16) => (FormatoMuestraIq.Cs16, true, false),
            (1, 32) => (FormatoMuestraIq.Cf32, false, true),
            (1, 8) => (FormatoMuestraIq.Cu8, false, false),
            _ => throw new InvalidDataException($"Formato de WAV no admitido (etiqueta {formato}, {bits} bits).")
        };
        _capturas.Add((0, frecuencia));
    }
}
