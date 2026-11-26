using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Calidad;

/// <summary>Que motor decodifica un modo: el propio, el programa externo de WSJT-X o los dos a la vez.</summary>
public enum MotorDecodificacion
{
    /// <summary>Decodificador propio de la aplicacion.</summary>
    Propio = 0,

    /// <summary>Motor de WSJT-X instalado por el usuario, como programa aparte.</summary>
    ExternoWsjtx = 1,

    /// <summary>Los dos, con los mensajes fusionados sin duplicados.</summary>
    Ambos = 2
}

/// <summary>Lo que un decodificador propio es capaz de entregar hoy.</summary>
public enum CapacidadDecodificacion
{
    /// <summary>Decodifica mensajes completos con texto.</summary>
    MensajesCompletos = 0,

    /// <summary>Solo detecta simbolos: no entrega mensajes con texto (no se puede comparar con una referencia).</summary>
    SoloSimbolos = 1,

    /// <summary>No esta disponible (por ejemplo, falta una biblioteca nativa).</summary>
    NoDisponible = 2
}

/// <summary>Disponibilidad de un componente opcional, con el motivo cuando no esta.</summary>
/// <param name="Disponible">True si se puede usar.</param>
/// <param name="Motivo">Causa de la no disponibilidad (codigo o frase corta); nulo si esta disponible.</param>
public sealed record EstadoDisponibilidad(bool Disponible, string? Motivo)
{
    /// <summary>Componente disponible.</summary>
    public static EstadoDisponibilidad Si { get; } = new(true, null);

    /// <summary>Crea un estado no disponible con su motivo.</summary>
    /// <param name="motivo">Motivo.</param>
    /// <returns>Estado no disponible.</returns>
    public static EstadoDisponibilidad No(string motivo) => new(false, motivo);
}

/// <summary>
/// Implementan los decodificadores que pueden declarar con honestidad lo que entregan: el banco de pruebas lo usa para marcar
/// "no disponible" o "solo simbolos" en lugar de contar cero decodificaciones.
/// </summary>
public interface IDecodificadorAutodescrito
{
    /// <summary>Capacidad real del decodificador en este equipo.</summary>
    CapacidadDecodificacion Capacidad { get; }

    /// <summary>Motivo cuando la capacidad no es de mensajes completos; nulo en caso contrario.</summary>
    string? MotivoCapacidad { get; }
}

/// <summary>
/// Mensaje de referencia o decodificado en formato comparable: un periodo, un texto y una frecuencia de audio.
/// </summary>
/// <param name="IdPeriodo">Periodo en formato <c>YYMMDD_HHMMSS</c> (el mismo nombre que WSJT-X da a sus WAV).</param>
/// <param name="Modo">Modo digital.</param>
/// <param name="Texto">Texto del mensaje.</param>
/// <param name="FrecuenciaHz">Frecuencia de audio en Hz.</param>
/// <param name="Snr">Relacion senal a ruido en dB (estimada por quien decodifico, o conocida en el material sintetico).</param>
/// <param name="DeltaTiempo">Desfase de tiempo en segundos.</param>
/// <param name="Origen">Quien lo produjo: <c>historial</c>, <c>jt9</c>, <c>wsprd</c>, <c>propio</c>, <c>sintetico</c>...</param>
public sealed record MensajeReferencia(
    string IdPeriodo,
    ModoOperacion Modo,
    string Texto,
    int FrecuenciaHz,
    int Snr,
    double DeltaTiempo,
    string Origen);

/// <summary>Resultado de una ejecucion del motor externo sobre un fichero.</summary>
/// <param name="Mensajes">Mensajes decodificados (vacio si hubo fallo).</param>
/// <param name="Fallo">True si el proceso fallo, se colgo o devolvio una salida no valida.</param>
/// <param name="Motivo">Motivo del fallo (codigo corto).</param>
/// <param name="SegundosDuracion">Duracion real de la ejecucion.</param>
public sealed record ResultadoMotorExterno(IReadOnlyList<MensajeReferencia> Mensajes, bool Fallo, string? Motivo, double SegundosDuracion);

/// <summary>
/// Motor de decodificacion externo (el de WSJT-X instalado por el usuario), usado solo como programa aparte.
/// </summary>
/// <remarks>Licencia GPL-3.0 del programa externo: nunca se enlaza ni se redistribuye con la aplicacion.</remarks>
public interface IMotorDecodificacionExterno
{
    /// <summary>Indica si hay instalacion valida del motor.</summary>
    EstadoDisponibilidad Disponibilidad { get; }

    /// <summary>Version detectada del programa externo (nula si no esta disponible).</summary>
    string? VersionDetectada { get; }

    /// <summary>Modos que el motor puede decodificar.</summary>
    IReadOnlyList<ModoOperacion> ModosSoportados { get; }

    /// <summary>Decodifica un fichero WAV con el motor externo.</summary>
    /// <param name="rutaWav">Ruta del WAV (su nombre debe ser <c>YYMMDD_HHMMSS.wav</c>).</param>
    /// <param name="modo">Modo digital.</param>
    /// <param name="profundidad">Profundidad de decodificacion de 1 (rapida) a 3 (profunda).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la ejecucion; un fallo nunca lanza excepcion.</returns>
    Task<ResultadoMotorExterno> DecodificarAsync(string rutaWav, ModoOperacion modo, int profundidad, CancellationToken ct = default);
}

/// <summary>Obtiene los tonos de un mensaje usando un codificador externo opcional (por ejemplo <c>ft8code</c>).</summary>
public interface ICodificadorTonos
{
    /// <summary>Indica si el codificador esta disponible.</summary>
    EstadoDisponibilidad Disponibilidad { get; }

    /// <summary>Calcula los tonos de canal de un mensaje.</summary>
    /// <param name="modo">Modo digital.</param>
    /// <param name="mensaje">Texto del mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tonos (0 a 7 en FT8) o nulo si el mensaje no es valido o el codificador falla.</returns>
    Task<IReadOnlyList<int>?> CodificarAsync(ModoOperacion modo, string mensaje, CancellationToken ct = default);
}

/// <summary>Senal conocida dentro de un caso sintetico: la verdad de referencia.</summary>
/// <param name="Texto">Mensaje transmitido.</param>
/// <param name="FrecuenciaHz">Frecuencia de audio del primer tono.</param>
/// <param name="DeltaTiempo">Desfase de tiempo en segundos respecto al inicio nominal.</param>
/// <param name="SnrDb">Relacion senal a ruido en 2500 Hz con la convencion de WSJT-X.</param>
public sealed record SenalSintetica(string Texto, int FrecuenciaHz, double DeltaTiempo, double SnrDb);

/// <summary>Un periodo de audio sintetico generado, con su verdad conocida.</summary>
/// <param name="RutaWav">Ruta del WAV generado.</param>
/// <param name="IdPeriodo">Periodo con formato <c>YYMMDD_HHMMSS</c>.</param>
/// <param name="Modo">Modo digital.</param>
/// <param name="SnrDb">Nivel de la serie (todas las senales del caso comparten SNR).</param>
/// <param name="Densidad">Numero de senales superpuestas.</param>
/// <param name="Senales">Senales conocidas.</param>
public sealed record CasoSintetico(string RutaWav, string IdPeriodo, ModoOperacion Modo, double SnrDb, int Densidad, IReadOnlyList<SenalSintetica> Senales);

/// <summary>Parametros del generador de material sintetico.</summary>
/// <param name="Modo">Modo (hoy solo FT8, mediante un codificador externo opcional).</param>
/// <param name="SnrMinimo">SNR mas bajo (dB).</param>
/// <param name="SnrMaximo">SNR mas alto (dB).</param>
/// <param name="Paso">Paso en dB.</param>
/// <param name="CasosPorNivel">Casos (periodos) por nivel.</param>
/// <param name="Densidad">Senales superpuestas por periodo.</param>
/// <param name="Semilla">Semilla fija (determinismo).</param>
public sealed record ConfiguracionSintetico(
    ModoOperacion Modo = ModoOperacion.FT8,
    int SnrMinimo = -26,
    int SnrMaximo = -10,
    int Paso = 1,
    int CasosPorNivel = 10,
    int Densidad = 1,
    int Semilla = 12345);

/// <summary>Genera material sintetico con verdad conocida.</summary>
public interface IGeneradorMaterialSintetico
{
    /// <summary>Indica si se puede generar material para un modo y por que no si no se puede.</summary>
    /// <param name="modo">Modo digital.</param>
    /// <returns>Disponibilidad.</returns>
    EstadoDisponibilidad Disponibilidad(ModoOperacion modo);

    /// <summary>Genera los casos y escribe los WAV en la carpeta indicada.</summary>
    /// <param name="configuracion">Parametros.</param>
    /// <param name="carpetaDestino">Carpeta (se crea si no existe).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Casos generados, con su verdad.</returns>
    Task<IReadOnlyList<CasoSintetico>> GenerarAsync(ConfiguracionSintetico configuracion, string carpetaDestino, CancellationToken ct = default);
}
