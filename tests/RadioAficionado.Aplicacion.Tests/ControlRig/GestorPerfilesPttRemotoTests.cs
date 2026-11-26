using FluentAssertions;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.Tests.ControlRig;

/// <summary>
/// El PTT por tarjeta o por pin solo se configura en el PC de casa: un perfil que llega de la web o el movil no puede cambiar a ese
/// metodo ni tocar su dispositivo, chip, linea o salida (solo conserva lo que ya tenia).
/// </summary>
public sealed class GestorPerfilesPttRemotoTests
{
    private static readonly CatalogoRadios _catalogo = new(
        new List<ModeloCatalogo> { new(1036, "Yaesu", "FT-891", EstabilidadModelo.Estable) },
        OrigenCatalogo.Motor, null, null);

    private static ContextoValidacionPerfil Local() => new(_catalogo, new[] { "COM3" }, new[] { "Automatico" }, true, EsLinux: true);

    private static ContextoValidacionPerfil Remoto() => new(_catalogo, new[] { "COM3" }, new[] { "Automatico" }, false, EsLinux: true);

    private static PerfilRadio Perfil(MetodoPttPerfil metodo = MetodoPttPerfil.Cat, ConfiguracionPtt? ptt = null) => new()
    {
        Nombre = "HF",
        Fabricante = "Yaesu",
        NombreModelo = "FT-891",
        IdModeloHamlib = 1036,
        Puerto = "COM3",
        BitsDeParada = 2,
        MetodoPtt = metodo,
        Ptt = ptt ?? new ConfiguracionPtt()
    };

    [Theory]
    [InlineData(MetodoPttPerfil.TarjetaCm108)]
    [InlineData(MetodoPttPerfil.PinGpio)]
    public async Task Remoto_CambiarATarjetaOPin_SeRechazaConElMotivo(MetodoPttPerfil metodo)
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(Perfil(metodo), Remoto());

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Errores.Should().ContainSingle(e => e.Campo == nameof(PerfilRadio.MetodoPtt)).Which.Motivo.Should().Contain("PC de casa");
        (await gestor.ListarAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Remoto_EditarUnPerfilQueYaUsabaTarjeta_ConservaSuDispositivoYSalida_AunqueLaWebIntenteCambiarlos()
    {
        // Arrange
        RepositorioPerfilesEnMemoria repositorio = new();
        GestorPerfilesRadio gestor = new(repositorio);
        PerfilRadio original = Perfil(MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { Dispositivo = "hid-casa", PinTarjeta = 3 });
        ResultadoGuardadoPerfil creado = await gestor.GuardarAsync(original, Local());
        PerfilRadio editado = creado.Perfil! with
        {
            Ptt = creado.Perfil.Ptt with { Dispositivo = "hid-ajeno", PinTarjeta = 1, ChipGpio = "gpiochip9", LineaGpio = 99, RetardoPrevioMs = 200, LimiteSegundos = 60 }
        };

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(editado, Remoto());

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.Perfil!.Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
        resultado.Perfil.Ptt.Dispositivo.Should().Be("hid-casa");
        resultado.Perfil.Ptt.PinTarjeta.Should().Be(3);
        resultado.Perfil.Ptt.ChipGpio.Should().BeNull();
        resultado.Perfil.Ptt.LineaGpio.Should().Be(0);
        resultado.Perfil.Ptt.RetardoPrevioMs.Should().Be(200, "los tiempos y el limite si se pueden editar desde fuera");
        resultado.Perfil.Ptt.LimiteSegundos.Should().Be(60);
    }

    [Fact]
    public async Task Remoto_UnPerfilNuevoConMetodoDeSiempre_PuedeLlevarRetardoYLimitePeroNingunDispositivo()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());
        PerfilRadio perfil = Perfil(MetodoPttPerfil.Cat, new ConfiguracionPtt { Dispositivo = "hid-ajeno", RetardoPrevioMs = 100, LimiteSegundos = 90 });

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(perfil, Remoto());

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.Perfil!.Ptt.Dispositivo.Should().BeNull();
        resultado.Perfil.Ptt.RetardoPrevioMs.Should().Be(100);
        resultado.Perfil.Ptt.LimiteSegundos.Should().Be(90);
    }

    [Fact]
    public async Task Local_SiPuedeConfigurarTarjetaYDispositivo()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(Perfil(MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { Dispositivo = "hid-1", PinTarjeta = 4 }), Local());

        // Assert
        resultado.Exito.Should().BeTrue();
        resultado.Perfil!.Ptt.Dispositivo.Should().Be("hid-1");
        resultado.Perfil.Ptt.PinTarjeta.Should().Be(4);
        resultado.Perfil.Estado.Should().Be(EstadoAprobacionPerfil.Aprobado);
    }

    [Fact]
    public async Task Remoto_UnLimiteMayorDe180s_SeRechazaTambienDesdeFuera()
    {
        // Arrange
        GestorPerfilesRadio gestor = new(new RepositorioPerfilesEnMemoria());

        // Act
        ResultadoGuardadoPerfil resultado = await gestor.GuardarAsync(Perfil(ptt: new ConfiguracionPtt { LimiteSegundos = 600 }), Remoto());

        // Assert
        resultado.Exito.Should().BeFalse();
        resultado.Errores.Should().Contain(e => e.Campo == "Ptt.LimiteSegundos");
    }
}
