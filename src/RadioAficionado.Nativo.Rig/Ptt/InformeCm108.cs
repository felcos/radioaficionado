namespace RadioAficionado.Nativo.Rig.Ptt;

/// <summary>
/// Formato del informe HID de salida de las tarjetas con chip de la familia CM108 y lista de tarjetas conocidas.
/// </summary>
/// <remarks>
/// <para><b>Formato verificado en dos fuentes independientes</b> (Hamlib <c>src/cm108.c</c>, funcion <c>cm108_ptt_set</c>, y Direwolf
/// <c>src/cm108.c</c>, funcion <c>cm108_write</c>; ambas consultadas el 2026-11-25): informe de 5 bytes, el primero es el
/// identificador de informe (0). Los cuatro siguientes son el informe del chip: byte 0 = 00xx xxxx (escribir GPIO), byte 1 = valores
/// de salida de las GPIO (bit 0 = GPIO1; 1 = alto), byte 2 = registro de direccion (1 = salida) y byte 3 = SPDIF (no se usa).</para>
/// <para>La numeracion de pines de la aplicacion es de 1 a 8 (la del chip: GPIO1..GPIO8); el bit es <c>pin - 1</c>. La mayoria de
/// interfaces con PTT usan la GPIO3.</para>
/// <para>Lo que no esta comprobado con hardware real queda en <c>PENDIENTES.md</c> (prueba HW-PTT-01 a 03).</para>
/// </remarks>
public static class InformeCm108
{
    /// <summary>Identificador de fabricante de C-Media.</summary>
    public const int FabricanteCMedia = 0x0D8C;

    /// <summary>Identificador de fabricante de los SSS1621/SSS1623.</summary>
    public const int FabricanteSss = 0x0C76;

    /// <summary>Longitud del informe de salida, con el byte del identificador de informe.</summary>
    public const int LongitudInforme = 5;

    /// <summary>
    /// Construye el informe que pone una salida digital a un nivel dejando las demas intactas en direccion (solo se declara salida la elegida).
    /// </summary>
    /// <param name="pin">Numero de salida, de 1 a 8.</param>
    /// <param name="nivelAlto">True para nivel alto.</param>
    /// <returns>Informe de 5 bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">El pin esta fuera de 1 a 8.</exception>
    public static byte[] Construir(int pin, bool nivelAlto)
    {
        if (pin is < 1 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(pin), pin, "El pin de la tarjeta debe estar entre 1 y 8.");
        }

        byte mascara = (byte)(1 << (pin - 1));
        return new byte[]
        {
            0x00,                               // identificador de informe
            0x00,                               // escribir GPIO
            nivelAlto ? mascara : (byte)0x00,   // valores de salida
            mascara,                            // direccion (1 = salida)
            0x00                                // SPDIF
        };
    }

    /// <summary>Numero de salidas digitales de un chip reconocido.</summary>
    /// <param name="idFabricante">Fabricante USB.</param>
    /// <param name="idProducto">Producto USB.</param>
    /// <returns>Familia y salidas, o null si no es una tarjeta conocida.</returns>
    public static (string Chip, int Pines)? Reconocer(int idFabricante, int idProducto)
    {
        if (idFabricante == FabricanteCMedia)
        {
            if (idProducto is >= 0x0008 and <= 0x000F)
            {
                return ("CM108/CM109/CM119", 4);
            }

            return idProducto switch
            {
                0x0012 => ("CM108B", 4),
                0x0013 => ("CM119B", 8),
                0x013A => ("CM119A", 8),
                0x0139 => ("CM108AH", 4),
                0x013C => ("CM108AH/HS100", 4),
                _ => null
            };
        }

        if (idFabricante == FabricanteSss && idProducto is 0x1605 or 0x1607 or 0x160B)
        {
            return ("SSS1621/SSS1623", 2);
        }

        // Interfaz AIOC (All-In-One-Cable): emula un CM108 por HID; la incluye Direwolf en su lista.
        if (idFabricante == 0x1209 && idProducto == 0x7388)
        {
            return ("AIOC", 4);
        }

        return null;
    }
}
