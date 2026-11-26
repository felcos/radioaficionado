using FluentAssertions;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.Tests.ControlRig;

/// <summary>
/// Pruebas de <see cref="DerivadorValoresPerfil"/>: valores propuestos a partir de las capacidades del modelo
/// (los valores de entrada son los de las capturas reales de Hamlib 4.6.1).
/// </summary>
public sealed class DerivadorValoresPerfilTests
{
    // rigctl -m 1036 -u: "Serial speed: 4800..38400 baud, 8N2, ctrl=CTS/RTS", "Can set PTT: Y"
    private static readonly CapacidadesModelo _ft891 = new(
        1036, "FT-891", "Yaesu", EstabilidadModelo.Estable, TipoPuertoModelo.Serie,
        4800, 38400, 8, ParidadSerie.Ninguna, 2, ControlFlujoSerie.Hardware, true, true, true, true);

    // rigctl -m 3073 -u: "Serial speed: 4800..115200 baud, 8N1, ctrl=NONE"
    private static readonly CapacidadesModelo _ic7300 = new(
        3073, "IC-7300", "Icom", EstabilidadModelo.Estable, TipoPuertoModelo.Serie,
        4800, 115200, 8, ParidadSerie.Ninguna, 1, ControlFlujoSerie.Ninguno, true, true, true, true);

    private static readonly CapacidadesModelo _dummy = new(
        1, "Dummy", "Hamlib", EstabilidadModelo.Estable, TipoPuertoModelo.Ninguno,
        null, null, null, null, null, null, true, true, true, true);

    [Fact]
    public void Proponer_Ft891_UsaElMayorBaudioYLosAjustesAnunciados()
    {
        // Arrange
        ModeloCatalogo modelo = new(1036, "Yaesu", "FT-891", EstabilidadModelo.Estable, ModeloNativo: "YaesuFt891");

        // Act
        PerfilRadio perfil = DerivadorValoresPerfil.Proponer(modelo, _ft891, "HF - FT-891");

        // Assert
        perfil.Nombre.Should().Be("HF - FT-891");
        perfil.IdModeloHamlib.Should().Be(1036);
        perfil.Fabricante.Should().Be("Yaesu");
        perfil.ModeloNativo.Should().Be("YaesuFt891");
        perfil.Baudios.Should().Be(38400);
        perfil.BitsDeDatos.Should().Be(8);
        perfil.BitsDeParada.Should().Be(2);
        perfil.ControlFlujo.Should().Be(ControlFlujoSerie.Hardware);
        perfil.MetodoPtt.Should().Be(MetodoPttPerfil.Cat);
        perfil.Split.Should().Be(ModoSplit.Ninguno);
        perfil.TipoConexion.Should().Be(TipoConexionPerfil.Hamlib);
    }

    [Fact]
    public void Proponer_Ic7300_Usa115200Con1BitDeParadaSinFlujo()
    {
        // Arrange
        ModeloCatalogo modelo = new(3073, "Icom", "IC-7300", EstabilidadModelo.Estable);

        // Act
        PerfilRadio perfil = DerivadorValoresPerfil.Proponer(modelo, _ic7300, "IC-7300");

        // Assert
        perfil.Baudios.Should().Be(115200);
        perfil.BitsDeParada.Should().Be(1);
        perfil.ControlFlujo.Should().Be(ControlFlujoSerie.Ninguno);
    }

    [Fact]
    public void Proponer_SinCapacidades_DejaLosValoresPorDefecto()
    {
        // Arrange
        ModeloCatalogo modelo = new(1036, "Yaesu", "FT-891", EstabilidadModelo.Estable);

        // Act
        PerfilRadio perfil = DerivadorValoresPerfil.Proponer(modelo, null, "X");

        // Assert
        perfil.Baudios.Should().Be(38400);
        perfil.BitsDeParada.Should().Be(1);
    }

    [Fact]
    public void Proponer_ModeloSoloDelRespaldo_UsaCatNativo()
    {
        // Arrange
        ModeloCatalogo modelo = new(0, "Icom", "IC-7400", EstabilidadModelo.Desconocida, ModeloNativo: "IcomIc7400");

        // Act
        PerfilRadio perfil = DerivadorValoresPerfil.Proponer(modelo, null, "IC-7400");

        // Assert
        perfil.TipoConexion.Should().Be(TipoConexionPerfil.CatNativo);
        perfil.ModeloNativo.Should().Be("IcomIc7400");
    }

    [Fact]
    public void AplicarCapacidades_ModeloSinPttPorCatEnPuertoSerie_ProponePttPorRts()
    {
        // Arrange
        CapacidadesModelo sinPtt = _ft891 with { PuedeActivarPttPorCat = false };

        // Act
        PerfilRadio perfil = DerivadorValoresPerfil.AplicarCapacidades(new PerfilRadio(), sinPtt);

        // Assert
        perfil.MetodoPtt.Should().Be(MetodoPttPerfil.Rts);
    }

    [Fact]
    public void AplicarCapacidades_ModeloDummy_NoTocaLaComunicacionSerie()
    {
        // Arrange
        PerfilRadio original = new() { Baudios = 9600, BitsDeParada = 2 };

        // Act
        PerfilRadio perfil = DerivadorValoresPerfil.AplicarCapacidades(original, _dummy);

        // Assert
        perfil.Baudios.Should().Be(9600);
        perfil.BitsDeParada.Should().Be(2);
    }

    [Fact]
    public void AplicarCapacidades_CambiarDeModelo_NoActivaElSplit()
    {
        // Act
        PerfilRadio perfil = DerivadorValoresPerfil.AplicarCapacidades(new PerfilRadio { Split = ModoSplit.Radio }, _ft891);

        // Assert
        perfil.Split.Should().Be(ModoSplit.Ninguno);
    }

    [Theory]
    [InlineData(4800, 38400, 38400)]
    [InlineData(4800, 115200, 115200)]
    [InlineData(300, 9600, 9600)]
    [InlineData(4800, 500000, 230400)]
    [InlineData(5000, 7000, 38400)]
    public void ElegirBaudios_Rango_DevuelveElMayorPermitidoQueCabe(int minimo, int maximo, int esperado)
    {
        // Arrange
        CapacidadesModelo caps = _ft891 with { BaudiosMinimo = minimo, BaudiosMaximo = maximo };

        // Act
        int baudios = DerivadorValoresPerfil.ElegirBaudios(caps, 38400);

        // Assert
        baudios.Should().Be(esperado);
    }

    [Fact]
    public void ElegirBaudios_SinRango_DevuelveElValorPorDefecto()
    {
        // Act & Assert
        DerivadorValoresPerfil.ElegirBaudios(_dummy, 19200).Should().Be(19200);
    }

    [Fact]
    public void Proponer_ElPerfilPropuestoConPuertoPasaLaValidacion()
    {
        // Arrange
        ModeloCatalogo modelo = new(1036, "Yaesu", "FT-891", EstabilidadModelo.Estable);
        CatalogoRadios catalogo = new(new[] { modelo }, OrigenCatalogo.Motor, null, null);
        PerfilRadio perfil = DerivadorValoresPerfil.Proponer(modelo, _ft891, "HF") with { Puerto = "COM3" };

        // Act
        IReadOnlyList<ErrorPerfil> errores = new ValidadorPerfilRadio().Validar(
            perfil, new ContextoValidacionPerfil(catalogo, new[] { "COM3" }, new[] { "Automatico" }, true));

        // Assert
        errores.Should().BeEmpty();
    }
}
