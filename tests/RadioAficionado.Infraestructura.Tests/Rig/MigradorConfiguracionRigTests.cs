using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Nativo.Rig.Migracion;

namespace RadioAficionado.Infraestructura.Tests.Rig;

/// <summary>
/// Pruebas de la migracion de la configuracion de radio anterior (Escritorio y Servicio) a perfiles.
/// </summary>
public sealed class MigradorConfiguracionRigTests
{
    private const string JsonEscritorio = @"{
  ""UsarCatSerial"": true,
  ""PuertoSerie"": ""COM3"",
  ""VelocidadBaudios"": 38400,
  ""ModeloRadio"": ""YaesuFt891"",
  ""BitsDeDatos"": 8,
  ""BitsDeParada"": ""Two"",
  ""Paridad"": ""None"",
  ""RtsEnable"": false,
  ""DtrEnable"": false,
  ""MetodoPtt"": ""RTS"",
  ""IntervaloPollingMs"": 200,
  ""HostRigctld"": ""localhost"",
  ""PuertoRigctld"": 4532,
  ""DispositivoAudioEntrada"": ""in:0"",
  ""TasaDeMuestreoHz"": 48000
}";

    private const string JsonServicio = @"{
  ""UsarCatSerial"": true,
  ""Puerto"": ""COM3"",
  ""Baudios"": 38400,
  ""Modelo"": ""YaesuFt891"",
  ""BitsDeDatos"": 8,
  ""BitsDeParada"": 2,
  ""Paridad"": ""None"",
  ""RtsEnable"": false,
  ""DtrEnable"": false,
  ""MetodoPtt"": ""RTS"",
  ""IntervaloPollingMs"": 200,
  ""HostRigctld"": ""localhost"",
  ""PuertoRigctld"": 4532,
  ""DispositivoAudioEntrada"": ""in:0"",
  ""TasaDeMuestreoHz"": 48000
}";

    // ---------------------------------------------------------------- lector

    [Fact]
    public void Lector_FormatoEscritorio_LeeLosCampos()
    {
        // Act
        ConfiguracionRigHeredada? config = LectorConfiguracionRigHeredada.Interpretar(JsonEscritorio, "Escritorio");

        // Assert
        config.Should().NotBeNull();
        config!.Puerto.Should().Be("COM3");
        config.Baudios.Should().Be(38400);
        config.Modelo.Should().Be("YaesuFt891");
        config.BitsDeParada.Should().Be(2);
        config.MetodoPtt.Should().Be("RTS");
        config.RtsEnable.Should().BeFalse();
    }

    [Fact]
    public void Lector_FormatoServicio_LeeLosCampos()
    {
        // Act
        ConfiguracionRigHeredada? config = LectorConfiguracionRigHeredada.Interpretar(JsonServicio, "Servicio");

        // Assert
        config.Should().NotBeNull();
        config!.Puerto.Should().Be("COM3");
        config.Modelo.Should().Be("YaesuFt891");
        config.BitsDeParada.Should().Be(2);
    }

    [Fact]
    public void Lector_JsonCorruptoOVacio_DevuelveNull()
    {
        // Act & Assert
        LectorConfiguracionRigHeredada.Interpretar("{ no es json", "x").Should().BeNull();
        LectorConfiguracionRigHeredada.Interpretar("", "x").Should().BeNull();
        LectorConfiguracionRigHeredada.Interpretar("[1,2,3]", "x").Should().BeNull();
    }

    [Fact]
    public void Lector_ArchivoInexistente_DevuelveNull()
    {
        // Act & Assert
        LectorConfiguracionRigHeredada.Leer(Path.Combine(Path.GetTempPath(), "no-existe-" + Guid.NewGuid() + ".json"), "x").Should().BeNull();
    }

    // ---------------------------------------------------------------- migracion

    [Fact]
    public void Migrar_ConfiguracionDelServicio_CreaUnPerfilActivable()
    {
        // Arrange
        ConfiguracionRigHeredada? servicio = LectorConfiguracionRigHeredada.Interpretar(JsonServicio, "Servicio");

        // Act
        ResultadoMigracion resultado = MigradorConfiguracionRig.Migrar(new[] { servicio });

        // Assert
        resultado.Perfiles.Should().ContainSingle();
        PerfilRadio perfil = resultado.Perfiles[0];
        perfil.EsActivable.Should().BeTrue();
        perfil.Origen.Should().Be(OrigenPerfil.Migrado);
        perfil.Puerto.Should().Be("COM3");
        perfil.Baudios.Should().Be(38400);
        perfil.BitsDeParada.Should().Be(2);
        perfil.MetodoPtt.Should().Be(MetodoPttPerfil.Rts);
        perfil.EstadoRts.Should().Be(EstadoLineaSerie.Baja);
    }

    [Fact]
    public void Migrar_ModeloConocido_ConservaElControlNativoYAnotaElModeloDeHamlib()
    {
        // Arrange
        ConfiguracionRigHeredada? servicio = LectorConfiguracionRigHeredada.Interpretar(JsonServicio, "Servicio");

        // Act
        PerfilRadio perfil = MigradorConfiguracionRig.Migrar(new[] { servicio }).Perfiles.Single();

        // Assert: no se pierde el ajuste actual (control directo) y queda listo para pasar a Hamlib.
        perfil.TipoConexion.Should().Be(TipoConexionPerfil.CatNativo);
        perfil.ModeloNativo.Should().Be("YaesuFt891");
        perfil.IdModeloHamlib.Should().Be(1036);
        perfil.Fabricante.Should().Be("Yaesu");
        perfil.NombreModelo.Should().Be("FT-891");
    }

    [Fact]
    public void Migrar_ModeloAutomatico_QuedaComoCatNativoAutomatico()
    {
        // Arrange
        ConfiguracionRigHeredada config = LectorConfiguracionRigHeredada.Interpretar(JsonServicio.Replace("YaesuFt891", "Automatico"), "Servicio")!;

        // Act
        PerfilRadio perfil = MigradorConfiguracionRig.Migrar(new[] { config }).Perfiles.Single();

        // Assert
        perfil.ModeloNativo.Should().Be("Automatico");
        perfil.IdModeloHamlib.Should().Be(0);
        perfil.TipoConexion.Should().Be(TipoConexionPerfil.CatNativo);
    }

    [Fact]
    public void Migrar_RigctldExterno_ConservaHostYPuerto()
    {
        // Arrange
        string json = JsonServicio.Replace("\"UsarCatSerial\": true", "\"UsarCatSerial\": false").Replace("\"PuertoRigctld\": 4532", "\"PuertoRigctld\": 4533");
        ConfiguracionRigHeredada config = LectorConfiguracionRigHeredada.Interpretar(json, "Servicio")!;

        // Act
        PerfilRadio perfil = MigradorConfiguracionRig.Migrar(new[] { config }).Perfiles.Single();

        // Assert
        perfil.TipoConexion.Should().Be(TipoConexionPerfil.RigctldExterno);
        perfil.HostRigctld.Should().Be("localhost");
        perfil.PuertoRigctld.Should().Be(4533);
    }

    [Fact]
    public void Migrar_DosFuentesIguales_CreaUnSoloPerfil()
    {
        // Arrange
        ConfiguracionRigHeredada servicio = LectorConfiguracionRigHeredada.Interpretar(JsonServicio, "Servicio")!;
        ConfiguracionRigHeredada escritorio = LectorConfiguracionRigHeredada.Interpretar(JsonEscritorio, "Escritorio")!;

        // Act
        ResultadoMigracion resultado = MigradorConfiguracionRig.Migrar(new[] { servicio, escritorio });

        // Assert
        resultado.Perfiles.Should().ContainSingle();
        resultado.Avisos.Should().Contain(a => a.Contains("igual", StringComparison.Ordinal));
    }

    [Fact]
    public void Migrar_DosFuentesDistintas_CreaDosPerfilesConNombresDistintosYNingunoActivo()
    {
        // Arrange
        ConfiguracionRigHeredada servicio = LectorConfiguracionRigHeredada.Interpretar(JsonServicio, "Servicio")!;
        ConfiguracionRigHeredada escritorio = LectorConfiguracionRigHeredada.Interpretar(
            JsonEscritorio.Replace("COM3", "COM7").Replace("YaesuFt891", "IcomIc7300"), "Escritorio")!;

        // Act
        ResultadoMigracion resultado = MigradorConfiguracionRig.Migrar(new[] { servicio, escritorio });

        // Assert
        resultado.Perfiles.Should().HaveCount(2);
        resultado.Perfiles.Select(p => p.Nombre).Should().OnlyHaveUniqueItems();
        resultado.Perfiles.Select(p => p.Nombre).Should().Contain(n => n.Contains("Servicio", StringComparison.Ordinal));
        resultado.Perfiles.Select(p => p.Nombre).Should().Contain(n => n.Contains("Escritorio", StringComparison.Ordinal));
        resultado.Perfiles.Should().OnlyContain(p => p.Id != Guid.Empty);
        resultado.Avisos.Should().Contain(a => a.Contains("ninguno se activa solo", StringComparison.Ordinal));
    }

    [Fact]
    public void Migrar_DosFuentesDistintasConElMismoModelo_AunAsiLosNombresSonDistintos()
    {
        // Arrange: solo cambia el puerto.
        ConfiguracionRigHeredada servicio = LectorConfiguracionRigHeredada.Interpretar(JsonServicio, "Servicio")!;
        ConfiguracionRigHeredada escritorio = LectorConfiguracionRigHeredada.Interpretar(JsonEscritorio.Replace("COM3", "COM9"), "Escritorio")!;

        // Act
        ResultadoMigracion resultado = MigradorConfiguracionRig.Migrar(new[] { servicio, escritorio });

        // Assert
        resultado.Perfiles.Should().HaveCount(2);
        resultado.Perfiles.Select(p => p.Nombre).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Migrar_FuenteSinPuerto_SeIgnoraConAviso()
    {
        // Arrange
        ConfiguracionRigHeredada vacia = LectorConfiguracionRigHeredada.Interpretar("{}", "Escritorio")!;

        // Act
        ResultadoMigracion resultado = MigradorConfiguracionRig.Migrar(new[] { vacia });

        // Assert
        resultado.Perfiles.Should().BeEmpty();
        resultado.Avisos.Should().ContainSingle();
    }

    [Fact]
    public void Migrar_SinFuentes_NoCreaNada()
    {
        // Act
        ResultadoMigracion resultado = MigradorConfiguracionRig.Migrar(new ConfiguracionRigHeredada?[] { null, null });

        // Assert
        resultado.Perfiles.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Odd", ParidadSerie.Impar)]
    [InlineData("Even", ParidadSerie.Par)]
    [InlineData("Mark", ParidadSerie.Marca)]
    [InlineData("Space", ParidadSerie.Espacio)]
    [InlineData("None", ParidadSerie.Ninguna)]
    public void Migrar_Paridad_SeConvierte(string paridad, ParidadSerie esperada)
    {
        // Arrange
        ConfiguracionRigHeredada config = LectorConfiguracionRigHeredada.Interpretar(JsonServicio.Replace("\"Paridad\": \"None\"", $"\"Paridad\": \"{paridad}\""), "Servicio")!;

        // Act
        PerfilRadio perfil = MigradorConfiguracionRig.Migrar(new[] { config }).Perfiles.Single();

        // Assert
        perfil.Paridad.Should().Be(esperada);
    }

    [Fact]
    public void Migrar_ValoresFueraDeRango_SeNormalizan()
    {
        // Arrange
        ConfiguracionRigHeredada config = LectorConfiguracionRigHeredada.Interpretar(
            JsonServicio.Replace("\"Baudios\": 38400", "\"Baudios\": 0").Replace("\"BitsDeDatos\": 8", "\"BitsDeDatos\": 3")
                .Replace("\"IntervaloPollingMs\": 200", "\"IntervaloPollingMs\": 5"), "Servicio")!;

        // Act
        PerfilRadio perfil = MigradorConfiguracionRig.Migrar(new[] { config }).Perfiles.Single();

        // Assert
        perfil.Baudios.Should().Be(38400);
        perfil.BitsDeDatos.Should().Be(8);
        perfil.IntervaloPollingMs.Should().Be(100);
    }

    [Fact]
    public void Migrar_RtsYDtrActivados_QuedanEnAlta()
    {
        // Arrange
        ConfiguracionRigHeredada config = LectorConfiguracionRigHeredada.Interpretar(
            JsonServicio.Replace("\"RtsEnable\": false", "\"RtsEnable\": true").Replace("\"DtrEnable\": false", "\"DtrEnable\": true"), "Servicio")!;

        // Act
        PerfilRadio perfil = MigradorConfiguracionRig.Migrar(new[] { config }).Perfiles.Single();

        // Assert
        perfil.EstadoRts.Should().Be(EstadoLineaSerie.Alta);
        perfil.EstadoDtr.Should().Be(EstadoLineaSerie.Alta);
    }
}
