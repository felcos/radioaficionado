namespace RadioAficionado.Compartido.Contratos;

/// <summary>
/// Spot del DX Cluster que el Servicio local retransmite a la Web del propietario (solo lectura).
/// </summary>
/// <param name="Spotteador">Indicativo de quien publica el spot.</param>
/// <param name="Dx">Indicativo spoteado.</param>
/// <param name="FrecuenciaHz">Frecuencia en Hz.</param>
/// <param name="Comentario">Comentario del spot (ya saneado).</param>
/// <param name="HoraUtc">Hora UTC del spot.</param>
public sealed record SpotDxRemotoDto(
    string Spotteador,
    string Dx,
    long FrecuenciaHz,
    string Comentario,
    DateTime HoraUtc);
