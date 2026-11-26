using System.Globalization;

namespace RadioAficionado.Compartido.Plataforma;

/// <summary>
/// Retencion de copias por antiguedad: se conservan la mas reciente de cada uno de los ultimos N dias (con copias), de las ultimas N semanas y de los
/// ultimos N meses; el resto se puede borrar. La copia mas reciente nunca se borra.
/// </summary>
public static class PoliticaRetencionCopias
{
    /// <summary>Elige las copias que se conservan.</summary>
    /// <param name="fechas">Fechas (UTC) de las copias existentes.</param>
    /// <param name="diarias">Dias con copia que se conservan (0 o mas).</param>
    /// <param name="semanales">Semanas que se conservan (0 o mas).</param>
    /// <param name="mensuales">Meses que se conservan (0 o mas).</param>
    /// <returns>Conjunto de fechas a conservar.</returns>
    public static IReadOnlySet<DateTimeOffset> Conservar(IEnumerable<DateTimeOffset> fechas, int diarias, int semanales, int mensuales)
    {
        ArgumentNullException.ThrowIfNull(fechas);
        List<DateTimeOffset> ordenadas = fechas.OrderByDescending(f => f).ToList();
        HashSet<DateTimeOffset> conservar = [];
        if (ordenadas.Count == 0)
        {
            return conservar;
        }

        conservar.Add(ordenadas[0]);
        Elegir(ordenadas, Math.Max(0, diarias), f => f.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture), conservar);
        Elegir(ordenadas, Math.Max(0, semanales), f => ISOWeek.GetYear(f.UtcDateTime) + "-" + ISOWeek.GetWeekOfYear(f.UtcDateTime), conservar);
        Elegir(ordenadas, Math.Max(0, mensuales), f => f.UtcDateTime.ToString("yyyyMM", CultureInfo.InvariantCulture), conservar);
        return conservar;
    }

    private static void Elegir(List<DateTimeOffset> ordenadasDesc, int cuantos, Func<DateTimeOffset, string> clave, HashSet<DateTimeOffset> destino)
    {
        HashSet<string> vistas = [];
        foreach (DateTimeOffset fecha in ordenadasDesc)
        {
            if (vistas.Count >= cuantos)
            {
                return;
            }

            if (vistas.Add(clave(fecha)))
            {
                destino.Add(fecha);
            }
        }
    }
}
