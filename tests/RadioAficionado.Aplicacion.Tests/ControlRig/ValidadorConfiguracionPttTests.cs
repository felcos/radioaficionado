using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.Tests.ControlRig;

/// <summary>
/// Pruebas de los ajustes de PTT del perfil: rangos, plataforma, formatos, compatibilidad hacia atras y exportacion e importacion.
/// </summary>
public sealed class ValidadorConfiguracionPttTests
{
    private static readonly CatalogoRadios _catalogo = new(
        new List<ModeloCatalogo> { new(1036, "Yaesu", "FT-891", EstabilidadModelo.Estable) },
        OrigenCatalogo.Motor, "Hamlib 4.6.1", null);

    private static ContextoValidacionPerfil Contexto(bool esLocal = true, bool esLinux = true) =>
        new(_catalogo, new[] { "COM3" }, new[] { "Automatico", "YaesuFt891" }, esLocal, EsLinux: esLinux);

    private static PerfilRadio Valido(MetodoPttPerfil metodo = MetodoPttPerfil.Cat, ConfiguracionPtt? ptt = null) => new()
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

    private static IReadOnlyList<ErrorPerfil> Validar(PerfilRadio perfil, bool esLocal = true, bool esLinux = true) =>
        new ValidadorPerfilRadio().Validar(perfil, Contexto(esLocal, esLinux));

    [Fact]
    public void Validar_ValoresPorDefecto_NoDaErrores()
    {
        // Act / Assert
        Validar(Valido()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(181)]
    [InlineData(1000)]
    public void Validar_LimiteSuperiorA180s_SeRechazaIndicandoElMaximo(int limite)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(ptt: new ConfiguracionPtt { LimiteSegundos = limite }));

        // Assert
        errores.Should().ContainSingle(e => e.Campo == "Ptt.LimiteSegundos").Which.Motivo.Should().Contain("180");
    }

    [Theory]
    [InlineData(9)]
    [InlineData(0)]
    [InlineData(-5)]
    public void Validar_LimiteInferiorA10s_SeRechazaIndicandoElMinimo(int limite)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(ptt: new ConfiguracionPtt { LimiteSegundos = limite }));

        // Assert
        errores.Should().ContainSingle(e => e.Campo == "Ptt.LimiteSegundos").Which.Motivo.Should().Contain("10");
    }

    [Theory]
    [InlineData(10)]
    [InlineData(60)]
    [InlineData(180)]
    public void Validar_LimiteDentroDelRango_Pasa(int limite)
    {
        // Act / Assert
        Validar(Valido(ptt: new ConfiguracionPtt { LimiteSegundos = limite })).Should().BeEmpty();
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(2001, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 2001)]
    public void Validar_RetardoOColaFueraDeRango_Rechaza(int retardo, int cola)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(ptt: new ConfiguracionPtt { RetardoPrevioMs = retardo, ColaMs = cola }));

        // Assert
        errores.Should().NotBeEmpty();
    }

    [Fact]
    public void Validar_VersionDeEsquemaDesconocida_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(ptt: new ConfiguracionPtt { VersionEsquema = 7 }));

        // Assert
        errores.Should().Contain(e => e.Campo == "Ptt.VersionEsquema");
    }

    [Fact]
    public void Validar_BloquePttNulo_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido() with { Ptt = null! });

        // Assert
        errores.Should().Contain(e => e.Campo == "Ptt");
    }

    // ---------------------------------------------------------------- polaridad

    [Theory]
    [InlineData(MetodoPttPerfil.Cat)]
    [InlineData(MetodoPttPerfil.Vox)]
    public void Validar_PolaridadInvertidaConOrdenOVox_Rechaza(MetodoPttPerfil metodo)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(metodo, new ConfiguracionPtt { PolaridadInvertida = true }));

        // Assert
        errores.Should().Contain(e => e.Campo == "Ptt.PolaridadInvertida");
    }

    [Theory]
    [InlineData(MetodoPttPerfil.Dtr)]
    [InlineData(MetodoPttPerfil.Rts)]
    public void Validar_PolaridadInvertidaEnLineasConElMotorHamlib_Rechaza_PeroConElRespaldoNativoPasa(MetodoPttPerfil metodo)
    {
        // Arrange
        ConfiguracionPtt ptt = new() { PolaridadInvertida = true };
        PerfilRadio hamlib = Valido(metodo, ptt);
        PerfilRadio nativo = Valido(metodo, ptt) with { TipoConexion = TipoConexionPerfil.CatNativo, ModeloNativo = "YaesuFt891", IdModeloHamlib = 0 };

        // Act / Assert
        Validar(hamlib).Should().Contain(e => e.Campo == "Ptt.PolaridadInvertida");
        Validar(nativo).Should().NotContain(e => e.Campo == "Ptt.PolaridadInvertida");
    }

    [Theory]
    [InlineData(MetodoPttPerfil.TarjetaCm108)]
    [InlineData(MetodoPttPerfil.PinGpio)]
    public void Validar_PolaridadInvertidaEnTarjetaOPin_Pasa(MetodoPttPerfil metodo)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(metodo, new ConfiguracionPtt { PolaridadInvertida = true, ChipGpio = "gpiochip0" }));

        // Assert
        errores.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- tarjeta

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void Validar_TarjetaConSalidaFueraDeRango_Rechaza(int pin)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { PinTarjeta = pin }));

        // Assert
        errores.Should().Contain(e => e.Campo == "Ptt.PinTarjeta");
    }

    [Fact]
    public void Validar_TarjetaConRutaConCaracteresDeControl_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { Dispositivo = "hid\u0000\n" }));

        // Assert
        errores.Should().Contain(e => e.Campo == "Ptt.Dispositivo");
    }

    [Fact]
    public void Validar_TarjetaSinDispositivoElegido_SePuedeGuardar_ElDispositivoPuedeNoEstarEnchufado()
    {
        // Act / Assert
        Validar(Valido(MetodoPttPerfil.TarjetaCm108, new ConfiguracionPtt { Dispositivo = null })).Should().BeEmpty();
    }

    [Fact]
    public void Validar_TarjetaConPuertoDePttPropio_Rechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(MetodoPttPerfil.TarjetaCm108) with { PuertoPtt = "COM3" });

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.PuertoPtt));
    }

    // ---------------------------------------------------------------- pin de la placa

    [Fact]
    public void Validar_PinGpioFueraDeLinuxEnUnPerfilLocal_NoSePuedeGuardarComoActivo_ConElMotivo()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(MetodoPttPerfil.PinGpio), esLocal: true, esLinux: false);

        // Assert
        errores.Should().ContainSingle(e => e.Campo == "Ptt.ChipGpio").Which.Motivo.Should().Contain("Linux");
    }

    [Fact]
    public void Validar_PinGpioEnLinux_Pasa()
    {
        // Act / Assert
        Validar(Valido(MetodoPttPerfil.PinGpio, new ConfiguracionPtt { ChipGpio = "gpiochip0", LineaGpio = 17 }), esLinux: true).Should().BeEmpty();
    }

    [Fact]
    public void Validar_PinGpioDeUnPerfilRemotoEnWindows_NoSeRechazaAqui_QuedaPendienteYSeRechazaAlAprobarEnCasa()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(MetodoPttPerfil.PinGpio), esLocal: false, esLinux: false);

        // Assert
        errores.Should().NotContain(e => e.Campo == "Ptt.ChipGpio");
    }

    [Theory]
    [InlineData("gpiochip")]
    [InlineData("../dev/mem")]
    [InlineData("gpiochip0; rm -rf /")]
    [InlineData("chip0")]
    public void Validar_ChipConFormaInvalida_Rechaza(string chip)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(MetodoPttPerfil.PinGpio, new ConfiguracionPtt { ChipGpio = chip }));

        // Assert
        errores.Should().Contain(e => e.Campo == "Ptt.ChipGpio");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(512)]
    public void Validar_LineaGpioFueraDeRango_Rechaza(int linea)
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido(MetodoPttPerfil.PinGpio, new ConfiguracionPtt { LineaGpio = linea }));

        // Assert
        errores.Should().Contain(e => e.Campo == "Ptt.LineaGpio");
    }

    [Fact]
    public void Validar_MetodoDeEnumeracionNoDefinido_SeRechaza()
    {
        // Act
        IReadOnlyList<ErrorPerfil> errores = Validar(Valido((MetodoPttPerfil)42));

        // Assert
        errores.Should().Contain(e => e.Campo == nameof(PerfilRadio.MetodoPtt));
    }

    // ---------------------------------------------------------------- valores del bloque

    [Fact]
    public void ConfiguracionPtt_LosIntervalosSeAcotanAlRangoPermitido()
    {
        // Act
        ConfiguracionPtt exagerada = new() { LimiteSegundos = 9999, RetardoPrevioMs = 99999, ColaMs = -3 };
        ConfiguracionPtt corta = new() { LimiteSegundos = 1 };

        // Assert
        exagerada.Limite.Should().Be(TimeSpan.FromSeconds(180));
        exagerada.RetardoPrevio.Should().Be(TimeSpan.FromSeconds(2));
        exagerada.Cola.Should().Be(TimeSpan.Zero);
        corta.Limite.Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void ConfiguracionPtt_PorDefecto_180sSinRetardoNiColaYDeteccionDePegadoApagada()
    {
        // Act
        ConfiguracionPtt valores = ConfiguracionPtt.PorDefecto;

        // Assert
        valores.LimiteSegundos.Should().Be(180);
        valores.RetardoPrevioMs.Should().Be(0);
        valores.ColaMs.Should().Be(0);
        valores.PolaridadInvertida.Should().BeFalse();
        valores.DeteccionPttPegado.Should().BeFalse();
        valores.PinTarjeta.Should().Be(3);
    }

    // ---------------------------------------------------------------- compatibilidad del JSON

    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public void Json_UnPerfilGuardadoAntesDeExistirElBloque_SeLeeConLosValoresPorDefecto()
    {
        // Arrange: formato anterior, sin "ptt".
        string json = "{\"nombre\":\"HF\",\"metodoPtt\":\"Rts\",\"puertoPtt\":\"COM4\"}";

        // Act
        PerfilRadio? perfil = JsonSerializer.Deserialize<PerfilRadio>(json, _json);

        // Assert
        perfil.Should().NotBeNull();
        perfil!.MetodoPtt.Should().Be(MetodoPttPerfil.Rts);
        perfil.PuertoPtt.Should().Be("COM4");
        perfil.Ptt.Should().Be(ConfiguracionPtt.PorDefecto);
    }

    [Fact]
    public void Json_ElBloquePttSeGuardaYSeLeeSinPerdidas_YSinLosIntervalosCalculados()
    {
        // Arrange
        ConfiguracionPtt ptt = new()
        {
            Dispositivo = "hid-1", PinTarjeta = 4, ChipGpio = "gpiochip1", LineaGpio = 22, PolaridadInvertida = true,
            RetardoPrevioMs = 150, ColaMs = 80, LimiteSegundos = 90, DeteccionPttPegado = true
        };

        // Act
        string json = JsonSerializer.Serialize(Valido(MetodoPttPerfil.TarjetaCm108, ptt), _json);
        PerfilRadio? leido = JsonSerializer.Deserialize<PerfilRadio>(json, _json);

        // Assert
        leido!.Ptt.Should().Be(ptt);
        json.Should().NotContain("\"limite\"").And.NotContain("\"cola\":");
    }

    [Fact]
    public void Json_UnValorDeMetodoAntiguoSigueSiendoValido()
    {
        // Arrange
        string json = "{\"metodoPtt\":\"Vox\"}";

        // Act
        PerfilRadio? perfil = JsonSerializer.Deserialize<PerfilRadio>(json, _json);

        // Assert
        perfil!.MetodoPtt.Should().Be(MetodoPttPerfil.Vox);
    }

    // ---------------------------------------------------------------- exportar e importar

    [Fact]
    public void Exportar_QuitaLaRutaDelDispositivo_PeroConservaMetodoPinPolaridadRetardoColaYLimite()
    {
        // Arrange
        ConfiguracionPtt ptt = new()
        {
            Dispositivo = "\\\\?\\hid#vid_0d8c&pid_0012#7&1234", PinTarjeta = 4, PolaridadInvertida = true,
            RetardoPrevioMs = 120, ColaMs = 60, LimiteSegundos = 45, ChipGpio = "gpiochip0", LineaGpio = 18
        };
        PerfilRadio perfil = Valido(MetodoPttPerfil.TarjetaCm108, ptt);

        // Act
        string json = ExportadorPerfilesRadio.Exportar(new[] { perfil });
        ResultadoImportacionPerfiles importado = ExportadorPerfilesRadio.Importar(json);

        // Assert
        json.Should().NotContain("vid_0d8c");
        PerfilRadio leido = importado.Perfiles.Single();
        leido.MetodoPtt.Should().Be(MetodoPttPerfil.TarjetaCm108);
        leido.Ptt.Dispositivo.Should().BeNull();
        leido.Ptt.PinTarjeta.Should().Be(4);
        leido.Ptt.PolaridadInvertida.Should().BeTrue();
        leido.Ptt.RetardoPrevioMs.Should().Be(120);
        leido.Ptt.ColaMs.Should().Be(60);
        leido.Ptt.LimiteSegundos.Should().Be(45);
        leido.Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
    }

    [Fact]
    public void Importar_ConUnMetodoNoDisponibleEnEsteSistema_SeImportaInactivoYSeAvisa()
    {
        // Arrange
        if (OperatingSystem.IsLinux())
        {
            return; // En Linux el pin si esta disponible.
        }

        string json = ExportadorPerfilesRadio.Exportar(new[] { Valido(MetodoPttPerfil.PinGpio, new ConfiguracionPtt { ChipGpio = "gpiochip0" }) });

        // Act
        ResultadoImportacionPerfiles importado = ExportadorPerfilesRadio.Importar(json);

        // Assert
        importado.Perfiles.Single().Estado.Should().Be(EstadoAprobacionPerfil.Pendiente);
        importado.Avisos.Should().Contain(a => a.Contains("pin de la placa", StringComparison.Ordinal));
    }

    [Fact]
    public void Importar_UnPerfilSinBloquePtt_ConservaLosValoresPorDefecto()
    {
        // Arrange
        string json = "{\"formato\":\"" + ExportadorPerfilesRadio.Formato + "\",\"version\":" + ExportadorPerfilesRadio.Version + ",\"exportado\":\"2026-11-25T00:00:00+00:00\",\"perfiles\":[{\"nombre\":\"Viejo\",\"metodoPtt\":\"Dtr\"}]}";

        // Act
        ResultadoImportacionPerfiles importado = ExportadorPerfilesRadio.Importar(json);

        // Assert
        importado.Perfiles.Single().Ptt.Should().Be(ConfiguracionPtt.PorDefecto);
    }
}
