using System.Collections.Concurrent;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Demo;

/// <summary>
/// Fuente de audio simulada: no necesita dispositivos. El servicio de la demo le entrega el audio sintetizado del escenario
/// (<see cref="Publicar"/>) y los consumidores (waterfall, decodificadores) lo reciben como si viniera de una tarjeta de sonido.
/// El audio de transmision va a un sumidero propio: nunca llega a un dispositivo real.
/// </summary>
public sealed class PipelineAudioSimulado : IAudioPipeline
{
    /// <summary>Id del unico dispositivo simulado.</summary>
    public const string IdDispositivo = "demo:audio";

    /// <summary>Tamano de los bloques que se entregan a los consumidores (0,1 s a 12 000 Hz).</summary>
    public const int MuestrasPorBloque = 1200;

    private readonly ConcurrentDictionary<Guid, Action<MuestraAudio>> _consumidores = new();
    private readonly TimeProvider _reloj;
    private volatile bool _activo;
    private int _tasa = 12000;
    private long _muestrasTransmitidas;
    private double _fraccionPerdidas;

    /// <summary>Crea la fuente simulada.</summary>
    /// <param name="reloj">Reloj para las marcas de tiempo.</param>
    public PipelineAudioSimulado(TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Se dispara cuando la aplicacion "transmite" audio (queda en el sumidero).</summary>
    public event EventHandler<ReadOnlyMemory<short>>? AudioTransmitido;

    /// <inheritdoc />
    public bool EstaActivo => _activo;

    /// <inheritdoc />
    public int TasaDeMuestreoHz => _tasa;

    /// <summary>Total de muestras enviadas al sumidero de transmision.</summary>
    public long MuestrasTransmitidas => Interlocked.Read(ref _muestrasTransmitidas);

    /// <summary>Fraccion (0 a 1) de bloques que se pierden para simular un audio con huecos (fallo de escenario).</summary>
    public double FraccionPerdidas
    {
        get => _fraccionPerdidas;
        set => _fraccionPerdidas = Math.Clamp(value, 0.0, 1.0);
    }

    /// <inheritdoc />
    public Task IniciarCapturaAsync(string dispositivoId, int tasaDeMuestreoHz = 12000, CancellationToken ct = default)
    {
        // El identificador se ignora: nunca se abre un dispositivo real.
        _tasa = tasaDeMuestreoHz > 0 ? tasaDeMuestreoHz : 12000;
        _activo = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DetenerCapturaAsync(CancellationToken ct = default)
    {
        _activo = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Guid Suscribir(Action<MuestraAudio> consumidor)
    {
        ArgumentNullException.ThrowIfNull(consumidor);
        Guid id = Guid.NewGuid();
        _consumidores[id] = consumidor;
        return id;
    }

    /// <inheritdoc />
    public void Desuscribir(Guid suscripcionId) => _consumidores.TryRemove(suscripcionId, out _);

    /// <inheritdoc />
    public Task<IReadOnlyList<DispositivoAudio>> ObtenerDispositivosAsync(CancellationToken ct = default)
    {
        IReadOnlyList<DispositivoAudio> lista = new[] { new DispositivoAudio(IdDispositivo, "Audio simulado (demo)", true, true) };
        return Task.FromResult(lista);
    }

    /// <inheritdoc />
    public Task TransmitirAudioAsync(ReadOnlyMemory<short> datos, CancellationToken ct = default)
    {
        Interlocked.Add(ref _muestrasTransmitidas, datos.Length);
        AudioTransmitido?.Invoke(this, datos);
        return Task.CompletedTask;
    }

    /// <summary>Entrega audio a los consumidores en bloques de 0,1 s (como una captura real).</summary>
    /// <param name="muestras">Muestras PCM de 16 bits a la tasa del pipeline.</param>
    /// <param name="semillaPerdidas">Semilla para decidir de forma determinista que bloques se pierden.</param>
    /// <returns>Numero de bloques entregados (los perdidos no cuentan).</returns>
    public int Publicar(ReadOnlyMemory<short> muestras, long semillaPerdidas = 0)
    {
        if (!_activo || _consumidores.IsEmpty)
        {
            return 0;
        }

        int entregados = 0;
        int bloque = 0;
        for (int inicio = 0; inicio < muestras.Length; inicio += MuestrasPorBloque, bloque++)
        {
            if (_fraccionPerdidas > 0 && PerdidoDeterminista(semillaPerdidas, bloque) < _fraccionPerdidas)
            {
                continue;
            }

            int longitud = Math.Min(MuestrasPorBloque, muestras.Length - inicio);
            MuestraAudio muestra = new(muestras.Slice(inicio, longitud), _tasa, _reloj.GetUtcNow());
            foreach (Action<MuestraAudio> consumidor in _consumidores.Values)
            {
                try
                {
                    consumidor(muestra);
                }
                catch (Exception)
                {
                    // Un consumidor que falla no debe tumbar la fuente ni a los demas.
                }
            }

            entregados++;
        }

        return entregados;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        _activo = false;
        _consumidores.Clear();
        return ValueTask.CompletedTask;
    }

    private static double PerdidoDeterminista(long semilla, int bloque)
    {
        ulong z = unchecked((ulong)((semilla * 31) + bloque) + 0x9E3779B97F4A7C15UL);
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        z ^= z >> 31;
        return (z >> 11) * (1.0 / (1UL << 53));
    }
}
