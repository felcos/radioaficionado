// Porte a C# de ft8_lib (https://github.com/kgoba/ft8_lib), Copyright (c) 2018 Karlis Goba, licencia MIT.
// Ver docs/licencias-terceros/ft8_lib.md.

namespace RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

/// <summary>
/// CRC-14 de FT8 (polinomio 0x2757) calculado sobre el mensaje de 77 bits ampliado con ceros hasta 82 bits.
/// Porte de ft8/crc.c.
/// </summary>
public static class Crc14
{
    /// <summary>Polinomio sin el bit mas significativo.</summary>
    public const ushort Polinomio = 0x2757;

    /// <summary>Anchura del CRC en bits.</summary>
    public const int Anchura = 14;

    private const int BitSuperior = 1 << (Anchura - 1);

    /// <summary>
    /// Calcula el CRC-14 de una secuencia de bits (MSB primero).
    /// </summary>
    /// <param name="mensaje">Bytes del mensaje.</param>
    /// <param name="numeroDeBits">Numero de bits a procesar.</param>
    /// <returns>CRC de 14 bits.</returns>
    public static ushort Calcular(ReadOnlySpan<byte> mensaje, int numeroDeBits)
    {
        int resto = 0;
        int indiceByte = 0;

        for (int indiceBit = 0; indiceBit < numeroDeBits; indiceBit++)
        {
            if (indiceBit % 8 == 0)
            {
                resto ^= mensaje[indiceByte] << (Anchura - 8);
                indiceByte++;
            }

            if ((resto & BitSuperior) != 0)
            {
                resto = (resto << 1) ^ Polinomio;
            }
            else
            {
                resto <<= 1;
            }
        }

        return (ushort)(resto & ((BitSuperior << 1) - 1));
    }

    /// <summary>
    /// Extrae el CRC almacenado en un bloque de 91 bits (77 de mensaje + 14 de CRC).
    /// </summary>
    /// <param name="a91">Bloque de 12 bytes con el mensaje y el CRC.</param>
    /// <returns>CRC extraido.</returns>
    public static ushort Extraer(ReadOnlySpan<byte> a91)
    {
        return (ushort)(((a91[9] & 0x07) << 11) | (a91[10] << 3) | (a91[11] >> 5));
    }

    /// <summary>
    /// Comprueba que un bloque de 91 bits tiene un CRC coherente con sus 77 bits de mensaje.
    /// </summary>
    /// <param name="a91">Bloque de 12 bytes (91 bits utiles).</param>
    /// <returns>True si el CRC extraido coincide con el calculado.</returns>
    public static bool EsValido(ReadOnlySpan<byte> a91)
    {
        byte[] copia = new byte[12];
        a91.Slice(0, 12).CopyTo(copia);
        ushort extraido = Extraer(copia);
        copia[9] &= 0xF8;
        copia[10] = 0;
        ushort calculado = Calcular(copia, 96 - 14);
        return extraido == calculado;
    }

    /// <summary>
    /// Construye el bloque de 91 bits (12 bytes) anadiendo el CRC a los 77 bits del mensaje.
    /// </summary>
    /// <param name="carga">Mensaje de 77 bits (10 bytes, MSB primero).</param>
    /// <returns>Bloque de 12 bytes con el CRC en los bits 77..90.</returns>
    public static byte[] AnadirCrc(ReadOnlySpan<byte> carga)
    {
        byte[] a91 = new byte[12];
        for (int i = 0; i < 10; i++)
        {
            a91[i] = carga[i];
        }

        a91[9] &= 0xF8;
        a91[10] = 0;
        ushort suma = Calcular(a91, 96 - 14);
        a91[9] |= (byte)(suma >> 11);
        a91[10] = (byte)(suma >> 3);
        a91[11] = (byte)(suma << 5);
        return a91;
    }
}
