// Porte a C# de ft8_lib (https://github.com/kgoba/ft8_lib), Copyright (c) 2018 Karlis Goba, licencia MIT.
// Ver docs/licencias-terceros/ft8_lib.md. Origen: ft8/decode.c (ft8_extract_likelihood, ftx_normalize_logl).

using System.Numerics;

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Extrae los logaritmos de verosimilitud (LLR) de los 174 bits codificados a partir de las magnitudes
/// de los 58 simbolos de datos 8-GFSK de un candidato.
/// </summary>
public static class ExtractorLlrFt8
{
    /// <summary>
    /// Calcula los 174 LLR log(p(1)/p(0)) sin normalizar a partir del espectrograma.
    /// </summary>
    /// <param name="wf">Espectrograma de la ranura.</param>
    /// <param name="candidato">Candidato del que extraer el mensaje.</param>
    /// <param name="llr174">Recibe 174 valores.</param>
    public static void Extraer(EspectrogramaFt8 wf, CandidatoFt8 candidato, Span<float> llr174)
    {
        int baseIdx = BuscadorCandidatosFt8.IndiceDeCandidato(wf, candidato);
        byte[] mag = wf.Magnitudes;

        Span<float> s2 = stackalloc float[8];
        for (int k = 0; k < ConstantesFt8.SimbolosDeDatos; k++)
        {
            int idxSimbolo = k + (k < 29 ? 7 : 14);
            int idxBit = 3 * k;
            int bloque = candidato.DesplazamientoBloques + idxSimbolo;

            if (bloque < 0 || bloque >= wf.NumeroDeBloques)
            {
                llr174[idxBit] = 0;
                llr174[idxBit + 1] = 0;
                llr174[idxBit + 2] = 0;
                continue;
            }

            int p = baseIdx + (idxSimbolo * wf.SaltoDeBloque);
            for (int j = 0; j < 8; j++)
            {
                s2[j] = (mag[p + ConstantesFt8.MapaGray[j]] * 0.5f) - 120.0f;
            }

            llr174[idxBit] = Max4(s2[4], s2[5], s2[6], s2[7]) - Max4(s2[0], s2[1], s2[2], s2[3]);
            llr174[idxBit + 1] = Max4(s2[2], s2[3], s2[6], s2[7]) - Max4(s2[0], s2[1], s2[4], s2[5]);
            llr174[idxBit + 2] = Max4(s2[1], s2[3], s2[5], s2[7]) - Max4(s2[0], s2[2], s2[4], s2[6]);
        }
    }

    /// <summary>
    /// Calcula los 174 LLR sin normalizar a partir de las amplitudes complejas de los tonos, agrupando
    /// <paramref name="simbolosPorGrupo"/> simbolos consecutivos en una suma coherente (1, 2 o 3), como WSJT-X.
    /// </summary>
    /// <param name="tonos">Matriz [79, 8] de amplitudes complejas (referencia de fase global).</param>
    /// <param name="simbolosPorGrupo">1, 2 o 3 simbolos por grupo coherente.</param>
    /// <param name="llr174">Recibe 174 valores.</param>
    public static void ExtraerCoherente(Complex[,] tonos, int simbolosPorGrupo, Span<float> llr174)
    {
        if (simbolosPorGrupo < 1 || simbolosPorGrupo > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(simbolosPorGrupo));
        }

        Span<float> s2 = stackalloc float[512];
        Span<int> simbolos = stackalloc int[3];
        for (int bloque = 0; bloque < 2; bloque++)
        {
            int d = bloque * 29;
            int fin = d + 29;
            while (d < fin)
            {
                int n = Math.Min(simbolosPorGrupo, fin - d);
                for (int i = 0; i < n; i++)
                {
                    int dato = d + i;
                    simbolos[i] = dato + 7 + (dato >= 29 ? 7 : 0);
                }

                int bits = 3 * n;
                int hipotesis = 1 << bits;
                for (int h = 0; h < hipotesis; h++)
                {
                    Complex suma = Complex.Zero;
                    for (int i = 0; i < n; i++)
                    {
                        int v = (h >> (3 * (n - 1 - i))) & 7;
                        suma += tonos[simbolos[i], ConstantesFt8.MapaGray[v]];
                    }

                    s2[h] = (float)suma.Magnitude;
                }

                for (int b = 0; b < bits; b++)
                {
                    int mascara = hipotesis >> (b + 1);
                    float maxUno = float.MinValue;
                    float maxCero = float.MinValue;
                    for (int h = 0; h < hipotesis; h++)
                    {
                        if ((h & mascara) != 0)
                        {
                            maxUno = MathF.Max(maxUno, s2[h]);
                        }
                        else
                        {
                            maxCero = MathF.Max(maxCero, s2[h]);
                        }
                    }

                    llr174[(3 * d) + b] = maxUno - maxCero;
                }

                d += n;
            }
        }
    }

    /// <summary>
    /// Normaliza los LLR a la varianza esperada por el decodificador de propagacion de creencias
    /// (coeficiente experimental 24 de ft8_lib).
    /// </summary>
    /// <param name="llr174">174 valores, modificados en el sitio.</param>
    public static void Normalizar(Span<float> llr174)
    {
        Normalizar(llr174, 24.0f);
    }

    /// <summary>
    /// Normaliza los LLR a una varianza objetivo (varianza = <paramref name="varianzaObjetivo"/>).
    /// </summary>
    /// <param name="llr174">174 valores, modificados en el sitio.</param>
    /// <param name="varianzaObjetivo">Varianza deseada tras normalizar.</param>
    public static void Normalizar(Span<float> llr174, float varianzaObjetivo)
    {
        float suma = 0;
        float suma2 = 0;
        for (int i = 0; i < Ldpc174_91.N; i++)
        {
            suma += llr174[i];
            suma2 += llr174[i] * llr174[i];
        }

        float invN = 1.0f / Ldpc174_91.N;
        float varianza = (suma2 - (suma * suma * invN)) * invN;
        if (varianza <= 1e-9f)
        {
            return;
        }

        float factor = MathF.Sqrt(varianzaObjetivo / varianza);
        for (int i = 0; i < Ldpc174_91.N; i++)
        {
            llr174[i] *= factor;
        }
    }

    private static float Max4(float a, float b, float c, float d)
    {
        return MathF.Max(MathF.Max(a, b), MathF.Max(c, d));
    }
}
