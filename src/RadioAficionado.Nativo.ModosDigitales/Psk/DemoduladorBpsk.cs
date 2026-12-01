namespace RadioAficionado.Nativo.ModosDigitales.Psk;

/// <summary>
/// Demodulador BPSK diferencial de uso comun (PSK31/63/125/250). Mezcla la senal a banda base con un oscilador
/// ajustable, integra en ventanas de un simbolo con <see cref="FasesDeReloj"/> desfases de reloj en paralelo y elige
/// el de mayor energia (sincronismo de simbolo), y corrige el error de frecuencia de la portadora (AFC) a partir
/// de la rotacion de fase del cuadrado de los simbolos. La decision es diferencial: fase sin cambio = bit 1.
/// </summary>
public sealed class DemoduladorBpsk : IFuenteBitsPsk
{
    /// <summary>Numero de desfases de reloj evaluados en paralelo.</summary>
    public const int FasesDeReloj = 8;

    private readonly double _tasa;
    private readonly double _portadoraHz;
    private readonly double _baudios;
    private readonly double _muestrasPorSimbolo;
    private readonly double _umbralAmplitud;
    private readonly int _orden;
    private List<int>? _cuadrantes;

    private readonly double[] _acumuladorI = new double[FasesDeReloj];
    private readonly double[] _acumuladorQ = new double[FasesDeReloj];
    private readonly int[] _cuenta = new int[FasesDeReloj];
    private readonly double[] _siguienteFrontera = new double[FasesDeReloj];
    private readonly bool[] _descartarPrimera = new bool[FasesDeReloj];
    private readonly double[] _energia = new double[FasesDeReloj];
    private readonly bool[] _energiaIniciada = new bool[FasesDeReloj];
    private readonly double[] _previoRe = new double[FasesDeReloj];
    private readonly double[] _previoIm = new double[FasesDeReloj];
    private readonly bool[] _tienePrevio = new bool[FasesDeReloj];

    private long _indice;
    private double _faseOscilador;
    private double _desvioHz;
    private int _seleccionada;
    private bool _portadoraPresente;

    /// <summary>Crea el demodulador.</summary>
    /// <param name="tasaDeMuestreo">Muestras por segundo del audio.</param>
    /// <param name="frecuenciaPortadoraHz">Frecuencia de audio esperada de la portadora.</param>
    /// <param name="baudios">Velocidad de simbolos.</param>
    /// <param name="umbralAmplitud">Amplitud minima normalizada (0 a 1) para considerar que hay senal.</param>
    /// <param name="orden">2 para BPSK (decision de bit) o 4 para QPSK (decision de cuadrante con <see cref="ProcesarCuadrantes"/>).</param>
    public DemoduladorBpsk(int tasaDeMuestreo, double frecuenciaPortadoraHz, double baudios, double umbralAmplitud = 0.02, int orden = 2)
    {
        if (orden is not (2 or 4))
        {
            throw new ArgumentOutOfRangeException(nameof(orden));
        }

        if (tasaDeMuestreo <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tasaDeMuestreo));
        }

        if (baudios <= 0 || tasaDeMuestreo / baudios < FasesDeReloj)
        {
            throw new ArgumentOutOfRangeException(nameof(baudios));
        }

        _tasa = tasaDeMuestreo;
        _portadoraHz = frecuenciaPortadoraHz;
        _baudios = baudios;
        _muestrasPorSimbolo = tasaDeMuestreo / baudios;
        _umbralAmplitud = umbralAmplitud;
        _orden = orden;
        Reiniciar();
    }

    /// <summary>Indica si hay una portadora por encima del umbral (con histeresis).</summary>
    public bool PortadoraPresente => _portadoraPresente;

    /// <summary>Error de frecuencia estimado respecto a la portadora configurada, en Hz.</summary>
    public double DesvioEstimadoHz => _desvioHz;

    /// <summary>Desfase de reloj elegido (0 a <see cref="FasesDeReloj"/> - 1).</summary>
    public int FaseSeleccionada => _seleccionada;

    /// <summary>Vuelve al estado inicial.</summary>
    public void Reiniciar()
    {
        _indice = 0;
        _faseOscilador = 0.0;
        _desvioHz = 0.0;
        _seleccionada = 0;
        _portadoraPresente = false;
        for (int k = 0; k < FasesDeReloj; k++)
        {
            _acumuladorI[k] = 0.0;
            _acumuladorQ[k] = 0.0;
            _cuenta[k] = 0;
            _siguienteFrontera[k] = _muestrasPorSimbolo * (k + 1) / FasesDeReloj;
            _descartarPrimera[k] = true;
            _energia[k] = 0.0;
            _energiaIniciada[k] = false;
            _previoRe[k] = 0.0;
            _previoIm[k] = 0.0;
            _tienePrevio[k] = false;
        }
    }

    /// <summary>Procesa audio y anade a <paramref name="bits"/> las decisiones de bit tomadas (true = sin cambio de fase).</summary>
    /// <param name="datos">Muestras PCM de 16 bits.</param>
    /// <param name="bits">Lista a la que se anaden los bits decididos.</param>
    public void Procesar(ReadOnlySpan<short> datos, List<bool> bits)
    {
        ArgumentNullException.ThrowIfNull(bits);
        if (_orden != 2)
        {
            throw new InvalidOperationException("Con orden 4 se usa ProcesarCuadrantes.");
        }

        Recorrer(datos, bits);
    }

    /// <summary>
    /// Procesa audio en modo QPSK y anade a <paramref name="cuadrantes"/> el salto de fase de cada simbolo en cuartos de vuelta
    /// (0 = 0, 1 = +90, 2 = 180, 3 = -90 grados).
    /// </summary>
    /// <param name="datos">Muestras PCM de 16 bits.</param>
    /// <param name="cuadrantes">Lista a la que se anaden los saltos de fase.</param>
    public void ProcesarCuadrantes(ReadOnlySpan<short> datos, List<int> cuadrantes)
    {
        ArgumentNullException.ThrowIfNull(cuadrantes);
        if (_orden != 4)
        {
            throw new InvalidOperationException("ProcesarCuadrantes exige orden 4.");
        }

        _cuadrantes = cuadrantes;
        Recorrer(datos, null);
    }

    private void Recorrer(ReadOnlySpan<short> datos, List<bool>? bits)
    {
        for (int i = 0; i < datos.Length; i++)
        {
            double x = datos[i] / 32768.0;
            double c = Math.Cos(_faseOscilador);
            double s = Math.Sin(_faseOscilador);
            double bI = x * c;
            double bQ = -x * s;
            _faseOscilador += 2.0 * Math.PI * (_portadoraHz + _desvioHz) / _tasa;
            if (_faseOscilador > 1.0e6)
            {
                _faseOscilador %= 2.0 * Math.PI;
            }

            _indice++;
            for (int k = 0; k < FasesDeReloj; k++)
            {
                _acumuladorI[k] += bI;
                _acumuladorQ[k] += bQ;
                _cuenta[k]++;
                if (_indice >= _siguienteFrontera[k])
                {
                    CerrarSimbolo(k, bits);
                    _siguienteFrontera[k] += _muestrasPorSimbolo;
                }
            }
        }
    }

    private void CerrarSimbolo(int k, List<bool>? bits)
    {
        double escala = 2.0 / Math.Max(1, _cuenta[k]);
        double re = _acumuladorI[k] * escala;
        double im = _acumuladorQ[k] * escala;
        _acumuladorI[k] = 0.0;
        _acumuladorQ[k] = 0.0;
        _cuenta[k] = 0;

        if (_descartarPrimera[k])
        {
            _descartarPrimera[k] = false;
            return;
        }

        double magnitud2 = (re * re) + (im * im);
        if (_energiaIniciada[k])
        {
            _energia[k] = (0.8 * _energia[k]) + (0.2 * magnitud2);
        }
        else
        {
            _energia[k] = magnitud2;
            _energiaIniciada[k] = true;
        }

        if (_tienePrevio[k] && k == _seleccionada)
        {
            double amplitud = Math.Sqrt(_energia[k]);
            _portadoraPresente = _portadoraPresente
                ? amplitud >= _umbralAmplitud * 0.5
                : amplitud >= _umbralAmplitud;

            if (_portadoraPresente)
            {
                // Decision diferencial: parte real del producto con el simbolo anterior; positiva = sin cambio de fase.
                double productoRe = (re * _previoRe[k]) + (im * _previoIm[k]);
                if (_orden == 4)
                {
                    double productoIm = (im * _previoRe[k]) - (re * _previoIm[k]);
                    int cuarto = (int)Math.Round(Math.Atan2(productoIm, productoRe) / (Math.PI / 2.0));
                    _cuadrantes!.Add(((cuarto % 4) + 4) % 4);
                    ActualizarAfcCuaternario(productoRe, productoIm);
                }
                else
                {
                    bits!.Add(productoRe > 0.0);
                    ActualizarAfc(re, im, _previoRe[k], _previoIm[k]);
                }
            }
        }

        _previoRe[k] = re;
        _previoIm[k] = im;
        _tienePrevio[k] = true;
        ElegirFase();
    }

    private void ActualizarAfc(double re, double im, double previoRe, double previoIm)
    {
        // Elevar al cuadrado quita la modulacion BPSK: el angulo restante es el doble de la rotacion por simbolo.
        double aRe = (re * re) - (im * im);
        double aIm = 2.0 * re * im;
        double bRe = (previoRe * previoRe) - (previoIm * previoIm);
        double bIm = 2.0 * previoRe * previoIm;
        double dRe = (aRe * bRe) + (aIm * bIm);
        double dIm = (aIm * bRe) - (aRe * bIm);
        double error = Math.Atan2(dIm, dRe) * _baudios / (4.0 * Math.PI);
        _desvioHz = Math.Clamp(_desvioHz + (0.15 * error), -_baudios / 4.0, _baudios / 4.0);
    }

    private void ActualizarAfcCuaternario(double productoRe, double productoIm)
    {
        // El producto con el simbolo anterior tiene fase = salto de modulacion (multiplo de 90 grados) + rotacion por error de frecuencia.
        // Elevarlo a la cuarta quita la modulacion y deja cuatro veces la rotacion.
        double c2Re = (productoRe * productoRe) - (productoIm * productoIm);
        double c2Im = 2.0 * productoRe * productoIm;
        double c4Re = (c2Re * c2Re) - (c2Im * c2Im);
        double c4Im = 2.0 * c2Re * c2Im;
        double error = Math.Atan2(c4Im, c4Re) * _baudios / (8.0 * Math.PI);
        double limite = _baudios / 8.0;
        _desvioHz = Math.Clamp(_desvioHz + (0.15 * error), -limite, limite);
    }

    private void ElegirFase()
    {
        int mejor = _seleccionada;
        for (int k = 0; k < FasesDeReloj; k++)
        {
            if (_energia[k] > _energia[mejor])
            {
                mejor = k;
            }
        }

        if (mejor != _seleccionada && _energia[mejor] > _energia[_seleccionada] * 1.25)
        {
            _seleccionada = mejor;
        }
    }
}
