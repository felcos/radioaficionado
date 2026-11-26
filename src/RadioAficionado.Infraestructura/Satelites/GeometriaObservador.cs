using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Infraestructura.Satelites;

/// <summary>
/// Geometria entre un satelite (vector TEME de SGP4) y un observador en tierra: azimut, elevacion, distancia, velocidad
/// radial analitica y punto subsatelite sobre el elipsoide WGS-84. El tiempo sideral es el medio de Greenwich (IAU-1982),
/// sin movimiento polar: error de apuntado muy inferior a 0,01 grados.
/// </summary>
public static class GeometriaObservador
{
    private const double RadioEcuatorialKm = 6378.137;
    private const double Aplanamiento = 1.0 / 298.257223563;
    private const double VelocidadAngularTierra = 7.2921158553e-5;
    private const double GradosARadianes = Math.PI / 180.0;
    private const double RadianesAGrados = 180.0 / Math.PI;
    private const double DosPi = 2.0 * Math.PI;

    /// <summary>
    /// Normaliza un instante a UTC: los instantes locales se convierten y los de tipo no especificado se consideran UTC.
    /// </summary>
    /// <param name="momento">Instante.</param>
    /// <returns>Instante en UTC.</returns>
    public static DateTime AUtc(DateTime momento)
    {
        return momento.Kind == DateTimeKind.Local
            ? momento.ToUniversalTime()
            : DateTime.SpecifyKind(momento, DateTimeKind.Utc);
    }

    /// <summary>
    /// Dia juliano de un instante UTC, exacto al tick.
    /// </summary>
    /// <param name="momento">Instante UTC.</param>
    /// <returns>Dia juliano.</returns>
    public static double DiaJuliano(DateTime momento)
    {
        DateTime utc = AUtc(momento);
        return 1721425.5 + utc.Ticks / (double)TimeSpan.TicksPerDay;
    }

    /// <summary>
    /// Tiempo sideral medio de Greenwich en radianes (0 a 2 pi).
    /// </summary>
    /// <param name="momento">Instante UTC.</param>
    /// <returns>GMST en radianes.</returns>
    public static double TiempoSideral(DateTime momento)
    {
        double jd = DiaJuliano(momento);
        double t = (jd - 2451545.0) / 36525.0;
        double segundos = 67310.54841
            + (876600.0 * 3600.0 + 8640184.812866) * t
            + 0.093104 * t * t
            - 6.2e-6 * t * t * t;
        double rad = segundos % 86400.0 / 86400.0 * DosPi;
        if (rad < 0.0)
        {
            rad += DosPi;
        }

        return rad;
    }

    /// <summary>
    /// Observa un vector de estado TEME desde un observador al nivel del elipsoide.
    /// </summary>
    /// <param name="estado">Vector de estado del satelite (km, km/s).</param>
    /// <param name="observador">Coordenadas geodesicas del observador.</param>
    /// <param name="momento">Instante UTC del vector.</param>
    /// <returns>Posicion topocentrica y velocidad radial (positiva si el satelite se aleja).</returns>
    public static EstadoDopplerSatelite Observar(VectorEstadoTeme estado, Coordenadas observador, DateTime momento)
    {
        double gmst = TiempoSideral(momento);
        double lat = observador.Latitud * GradosARadianes;
        double lst = gmst + observador.Longitud * GradosARadianes;
        double sinLat = Math.Sin(lat);
        double cosLat = Math.Cos(lat);
        double sinLst = Math.Sin(lst);
        double cosLst = Math.Cos(lst);

        double e2 = Aplanamiento * (2.0 - Aplanamiento);
        double n = RadioEcuatorialKm / Math.Sqrt(1.0 - e2 * sinLat * sinLat);
        double xObs = n * cosLat * cosLst;
        double yObs = n * cosLat * sinLst;
        double zObs = n * (1.0 - e2) * sinLat;

        double vxObs = -VelocidadAngularTierra * yObs;
        double vyObs = VelocidadAngularTierra * xObs;

        double rx = estado.X - xObs;
        double ry = estado.Y - yObs;
        double rz = estado.Z - zObs;
        double distancia = Math.Sqrt(rx * rx + ry * ry + rz * rz);

        double vrx = estado.Vx - vxObs;
        double vry = estado.Vy - vyObs;
        double vrz = estado.Vz;
        double velocidadRadial = (rx * vrx + ry * vry + rz * vrz) / distancia;

        double sur = sinLat * cosLst * rx + sinLat * sinLst * ry - cosLat * rz;
        double este = -sinLst * rx + cosLst * ry;
        double arriba = cosLat * cosLst * rx + cosLat * sinLst * ry + sinLat * rz;

        double azimut = Math.Atan2(este, -sur) * RadianesAGrados;
        if (azimut < 0.0)
        {
            azimut += 360.0;
        }

        double cociente = Math.Clamp(arriba / distancia, -1.0, 1.0);
        double elevacion = Math.Asin(cociente) * RadianesAGrados;

        // Punto subsatelite: TEME a ECEF y latitud geodesica por iteracion
        double cosG = Math.Cos(gmst);
        double sinG = Math.Sin(gmst);
        double xEcef = estado.X * cosG + estado.Y * sinG;
        double yEcef = -estado.X * sinG + estado.Y * cosG;
        double zEcef = estado.Z;
        double p = Math.Sqrt(xEcef * xEcef + yEcef * yEcef);
        double longitudSat = Math.Atan2(yEcef, xEcef) * RadianesAGrados;
        double latSat = Math.Atan2(zEcef, p * (1.0 - e2));
        double altitud = 0.0;
        for (int i = 0; i < 6; i++)
        {
            double sinPhi = Math.Sin(latSat);
            double nPhi = RadioEcuatorialKm / Math.Sqrt(1.0 - e2 * sinPhi * sinPhi);
            altitud = p / Math.Cos(latSat) - nPhi;
            latSat = Math.Atan2(zEcef, p * (1.0 - e2 * nPhi / (nPhi + altitud)));
        }

        PosicionSatelite posicion = new(
            latSat * RadianesAGrados,
            longitudSat,
            altitud,
            azimut,
            elevacion,
            distancia,
            elevacion > 0.0);

        return new EstadoDopplerSatelite(posicion, velocidadRadial, AUtc(momento));
    }
}
