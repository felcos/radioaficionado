namespace RadioAficionado.Dominio.ControlRig;

/// <summary>
/// Un modelo de radio del catalogo.
/// </summary>
/// <param name="IdHamlib">Identificador del modelo en el motor (0 si solo existe en el respaldo nativo).</param>
/// <param name="Fabricante">Fabricante (por ejemplo Yaesu).</param>
/// <param name="Nombre">Nombre del modelo (por ejemplo FT-891). Puede venir vacio en algunos backends.</param>
/// <param name="Estabilidad">Estado de estabilidad informado por el motor.</param>
/// <param name="VersionBackend">Version del backend del modelo (informativa).</param>
/// <param name="Macro">Nombre de la macro del modelo en el motor (informativo).</param>
/// <param name="ModeloNativo">Nombre del valor equivalente del CAT nativo, si lo hay (para el respaldo).</param>
public sealed record ModeloCatalogo(
    int IdHamlib,
    string Fabricante,
    string Nombre,
    EstabilidadModelo Estabilidad,
    string VersionBackend = "",
    string Macro = "",
    string? ModeloNativo = null)
{
    /// <summary>Texto para mostrar en listas: fabricante y modelo.</summary>
    public string NombreCompleto => string.IsNullOrWhiteSpace(Nombre) ? Fabricante : $"{Fabricante} {Nombre}";

    /// <summary>True si el modelo esta marcado como estable (si no, la lista debe avisar).</summary>
    public bool EsEstable => Estabilidad == EstabilidadModelo.Estable;
}

/// <summary>
/// De donde sale el catalogo mostrado.
/// </summary>
public enum OrigenCatalogo
{
    /// <summary>Obtenido del motor instalado.</summary>
    Motor = 0,

    /// <summary>Ultima copia valida guardada en disco.</summary>
    CopiaLocal = 1,

    /// <summary>Lista de los modelos del respaldo nativo (el motor no esta disponible y no hay copia).</summary>
    Respaldo = 2
}

/// <summary>
/// Catalogo de radios con su procedencia.
/// </summary>
/// <param name="Modelos">Todos los modelos.</param>
/// <param name="Origen">Procedencia del catalogo.</param>
/// <param name="VersionMotor">Version del motor que lo genero (si se conoce).</param>
/// <param name="FechaObtencion">Cuando se obtuvo.</param>
public sealed record CatalogoRadios(
    IReadOnlyList<ModeloCatalogo> Modelos,
    OrigenCatalogo Origen,
    string? VersionMotor,
    DateTimeOffset? FechaObtencion)
{
    /// <summary>Busca un modelo por su identificador del motor.</summary>
    /// <param name="idHamlib">Identificador del motor.</param>
    /// <returns>El modelo o null.</returns>
    public ModeloCatalogo? Buscar(int idHamlib)
    {
        if (idHamlib <= 0)
        {
            return null;
        }

        foreach (ModeloCatalogo modelo in Modelos)
        {
            if (modelo.IdHamlib == idHamlib)
            {
                return modelo;
            }
        }

        return null;
    }

    /// <summary>Fabricantes presentes, ordenados alfabeticamente.</summary>
    public IReadOnlyList<string> Fabricantes =>
        Modelos.Select(m => m.Fabricante).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Modelos de un fabricante, ordenados por nombre.</summary>
    /// <param name="fabricante">Fabricante.</param>
    /// <returns>Lista de modelos.</returns>
    public IReadOnlyList<ModeloCatalogo> ModelosDe(string fabricante)
    {
        return Modelos
            .Where(m => string.Equals(m.Fabricante, fabricante, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.Nombre, StringComparer.OrdinalIgnoreCase).ToList();
    }
}

/// <summary>
/// Capacidades de un modelo, leidas del volcado del motor (rigctl -m N -u).
/// De ellas se derivan los valores propuestos de comunicacion.
/// </summary>
/// <param name="IdHamlib">Identificador del modelo.</param>
/// <param name="Nombre">Nombre del modelo.</param>
/// <param name="Fabricante">Fabricante.</param>
/// <param name="Estabilidad">Estabilidad.</param>
/// <param name="TipoPuerto">Tipo de puerto.</param>
/// <param name="BaudiosMinimo">Velocidad minima anunciada (null si no aplica).</param>
/// <param name="BaudiosMaximo">Velocidad maxima anunciada (null si no aplica).</param>
/// <param name="BitsDeDatos">Bits de datos anunciados.</param>
/// <param name="Paridad">Paridad anunciada.</param>
/// <param name="BitsDeParada">Bits de parada anunciados.</param>
/// <param name="ControlFlujo">Control de flujo anunciado.</param>
/// <param name="PuedeActivarPttPorCat">True si el modelo sabe activar el PTT por CAT.</param>
/// <param name="SoportaSplit">True si el modelo soporta split por VFO.</param>
/// <param name="LeeSwr">True si el modelo informa del SWR.</param>
/// <param name="LeeAlc">True si el modelo informa del ALC.</param>
public sealed record CapacidadesModelo(
    int IdHamlib,
    string Nombre,
    string Fabricante,
    EstabilidadModelo Estabilidad,
    TipoPuertoModelo TipoPuerto,
    int? BaudiosMinimo,
    int? BaudiosMaximo,
    int? BitsDeDatos,
    ParidadSerie? Paridad,
    int? BitsDeParada,
    ControlFlujoSerie? ControlFlujo,
    bool PuedeActivarPttPorCat,
    bool SoportaSplit,
    bool LeeSwr,
    bool LeeAlc);
