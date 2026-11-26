namespace RadioAficionado.Dominio.Sdr;

/// <summary>
/// Salida de audio local para el audio demodulado de los receptores virtuales (altavoz del equipo). La implementacion con NAudio vive en
/// <c>Nativo.Audio</c>; en el Servicio el audio sale por el navegador del propietario.
/// </summary>
public interface ISalidaAudioSdr : IDisposable
{
    /// <summary>True si hay un dispositivo de salida abierto.</summary>
    bool EstaActiva { get; }

    /// <summary>Reproduce audio mono en float [-1, 1]. Si el dispositivo se atrasa mas de lo debido se descarta lo antiguo (nunca se acumula latencia).</summary>
    /// <param name="muestras">Muestras.</param>
    /// <param name="tasaHz">Tasa de las muestras.</param>
    void Reproducir(ReadOnlySpan<float> muestras, int tasaHz);

    /// <summary>Detiene la reproduccion y libera el dispositivo.</summary>
    void Detener();
}
