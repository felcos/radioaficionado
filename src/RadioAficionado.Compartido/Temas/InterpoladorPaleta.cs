using System.Globalization;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Genera una rampa continua de colores (por ejemplo los 256 niveles del waterfall) interpolando
/// linealmente entre las paradas de la paleta de datos de un tema. Compartido por Escritorio y Movil.
/// </summary>
public static class InterpoladorPaleta
{
    /// <summary>
    /// Genera una rampa con interpolacion lineal entre paradas equiespaciadas.
    /// </summary>
    /// <param name="paradas">Paradas hexadecimales <c>#rrggbb</c> (de senal baja a senal alta), al menos dos.</param>
    /// <param name="entradas">Numero de colores de la rampa (al menos 2).</param>
    /// <returns>Colores RGB de la rampa; el primero es la primera parada y el ultimo la ultima.</returns>
    /// <exception cref="ArgumentException">Si hay menos de dos paradas o alguna no es un color valido.</exception>
    public static IReadOnlyList<(byte R, byte G, byte B)> Generar(IReadOnlyList<string> paradas, int entradas)
    {
        ArgumentNullException.ThrowIfNull(paradas);
        if (paradas.Count < 2)
        {
            throw new ArgumentException("Hacen falta al menos dos paradas.", nameof(paradas));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(entradas, 2);

        (byte R, byte G, byte B)[] puntos = new (byte, byte, byte)[paradas.Count];
        for (int i = 0; i < paradas.Count; i++)
        {
            if (!ValidadorColor.EsHexadecimalEstricto(paradas[i]))
            {
                throw new ArgumentException($"La parada {i} no es un color hexadecimal valido.", nameof(paradas));
            }

            puntos[i] = (
                byte.Parse(paradas[i].AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                byte.Parse(paradas[i].AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                byte.Parse(paradas[i].AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        (byte R, byte G, byte B)[] rampa = new (byte, byte, byte)[entradas];
        int tramos = puntos.Length - 1;
        for (int i = 0; i < entradas; i++)
        {
            double posicion = (double)i / (entradas - 1) * tramos;
            int tramo = Math.Min((int)posicion, tramos - 1);
            double fraccion = posicion - tramo;
            (byte R, byte G, byte B) desde = puntos[tramo];
            (byte R, byte G, byte B) hasta = puntos[tramo + 1];
            rampa[i] = (Mezclar(desde.R, hasta.R, fraccion), Mezclar(desde.G, hasta.G, fraccion), Mezclar(desde.B, hasta.B, fraccion));
        }

        return rampa;
    }

    private static byte Mezclar(byte desde, byte hasta, double fraccion)
    {
        return (byte)Math.Round(desde + ((hasta - desde) * fraccion), MidpointRounding.AwayFromZero);
    }
}
