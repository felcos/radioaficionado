using NAudio.Wave;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Nativo.Audio;

/// <summary>
/// Salida de audio local del SDR con NAudio: un <see cref="BufferedWaveProvider"/> mono de 32 bits float alimenta al dispositivo de
/// reproduccion por defecto. La latencia se acota descartando audio antiguo (200 ms como maximo de cola). Se abre al recibir el primer
/// audio y no antes (no toca el dispositivo hasta que hay un receptor que escuchar).
/// </summary>
public sealed class SalidaAudioSdrNAudio : ISalidaAudioSdr
{
    private const double SegundosMaximosDeCola = 0.2;

    private readonly object _bloqueo = new();
    private WaveOutEvent? _salida;
    private BufferedWaveProvider? _cola;
    private int _tasaHz;
    private bool _descartado;

    /// <inheritdoc />
    public bool EstaActiva => _salida is not null;

    /// <inheritdoc />
    public void Reproducir(ReadOnlySpan<float> muestras, int tasaHz)
    {
        if (muestras.IsEmpty || _descartado)
        {
            return;
        }

        lock (_bloqueo)
        {
            if (_salida is null || _tasaHz != tasaHz)
            {
                AbrirInterno(tasaHz);
            }

            BufferedWaveProvider cola = _cola!;
            int maximo = (int)(tasaHz * SegundosMaximosDeCola * 4);
            if (cola.BufferedBytes + (muestras.Length * 4) > maximo)
            {
                cola.ClearBuffer();
            }

            byte[] bytes = new byte[muestras.Length * 4];
            Buffer.BlockCopy(muestras.ToArray(), 0, bytes, 0, bytes.Length);
            cola.AddSamples(bytes, 0, bytes.Length);
        }
    }

    /// <inheritdoc />
    public void Detener()
    {
        lock (_bloqueo)
        {
            _salida?.Stop();
            _salida?.Dispose();
            _salida = null;
            _cola = null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _descartado = true;
        Detener();
    }

    private void AbrirInterno(int tasaHz)
    {
        _salida?.Dispose();
        _tasaHz = tasaHz;
        _cola = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(tasaHz, 1))
        {
            DiscardOnBufferOverflow = true,
            BufferDuration = TimeSpan.FromSeconds(1)
        };
        _salida = new WaveOutEvent { DesiredLatency = 100 };
        _salida.Init(_cola);
        _salida.Play();
    }
}
