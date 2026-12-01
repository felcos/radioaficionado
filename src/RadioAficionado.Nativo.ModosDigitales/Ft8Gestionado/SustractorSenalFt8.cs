// La forma de onda GFSK (pulso gaussiano BT=2, hmod=1) es un porte de synth_gfsk de ft8_lib
// (https://github.com/kgoba/ft8_lib, demo/gen_ft8.c), Copyright (c) 2018 Karlis Goba, licencia MIT.
// Ver docs/licencias-terceros/ft8_lib.md.

using System.Numerics;

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Regenera la forma de onda GFSK de un mensaje FT8 ya decodificado y la resta del audio, para que las senales
/// debiles que quedaban tapadas por ella puedan decodificarse en pasadas posteriores.
/// </summary>
public static class SustractorSenalFt8
{
    private const int MuestrasPorSimbolo = 1920;
    private const double ConstanteGfsk = 5.336446; // pi * sqrt(2 / ln 2)
    private const double ProductoBandaTiempo = 2.0;

    private static readonly double[] _pulso = CrearPulso();

    /// <summary>
    /// Genera la fase instantanea (radianes) de la senal GFSK de 79 simbolos, sin envolvente.
    /// </summary>
    /// <param name="tonos">79 tonos (0..7).</param>
    /// <param name="frecuenciaHz">Frecuencia del tono 0 en Hz.</param>
    /// <returns>Fase para cada una de las 79*1920 muestras.</returns>
    public static double[] GenerarFase(IReadOnlyList<int> tonos, double frecuenciaHz)
    {
        int numeroSimbolos = tonos.Count;
        int numeroMuestras = numeroSimbolos * MuestrasPorSimbolo;
        double[] dphi = new double[numeroMuestras + (2 * MuestrasPorSimbolo)];
        double basePorMuestra = 2.0 * Math.PI * frecuenciaHz / ConstantesFt8.TasaDeMuestreo;
        double picoPorSimbolo = 2.0 * Math.PI / MuestrasPorSimbolo;
        Array.Fill(dphi, basePorMuestra);

        for (int i = 0; i < numeroSimbolos; i++)
        {
            int ib = i * MuestrasPorSimbolo;
            double escala = picoPorSimbolo * tonos[i];
            for (int j = 0; j < 3 * MuestrasPorSimbolo; j++)
            {
                dphi[j + ib] += escala * _pulso[j];
            }
        }

        double escalaInicial = picoPorSimbolo * tonos[0];
        double escalaFinal = picoPorSimbolo * tonos[numeroSimbolos - 1];
        for (int j = 0; j < 2 * MuestrasPorSimbolo; j++)
        {
            dphi[j] += escalaInicial * _pulso[j + MuestrasPorSimbolo];
            dphi[j + (numeroSimbolos * MuestrasPorSimbolo)] += escalaFinal * _pulso[j];
        }

        double[] fase = new double[numeroMuestras];
        double phi = 0;
        for (int k = 0; k < numeroMuestras; k++)
        {
            fase[k] = phi;
            phi += dphi[k + MuestrasPorSimbolo];
        }

        return fase;
    }

    /// <summary>
    /// Resta del audio la senal correspondiente a un mensaje decodificado.
    /// </summary>
    /// <param name="audio">Audio de la ranura (se modifica en el sitio).</param>
    /// <param name="tonos">79 tonos del mensaje decodificado.</param>
    /// <param name="frecuenciaHz">Frecuencia del tono 0 en Hz.</param>
    /// <param name="inicioMuestras12k">Muestra (a 12000 Hz) donde empieza el primer simbolo; puede ser negativa.</param>
    /// <returns>Energia relativa eliminada (cociente entre la energia restada y la energia original del tramo).</returns>
    public static double Restar(float[] audio, IReadOnlyList<int> tonos, double frecuenciaHz, int inicioMuestras12k)
    {
        double[] fase = GenerarFase(tonos, frecuenciaHz);
        int n = fase.Length;
        Complex[] referencia = new Complex[n];
        int rampa = MuestrasPorSimbolo / 8;
        for (int k = 0; k < n; k++)
        {
            double envolvente = 1.0;
            if (k < rampa)
            {
                envolvente = (1 - Math.Cos(2.0 * Math.PI * k / (2 * rampa))) / 2;
            }
            else if (n - 1 - k < rampa)
            {
                envolvente = (1 - Math.Cos(2.0 * Math.PI * (n - 1 - k) / (2 * rampa))) / 2;
            }

            referencia[k] = new Complex(Math.Cos(fase[k]), Math.Sin(fase[k])) * envolvente;
        }

        int inicio = MejorInicio(audio, referencia, inicioMuestras12k);

        // Amplitud compleja c(n) = 2 * media_movil( x * conj(r) ): sigue el desvanecimiento y el error residual de fase.
        double[] re = new double[n + 1];
        double[] im = new double[n + 1];
        for (int k = 0; k < n; k++)
        {
            int idx = inicio + k;
            double x = (idx >= 0 && idx < audio.Length) ? audio[idx] : 0.0;
            Complex y = 2.0 * x * Complex.Conjugate(referencia[k]);
            re[k + 1] = re[k] + y.Real;
            im[k + 1] = im[k] + y.Imaginary;
        }

        int medio = MuestrasPorSimbolo / 2;
        double energiaOriginal = 0;
        double energiaRestada = 0;
        for (int k = 0; k < n; k++)
        {
            int idx = inicio + k;
            if (idx < 0 || idx >= audio.Length)
            {
                continue;
            }

            int a = Math.Max(0, k - medio);
            int b = Math.Min(n, k + medio);
            double c = b - a;
            Complex amplitud = new((re[b] - re[a]) / c, (im[b] - im[a]) / c);
            double estimada = (amplitud * referencia[k]).Real;
            energiaOriginal += (double)audio[idx] * audio[idx];
            audio[idx] -= (float)estimada;
            energiaRestada += estimada * estimada;
        }

        return energiaOriginal > 0 ? energiaRestada / energiaOriginal : 0;
    }

    private static int MejorInicio(float[] audio, Complex[] referencia, int inicioEstimado)
    {
        int mejor = inicioEstimado;
        double mejorMetrica = double.MinValue;
        for (int paso = 1; paso <= 2; paso++)
        {
            int salto = paso == 1 ? 8 : 2;
            int radio = paso == 1 ? 32 : 6;
            int centro = mejor;
            for (int d = -radio; d <= radio; d += salto)
            {
                double metrica = Metrica(audio, referencia, centro + d);
                if (metrica > mejorMetrica)
                {
                    mejorMetrica = metrica;
                    mejor = centro + d;
                }
            }
        }

        return mejor;
    }

    private static double Metrica(float[] audio, Complex[] referencia, int inicio)
    {
        double re = 0;
        double im = 0;
        for (int k = 0; k < referencia.Length; k += 3)
        {
            int idx = inicio + k;
            if (idx < 0 || idx >= audio.Length)
            {
                continue;
            }

            double x = audio[idx];
            re += x * referencia[k].Real;
            im -= x * referencia[k].Imaginary;
        }

        return (re * re) + (im * im);
    }

    private static double[] CrearPulso()
    {
        double[] pulso = new double[3 * MuestrasPorSimbolo];
        for (int i = 0; i < pulso.Length; i++)
        {
            double t = ((double)i / MuestrasPorSimbolo) - 1.5;
            double arg1 = ConstanteGfsk * ProductoBandaTiempo * (t + 0.5);
            double arg2 = ConstanteGfsk * ProductoBandaTiempo * (t - 0.5);
            pulso[i] = (Erf(arg1) - Erf(arg2)) / 2.0;
        }

        return pulso;
    }

    /// <summary>
    /// Funcion de error (aproximacion de Abramowitz y Stegun 7.1.26, error maximo 1,5e-7).
    /// </summary>
    /// <param name="x">Argumento.</param>
    /// <returns>erf(x).</returns>
    internal static double Erf(double x)
    {
        double signo = x < 0 ? -1.0 : 1.0;
        double ax = Math.Abs(x);
        double t = 1.0 / (1.0 + (0.3275911 * ax));
        double polinomio = ((((((((1.061405429 * t) - 1.453152027) * t) + 1.421413741) * t) - 0.284496736) * t) + 0.254829592) * t;
        double y = 1.0 - (polinomio * Math.Exp(-ax * ax));
        return signo * y;
    }
}
