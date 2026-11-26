using FluentAssertions;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;
using RadioAficionado.Nativo.Sdr;

namespace RadioAficionado.Infraestructura.Tests.Sdr;

/// <summary>Memorias, perfiles, exploracion de rangos y correcciones de frecuencia del SDR.</summary>
public sealed class MemoriasExploracionSdrTests : IDisposable
{
    private const double Fc = 7_100_000.0;
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ra-sdrm-" + Guid.NewGuid().ToString("N"));

    public MemoriasExploracionSdrTests()
    {
        Directory.CreateDirectory(_carpeta);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }

    [Fact]
    public void Memorias_GuardanFrecuenciaModoAnchoYNombre_YSePersisten()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "memorias-sdr.json");
        AlmacenMemoriasSdr almacen = new(ruta);

        // Act
        almacen.Guardar(new MemoriaSdr("Repetidor R0", 145_600_000, ModoDemodulacion.FmEstrecha, 12_500, "VHF", "Madrid"));
        almacen.Guardar(new MemoriaSdr("40m SSB", 7_150_000, ModoDemodulacion.Lsb, 2_400));
        AlmacenMemoriasSdr otro = new(ruta);

        // Assert
        otro.Listar().Select(m => m.Nombre).Should().Equal("40m SSB", "Repetidor R0");
        MemoriaSdr r0 = otro.Listar().Single(m => m.Nombre == "Repetidor R0");
        (r0.FrecuenciaHz, r0.Modo, r0.AnchoFiltroHz, r0.Grupo, r0.Notas).Should().Be((145_600_000d, ModoDemodulacion.FmEstrecha, 12_500d, "VHF", "Madrid"));
    }

    [Fact]
    public void Memorias_ExportanEImportanPorJsonYPorCsv_SinPerderDatos()
    {
        // Arrange
        AlmacenMemoriasSdr origen = new(Path.Combine(_carpeta, "a.json"));
        origen.Guardar(new MemoriaSdr("CW 20m", 14_050_000, ModoDemodulacion.Cw, 500, "HF", "balizas"));
        origen.Guardar(new MemoriaSdr("AM aire", 118_000_000, ModoDemodulacion.Am));
        AlmacenMemoriasSdr destinoJson = new(Path.Combine(_carpeta, "b.json"));
        AlmacenMemoriasSdr destinoCsv = new(Path.Combine(_carpeta, "c.json"));

        // Act
        (int j, int rj) = destinoJson.Importar(origen.ExportarJson());
        (int c, int rc) = destinoCsv.Importar(origen.ExportarCsv());

        // Assert
        (j, rj, c, rc).Should().Be((2, 0, 2, 0));
        destinoJson.Listar().Should().BeEquivalentTo(origen.Listar());
        destinoCsv.Listar().Should().BeEquivalentTo(origen.Listar());
        origen.ExportarCsv().Should().StartWith("nombre;frecuencia_hz;modo;ancho_hz;grupo;notas");
    }

    [Fact]
    public void Memorias_AlImportarCsvConLineasMalas_LasCuentaYSigue()
    {
        // Arrange
        AlmacenMemoriasSdr almacen = new(Path.Combine(_carpeta, "d.json"));
        string csv = "nombre;frecuencia_hz;modo;ancho_hz\nbien;7100000;Usb;2400\nmala;abc;Usb;0\notra;7000000;ModoInventado;0\ncorta;1\n";

        // Act
        (int importadas, int rechazadas) = almacen.Importar(csv);

        // Assert
        importadas.Should().Be(1);
        rechazadas.Should().Be(3);
        almacen.Listar().Should().ContainSingle().Which.Nombre.Should().Be("bien");
    }

    [Fact]
    public void Memorias_RechazanNombreVacioOFrecuenciaInvalida_YPermitenEliminar()
    {
        // Arrange
        AlmacenMemoriasSdr almacen = new(Path.Combine(_carpeta, "e.json"));

        // Act
        Action sinNombre = () => almacen.Guardar(new MemoriaSdr(" ", 7_000_000, ModoDemodulacion.Usb));
        Action sinFrecuencia = () => almacen.Guardar(new MemoriaSdr("x", 0, ModoDemodulacion.Usb));
        almacen.Guardar(new MemoriaSdr("x", 7_000_000, ModoDemodulacion.Usb));

        // Assert
        sinNombre.Should().Throw<ArgumentException>();
        sinFrecuencia.Should().Throw<ArgumentException>();
        almacen.Eliminar("X").Should().BeTrue();
        almacen.Eliminar("X").Should().BeFalse();
    }

    [Fact]
    public void Perfiles_GuardanFuenteCorreccionYReceptores_YSeRecuperan()
    {
        // Arrange
        string ruta = Path.Combine(_carpeta, "sdr-perfiles.json");
        RepositorioPerfilesSdr repo = new(ruta);
        PerfilSdr perfil = new(
            "Casa",
            TipoFuenteSdr.RtlTcp,
            new Dictionary<string, string> { ["host"] = "192.168.1.20", ["puerto"] = "1234" },
            145_000_000,
            2_048_000,
            30,
            new CorreccionFrecuenciaSdr(12.5, 0),
            new[] { new ConfiguracionCanalReceptor(1, "R0", 145_600_000, ModoDemodulacion.FmEstrecha) });

        // Act
        repo.Guardar(perfil);
        PerfilSdr? leido = new RepositorioPerfilesSdr(ruta).Obtener("casa");

        // Assert
        leido.Should().NotBeNull();
        leido!.Fuente.Should().Be(TipoFuenteSdr.RtlTcp);
        leido.Parametros["host"].Should().Be("192.168.1.20");
        leido.Correccion.Ppm.Should().Be(12.5);
        leido.Canales.Should().ContainSingle().Which.Modo.Should().Be(ModoDemodulacion.FmEstrecha);
        repo.Eliminar("CASA").Should().BeTrue();
    }

    [Fact]
    public async Task Exploracion_SeDetieneEnLaSenalYContinuaCuandoDesaparece()
    {
        // Arrange: una portadora AM en 7,130 MHz dentro del rango 7,120 a 7,160 MHz con paso de 5 kHz.
        FuenteIqSintetica fuente = new(240_000, Fc);
        AmSintetico senal = new(7_130_000, 0.5, 1000, 0.5);
        fuente.Anadir(senal);
        MotorReceptores motor = new(new OpcionesMotorReceptores(ProcesarEnHilo: false));
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(new ConfiguracionCanalReceptor(0, "scan", 7_120_000, ModoDemodulacion.Am));
        int esperas = 0;
        int esperasEnSenal = 0;
        ExploradorSdr explorador = null!;
        using CancellationTokenSource cts = new();
        explorador = new ExploradorSdr(motor, (_, ct) =>
        {
            fuente.EmitirBloques(4);
            esperas++;
            if (explorador.ParadoEnSenal && ++esperasEnSenal >= 3)
            {
                fuente.Quitar(senal);
            }

            if (esperas > 80)
            {
                cts.Cancel();
            }

            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        });
        List<double> encontradas = new();
        List<double> perdidas = new();
        explorador.SenalEncontrada += encontradas.Add;
        explorador.SenalPerdida += perdidas.Add;
        ConfiguracionExploracionSdr cfg = new(canal.Id, 7_120_000, 7_160_000, 5_000, -30.0, TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200));

        // Act
        await explorador.EjecutarAsync(cfg, cts.Token);

        // Assert
        encontradas.Should().ContainSingle().Which.Should().Be(7_130_000);
        perdidas.Should().ContainSingle().Which.Should().Be(7_130_000);
        explorador.ParadoEnSenal.Should().BeFalse();
        explorador.FrecuenciaActualHz.Should().BeGreaterThan(7_130_000);
    }

    [Fact]
    public async Task Exploracion_ConRangoInvalido_Lanza()
    {
        // Arrange
        FuenteIqSintetica fuente = new(240_000, Fc);
        MotorReceptores motor = new(new OpcionesMotorReceptores(ProcesarEnHilo: false));
        motor.AsignarFuente(fuente);
        ICanalReceptor canal = motor.CrearCanal(new ConfiguracionCanalReceptor(0, "s", Fc, ModoDemodulacion.Am));
        ExploradorSdr explorador = new(motor);

        // Act
        Func<Task> accion = () => explorador.EjecutarAsync(new ConfiguracionExploracionSdr(canal.Id, 2, 1, 1, -30, TimeSpan.Zero, TimeSpan.Zero), CancellationToken.None);

        // Assert
        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void Correccion_ConvierteEntreFrecuenciaRealYDeHardware_ConPpmYConversor()
    {
        // Arrange: conversor de 125 MHz y 20 ppm de desvio.
        CorreccionFrecuenciaSdr c = new(20.0, 125_000_000);

        // Act
        double real = c.ARealDesdeHardware(10_000_000);
        double vuelta = c.AHardwareDesdeReal(real);

        // Assert
        real.Should().BeApproximately(135_000_200, 1e-3);
        vuelta.Should().BeApproximately(10_000_000, 1e-6);
    }

    [Fact]
    public void Correccion_DePpm_HaceQueUnTonoDeReferenciaApparezcaEnSuFrecuenciaNominal()
    {
        // Arrange: tono exacto en 145,000 MHz; el oscilador del receptor esta 10 ppm alto, asi que el centro real es 1450 Hz mas alto.
        double Pico(Func<IFuenteIq, IFuenteIq> envolver)
        {
            FuenteIqSintetica sintetica = new(240_000, 145_000_000) { ErrorOsciladorPpm = 10.0 };
            sintetica.Anadir(new TonoSintetico(145_000_000, 0.5));
            IFuenteIq fuente = envolver(sintetica);
            MotorReceptores motor = new(new OpcionesMotorReceptores(LineasPorSegundo: 40, ProcesarEnHilo: false));
            motor.AsignarFuente(fuente);
            RadioAficionado.Dominio.Interfaces.LineaEspectroEventArgs? ultima = null;
            motor.EspectroGenerado += (_, e) => ultima = e;
            sintetica.EmitirBloques(30);
            double[] db = ultima!.MagnitudesDb;
            return ultima.FrecuenciaMinHz + (Array.IndexOf(db, db.Max()) * ultima.ResolucionHz);
        }

        // Act
        double sinCorregir = Pico(f => f);
        double corregido = Pico(f => new FuenteIqConCorreccion(f, new CorreccionFrecuenciaSdr(10.0, 0)));

        // Assert
        Math.Abs(sinCorregir - 145_000_000).Should().BeGreaterThan(1_000);
        Math.Abs(corregido - 145_000_000).Should().BeLessThan(120);
    }

    [Fact]
    public async Task Correccion_AlCambiarFrecuencia_PideAlHardwareLaFrecuenciaTraducida()
    {
        // Arrange
        FuenteIqFalsa interna = new() { FrecuenciaCentralHz = 10_000_000 };
        FuenteIqConCorreccion fuente = new(interna, new CorreccionFrecuenciaSdr(0, 125_000_000));

        // Act
        await fuente.CambiarFrecuenciaAsync(135_100_000);

        // Assert
        interna.FrecuenciaCentralHz.Should().Be(10_100_000);
        fuente.FrecuenciaCentralHz.Should().Be(135_100_000);
    }
}
