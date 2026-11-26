using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Nativo.Rig.Hamlib;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas de seguridad y de forma de <see cref="ConstructorArgumentosRigctld"/>.
/// </summary>
public sealed class ConstructorArgumentosRigctldTests
{
    private static PerfilRadio Ft891() => new()
    {
        Nombre = "HF",
        Fabricante = "Yaesu",
        NombreModelo = "FT-891",
        IdModeloHamlib = 1036,
        Puerto = "COM3",
        Baudios = 38400,
        BitsDeDatos = 8,
        BitsDeParada = 2,
        ControlFlujo = ControlFlujoSerie.Hardware
    };

    [Fact]
    public void Construir_SiempreEscuchaSoloEnLoopback()
    {
        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(Ft891(), 4600);

        // Assert
        int indice = args.ToList().IndexOf("-T");
        indice.Should().BeGreaterThanOrEqualTo(0);
        args[indice + 1].Should().Be("127.0.0.1");
    }

    [Theory]
    [InlineData(MetodoPttPerfil.Cat)]
    [InlineData(MetodoPttPerfil.Dtr)]
    [InlineData(MetodoPttPerfil.Rts)]
    [InlineData(MetodoPttPerfil.Vox)]
    public void Construir_CualquierMetodoPtt_MantieneElLoopback(MetodoPttPerfil metodo)
    {
        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(Ft891() with { MetodoPtt = metodo }, 4600);

        // Assert
        args.Should().ContainInOrder("-T", "127.0.0.1");
        args.Should().NotContain("0.0.0.0");
    }

    [Fact]
    public void Construir_Ft891_GeneraLosArgumentosEsperados()
    {
        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(Ft891(), 4600);

        // Assert
        args.Should().Equal(
            "-m", "1036", "-r", "COM3", "-s", "38400", "-t", "4600", "-T", "127.0.0.1",
            "-C", "data_bits=8", "-C", "stop_bits=2", "-C", "serial_parity=None", "-C", "serial_handshake=Hardware",
            "-C", "dtr_state=Unset", "-C", "rts_state=Unset");
    }

    [Fact]
    public void Construir_PttPorDtrConPuertoPropio_AnadePuertoYTipo()
    {
        // Arrange
        PerfilRadio perfil = Ft891() with { MetodoPtt = MetodoPttPerfil.Dtr, PuertoPtt = "COM7" };

        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(perfil, 4600);

        // Assert
        args.Should().ContainInOrder("-P", "DTR", "-p", "COM7");
    }

    [Fact]
    public void Construir_PttPorRtsSinPuertoPropio_UsaElPuertoDeControl()
    {
        // Arrange
        PerfilRadio perfil = Ft891() with { MetodoPtt = MetodoPttPerfil.Rts };

        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(perfil, 4600);

        // Assert
        args.Should().ContainInOrder("-P", "RTS", "-p", "COM3");
    }

    [Fact]
    public void Construir_PttVox_DesactivaElPttDelMotor()
    {
        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(Ft891() with { MetodoPtt = MetodoPttPerfil.Vox }, 4600);

        // Assert
        args.Should().ContainInOrder("-P", "None");
    }

    [Fact]
    public void Construir_LineasDtrYRtsEnReposo_SePasanComoConf()
    {
        // Arrange
        PerfilRadio perfil = Ft891() with { EstadoDtr = EstadoLineaSerie.Alta, EstadoRts = EstadoLineaSerie.Baja };

        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(perfil, 4600);

        // Assert
        args.Should().Contain("dtr_state=ON");
        args.Should().Contain("rts_state=OFF");
    }

    [Fact]
    public void Construir_ModeloDummySinPuerto_NoPasaPuertoNiBaudios()
    {
        // Arrange
        PerfilRadio dummy = new() { Nombre = "Prueba", Fabricante = "Hamlib", NombreModelo = "Dummy", IdModeloHamlib = 1 };

        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(dummy, 4600);

        // Assert
        args.Should().Equal("-m", "1", "-t", "4600", "-T", "127.0.0.1");
    }

    [Fact]
    public void Construir_RadioDeRed_NoPasaOpcionesDeSerie()
    {
        // Arrange
        PerfilRadio flex = new() { Nombre = "Flex", IdModeloHamlib = 2036, Puerto = "192.168.1.50:4992" };

        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(flex, 4600);

        // Assert
        args.Should().ContainInOrder("-r", "192.168.1.50:4992");
        args.Should().NotContain("-s");
        args.Should().NotContain(a => a.StartsWith("data_bits", StringComparison.Ordinal));
    }

    [Fact]
    public void Construir_CivConfigurado_AnadeLaDireccion()
    {
        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(Ft891() with { DireccionCiv = 148 }, 4600);

        // Assert
        args.Should().ContainInOrder("-c", "148");
    }

    [Theory]
    [InlineData("-m")]
    [InlineData("--help")]
    [InlineData("COM3 -m 2")]
    [InlineData("COM3\n-t 80")]
    public void Construir_PuertoMalicioso_Rechazado(string puertoMalicioso)
    {
        // Arrange
        PerfilRadio perfil = Ft891() with { Puerto = puertoMalicioso };

        // Act
        Action accion = () => ConstructorArgumentosRigctld.Construir(perfil, 4600);

        // Assert: un valor que empieza por guion o lleva control se rechaza; los espacios van como un unico argumento (sin shell).
        if (puertoMalicioso.StartsWith('-') || puertoMalicioso.Any(char.IsControl))
        {
            accion.Should().Throw<ArgumentException>();
        }
        else
        {
            IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(perfil, 4600);
            args.Should().Contain(puertoMalicioso);
            args.Count(a => a == "-m").Should().Be(1);
        }
    }

    [Fact]
    public void Construir_PuertoPttMalicioso_Rechazado()
    {
        // Arrange
        PerfilRadio perfil = Ft891() with { MetodoPtt = MetodoPttPerfil.Dtr, PuertoPtt = "-r" };

        // Act
        Action accion = () => ConstructorArgumentosRigctld.Construir(perfil, 4600);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Construir_PerfilNoHamlib_Lanza()
    {
        // Act
        Action accion = () => ConstructorArgumentosRigctld.Construir(Ft891() with { TipoConexion = TipoConexionPerfil.CatNativo }, 4600);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Construir_SinModelo_Lanza()
    {
        // Act
        Action accion = () => ConstructorArgumentosRigctld.Construir(Ft891() with { IdModeloHamlib = 0 }, 4600);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(70000)]
    public void Construir_PuertoTcpFueraDeRango_Lanza(int puerto)
    {
        // Act
        Action accion = () => ConstructorArgumentosRigctld.Construir(Ft891(), puerto);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(ParidadSerie.Ninguna, "None")]
    [InlineData(ParidadSerie.Impar, "Odd")]
    [InlineData(ParidadSerie.Par, "Even")]
    [InlineData(ParidadSerie.Marca, "Mark")]
    [InlineData(ParidadSerie.Espacio, "Space")]
    public void NombreParidad_Valor_DevuelveElNombreDeHamlib(ParidadSerie paridad, string esperado)
    {
        // Act & Assert
        ConstructorArgumentosRigctld.NombreParidad(paridad).Should().Be(esperado);
    }

    [Theory]
    [InlineData(ControlFlujoSerie.Ninguno, "None")]
    [InlineData(ControlFlujoSerie.Hardware, "Hardware")]
    [InlineData(ControlFlujoSerie.Software, "XONXOFF")]
    public void NombreControlFlujo_Valor_DevuelveElNombreDeHamlib(ControlFlujoSerie flujo, string esperado)
    {
        // Act & Assert
        ConstructorArgumentosRigctld.NombreControlFlujo(flujo).Should().Be(esperado);
    }
}

/// <summary>
/// Pruebas del disyuntor del motor (5 fallos en 60 s por defecto).
/// </summary>
public sealed class DisyuntorMotorTests
{
    private static readonly DateTimeOffset _inicio = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void RegistrarFallo_CuatroFallosEn60s_SigueCerrado()
    {
        // Arrange
        DisyuntorMotor disyuntor = new();

        // Act
        bool abierto = false;
        for (int i = 0; i < 4; i++)
        {
            abierto = disyuntor.RegistrarFallo(_inicio.AddSeconds(i * 10));
        }

        // Assert
        abierto.Should().BeFalse();
        disyuntor.Abierto.Should().BeFalse();
    }

    [Fact]
    public void RegistrarFallo_CincoFallosEn60s_SeAbre()
    {
        // Arrange
        DisyuntorMotor disyuntor = new();

        // Act
        bool abierto = false;
        for (int i = 0; i < 5; i++)
        {
            abierto = disyuntor.RegistrarFallo(_inicio.AddSeconds(i * 10));
        }

        // Assert
        abierto.Should().BeTrue();
    }

    [Fact]
    public void RegistrarFallo_CincoFallosPeroDistribuidosEnMasDe60s_NoSeAbre()
    {
        // Arrange
        DisyuntorMotor disyuntor = new();

        // Act
        bool abierto = false;
        for (int i = 0; i < 5; i++)
        {
            abierto = disyuntor.RegistrarFallo(_inicio.AddSeconds(i * 20));
        }

        // Assert
        abierto.Should().BeFalse();
    }

    [Fact]
    public void Reiniciar_TrasAbrirse_LoCierraYOlvidaLosFallos()
    {
        // Arrange
        DisyuntorMotor disyuntor = new(maximoFallos: 2);
        disyuntor.RegistrarFallo(_inicio);
        disyuntor.RegistrarFallo(_inicio.AddSeconds(1));

        // Act
        disyuntor.Reiniciar();

        // Assert
        disyuntor.Abierto.Should().BeFalse();
        disyuntor.RegistrarFallo(_inicio.AddSeconds(2)).Should().BeFalse();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(4, 8)]
    [InlineData(9, 8)]
    public void EsperaCreciente_FallosSeguidos_DuplicaConTopeDe8Segundos(int fallos, int segundosEsperados)
    {
        // Act
        TimeSpan espera = DisyuntorMotor.EsperaCreciente(fallos);

        // Assert
        espera.Should().Be(TimeSpan.FromSeconds(segundosEsperados));
    }

    [Fact]
    public void Constructor_MenosDeUnFallo_Lanza()
    {
        // Act
        Action accion = () => new DisyuntorMotor(0);

        // Assert
        accion.Should().Throw<ArgumentOutOfRangeException>();
    }
}
