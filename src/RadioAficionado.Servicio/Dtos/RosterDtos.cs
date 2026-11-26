using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Servicio.Interoperabilidad;

namespace RadioAficionado.Servicio.Dtos;

/// <summary>Una estacion del roster para la interfaz web (los nombres de campo son los del JSON).</summary>
public sealed record EstacionRosterDto(
    string Clave,
    string Indicativo,
    string? Destinatario,
    string Banda,
    string Modo,
    string Origen,
    int Snr,
    double DeltaTiempo,
    int FrecuenciaAudioHz,
    DateTimeOffset PrimeraVez,
    DateTimeOffset UltimaVez,
    int EdadSegundos,
    int Veces,
    string Mensaje,
    bool EsCq,
    string ModificadorCq,
    string? RegionCq,
    string? Entidad,
    string? PrefijoEntidad,
    bool EntidadDesconocida,
    int? ZonaCq,
    bool ZonaSegura,
    string? Cuadricula,
    string? Continente,
    IReadOnlyList<string> Categorias,
    bool EsNecesaria,
    bool ConfirmacionDisponible,
    double? DistanciaKm,
    double? RumboGrados,
    double? Latitud,
    double? Longitud,
    bool Resaltada,
    bool PuedeResponderPorUdp)
{
    /// <summary>Convierte una estacion del roster.</summary>
    /// <param name="estacion">Estacion.</param>
    /// <param name="ahora">Hora actual (para la edad).</param>
    public static EstacionRosterDto Desde(EstacionRoster estacion, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(estacion);
        NecesidadIndicativo n = estacion.Necesidad;
        return new EstacionRosterDto(
            estacion.Clave,
            estacion.Indicativo,
            estacion.Destinatario,
            ((BandaRadio?)estacion.Banda).ObtenerEtiqueta(),
            estacion.Modo?.ToString() ?? string.Empty,
            estacion.Origen,
            estacion.Snr,
            estacion.DeltaTiempo,
            estacion.FrecuenciaAudioHz,
            estacion.PrimeraVez,
            estacion.UltimaVez,
            (int)Math.Max(0, (ahora - estacion.UltimaVez).TotalSeconds),
            estacion.Veces,
            estacion.Mensaje,
            estacion.Cq.EsCq,
            estacion.Cq.Modificador.ToString(),
            estacion.Cq.Region,
            n.Entidad?.Nombre,
            n.Entidad?.Prefijo,
            n.EntidadDesconocida,
            n.ZonaCq,
            n.ZonaSegura,
            n.Cuadricula,
            n.Continente,
            n.Categorias.Select(c => c.ToString()).ToList(),
            n.EsNecesaria,
            n.ConfirmacionDisponible,
            estacion.DistanciaKm,
            estacion.RumboGrados,
            estacion.Latitud,
            estacion.Longitud,
            estacion.Resaltada,
            estacion.Udp is not null);
    }
}

/// <summary>Aviso de que aparecio una estacion que aporta una necesidad elegida.</summary>
/// <param name="Indicativo">Indicativo de la estacion.</param>
/// <param name="Banda">Banda.</param>
/// <param name="Categorias">Categorias de necesidad.</param>
/// <param name="Sonido">Si el aviso debe sonar.</param>
public sealed record AvisoRosterDto(string Indicativo, string Banda, IReadOnlyList<string> Categorias, bool Sonido);

/// <summary>Linea del monitor de UDP para la interfaz.</summary>
public sealed record EntradaMonitorDto(long Numero, DateTimeOffset Hora, string Direccion, string Tipo, string Remoto, int Bytes, string Resumen)
{
    /// <summary>Convierte una entrada del monitor (sin los bytes originales).</summary>
    /// <param name="entrada">Entrada.</param>
    public static EntradaMonitorDto Desde(EntradaMonitorUdp entrada)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        return new EntradaMonitorDto(entrada.Numero, entrada.Hora, entrada.Direccion, entrada.Tipo, entrada.Remoto, entrada.Bytes, entrada.Resumen);
    }
}
