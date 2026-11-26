using System.Diagnostics;
using System.Text.Json;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Modelo;

namespace RadioAficionado.PruebasHardware.Medicion;

/// <summary>Veredicto de una medicion contra su umbral.</summary>
public enum VeredictoLatencia
{
    /// <summary>El percentil 95 esta dentro del umbral.</summary>
    Cumple = 0,

    /// <summary>El percentil 95 supera el umbral.</summary>
    NoCumple = 1,

    /// <summary>Menos de 50 muestras validas: no se puede concluir.</summary>
    NoConcluyente = 2
}

/// <summary>Resultado de medir una latencia.</summary>
/// <param name="Intentos">Ciclos intentados.</param>
/// <param name="Validas">Muestras validas.</param>
/// <param name="MedianaMs">Mediana en milisegundos.</param>
/// <param name="P95Ms">Percentil 95 en milisegundos.</param>
/// <param name="UmbralMs">Umbral en milisegundos.</param>
/// <param name="Veredicto">Veredicto.</param>
public sealed record ResultadoLatencia(int Intentos, int Validas, double MedianaMs, double P95Ms, double UmbralMs, VeredictoLatencia Veredicto)
{
    /// <summary>Convierte el resultado en medidas para el informe.</summary>
    /// <param name="prefijo">Prefijo del nombre (por ejemplo frecuencia).</param>
    /// <returns>Lista de medidas.</returns>
    public IReadOnlyList<Medida> ComoMedidas(string prefijo) => new List<Medida>
    {
        new($"{prefijo}_muestras_validas", Validas, "muestras"),
        new($"{prefijo}_mediana", double.IsNaN(MedianaMs) ? 0 : Math.Round(MedianaMs, 2), "ms"),
        new($"{prefijo}_p95", double.IsNaN(P95Ms) ? 0 : Math.Round(P95Ms, 2), "ms"),
        new($"{prefijo}_umbral_p95", UmbralMs, "ms")
    };
}

/// <summary>Mide latencias (mediana y percentil 95) y las compara con los umbrales de los PRP.</summary>
public static class MedidorLatencia
{
    /// <summary>Muestras validas minimas para poder concluir.</summary>
    public const int MuestrasMinimas = 50;

    /// <summary>Umbral del cambio de frecuencia (percentil 95).</summary>
    public const double UmbralFrecuenciaMs = 500;

    /// <summary>Umbral del PTT (percentil 95).</summary>
    public const double UmbralPttMs = 200;

    /// <summary>Umbral de la liberacion del PTT por tarjeta CM108 (percentil 95).</summary>
    public const double UmbralLiberacionCm108Ms = 100;

    /// <summary>Evalua una lista de duraciones validas contra un umbral.</summary>
    /// <param name="validasMs">Duraciones validas en ms.</param>
    /// <param name="intentos">Ciclos intentados.</param>
    /// <param name="umbralMs">Umbral del percentil 95.</param>
    /// <returns>Resultado con veredicto.</returns>
    public static ResultadoLatencia Evaluar(IReadOnlyList<double> validasMs, int intentos, double umbralMs)
    {
        double mediana = Estadistica.Mediana(validasMs);
        double p95 = Estadistica.Percentil(validasMs, 95);
        VeredictoLatencia veredicto = validasMs.Count < MuestrasMinimas
            ? VeredictoLatencia.NoConcluyente
            : p95 > umbralMs ? VeredictoLatencia.NoCumple : VeredictoLatencia.Cumple;
        return new ResultadoLatencia(intentos, validasMs.Count, mediana, p95, umbralMs, veredicto);
    }

    /// <summary>Mide una accion repetida cuyo ciclo devuelve su propia duracion (para medir solo una parte del ciclo).</summary>
    /// <param name="ciclo">Ciclo: devuelve los milisegundos medidos o null si la muestra no es valida.</param>
    /// <param name="muestras">Numero de ciclos a intentar.</param>
    /// <param name="umbralMs">Umbral del percentil 95.</param>
    /// <param name="continuar">Condicion para seguir (por ejemplo, el tope de transmision acumulada); null = siempre.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado con veredicto.</returns>
    public static async Task<ResultadoLatencia> MedirPropioAsync(
        Func<CancellationToken, Task<double?>> ciclo,
        int muestras,
        double umbralMs,
        Func<bool>? continuar,
        CancellationToken ct)
    {
        List<double> validas = new();
        int intentos = 0;
        int total = Math.Max(1, muestras);

        for (int i = 0; i < total; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (continuar is not null && !continuar())
            {
                break;
            }

            intentos++;
            double? ms;
            try
            {
                ms = await ciclo(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                ms = null;
            }

            if (ms is not null)
            {
                validas.Add(ms.Value);
            }
        }

        return Evaluar(validas, intentos, umbralMs);
    }

    /// <summary>Mide una accion repetida (se cronometra todo el ciclo).</summary>
    /// <param name="ciclo">Ciclo a medir: devuelve true si la muestra es valida (por ejemplo, la lectura de comprobacion coincide).</param>
    /// <param name="muestras">Numero de ciclos a intentar.</param>
    /// <param name="umbralMs">Umbral del percentil 95.</param>
    /// <param name="continuar">Condicion para seguir; null = siempre.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado con veredicto.</returns>
    public static Task<ResultadoLatencia> MedirAsync(
        Func<CancellationToken, Task<bool>> ciclo,
        int muestras,
        double umbralMs,
        Func<bool>? continuar,
        CancellationToken ct)
    {
        return MedirPropioAsync(
            async token =>
            {
                long inicio = Stopwatch.GetTimestamp();
                bool valida = await ciclo(token).ConfigureAwait(false);
                double ms = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;
                return valida ? ms : null;
            },
            muestras,
            umbralMs,
            continuar,
            ct);
    }
}

/// <summary>Aviso de regresion de una latencia.</summary>
/// <param name="Anterior">Percentil 95 guardado.</param>
/// <param name="Nuevo">Percentil 95 actual.</param>
/// <param name="Porcentaje">Empeoramiento en porcentaje.</param>
public sealed record RegresionLatencia(double Anterior, double Nuevo, double Porcentaje);

/// <summary>
/// Guarda el ultimo percentil 95 de cada escenario para avisar si empeora mas de un 20 %. Fichero JSON local (no se envia a ningun sitio).
/// </summary>
public sealed class HistorialMedidas
{
    /// <summary>Empeoramiento a partir del cual se avisa (20 %).</summary>
    public const double UmbralRegresionPorcentaje = 20.0;

    private static readonly JsonSerializerOptions _opcionesFichero = new() { WriteIndented = true };

    private readonly string _ruta;
    private readonly Dictionary<string, double> _valores;

    /// <summary>Carga el historial.</summary>
    /// <param name="ruta">Ruta del fichero JSON (no hace falta que exista).</param>
    public HistorialMedidas(string ruta)
    {
        _ruta = ruta;
        _valores = Cargar(ruta);
    }

    /// <summary>Ultimo valor guardado de una clave (escenario y medida), o null.</summary>
    /// <param name="clave">Clave, por ejemplo rig-frecuencia-p95.</param>
    /// <returns>El valor o null.</returns>
    public double? Anterior(string clave) => _valores.TryGetValue(clave, out double v) ? v : null;

    /// <summary>Compara un valor nuevo con el guardado.</summary>
    /// <param name="clave">Clave.</param>
    /// <param name="nuevo">Valor actual.</param>
    /// <returns>La regresion si empeora mas de un 20 %, o null.</returns>
    public RegresionLatencia? Comparar(string clave, double nuevo)
    {
        double? anterior = Anterior(clave);
        if (anterior is null || anterior.Value <= 0 || double.IsNaN(nuevo))
        {
            return null;
        }

        double porcentaje = (nuevo - anterior.Value) / anterior.Value * 100.0;
        return porcentaje > UmbralRegresionPorcentaje ? new RegresionLatencia(anterior.Value, nuevo, porcentaje) : null;
    }

    /// <summary>Guarda el valor (sustituye al anterior de la misma clave).</summary>
    /// <param name="clave">Clave.</param>
    /// <param name="valor">Valor.</param>
    public void Guardar(string clave, double valor)
    {
        if (double.IsNaN(valor))
        {
            return;
        }

        _valores[clave] = valor;
        string? carpeta = Path.GetDirectoryName(_ruta);
        if (!string.IsNullOrEmpty(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        File.WriteAllText(_ruta, JsonSerializer.Serialize(_valores, _opcionesFichero));
    }

    private static Dictionary<string, double> Cargar(string ruta)
    {
        try
        {
            if (File.Exists(ruta))
            {
                Dictionary<string, double>? d = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(ruta), _opcionesFichero);
                if (d is not null)
                {
                    return new Dictionary<string, double>(d, StringComparer.Ordinal);
                }
            }
        }
        catch (Exception)
        {
            // Fichero ilegible: se empieza de cero (no es un fallo de la prueba).
        }

        return new Dictionary<string, double>(StringComparer.Ordinal);
    }
}
