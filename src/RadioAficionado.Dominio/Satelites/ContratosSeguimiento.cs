namespace RadioAficionado.Dominio.Satelites;

/// <summary>Solicitud para iniciar un seguimiento.</summary>
/// <param name="Norad">Numero NORAD del satelite.</param>
/// <param name="Transpondedor">Nombre del transpondedor (vacio para el recomendado: el primero del catalogo).</param>
/// <param name="AosUtc">Inicio del paso elegido (null para el proximo paso).</param>
/// <param name="SoloMostrar">Calcula y muestra sin enviar ordenes a radio ni rotor.</param>
/// <param name="Simulacion">Reproduce el paso con reloj acelerado sobre el radio simulado y sin rotor real.</param>
/// <param name="FactorSimulacion">Aceleracion del reloj en simulacion (1 a 600).</param>
/// <param name="ConfirmoElementosAntiguos">Confirmacion explicita de usar elementos de mas de 30 dias.</param>
/// <param name="ConfirmoZonaDespejada">Confirmacion de que la zona de giro de la antena esta despejada (se guarda 24 h).</param>
/// <param name="Automatico">Inicio por el seguimiento automatico de pasos (exige confirmacion vigente si hay rotor y hora verificada).</param>
public sealed record SolicitudSeguimiento(
    int Norad,
    string Transpondedor = "",
    DateTime? AosUtc = null,
    bool SoloMostrar = false,
    bool Simulacion = false,
    double FactorSimulacion = 60.0,
    bool ConfirmoElementosAntiguos = false,
    bool ConfirmoZonaDespejada = false,
    bool Automatico = false);

/// <summary>Resultado de una orden al servicio de seguimiento (con el codigo HTTP del contrato de errores).</summary>
/// <param name="Exito">Se acepto la orden.</param>
/// <param name="Codigo">Codigo de mensaje estable (para i18n).</param>
/// <param name="CodigoHttp">Codigo HTTP equivalente (200, 400, 404, 409, 503).</param>
/// <param name="Detalle">Detalle no localizado (valores, nombres).</param>
public sealed record ResultadoOrdenSeguimiento(bool Exito, string Codigo, int CodigoHttp, string? Detalle = null)
{
    /// <summary>Orden aceptada.</summary>
    public static ResultadoOrdenSeguimiento Ok { get; } = new(true, "ok", 200);

    /// <summary>Crea un rechazo.</summary>
    /// <param name="codigo">Codigo de mensaje.</param>
    /// <param name="http">Codigo HTTP.</param>
    /// <param name="detalle">Detalle.</param>
    /// <returns>Resultado de rechazo.</returns>
    public static ResultadoOrdenSeguimiento Error(string codigo, int http, string? detalle = null) => new(false, codigo, http, detalle);
}

/// <summary>Estado de un equipo (radio o rotor) dentro del seguimiento.</summary>
public enum EstadoEquipoSeguimiento
{
    /// <summary>No se usa en este seguimiento.</summary>
    NoUsado = 0,

    /// <summary>Operativo.</summary>
    Correcto = 1,

    /// <summary>No disponible o sin respuesta.</summary>
    Fallo = 2,

    /// <summary>Calculando sin enviar (solo mostrar).</summary>
    SoloMostrar = 3,

    /// <summary>No disponible por falta del ejecutable o de configuracion (degradacion elegante).</summary>
    NoDisponible = 4
}

/// <summary>Foto del estado del seguimiento para paneles, hubs y la web (de solo lectura).</summary>
public sealed record InstantaneaSeguimiento
{
    /// <summary>Estado de la maquina de estados.</summary>
    public EstadoSeguimiento Estado { get; init; }

    /// <summary>Motivo de pausa o emergencia.</summary>
    public MotivoPausaSeguimiento Motivo { get; init; }

    /// <summary>Numero NORAD seguido.</summary>
    public int Norad { get; init; }

    /// <summary>Nombre del satelite.</summary>
    public string Satelite { get; init; } = string.Empty;

    /// <summary>Nombre del transpondedor.</summary>
    public string Transpondedor { get; init; } = string.Empty;

    /// <summary>Azimut del satelite en grados.</summary>
    public double Azimut { get; init; }

    /// <summary>Elevacion del satelite en grados.</summary>
    public double Elevacion { get; init; }

    /// <summary>Distancia en km.</summary>
    public double DistanciaKm { get; init; }

    /// <summary>Velocidad radial en km/s (positiva si se aleja).</summary>
    public double VelocidadRadialKmS { get; init; }

    /// <summary>Doppler aplicado a la bajada en Hz (frecuencia recibida menos nominal).</summary>
    public long DopplerBajadaHz { get; init; }

    /// <summary>Doppler aplicado a la subida en Hz (frecuencia a transmitir menos nominal).</summary>
    public long DopplerSubidaHz { get; init; }

    /// <summary>Frecuencia de bajada corregida en Hz (la del radio).</summary>
    public long BajadaHz { get; init; }

    /// <summary>Frecuencia de subida corregida en Hz.</summary>
    public long SubidaHz { get; init; }

    /// <summary>Bajada nominal (sin Doppler) en Hz: la que el usuario sintoniza en el transpondedor.</summary>
    public long BajadaNominalHz { get; init; }

    /// <summary>Subida nominal (sin Doppler) en Hz.</summary>
    public long SubidaNominalHz { get; init; }

    /// <summary>Objetivo de azimut ordenado al rotor.</summary>
    public double? RotorAzimutObjetivo { get; init; }

    /// <summary>Objetivo de elevacion ordenado al rotor.</summary>
    public double? RotorElevacionObjetivo { get; init; }

    /// <summary>Tono de acceso (CTCSS) de subida en Hz, si el satelite FM lo exige.</summary>
    public double? TonoAccesoHz { get; init; }

    /// <summary>Estado del radio.</summary>
    public EstadoEquipoSeguimiento Radio { get; init; }

    /// <summary>Estado del rotor.</summary>
    public EstadoEquipoSeguimiento Rotor { get; init; }

    /// <summary>Segundos que quedan hasta el fin del paso (o hasta su inicio si es negativo).</summary>
    public double SegundosRestantes { get; init; }

    /// <summary>Segundos hasta el inicio del paso (0 si ya empezo).</summary>
    public double SegundosParaInicio { get; init; }

    /// <summary>Inicio del paso (UTC).</summary>
    public DateTime? AosUtc { get; init; }

    /// <summary>Fin del paso (UTC).</summary>
    public DateTime? LosUtc { get; init; }

    /// <summary>Modo solo mostrar.</summary>
    public bool SoloMostrar { get; init; }

    /// <summary>Simulacion con reloj acelerado.</summary>
    public bool Simulacion { get; init; }

    /// <summary>Codigos de aviso activos (elementos antiguos, cenit, retraso del rotor, banda del transpondedor...).</summary>
    public IReadOnlyList<string> Avisos { get; init; } = Array.Empty<string>();

    /// <summary>Instante UTC de la foto.</summary>
    public DateTime MomentoUtc { get; init; }
}

/// <summary>Resumen guardado de un paso seguido.</summary>
/// <param name="InicioUtc">Inicio del seguimiento.</param>
/// <param name="FinUtc">Fin del seguimiento.</param>
/// <param name="Norad">Numero NORAD.</param>
/// <param name="Satelite">Nombre del satelite.</param>
/// <param name="ElevacionMaxima">Elevacion maxima alcanzada durante el seguimiento.</param>
/// <param name="Resultado">completado, pausado, emergencia, fallo o detenido.</param>
/// <param name="OrdenesFrecuencia">Numero de ordenes de frecuencia enviadas.</param>
/// <param name="OrdenesRotor">Numero de ordenes de rotor enviadas.</param>
public sealed record ResumenPasoSeguido(
    DateTime InicioUtc,
    DateTime FinUtc,
    int Norad,
    string Satelite,
    double ElevacionMaxima,
    string Resultado,
    int OrdenesFrecuencia,
    int OrdenesRotor);

/// <summary>
/// Servicio que une radio, rotor y calculo orbital en un seguimiento por pasos. Vive en el Servicio local, unico dueno del
/// hardware; los paneles son clientes.
/// </summary>
public interface IServicioSeguimientoSatelite
{
    /// <summary>Estado actual.</summary>
    EstadoSeguimiento Estado { get; }

    /// <summary>Ultima foto del seguimiento.</summary>
    InstantaneaSeguimiento Instantanea { get; }

    /// <summary>Se produce con cada cambio de estado o actualizacion.</summary>
    event EventHandler<InstantaneaSeguimiento>? Cambiado;

    /// <summary>Inicia un seguimiento.</summary>
    /// <param name="solicitud">Solicitud.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la orden.</returns>
    Task<ResultadoOrdenSeguimiento> IniciarAsync(SolicitudSeguimiento solicitud, CancellationToken ct = default);

    /// <summary>Pausa el seguimiento (el rotor se detiene).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoOrdenSeguimiento> PausarAsync(CancellationToken ct = default);

    /// <summary>Reanuda un seguimiento pausado o en emergencia.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoOrdenSeguimiento> ReanudarAsync(CancellationToken ct = default);

    /// <summary>Termina el seguimiento: rotor a reposo y radio restaurado.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoOrdenSeguimiento> DetenerAsync(CancellationToken ct = default);

    /// <summary>Parada de emergencia: rotor detenido, transmision liberada y seguimiento en pausa.</summary>
    /// <param name="origen">Quien la pide.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoOrdenSeguimiento> ParadaEmergenciaAsync(string origen, CancellationToken ct = default);

    /// <summary>Cambia la frecuencia de bajada nominal (equivale a girar el mando) y recalcula la subida.</summary>
    /// <param name="bajadaNominalHz">Nueva bajada nominal.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoOrdenSeguimiento> AjustarBajadaAsync(long bajadaNominalHz, CancellationToken ct = default);
}
