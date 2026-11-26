using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Simulacion;

namespace RadioAficionado.PruebasHardware.Medicion;

/// <summary>Resumen de una captura IQ.</summary>
/// <param name="Recibidas">Muestras recibidas.</param>
/// <param name="Esperadas">Muestras que habria si no se hubiera perdido ninguna (por la marca de tiempo y la tasa).</param>
/// <param name="PerdidasEstimadas">Perdidas estimadas, ya descontada la tolerancia por variacion de las marcas (son estimadas, no contadas por el receptor).</param>
/// <param name="Bloques">Bloques recibidos.</param>
/// <param name="DuracionSegundos">Duracion cubierta por las marcas.</param>
/// <param name="PotenciaRms">Valor eficaz de la senal (0 a 1).</param>
/// <param name="DesviacionHz">Desplazamiento de la portadora dominante respecto a la frecuencia central.</param>
/// <param name="Coherencia">0 a 1: cuanto domina una sola portadora (baja si hay varias emisoras o solo ruido).</param>
public sealed record ResumenCaptura(
    long Recibidas,
    long Esperadas,
    long PerdidasEstimadas,
    int Bloques,
    double DuracionSegundos,
    double PotenciaRms,
    double DesviacionHz,
    double Coherencia);

/// <summary>
/// Acumula los bloques IQ de una captura y calcula muestras recibidas, perdidas estimadas, potencia y desviacion de la portadora
/// dominante (por el avance medio de fase entre muestras consecutivas dentro de cada bloque).
/// </summary>
public sealed class AcumuladorCaptura
{
    private readonly object _bloqueo = new();
    private long _recibidas;
    private int _bloques;
    private int _ultimoBloque;
    private DateTimeOffset? _primera;
    private DateTimeOffset _ultima;
    private double _sumaCuadrados;
    private double _re;
    private double _im;
    private double _frecuenciaCentral;

    /// <summary>Muestras recibidas hasta ahora.</summary>
    public long Recibidas
    {
        get
        {
            lock (_bloqueo)
            {
                return _recibidas;
            }
        }
    }

    /// <summary>Bloques recibidos hasta ahora.</summary>
    public int Bloques
    {
        get
        {
            lock (_bloqueo)
            {
                return _bloques;
            }
        }
    }

    /// <summary>Duracion cubierta por las marcas hasta ahora.</summary>
    /// <param name="tasaHz">Tasa de muestreo.</param>
    /// <returns>Segundos.</returns>
    public double DuracionCubierta(double tasaHz)
    {
        lock (_bloqueo)
        {
            return _primera is null || tasaHz <= 0 ? 0 : (_ultima - _primera.Value).TotalSeconds + (_ultimoBloque / tasaHz);
        }
    }

    /// <summary>Anade un bloque.</summary>
    /// <param name="bloque">Bloque recibido.</param>
    public void Agregar(MuestrasSdrEventArgs bloque)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        double[] i = bloque.MuestrasI;
        double[] q = bloque.MuestrasQ;
        int n = Math.Min(i.Length, q.Length);
        double re = 0;
        double im = 0;
        double energia = 0;
        for (int k = 0; k < n; k++)
        {
            energia += (i[k] * i[k]) + (q[k] * q[k]);
            if (k + 1 < n)
            {
                // x[k+1] * conj(x[k])
                re += (i[k + 1] * i[k]) + (q[k + 1] * q[k]);
                im += (q[k + 1] * i[k]) - (i[k + 1] * q[k]);
            }
        }

        lock (_bloqueo)
        {
            _primera ??= bloque.Marca;
            _ultima = bloque.Marca;
            _ultimoBloque = n;
            _recibidas += n;
            _bloques++;
            _sumaCuadrados += energia;
            _re += re;
            _im += im;
            _frecuenciaCentral = bloque.FrecuenciaCentralHz;
        }
    }

    /// <summary>Calcula el resumen.</summary>
    /// <param name="tasaHz">Tasa de muestreo.</param>
    /// <returns>Resumen de la captura.</returns>
    public ResumenCaptura Resumen(double tasaHz)
    {
        lock (_bloqueo)
        {
            if (_bloques == 0 || tasaHz <= 0)
            {
                return new ResumenCaptura(0, 0, 0, 0, 0, 0, 0, 0);
            }

            double duracion = (_ultima - _primera!.Value).TotalSeconds + (_ultimoBloque / tasaHz);
            long esperadas = (long)Math.Round(duracion * tasaHz);
            long tolerancia = Math.Max(2L * _ultimoBloque, (long)(esperadas * 0.005));
            long exceso = esperadas - _recibidas;
            long perdidas = exceso > tolerancia ? exceso : 0;
            double rms = Math.Sqrt(_sumaCuadrados / Math.Max(1, _recibidas) / 2.0);
            double modulo = Math.Sqrt((_re * _re) + (_im * _im));
            double coherencia = _sumaCuadrados <= 0 ? 0 : Math.Min(1.0, modulo / _sumaCuadrados);
            double desviacion = Math.Atan2(_im, _re) * tasaHz / (2.0 * Math.PI);
            return new ResumenCaptura(_recibidas, esperadas, perdidas, _bloques, duracion, rms, desviacion, coherencia);
        }
    }

    /// <summary>Convierte una desviacion en partes por millon respecto a la frecuencia de referencia.</summary>
    /// <param name="centroHz">Frecuencia central a la que se tomo la captura.</param>
    /// <param name="desviacionHz">Desplazamiento medido respecto al centro.</param>
    /// <param name="referenciaHz">Frecuencia real conocida de la emisora.</param>
    /// <returns>Partes por millon (positivo: la emisora aparece por encima de lo que deberia).</returns>
    public static double APpm(double centroHz, double desviacionHz, double referenciaHz)
        => referenciaHz <= 0 ? double.NaN : ((centroHz + desviacionHz) - referenciaHz) / referenciaHz * 1e6;
}

/// <summary>Captura muestras IQ de un receptor durante un tiempo, con grabacion opcional.</summary>
public static class CapturadorIq
{
    /// <summary>Captura hasta cubrir la duracion pedida (con un tope de espera de tres veces la duracion mas 2 s).</summary>
    /// <param name="receptor">Receptor conectado.</param>
    /// <param name="duracionSegundos">Duracion a cubrir.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="grabador">Grabador opcional.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resumen de la captura.</returns>
    public static async Task<ResumenCaptura> CapturarAsync(IReceptorSdr receptor, double duracionSegundos, IReloj reloj, GrabadorCaptura? grabador, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(receptor);
        AcumuladorCaptura acumulador = new();
        void Manejador(object? origen, MuestrasSdrEventArgs bloque)
        {
            acumulador.Agregar(bloque);
            grabador?.Agregar(bloque);
        }

        receptor.MuestrasRecibidas += Manejador;
        try
        {
            TimeSpan limite = reloj.Transcurrido + TimeSpan.FromSeconds((duracionSegundos * 3.0) + 2.0);
            double tasa = receptor.TasaDeMuestreoHz;
            while (reloj.Transcurrido < limite && acumulador.DuracionCubierta(tasa) < duracionSegundos)
            {
                await reloj.EsperarAsync(TimeSpan.FromMilliseconds(50), ct).ConfigureAwait(false);
            }
        }
        finally
        {
            receptor.MuestrasRecibidas -= Manejador;
        }

        return acumulador.Resumen(receptor.TasaDeMuestreoHz);
    }
}
