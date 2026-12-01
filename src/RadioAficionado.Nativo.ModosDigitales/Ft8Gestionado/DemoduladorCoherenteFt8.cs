using System.Numerics;

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Resultado del sincronismo fino de un candidato sobre la banda base de 200 Hz.
/// </summary>
/// <param name="InicioMuestras">Muestra (a 200 Hz) donde empieza el primer simbolo.</param>
/// <param name="FrecuenciaHz">Frecuencia refinada del tono 0 en Hz.</param>
/// <param name="Metrica">Energia acumulada en los tonos de Costas (mayor = mejor).</param>
public readonly record struct SincronismoFinoFt8(int InicioMuestras, double FrecuenciaHz, double Metrica);

/// <summary>
/// Demodulador coherente de FT8: convierte una ranura a banda base compleja (200 Hz de muestreo) alrededor de un
/// candidato, refina tiempo y frecuencia con los sincronismos de Costas y calcula la amplitud compleja de los 8 tonos
/// de cada uno de los 79 simbolos. Es la etapa que sustituye la cascada con ventana de Hann de ft8_lib por un
/// calculo ortogonal (ventana rectangular de exactamente un simbolo), como hace WSJT-X.
/// No es seguro entre hilos.
/// </summary>
public sealed class DemoduladorCoherenteFt8
{
    /// <summary>Muestras de la ranura a 12000 Hz.</summary>
    public const int MuestrasEntrada = 180000;

    /// <summary>Muestras de banda base (200 Hz durante 15 s).</summary>
    public const int MuestrasBandaBase = 3000;

    /// <summary>Tasa de muestreo de la banda base.</summary>
    public const int TasaBandaBase = 200;

    /// <summary>Muestras de banda base por simbolo.</summary>
    public const int MuestrasPorSimbolo = 32;

    /// <summary>Ancho de banda (Hz) que se extrae alrededor de cada candidato.</summary>
    public const double AnchoDeBandaHz = 200.0;

    /// <summary>Margen en Hz entre el borde inferior de la banda extraida y el tono 0.</summary>
    public const double MargenInferiorHz = 25.0;

    private const int ResolucionQ = 800;
    private const int Q0 = 100;

    private static readonly double[] _faseRe = new double[ResolucionQ];
    private static readonly double[] _faseIm = new double[ResolucionQ];

    static DemoduladorCoherenteFt8()
    {
        for (int m = 0; m < ResolucionQ; m++)
        {
            double angulo = -2.0 * Math.PI * m / ResolucionQ;
            _faseRe[m] = Math.Cos(angulo);
            _faseIm[m] = Math.Sin(angulo);
        }
    }

    private readonly Complex[] _espectro;
    private readonly FftMixto _fftInversa = new(MuestrasBandaBase);
    private readonly Complex[] _tempEntrada = new Complex[MuestrasBandaBase];
    private readonly Complex[] _tempSalida = new Complex[MuestrasBandaBase];

    /// <summary>
    /// Calcula el espectro de la ranura completa (una sola vez) para poder extraer bandas de cada candidato.
    /// </summary>
    /// <param name="audio">Audio de la ranura a 12000 Hz (se rellena con ceros o se recorta a 15 s).</param>
    public DemoduladorCoherenteFt8(ReadOnlySpan<float> audio)
    {
        double suma2 = 0;
        for (int i = 0; i < audio.Length; i++)
        {
            suma2 += (double)audio[i] * audio[i];
        }

        double rms = audio.Length > 0 ? Math.Sqrt(suma2 / audio.Length) : 0;
        double ganancia = rms > 1e-12 ? 0.05 / rms : 1.0;

        Complex[] entrada = new Complex[MuestrasEntrada];
        int n = Math.Min(audio.Length, MuestrasEntrada);
        for (int i = 0; i < n; i++)
        {
            entrada[i] = new Complex(audio[i] * ganancia, 0);
        }

        _espectro = new Complex[MuestrasEntrada];
        new FftMixto(MuestrasEntrada).Transformar(entrada, _espectro);
    }

    /// <summary>
    /// Extrae la banda [<paramref name="frecuenciaInferiorHz"/>, +200 Hz] como senal compleja a 200 Hz.
    /// </summary>
    /// <param name="frecuenciaInferiorHz">Frecuencia (Hz de audio) que queda en 0 Hz de la banda base.</param>
    /// <returns>Banda base compleja de 3000 muestras.</returns>
    public BandaBaseFt8 ExtraerBanda(double frecuenciaInferiorHz)
    {
        // Resolucion del espectro grande: 12000/180000 = 1/15 Hz por bin.
        int binInicial = (int)Math.Round(frecuenciaInferiorHz * 15.0);
        const int borde = 100;
        for (int m = 0; m < MuestrasBandaBase; m++)
        {
            int bin = binInicial + m;
            Complex valor = (bin >= 0 && bin < MuestrasEntrada / 2) ? _espectro[bin] : Complex.Zero;
            double peso = 1.0;
            if (m < borde)
            {
                double s = Math.Sin(0.5 * Math.PI * m / borde);
                peso = s * s;
            }
            else if (m >= MuestrasBandaBase - borde)
            {
                double s = Math.Sin(0.5 * Math.PI * (MuestrasBandaBase - 1 - m) / borde);
                peso = s * s;
            }

            // ifft(X) = conj(fft(conj(X))) / N
            _tempEntrada[m] = Complex.Conjugate(valor * peso);
        }

        _fftInversa.Transformar(_tempEntrada, _tempSalida);
        double[] re = new double[MuestrasBandaBase];
        double[] im = new double[MuestrasBandaBase];
        double escala = 2.0 / MuestrasEntrada;
        for (int i = 0; i < MuestrasBandaBase; i++)
        {
            re[i] = _tempSalida[i].Real * escala;
            im[i] = -_tempSalida[i].Imaginary * escala;
        }

        return new BandaBaseFt8(re, im);
    }

    /// <summary>
    /// Busca el mejor inicio y frecuencia en torno a una estimacion gruesa usando los tres bloques de Costas.
    /// </summary>
    /// <param name="banda">Banda base extraida con <see cref="ExtraerBanda"/> (tono 0 a 25 Hz mas el desplazamiento).</param>
    /// <param name="inicioGrueso">Inicio estimado (muestras a 200 Hz).</param>
    /// <param name="frecuenciaGruesaHz">Frecuencia estimada del tono 0 (Hz de audio).</param>
    /// <param name="radioTiempo">Semiancho de busqueda en muestras de banda base.</param>
    /// <param name="radioFrecuenciaHz">Semiancho de busqueda en Hz.</param>
    /// <returns>Mejor sincronismo encontrado.</returns>
    public static SincronismoFinoFt8 RefinarSincronismo(
        BandaBaseFt8 banda, int inicioGrueso, double frecuenciaGruesaHz, int radioTiempo = 12, double radioFrecuenciaHz = 3.0)
    {
        int radioQ = (int)Math.Round(radioFrecuenciaHz * 4.0);
        double mejorMetrica = double.MinValue;
        int mejorInicio = inicioGrueso;
        int mejorDq = 0;

        // Busqueda gruesa: pasos de 2 muestras (10 ms) y 1 Hz.
        for (int dq = -radioQ; dq <= radioQ; dq += 4)
        {
            for (int dt = -radioTiempo; dt <= radioTiempo; dt += 2)
            {
                double metrica = MetricaCostas(banda, inicioGrueso + dt, dq);
                if (metrica > mejorMetrica)
                {
                    mejorMetrica = metrica;
                    mejorInicio = inicioGrueso + dt;
                    mejorDq = dq;
                }
            }
        }

        // Busqueda fina alrededor del mejor: 1 muestra (5 ms) y 0,25 Hz.
        int centroInicio = mejorInicio;
        int centroDq = mejorDq;
        for (int dq = centroDq - 3; dq <= centroDq + 3; dq++)
        {
            for (int dt = -1; dt <= 1; dt++)
            {
                if (dq == centroDq && dt == 0)
                {
                    continue;
                }

                double metrica = MetricaCostas(banda, centroInicio + dt, dq);
                if (metrica > mejorMetrica)
                {
                    mejorMetrica = metrica;
                    mejorInicio = centroInicio + dt;
                    mejorDq = dq;
                }
            }
        }

        return new SincronismoFinoFt8(mejorInicio, frecuenciaGruesaHz + (mejorDq * 0.25), mejorMetrica);
    }

    /// <summary>
    /// Calcula la amplitud compleja de los 8 tonos de los 79 simbolos para un inicio y frecuencia dados.
    /// La referencia de fase es global (continua entre simbolos), de modo que el tono verdadero conserva la misma
    /// fase en todos los simbolos y se pueden sumar coherentemente simbolos consecutivos.
    /// </summary>
    /// <param name="banda">Banda base del candidato.</param>
    /// <param name="inicio">Inicio del primer simbolo (muestras a 200 Hz).</param>
    /// <param name="desplazamientoQ">Desplazamiento de frecuencia respecto de 25 Hz en pasos de 0,25 Hz.</param>
    /// <returns>Matriz [79, 8] de amplitudes complejas (cero fuera de la ranura).</returns>
    public static Complex[,] CalcularTonos(BandaBaseFt8 banda, int inicio, int desplazamientoQ)
    {
        Complex[,] tonos = new Complex[ConstantesFt8.SimbolosTotales, 8];
        for (int s = 0; s < ConstantesFt8.SimbolosTotales; s++)
        {
            int pos = inicio + (s * MuestrasPorSimbolo);
            if (pos < 0 || pos + MuestrasPorSimbolo > MuestrasBandaBase)
            {
                continue;
            }

            for (int j = 0; j < 8; j++)
            {
                SumaTono(banda, pos, s * MuestrasPorSimbolo, Q0 + (25 * j) + desplazamientoQ, out double re, out double im);
                tonos[s, j] = new Complex(re, im);
            }
        }

        return tonos;
    }

    /// <summary>
    /// Convierte el desplazamiento Q (pasos de 0,25 Hz) a frecuencia absoluta del tono 0.
    /// </summary>
    /// <param name="frecuenciaGruesaHz">Frecuencia base usada al extraer la banda.</param>
    /// <param name="desplazamientoQ">Desplazamiento en pasos de 0,25 Hz.</param>
    /// <returns>Frecuencia del tono 0 en Hz.</returns>
    public static double FrecuenciaDesdeQ(double frecuenciaGruesaHz, int desplazamientoQ)
    {
        return frecuenciaGruesaHz + (desplazamientoQ * 0.25);
    }

    private static double MetricaCostas(BandaBaseFt8 banda, int inicio, int dq)
    {
        double total = 0;
        for (int bloque = 0; bloque < ConstantesFt8.NumeroDeSincronismos; bloque++)
        {
            for (int k = 0; k < ConstantesFt8.LongitudSincronismo; k++)
            {
                int simbolo = (ConstantesFt8.SeparacionSincronismo * bloque) + k;
                int pos = inicio + (simbolo * MuestrasPorSimbolo);
                if (pos < 0 || pos + MuestrasPorSimbolo > MuestrasBandaBase)
                {
                    continue;
                }

                int q = Q0 + (25 * ConstantesFt8.PatronCostas[k]) + dq;
                SumaTono(banda, pos, simbolo * MuestrasPorSimbolo, q, out double re, out double im);
                total += (re * re) + (im * im);
            }
        }

        return total;
    }

    private static void SumaTono(BandaBaseFt8 banda, int pos, int nGlobalInicio, int q, out double sumaRe, out double sumaIm)
    {
        double re = 0;
        double im = 0;
        double[] xr = banda.Real;
        double[] xi = banda.Imaginaria;
        int indice = (int)(((long)q * nGlobalInicio) % ResolucionQ);
        if (indice < 0)
        {
            indice += ResolucionQ;
        }

        int paso = q % ResolucionQ;
        if (paso < 0)
        {
            paso += ResolucionQ;
        }

        for (int n = 0; n < MuestrasPorSimbolo; n++)
        {
            double wr = _faseRe[indice];
            double wi = _faseIm[indice];
            double a = xr[pos + n];
            double b = xi[pos + n];
            re += (a * wr) - (b * wi);
            im += (a * wi) + (b * wr);
            indice += paso;
            if (indice >= ResolucionQ)
            {
                indice -= ResolucionQ;
            }
        }

        sumaRe = re;
        sumaIm = im;
    }
}

/// <summary>
/// Banda base compleja de 200 Hz de muestreo extraida alrededor de un candidato.
/// </summary>
public sealed class BandaBaseFt8
{
    /// <summary>Parte real.</summary>
    public double[] Real { get; }

    /// <summary>Parte imaginaria.</summary>
    public double[] Imaginaria { get; }

    /// <summary>
    /// Crea la banda base.
    /// </summary>
    /// <param name="real">Parte real.</param>
    /// <param name="imaginaria">Parte imaginaria.</param>
    public BandaBaseFt8(double[] real, double[] imaginaria)
    {
        Real = real;
        Imaginaria = imaginaria;
    }
}
