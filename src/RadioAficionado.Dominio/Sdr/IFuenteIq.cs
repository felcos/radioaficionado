namespace RadioAficionado.Dominio.Sdr;

/// <summary>
/// Bloque de muestras IQ entrelazadas (I0, Q0, I1, Q1...) en <c>float</c>. Los datos solo son validos durante la llamada del evento: quien
/// los necesite despues debe copiarlos (los buffers se reciclan).
/// </summary>
/// <param name="Datos">Muestras entrelazadas (longitud = 2 x muestras).</param>
/// <param name="FrecuenciaCentralHz">Frecuencia central en Hz con la que se capturo.</param>
/// <param name="TasaHz">Tasa de muestreo IQ en Hz.</param>
/// <param name="Secuencia">Numero de bloque (creciente; un salto indica perdida).</param>
/// <param name="Marca">Marca de tiempo del primer sample.</param>
public readonly record struct BloqueIq(
    ReadOnlyMemory<float> Datos,
    double FrecuenciaCentralHz,
    double TasaHz,
    long Secuencia,
    DateTimeOffset Marca)
{
    /// <summary>Numero de muestras complejas del bloque.</summary>
    public int Muestras => Datos.Length / 2;
}

/// <summary>Cambio de estado de una fuente IQ.</summary>
/// <param name="Estado">Nuevo estado.</param>
/// <param name="Motivo">Causa y accion recomendada cuando es un error o un reintento (null si no aplica).</param>
public sealed record CambioEstadoFuenteIq(EstadoFuenteIq Estado, string? Motivo);

/// <summary>
/// Fuente de senal IQ intercambiable: receptor fisico (SoapySDR, rtl_tcp, proceso externo), TCI, HPSDR, archivo de grabacion o generador
/// sintetico. Entrega bloques por evento; solo recepcion.
/// </summary>
public interface IFuenteIq : IAsyncDisposable
{
    /// <summary>Nombre legible de la fuente.</summary>
    string Nombre { get; }

    /// <summary>Estado actual.</summary>
    EstadoFuenteIq Estado { get; }

    /// <summary>Motivo del ultimo error o reintento (null si no hay).</summary>
    string? UltimoMotivo { get; }

    /// <summary>Tasa de muestreo IQ en Hz.</summary>
    double TasaHz { get; }

    /// <summary>Frecuencia central en Hz.</summary>
    double FrecuenciaCentralHz { get; }

    /// <summary>True si la fuente admite cambiar la frecuencia central.</summary>
    bool AdmiteCambiarFrecuencia { get; }

    /// <summary>Bloque nuevo (llamado desde el hilo de la fuente: no bloquear).</summary>
    event Action<BloqueIq>? BloqueRecibido;

    /// <summary>La fuente cambio de estado.</summary>
    event Action<CambioEstadoFuenteIq>? EstadoCambiado;

    /// <summary>Conecta e inicia la entrega de bloques.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task IniciarAsync(CancellationToken ct = default);

    /// <summary>Detiene la entrega y libera el dispositivo.</summary>
    /// <param name="ct">Cancelacion.</param>
    Task DetenerAsync(CancellationToken ct = default);

    /// <summary>Cambia la frecuencia central (no-op si no se admite).</summary>
    /// <param name="frecuenciaHz">Nueva frecuencia central.</param>
    /// <param name="ct">Cancelacion.</param>
    Task CambiarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct = default);

    /// <summary>Cambia la ganancia en dB (no-op si no se admite).</summary>
    /// <param name="gananciaDb">Ganancia.</param>
    /// <param name="ct">Cancelacion.</param>
    Task CambiarGananciaAsync(double gananciaDb, CancellationToken ct = default);
}

/// <summary>Fuente con control de reproduccion (archivos de grabacion).</summary>
public interface IFuenteIqReproducible : IFuenteIq
{
    /// <summary>Duracion total si se conoce.</summary>
    TimeSpan Duracion { get; }

    /// <summary>Posicion actual.</summary>
    TimeSpan Posicion { get; }

    /// <summary>True si el archivo estaba incompleto o danado (se reproduce hasta donde es valido).</summary>
    bool ArchivoIncompleto { get; }

    /// <summary>Pausa la reproduccion.</summary>
    void Pausar();

    /// <summary>Reanuda la reproduccion.</summary>
    void Reanudar();

    /// <summary>Salta a una posicion (avanzar o retroceder).</summary>
    /// <param name="posicion">Posicion destino.</param>
    void Saltar(TimeSpan posicion);
}
