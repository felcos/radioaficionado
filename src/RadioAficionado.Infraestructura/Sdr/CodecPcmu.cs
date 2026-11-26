namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>
/// Codec G.711 mu-law (PCMU, 8 kHz, 64 kbit/s) para el audio de los invitados por el relay. Es el codec de respaldo: el de baja tasa
/// (Opus) exige antes superar la verificacion de la dependencia (Art. 22).
/// </summary>
public static class CodecPcmu
{
    private const int Sesgo = 0x84;
    private const int Limite = 32635;

    /// <summary>Codifica audio float [-1, 1] en bytes mu-law.</summary>
    /// <param name="audio">Muestras.</param>
    /// <param name="destino">Destino (al menos <c>audio.Length</c> bytes).</param>
    /// <returns>Bytes escritos.</returns>
    public static int Codificar(ReadOnlySpan<float> audio, Span<byte> destino)
    {
        for (int i = 0; i < audio.Length; i++)
        {
            int m = (int)Math.Round(Math.Clamp(audio[i], -1f, 1f) * 32767.0);
            destino[i] = CodificarMuestra((short)m);
        }

        return audio.Length;
    }

    /// <summary>Decodifica bytes mu-law a audio float.</summary>
    /// <param name="datos">Bytes mu-law.</param>
    /// <param name="destino">Destino (al menos <c>datos.Length</c> muestras).</param>
    /// <returns>Muestras escritas.</returns>
    public static int Decodificar(ReadOnlySpan<byte> datos, Span<float> destino)
    {
        for (int i = 0; i < datos.Length; i++)
        {
            destino[i] = DecodificarMuestra(datos[i]) / 32768f;
        }

        return datos.Length;
    }

    private static byte CodificarMuestra(short muestra)
    {
        int signo = (muestra >> 8) & 0x80;
        int valor = muestra;
        if (signo != 0)
        {
            valor = -valor;
        }

        valor = Math.Min(valor, Limite) + Sesgo;
        int exponente = 7;
        for (int mascara = 0x4000; (valor & mascara) == 0 && exponente > 0; exponente--, mascara >>= 1)
        {
        }

        int mantisa = (valor >> (exponente + 3)) & 0x0F;
        return (byte)~(signo | (exponente << 4) | mantisa);
    }

    private static short DecodificarMuestra(byte codigo)
    {
        int c = ~codigo;
        int signo = c & 0x80;
        int exponente = (c >> 4) & 0x07;
        int mantisa = c & 0x0F;
        int valor = (((mantisa << 3) + Sesgo) << exponente) - Sesgo;
        return (short)(signo != 0 ? -valor : valor);
    }
}
