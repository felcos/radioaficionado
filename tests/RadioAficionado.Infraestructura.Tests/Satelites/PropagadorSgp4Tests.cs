using FluentAssertions;
using RadioAficionado.Infraestructura.Satelites;

namespace RadioAficionado.Infraestructura.Tests.Satelites;

/// <summary>
/// Precision del propagador SGP4 contra los vectores de referencia publicos (Spacetrack Report 3 y Vallado et al.,
/// Revisiting Spacetrack Report 3, casos 00005 y 88888, constantes WGS-72). Valores de referencia en km y km/s en el marco TEME.
/// </summary>
public sealed class PropagadorSgp4Tests
{
    private static Tle Vanguard1()
    {
        // 1 00005U 58002B   00179.78495062  .00000023  00000-0  28098-4 0  4753
        // 2 00005  34.2682 348.7242 1859667 331.7664  19.3264 10.82419157413667
        return new Tle("VANGUARD 1", 5, new DateTime(2000, 6, 27, 18, 50, 19, 733, DateTimeKind.Utc),
            34.2682, 348.7242, 0.1859667, 331.7664, 19.3264, 10.82419157, 0.00000023, 0.28098e-4, 41366);
    }

    private static Tle Caso88888()
    {
        return new Tle("TEST 88888", 88888, new DateTime(1980, 10, 1, 23, 41, 24, DateTimeKind.Utc),
            72.8435, 115.9689, 0.0086731, 52.6988, 110.5714, 16.05824518, 0.00073094, 0.66816e-4, 10);
    }

    [Fact]
    public void Propagar_Vanguard1EnLaEpoca_CoincideConLaReferencia()
    {
        // Arrange
        PropagadorSgp4 propagador = PropagadorSgp4.Crear(Vanguard1());

        // Act
        VectorEstadoTeme v = propagador.PropagarMinutos(0.0);

        // Assert
        v.X.Should().BeApproximately(7022.46529266, 1e-4);
        v.Y.Should().BeApproximately(-1400.08296755, 1e-4);
        v.Z.Should().BeApproximately(0.03995155, 1e-4);
        v.Vx.Should().BeApproximately(1.893841015, 1e-6);
        v.Vy.Should().BeApproximately(6.405893759, 1e-6);
        v.Vz.Should().BeApproximately(4.534807250, 1e-6);
    }

    [Fact]
    public void Propagar_Vanguard1A360Minutos_CoincideConLaReferencia()
    {
        // Arrange
        PropagadorSgp4 propagador = PropagadorSgp4.Crear(Vanguard1());

        // Act
        VectorEstadoTeme v = propagador.PropagarMinutos(360.0);

        // Assert
        v.X.Should().BeApproximately(-7154.03120202, 1e-3);
        v.Y.Should().BeApproximately(-3783.17682504, 1e-3);
        v.Z.Should().BeApproximately(-3536.19412294, 1e-3);
        v.Vx.Should().BeApproximately(4.741887409, 1e-5);
        v.Vy.Should().BeApproximately(-4.151817765, 1e-5);
        v.Vz.Should().BeApproximately(-2.093935425, 1e-5);
    }

    [Fact]
    public void Propagar_Caso88888EnLaEpoca_CoincideConLaReferencia()
    {
        // Arrange
        PropagadorSgp4 propagador = PropagadorSgp4.Crear(Caso88888());

        // Act
        VectorEstadoTeme v = propagador.PropagarMinutos(0.0);

        // Assert (el informe original da los valores en precision simple: se admiten 10 m y 0,1 m/s)
        v.X.Should().BeApproximately(2328.97048951, 0.01);
        v.Y.Should().BeApproximately(-5995.22076416, 0.01);
        v.Z.Should().BeApproximately(1719.97067261, 0.01);
        v.Vx.Should().BeApproximately(2.91207230, 1e-4);
        v.Vy.Should().BeApproximately(-0.98341546, 1e-4);
        v.Vz.Should().BeApproximately(-7.09081703, 1e-4);
    }

    [Fact]
    public void Propagar_Caso88888A360Minutos_CoincideConLaReferencia()
    {
        // Arrange
        PropagadorSgp4 propagador = PropagadorSgp4.Crear(Caso88888());

        // Act
        VectorEstadoTeme v = propagador.PropagarMinutos(360.0);

        // Assert
        v.X.Should().BeApproximately(2456.10705566, 0.05);
        v.Y.Should().BeApproximately(-6071.93853760, 0.05);
        v.Z.Should().BeApproximately(1222.89727783, 0.05);
    }

    [Fact]
    public void Crear_ConOrbitaDeEspacioProfundo_LanzaPropagacionOrbitalException()
    {
        // Arrange (periodo de 12 h, tipo Molniya)
        Tle molniya = new("MOLNIYA", 99999, DateTime.UtcNow, 63.4, 10.0, 0.7, 270.0, 0.0, 2.0, 0.0, 0.0, 1);

        // Act
        Action accion = () => PropagadorSgp4.Crear(molniya);

        // Assert
        accion.Should().Throw<PropagacionOrbitalException>();
        PropagadorSgp4.EsEspacioProfundo(molniya).Should().BeTrue();
    }

    [Fact]
    public void Crear_ConExcentricidadInvalida_LanzaPropagacionOrbitalException()
    {
        // Arrange
        Tle invalido = new("MALO", 1, DateTime.UtcNow, 51.6, 10.0, 1.5, 0.0, 0.0, 15.5, 0.0, 0.0, 1);

        // Act
        Action accion = () => PropagadorSgp4.Crear(invalido);

        // Assert
        accion.Should().Throw<PropagacionOrbitalException>();
    }
}
