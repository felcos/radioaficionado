using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas de <see cref="ParserCapacidadesHamlib"/> sobre capturas reales de <c>rigctl -m N -u</c> (Hamlib 4.6.1).
/// </summary>
public sealed class ParserCapacidadesHamlibTests
{
    [Fact]
    public void Parsear_Ft891_LeeLaComunicacionAnunciada()
    {
        // Act
        CapacidadesModelo caps = ParserCapacidadesHamlib.Parsear(CapturasHamlib.Capacidades(1036), 1036);

        // Assert
        caps.Nombre.Should().Be("FT-891");
        caps.Fabricante.Should().Be("Yaesu");
        caps.TipoPuerto.Should().Be(TipoPuertoModelo.Serie);
        caps.BaudiosMinimo.Should().Be(4800);
        caps.BaudiosMaximo.Should().Be(38400);
        caps.BitsDeDatos.Should().Be(8);
        caps.Paridad.Should().Be(ParidadSerie.Ninguna);
        caps.BitsDeParada.Should().Be(2);
        caps.ControlFlujo.Should().Be(ControlFlujoSerie.Hardware);
    }

    [Fact]
    public void Parsear_Ft891_AnunciaPttPorCatYLecturaDeSwrYAlc()
    {
        // Act
        CapacidadesModelo caps = ParserCapacidadesHamlib.Parsear(CapturasHamlib.Capacidades(1036), 1036);

        // Assert
        caps.PuedeActivarPttPorCat.Should().BeTrue();
        caps.LeeSwr.Should().BeTrue();
        caps.LeeAlc.Should().BeTrue();
        caps.SoportaSplit.Should().BeTrue();
    }

    [Fact]
    public void Parsear_Ic7300_Lee4800A115200Con8N1SinFlujo()
    {
        // Act
        CapacidadesModelo caps = ParserCapacidadesHamlib.Parsear(CapturasHamlib.Capacidades(3073), 3073);

        // Assert
        caps.BaudiosMinimo.Should().Be(4800);
        caps.BaudiosMaximo.Should().Be(115200);
        caps.BitsDeParada.Should().Be(1);
        caps.ControlFlujo.Should().Be(ControlFlujoSerie.Ninguno);
        caps.Estabilidad.Should().Be(EstabilidadModelo.Estable);
    }

    [Fact]
    public void Parsear_Dummy_NoUsaPuerto()
    {
        // Act
        CapacidadesModelo caps = ParserCapacidadesHamlib.Parsear(CapturasHamlib.Capacidades(1), 1);

        // Assert
        caps.TipoPuerto.Should().Be(TipoPuertoModelo.Ninguno);
        caps.BaudiosMaximo.Should().BeNull();
        caps.PuedeActivarPttPorCat.Should().BeTrue();
    }

    [Fact]
    public void Parsear_FlexRadio6xxx_EsUnaConexionDeRed()
    {
        // Act
        CapacidadesModelo caps = ParserCapacidadesHamlib.Parsear(CapturasHamlib.Capacidades(2036), 2036);

        // Assert
        caps.TipoPuerto.Should().Be(TipoPuertoModelo.Red);
    }

    [Theory]
    [InlineData(2029)]
    [InlineData(2037)]
    [InlineData(3085)]
    public void Parsear_OtrosModelosCapturados_LeenSuNombreYUnRangoDeBaudios(int id)
    {
        // Act
        CapacidadesModelo caps = ParserCapacidadesHamlib.Parsear(CapturasHamlib.Capacidades(id), id);

        // Assert
        caps.Nombre.Should().NotBeNullOrWhiteSpace();
        caps.IdHamlib.Should().Be(id);
        caps.BaudiosMaximo.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Parsear_TextoSinModelo_LanzaFormatoInesperado()
    {
        // Act
        Action accion = () => ParserCapacidadesHamlib.Parsear("Algo distinto\nSin datos\n", 5);

        // Assert
        accion.Should().Throw<FormatoHamlibInesperadoException>();
    }

    [Fact]
    public void Parsear_Vacio_LanzaFormatoInesperado()
    {
        // Act
        Action accion = () => ParserCapacidadesHamlib.Parsear("", 5);

        // Assert
        accion.Should().Throw<FormatoHamlibInesperadoException>();
    }
}
