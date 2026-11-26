namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Convierte un localizador Maidenhead (4 o 6 caracteres, por ejemplo <c>IN73</c> o <c>IN73ab</c>) en la latitud y la
/// longitud de su centro. Lo usa la programacion del tema por puesta de sol cuando la estacion no tiene coordenadas exactas.
/// </summary>
public static class ConversorLocalizador
{
    /// <summary>
    /// Intenta convertir un localizador al centro de su cuadro.
    /// </summary>
    /// <param name="localizador">Localizador de 4 o 6 caracteres.</param>
    /// <param name="latitud">Latitud del centro en grados.</param>
    /// <param name="longitud">Longitud del centro en grados.</param>
    /// <returns>true si el localizador es valido.</returns>
    public static bool TryConvertir(string? localizador, out double latitud, out double longitud)
    {
        latitud = 0;
        longitud = 0;
        string texto = localizador?.Trim().ToUpperInvariant() ?? string.Empty;
        if (texto.Length is not (4 or 6))
        {
            return false;
        }

        if (texto[0] is < 'A' or > 'R' || texto[1] is < 'A' or > 'R' || !char.IsAsciiDigit(texto[2]) || !char.IsAsciiDigit(texto[3]))
        {
            return false;
        }

        double lon = ((texto[0] - 'A') * 20.0) - 180.0 + ((texto[2] - '0') * 2.0);
        double lat = ((texto[1] - 'A') * 10.0) - 90.0 + (texto[3] - '0');
        if (texto.Length == 6)
        {
            if (texto[4] is < 'A' or > 'X' || texto[5] is < 'A' or > 'X')
            {
                return false;
            }

            lon += (texto[4] - 'A') * (2.0 / 24.0) + (1.0 / 24.0);
            lat += (texto[5] - 'A') * (1.0 / 24.0) + (1.0 / 48.0);
        }
        else
        {
            lon += 1.0;
            lat += 0.5;
        }

        longitud = lon;
        latitud = lat;
        return true;
    }
}
