using RadioAficionado.Dominio.Contests;

namespace RadioAficionado.Dominio.ServiciosLinea;

/// <summary>Un concurso del calendario.</summary>
/// <param name="Id">Identificador estable (derivado del nombre y el inicio).</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="InicioUtc">Inicio en UTC.</param>
/// <param name="FinUtc">Fin en UTC.</param>
/// <param name="Bandas">Bandas (vacio = no indicadas).</param>
/// <param name="Modos">Modos (vacio = no indicados).</param>
/// <param name="UrlReglas">Enlace a las reglas.</param>
/// <param name="Fuente">Fuente (atribucion).</param>
/// <param name="ObtenidoEn">Fecha de obtencion.</param>
/// <param name="TipoModoConcurso">Tipo soportado por el modo concurso (nulo si no lo hay).</param>
public sealed record EntradaCalendarioConcurso(
    string Id,
    string Nombre,
    DateTimeOffset InicioUtc,
    DateTimeOffset FinUtc,
    IReadOnlyList<string> Bandas,
    IReadOnlyList<string> Modos,
    string? UrlReglas,
    string Fuente,
    DateTimeOffset ObtenidoEn,
    TipoContest? TipoModoConcurso);

/// <summary>Cliente del calendario de concursos.</summary>
public interface IClienteCalendarioConcursos
{
    /// <summary>Descarga el calendario.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entradas o fallo controlado.</returns>
    Task<RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>> ObtenerAsync(CancellationToken ct = default);
}

/// <summary>Origen de un spot en la lista unificada.</summary>
public enum OrigenSpot
{
    /// <summary>DX cluster por telnet.</summary>
    Cluster,

    /// <summary>Parks on the Air.</summary>
    Pota,

    /// <summary>Summits on the Air.</summary>
    Sota
}

/// <summary>Spot de una activacion (POTA o SOTA).</summary>
/// <param name="Programa">Programa de origen.</param>
/// <param name="Referencia">Referencia del parque o cumbre.</param>
/// <param name="Activador">Indicativo del activador.</param>
/// <param name="FrecuenciaHz">Frecuencia en hercios.</param>
/// <param name="Modo">Modo.</param>
/// <param name="Hora">Hora UTC del spot.</param>
/// <param name="Nombre">Nombre del parque o cumbre.</param>
/// <param name="Localizador">Cuadricula del parque o cumbre si la publica.</param>
/// <param name="Comentario">Comentario del spot.</param>
public sealed record SpotActivacion(OrigenSpot Programa, string Referencia, string Activador, long FrecuenciaHz, string Modo, DateTimeOffset Hora, string? Nombre, string? Localizador, string? Comentario);

/// <summary>Fuente de spots de activaciones.</summary>
public interface IFuenteSpotsActivaciones
{
    /// <summary>Origen que produce.</summary>
    OrigenSpot Programa { get; }

    /// <summary>Descarga los spots vigentes.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Spots o fallo controlado.</returns>
    Task<RespuestaFuente<IReadOnlyList<SpotActivacion>>> ObtenerAsync(CancellationToken ct = default);
}

/// <summary>Lo que le falta al usuario de un spot.</summary>
public enum NecesidadSpot
{
    /// <summary>Entidad DXCC no trabajada.</summary>
    EntidadNueva,

    /// <summary>Entidad trabajada pero no en esta banda.</summary>
    BandaNueva,

    /// <summary>Parque no trabajado.</summary>
    ParqueNuevo,

    /// <summary>Cumbre no trabajada.</summary>
    CumbreNueva,

    /// <summary>Isla no trabajada.</summary>
    IslaNueva,

    /// <summary>Prefijo de CQ WPX no trabajado.</summary>
    PrefijoNuevo
}

/// <summary>Entrada de la lista unificada de spots.</summary>
/// <param name="Indicativo">Indicativo del DX o activador.</param>
/// <param name="FrecuenciaHz">Frecuencia.</param>
/// <param name="Modo">Modo (puede estar vacio).</param>
/// <param name="Hora">Hora UTC del ultimo spot.</param>
/// <param name="Origenes">Fuentes que lo han publicado.</param>
/// <param name="Referencia">Referencia de parque o cumbre.</param>
/// <param name="Nombre">Nombre del parque o cumbre.</param>
/// <param name="Comentario">Comentario.</param>
/// <param name="Localizador">Cuadricula del lugar si se conoce.</param>
/// <param name="DistanciaKm">Distancia desde la cuadricula propia.</param>
/// <param name="RumboGrados">Rumbo desde la cuadricula propia (no mueve ningun rotor).</param>
/// <param name="Necesidades">Lo que le falta al usuario.</param>
/// <param name="Banda">Banda del spot.</param>
public sealed record SpotUnificado(
    string Indicativo,
    long FrecuenciaHz,
    string Modo,
    DateTimeOffset Hora,
    IReadOnlyList<OrigenSpot> Origenes,
    string? Referencia,
    string? Nombre,
    string? Comentario,
    string? Localizador,
    double? DistanciaKm,
    double? RumboGrados,
    IReadOnlyList<NecesidadSpot> Necesidades,
    string? Banda);
