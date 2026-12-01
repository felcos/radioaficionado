using RadioAficionado.Nativo.ModosDigitales.Psk31;

namespace RadioAficionado.Nativo.ModosDigitales.Psk;

/// <summary>
/// Modulador BPSK diferencial con Varicode (PSK31, PSK63, PSK125, PSK250). Sirve de transmisor y de generador de
/// senal para el banco de calidad y los tests del demodulador. El bit 0 invierte la fase; el bit 1 la mantiene.
/// Las transiciones de fase se suavizan con coseno alzado y quedan centradas en la frontera del simbolo.
/// </summary>
public static class CodificadorBpsk
{
    /// <summary>Convierte texto ASCII en bits Varicode: cada caracter va seguido de dos ceros separadores.</summary>
    /// <param name="texto">Texto a codificar (los caracteres fuera de ASCII 0-127 se omiten).</param>
    /// <returns>Secuencia de bits (true = 1).</returns>
    public static IReadOnlyList<bool> TextoABits(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        List<bool> bits = new();
        foreach (char caracter in texto)
        {
            bool[]? codigo = TablaVaricode.ObtenerCodigo(caracter);
            if (codigo is null)
            {
                continue;
            }

            bits.AddRange(codigo);
            bits.Add(false);
            bits.Add(false);
        }

        return bits;
    }

    /// <summary>Genera el audio de un texto: simbolos de reposo (ceros), el texto y simbolos de cola.</summary>
    /// <param name="texto">Texto.</param>
    /// <param name="tasaDeMuestreo">Muestras por segundo.</param>
    /// <param name="frecuenciaPortadoraHz">Frecuencia de la portadora de audio.</param>
    /// <param name="baudios">Velocidad de simbolos (31.25, 62.5, 125 o 250).</param>
    /// <param name="amplitud">Amplitud normalizada (0 a 1).</param>
    /// <param name="simbolosDeReposo">Ceros antes y despues del texto (los emisores reales envian reposo).</param>
    /// <param name="retrasoMuestras">Muestras de silencio iniciales (desfase de reloj arbitrario).</param>
    /// <returns>Muestras PCM de 16 bits.</returns>
    public static short[] Modular(string texto, int tasaDeMuestreo, double frecuenciaPortadoraHz, double baudios, double amplitud = 0.5, int simbolosDeReposo = 40, int retrasoMuestras = 0)
    {
        List<bool> bits = new();
        for (int i = 0; i < simbolosDeReposo; i++)
        {
            bits.Add(false);
        }

        bits.AddRange(TextoABits(texto));
        for (int i = 0; i < simbolosDeReposo; i++)
        {
            bits.Add(false);
        }

        return ModularBits(bits, tasaDeMuestreo, frecuenciaPortadoraHz, baudios, amplitud, retrasoMuestras);
    }

    /// <summary>Modula una secuencia de bits.</summary>
    /// <param name="bits">Bits (true = sin cambio de fase).</param>
    /// <param name="tasaDeMuestreo">Muestras por segundo.</param>
    /// <param name="frecuenciaPortadoraHz">Frecuencia de la portadora.</param>
    /// <param name="baudios">Velocidad de simbolos.</param>
    /// <param name="amplitud">Amplitud normalizada.</param>
    /// <param name="retrasoMuestras">Silencio inicial en muestras.</param>
    /// <returns>Muestras PCM de 16 bits.</returns>
    public static short[] ModularBits(IReadOnlyList<bool> bits, int tasaDeMuestreo, double frecuenciaPortadoraHz, double baudios, double amplitud = 0.5, int retrasoMuestras = 0)
    {
        ArgumentNullException.ThrowIfNull(bits);
        double muestrasPorSimbolo = tasaDeMuestreo / baudios;
        int[] signo = new int[bits.Count + 2];
        signo[0] = 1;
        for (int k = 0; k < bits.Count; k++)
        {
            signo[k + 1] = bits[k] ? signo[k] : -signo[k];
        }

        signo[bits.Count + 1] = signo[bits.Count];

        int total = (int)Math.Ceiling(muestrasPorSimbolo * bits.Count) + Math.Max(0, retrasoMuestras);
        short[] salida = new short[total];
        for (int p = 0; p < total - Math.Max(0, retrasoMuestras); p++)
        {
            double posicion = p / muestrasPorSimbolo;
            int k = (int)Math.Floor(posicion);
            double u = posicion - k;
            double a;
            if (u < 0.5)
            {
                double peso = (1.0 - Math.Cos(Math.PI * (u + 0.5))) / 2.0;
                a = signo[k] + ((signo[k + 1] - signo[k]) * peso);
            }
            else
            {
                double peso = (1.0 - Math.Cos(Math.PI * (u - 0.5))) / 2.0;
                a = signo[k + 1] + ((signo[Math.Min(k + 2, signo.Length - 1)] - signo[k + 1]) * peso);
            }

            double t = (p + Math.Max(0, retrasoMuestras)) / (double)tasaDeMuestreo;
            double valor = amplitud * a * Math.Cos(2.0 * Math.PI * frecuenciaPortadoraHz * t);
            salida[p + Math.Max(0, retrasoMuestras)] = (short)Math.Clamp(valor * 32767.0, short.MinValue, short.MaxValue);
        }

        return salida;
    }
}
