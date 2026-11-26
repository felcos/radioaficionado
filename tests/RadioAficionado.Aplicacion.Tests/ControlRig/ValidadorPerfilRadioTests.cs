using FluentAssertions;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.Tests.ControlRig;

/// <summary>
/// Pruebas de <see cref="ValidadorPerfilRadio"/>: listas blancas y rechazo de entradas maliciosas.
/// </summary>
public sealed class ValidadorPerfilRadioTests
{
    private static readonly CatalogoRadios _catalogo = new(
        new List<ModeloCatalogo>
        {
            new(1, "Hamlib", "Dummy", EstabilidadModelo.Estable),
            new(1036, "Yaesu", "FT-891", EstabilidadModelo.Estable),
            new(3073, "Icom", "IC-7300", EstabilidadModelo.Estable)
        },
        OrigenCatalogo.Motor, "Hamlib 4.6.1", null);

    private static readonly string[] _modelosNativos = { "Automatico", "YaesuFt891", "IcomIc7300" };

    private static ContextoValidacionPerfil Contexto(bool esLocal, params string[] puertos) =>
        new(_catalogo, puertos.Length == 0 ? new[] { "COM3", "COM4" } : puertos, _modelosNativos, esLocal);

    private static PerfilRadio Valido() => new()
    {
        Nombre = "HF - FT-891",
        Fabricante = "Yaesu",
        NombreModelo = "FT-891",
        IdModeloHamlib = 1036,
        Puerto = "COM3",
        Baudios = 38400,
        BitsDeDatos = 8,
        BitsDeParada = 2
    };

    private static IReadOnlyList<ErrorPerfil> Validar(PerfilRadio perfil, ContextoValidacionPerfil contexto) =>
        new ValidadorPerfilRadio().Validar(perfil, contexto);

    [Fact]
    public void Validar_PerfilCorrecto_NoDaErrores()
    {
        // Act & Assert
        Validar(Valido(), Contexto(esLocal: false)).Should().BeEmpty();
    }

    [Fact]
    public void Validar_ModeloFueraDelCatalogo_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { IdModeloHamlib = 999999 }, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.IdModeloHamlib));
    }

    [Fact]
    public void Validar_PerfilRemotoConPuertoQueNoExisteEnElEquipo_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Puerto = "COM99" }, Contexto(esLocal: false));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.Puerto) && e.Motivo.Contains("no existe", StringComparison.Ordinal));
    }

    [Fact]
    public void Validar_PerfilLocalConPuertoNoEnchufado_Acepta()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Puerto = "COM99" }, Contexto(esLocal: true));

        // Assert
        errores.Should().BeEmpty();
    }

    [Theory]
    [InlineData("-m")]
    [InlineData("--help")]
    [InlineData("COM3 && calc")]
    [InlineData("COM3;calc")]
    [InlineData("..\\..\\windows")]
    [InlineData("COM3\r\n-t 5")]
    [InlineData("$(calc)")]
    [InlineData("`calc`")]
    public void Validar_PuertoMalicioso_Rechaza(string puerto)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Puerto = puerto }, Contexto(esLocal: true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.Puerto));
    }

    [Fact]
    public void Validar_PuertoDemasiadoLargo_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Puerto = new string('A', 65) }, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.Puerto));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(12345)]
    [InlineData(2_000_000)]
    public void Validar_BaudiosFueraDeLaListaBlanca_Rechaza(int baudios)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Baudios = baudios }, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.Baudios));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(9600)]
    [InlineData(115200)]
    [InlineData(230400)]
    public void Validar_BaudiosPermitidos_Acepta(int baudios)
    {
        // Act & Assert
        Validar(Valido() with { Baudios = baudios }, Contexto(true)).Should().BeEmpty();
    }

    [Fact]
    public void Validar_BitsDeDatosYParadaFueraDeRango_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { BitsDeDatos = 9, BitsDeParada = 3 }, Contexto(true));

        // Assert
        errores.Select(e => e.Campo).Should().Contain(new[] { nameof(PerfilRadio.BitsDeDatos), nameof(PerfilRadio.BitsDeParada) });
    }

    [Fact]
    public void Validar_EnumeradoInvalido_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Paridad = (ParidadSerie)99, MetodoPtt = (MetodoPttPerfil)42 }, Contexto(true));

        // Assert
        errores.Select(e => e.Campo).Should().Contain(new[] { nameof(PerfilRadio.Paridad), nameof(PerfilRadio.MetodoPtt) });
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validar_NombreVacio_Rechaza(string nombre)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Nombre = nombre }, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.Nombre));
    }

    [Fact]
    public void Validar_NombreLargoOConControl_Rechaza()
    {
        // Act & Assert
        Validar(Valido() with { Nombre = new string('x', 61) }, Contexto(true)).Should().Contain(e => e.Campo == nameof(PerfilRadio.Nombre));
        Validar(Valido() with { Nombre = "a\nb" }, Contexto(true)).Should().Contain(e => e.Campo == nameof(PerfilRadio.Nombre));
    }

    [Fact]
    public void Validar_PerfilRemotoDeRadioDeRed_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Puerto = "192.168.1.50:4992" }, Contexto(esLocal: false));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.Puerto));
    }

    [Fact]
    public void Validar_PerfilLocalDeRadioDeRedConDireccionValida_Acepta()
    {
        // Act & Assert
        Validar(Valido() with { Puerto = "192.168.1.50:4992" }, Contexto(true)).Should().BeEmpty();
    }

    [Fact]
    public void Validar_RigctldExternoDesdeFuera_Rechaza()
    {
        // Arrange
        PerfilRadio perfil = new() { Nombre = "Externo", TipoConexion = TipoConexionPerfil.RigctldExterno, HostRigctld = "10.0.0.5", PuertoRigctld = 4532 };

        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(perfil, Contexto(esLocal: false));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.TipoConexion));
    }

    [Theory]
    [InlineData("localhost", 4532, true)]
    [InlineData("rig.local", 4533, true)]
    [InlineData("host con espacios", 4532, false)]
    [InlineData("-host", 4532, false)]
    [InlineData("localhost", 0, false)]
    [InlineData("localhost", 70000, false)]
    public void Validar_RigctldExternoLocal_SegunHostYPuerto(string host, int puerto, bool valido)
    {
        // Arrange
        PerfilRadio perfil = new() { Nombre = "Externo", TipoConexion = TipoConexionPerfil.RigctldExterno, HostRigctld = host, PuertoRigctld = puerto };

        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(perfil, Contexto(esLocal: true));

        // Assert
        (errores.Count == 0).Should().Be(valido);
    }

    [Fact]
    public void Validar_CatNativoConModeloValido_Acepta()
    {
        // Arrange
        PerfilRadio perfil = Valido() with { TipoConexion = TipoConexionPerfil.CatNativo, ModeloNativo = "YaesuFt891", IdModeloHamlib = 0 };

        // Act & Assert
        Validar(perfil, Contexto(true)).Should().BeEmpty();
    }

    [Fact]
    public void Validar_CatNativoConModeloDesconocido_Rechaza()
    {
        // Arrange
        PerfilRadio perfil = Valido() with { TipoConexion = TipoConexionPerfil.CatNativo, ModeloNativo = "Inventado", IdModeloHamlib = 0 };

        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(perfil, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.ModeloNativo));
    }

    [Fact]
    public void Validar_PuertoPttSinMetodoPorLinea_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { MetodoPtt = MetodoPttPerfil.Cat, PuertoPtt = "COM4" }, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.PuertoPtt));
    }

    [Fact]
    public void Validar_PttPorRtsConPuertoPropioEnumerado_Acepta()
    {
        // Act & Assert
        Validar(Valido() with { MetodoPtt = MetodoPttPerfil.Rts, PuertoPtt = "COM4" }, Contexto(esLocal: false)).Should().BeEmpty();
    }

    [Fact]
    public void Validar_PuertoPttRemotoQueNoExiste_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { MetodoPtt = MetodoPttPerfil.Dtr, PuertoPtt = "COM88" }, Contexto(esLocal: false));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.PuertoPtt));
    }

    [Fact]
    public void Validar_PuertoPttMalicioso_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { MetodoPtt = MetodoPttPerfil.Dtr, PuertoPtt = "-r" }, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.PuertoPtt));
    }

    [Fact]
    public void Validar_CatNativoConPuertoPttPropio_Rechaza()
    {
        // Arrange
        PerfilRadio perfil = Valido() with
        {
            TipoConexion = TipoConexionPerfil.CatNativo, ModeloNativo = "YaesuFt891", IdModeloHamlib = 0,
            MetodoPtt = MetodoPttPerfil.Rts, PuertoPtt = "COM4"
        };

        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(perfil, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.PuertoPtt) && e.Motivo.Contains("respaldo", StringComparison.Ordinal));
    }

    [Fact]
    public void Validar_DummySinPuerto_Acepta()
    {
        // Arrange
        PerfilRadio perfil = new() { Nombre = "Prueba", Fabricante = "Hamlib", NombreModelo = "Dummy", IdModeloHamlib = 1 };

        // Act & Assert
        Validar(perfil, Contexto(esLocal: false)).Should().BeEmpty();
    }

    [Fact]
    public void Validar_HamlibSinPuertoYNoDummy_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Puerto = "" }, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.Puerto));
    }

    [Fact]
    public void Validar_PermitirPuertoVacio_AceptaPerfilesImportados()
    {
        // Arrange
        ContextoValidacionPerfil contexto = Contexto(true) with { PermitirPuertoVacio = true };

        // Act & Assert
        Validar(Valido() with { Puerto = "" }, contexto).Should().BeEmpty();
    }

    [Theory]
    [InlineData(50)]
    [InlineData(6000)]
    public void Validar_PollingFueraDeRango_Rechaza(int polling)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { IntervaloPollingMs = polling }, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.IntervaloPollingMs));
    }

    [Fact]
    public void Validar_PotenciaYDesplazamientosFueraDeRango_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(
            Valido() with { PotenciaMaximaVatios = 0, DesplazamientoSplitSimuladoHz = 50_000, DesplazamientoTransverterHz = 400_000_000_000L },
            Contexto(true));

        // Assert
        errores.Select(e => e.Campo).Should().Contain(new[]
        {
            nameof(PerfilRadio.PotenciaMaximaVatios),
            nameof(PerfilRadio.DesplazamientoSplitSimuladoHz),
            nameof(PerfilRadio.DesplazamientoTransverterHz)
        });
    }

    [Fact]
    public void Validar_DireccionCivFueraDeRango_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { DireccionCiv = 300 }, Contexto(true));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.DireccionCiv));
    }

    [Fact]
    public void Validar_TransverterConDesplazamientoRazonable_Acepta()
    {
        // Act & Assert
        Validar(Valido() with { DesplazamientoTransverterHz = 116_000_000 }, Contexto(true)).Should().BeEmpty();
    }

    [Fact]
    public void Validar_ElMensajeDeErrorNoIncluyeElValorRecibido()
    {
        // Arrange
        string secretoDeEntrada = "COM3;claveSecreta123";

        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Puerto = secretoDeEntrada }, Contexto(true));

        // Assert
        errores.Should().NotBeEmpty();
        errores.Should().OnlyContain(e => !e.Motivo.Contains("claveSecreta123", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("COM3", true)]
    [InlineData("/dev/ttyUSB0", true)]
    [InlineData("/dev/cu.usbserial-0001", true)]
    [InlineData("-x", false)]
    [InlineData("", false)]
    public void EsPuertoSeguro_Texto_DevuelveLoEsperado(string puerto, bool esperado)
    {
        // Act & Assert
        ValidadorPerfilRadio.EsPuertoSeguro(puerto).Should().Be(esperado);
    }
}
