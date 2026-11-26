namespace RadioAficionado.Dominio.HerramientasExtra;

/// <summary>Estado final de la ejecucion de una herramienta externa.</summary>
public enum EstadoHerramienta
{
    /// <summary>Termino con codigo de salida 0.</summary>
    Correcto,

    /// <summary>La ruta no esta configurada o la licencia no se acepto.</summary>
    NoConfigurada,

    /// <summary>La ruta no existe o no es un fichero ejecutable valido.</summary>
    NoEncontrada,

    /// <summary>Supero el tiempo maximo y se termino.</summary>
    TiempoAgotado,

    /// <summary>Termino con un codigo distinto de 0 o no pudo arrancar.</summary>
    ErrorEjecucion,

    /// <summary>El interruptor de circuito esta abierto tras fallos seguidos; hay que reactivarlo a mano.</summary>
    CircuitoAbierto,

    /// <summary>La cancelo el usuario.</summary>
    Cancelado,
}

/// <summary>Solicitud de ejecucion de una herramienta externa. Los argumentos se pasan como lista, nunca por un shell.</summary>
/// <param name="RutaEjecutable">Ruta absoluta del ejecutable elegida por el usuario.</param>
/// <param name="Argumentos">Argumentos, uno por elemento.</param>
/// <param name="CarpetaTrabajo">Carpeta de trabajo (privada de la aplicacion).</param>
/// <param name="TiempoMaximo">Tiempo maximo antes de terminar el proceso.</param>
public sealed record SolicitudHerramientaExterna(string RutaEjecutable, IReadOnlyList<string> Argumentos, string CarpetaTrabajo, TimeSpan TiempoMaximo);

/// <summary>Resultado de ejecutar una herramienta externa.</summary>
/// <param name="Estado">Estado final.</param>
/// <param name="CodigoSalida">Codigo de salida (-1 si no llego a terminar).</param>
/// <param name="Salida">Salida estandar acotada.</param>
/// <param name="SalidaError">Salida de error acotada.</param>
/// <param name="Segundos">Duracion.</param>
public sealed record ResultadoHerramientaExterna(EstadoHerramienta Estado, int CodigoSalida, string Salida, string SalidaError, double Segundos);

/// <summary>
/// Ejecuta herramientas externas que instala el usuario (SatDump, simulador NEC) con tiempo maximo, salida acotada, sin shell y con
/// interruptor de circuito por herramienta: tras 3 fallos seguidos se desactiva hasta que el usuario la reactive (Art. 19).
/// </summary>
public interface IEjecutorHerramientaExterna
{
    /// <summary>Ejecuta una herramienta.</summary>
    /// <param name="herramienta">Identificador estable de la herramienta (para el interruptor de circuito).</param>
    /// <param name="solicitud">Solicitud.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado; no lanza por fallos del proceso.</returns>
    Task<ResultadoHerramientaExterna> EjecutarAsync(string herramienta, SolicitudHerramientaExterna solicitud, CancellationToken ct);

    /// <summary>Indica si el circuito de una herramienta esta abierto.</summary>
    /// <param name="herramienta">Identificador.</param>
    /// <returns>True si esta desactivada por fallos seguidos.</returns>
    bool CircuitoAbierto(string herramienta);

    /// <summary>Cierra el circuito y pone a cero los fallos seguidos.</summary>
    /// <param name="herramienta">Identificador.</param>
    void Reactivar(string herramienta);
}

/// <summary>Perfil de recepcion de SatDump por tipo de senal.</summary>
/// <param name="Id">Identificador (<c>APT</c>, <c>LRPT</c>, <c>HRPT</c>).</param>
/// <param name="Pipeline">Nombre de la cadena de proceso de SatDump.</param>
/// <param name="FrecuenciaHz">Frecuencia por defecto de la senal.</param>
/// <param name="TasaMuestreoHz">Tasa de muestreo recomendada del SDR.</param>
/// <param name="GananciaDb">Ganancia inicial del SDR.</param>
public sealed record PerfilRecepcionSatelite(string Id, string Pipeline, long FrecuenciaHz, long TasaMuestreoHz, int GananciaDb);

/// <summary>Satelite meteorologico conocido con su perfil y frecuencia propia.</summary>
/// <param name="Nombre">Nombre mostrado (<c>NOAA 19</c>).</param>
/// <param name="PerfilId">Perfil de recepcion.</param>
/// <param name="FrecuenciaHz">Frecuencia de este satelite.</param>
public sealed record SateliteMeteorologico(string Nombre, string PerfilId, long FrecuenciaHz);

/// <summary>Catalogo de perfiles de recepcion y satelites meteorologicos (valores razonables, editables en la interfaz).</summary>
public static class CatalogoRecepcionSatelites
{
    /// <summary>Perfiles disponibles.</summary>
    public static readonly IReadOnlyList<PerfilRecepcionSatelite> Perfiles = new[]
    {
        new PerfilRecepcionSatelite("APT", "noaa_apt", 137_100_000, 1_024_000, 30),
        new PerfilRecepcionSatelite("LRPT", "meteor_m2-x_lrpt", 137_900_000, 1_024_000, 30),
        new PerfilRecepcionSatelite("HRPT", "noaa_hrpt", 1_698_000_000, 3_000_000, 40),
    };

    /// <summary>Satelites conocidos (frecuencias de la literatura publica; pueden cambiar con el tiempo).</summary>
    public static readonly IReadOnlyList<SateliteMeteorologico> Satelites = new[]
    {
        new SateliteMeteorologico("NOAA 15", "APT", 137_620_000),
        new SateliteMeteorologico("NOAA 18", "APT", 137_912_500),
        new SateliteMeteorologico("NOAA 19", "APT", 137_100_000),
        new SateliteMeteorologico("METEOR-M2 3", "LRPT", 137_900_000),
        new SateliteMeteorologico("METEOR-M2 4", "LRPT", 137_900_000),
    };

    /// <summary>Busca un perfil por identificador.</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>El perfil o null.</returns>
    public static PerfilRecepcionSatelite? BuscarPerfil(string id)
    {
        return Perfiles.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Busca un satelite por nombre sin distinguir mayusculas ni espacios o guiones.</summary>
    /// <param name="nombre">Nombre.</param>
    /// <returns>El satelite o null.</returns>
    public static SateliteMeteorologico? BuscarSatelite(string nombre)
    {
        string clave = Normalizar(nombre);
        return Satelites.FirstOrDefault(s => Normalizar(s.Nombre) == clave);
    }

    private static string Normalizar(string texto)
    {
        return new string((texto ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
    }
}

/// <summary>Calculo guardado con nombre para reabrirlo con los mismos valores.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Nombre">Nombre del usuario.</param>
/// <param name="Tipo">Calculadora (<c>dipolo</c>, <c>vertical</c>, <c>yagi</c>, ...).</param>
/// <param name="Entradas">Entradas con las que se calculo.</param>
/// <param name="Notas">Notas del usuario.</param>
/// <param name="Fecha">Fecha de guardado.</param>
public sealed record CalculoGuardado(Guid Id, string Nombre, string Tipo, IReadOnlyDictionary<string, string> Entradas, string? Notas, DateTimeOffset Fecha);

/// <summary>Almacen local de calculos guardados (fichero JSON de configuracion, no la BD).</summary>
public interface IAlmacenCalculos
{
    /// <summary>Lista los calculos guardados, del mas reciente al mas antiguo.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Calculos guardados.</returns>
    Task<IReadOnlyList<CalculoGuardado>> ListarAsync(CancellationToken ct);

    /// <summary>Guarda o sustituye un calculo (por identificador).</summary>
    /// <param name="calculo">Calculo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task GuardarAsync(CalculoGuardado calculo, CancellationToken ct);

    /// <summary>Elimina un calculo.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> EliminarAsync(Guid id, CancellationToken ct);
}
