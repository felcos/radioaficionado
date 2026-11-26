using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Tests de la detección de TQSL y de la firma con un ejecutable falso (TQSL real no está instalado en el equipo de desarrollo).
/// </summary>
public sealed class FirmadorTqslTests : IDisposable
{
    private const string RutaTqslFalsa = @"C:\herramientas\tqsl.exe";

    private readonly string _carpetaBase = Path.Combine(Path.GetTempPath(), "ra-tests-tqsl-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_carpetaBase))
        {
            Directory.Delete(_carpetaBase, recursive: true);
        }
    }

    [Fact]
    public async Task FirmarAsync_ConTqslCorrecto_DevuelveElContenidoFirmado()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("FIRMADO"));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Contenido.Should().Equal(System.Text.Encoding.UTF8.GetBytes("FIRMADO"));
    }

    [Fact]
    public async Task FirmarAsync_ConTqslCorrecto_MarcaElResultadoComoExitoso()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("FIRMADO"));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task FirmarAsync_ConCodigoDeSalidaConOmitidos_LoTrataComoCorrecto()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("FIRMADO", codigoSalida: 8));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Exitoso.Should().BeTrue();
    }

    [Fact]
    public async Task FirmarAsync_UsaLaPlantillaConLaUbicacionDelIndicativo()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        ConfiguracionLoTW configuracion = CrearConfiguracion();
        configuracion.Ubicaciones.Add(new UbicacionLoTW { Indicativo = "EA4ABC/P", NombreUbicacion = "Portatil" });
        FirmadorTqsl firmador = CrearFirmador(ejecutor, configuracion);

        // Act
        await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC/P");

        // Assert
        ejecutor.Llamadas.Single().Argumentos.Should().Contain("Portatil");
    }

    [Fact]
    public async Task FirmarAsync_ConDosIndicativos_CadaUnoUsaSuUbicacion()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        ConfiguracionLoTW configuracion = CrearConfiguracion();
        configuracion.Ubicaciones.Add(new UbicacionLoTW { Indicativo = "EA4ABC", NombreUbicacion = "Casa" });
        configuracion.Ubicaciones.Add(new UbicacionLoTW { Indicativo = "EC4CLUB", NombreUbicacion = "Club" });
        FirmadorTqsl firmador = CrearFirmador(ejecutor, configuracion);

        // Act
        await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");
        await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EC4CLUB");

        // Assert
        ejecutor.Llamadas.Select(l => l.Argumentos[l.Argumentos.ToList().IndexOf("-l") + 1])
            .Should().Equal("Casa", "Club");
    }

    [Fact]
    public async Task FirmarAsync_PasaCadaArgumentoPorSeparadoYSinInyeccion()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        ConfiguracionLoTW configuracion = CrearConfiguracion();
        configuracion.Ubicaciones.Add(new UbicacionLoTW { Indicativo = "EA4ABC", NombreUbicacion = "Casa -x \"&& calc\"" });
        FirmadorTqsl firmador = CrearFirmador(ejecutor, configuracion);

        // Act
        await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        ejecutor.Llamadas.Single().Argumentos.Should().Contain("Casa -x \"&& calc\"");
    }

    [Fact]
    public async Task FirmarAsync_ConTiempoConfigurado_LoPasaAlEjecutor()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        ConfiguracionLoTW configuracion = CrearConfiguracion();
        configuracion.TiempoEsperaTqslSegundos = 45;
        FirmadorTqsl firmador = CrearFirmador(ejecutor, configuracion);

        // Act
        await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        ejecutor.Llamadas.Single().Tiempo.Should().Be(TimeSpan.FromSeconds(45));
    }

    [Fact]
    public async Task FirmarAsync_ConTqslAusente_DevuelveHerramientaAusenteSinEjecutarNada()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        ConfiguracionLoTW configuracion = CrearConfiguracion();
        configuracion.RutaTqsl = null;
        FirmadorTqsl firmador = CrearFirmador(ejecutor, configuracion, existe: _ => false);

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        (resultado.Error, ejecutor.Llamadas.Count).Should().Be((ErrorFirma.HerramientaAusente, 0));
    }

    [Fact]
    public async Task FirmarAsync_ConTqslAusente_ElMensajeExplicaComoInstalarla()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion(), existe: _ => false);

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Mensaje.Should().Contain("Instálala");
    }

    [Fact]
    public async Task FirmarAsync_ConProcesoQueNoSePuedeIniciar_DevuelveHerramientaAusente()
    {
        // Arrange
        EjecutorFalso ejecutor = new((_, _) => new ResultadoProceso(-1, string.Empty, "no se puede", false, true));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Error.Should().Be(ErrorFirma.HerramientaAusente);
    }

    [Fact]
    public async Task FirmarAsync_ConTiempoAgotado_DevuelveTiempoAgotado()
    {
        // Arrange
        EjecutorFalso ejecutor = new((_, _) => new ResultadoProceso(-1, string.Empty, string.Empty, true, false));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Error.Should().Be(ErrorFirma.TiempoAgotado);
    }

    [Theory]
    [InlineData("Error: certificate expired")]
    [InlineData("No certificate found for the station location")]
    [InlineData("Passphrase required")]
    public async Task FirmarAsync_ConErrorDeCertificado_DevuelveCertificadoNoValido(string salidaDeError)
    {
        // Arrange
        EjecutorFalso ejecutor = new((_, _) => new ResultadoProceso(4, string.Empty, salidaDeError, false, false));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Error.Should().Be(ErrorFirma.CertificadoNoValido);
    }

    [Fact]
    public async Task FirmarAsync_ConSalidaDeErrorGenerica_DevuelveSalidaConError()
    {
        // Arrange
        EjecutorFalso ejecutor = new((_, _) => new ResultadoProceso(4, string.Empty, "algo fallo", false, false));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Error.Should().Be(ErrorFirma.SalidaConError);
    }

    [Fact]
    public async Task FirmarAsync_ConCodigoCorrectoPeroSinFichero_DevuelveSalidaConError()
    {
        // Arrange
        EjecutorFalso ejecutor = new((_, _) => new ResultadoProceso(0, string.Empty, string.Empty, false, false));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Error.Should().Be(ErrorFirma.SalidaConError);
    }

    [Fact]
    public async Task FirmarAsync_SinUbicacionParaElIndicativo_DevuelveUbicacionNoConfigurada()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        ConfiguracionLoTW configuracion = CrearConfiguracion();
        configuracion.NombreUbicacionTqsl = null;
        FirmadorTqsl firmador = CrearFirmador(ejecutor, configuracion);

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Error.Should().Be(ErrorFirma.UbicacionNoConfigurada);
    }

    [Fact]
    public async Task FirmarAsync_ConAdifVacio_DevuelveEntradaInvalida()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("  ", "EA4ABC");

        // Assert
        resultado.Error.Should().Be(ErrorFirma.EntradaInvalida);
    }

    [Fact]
    public async Task FirmarAsync_ConPlantillaSinMarcadores_DevuelveEntradaInvalida()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        ConfiguracionLoTW configuracion = CrearConfiguracion();
        configuracion.PlantillaArgumentosTqsl = "-d -x";
        FirmadorTqsl firmador = CrearFirmador(ejecutor, configuracion);

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        resultado.Error.Should().Be(ErrorFirma.EntradaInvalida);
    }

    [Fact]
    public async Task FirmarAsync_TrasUnaFirmaCorrecta_NoQuedanTemporales()
    {
        // Arrange
        EjecutorFalso ejecutor = new(EscribirSalida("X"));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        Directory.EnumerateFileSystemEntries(_carpetaBase).Should().BeEmpty();
    }

    [Fact]
    public async Task FirmarAsync_TrasUnFallo_NoQuedanTemporales()
    {
        // Arrange
        EjecutorFalso ejecutor = new((_, _) => new ResultadoProceso(4, string.Empty, "fallo", false, false));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        Directory.EnumerateFileSystemEntries(_carpetaBase).Should().BeEmpty();
    }

    [Fact]
    public async Task FirmarAsync_ConProcesoQueLanzaExcepcionDeEntradaSalida_NoQuedanTemporalesNiSePropaga()
    {
        // Arrange
        EjecutorFalso ejecutor = new((_, _) => throw new IOException("disco lleno"));
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        ResultadoFirma resultado = await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        (resultado.Error, Directory.EnumerateFileSystemEntries(_carpetaBase).Any()).Should().Be((ErrorFirma.SalidaConError, false));
    }

    [Fact]
    public async Task FirmarAsync_EscribeElAdifEnLaCarpetaPrivadaDeTrabajo()
    {
        // Arrange
        string? contenidoEntrada = null;
        EjecutorFalso ejecutor = new((_, argumentos) =>
        {
            string entrada = argumentos[^1];
            contenidoEntrada = File.ReadAllText(entrada);
            File.WriteAllText(argumentos[argumentos.ToList().IndexOf("-o") + 1], "X");
            return new ResultadoProceso(0, string.Empty, string.Empty, false, false);
        });
        FirmadorTqsl firmador = CrearFirmador(ejecutor, CrearConfiguracion());

        // Act
        await firmador.FirmarAsync("<CALL:4>W1AW<EOR>", "EA4ABC");

        // Assert
        contenidoEntrada.Should().Be("<CALL:4>W1AW<EOR>");
    }

    [Fact]
    public void ConstruirArgumentos_ConPlantillaPorDefecto_GeneraUnArgumentoPorElemento()
    {
        // Act
        IReadOnlyList<string>? argumentos = FirmadorTqsl.ConstruirArgumentos(
            ConfiguracionLoTW.PlantillaArgumentosTqslPorDefecto, "Mi casa", "salida.tq8", "entrada.adi");

        // Assert
        argumentos.Should().Equal("-d", "-a", "all", "-x", "-q", "-l", "Mi casa", "-o", "salida.tq8", "entrada.adi");
    }

    [Fact]
    public void ConstruirArgumentos_SinMarcadorDeEntrada_DevuelveNulo()
    {
        // Act
        IReadOnlyList<string>? argumentos = FirmadorTqsl.ConstruirArgumentos("-o {salida}", "x", "s", "e");

        // Assert
        argumentos.Should().BeNull();
    }

    [Fact]
    public void Detectar_ConRutaConfiguradaExistente_LaDevuelve()
    {
        // Arrange
        EntornoDeteccionTqsl entorno = CrearEntorno(existe: ruta => ruta == @"D:\mi\tqsl.exe");

        // Act
        string? ruta = DetectorTqsl.Detectar(@"D:\mi\tqsl.exe", entorno);

        // Assert
        ruta.Should().Be(@"D:\mi\tqsl.exe");
    }

    [Fact]
    public void Detectar_ConRutaConfiguradaInexistente_UsaLaRutaHabitualDeWindows()
    {
        // Arrange
        string habitual = Path.Combine(@"C:\Program Files (x86)", "TrustedQSL", "tqsl.exe");
        EntornoDeteccionTqsl entorno = CrearEntorno(existe: ruta => ruta == habitual);

        // Act
        string? ruta = DetectorTqsl.Detectar(@"D:\no\existe.exe", entorno);

        // Assert
        ruta.Should().Be(habitual);
    }

    [Fact]
    public void Detectar_EnWindowsSinRutaHabitual_BuscaEnElPath()
    {
        // Arrange
        string enPath = Path.Combine(@"E:\utiles", "tqsl.exe");
        EntornoDeteccionTqsl entorno = CrearEntorno(
            existe: ruta => ruta == enPath,
            variablePath: $@"C:\Windows{Path.PathSeparator}E:\utiles");

        // Act
        string? ruta = DetectorTqsl.Detectar(null, entorno);

        // Assert
        ruta.Should().Be(enPath);
    }

    [Fact]
    public void Detectar_EnLinuxConTqslEnElPath_LoEncuentra()
    {
        // Arrange
        string enPath = Path.Combine("/opt/ham", "tqsl");
        EntornoDeteccionTqsl entorno = new(
            ruta => ruta == enPath,
            null,
            null,
            $"/usr/sbin{Path.PathSeparator}/opt/ham",
            EsWindows: false,
            EsMac: false);

        // Act
        string? ruta = DetectorTqsl.Detectar(null, entorno);

        // Assert
        ruta.Should().Be(enPath);
    }

    [Fact]
    public void Detectar_EnMacConLaAplicacionInstalada_UsaLaRutaDelBundle()
    {
        // Arrange
        EntornoDeteccionTqsl entorno = new(
            ruta => ruta == "/Applications/TQSL.app/Contents/MacOS/tqsl",
            null,
            null,
            null,
            EsWindows: false,
            EsMac: true);

        // Act
        string? ruta = DetectorTqsl.Detectar(null, entorno);

        // Assert
        ruta.Should().Be("/Applications/TQSL.app/Contents/MacOS/tqsl");
    }

    [Fact]
    public void Detectar_SinNingunaCoincidencia_DevuelveNulo()
    {
        // Arrange
        EntornoDeteccionTqsl entorno = CrearEntorno(existe: _ => false);

        // Act
        string? ruta = DetectorTqsl.Detectar(null, entorno);

        // Assert
        ruta.Should().BeNull();
    }

    private static EntornoDeteccionTqsl CrearEntorno(Func<string, bool> existe, string? variablePath = null)
    {
        return new EntornoDeteccionTqsl(existe, @"C:\Program Files", @"C:\Program Files (x86)", variablePath, EsWindows: true, EsMac: false);
    }

    private static ConfiguracionLoTW CrearConfiguracion()
    {
        return new ConfiguracionLoTW
        {
            RutaTqsl = RutaTqslFalsa,
            IndicativoPropio = "EA4ABC",
            NombreUbicacionTqsl = "Casa"
        };
    }

    private FirmadorTqsl CrearFirmador(EjecutorFalso ejecutor, ConfiguracionLoTW configuracion, Func<string, bool>? existe = null)
    {
        EntornoDeteccionTqsl entorno = CrearEntorno(existe ?? (ruta => ruta == RutaTqslFalsa));
        return new FirmadorTqsl(configuracion, ejecutor, NullLogger<FirmadorTqsl>.Instance, _carpetaBase, entorno);
    }

    private static Func<string, IReadOnlyList<string>, ResultadoProceso> EscribirSalida(string contenido, int codigoSalida = 0)
    {
        return (_, argumentos) =>
        {
            int indice = argumentos.ToList().IndexOf("-o");
            File.WriteAllText(argumentos[indice + 1], contenido);
            return new ResultadoProceso(codigoSalida, string.Empty, string.Empty, false, false);
        };
    }
}
