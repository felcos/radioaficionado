namespace RadioAficionado.Dominio.Sdr;

/// <summary>Formato de las muestras IQ en bruto de un flujo o archivo.</summary>
public enum FormatoMuestraIq
{
    /// <summary>8 bits sin signo (RTL-SDR, rtl_tcp).</summary>
    Cu8 = 0,

    /// <summary>8 bits con signo (HackRF).</summary>
    Cs8 = 1,

    /// <summary>16 bits con signo, little endian.</summary>
    Cs16 = 2,

    /// <summary>Coma flotante de 32 bits, little endian.</summary>
    Cf32 = 3
}

/// <summary>Formato de un archivo de grabacion de senal.</summary>
public enum FormatoArchivoIq
{
    /// <summary>SigMF: datos cf32_le (.sigmf-data) y metadatos JSON (.sigmf-meta).</summary>
    SigMf = 0,

    /// <summary>WAV de dos canales (I y Q) con fragmento <c>auxi</c> de frecuencia y hora (compatibilidad con otros programas).</summary>
    Wav = 1
}

/// <summary>Metadatos de una grabacion de senal.</summary>
/// <param name="FrecuenciaCentralHz">Frecuencia central.</param>
/// <param name="TasaHz">Tasa de muestreo.</param>
/// <param name="Inicio">Hora de inicio (UTC).</param>
/// <param name="Descripcion">Descripcion libre.</param>
/// <param name="Fuente">Nombre de la fuente de origen.</param>
public sealed record MetadatosGrabacionIq(double FrecuenciaCentralHz, double TasaHz, DateTimeOffset Inicio, string? Descripcion = null, string? Fuente = null);

/// <summary>Resultado del cierre de una grabacion.</summary>
/// <param name="Ruta">Ruta del archivo de datos.</param>
/// <param name="Muestras">Muestras complejas guardadas.</param>
/// <param name="MotivoParada">Motivo si se paro sola (disco lleno, limite) o null si la paro el usuario.</param>
public sealed record ResultadoGrabacionIq(string Ruta, long Muestras, string? MotivoParada);

/// <summary>Estimacion de espacio para una grabacion.</summary>
/// <param name="BytesPorHora">Bytes que ocupa una hora de grabacion.</param>
/// <param name="BytesLibres">Bytes libres en el disco de destino.</param>
/// <param name="AlcanzaUnaHora">True si el espacio libre cubre 1 hora dejando el minimo de seguridad.</param>
/// <param name="HorasDisponibles">Horas de grabacion que caben (sin contar el minimo de seguridad).</param>
public sealed record EstimacionEspacioGrabacion(long BytesPorHora, long BytesLibres, bool AlcanzaUnaHora, double HorasDisponibles);

/// <summary>Grabador de senal IQ completa. Se detiene solo si el disco se queda sin espacio y deja siempre el archivo integro.</summary>
public interface IGrabadorIq : IAsyncDisposable
{
    /// <summary>True si esta grabando.</summary>
    bool Grabando { get; }

    /// <summary>Muestras complejas escritas.</summary>
    long Muestras { get; }

    /// <summary>Motivo de la parada automatica, si la hubo.</summary>
    string? MotivoParada { get; }

    /// <summary>Empieza a grabar en la ruta dada (sin extension para SigMF).</summary>
    /// <param name="ruta">Ruta base del archivo.</param>
    /// <param name="metadatos">Metadatos.</param>
    void Iniciar(string ruta, MetadatosGrabacionIq metadatos);

    /// <summary>Escribe un bloque (se ignora si no esta grabando).</summary>
    /// <param name="bloque">Bloque IQ.</param>
    void Escribir(BloqueIq bloque);

    /// <summary>Cierra la grabacion dejando el archivo integro.</summary>
    /// <returns>Resultado de la grabacion.</returns>
    ResultadoGrabacionIq Detener();
}
