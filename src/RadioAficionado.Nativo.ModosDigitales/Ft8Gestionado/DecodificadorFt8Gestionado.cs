using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using Serilog;

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Ajustes del decodificador FT8 gestionado.
/// </summary>
public sealed class ConfiguracionFt8Gestionado
{
    /// <summary>Numero maximo de candidatos de sincronismo a intentar decodificar.</summary>
    public int MaximoCandidatos { get; set; } = 300;

    /// <summary>Puntuacion minima de sincronismo (unidades de 0,5 dB).</summary>
    public int PuntuacionMinima { get; set; } = 10;

    /// <summary>Iteraciones maximas del decodificador LDPC.</summary>
    public int IteracionesLdpc { get; set; } = 30;

    /// <summary>Comprobaciones LDPC fallidas por encima de las cuales se abandona un candidato (ruido puro).</summary>
    public int LdpcErroresAbandono { get; set; } = int.MaxValue;

    /// <summary>Iteracion LDPC desde la que se aplica <see cref="LdpcErroresAbandono"/>.</summary>
    public int LdpcIteracionAbandono { get; set; } = 10;

    /// <summary>Intenta ademas la decodificacion con informacion a priori de mensajes "CQ indicativo locator".</summary>
    public bool UsarAprioriCq { get; set; } = true;

    /// <summary>Numero maximo de pasadas (decodificar, restar, volver a decodificar).</summary>
    public int Pases { get; set; } = 3;

    /// <summary>Varianza a la que se normalizan los LLR antes de la propagacion de creencias.</summary>
    public float VarianzaLlr { get; set; } = 50.0f;

    /// <summary>Frecuencia de audio minima en Hz.</summary>
    public int FrecuenciaAudioMinima { get; set; } = 200;

    /// <summary>Frecuencia de audio maxima en Hz.</summary>
    public int FrecuenciaAudioMaxima { get; set; } = 3000;

    /// <summary>SNR minimo (dB) para emitir un mensaje.</summary>
    public int UmbralSnr { get; set; } = -30;
}

/// <summary>
/// Senal FT8 decodificada de una ranura.
/// </summary>
/// <param name="Texto">Texto del mensaje.</param>
/// <param name="FrecuenciaHz">Frecuencia de audio del tono 0 en Hz.</param>
/// <param name="DeltaTiempo">Desviacion temporal respecto al inicio nominal (0,5 s tras el comienzo del periodo) en segundos.</param>
/// <param name="Snr">Relacion senal/ruido estimada en 2500 Hz, en dB.</param>
/// <param name="Puntuacion">Puntuacion de sincronismo del candidato.</param>
/// <param name="Soportado">False si el tipo de mensaje no se pudo desempaquetar.</param>
/// <param name="Carga">Los 77 bits (10 bytes) del mensaje.</param>
public sealed record SenalFt8Decodificada(
    string Texto,
    double FrecuenciaHz,
    double DeltaTiempo,
    int Snr,
    int Puntuacion,
    bool Soportado,
    byte[] Carga);

/// <summary>
/// Decodificador FT8 100 % gestionado (sin biblioteca nativa): porte de la logica de decodificacion de ft8_lib
/// (busqueda de candidatos por Costas, extraccion de LLR, LDPC(174,91) por propagacion de creencias, CRC-14 y
/// desempaquetado). Acumula audio de 12000 Hz y decodifica ventanas de 15 s.
/// </summary>
public sealed class DecodificadorFt8Gestionado : IDecodificadorDigital
{
    private readonly ILogger? _logger;
    private readonly ConfiguracionFt8Gestionado _configuracion;
    private readonly DesempaquetadorMensajeFt8 _desempaquetador = new();
    private readonly object _bloqueoBuffer = new();
    private readonly object _bloqueoEstado = new();
    private readonly float[] _buffer = new float[VentanaMuestras];
    private int _muestrasEnBuffer;
    private bool _estaActivo;
    private bool _disposed;

    private const int VentanaMuestras = 180000;

    /// <summary>Desplazamiento (dB) para llevar la razon senal/ruido por bin de 6,25 Hz a SNR en 2500 Hz.</summary>
    private const double SnrDesplazamientoDb = -23.0;

    /// <summary>Modo de operacion: FT8.</summary>
    public ModoOperacion Modo => ModoOperacion.FT8;

    /// <summary>Sin submodos.</summary>
    public IReadOnlyList<SubModoOperacion> SubModosSoportados { get; } = new List<SubModoOperacion> { SubModoOperacion.Ninguno }.AsReadOnly();

    /// <summary>Indica si el decodificador esta activo.</summary>
    public bool EstaActivo
    {
        get
        {
            lock (_bloqueoEstado)
            {
                return _estaActivo;
            }
        }
    }

    /// <summary>Tasa de muestreo requerida: 12000 Hz.</summary>
    public int TasaDeMuestreoRequeridaHz => ConstantesFt8.TasaDeMuestreo;

    /// <summary>Se dispara al decodificar cada mensaje.</summary>
    public event EventHandler<MensajeDecodificado>? MensajeDecodificadoRecibido;

    /// <summary>
    /// Crea el decodificador.
    /// </summary>
    /// <param name="logger">Logger opcional de Serilog.</param>
    /// <param name="configuracion">Ajustes; si es null se usan los valores por defecto.</param>
    public DecodificadorFt8Gestionado(ILogger? logger = null, ConfiguracionFt8Gestionado? configuracion = null)
    {
        _logger = logger;
        _configuracion = configuracion ?? new ConfiguracionFt8Gestionado();
    }

    /// <inheritdoc />
    public Task IniciarAsync(CancellationToken ct = default)
    {
        lock (_bloqueoEstado)
        {
            _estaActivo = true;
        }

        lock (_bloqueoBuffer)
        {
            _muestrasEnBuffer = 0;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DetenerAsync(CancellationToken ct = default)
    {
        lock (_bloqueoEstado)
        {
            _estaActivo = false;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<MensajeDecodificado>> ProcesarAudioAsync(MuestraAudio muestra, CancellationToken ct = default)
    {
        IReadOnlyList<MensajeDecodificado> vacio = Array.Empty<MensajeDecodificado>();
        if (!EstaActivo || muestra.Datos.Length == 0)
        {
            return Task.FromResult(vacio);
        }

        List<MensajeDecodificado> resultados = new();
        ReadOnlySpan<short> datos = muestra.Datos.Span;
        int pos = 0;
        while (pos < datos.Length)
        {
            float[]? ranura = null;
            lock (_bloqueoBuffer)
            {
                int copiar = Math.Min(datos.Length - pos, VentanaMuestras - _muestrasEnBuffer);
                for (int i = 0; i < copiar; i++)
                {
                    _buffer[_muestrasEnBuffer + i] = datos[pos + i] / 32768.0f;
                }

                _muestrasEnBuffer += copiar;
                pos += copiar;
                if (_muestrasEnBuffer >= VentanaMuestras)
                {
                    ranura = (float[])_buffer.Clone();
                    _muestrasEnBuffer = 0;
                }
            }

            if (ranura is not null)
            {
                foreach (SenalFt8Decodificada senal in DecodificarRanura(ranura))
                {
                    MensajeDecodificado mensaje = new(
                        marcaDeTiempo: muestra.MarcaDeTiempo,
                        frecuenciaAudioHz: (int)Math.Round(senal.FrecuenciaHz),
                        snr: senal.Snr,
                        deltaTiempo: senal.DeltaTiempo,
                        modo: ModoOperacion.FT8,
                        texto: senal.Texto);
                    resultados.Add(mensaje);
                    MensajeDecodificadoRecibido?.Invoke(this, mensaje);
                }
            }
        }

        return Task.FromResult<IReadOnlyList<MensajeDecodificado>>(resultados);
    }

    /// <summary>
    /// Decodifica una ranura completa de audio (15 s a 12000 Hz, normalizado a -1..1).
    /// Hace varias pasadas: tras cada una resta del audio las senales decodificadas para destapar las debiles.
    /// </summary>
    /// <param name="audio">Muestras de la ranura.</param>
    /// <returns>Senales decodificadas, sin duplicados, ordenadas por frecuencia.</returns>
    public IReadOnlyList<SenalFt8Decodificada> DecodificarRanura(ReadOnlySpan<float> audio)
    {
        float[] trabajo = new float[Math.Max(audio.Length, DemoduladorCoherenteFt8.MuestrasEntrada)];
        audio.CopyTo(trabajo);
        List<SenalFt8Decodificada> resultado = new();
        HashSet<string> vistos = new();

        for (int pase = 0; pase < _configuracion.Pases; pase++)
        {
            List<(SenalFt8Decodificada Senal, int[] Tonos, int Inicio200)> nuevas = DecodificarPase(trabajo, vistos);
            if (nuevas.Count == 0)
            {
                break;
            }

            foreach ((SenalFt8Decodificada senal, int[] tonos, int inicio200) in nuevas)
            {
                resultado.Add(senal);
                if (pase + 1 < _configuracion.Pases)
                {
                    SustractorSenalFt8.Restar(trabajo, tonos, senal.FrecuenciaHz, inicio200 * (ConstantesFt8.TasaDeMuestreo / DemoduladorCoherenteFt8.TasaBandaBase));
                }
            }
        }

        resultado.RemoveAll(r => r.Snr < _configuracion.UmbralSnr);
        _logger?.Debug("FT8 gestionado: {Mensajes} mensajes", resultado.Count);
        resultado.Sort((a, b) => a.FrecuenciaHz.CompareTo(b.FrecuenciaHz));
        return resultado;
    }

    private List<(SenalFt8Decodificada Senal, int[] Tonos, int Inicio200)> DecodificarPase(float[] audio, HashSet<string> vistos)
    {
        EspectrogramaFt8 wf = EspectrogramaFt8.Calcular(
            audio, _configuracion.FrecuenciaAudioMinima, _configuracion.FrecuenciaAudioMaxima);
        IReadOnlyList<CandidatoFt8> candidatos = BuscadorCandidatosFt8.Buscar(
            wf, _configuracion.MaximoCandidatos, _configuracion.PuntuacionMinima);
        DemoduladorCoherenteFt8 demodulador = new(audio);

        List<(SenalFt8Decodificada, int[], int)> resultado = new();
        List<(double Frecuencia, int Inicio)> posiciones = new();
        float[] llr = new float[Ldpc174_91.N];
        byte[] bits = new byte[Ldpc174_91.N];

        foreach (CandidatoFt8 candidato in candidatos)
        {
            double frecuenciaGruesa = (wf.BinMinimo + candidato.DesplazamientoBin
                + ((double)candidato.SubFrecuencia / wf.SobremuestreoFrecuencia)) / ConstantesFt8.PeriodoDeSimbolo;
            int inicioGrueso = (DemoduladorCoherenteFt8.MuestrasPorSimbolo * (candidato.DesplazamientoBloques - 1))
                + (candidato.SubTiempo * DemoduladorCoherenteFt8.MuestrasPorSimbolo / wf.SobremuestreoTiempo);

            double frecuenciaBase = frecuenciaGruesa - DemoduladorCoherenteFt8.MargenInferiorHz;
            BandaBaseFt8 banda = demodulador.ExtraerBanda(frecuenciaBase);
            SincronismoFinoFt8 sync = DemoduladorCoherenteFt8.RefinarSincronismo(banda, inicioGrueso, frecuenciaGruesa);
            int desplazamientoQ = (int)Math.Round((sync.FrecuenciaHz - frecuenciaGruesa) * 4.0);

            bool repetido = false;
            foreach ((double f, int i) in posiciones)
            {
                if (Math.Abs(f - sync.FrecuenciaHz) < 2.0 && Math.Abs(i - sync.InicioMuestras) < 6)
                {
                    repetido = true;
                    break;
                }
            }

            if (repetido)
            {
                continue;
            }

            System.Numerics.Complex[,] tonos = DemoduladorCoherenteFt8.CalcularTonos(banda, sync.InicioMuestras, desplazamientoQ);
            int intentos = _configuracion.UsarAprioriCq ? 6 : 3;
            for (int intento = 0; intento < intentos; intento++)
            {
                int grupo = (intento % 3) + 1;
                bool conApriori = intento >= 3;
                ExtractorLlrFt8.ExtraerCoherente(tonos, grupo, llr);
                ExtractorLlrFt8.Normalizar(llr, _configuracion.VarianzaLlr);
                if (conApriori)
                {
                    AplicarAprioriCq(llr);
                }

                if (!IntentarDecodificar(llr, bits, out byte[] carga))
                {
                    continue;
                }

                if (conApriori && !EsMensajeCqPlausible(carga))
                {
                    continue;
                }

                posiciones.Add((sync.FrecuenciaHz, sync.InicioMuestras));
                string clave = Convert.ToHexString(carga);
                if (vistos.Add(clave))
                {
                    ResultadoDesempaquetadoFt8 desempaquetado = _desempaquetador.Desempaquetar(carga);
                    double dt = ((double)sync.InicioMuestras / DemoduladorCoherenteFt8.TasaBandaBase) - 0.5;
                    int snr = EstimarSnr(tonos, bits);
                    int[] tonosCanal = CodificadorFt8.GenerarTonosDesdeCodeword(bits);
                    resultado.Add((
                        new SenalFt8Decodificada(desempaquetado.Texto, sync.FrecuenciaHz, dt, snr, candidato.Puntuacion, desempaquetado.Soportado, carga),
                        tonosCanal,
                        sync.InicioMuestras));
                }

                break;
            }
        }

        return resultado;
    }

    /// <summary>
    /// Fija con alta confianza los bits de "CQ" (n28 = 2, sin /R ni /P) y del tipo 1 (i3 = 001): decodificacion
    /// con informacion a priori de un mensaje "CQ indicativo locator".
    /// </summary>
    private static void AplicarAprioriCq(float[] llr)
    {
        float maximo = 0f;
        for (int i = 0; i < Ldpc174_91.N; i++)
        {
            maximo = MathF.Max(maximo, MathF.Abs(llr[i]));
        }

        float magnitud = maximo * 1.01f;
        // n29a = (2 << 1) | 0 = 4 en 29 bits.
        for (int i = 0; i < 29; i++)
        {
            int bit = (4 >> (28 - i)) & 1;
            llr[i] = bit == 1 ? magnitud : -magnitud;
        }

        // i3 = 1 en los bits 74..76.
        llr[74] = -magnitud;
        llr[75] = -magnitud;
        llr[76] = magnitud;
    }

    /// <summary>
    /// Comprueba que un mensaje decodificado con a priori de CQ tiene un indicativo con forma valida
    /// (descarta falsos positivos de la decodificacion con a priori).
    /// </summary>
    private bool EsMensajeCqPlausible(byte[] carga)
    {
        string texto = _desempaquetador.Desempaquetar(carga).Texto;
        string[] partes = texto.Split(' ');
        if (partes.Length < 3 || partes[0] != "CQ")
        {
            return false;
        }

        string indicativo = partes[partes.Length - 2];
        bool hayDigito = false;
        bool hayLetra = false;
        foreach (char c in indicativo)
        {
            hayDigito |= c >= '0' && c <= '9';
            hayLetra |= c >= 'A' && c <= 'Z';
        }

        return indicativo.Length >= 3 && hayDigito && hayLetra;
    }

    private bool IntentarDecodificar(float[] llr, byte[] bits, out byte[] carga)
    {
        carga = Array.Empty<byte>();
        int errores = Ldpc174_91.Decodificar(
            llr, _configuracion.IteracionesLdpc, bits, _configuracion.LdpcErroresAbandono, _configuracion.LdpcIteracionAbandono);
        if (errores > 0)
        {
            return false;
        }

        byte[] a91 = EmpaquetarBits(bits, Ldpc174_91.K);
        if (!Crc14.EsValido(a91))
        {
            return false;
        }

        carga = new byte[10];
        Array.Copy(a91, carga, 10);
        carga[9] &= 0xF8;
        return true;
    }

    private static int EstimarSnr(System.Numerics.Complex[,] tonos, byte[] codeword)
    {
        int[] tono = CodificadorFt8.GenerarTonosDesdeCodeword(codeword);
        double senal = 0;
        double ruido = 0;
        for (int s = 0; s < ConstantesFt8.SimbolosTotales; s++)
        {
            double a = tonos[s, tono[s]].Magnitude;
            double r = tonos[s, (tono[s] + 4) % 8].Magnitude;
            senal += a * a;
            ruido += r * r;
        }

        double razon = (senal / Math.Max(ruido, 1e-30)) - 1.0;
        if (razon < 0.1)
        {
            razon = 0.1;
        }

        double snr = (10.0 * Math.Log10(razon)) + SnrDesplazamientoDb;
        return (int)Math.Round(Math.Clamp(snr, -30.0, 30.0));
    }

    private static byte[] EmpaquetarBits(ReadOnlySpan<byte> bits, int numeroDeBits)
    {
        byte[] resultado = new byte[(numeroDeBits + 7) / 8];
        for (int i = 0; i < numeroDeBits; i++)
        {
            if (bits[i] != 0)
            {
                resultado[i / 8] |= (byte)(0x80 >> (i % 8));
            }
        }

        return resultado;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        lock (_bloqueoEstado)
        {
            _estaActivo = false;
        }

        _disposed = true;
    }
}
