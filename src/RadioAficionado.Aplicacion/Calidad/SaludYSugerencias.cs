using RadioAficionado.Dominio.Calidad;

namespace RadioAficionado.Aplicacion.Calidad;

/// <summary>Sugerencia de cambiar el motor de un modo (nunca se aplica sola).</summary>
/// <param name="Modo">Modo.</param>
/// <param name="Sugerido">Motor sugerido.</param>
/// <param name="DiferenciaPuntos">Diferencia de recuperacion en puntos porcentuales a favor del sugerido.</param>
/// <param name="Motivo">Codigo del motivo (<c>recupera_mas</c> o <c>propio_no_disponible</c>).</param>
public sealed record SugerenciaMotor(string Modo, MotorDecodificacion Sugerido, double DiferenciaPuntos, string Motivo);

/// <summary>Sugiere el motor externo cuando un informe muestra que recupera al menos N puntos porcentuales mas que el propio.</summary>
public static class SugeridorMotor
{
    /// <summary>Umbral por defecto en puntos porcentuales (configurable).</summary>
    public const double UmbralPorDefecto = 5.0;

    /// <summary>Calcula las sugerencias a partir de un informe.</summary>
    /// <param name="informe">Informe.</param>
    /// <param name="externoDisponible">True si hay motor externo.</param>
    /// <param name="umbralPuntos">Umbral en puntos porcentuales.</param>
    /// <returns>Sugerencias (puede estar vacia).</returns>
    public static IReadOnlyList<SugerenciaMotor> Sugerir(InformeCalidad informe, bool externoDisponible, double umbralPuntos = UmbralPorDefecto)
    {
        ArgumentNullException.ThrowIfNull(informe);
        List<SugerenciaMotor> sugerencias = new();
        if (!externoDisponible)
        {
            return sugerencias;
        }

        foreach (IGrouping<string, ResumenModo> grupo in informe.Modos.Where(m => m.TipoReferencia != TiposReferencia.Viva).GroupBy(m => m.Modo).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            ResumenModo? externo = grupo.Where(m => m.Fuente == FuentesMedicion.Externo && m.Estado == EstadosMedicion.Medido && m.Recuperacion is not null).OrderByDescending(m => m.Referencia).FirstOrDefault();
            ResumenModo? propio = grupo.Where(m => m.Fuente == FuentesMedicion.Propio && m.Material == externo?.Material && m.TipoReferencia == externo.TipoReferencia).FirstOrDefault();
            if (externo is null || propio is null)
            {
                continue;
            }

            if (propio.Estado != EstadosMedicion.Medido)
            {
                sugerencias.Add(new SugerenciaMotor(grupo.Key, MotorDecodificacion.ExternoWsjtx, Math.Round((externo.Recuperacion ?? 0) * 100, 1), "propio_no_disponible"));
            }
            else if (propio.Recuperacion is not null)
            {
                double diferencia = Math.Round(((externo.Recuperacion ?? 0) - propio.Recuperacion.Value) * 100, 1);
                if (diferencia >= umbralPuntos)
                {
                    sugerencias.Add(new SugerenciaMotor(grupo.Key, MotorDecodificacion.ExternoWsjtx, diferencia, "recupera_mas"));
                }
            }
        }

        return sugerencias;
    }
}

/// <summary>Aviso de salud de la decodificacion en vivo.</summary>
/// <param name="Banda">Banda afectada.</param>
/// <param name="HoraUtc">Hora UTC del dia.</param>
/// <param name="Actual">Mensajes del ultimo periodo.</param>
/// <param name="Media">Media del usuario en esa banda y hora.</param>
public sealed record AvisoSalud(string Banda, int HoraUtc, int Actual, double Media);

/// <summary>Estado de salud de una banda y hora.</summary>
/// <param name="Banda">Banda.</param>
/// <param name="HoraUtc">Hora UTC.</param>
/// <param name="Periodos">Periodos registrados.</param>
/// <param name="Media">Media de mensajes por periodo.</param>
/// <param name="Consecutivos">Periodos seguidos por debajo de la mitad de la media.</param>
public sealed record EstadoSalud(string Banda, int HoraUtc, int Periodos, double Media, int Consecutivos);

/// <summary>
/// Compara la tasa de decodificacion de cada periodo con la media del propio usuario en esa banda y hora. Si cae por debajo de la mitad
/// durante tres periodos seguidos avisa (causas habituales: antena, nivel de audio o reloj).
/// </summary>
public sealed class MonitorSaludDecodificacion
{
    /// <summary>Periodos seguidos bajos que disparan el aviso.</summary>
    public const int PeriodosParaAviso = 3;

    /// <summary>Periodos minimos de historia antes de poder avisar.</summary>
    public const int HistoriaMinima = 10;

    private readonly object _bloqueo = new();
    private readonly Dictionary<(string Banda, int Hora), (int Periodos, long Suma, int Consecutivos)> _datos = new();

    /// <summary>Registra los mensajes de un periodo.</summary>
    /// <param name="banda">Banda actual.</param>
    /// <param name="horaUtc">Hora UTC (0 a 23).</param>
    /// <param name="mensajes">Mensajes decodificados en el periodo.</param>
    /// <returns>Aviso si procede (se emite una vez al alcanzar los periodos seguidos).</returns>
    public AvisoSalud? RegistrarPeriodo(string banda, int horaUtc, int mensajes)
    {
        lock (_bloqueo)
        {
            (string, int) clave = (banda, horaUtc);
            _datos.TryGetValue(clave, out (int Periodos, long Suma, int Consecutivos) d);
            double media = d.Periodos == 0 ? 0 : (double)d.Suma / d.Periodos;
            bool bajo = d.Periodos >= HistoriaMinima && mensajes < media / 2.0;
            int consecutivos = bajo ? d.Consecutivos + 1 : 0;

            // Los periodos bajos no entran en la media: un fallo prolongado no la arrastra hacia abajo.
            (int Periodos, long Suma) acumulado = bajo ? (d.Periodos, d.Suma) : (d.Periodos + 1, d.Suma + mensajes);
            _datos[clave] = (acumulado.Periodos, acumulado.Suma, consecutivos);
            return bajo && consecutivos == PeriodosParaAviso ? new AvisoSalud(banda, horaUtc, mensajes, Math.Round(media, 2)) : null;
        }
    }

    /// <summary>Estado actual de todas las bandas y horas con datos.</summary>
    /// <returns>Estados ordenados por banda y hora.</returns>
    public IReadOnlyList<EstadoSalud> Estados()
    {
        lock (_bloqueo)
        {
            return _datos
                .OrderBy(p => p.Key.Banda, StringComparer.Ordinal)
                .ThenBy(p => p.Key.Hora)
                .Select(p => new EstadoSalud(p.Key.Banda, p.Key.Hora, p.Value.Periodos, p.Value.Periodos == 0 ? 0 : Math.Round((double)p.Value.Suma / p.Value.Periodos, 2), p.Value.Consecutivos))
                .ToList();
        }
    }
}
