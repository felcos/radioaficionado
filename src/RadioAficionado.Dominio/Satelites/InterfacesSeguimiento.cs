using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Satelites;

/// <summary>Antiguedad de los elementos orbitales de un satelite.</summary>
public enum NivelAntiguedadTle
{
    /// <summary>No hay elementos orbitales.</summary>
    Desconocido = 0,

    /// <summary>Menos de 7 dias desde la epoca.</summary>
    Reciente = 1,

    /// <summary>Mas de 7 dias: se indica y se propone actualizar.</summary>
    Antiguo = 2,

    /// <summary>Mas de 30 dias: el seguimiento automatico exige confirmacion explicita.</summary>
    Caducado = 3
}

/// <summary>Informacion de los elementos orbitales de un satelite.</summary>
/// <param name="Norad">Numero NORAD.</param>
/// <param name="EpocaUtc">Epoca del elemento, si existe.</param>
/// <param name="DescargaUtc">Fecha de la ultima copia valida guardada.</param>
/// <param name="AntiguedadDias">Dias entre la epoca y el momento de la consulta.</param>
/// <param name="Nivel">Nivel de antiguedad.</param>
public sealed record InfoElementosOrbitales(int Norad, DateTime? EpocaUtc, DateTime? DescargaUtc, double? AntiguedadDias, NivelAntiguedadTle Nivel)
{
    /// <summary>Umbral en dias a partir del cual se avisa.</summary>
    public const double UmbralAvisoDias = 7.0;

    /// <summary>Umbral en dias a partir del cual el seguimiento automatico exige confirmacion.</summary>
    public const double UmbralCaducadoDias = 30.0;

    /// <summary>
    /// Clasifica una antiguedad en dias.
    /// </summary>
    /// <param name="dias">Antiguedad en dias o null si no hay elementos.</param>
    /// <returns>Nivel de antiguedad.</returns>
    public static NivelAntiguedadTle Clasificar(double? dias)
    {
        if (dias is null)
        {
            return NivelAntiguedadTle.Desconocido;
        }

        if (dias > UmbralCaducadoDias)
        {
            return NivelAntiguedadTle.Caducado;
        }

        return dias > UmbralAvisoDias ? NivelAntiguedadTle.Antiguo : NivelAntiguedadTle.Reciente;
    }
}

/// <summary>Resultado de actualizar o importar elementos orbitales.</summary>
/// <param name="Exito">La operacion se completo.</param>
/// <param name="Cargados">Elementos validos cargados.</param>
/// <param name="Descartados">Elementos descartados por corruptos.</param>
/// <param name="Origen">Origen de los datos: red, cache o archivo.</param>
/// <param name="Error">Motivo del fallo, si lo hubo.</param>
/// <param name="FechaUtc">Fecha de la copia en uso.</param>
public sealed record ResultadoActualizacionTle(bool Exito, int Cargados, int Descartados, string Origen, string? Error, DateTime? FechaUtc);

/// <summary>Copia guardada de elementos orbitales.</summary>
/// <param name="Texto">Contenido en formato TLE.</param>
/// <param name="FechaUtc">Fecha de la copia.</param>
/// <param name="Origen">Origen (red, archivo).</param>
public sealed record TleGuardado(string Texto, DateTime FechaUtc, string Origen);

/// <summary>
/// Almacen persistente de elementos orbitales (copia local validada con fecha).
/// </summary>
public interface IAlmacenTle
{
    /// <summary>Lee la ultima copia guardada.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La copia, o null si no existe o esta ilegible.</returns>
    Task<TleGuardado?> LeerAsync(CancellationToken ct = default);

    /// <summary>Guarda una copia de forma atomica (nunca deja un archivo a medias).</summary>
    /// <param name="copia">Copia a guardar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task GuardarAsync(TleGuardado copia, CancellationToken ct = default);
}

/// <summary>
/// Fuente de elementos orbitales con calculo de estado Doppler, predicciones con elevacion minima por llamada,
/// antiguedad, actualizacion e importacion.
/// </summary>
public interface IFuenteElementosOrbitales
{
    /// <summary>Calcula posicion y velocidad radial del satelite.</summary>
    /// <param name="norad">Numero NORAD.</param>
    /// <param name="observador">Ubicacion del observador.</param>
    /// <param name="momento">Instante UTC.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado del satelite.</returns>
    Task<EstadoDopplerSatelite> CalcularEstadoAsync(int norad, Coordenadas observador, DateTime momento, CancellationToken ct = default);

    /// <summary>Predice los pasos con una elevacion minima concreta.</summary>
    /// <param name="norad">Numero NORAD.</param>
    /// <param name="observador">Ubicacion del observador.</param>
    /// <param name="desde">Inicio UTC.</param>
    /// <param name="hasta">Fin UTC.</param>
    /// <param name="elevacionMinima">Elevacion minima en grados.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Pasos ordenados.</returns>
    Task<IReadOnlyList<PasoSatelite>> PredecirPasosAsync(int norad, Coordenadas observador, DateTime desde, DateTime hasta, double elevacionMinima, CancellationToken ct = default);

    /// <summary>Informa de la antiguedad de los elementos de un satelite.</summary>
    /// <param name="norad">Numero NORAD.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Informacion de antiguedad.</returns>
    Task<InfoElementosOrbitales> ObtenerInfoAsync(int norad, CancellationToken ct = default);

    /// <summary>Descarga y valida elementos orbitales; sin red conserva la ultima copia.</summary>
    /// <param name="forzar">Ignora el intervalo minimo entre descargas.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoActualizacionTle> ActualizarAsync(bool forzar, CancellationToken ct = default);

    /// <summary>Valida e importa elementos orbitales de un archivo.</summary>
    /// <param name="texto">Contenido del archivo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoActualizacionTle> ImportarAsync(string texto, CancellationToken ct = default);
}

/// <summary>Resultado de comprobar el reloj del equipo.</summary>
/// <param name="Disponible">Se pudo contactar con el servidor de hora.</param>
/// <param name="Desfase">Diferencia entre el reloj del equipo y el del servidor (positivo si el equipo va adelantado).</param>
/// <param name="Servidor">Servidor consultado.</param>
/// <param name="Error">Motivo del fallo.</param>
public sealed record ResultadoReloj(bool Disponible, TimeSpan? Desfase, string? Servidor, string? Error);

/// <summary>
/// Comprobador de hora compartido (servidor de hora configurable; no envia datos de la estacion; desactivable sin conexion).
/// Lo reutilizan otros modulos con su propio umbral.
/// </summary>
public interface IComprobadorRelojSistema
{
    /// <summary>Consulta el servidor de hora y calcula el desfase del reloj del equipo.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la comprobacion.</returns>
    Task<ResultadoReloj> ComprobarAsync(CancellationToken ct = default);
}

/// <summary>
/// Posibilidad de que otras funciones consulten y detengan el seguimiento sin conocer su implementacion.
/// </summary>
public interface IControlSeguimientoRemoto
{
    /// <summary>
    /// Indica que el seguimiento controla la frecuencia del radio (las ordenes de frecuencia, modo, VFO y split de operadores
    /// remotos se rechazan con el motivo seguimiento activo).
    /// </summary>
    bool OrdenesDeFrecuenciaBloqueadas { get; }

    /// <summary>Detiene el rotor, libera la transmision y pausa el seguimiento (parada de emergencia).</summary>
    /// <param name="origen">Quien lo pide (local, remoto, vigilante).</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task DetenerAsync(string origen, CancellationToken ct = default);
}

/// <summary>Extension opcional del control de rotor: recorridos extendidos y parada confirmada.</summary>
public interface IControlRotadorExtendido : Interfaces.IControlRotador
{
    /// <summary>Mueve el rotor a un objetivo que puede superar 360 grados de azimut o 90 de elevacion.</summary>
    /// <param name="objetivo">Objetivo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task MoverAObjetivoAsync(ObjetivoRotor objetivo, CancellationToken ct = default);

    /// <summary>Lee la posicion actual sin limitar azimut ni elevacion al rango estandar.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Posicion actual como objetivo.</returns>
    Task<ObjetivoRotor> ObtenerObjetivoActualAsync(CancellationToken ct = default);

    /// <summary>Envia la parada y la confirma leyendo la posicion dos veces.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si la posicion se mantuvo estable tras la parada.</returns>
    Task<bool> DetenerConfirmadoAsync(CancellationToken ct = default);
}
