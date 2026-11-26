using RadioAficionado.Dominio.Dxcc;

namespace RadioAficionado.Dominio.Interoperabilidad;

/// <summary>Categoria de necesidad o de estado de una estacion respecto al logbook del usuario.</summary>
public enum CategoriaNecesidad
{
    /// <summary>La entidad DXCC nunca se ha trabajado.</summary>
    EntidadNueva,

    /// <summary>La entidad esta trabajada pero no en la banda actual.</summary>
    EntidadNuevaEnBanda,

    /// <summary>La entidad esta trabajada pero no en el modo actual.</summary>
    EntidadNuevaEnModo,

    /// <summary>La zona CQ no esta trabajada (solo si la zona es segura).</summary>
    ZonaCqNueva,

    /// <summary>La cuadricula de 4 caracteres no esta trabajada.</summary>
    CuadriculaNueva,

    /// <summary>La cuadricula esta trabajada pero no en la banda actual.</summary>
    CuadriculaNuevaEnBanda,

    /// <summary>El continente no esta trabajado.</summary>
    ContinenteNuevo,

    /// <summary>El indicativo ya esta trabajado en la banda y el modo actuales.</summary>
    YaTrabajado,

    /// <summary>El indicativo ya esta confirmado (confirmacion real, nunca el indicador de sincronizacion).</summary>
    YaConfirmado
}

/// <summary>Modificador de una llamada CQ.</summary>
public enum ModificadorCq
{
    /// <summary>CQ sin modificador.</summary>
    Ninguno,

    /// <summary>CQ DX.</summary>
    Dx,

    /// <summary>CQ POTA (activador de Parks on the Air).</summary>
    Pota,

    /// <summary>CQ SOTA (activador de Summits on the Air).</summary>
    Sota,

    /// <summary>CQ TEST (concurso).</summary>
    Test,

    /// <summary>CQ dirigido a una region (EU, NA, AS...).</summary>
    Region
}

/// <summary>Resultado de analizar un mensaje como llamada CQ.</summary>
/// <param name="EsCq">El mensaje es una llamada general (CQ o QRZ).</param>
/// <param name="Modificador">Modificador reconocido.</param>
/// <param name="Region">Texto de la region o del modificador libre (por ejemplo "EU"), si procede.</param>
public sealed record InfoCq(bool EsCq, ModificadorCq Modificador, string? Region)
{
    /// <summary>Valor para un mensaje que no es CQ.</summary>
    public static InfoCq NoEsCq { get; } = new(false, ModificadorCq.Ninguno, null);
}

/// <summary>Resultado de resolver la entidad de un indicativo.</summary>
/// <param name="Entidad">Entidad o null si no se pudo determinar.</param>
/// <param name="ZonaCq">Zona CQ, si se conoce.</param>
/// <param name="ZonaItu">Zona ITU, si se conoce.</param>
/// <param name="Continente">Continente (AF, AN, AS, EU, NA, OC, SA), si se conoce.</param>
/// <param name="ZonaSegura">False cuando la entidad abarca varias zonas y no hay dato exacto: no se afirma "zona nueva".</param>
/// <param name="Origen">Origen del dato: "catalogo" o "prefijos".</param>
public sealed record ResultadoEntidad(
    EntidadDxcc? Entidad,
    int? ZonaCq,
    int? ZonaItu,
    string? Continente,
    bool ZonaSegura,
    string Origen)
{
    /// <summary>Resultado de entidad desconocida.</summary>
    public static ResultadoEntidad Desconocida { get; } = new(null, null, null, null, false, "ninguno");
}

/// <summary>Necesidades calculadas para un indicativo.</summary>
/// <param name="Indicativo">Indicativo evaluado.</param>
/// <param name="Entidad">Entidad, o null si es desconocida.</param>
/// <param name="EntidadDesconocida">No se pudo determinar la entidad (no se marca como nueva).</param>
/// <param name="ZonaCq">Zona CQ si se conoce.</param>
/// <param name="ZonaSegura">La zona es fiable.</param>
/// <param name="Cuadricula">Cuadricula de 4 caracteres si se conoce.</param>
/// <param name="Continente">Continente si se conoce.</param>
/// <param name="Categorias">Categorias aplicables.</param>
/// <param name="ConfirmacionDisponible">Hay datos de confirmacion; si no, solo se distingue "trabajado".</param>
public sealed record NecesidadIndicativo(
    string Indicativo,
    EntidadDxcc? Entidad,
    bool EntidadDesconocida,
    int? ZonaCq,
    bool ZonaSegura,
    string? Cuadricula,
    string? Continente,
    IReadOnlyList<CategoriaNecesidad> Categorias,
    bool ConfirmacionDisponible)
{
    /// <summary>True si aporta algo nuevo (cualquier categoria distinta de "ya trabajado" y "ya confirmado").</summary>
    public bool EsNecesaria => Categorias.Any(c => c is not (CategoriaNecesidad.YaTrabajado or CategoriaNecesidad.YaConfirmado));

    /// <summary>Indica si incluye la categoria.</summary>
    /// <param name="categoria">Categoria a comprobar.</param>
    public bool Tiene(CategoriaNecesidad categoria) => Categorias.Contains(categoria);
}
