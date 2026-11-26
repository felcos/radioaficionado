using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>
/// Historial circular de la senal IQ en memoria (cs16, 4 bytes por muestra compleja) que se guarda bajo demanda ("guardar lo ultimo")
/// o por un aviso (por ejemplo un spot de DX en la banda capturada). Tiene un tope de memoria.
/// </summary>
/// <remarks>
/// Cómo se usa: <see cref="Alimentar"/> con cada bloque de la fuente y <see cref="GuardarAsync"/> para volcar los ultimos segundos a un
/// archivo SigMF. La duracion real queda limitada por el tope de memoria (a 2,4 MS/s con 256 MB caben unos 26 s).
/// </remarks>
public sealed class GrabadorCircular
{
    private readonly object _bloqueo = new();
    private readonly short[] _anillo;
    private readonly int _capacidadMuestras;
    private int _escritura;
    private long _total;
    private double _tasaHz;
    private double _frecuenciaHz;
    private DateTimeOffset _marcaUltima;

    /// <summary>Duracion maxima solicitada en segundos.</summary>
    public double SegundosSolicitados { get; }

    /// <summary>True si el tope de memoria recorta la duracion pedida.</summary>
    public bool LimitadoPorMemoria { get; private set; }

    /// <summary>Segundos de senal disponibles ahora.</summary>
    public double SegundosDisponibles
    {
        get
        {
            lock (_bloqueo)
            {
                return _tasaHz > 0 ? Math.Min(_total, _capacidadMuestras) / _tasaHz : 0.0;
            }
        }
    }

    /// <summary>Crea el historial.</summary>
    /// <param name="segundos">Segundos a conservar.</param>
    /// <param name="tasaHz">Tasa de muestreo prevista (para dimensionar el anillo).</param>
    /// <param name="maximoBytes">Tope de memoria (256 MB por defecto).</param>
    public GrabadorCircular(double segundos, double tasaHz, long maximoBytes = 256L * 1024 * 1024)
    {
        if (segundos <= 0.0 || tasaHz <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(segundos));
        }

        SegundosSolicitados = segundos;
        long deseadas = (long)(segundos * tasaHz);
        long tope = maximoBytes / 4;
        LimitadoPorMemoria = deseadas > tope;
        _capacidadMuestras = (int)Math.Min(Math.Min(deseadas, tope), int.MaxValue / 2);
        _anillo = new short[2 * _capacidadMuestras];
        _tasaHz = tasaHz;
    }

    /// <summary>Anade un bloque al historial.</summary>
    /// <param name="bloque">Bloque IQ.</param>
    public void Alimentar(BloqueIq bloque)
    {
        ReadOnlySpan<float> datos = bloque.Datos.Span;
        lock (_bloqueo)
        {
            _tasaHz = bloque.TasaHz;
            _frecuenciaHz = bloque.FrecuenciaCentralHz;
            _marcaUltima = bloque.Marca;
            int muestras = datos.Length / 2;
            for (int k = 0; k < muestras; k++)
            {
                _anillo[2 * _escritura] = Convertir(datos[2 * k]);
                _anillo[(2 * _escritura) + 1] = Convertir(datos[(2 * k) + 1]);
                _escritura++;
                if (_escritura == _capacidadMuestras)
                {
                    _escritura = 0;
                }
            }

            _total += muestras;
        }
    }

    /// <summary>Guarda los ultimos segundos en un archivo SigMF.</summary>
    /// <param name="ruta">Ruta base del archivo.</param>
    /// <param name="segundos">Segundos a guardar (se recorta a lo disponible).</param>
    /// <param name="motivo">Motivo (por ejemplo un spot de DX) que se anota en la descripcion.</param>
    /// <returns>Resultado del volcado.</returns>
    public ResultadoGrabacionIq Guardar(string ruta, double segundos, string? motivo = null)
    {
        float[] copia;
        double tasa;
        double frecuencia;
        DateTimeOffset marca;
        lock (_bloqueo)
        {
            tasa = _tasaHz;
            frecuencia = _frecuenciaHz;
            marca = _marcaUltima;
            long disponibles = Math.Min(_total, _capacidadMuestras);
            long pedidas = Math.Min(disponibles, (long)(segundos * tasa));
            copia = new float[2 * pedidas];
            long inicio = ((_escritura - pedidas) % _capacidadMuestras + _capacidadMuestras) % _capacidadMuestras;
            for (long k = 0; k < pedidas; k++)
            {
                long idx = (inicio + k) % _capacidadMuestras;
                copia[2 * k] = _anillo[2 * idx] / 32767f;
                copia[(2 * k) + 1] = _anillo[(2 * idx) + 1] / 32767f;
            }
        }

        double duracion = copia.Length / 2 / Math.Max(tasa, 1.0);
        GrabadorIqSigMf grabador = new();
        grabador.Iniciar(ruta, new MetadatosGrabacionIq(frecuencia, tasa, marca - TimeSpan.FromSeconds(duracion), motivo ?? "Historial circular", "GrabadorCircular"));
        grabador.Escribir(new BloqueIq(copia, frecuencia, tasa, 0, marca));
        return grabador.Detener();
    }

    /// <summary>Version asincrona de <see cref="Guardar"/>.</summary>
    /// <param name="ruta">Ruta base.</param>
    /// <param name="segundos">Segundos.</param>
    /// <param name="motivo">Motivo.</param>
    /// <returns>Resultado.</returns>
    public Task<ResultadoGrabacionIq> GuardarAsync(string ruta, double segundos, string? motivo = null)
        => Task.Run(() => Guardar(ruta, segundos, motivo));

    private static short Convertir(float v) => (short)Math.Clamp((int)Math.Round(v * 32767.0), -32767, 32767);
}
