namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Calcula la salida y la puesta de sol para una fecha y una posicion (algoritmo del Almanaque para ordenadores,
/// zenit oficial de 90,833 grados). Precision de uno o dos minutos: suficiente para cambiar el tema de la interfaz.
/// No usa red ni servicios externos.
/// </summary>
public static class CalculadorSolar
{
    private const double ZenitOficial = 90.833;

    /// <summary>
    /// Calcula la salida y la puesta de sol en UTC.
    /// </summary>
    /// <param name="fecha">Fecha (dia del calendario en UTC).</param>
    /// <param name="latitud">Latitud en grados (-90 a 90).</param>
    /// <param name="longitud">Longitud en grados (-180 a 180, este positivo).</param>
    /// <returns>Salida y puesta; null en el que no ocurra ese dia (sol de medianoche o noche polar).</returns>
    public static (DateTime? Salida, DateTime? Puesta) Calcular(DateOnly fecha, double latitud, double longitud)
    {
        if (latitud is < -90 or > 90 || longitud is < -180 or > 180 || double.IsNaN(latitud) || double.IsNaN(longitud))
        {
            return (null, null);
        }

        return (Evento(fecha, latitud, longitud, true), Evento(fecha, latitud, longitud, false));
    }

    private static DateTime? Evento(DateOnly fecha, double latitud, double longitud, bool salida)
    {
        int dia = fecha.DayOfYear;
        double horaLongitud = longitud / 15.0;
        double t = dia + (((salida ? 6.0 : 18.0) - horaLongitud) / 24.0);
        double anomalia = (0.9856 * t) - 3.289;
        double longitudSol = Normalizar(anomalia + (1.916 * Seno(anomalia)) + (0.020 * Seno(2 * anomalia)) + 282.634, 360);

        double ascensionRecta = Normalizar(Grados(Math.Atan(0.91764 * Tangente(longitudSol))), 360);
        double cuadranteL = Math.Floor(longitudSol / 90.0) * 90.0;
        double cuadranteRa = Math.Floor(ascensionRecta / 90.0) * 90.0;
        ascensionRecta = (ascensionRecta + (cuadranteL - cuadranteRa)) / 15.0;

        double senoDeclinacion = 0.39782 * Seno(longitudSol);
        double cosenoDeclinacion = Math.Cos(Math.Asin(senoDeclinacion));
        double cosenoAngulo = (Coseno(ZenitOficial) - (senoDeclinacion * Seno(latitud))) / (cosenoDeclinacion * Coseno(latitud));
        if (cosenoAngulo is > 1 or < -1)
        {
            return null;
        }

        double angulo = salida ? 360 - Grados(Math.Acos(cosenoAngulo)) : Grados(Math.Acos(cosenoAngulo));
        angulo /= 15.0;
        double horaLocalMedia = angulo + ascensionRecta - (0.06571 * t) - 6.622;
        double horaUtc = Normalizar(horaLocalMedia - horaLongitud, 24);
        return fecha.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(horaUtc);
    }

    private static double Normalizar(double valor, double modulo)
    {
        double resto = valor % modulo;
        return resto < 0 ? resto + modulo : resto;
    }

    private static double Grados(double radianes) => radianes * 180.0 / Math.PI;

    private static double Radianes(double grados) => grados * Math.PI / 180.0;

    private static double Seno(double grados) => Math.Sin(Radianes(grados));

    private static double Coseno(double grados) => Math.Cos(Radianes(grados));

    private static double Tangente(double grados) => Math.Tan(Radianes(grados));
}
