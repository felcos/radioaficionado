namespace RadioAficionado.Nativo.Dsp.Sdr;

/// <summary>
/// Control automatico de ganancia de audio: seguidor de envolvente con ataque rapido, retencion y caida lenta; la ganancia lleva la
/// envolvente al nivel objetivo sin pasar de un maximo.
/// </summary>
public sealed class ControlAutomaticoGanancia
{
    private readonly float _objetivo;
    private readonly float _gananciaMaxima;
    private readonly float _ataque;
    private readonly float _caida;
    private readonly int _retencion;
    private float _envolvente;
    private int _contadorRetencion;

    /// <summary>Crea el AGC.</summary>
    /// <param name="tasaHz">Tasa del audio.</param>
    /// <param name="objetivo">Nivel de pico objetivo (0 a 1).</param>
    /// <param name="ataqueMs">Tiempo de ataque en ms.</param>
    /// <param name="caidaMs">Tiempo de caida en ms.</param>
    /// <param name="retencionMs">Retencion antes de la caida en ms.</param>
    /// <param name="gananciaMaximaDb">Ganancia maxima en dB.</param>
    public ControlAutomaticoGanancia(double tasaHz, double objetivo = 0.3, double ataqueMs = 2.0, double caidaMs = 400.0, double retencionMs = 50.0, double gananciaMaximaDb = 60.0)
    {
        _objetivo = (float)objetivo;
        _gananciaMaxima = (float)Math.Pow(10.0, gananciaMaximaDb / 20.0);
        _ataque = (float)(1.0 - Math.Exp(-1.0 / (tasaHz * ataqueMs / 1000.0)));
        _caida = (float)(1.0 - Math.Exp(-1.0 / (tasaHz * caidaMs / 1000.0)));
        _retencion = (int)(tasaHz * retencionMs / 1000.0);
    }

    /// <summary>Ganancia actual (lineal).</summary>
    public float GananciaActual => Math.Min(_objetivo / Math.Max(_envolvente, 1e-9f), _gananciaMaxima);

    /// <summary>Aplica el AGC en el sitio.</summary>
    /// <param name="audio">Audio.</param>
    public void Procesar(Span<float> audio)
    {
        for (int k = 0; k < audio.Length; k++)
        {
            float absoluto = Math.Abs(audio[k]);
            if (absoluto > _envolvente)
            {
                _envolvente += _ataque * (absoluto - _envolvente);
                _contadorRetencion = _retencion;
            }
            else if (_contadorRetencion > 0)
            {
                _contadorRetencion--;
            }
            else
            {
                _envolvente += _caida * (absoluto - _envolvente);
            }

            float g = Math.Min(_objetivo / Math.Max(_envolvente, 1e-9f), _gananciaMaxima);
            audio[k] = Math.Clamp(audio[k] * g, -1f, 1f);
        }
    }

    /// <summary>Reinicia el estado.</summary>
    public void Reiniciar()
    {
        _envolvente = 0f;
        _contadorRetencion = 0;
    }
}

/// <summary>
/// Silenciador por potencia de canal con histeresis, retencion y rampa de conexion (sin chasquidos). Se actualiza con la banda base
/// ya filtrada y se aplica al audio del mismo bloque.
/// </summary>
public sealed class Silenciador
{
    private readonly double _histeresisDb;
    private readonly double _retencionS;
    private readonly double _constanteS;
    private double _potencia;
    private double _restoRetencionS;
    private float _ganancia;

    /// <summary>Umbral de apertura en dBFS (se puede cambiar en caliente).</summary>
    public double UmbralDbfs { get; set; }

    /// <summary>Nivel medido del canal en dBFS (0 dBFS = portadora compleja de amplitud 1).</summary>
    public double NivelDbfs { get; private set; } = -140.0;

    /// <summary>True si deja pasar el audio.</summary>
    public bool Abierto { get; private set; }

    /// <summary>Crea el silenciador.</summary>
    /// <param name="umbralDbfs">Umbral de apertura.</param>
    /// <param name="histeresisDb">Histeresis (cierra a umbral menos histeresis).</param>
    /// <param name="retencionMs">Retencion tras bajar del umbral.</param>
    /// <param name="constanteMs">Constante de tiempo de la medida de potencia.</param>
    public Silenciador(double umbralDbfs, double histeresisDb = 3.0, double retencionMs = 100.0, double constanteMs = 20.0)
    {
        UmbralDbfs = umbralDbfs;
        _histeresisDb = histeresisDb;
        _retencionS = retencionMs / 1000.0;
        _constanteS = constanteMs / 1000.0;
    }

    /// <summary>Actualiza la medida con un bloque de banda base y decide si esta abierto.</summary>
    /// <param name="iq">Banda base entrelazada filtrada.</param>
    /// <param name="tasaHz">Tasa de la banda base.</param>
    public void Actualizar(ReadOnlySpan<float> iq, double tasaHz)
    {
        int n = iq.Length / 2;
        if (n == 0)
        {
            return;
        }

        double suma = 0.0;
        for (int k = 0; k < n; k++)
        {
            suma += (iq[2 * k] * (double)iq[2 * k]) + (iq[(2 * k) + 1] * (double)iq[(2 * k) + 1]);
        }

        double duracion = n / tasaHz;
        double alfa = 1.0 - Math.Exp(-duracion / _constanteS);
        _potencia = _potencia <= 0.0 ? suma / n : _potencia + (alfa * ((suma / n) - _potencia));
        NivelDbfs = 10.0 * Math.Log10(Math.Max(_potencia, 1e-14));

        if (NivelDbfs >= UmbralDbfs)
        {
            Abierto = true;
            _restoRetencionS = _retencionS;
        }
        else if (Abierto && NivelDbfs < UmbralDbfs - _histeresisDb)
        {
            _restoRetencionS -= duracion;
            if (_restoRetencionS <= 0.0)
            {
                Abierto = false;
            }
        }
    }

    /// <summary>Aplica el estado al audio con una rampa lineal desde la ganancia anterior.</summary>
    /// <param name="audio">Audio en el sitio.</param>
    public void Aplicar(Span<float> audio)
    {
        float objetivo = Abierto ? 1f : 0f;
        if (audio.Length == 0)
        {
            _ganancia = objetivo;
            return;
        }

        float paso = (objetivo - _ganancia) / Math.Max(1, Math.Min(audio.Length, 240));
        for (int k = 0; k < audio.Length; k++)
        {
            if (_ganancia != objetivo)
            {
                _ganancia += paso;
                if ((paso > 0 && _ganancia > objetivo) || (paso < 0 && _ganancia < objetivo))
                {
                    _ganancia = objetivo;
                }
            }

            audio[k] *= _ganancia;
        }
    }
}

/// <summary>
/// Reductor de ruido por filtro adaptativo NLMS en configuracion de realzador de lineas (ANR): predice la parte correlada de la senal
/// (voz y tonos) a partir de su pasado retrasado y descarta el ruido blanco, que no es predecible.
/// </summary>
public sealed class ReductorRuido
{
    private readonly int _coeficientes;
    private readonly int _retardo;
    private readonly float _mu;
    private readonly float[] _pesos;
    private readonly float[] _historia;
    private int _indice;

    /// <summary>Crea el reductor.</summary>
    /// <param name="coeficientes">Longitud del filtro adaptativo.</param>
    /// <param name="retardo">Retardo de decorrelacion en muestras.</param>
    /// <param name="mu">Paso de adaptacion normalizado (0 a 1).</param>
    public ReductorRuido(int coeficientes = 64, int retardo = 16, float mu = 0.01f)
    {
        _coeficientes = coeficientes;
        _retardo = retardo;
        _mu = mu;
        _pesos = new float[coeficientes];
        _historia = new float[2 * (coeficientes + retardo + 1)];
    }

    /// <summary>Filtra el audio en el sitio.</summary>
    /// <param name="audio">Audio.</param>
    public void Procesar(Span<float> audio)
    {
        int largo = _coeficientes + _retardo + 1;
        for (int k = 0; k < audio.Length; k++)
        {
            float x = audio[k];
            _historia[_indice] = x;
            _historia[_indice + largo] = x;

            // h[j] = x[n - retardo - j]
            int baseIndice = _indice + largo - _retardo;
            float prediccion = 0f;
            float energia = 1e-6f;
            for (int j = 0; j < _coeficientes; j++)
            {
                float h = _historia[baseIndice - j];
                prediccion += _pesos[j] * h;
                energia += h * h;
            }

            float error = x - prediccion;
            float factor = _mu * error / energia;
            for (int j = 0; j < _coeficientes; j++)
            {
                _pesos[j] += factor * _historia[baseIndice - j];
            }

            audio[k] = prediccion;
            _indice = (_indice + 1) % largo;
        }
    }

    /// <summary>Reinicia el filtro.</summary>
    public void Reiniciar()
    {
        Array.Clear(_pesos);
        Array.Clear(_historia);
        _indice = 0;
    }
}

/// <summary>
/// Supresor de impulsos (noise blanker) sobre banda base compleja: detecta muestras cuya magnitud supera varias veces la media lenta y
/// las sustituye por la ultima muestra buena durante unas muestras de retencion.
/// </summary>
public sealed class SupresorImpulsos
{
    private readonly float _umbral;
    private readonly int _retencion;
    private readonly float _alfa;
    private readonly int _muestrasArranque;
    private float _media = -1f;
    private int _contador;
    private int _bloqueadas;
    private float _buenaRe;
    private float _buenaIm;

    /// <summary>Muestras sustituidas desde el inicio (diagnostico).</summary>
    public long MuestrasSuprimidas { get; private set; }

    /// <summary>Crea el supresor.</summary>
    /// <param name="tasaHz">Tasa de la banda base.</param>
    /// <param name="umbralVeces">Umbral como multiplo de la magnitud media.</param>
    /// <param name="retencion">Muestras que se mantienen suprimidas tras un impulso.</param>
    public SupresorImpulsos(double tasaHz, double umbralVeces = 5.0, int retencion = 2)
    {
        _umbral = (float)umbralVeces;
        _retencion = retencion;
        _alfa = (float)(1.0 - Math.Exp(-1.0 / (tasaHz * 0.05)));
        _muestrasArranque = (int)(tasaHz * 0.05);
    }

    /// <summary>Procesa el bloque en el sitio.</summary>
    /// <param name="iq">Banda base entrelazada.</param>
    public void Procesar(Span<float> iq)
    {
        for (int k = 0; k + 1 < iq.Length; k += 2)
        {
            float re = iq[k];
            float im = iq[k + 1];
            float magnitud = MathF.Sqrt((re * re) + (im * im));
            if (_media < 0f)
            {
                _media = magnitud;
            }

            // Arranque: durante los primeros 50 ms solo se aprende la media (los filtros anteriores aun estan llenandose).
            bool arrancando = _contador < _muestrasArranque;
            _contador++;
            if (!arrancando && _bloqueadas == 0 && magnitud > _umbral * Math.Max(_media, 1e-6f))
            {
                _bloqueadas = _retencion + 1;
            }

            if (_bloqueadas > 0)
            {
                iq[k] = _buenaRe;
                iq[k + 1] = _buenaIm;
                _bloqueadas--;
                MuestrasSuprimidas++;
                // La media sigue, pero un impulso no puede inflarla: crece como mucho 3 veces por paso.
                _media += _alfa * (Math.Min(magnitud, 3f * Math.Max(_media, 1e-6f)) - _media);
            }
            else
            {
                float tope = arrancando ? magnitud : Math.Min(magnitud, 3f * Math.Max(_media, 1e-6f));
                _media += (arrancando ? Math.Max(_alfa, 0.05f) : _alfa) * (tope - _media);
                _buenaRe = re;
                _buenaIm = im;
            }
        }
    }
}

/// <summary>Filtro notch (rechaza banda) de audio con biquad de Robert Bristow-Johnson.</summary>
public sealed class FiltroNotch
{
    private float _b0;
    private float _b1;
    private float _b2;
    private float _a1;
    private float _a2;
    private float _x1;
    private float _x2;
    private float _y1;
    private float _y2;
    private bool _activo;

    /// <summary>True si el filtro esta activo.</summary>
    public bool Activo => _activo;

    /// <summary>Configura el notch; frecuencia 0 lo desactiva (reversible).</summary>
    /// <param name="frecuenciaHz">Frecuencia a rechazar.</param>
    /// <param name="tasaHz">Tasa del audio.</param>
    /// <param name="q">Factor de calidad (mayor = mas estrecho).</param>
    public void Configurar(double frecuenciaHz, double tasaHz, double q = 25.0)
    {
        if (frecuenciaHz <= 0.0 || frecuenciaHz >= tasaHz / 2.0)
        {
            _activo = false;
            return;
        }

        double w0 = 2.0 * Math.PI * frecuenciaHz / tasaHz;
        double alfa = Math.Sin(w0) / (2.0 * q);
        double a0 = 1.0 + alfa;
        _b0 = (float)(1.0 / a0);
        _b1 = (float)(-2.0 * Math.Cos(w0) / a0);
        _b2 = (float)(1.0 / a0);
        _a1 = (float)(-2.0 * Math.Cos(w0) / a0);
        _a2 = (float)((1.0 - alfa) / a0);
        _activo = true;
    }

    /// <summary>Filtra en el sitio (no hace nada si esta desactivado).</summary>
    /// <param name="audio">Audio.</param>
    public void Procesar(Span<float> audio)
    {
        if (!_activo)
        {
            return;
        }

        for (int k = 0; k < audio.Length; k++)
        {
            float x = audio[k];
            float y = (_b0 * x) + (_b1 * _x1) + (_b2 * _x2) - (_a1 * _y1) - (_a2 * _y2);
            _x2 = _x1;
            _x1 = x;
            _y2 = _y1;
            _y1 = y;
            audio[k] = y;
        }
    }
}
