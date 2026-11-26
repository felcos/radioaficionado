using System.Globalization;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Packet;

/// <summary>Una trama de una captura con su desplazamiento respecto a la primera.</summary>
/// <param name="Desplazamiento">Tiempo desde la primera trama de la captura.</param>
/// <param name="Texto">Trama en texto de APRS (TNC2).</param>
public sealed record LineaCaptura(TimeSpan Desplazamiento, string Texto);

/// <summary>Captura cargada: las lineas validas y cuantas se omitieron por invalidas.</summary>
/// <param name="Lineas">Lineas validas.</param>
/// <param name="Invalidas">Lineas omitidas por no ser tramas validas.</param>
public sealed record CapturaTramas(IReadOnlyList<LineaCaptura> Lineas, int Invalidas);

/// <summary>
/// Reproductor de capturas de tramas para probar y demostrar sin radio: las tramas se entregan como si llegaran por radio, con sus tiempos
/// relativos originales. Acepta el formato del registro rotativo (<c>2026-11-25T10:20:30.123Z RX ORIGEN&gt;DESTINO:texto</c>) y lineas sueltas
/// de texto de APRS (separadas por 1 s). Las lineas invalidas se omiten y se cuentan; <c>#</c> y las vacias se ignoran.
/// </summary>
public static class ReproductorTramas
{
    /// <summary>Maximo de lineas que se cargan de una captura.</summary>
    public const int MaximoLineas = 20000;

    private static readonly Regex _formatoRegistro = new(@"^(?<fecha>\d{4}-\d{2}-\d{2}T[\d:.]+Z) (?<sentido>RX|TX) (?<texto>.*?)( \| .*)?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Carga una captura desde lineas de texto.</summary>
    /// <param name="lineas">Lineas del fichero.</param>
    /// <returns>Captura.</returns>
    public static CapturaTramas Cargar(IEnumerable<string> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        List<LineaCaptura> validas = new();
        int invalidas = 0;
        DateTime? primera = null;
        TimeSpan sueltas = TimeSpan.Zero;
        int leidas = 0;

        foreach (string cruda in lineas)
        {
            if (++leidas > MaximoLineas)
            {
                break;
            }

            string linea = cruda?.Trim() ?? string.Empty;
            if (linea.Length == 0 || linea.StartsWith('#'))
            {
                continue;
            }

            string texto = linea;
            TimeSpan? desplazamiento = null;
            Match m = _formatoRegistro.Match(linea);
            if (m.Success)
            {
                if (m.Groups["sentido"].Value == "TX")
                {
                    continue;
                }

                if (!DateTime.TryParse(m.Groups["fecha"].Value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime fecha))
                {
                    invalidas++;
                    continue;
                }

                primera ??= fecha;
                desplazamiento = fecha - primera.Value;
                texto = m.Groups["texto"].Value;
            }

            if (ConversorAx25.DeTexto(texto) is null)
            {
                invalidas++;
                continue;
            }

            if (desplazamiento is null)
            {
                desplazamiento = sueltas;
                sueltas += TimeSpan.FromSeconds(1);
            }

            validas.Add(new LineaCaptura(desplazamiento.Value < TimeSpan.Zero ? TimeSpan.Zero : desplazamiento.Value, texto));
        }

        return new CapturaTramas(validas.AsReadOnly(), invalidas);
    }

    /// <summary>
    /// Reproduce la captura respetando los tiempos relativos (divididos por la velocidad).
    /// </summary>
    /// <param name="captura">Captura cargada.</param>
    /// <param name="entregar">Recibe el texto de cada trama cuando le toca.</param>
    /// <param name="velocidad">Factor de velocidad (1 = tiempo real, 10 = diez veces mas rapido).</param>
    /// <param name="esperar">Espera (null: <see cref="Task.Delay(TimeSpan, CancellationToken)"/>); las pruebas la sustituyen.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Numero de tramas entregadas.</returns>
    public static async Task<int> ReproducirAsync(
        CapturaTramas captura,
        Func<string, Task> entregar,
        double velocidad = 1.0,
        Func<TimeSpan, CancellationToken, Task>? esperar = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(captura);
        ArgumentNullException.ThrowIfNull(entregar);
        Func<TimeSpan, CancellationToken, Task> espera = esperar ?? ((t, c) => Task.Delay(t, c));
        double factor = Math.Clamp(velocidad, 0.1, 1000.0);
        TimeSpan anterior = TimeSpan.Zero;
        int entregadas = 0;

        foreach (LineaCaptura linea in captura.Lineas)
        {
            ct.ThrowIfCancellationRequested();
            TimeSpan hueco = (linea.Desplazamiento - anterior) / factor;
            if (hueco > TimeSpan.Zero)
            {
                await espera(hueco, ct).ConfigureAwait(false);
            }

            anterior = linea.Desplazamiento;
            await entregar(linea.Texto).ConfigureAwait(false);
            entregadas++;
        }

        return entregadas;
    }
}
