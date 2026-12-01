namespace RadioAficionado.Nativo.ModosDigitales.Psk;

/// <summary>
/// Modulador QPSK con codigo convolucional (QPSK31/63/125) y Varicode. Cada bit pasa por el codificador K = 5 y produce un dibit que fija el
/// salto de fase del simbolo (11 = 0, 10 = +90, 00 = 180, 01 = -90 grados). Las transiciones se suavizan con coseno alzado en el plano
/// complejo, centradas en la frontera del simbolo. Sirve de generador de senal para las pruebas y el banco de calidad.
/// </summary>
public static class CodificadorQpsk
{
    /// <summary>Genera el audio de un texto con reposo (ceros) antes y despues.</summary>
    /// <param name="texto">Texto.</param>
    /// <param name="tasaDeMuestreo">Muestras por segundo.</param>
    /// <param name="frecuenciaPortadoraHz">Frecuencia de la portadora.</param>
    /// <param name="baudios">Velocidad de simbolos (31.25, 62.5 o 125).</param>
    /// <param name="amplitud">Amplitud normalizada.</param>
    /// <param name="simbolosDeReposo">Ceros antes del texto y despues (deben cubrir la ventana del Viterbi, 32 como minimo).</param>
    /// <param name="retrasoMuestras">Silencio inicial en muestras.</param>
    /// <returns>Muestras PCM de 16 bits.</returns>
    public static short[] Modular(string texto, int tasaDeMuestreo, double frecuenciaPortadoraHz, double baudios, double amplitud = 0.5, int simbolosDeReposo = 60, int retrasoMuestras = 0)
    {
        List<bool> bits = new();
        for (int i = 0; i < simbolosDeReposo; i++)
        {
            bits.Add(false);
        }

        bits.AddRange(CodificadorBpsk.TextoABits(texto));
        for (int i = 0; i < simbolosDeReposo; i++)
        {
            bits.Add(false);
        }

        IReadOnlyList<int> dibits = CodigoConvolucionalPsk.Codificar(bits);
        double[] fase = new double[dibits.Count + 2];
        fase[0] = 0.0;
        for (int k = 0; k < dibits.Count; k++)
        {
            fase[k + 1] = fase[k] + (CodigoConvolucionalPsk.SaltoDeDibit(dibits[k]) * Math.PI / 2.0);
        }

        fase[dibits.Count + 1] = fase[dibits.Count];
        return ModularFases(fase, tasaDeMuestreo, frecuenciaPortadoraHz, baudios, amplitud, retrasoMuestras);
    }

    private static short[] ModularFases(double[] fase, int tasaDeMuestreo, double frecuenciaPortadoraHz, double baudios, double amplitud, int retrasoMuestras)
    {
        double muestrasPorSimbolo = tasaDeMuestreo / baudios;
        int simbolos = fase.Length - 2;
        int retraso = Math.Max(0, retrasoMuestras);
        int util = (int)Math.Ceiling(muestrasPorSimbolo * simbolos);
        short[] salida = new short[util + retraso];
        for (int p = 0; p < util; p++)
        {
            double posicion = p / muestrasPorSimbolo;
            int k = (int)Math.Floor(posicion);
            double u = posicion - k;
            int desde;
            int hasta;
            double peso;
            if (u < 0.5)
            {
                desde = k;
                hasta = k + 1;
                peso = (1.0 - Math.Cos(Math.PI * (u + 0.5))) / 2.0;
            }
            else
            {
                desde = k + 1;
                hasta = Math.Min(k + 2, fase.Length - 1);
                peso = (1.0 - Math.Cos(Math.PI * (u - 0.5))) / 2.0;
            }

            double re = Math.Cos(fase[desde]) + ((Math.Cos(fase[hasta]) - Math.Cos(fase[desde])) * peso);
            double im = Math.Sin(fase[desde]) + ((Math.Sin(fase[hasta]) - Math.Sin(fase[desde])) * peso);
            double t = (p + retraso) / (double)tasaDeMuestreo;
            double angulo = 2.0 * Math.PI * frecuenciaPortadoraHz * t;
            double valor = amplitud * ((re * Math.Cos(angulo)) - (im * Math.Sin(angulo)));
            salida[p + retraso] = (short)Math.Clamp(valor * 32767.0, short.MinValue, short.MaxValue);
        }

        return salida;
    }
}
