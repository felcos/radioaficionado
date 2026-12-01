// Porte a C# de ft8_lib (https://github.com/kgoba/ft8_lib), Copyright (c) 2018 Karlis Goba, licencia MIT.
// Ver docs/licencias-terceros/ft8_lib.md. Origen: common/monitor.c y ft8/decode.h (ftx_waterfall_t).

using System.Numerics;

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Constantes del protocolo FT8.
/// </summary>
public static class ConstantesFt8
{
    /// <summary>Duracion de un simbolo en segundos.</summary>
    public const double PeriodoDeSimbolo = 0.160;

    /// <summary>Duracion de la ranura de transmision en segundos.</summary>
    public const double DuracionRanura = 15.0;

    /// <summary>Simbolos de datos.</summary>
    public const int SimbolosDeDatos = 58;

    /// <summary>Simbolos totales del canal.</summary>
    public const int SimbolosTotales = 79;

    /// <summary>Longitud de cada grupo de sincronismo.</summary>
    public const int LongitudSincronismo = 7;

    /// <summary>Numero de grupos de sincronismo.</summary>
    public const int NumeroDeSincronismos = 3;

    /// <summary>Separacion en simbolos entre grupos de sincronismo.</summary>
    public const int SeparacionSincronismo = 36;

    /// <summary>Tasa de muestreo que espera el decodificador.</summary>
    public const int TasaDeMuestreo = 12000;

    /// <summary>Patron de Costas 7x7 (tonos).</summary>
    public static readonly int[] PatronCostas = { 3, 1, 4, 0, 6, 5, 2 };

    /// <summary>Mapa Gray: bits (0..7) a tono del canal.</summary>
    public static readonly int[] MapaGray = { 0, 1, 3, 2, 5, 6, 4, 7 };
}

/// <summary>
/// Espectrograma (cascada) de una ranura FT8 con sobremuestreo en tiempo y frecuencia.
/// Almacena magnitudes en dB cuantizadas a 0,5 dB (rango -120..0 dB) como en ft8_lib.
/// Disposicion: [bloque][sub-tiempo][sub-frecuencia][bin].
/// </summary>
public sealed class EspectrogramaFt8
{
    /// <summary>Numero maximo de bloques (simbolos) de una ranura.</summary>
    public int MaximoBloques { get; }

    /// <summary>Bloques calculados.</summary>
    public int NumeroDeBloques { get; }

    /// <summary>Bins de 6,25 Hz almacenados.</summary>
    public int NumeroDeBins { get; }

    /// <summary>Subdivisiones temporales por simbolo.</summary>
    public int SobremuestreoTiempo { get; }

    /// <summary>Subdivisiones de frecuencia por bin de 6,25 Hz.</summary>
    public int SobremuestreoFrecuencia { get; }

    /// <summary>Primer bin (de 6,25 Hz) almacenado.</summary>
    public int BinMinimo { get; }

    /// <summary>Salto entre bloques consecutivos en el array de magnitudes.</summary>
    public int SaltoDeBloque { get; }

    /// <summary>Magnitudes cuantizadas (valor = 2*dB + 240, acotado a 0..255).</summary>
    public byte[] Magnitudes { get; }

    /// <summary>Nivel RMS al que se normaliza el audio antes de calcular la cascada.</summary>
    public const double NivelRmsObjetivo = 0.05;

    private EspectrogramaFt8(int maximoBloques, int bloques, int bins, int osrTiempo, int osrFrecuencia, int binMinimo, byte[] mag)
    {
        MaximoBloques = maximoBloques;
        NumeroDeBloques = bloques;
        NumeroDeBins = bins;
        SobremuestreoTiempo = osrTiempo;
        SobremuestreoFrecuencia = osrFrecuencia;
        BinMinimo = binMinimo;
        SaltoDeBloque = osrTiempo * osrFrecuencia * bins;
        Magnitudes = mag;
    }

    /// <summary>
    /// Calcula el espectrograma de una ranura de audio de 12000 Hz.
    /// </summary>
    /// <param name="senal">Audio normalizado (-1..1).</param>
    /// <param name="frecuenciaMinima">Frecuencia minima de audio en Hz.</param>
    /// <param name="frecuenciaMaxima">Frecuencia maxima de audio en Hz.</param>
    /// <param name="osrTiempo">Sobremuestreo temporal.</param>
    /// <param name="osrFrecuencia">Sobremuestreo en frecuencia.</param>
    /// <returns>El espectrograma.</returns>
    public static EspectrogramaFt8 Calcular(
        ReadOnlySpan<float> senal,
        int frecuenciaMinima = 200,
        int frecuenciaMaxima = 3000,
        int osrTiempo = 2,
        int osrFrecuencia = 2)
    {
        int tamanoBloque = (int)(ConstantesFt8.TasaDeMuestreo * ConstantesFt8.PeriodoDeSimbolo);
        int tamanoSubBloque = tamanoBloque / osrTiempo;
        int nfft = tamanoBloque * osrFrecuencia;
        double normaFft = 2.0 / nfft;
        int maximoBloques = (int)(ConstantesFt8.DuracionRanura / ConstantesFt8.PeriodoDeSimbolo);
        int binMin = (int)(frecuenciaMinima * ConstantesFt8.PeriodoDeSimbolo);
        int binMax = (int)(frecuenciaMaxima * ConstantesFt8.PeriodoDeSimbolo) + 1;
        int bins = binMax - binMin;
        int bloques = Math.Min(maximoBloques, senal.Length / tamanoBloque);
        int saltoBloque = osrTiempo * osrFrecuencia * bins;
        byte[] mag = new byte[Math.Max(1, bloques) * saltoBloque];

        double[] ventana = new double[nfft];
        for (int i = 0; i < nfft; i++)
        {
            double x = Math.Sin(Math.PI * i / nfft);
            ventana[i] = normaFft * x * x;
        }

        // Normaliza el nivel: el audio real suele ser muy bajo y el ruido caeria por debajo del suelo de
        // cuantizacion (-120 dB) de la cascada, destruyendo las senales debiles.
        double suma2 = 0;
        for (int i = 0; i < senal.Length; i++)
        {
            suma2 += (double)senal[i] * senal[i];
        }

        double rms = senal.Length > 0 ? Math.Sqrt(suma2 / senal.Length) : 0;
        float ganancia = rms > 1e-9 ? (float)(NivelRmsObjetivo / rms) : 1f;

        FftMixto fft = new(nfft);
        Complex[] entrada = new Complex[nfft];
        Complex[] espectro = new Complex[nfft];
        float[] ultimoMarco = new float[nfft];

        // Dos marcos reales por FFT compleja: el primero en la parte real y el segundo en la imaginaria.
        Complex[] marcos = new Complex[nfft];
        float[,] ventanas = new float[osrTiempo, nfft];

        for (int bloque = 0; bloque < bloques; bloque++)
        {
            int offset = bloque * saltoBloque;
            int posMarco = bloque * tamanoBloque;

            for (int sub = 0; sub < osrTiempo; sub++)
            {
                Array.Copy(ultimoMarco, tamanoSubBloque, ultimoMarco, 0, nfft - tamanoSubBloque);
                for (int pos = nfft - tamanoSubBloque; pos < nfft; pos++)
                {
                    ultimoMarco[pos] = senal[posMarco] * ganancia;
                    posMarco++;
                }

                for (int pos = 0; pos < nfft; pos++)
                {
                    ventanas[sub, pos] = (float)(ventana[pos] * ultimoMarco[pos]);
                }
            }

            for (int sub = 0; sub < osrTiempo; sub += 2)
            {
                bool hayPareja = sub + 1 < osrTiempo;
                for (int pos = 0; pos < nfft; pos++)
                {
                    marcos[pos] = new Complex(ventanas[sub, pos], hayPareja ? ventanas[sub + 1, pos] : 0f);
                }

                fft.Transformar(marcos, espectro);

                for (int parte = 0; parte < (hayPareja ? 2 : 1); parte++)
                {
                    int subActual = sub + parte;
                    int offsetSub = offset + (subActual * osrFrecuencia * bins);
                    for (int subFrec = 0; subFrec < osrFrecuencia; subFrec++)
                    {
                        for (int bin = binMin; bin < binMax; bin++)
                        {
                            int binOrigen = (bin * osrFrecuencia) + subFrec;
                            Complex x = espectro[binOrigen];
                            Complex y = espectro[(nfft - binOrigen) % nfft];
                            double re;
                            double im;
                            if (parte == 0)
                            {
                                re = 0.5 * (x.Real + y.Real);
                                im = 0.5 * (x.Imaginary - y.Imaginary);
                            }
                            else
                            {
                                re = 0.5 * (x.Imaginary + y.Imaginary);
                                im = -0.5 * (x.Real - y.Real);
                            }

                            double mag2 = (re * re) + (im * im);
                            double db = 10.0 * Math.Log10(1e-12 + mag2);
                            int escalado = (int)((2 * db) + 240);
                            mag[offsetSub] = (byte)(escalado < 0 ? 0 : (escalado > 255 ? 255 : escalado));
                            offsetSub++;
                        }
                    }
                }
            }
        }

        return new EspectrogramaFt8(maximoBloques, bloques, bins, osrTiempo, osrFrecuencia, binMin, mag);
    }
}
