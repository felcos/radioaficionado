using System.Globalization;
using System.Text;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>Lectura, redondeo y nombre de banda de las frecuencias que teclea el usuario.</summary>
public static class AnalizadorFrecuencia
{
    /// <summary>Frecuencia minima admitida (10 kHz).</summary>
    public const long MinimaHz = 10_000;

    /// <summary>Frecuencia maxima admitida (6 GHz).</summary>
    public const long MaximaHz = 6_000_000_000;

    /// <summary>Pasos de sintonia disponibles, de 10 Hz a 100 kHz.</summary>
    public static readonly IReadOnlyList<int> PasosHz = new[] { 10, 50, 100, 500, 1_000, 2_500, 5_000, 10_000, 25_000, 100_000 };

    private static readonly (string Nombre, long Desde, long Hasta)[] _bandas =
    {
        ("2200 m", 135_700, 137_800), ("630 m", 472_000, 479_000), ("160 m", 1_800_000, 2_000_000), ("80 m", 3_500_000, 4_000_000),
        ("60 m", 5_250_000, 5_450_000), ("40 m", 7_000_000, 7_300_000), ("30 m", 10_100_000, 10_150_000), ("20 m", 14_000_000, 14_350_000),
        ("17 m", 18_068_000, 18_168_000), ("15 m", 21_000_000, 21_450_000), ("12 m", 24_890_000, 24_990_000), ("10 m", 28_000_000, 29_700_000),
        ("6 m", 50_000_000, 54_000_000), ("4 m", 70_000_000, 70_500_000), ("2 m", 144_000_000, 148_000_000), ("70 cm", 430_000_000, 440_000_000),
        ("23 cm", 1_240_000_000, 1_300_000_000)
    };

    /// <summary>Bandas que se ofrecen para saltar directamente: nombre y frecuencia de llamada habitual en digitales.</summary>
    public static readonly IReadOnlyList<(string Nombre, long FrecuenciaHz)> BandasRapidas = new[]
    {
        ("160 m", 1_840_000L), ("80 m", 3_573_000L), ("60 m", 5_357_000L), ("40 m", 7_074_000L), ("30 m", 10_136_000L), ("20 m", 14_074_000L),
        ("17 m", 18_100_000L), ("15 m", 21_074_000L), ("12 m", 24_915_000L), ("10 m", 28_074_000L), ("6 m", 50_313_000L)
    };

    /// <summary>
    /// Interpreta lo que escribe el usuario: <c>14.074</c> (MHz), <c>14074k</c> o <c>14074 kHz</c>, <c>14.074.000</c> o
    /// <c>14074000</c> (Hz), <c>14,074 MHz</c>.
    /// </summary>
    /// <param name="texto">Texto.</param>
    /// <param name="hz">Frecuencia en Hz si es valida.</param>
    /// <returns>true si es una frecuencia valida dentro del rango.</returns>
    public static bool TryParse(string? texto, out long hz)
    {
        hz = 0;
        if (string.IsNullOrWhiteSpace(texto) || texto.Length > 24)
        {
            return false;
        }

        string t = texto.Trim().ToLowerInvariant().Replace(" ", string.Empty).Replace(' ', ' ').Replace(" ", string.Empty);
        double multiplicador = 0;
        foreach ((string sufijo, double factor) in new[] { ("mhz", 1e6), ("khz", 1e3), ("ghz", 1e9), ("hz", 1.0), ("m", 1e6), ("k", 1e3), ("g", 1e9) })
        {
            if (t.EndsWith(sufijo, StringComparison.Ordinal))
            {
                multiplicador = factor;
                t = t[..^sufijo.Length];
                break;
            }
        }

        if (t.Contains("..", StringComparison.Ordinal) || t.Contains(",,", StringComparison.Ordinal) || t.Contains(".,", StringComparison.Ordinal) || t.Contains(",.", StringComparison.Ordinal))
        {
            return false;
        }

        if (t.Count(c => c == '.') > 1)
        {
            t = t.Replace(".", string.Empty);
        }
        else if ((t.Contains(',') && t.Contains('.')) || t.Count(c => c == ',') > 1)
        {
            t = t.Replace(",", string.Empty);
        }

        t = t.Replace(',', '.');
        if (t.Length == 0 || !double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double valor) || valor <= 0 || double.IsInfinity(valor))
        {
            return false;
        }

        if (multiplicador == 0)
        {
            multiplicador = valor < 1_000 ? 1e6 : valor < 1_000_000 ? 1e3 : 1.0;
        }

        double resultado = Math.Round(valor * multiplicador);
        if (resultado < MinimaHz || resultado > MaximaHz)
        {
            return false;
        }

        hz = (long)resultado;
        return true;
    }

    /// <summary>Redondea una frecuencia al paso mas cercano.</summary>
    /// <param name="hz">Frecuencia.</param>
    /// <param name="pasoHz">Paso en Hz (minimo 1).</param>
    /// <returns>Frecuencia redondeada.</returns>
    public static long Redondear(long hz, int pasoHz)
    {
        long paso = Math.Max(1, pasoHz);
        return (long)Math.Round(hz / (double)paso, MidpointRounding.AwayFromZero) * paso;
    }

    /// <summary>Nombre de la banda de radioaficion a la que pertenece la frecuencia, o cadena vacia.</summary>
    /// <param name="hz">Frecuencia.</param>
    /// <returns>Nombre de la banda.</returns>
    public static string Banda(long hz)
    {
        foreach ((string nombre, long desde, long hasta) in _bandas)
        {
            if (hz >= desde && hz <= hasta)
            {
                return nombre;
            }
        }

        return string.Empty;
    }

    /// <summary>Formatea la frecuencia con puntos de millares (14.074.000).</summary>
    /// <param name="hz">Frecuencia.</param>
    /// <returns>Texto.</returns>
    public static string Formatear(long hz) => hz.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');
}

/// <summary>Paleta de colores del waterfall construida con las paradas del tema activo (sin colores fijos).</summary>
public static class PaletaWaterfall
{
    /// <summary>Interpola las paradas (de senal baja a alta) en una tabla de 256 colores ARGB.</summary>
    /// <param name="paradas">Colores ARGB de las paradas (al menos una).</param>
    /// <returns>Tabla de 256 entradas.</returns>
    public static uint[] Construir(IReadOnlyList<uint> paradas)
    {
        ArgumentNullException.ThrowIfNull(paradas);
        uint[] tabla = new uint[256];
        if (paradas.Count == 0)
        {
            return tabla;
        }

        if (paradas.Count == 1)
        {
            Array.Fill(tabla, paradas[0]);
            return tabla;
        }

        for (int i = 0; i < 256; i++)
        {
            double posicion = i / 255.0 * (paradas.Count - 1);
            int bajo = Math.Min((int)posicion, paradas.Count - 2);
            double fraccion = posicion - bajo;
            tabla[i] = Mezclar(paradas[bajo], paradas[bajo + 1], fraccion);
        }

        return tabla;
    }

    private static uint Mezclar(uint a, uint b, double t)
    {
        uint Canal(int desplazamiento)
        {
            double ca = (a >> desplazamiento) & 0xFF;
            double cb = (b >> desplazamiento) & 0xFF;
            return (uint)Math.Round(ca + ((cb - ca) * t));
        }

        return (Canal(24) << 24) | (Canal(16) << 16) | (Canal(8) << 8) | Canal(0);
    }

    /// <summary>Convierte el indice de un punto horizontal (0 a 1) del waterfall en frecuencia.</summary>
    /// <param name="fraccion">Posicion horizontal normalizada (0 a 1).</param>
    /// <param name="frecuenciaMinHz">Frecuencia del primer bin.</param>
    /// <param name="resolucionHz">Hz por bin.</param>
    /// <param name="bins">Numero de bins.</param>
    /// <returns>Frecuencia en Hz.</returns>
    public static long FrecuenciaDeFraccion(double fraccion, long frecuenciaMinHz, double resolucionHz, int bins)
    {
        double f = Math.Clamp(fraccion, 0.0, 1.0);
        return frecuenciaMinHz + (long)Math.Round(f * Math.Max(0, bins - 1) * resolucionHz);
    }
}

/// <summary>Una decodificacion mostrada en la lista del movil.</summary>
/// <param name="HoraUtc">Hora de llegada.</param>
/// <param name="Modo">Modo (FT8, CW...).</param>
/// <param name="FrecuenciaHz">Frecuencia de dial de la radio al llegar.</param>
/// <param name="Banda">Banda al llegar.</param>
/// <param name="Texto">Texto decodificado.</param>
/// <param name="Indicativo">Indicativo del emisor, si lo hay.</param>
/// <param name="Snr">Relacion senal/ruido.</param>
/// <param name="FrecuenciaAudioHz">Tono de audio.</param>
public sealed record FilaDecodificacion(DateTime HoraUtc, string Modo, long FrecuenciaHz, string Banda, string Texto, string? Indicativo, int Snr, int FrecuenciaAudioHz)
{
    /// <summary>true si el mensaje es una llamada general (empieza por CQ).</summary>
    public bool EsCq => Texto.TrimStart().StartsWith("CQ", StringComparison.OrdinalIgnoreCase);

    /// <summary>Linea de texto de la fila (hora, modo, banda, SNR y texto).</summary>
    public string Linea => string.Create(
        CultureInfo.InvariantCulture,
        $"{HoraUtc:HH:mm:ss} {Modo,-6} {(string.IsNullOrEmpty(Banda) ? "-" : Banda),-6} {Snr,4} {FrecuenciaAudioHz,5} {Texto}");
}

/// <summary>Filtros de la lista de decodificaciones: todos los activos deben cumplirse.</summary>
public static class FiltroDecodificaciones
{
    /// <summary>Comprueba si una fila cumple los filtros activos.</summary>
    /// <param name="fila">Fila.</param>
    /// <param name="indicativo">Texto contenido en el indicativo o el mensaje (vacio = sin filtro).</param>
    /// <param name="banda">Banda exacta (null o vacio = todas).</param>
    /// <param name="modo">Modo exacto (null o vacio = todos).</param>
    /// <param name="soloCq">true para mostrar solo las llamadas CQ.</param>
    /// <returns>true si se muestra.</returns>
    public static bool Cumple(FilaDecodificacion fila, string? indicativo, string? banda, string? modo, bool soloCq)
    {
        if (!string.IsNullOrWhiteSpace(indicativo))
        {
            string buscado = indicativo.Trim();
            bool enIndicativo = fila.Indicativo?.Contains(buscado, StringComparison.OrdinalIgnoreCase) == true;
            if (!enIndicativo && !fila.Texto.Contains(buscado, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(banda) && !string.Equals(fila.Banda, banda, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(modo) && !string.Equals(fila.Modo, modo, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !soloCq || fila.EsCq;
    }

    /// <summary>Exporta las filas visibles como texto plano, una por linea.</summary>
    /// <param name="filas">Filas.</param>
    /// <returns>Texto.</returns>
    public static string Exportar(IEnumerable<FilaDecodificacion> filas)
    {
        StringBuilder texto = new();
        foreach (FilaDecodificacion fila in filas)
        {
            texto.AppendLine(fila.Linea);
        }

        return texto.ToString();
    }
}
