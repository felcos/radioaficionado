using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Nativo.Dsp.Sdr;

namespace RadioAficionado.Nativo.Sdr;

/// <summary>
/// Cadena DSP de un receptor virtual: mezcla a banda base, diezmado en cascada, supresor de impulsos, filtro de canal (real o de paso
/// banda para banda lateral y CW), silenciador, demodulador, remuestreo, reductor de ruido, notch, AGC y volumen. Cada canal tiene su
/// propia cadena y su propio estado: los canales no se interfieren.
/// </summary>
internal sealed class CanalReceptorDsp : ICanalReceptor
{
    private const double BajoSsbHz = 200.0;
    private const double AtenuacionDb = 60.0;

    private readonly object _bloqueo = new();
    private ConfiguracionCanalReceptor _configuracion;
    private double _tasaIq;
    private bool _construido;
    private bool _fueraDeBanda;

    private OsciladorNumerico _oscilador = new();
    private FiltroDiezmadorComplejo[] _etapas = Array.Empty<FiltroDiezmadorComplejo>();
    private FiltroDiezmadorComplejo? _filtroCanal;
    private SupresorImpulsos? _supresor;
    private Silenciador _silenciador;
    private IDemodulador? _demodulador;
    private Remuestreador? _remuestreadorAudio;
    private Remuestreador? _remuestreadorDecodificador;
    private ReductorRuido? _reductor;
    private readonly FiltroNotch _notch = new();
    private ControlAutomaticoGanancia? _agc;
    private double _tasaCanal;
    private double _bordeEtapas;

    private float[] _bufA = new float[16384];
    private float[] _bufB = new float[16384];
    private float[] _audioCanal = new float[8192];
    private float[] _audioSalida = new float[8192];
    private float[] _audioDecodificador = new float[2048];

    /// <inheritdoc />
    public int Id { get; }

    /// <inheritdoc />
    public ConfiguracionCanalReceptor Configuracion
    {
        get
        {
            lock (_bloqueo)
            {
                return _configuracion;
            }
        }
    }

    /// <inheritdoc />
    public double NivelDbfs => _silenciador.NivelDbfs;

    /// <inheritdoc />
    public bool SilenciadorAbierto => !Configuracion.SilenciadorActivo || _silenciador.Abierto;

    /// <summary>True si el canal esta fuera del ancho capturado (no produce audio hasta recentrar).</summary>
    public bool FueraDeBanda => _fueraDeBanda;

    /// <summary>Crea la cadena.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="configuracion">Configuracion inicial.</param>
    public CanalReceptorDsp(int id, ConfiguracionCanalReceptor configuracion)
    {
        Id = id;
        _configuracion = configuracion with { Id = id };
        _silenciador = new Silenciador(configuracion.UmbralSilenciadorDbfs);
    }

    /// <summary>Borde superior (Hz) de la banda de paso en banda base para un modo y un ancho.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <returns>Borde en Hz.</returns>
    public static double BordeBanda(ConfiguracionCanalReceptor configuracion)
    {
        double ancho = configuracion.AnchoEfectivoHz;
        return configuracion.Modo switch
        {
            ModoDemodulacion.Usb or ModoDemodulacion.Lsb => BajoSsbHz + ancho,
            ModoDemodulacion.Cw => configuracion.TonoCwHz + (ancho / 2.0),
            _ => ancho / 2.0
        };
    }

    /// <summary>Cambia la configuracion en caliente: ancho, silenciador, AGC, NR, NB y notch sin cortar el audio.</summary>
    /// <param name="nueva">Nueva configuracion.</param>
    public void Configurar(ConfiguracionCanalReceptor nueva)
    {
        lock (_bloqueo)
        {
            ConfiguracionCanalReceptor anterior = _configuracion;
            _configuracion = nueva with { Id = Id };
            bool reconstruir = anterior.Modo != nueva.Modo
                || anterior.TasaAudioHz != nueva.TasaAudioHz
                || anterior.TasaDecodificadorHz != nueva.TasaDecodificadorHz
                || BordeBanda(nueva) > _bordeEtapas;
            if (reconstruir)
            {
                _construido = false;
            }
            else if (_construido)
            {
                AplicarAjustesEnCaliente();
            }
        }
    }

    /// <summary>Procesa un bloque IQ y entrega el audio por las acciones indicadas.</summary>
    /// <param name="iq">Bloque entrelazado de la fuente.</param>
    /// <param name="tasaIq">Tasa del bloque.</param>
    /// <param name="frecuenciaCentralHz">Frecuencia central del bloque.</param>
    /// <param name="emitir">Receptor del audio producido.</param>
    public void Procesar(ReadOnlySpan<float> iq, double tasaIq, double frecuenciaCentralHz, Action<AudioCanalSdr> emitir)
    {
        lock (_bloqueo)
        {
            double desplazamiento = _configuracion.FrecuenciaHz - frecuenciaCentralHz;
            double borde = BordeBanda(_configuracion);
            _fueraDeBanda = Math.Abs(desplazamiento) + borde > 0.47 * tasaIq;
            if (_fueraDeBanda)
            {
                return;
            }

            if (!_construido || Math.Abs(tasaIq - _tasaIq) > 0.5)
            {
                Construir(tasaIq);
            }

            // CW: el oscilador de batido lleva la portadora a +tono (el filtro de canal esta centrado en el tono).
            double mezcla = _configuracion.Modo == ModoDemodulacion.Cw ? desplazamiento - _configuracion.TonoCwHz : desplazamiento;
            _oscilador.Establecer(mezcla, tasaIq);
            int muestras = iq.Length / 2;
            Asegurar(ref _bufA, iq.Length);
            iq.CopyTo(_bufA);
            Span<float> trabajo = _bufA.AsSpan(0, iq.Length);
            if (_configuracion.SupresorImpulsos)
            {
                // Los impulsos son de banda ancha: solo se distinguen a la tasa completa, antes de diezmar.
                _supresor ??= new SupresorImpulsos(tasaIq);
                _supresor.Procesar(trabajo);
            }

            _oscilador.Mezclar(trabajo);

            ReadOnlySpan<float> actual = trabajo;
            bool enA = true;
            for (int e = 0; e < _etapas.Length; e++)
            {
                FiltroDiezmadorComplejo etapa = _etapas[e];
                int maximo = etapa.MaximoSalida(actual.Length / 2) * 2;
                float[] destino = enA ? _bufB : _bufA;
                Asegurar(ref destino, maximo);
                if (enA)
                {
                    _bufB = destino;
                }
                else
                {
                    _bufA = destino;
                }

                int salidas = etapa.Procesar(actual, destino);
                actual = destino.AsSpan(0, salidas * 2);
                enA = !enA;
            }

            if (actual.Length == 0)
            {
                return;
            }

            Span<float> banda = enA ? _bufA.AsSpan(0, actual.Length) : _bufB.AsSpan(0, actual.Length);
            // Filtro de canal: sale al otro buffer.
            float[] otro = enA ? _bufB : _bufA;
            Asegurar(ref otro, banda.Length + 4);
            if (enA)
            {
                _bufB = otro;
            }
            else
            {
                _bufA = otro;
            }

            int filtradas = _filtroCanal!.Procesar(banda, otro);
            Span<float> filtrada = otro.AsSpan(0, filtradas * 2);
            _silenciador.UmbralDbfs = _configuracion.UmbralSilenciadorDbfs;
            _silenciador.Actualizar(filtrada, _tasaCanal);

            Asegurar(ref _audioCanal, filtradas + 4);
            int nAudio = _demodulador!.Procesar(filtrada, _audioCanal);
            Asegurar(ref _audioSalida, _remuestreadorAudio!.MaximoSalida(nAudio) + 4);
            int nSalida = _remuestreadorAudio.Procesar(_audioCanal.AsSpan(0, nAudio), _audioSalida);
            Span<float> audio = _audioSalida.AsSpan(0, nSalida);

            if (_configuracion.ReductorRuido)
            {
                _reductor ??= new ReductorRuido();
                _reductor.Procesar(audio);
            }

            _notch.Procesar(audio);
            if (_configuracion.AgcActivo)
            {
                _agc!.Procesar(audio);
            }

            float volumen = (float)Math.Pow(10.0, _configuracion.VolumenDb / 20.0);
            if (Math.Abs(volumen - 1f) > 1e-6f)
            {
                for (int k = 0; k < audio.Length; k++)
                {
                    audio[k] *= volumen;
                }
            }

            if (_configuracion.SilenciadorActivo)
            {
                _silenciador.Aplicar(audio);
            }

            if (audio.Length == 0)
            {
                return;
            }

            DestinoAudioSdr aAudio = _configuracion.Destinos & (DestinoAudioSdr.Altavoz | DestinoAudioSdr.Grabacion | DestinoAudioSdr.Invitado);
            if (aAudio != DestinoAudioSdr.Ninguno)
            {
                emitir(new AudioCanalSdr(Id, _audioSalida.AsMemory(0, nSalida), _configuracion.TasaAudioHz, aAudio));
            }

            if ((_configuracion.Destinos & DestinoAudioSdr.Decodificador) != 0 && _remuestreadorDecodificador is not null)
            {
                Asegurar(ref _audioDecodificador, _remuestreadorDecodificador.MaximoSalida(nSalida) + 4);
                int nDec = _remuestreadorDecodificador.Procesar(audio, _audioDecodificador);
                if (nDec > 0)
                {
                    emitir(new AudioCanalSdr(Id, _audioDecodificador.AsMemory(0, nDec), _configuracion.TasaDecodificadorHz, DestinoAudioSdr.Decodificador));
                }
            }
        }
    }

    private static double TasaCanalObjetivo(double borde) => Math.Max(4.0 * borde, 8_000.0);

    private void AplicarAjustesEnCaliente()
    {
        DisenarFiltroCanal();
        ConfigurarAudio();
        _silenciador.UmbralDbfs = _configuracion.UmbralSilenciadorDbfs;
    }

    private void Construir(double tasaIq)
    {
        _tasaIq = tasaIq;
        _oscilador = new OsciladorNumerico();
        double borde = BordeBanda(_configuracion) * 1.3;
        _bordeEtapas = borde;
        double objetivo = TasaCanalObjetivo(borde);
        int diezmadoTotal = Math.Max(1, (int)Math.Floor(tasaIq / objetivo));
        _tasaCanal = tasaIq / diezmadoTotal;

        List<int> factores = FactoresDeDiezmado(diezmadoTotal);
        _etapas = new FiltroDiezmadorComplejo[factores.Count];
        double tasaEntrada = tasaIq;
        for (int i = 0; i < factores.Count; i++)
        {
            int f = factores[i];
            double tasaSalida = tasaEntrada / f;
            double paso = borde;
            double rechazo = Math.Max(tasaSalida - borde, paso * 1.2);
            double corte = (paso + rechazo) / 2.0;
            double transicion = rechazo - paso;
            float[] h = DisenoFir.PasaBajos(Math.Min(corte / tasaEntrada, 0.49), transicion / tasaEntrada, AtenuacionDb, 511);
            FiltroDiezmadorComplejo etapa = new(f, h.Length);
            etapa.EstablecerCoeficientes(h);
            _etapas[i] = etapa;
            tasaEntrada = tasaSalida;
        }

        _filtroCanal = new FiltroDiezmadorComplejo(1, 2047);
        DisenarFiltroCanal();

        _demodulador = _configuracion.Modo switch
        {
            ModoDemodulacion.Am => new DemoduladorAm(_tasaCanal),
            ModoDemodulacion.FmEstrecha => new DemoduladorFm(_tasaCanal, 5_000.0),
            ModoDemodulacion.FmAncha => new DemoduladorFm(_tasaCanal, 75_000.0, 50e-6),
            ModoDemodulacion.Usb => new DemoduladorBandaLateral(true),
            ModoDemodulacion.Lsb => new DemoduladorBandaLateral(false),
            _ => new DemoduladorCw(_configuracion.TonoCwHz)
        };

        double corteAudio = _configuracion.Modo switch
        {
            ModoDemodulacion.FmAncha => 15_000.0,
            ModoDemodulacion.FmEstrecha => 4_500.0,
            _ => 0.0
        };
        _remuestreadorAudio = new Remuestreador(_tasaCanal, _configuracion.TasaAudioHz, corteAudio);
        _remuestreadorDecodificador = new Remuestreador(_configuracion.TasaAudioHz, _configuracion.TasaDecodificadorHz);
        _agc = new ControlAutomaticoGanancia(_configuracion.TasaAudioHz);
        _reductor = null;
        _supresor = null;
        ConfigurarAudio();
        _construido = true;
    }

    private void ConfigurarAudio()
    {
        _notch.Configurar(_configuracion.NotchHz, _configuracion.TasaAudioHz);
    }

    private void DisenarFiltroCanal()
    {
        if (_filtroCanal is null)
        {
            return;
        }

        double ancho = _configuracion.AnchoEfectivoHz;
        double transicionHz = Math.Max(ancho * 0.2, 100.0);
        if (_configuracion.Modo == ModoDemodulacion.Cw)
        {
            transicionHz = Math.Max(ancho * 0.15, 60.0);
        }

        double corteHz = ancho / 2.0;
        float[] pasaBajos = DisenoFir.PasaBajos(
            Math.Min(corteHz / _tasaCanal, 0.49),
            Math.Min(transicionHz / _tasaCanal, 0.2),
            AtenuacionDb,
            2047);
        switch (_configuracion.Modo)
        {
            case ModoDemodulacion.Usb:
            {
                (float[] re, float[] im) = DisenoFir.Desplazar(pasaBajos, (BajoSsbHz + (ancho / 2.0)) / _tasaCanal);
                _filtroCanal.EstablecerCoeficientes(re, im);
                break;
            }

            case ModoDemodulacion.Lsb:
            {
                (float[] re, float[] im) = DisenoFir.Desplazar(pasaBajos, -(BajoSsbHz + (ancho / 2.0)) / _tasaCanal);
                _filtroCanal.EstablecerCoeficientes(re, im);
                break;
            }

            case ModoDemodulacion.Cw:
            {
                (float[] re, float[] im) = DisenoFir.Desplazar(pasaBajos, _configuracion.TonoCwHz / _tasaCanal);
                _filtroCanal.EstablecerCoeficientes(re, im);
                break;
            }

            default:
                _filtroCanal.EstablecerCoeficientes(pasaBajos);
                break;
        }
    }

    private static List<int> FactoresDeDiezmado(int total)
    {
        List<int> primos = new();
        int n = total;
        for (int p = 2; (long)p * p <= n; p++)
        {
            while (n % p == 0)
            {
                primos.Add(p);
                n /= p;
            }
        }

        if (n > 1)
        {
            primos.Add(n);
        }

        primos.Sort((a, b) => b.CompareTo(a));
        List<int> factores = new();
        foreach (int primo in primos)
        {
            bool fusionado = false;
            for (int i = 0; i < factores.Count; i++)
            {
                if (factores[i] * primo <= 10)
                {
                    factores[i] *= primo;
                    fusionado = true;
                    break;
                }
            }

            if (!fusionado)
            {
                factores.Add(primo);
            }
        }

        factores.Sort((a, b) => b.CompareTo(a));
        return factores;
    }

    private static void Asegurar(ref float[] buffer, int minimo)
    {
        if (buffer.Length < minimo)
        {
            buffer = new float[Math.Max(minimo, buffer.Length * 2)];
        }
    }
}
