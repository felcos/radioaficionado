namespace RadioAficionado.Dominio.Satelites;

/// <summary>
/// Estado instantaneo de un satelite visto desde el observador, con la velocidad radial necesaria para el Doppler.
/// </summary>
/// <param name="Posicion">Posicion topocentrica (azimut, elevacion, distancia) y subsatelite.</param>
/// <param name="VelocidadRadialKmS">Velocidad radial en km/s: positiva si el satelite se aleja, negativa si se acerca.</param>
/// <param name="Momento">Instante UTC al que corresponde el estado.</param>
public sealed record EstadoDopplerSatelite(PosicionSatelite Posicion, double VelocidadRadialKmS, DateTime Momento)
{
    /// <summary>Velocidad de la luz en km/s.</summary>
    public const double VelocidadLuzKmS = 299792.458;

    /// <summary>Cociente velocidad radial entre velocidad de la luz (beta), positivo si se aleja.</summary>
    public double Beta => VelocidadRadialKmS / VelocidadLuzKmS;
}
