namespace RadioAficionado.Dominio.Calidad;

/// <summary>Direccion de una linea del historial de WSJT-X.</summary>
public enum DireccionHistorial
{
    /// <summary>Recepcion.</summary>
    Rx = 0,

    /// <summary>Transmision.</summary>
    Tx = 1
}

/// <summary>Una linea valida del historial de WSJT-X (<c>ALL.TXT</c> o <c>ALL_WSPR.TXT</c>).</summary>
/// <param name="IdPeriodo">Periodo <c>YYMMDD_HHMMSS</c>.</param>
/// <param name="FrecuenciaDialMHz">Frecuencia de dial en MHz.</param>
/// <param name="Direccion">Recepcion o transmision.</param>
/// <param name="Modo">Modo tal como lo escribe WSJT-X (FT8, FT4, MSK144, WSPR...).</param>
/// <param name="Snr">SNR en dB.</param>
/// <param name="DeltaTiempo">DT en segundos.</param>
/// <param name="FrecuenciaAudioHz">Frecuencia de audio en Hz.</param>
/// <param name="Texto">Texto del mensaje.</param>
/// <param name="IndicativoOrigen">En las lineas Tx, el indicativo que transmitio (permite marcar mensajes de otro indicativo propio).</param>
public sealed record LineaHistorial(
    string IdPeriodo,
    double FrecuenciaDialMHz,
    DireccionHistorial Direccion,
    string Modo,
    int Snr,
    double DeltaTiempo,
    int FrecuenciaAudioHz,
    string Texto,
    string? IndicativoOrigen);

/// <summary>Resumen de una importacion de historial.</summary>
/// <param name="Lineas">Lineas leidas (no vacias).</param>
/// <param name="Validas">Lineas nuevas guardadas.</param>
/// <param name="Descartadas">Lineas no validas.</param>
/// <param name="Duplicadas">Lineas ya importadas antes (o repetidas en el mismo fichero).</param>
/// <param name="MotivosDescarte">Descartes por motivo (codigo).</param>
public sealed record ResumenImportacion(int Lineas, int Validas, int Descartadas, int Duplicadas, IReadOnlyDictionary<string, int> MotivosDescarte);

/// <summary>Dia con historial importado.</summary>
/// <param name="Dia">Fecha (UTC).</param>
/// <param name="Rx">Lineas de recepcion.</param>
/// <param name="Tx">Lineas de transmision.</param>
public sealed record DiaHistorial(DateOnly Dia, int Rx, int Tx);

/// <summary>Almacen del historial importado de WSJT-X (idempotente: importar dos veces no duplica).</summary>
public interface IAlmacenHistorialWsjtx
{
    /// <summary>Anade lineas ya validadas, descartando las repetidas.</summary>
    /// <param name="lineas">Lineas validas.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Cuantas se guardaron y cuantas eran duplicadas.</returns>
    Task<(int Nuevas, int Duplicadas)> AgregarAsync(IReadOnlyList<LineaHistorial> lineas, CancellationToken ct = default);

    /// <summary>Lista los dias con historial.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Dias ordenados.</returns>
    Task<IReadOnlyList<DiaHistorial>> ListarDiasAsync(CancellationToken ct = default);

    /// <summary>Consulta las lineas de un dia.</summary>
    /// <param name="dia">Dia (UTC).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lineas del dia, ordenadas por periodo.</returns>
    Task<IReadOnlyList<LineaHistorial>> ConsultarDiaAsync(DateOnly dia, CancellationToken ct = default);

    /// <summary>Consulta todas las lineas de recepcion de un modo.</summary>
    /// <param name="modo">Modo tal como lo escribe WSJT-X (FT8...).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lineas Rx ordenadas por periodo.</returns>
    Task<IReadOnlyList<LineaHistorial>> ConsultarRxPorModoAsync(string modo, CancellationToken ct = default);
}
