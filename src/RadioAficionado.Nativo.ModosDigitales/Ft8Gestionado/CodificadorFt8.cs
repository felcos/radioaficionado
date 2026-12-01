// Porte a C# de ft8_lib (https://github.com/kgoba/ft8_lib), Copyright (c) 2018 Karlis Goba, licencia MIT.
// Ver docs/licencias-terceros/ft8_lib.md. Origen: ft8/encode.c (ft8_encode).

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Codificacion de canal FT8 a partir de la carga de 77 bits: CRC, LDPC y mapeo a 79 tonos con sincronismo de Costas.
/// Sirve de referencia para las pruebas (ida y vuelta) y para regenerar senales decodificadas.
/// </summary>
public static class CodificadorFt8
{
    /// <summary>
    /// Convierte los 77 bits de una carga en los 79 tonos (0..7) del canal.
    /// </summary>
    /// <param name="carga">10 bytes con el mensaje de 77 bits (MSB primero).</param>
    /// <returns>Array de 79 tonos.</returns>
    public static int[] GenerarTonos(ReadOnlySpan<byte> carga)
    {
        byte[] a91 = Crc14.AnadirCrc(carga);
        byte[] codeword = Ldpc174_91.Codificar(a91);
        return GenerarTonosDesdeCodeword(codeword);
    }

    /// <summary>
    /// Convierte un codeword de 174 bits (0/1) en los 79 tonos del canal.
    /// </summary>
    /// <param name="codeword">174 valores 0/1.</param>
    /// <returns>Array de 79 tonos.</returns>
    public static int[] GenerarTonosDesdeCodeword(ReadOnlySpan<byte> codeword)
    {
        int[] tonos = new int[ConstantesFt8.SimbolosTotales];
        for (int i = 0; i < ConstantesFt8.LongitudSincronismo; i++)
        {
            int costas = ConstantesFt8.PatronCostas[i];
            tonos[i] = costas;
            tonos[36 + i] = costas;
            tonos[72 + i] = costas;
        }

        int k = 7;
        for (int j = 0; j < ConstantesFt8.SimbolosDeDatos; j++)
        {
            if (j == 29)
            {
                k += 7;
            }

            int valor = (codeword[3 * j] << 2) | (codeword[(3 * j) + 1] << 1) | codeword[(3 * j) + 2];
            tonos[k] = ConstantesFt8.MapaGray[valor];
            k++;
        }

        return tonos;
    }

    /// <summary>
    /// Sintetiza el audio 8-GFSK (pulso gaussiano BT=2, como la transmision real) de una secuencia de tonos.
    /// </summary>
    /// <param name="tonos">79 tonos.</param>
    /// <param name="frecuenciaBaseHz">Frecuencia del tono 0 en Hz.</param>
    /// <param name="inicioSegundos">Instante de comienzo del primer simbolo dentro del buffer.</param>
    /// <param name="amplitud">Amplitud pico.</param>
    /// <param name="muestrasTotales">Longitud del buffer de salida.</param>
    /// <returns>Audio a 12000 Hz.</returns>
    public static float[] Sintetizar(
        IReadOnlyList<int> tonos,
        double frecuenciaBaseHz,
        double inicioSegundos,
        double amplitud = 0.1,
        int muestrasTotales = 180000)
    {
        float[] audio = new float[muestrasTotales];
        double[] fase = SustractorSenalFt8.GenerarFase(tonos, frecuenciaBaseHz);
        int inicio = (int)Math.Round(inicioSegundos * ConstantesFt8.TasaDeMuestreo);
        int rampa = 1920 / 8;
        for (int k = 0; k < fase.Length; k++)
        {
            int idx = inicio + k;
            if (idx < 0 || idx >= muestrasTotales)
            {
                continue;
            }

            double envolvente = 1.0;
            if (k < rampa)
            {
                envolvente = (1 - Math.Cos(2.0 * Math.PI * k / (2 * rampa))) / 2;
            }
            else if (fase.Length - 1 - k < rampa)
            {
                envolvente = (1 - Math.Cos(2.0 * Math.PI * (fase.Length - 1 - k) / (2 * rampa))) / 2;
            }

            audio[idx] = (float)(amplitud * envolvente * Math.Sin(fase[k]));
        }

        return audio;
    }
}
