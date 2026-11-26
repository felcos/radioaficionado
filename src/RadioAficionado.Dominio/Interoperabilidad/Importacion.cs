namespace RadioAficionado.Dominio.Interoperabilidad;

/// <summary>Un contacto que llega de otra aplicacion (UDP de WSJT-X, N1MM+, ADIF).</summary>
/// <param name="Indicativo">Indicativo contactado.</param>
/// <param name="IndicativoPropio">Indicativo de la estacion propia segun la aplicacion origen; vacio para usar el configurado.</param>
/// <param name="Inicio">Inicio del contacto (UTC).</param>
/// <param name="Fin">Fin del contacto (UTC), si se conoce.</param>
/// <param name="FrecuenciaHz">Frecuencia en hercios.</param>
/// <param name="Modo">Modo de operacion (por ejemplo "FT8").</param>
/// <param name="SenalEnviada">Reporte enviado.</param>
/// <param name="SenalRecibida">Reporte recibido.</param>
/// <param name="Localizador">Cuadricula del contactado.</param>
/// <param name="PotenciaVatios">Potencia en vatios.</param>
/// <param name="Notas">Comentarios.</param>
/// <param name="Origen">Origen: "udp", "n1mm" o "adif".</param>
public sealed record ContactoEntrante(
    string Indicativo,
    string? IndicativoPropio,
    DateTimeOffset Inicio,
    DateTimeOffset? Fin,
    long FrecuenciaHz,
    string Modo,
    string? SenalEnviada,
    string? SenalRecibida,
    string? Localizador,
    double? PotenciaVatios,
    string? Notas,
    string Origen);

/// <summary>Resultado de incorporar un contacto entrante.</summary>
public enum ResultadoContactoEntrante
{
    /// <summary>Se guardo un contacto nuevo.</summary>
    Guardado,

    /// <summary>Ya existia un contacto equivalente (indicativo, banda, modo y hora con tolerancia).</summary>
    Duplicado,

    /// <summary>Los datos no son validos y se rechazo.</summary>
    Rechazado
}

/// <summary>Detalle del resultado de incorporar un contacto.</summary>
/// <param name="Resultado">Resultado.</param>
/// <param name="Motivo">Explicacion, si fue duplicado o rechazado.</param>
/// <param name="QsoId">Identificador del contacto guardado.</param>
public sealed record DetalleContactoEntrante(ResultadoContactoEntrante Resultado, string? Motivo, Guid? QsoId);

/// <summary>Resumen de una importacion de varios contactos.</summary>
/// <param name="Nuevos">Contactos guardados.</param>
/// <param name="Duplicados">Contactos ya existentes.</param>
/// <param name="Rechazados">Contactos rechazados.</param>
/// <param name="Detalles">Explicacion de cada duplicado o rechazo (acotada).</param>
public sealed record ResumenImportacion(int Nuevos, int Duplicados, int Rechazados, IReadOnlyList<string> Detalles);

/// <summary>Incorpora contactos de otras aplicaciones al logbook sin duplicarlos.</summary>
public interface IServicioImportacionContactos
{
    /// <summary>Incorpora un contacto: detecta duplicados, lo guarda y avisa a los suscriptores.</summary>
    /// <param name="contacto">Contacto entrante.</param>
    /// <param name="tolerancia">Tolerancia de hora para detectar duplicados.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<DetalleContactoEntrante> ImportarContactoAsync(ContactoEntrante contacto, TimeSpan tolerancia, CancellationToken ct);

    /// <summary>Importa un texto ADIF con varios contactos y devuelve el resumen.</summary>
    /// <param name="adif">Texto ADIF.</param>
    /// <param name="origen">Origen para los avisos ("adif" o "udp").</param>
    /// <param name="perfil">Perfil por programa (generico, log4om, wsjtx, n1mm).</param>
    /// <param name="tolerancia">Tolerancia de hora para duplicados.</param>
    /// <param name="ct">Cancelacion.</param>
    Task<ResumenImportacion> ImportarAdifAsync(string adif, string origen, string perfil, TimeSpan tolerancia, CancellationToken ct);
}
