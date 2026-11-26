namespace RadioAficionado.Nativo.Dsp.Sdr;

/// <summary>
/// Remuestreador de audio real de razon fraccionaria con interpolador sinc ventaneado (Kaiser) polifasico. Sirve tanto para subir como
/// para bajar la tasa, con filtro antialias incluido (el corte se fija en Hz).
/// </summary>
public sealed class Remuestreador
{
    private const int Fases = 512;
    private const int CrucesPorLado = 8;

    private readonly double _razon;
    private readonly int _semiancho;
    private readonly float[][] _tabla;
    private readonly bool _pasaDirecto;
    private float[] _trabajo;
    private int _longitud;
    private double _posicion;

    /// <summary>Tasa de entrada en Hz.</summary>
    public double TasaEntradaHz { get; }

    /// <summary>Tasa de salida en Hz.</summary>
    public double TasaSalidaHz { get; }

    /// <summary>Crea el remuestreador.</summary>
    /// <param name="tasaEntradaHz">Tasa de entrada.</param>
    /// <param name="tasaSalidaHz">Tasa de salida.</param>
    /// <param name="corteHz">Corte del filtro antialias en Hz (0 = 0,45 x la menor de las dos tasas).</param>
    public Remuestreador(double tasaEntradaHz, double tasaSalidaHz, double corteHz = 0.0)
    {
        if (tasaEntradaHz <= 0.0 || tasaSalidaHz <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(tasaEntradaHz), "Las tasas deben ser positivas.");
        }

        TasaEntradaHz = tasaEntradaHz;
        TasaSalidaHz = tasaSalidaHz;
        _razon = tasaEntradaHz / tasaSalidaHz;
        _pasaDirecto = Math.Abs(_razon - 1.0) < 1e-9 && corteHz <= 0.0;

        double corte = corteHz > 0.0 ? corteHz : 0.45 * Math.Min(tasaEntradaHz, tasaSalidaHz);
        corte = Math.Min(corte, 0.5 * Math.Min(tasaEntradaHz, tasaSalidaHz));
        double corteNormalizado = corte / tasaEntradaHz;
        _semiancho = Math.Max(CrucesPorLado, (int)Math.Ceiling(CrucesPorLado / (2.0 * corteNormalizado)));
        int ancho = (2 * _semiancho) + 1;
        _tabla = new float[Fases + 1][];
        double beta = 8.0;
        double denominador = DisenoFir.Bessel0(beta);
        for (int f = 0; f <= Fases; f++)
        {
            double fraccion = (double)f / Fases;
            float[] fila = new float[ancho];
            double suma = 0.0;
            for (int j = 0; j < ancho; j++)
            {
                double t = (j - _semiancho) - fraccion;
                double sinc = Math.Abs(t) < 1e-12 ? 2.0 * corteNormalizado : Math.Sin(2.0 * Math.PI * corteNormalizado * t) / (Math.PI * t);
                double r = t / (_semiancho + 1.0);
                double ventana = Math.Abs(r) >= 1.0 ? 0.0 : DisenoFir.Bessel0(beta * Math.Sqrt(1.0 - (r * r))) / denominador;
                fila[j] = (float)(sinc * ventana);
                suma += fila[j];
            }

            for (int j = 0; j < ancho; j++)
            {
                fila[j] = (float)(fila[j] / suma);
            }

            _tabla[f] = fila;
        }

        _trabajo = new float[(4 * _semiancho) + 4096];
        _longitud = _semiancho;
        _posicion = _semiancho;
    }

    /// <summary>Maximo de muestras de salida para un numero de muestras de entrada.</summary>
    /// <param name="muestrasEntrada">Muestras de entrada.</param>
    /// <returns>Cota superior de las de salida.</returns>
    public int MaximoSalida(int muestrasEntrada) => (int)Math.Ceiling(muestrasEntrada / _razon) + 4;

    /// <summary>Remuestrea un bloque.</summary>
    /// <param name="entrada">Audio de entrada.</param>
    /// <param name="salida">Destino (al menos <see cref="MaximoSalida"/> muestras).</param>
    /// <returns>Muestras escritas.</returns>
    public int Procesar(ReadOnlySpan<float> entrada, Span<float> salida)
    {
        if (_pasaDirecto)
        {
            entrada.CopyTo(salida);
            return entrada.Length;
        }

        if (_longitud + entrada.Length > _trabajo.Length)
        {
            Array.Resize(ref _trabajo, _longitud + entrada.Length + 4096);
        }

        entrada.CopyTo(_trabajo.AsSpan(_longitud));
        _longitud += entrada.Length;

        int escritas = 0;
        while (true)
        {
            int centro = (int)Math.Floor(_posicion);
            if (centro + _semiancho >= _longitud)
            {
                break;
            }

            double fraccion = _posicion - centro;
            float[] fila = _tabla[(int)Math.Round(fraccion * Fases)];
            int inicio = centro - _semiancho;
            float suma = 0f;
            for (int j = 0; j < fila.Length; j++)
            {
                suma += fila[j] * _trabajo[inicio + j];
            }

            salida[escritas++] = suma;
            _posicion += _razon;
        }

        int descartar = Math.Max(0, (int)Math.Floor(_posicion) - _semiancho);
        if (descartar > 0)
        {
            Array.Copy(_trabajo, descartar, _trabajo, 0, _longitud - descartar);
            _longitud -= descartar;
            _posicion -= descartar;
        }

        return escritas;
    }
}
