using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Nativo.Rig;
using RadioAficionado.Nativo.Rig.Conexion;
using RadioAficionado.Nativo.Rig.Decoradores;
using RadioAficionado.Nativo.Rig.Hamlib;
using RadioAficionado.Nativo.Rig.Ptt;

namespace RadioAficionado.Infraestructura.Tests.Rig.Ptt;

/// <summary>
/// Pruebas de los controladores de PTT que resuelve el control del radio (orden, DTR, RTS y VOX), de su integracion en
/// <see cref="ControlRigConMetodoPtt"/> y de la traduccion del perfil (argumentos del motor y ajustes del respaldo nativo).
/// </summary>
public sealed class ControladoresSobreControlRigTests
{
    // ---------------------------------------------------------------- lineas serie

    [Fact]
    public async Task LineaSerie_ConRespaldoNativo_ActivaLaLineaDtrDeVerdad_NoLaOrdenGenerica()
    {
        // Arrange
        ControlRigFalso radio = new() { Conectado = true };
        ControladorPttLineaSerie controlador = new(radio, esDtr: true, lineaPorMotor: false);

        // Act
        await controlador.ActivarAsync();
        await controlador.LiberarAsync();

        // Assert
        radio.Llamadas.Should().Equal("PTTDTR 1", "PTTDTR 0");
    }

    [Fact]
    public async Task LineaSerie_ConElMotorHamlib_EnviaLaOrdenDePttPorqueElMotorLlevaElPttType()
    {
        // Arrange
        ControlRigFalso radio = new() { Conectado = true };
        ControladorPttLineaSerie controlador = new(radio, esDtr: false, lineaPorMotor: true);

        // Act
        await controlador.ActivarAsync();

        // Assert
        radio.Llamadas.Should().Equal("PTT 1");
        controlador.EstaActivo.Should().BeTrue();
    }

    [Fact]
    public async Task LineaSerie_PolaridadInvertidaEnRespaldo_ElReposoEsAltoYElPttActivoEsBajo()
    {
        // Arrange
        ControlRigFalso radio = new() { Conectado = true };
        ControladorPttLineaSerie controlador = new(radio, esDtr: false, lineaPorMotor: false, invertida: true);

        // Act
        await controlador.PonerEnReposoAsync();
        await controlador.ActivarAsync();
        await controlador.LiberarAsync();

        // Assert
        radio.Llamadas.Should().Equal("PTTRTS 1", "PTTRTS 0", "PTTRTS 1");
    }

    [Fact]
    public void LineaSerie_PolaridadInvertidaConElMotorHamlib_NoSeAdmite()
    {
        // Act
        Action accion = () => _ = new ControladorPttLineaSerie(new ControlRigFalso(), true, lineaPorMotor: true, invertida: true);

        // Assert
        accion.Should().Throw<NotSupportedException>();
    }

    // ---------------------------------------------------------------- orden y VOX

    [Fact]
    public async Task OrdenRadio_ActivaYLiberaPorLaOrdenDePtt()
    {
        // Arrange
        ControlRigFalso radio = new() { Conectado = true };
        ControladorPttOrdenRadio controlador = new(radio);

        // Act
        await controlador.ActivarAsync();
        bool? leido = await controlador.LeerActivoAsync();
        await controlador.LiberarAsync();

        // Assert
        radio.Llamadas.Should().Contain(new[] { "PTT 1", "PTT 0" });
        leido.Should().BeTrue();
    }

    [Fact]
    public async Task Vox_NoActivaNingunaLinea_NiNingunaOrden()
    {
        // Arrange
        ControlRigFalso radio = new() { Conectado = true };
        await using ControlRigConMetodoPtt decorador = new(radio, MetodoPttPerfil.Vox, lineasPorMotor: false);

        // Act
        await decorador.CambiarPttAsync(true);
        await decorador.CambiarPttAsync(false);

        // Assert
        radio.Llamadas.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- decorador con hardware propio

    [Theory]
    [InlineData(MetodoPttPerfil.TarjetaCm108)]
    [InlineData(MetodoPttPerfil.PinGpio)]
    public void MetodoPtt_TarjetaOPinSinControladorDeHardware_NoSeSustituyeEnSilencioPorLaOrdenGenerica(MetodoPttPerfil metodo)
    {
        // Act
        Action accion = () => _ = new ControlRigConMetodoPtt(new ControlRigFalso(), metodo, lineasPorMotor: true);

        // Assert
        accion.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public async Task MetodoPtt_ConControladorDeHardware_ElPttSeActivaPorElControlador_YNuncaPorLaRadio()
    {
        // Arrange
        ControlRigFalso radio = new() { Conectado = true };
        ControladorPttFalso controlador = new();
        await using ControlRigConMetodoPtt decorador = new(radio, controlador);

        // Act
        await decorador.CambiarPttAsync(true);
        await decorador.CambiarPttAsync(false);

        // Assert
        controlador.Llamadas.Should().Equal("ACTIVAR", "LIBERAR");
        radio.Llamadas.Should().NotContain(l => l.StartsWith("PTT"));
    }

    [Fact]
    public async Task MetodoPtt_AlCerrarElDecorador_SeCierraElControlador()
    {
        // Arrange
        ControladorPttFalso controlador = new();
        ControlRigConMetodoPtt decorador = new(new ControlRigFalso(), controlador);

        // Act
        await decorador.DisposeAsync();

        // Assert
        controlador.Liberado.Should().BeTrue();
    }

    // ---------------------------------------------------------------- perfil: motor y respaldo

    private static PerfilRadio Perfil(MetodoPttPerfil metodo) => new()
    {
        Nombre = "HF",
        Fabricante = "Yaesu",
        NombreModelo = "FT-891",
        IdModeloHamlib = 1036,
        Puerto = "COM3",
        MetodoPtt = metodo
    };

    [Theory]
    [InlineData(MetodoPttPerfil.TarjetaCm108)]
    [InlineData(MetodoPttPerfil.PinGpio)]
    [InlineData(MetodoPttPerfil.Vox)]
    public void ArgumentosRigctld_ConTarjetaPinOVox_ElMotorNuncaActivaElPtt(MetodoPttPerfil metodo)
    {
        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(Perfil(metodo), 4600);

        // Assert
        int i = args.ToList().IndexOf("-P");
        i.Should().BeGreaterThanOrEqualTo(0);
        args[i + 1].Should().Be("None");
    }

    [Fact]
    public void ArgumentosRigctld_ConDtr_LanzaElMotorConPttTypeDtr_ParaQueLaOrdenTSiActiveLaLinea()
    {
        // Act
        IReadOnlyList<string> args = ConstructorArgumentosRigctld.Construir(Perfil(MetodoPttPerfil.Dtr), 4600);

        // Assert
        int i = args.ToList().IndexOf("-P");
        args[i + 1].Should().Be("DTR");
    }

    [Fact]
    public void RespaldoNativo_ConDtrInvertidoYEstadoSinCambio_LaLineaNaceEnAlto()
    {
        // Arrange
        PerfilRadio perfil = Perfil(MetodoPttPerfil.Dtr) with
        {
            TipoConexion = TipoConexionPerfil.CatNativo,
            ModeloNativo = "YaesuFt891",
            Ptt = new ConfiguracionPtt { PolaridadInvertida = true }
        };

        // Act
        ConfiguracionPuertoSerie configuracion = ConfiguracionDesdePerfil.ParaCatNativo(perfil);

        // Assert
        configuracion.DtrEnable.Should().BeTrue();
        configuracion.RtsEnable.Should().BeFalse();
    }

    [Fact]
    public void RespaldoNativo_SinPolaridadInvertida_RtsYDtrNacenEnReposo()
    {
        // Arrange
        PerfilRadio perfil = Perfil(MetodoPttPerfil.Rts) with { TipoConexion = TipoConexionPerfil.CatNativo, ModeloNativo = "YaesuFt891" };

        // Act
        ConfiguracionPuertoSerie configuracion = ConfiguracionDesdePerfil.ParaCatNativo(perfil);

        // Assert
        configuracion.RtsEnable.Should().BeFalse();
        configuracion.DtrEnable.Should().BeFalse();
    }

    [Fact]
    public void Caracterizacion_ConfiguracionPuertoSerieHeredada_ConservaRtsActivoPorDefecto()
    {
        // Assert: valor historico que NO se cambia (Art. 5): solo afecta al codigo heredado sin camino de entrada; los perfiles fijan el reposo.
        new ConfiguracionPuertoSerie().RtsEnable.Should().BeTrue();
    }
}
