using System.IO.Compression;
using System.Text;
using FluentAssertions;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Informe;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Seguridad;

namespace RadioAficionado.Hardware.Tests;

public class GeneradorInformeTests
{
    private static readonly Traductor _t = new("es");
    private static readonly DateTimeOffset _fecha = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private static InformeResultados Crear(params ResultadoPrueba[] resultados)
        => GeneradorInforme.Generar("rig", resultados, new FiltroSecretos(), _fecha, "ra-pruebas 1.0.0", "TestOS / X64", false);

    [Fact]
    public void Generar_ConResultados_ProduceSelloValido()
    {
        InformeResultados i = Crear(Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada));

        i.Huella.Should().HaveLength(64);
        GeneradorInforme.Verificar(i).Should().BeTrue();
    }

    [Fact]
    public void Verificar_ConElInformeEditadoAMano_DetectaLaEdicion()
    {
        InformeResultados i = Crear(Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Fallada, nota: "fallo real"));

        InformeResultados editado = i with { Resultados = i.Resultados.Select(r => r with { Estado = EstadoPrueba.Superada }).ToList() };

        GeneradorInforme.Verificar(editado).Should().BeFalse();
    }

    [Fact]
    public void Verificar_TrasIdaYVueltaPorJson_SigueSiendoValido()
    {
        InformeResultados i = Crear(Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada), Fabrica.Resultado("HW-RIG-02", EstadoPrueba.NoProbada, nota: "sin radio"));

        InformeResultados? leido = GeneradorInforme.DesdeJson(GeneradorInforme.AJson(i));

        leido.Should().NotBeNull();
        GeneradorInforme.Verificar(leido!).Should().BeTrue();
    }

    [Fact]
    public void Verificar_ElJsonEditadoDeTexto_NoCoincide()
    {
        InformeResultados i = Crear(Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Fallada));
        string json = GeneradorInforme.AJson(i).Replace("\"fallada\"", "\"superada\"", StringComparison.Ordinal);

        GeneradorInforme.Verificar(GeneradorInforme.DesdeJson(json)!).Should().BeFalse();
    }

    [Fact]
    public void Generar_ConSecretosEnLasNotas_LosSustituyeYLosCuenta()
    {
        InformeResultados i = Crear(Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Fallada, nota: "fallo en 192.168.1.20 con password=hunter2Ejemplo y token eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abcdefghijklmnop"));

        string json = GeneradorInforme.AJson(i);
        string md = GeneradorInforme.AMarkdown(i, _t, new FiltroSecretos());

        i.Sustituciones.Should().BeGreaterThan(2);
        foreach (string secreto in new[] { "192.168.1.20", "hunter2Ejemplo", "eyJhbGci" })
        {
            json.Should().NotContain(secreto);
            md.Should().NotContain(secreto);
        }
    }

    [Fact]
    public void Generar_ConSecretosEnLosAjustes_LosSustituye()
    {
        ResultadoPrueba r = Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada) with { Ajustes = new Dictionary<string, string> { ["host"] = "10.1.2.3", ["modelo_radio"] = "Dummy" } };

        InformeResultados i = Crear(r);

        i.Resultados[0].Ajustes["host"].Should().Be(FiltroSecretos.MarcaIp);
        i.Resultados[0].Ajustes["modelo_radio"].Should().Be("Dummy");
    }

    [Fact]
    public void AMarkdown_ConUnFallo_IncluyeLoNecesarioParaReabrirlo()
    {
        InformeResultados i = Crear(Fabrica.Resultado("HW-RIG-02", EstadoPrueba.Fallada, nota: "p95 = 720 ms"));

        string md = GeneradorInforme.AMarkdown(i, _t, new FiltroSecretos());

        md.Should().Contain("Para reabrir como tarea").And.Contain("### HW-RIG-02").And.Contain("ra-pruebas 1.0.0").And.Contain("TestOS")
            .And.Contain("modelo_radio=Dummy").And.Contain("p95=12.5 ms").And.Contain("p95 = 720 ms");
    }

    [Fact]
    public void AMarkdown_MarcaLosEstadosConTextoYSimbolo()
    {
        InformeResultados i = Crear(
            Fabrica.Resultado("A-1", EstadoPrueba.Superada), Fabrica.Resultado("A-2", EstadoPrueba.Fallada),
            Fabrica.Resultado("A-3", EstadoPrueba.NoProbada), Fabrica.Resultado("A-4", EstadoPrueba.Cancelada));

        string md = GeneradorInforme.AMarkdown(i, _t, new FiltroSecretos());

        md.Should().Contain("[OK] Superada").And.Contain("[X] Fallada").And.Contain("[?] No probada").And.Contain("[!] Cancelada");
    }

    [Fact]
    public void Generar_ConTodoSimulado_LoMarcaComoSimulado()
    {
        InformeResultados i = Crear(Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada, simulado: true));

        i.Simulado.Should().BeTrue();
        GeneradorInforme.AMarkdown(i, _t, new FiltroSecretos()).Should().Contain("SIMULADO");
    }

    [Fact]
    public void Generar_SeHaceEnMenosDeCincoSegundosConMuchosResultados()
    {
        ResultadoPrueba[] muchos = Enumerable.Range(0, 500).Select(n => Fabrica.Resultado($"HW-RIG-{n % 100:00}", EstadoPrueba.Superada)).ToArray();
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

        InformeResultados i = Crear(muchos);
        GeneradorInforme.AMarkdown(i, _t, new FiltroSecretos());

        sw.Elapsed.TotalSeconds.Should().BeLessThan(5);
    }

    [Fact]
    public void FormatearMedidas_SinMedidas_DevuelveGuion()
    {
        GeneradorInforme.FormatearMedidas(Fabrica.Resultado("A", EstadoPrueba.Superada) with { Medidas = new List<Medida>() }).Should().Be("-");
    }

    [Fact]
    public void Generar_ConIndicativoNoAceptado_LoOcultaEnTodoElInforme()
    {
        InformeResultados i = GeneradorInforme.Generar("rig", new[] { Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada, nota: "operador EA1XYZ") },
            new FiltroSecretos(new[] { "EA1XYZ" }), _fecha, "ra-pruebas 1.0.0", "TestOS", false);

        GeneradorInforme.AJson(i).Should().NotContain("EA1XYZ");
    }
}

public class BloquePendientesYRegistroTests
{
    private static readonly Traductor _t = new("es");

    private static InformeResultados Informe(params ResultadoPrueba[] r)
        => GeneradorInforme.Generar("rig", r, new FiltroSecretos(), new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero), "ra-pruebas 1.0.0", "TestOS", false);

    [Fact]
    public void Generar_UnaLineaPorPruebaConEstadoMedidaYFecha()
    {
        string bloque = BloquePendientes.Generar(Informe(Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada), Fabrica.Resultado("HW-RIG-02", EstadoPrueba.NoProbada, nota: "sin radio")), _t);

        bloque.Should().Contain("- [x] **HW-RIG-01** - Superada - p95=12.5 ms - 2026-11-25");
        bloque.Should().Contain("- [ ] **HW-RIG-02** - No probada").And.Contain("sin radio");
        bloque.Should().Contain("## Resultados de pruebas reales: rig");
    }

    [Fact]
    public void Generar_UnaSimuladaSuperadaNoSeMarcaComoConfirmada()
    {
        string bloque = BloquePendientes.Generar(Informe(Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada, simulado: true)), _t);

        bloque.Should().Contain("- [ ] **HW-RIG-01**").And.Contain("simulada");
    }

    [Theory]
    [InlineData("# Titulo\n- [ ] algo\n")]
    [InlineData("# Titulo\n- [ ] sin salto final")]
    [InlineData("# Titulo\r\n- [ ] con CRLF\r\n\r\n")]
    [InlineData("")]
    public void Anadir_DejaElContenidoPrevioByteAByteIgual(string previo)
    {
        string ruta = Path.Combine(Fabrica.CarpetaTemporal(), "PENDIENTES.md");
        byte[] bytesPrevios = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(previo + "acentos: ñ é")).ToArray();
        File.WriteAllBytes(ruta, bytesPrevios);

        int anadidos = AnadidorPendientes.Anadir(ruta, BloquePendientes.Generar(Informe(Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada)), _t));

        byte[] despues = File.ReadAllBytes(ruta);
        despues.Length.Should().Be(bytesPrevios.Length + anadidos);
        despues.Take(bytesPrevios.Length).Should().Equal(bytesPrevios);
    }

    [Fact]
    public void Anadir_CreaElArchivoSiNoExiste()
    {
        string ruta = Path.Combine(Fabrica.CarpetaTemporal(), "NUEVO.md");

        AnadidorPendientes.Anadir(ruta, "## Seccion\n- [ ] x");

        File.ReadAllText(ruta).Should().StartWith("## Seccion");
    }

    [Fact]
    public void Anadir_ElMismoResultadoDosVeces_NoSustituyeLaPrimeraEntrada()
    {
        string ruta = Path.Combine(Fabrica.CarpetaTemporal(), "PENDIENTES.md");
        File.WriteAllText(ruta, "# P\n");
        InformeResultados primero = GeneradorInforme.Generar("rig", new[] { Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada) }, new FiltroSecretos(), new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero), "v", "s", false);
        InformeResultados segundo = GeneradorInforme.Generar("rig", new[] { Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada) }, new FiltroSecretos(), new DateTimeOffset(2026, 11, 26, 9, 30, 0, TimeSpan.Zero), "v", "s", false);

        AnadidorPendientes.Anadir(ruta, BloquePendientes.Generar(primero, _t));
        string trasPrimero = File.ReadAllText(ruta);
        AnadidorPendientes.Anadir(ruta, BloquePendientes.Generar(segundo, _t));

        string final = File.ReadAllText(ruta);
        final.Should().StartWith(trasPrimero);
        final.Should().Contain("(2026-11-25 10:00:00)").And.Contain("(2026-11-26 09:30:00)");
        final.Split("**HW-RIG-01**").Length.Should().Be(3);
    }

    [Fact]
    public void Anadir_ConBloqueVacio_Lanza()
    {
        Action accion = () => AnadidorPendientes.Anadir(Path.Combine(Fabrica.CarpetaTemporal(), "P.md"), " ");

        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Registro_GuardaYCargaCadaResultadoComoJsonPropio()
    {
        RegistroResultados registro = new(Fabrica.CarpetaTemporal());
        string sesion = registro.NuevaSesion(DateTimeOffset.UtcNow, "rig");

        registro.Guardar(sesion, Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada), new FiltroSecretos());
        registro.Guardar(sesion, Fabrica.Resultado("HW-RIG-02", EstadoPrueba.NoProbada, nota: "x"), new FiltroSecretos());

        File.Exists(Path.Combine(sesion, "HW-RIG-01.json")).Should().BeTrue();
        IReadOnlyList<ResultadoPrueba> cargados = RegistroResultados.Cargar(sesion);
        cargados.Select(r => r.Id).Should().Equal("HW-RIG-01", "HW-RIG-02");
        cargados[1].Estado.Should().Be(EstadoPrueba.NoProbada);
        cargados[0].Medidas[0].Nombre.Should().Be("p95");
    }

    [Fact]
    public void Registro_GuardaElJsonFiltradoDeSecretos()
    {
        RegistroResultados registro = new(Fabrica.CarpetaTemporal());
        string sesion = registro.NuevaSesion(DateTimeOffset.UtcNow, "rig");

        string ruta = registro.Guardar(sesion, Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Fallada, nota: "fallo con password=zzz999Ejemplo"), new FiltroSecretos());

        File.ReadAllText(ruta).Should().NotContain("zzz999Ejemplo");
    }

    [Fact]
    public void NuevaSesion_DosVecesEnElMismoSegundo_NoReutilizaLaCarpeta()
    {
        RegistroResultados registro = new(Fabrica.CarpetaTemporal());
        DateTimeOffset ahora = DateTimeOffset.UtcNow;

        registro.NuevaSesion(ahora, "rig").Should().NotBe(registro.NuevaSesion(ahora, "rig"));
    }

    [Fact]
    public void UltimaSesion_DevuelveLaMasReciente()
    {
        RegistroResultados registro = new(Fabrica.CarpetaTemporal());
        registro.NuevaSesion(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), "a");
        string ultima = registro.NuevaSesion(new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero), "b");

        registro.UltimaSesion().Should().Be(ultima);
    }
}

public class ExportadorPaqueteTests
{
    private static string SesionConFicheros()
    {
        string sesion = Fabrica.CarpetaTemporal();
        File.WriteAllText(Path.Combine(sesion, "informe.json"), "{}");
        File.WriteAllText(Path.Combine(sesion, "informe.md"), "# i");
        File.WriteAllText(Path.Combine(sesion, "HW-RIG-01.json"), "{}");
        File.WriteAllText(Path.Combine(sesion, "aplicacion.log"), "usuario=ea1xyz password=secreto99Ejemplo en 10.0.0.9");
        File.WriteAllBytes(Path.Combine(sesion, "captura.iq"), new byte[16]);
        return sesion;
    }

    private static string[] Nombres(string zip)
    {
        using ZipArchive a = ZipFile.OpenRead(zip);
        return a.Entries.Select(e => e.Name).OrderBy(n => n).ToArray();
    }

    [Fact]
    public void Exportar_PorDefecto_NoIncluyeRegistrosNiCapturas()
    {
        string zip = Path.Combine(Fabrica.CarpetaTemporal(), "p.zip");

        ExportadorPaquete.Exportar(SesionConFicheros(), zip, new OpcionesExportacion(), new FiltroSecretos());

        Nombres(zip).Should().Equal("HW-RIG-01.json", "informe.json", "informe.md");
    }

    [Fact]
    public void Exportar_ConRegistrosExpresos_LosIncluyeFiltrados()
    {
        string zip = Path.Combine(Fabrica.CarpetaTemporal(), "p.zip");

        ExportadorPaquete.Exportar(SesionConFicheros(), zip, new OpcionesExportacion(IncluirRegistros: true), new FiltroSecretos());

        Nombres(zip).Should().Contain("aplicacion.log");
        using ZipArchive a = ZipFile.OpenRead(zip);
        using StreamReader lector = new(a.GetEntry("aplicacion.log")!.Open());
        string log = lector.ReadToEnd();
        log.Should().NotContain("secreto99Ejemplo").And.NotContain("10.0.0.9");
    }

    [Fact]
    public void Exportar_ConCapturasExpresas_LasIncluye()
    {
        string zip = Path.Combine(Fabrica.CarpetaTemporal(), "p.zip");

        ExportadorPaquete.Exportar(SesionConFicheros(), zip, new OpcionesExportacion(IncluirCapturas: true), new FiltroSecretos());

        Nombres(zip).Should().Contain("captura.iq");
    }

    [Fact]
    public void Exportar_ConSesionInexistente_Lanza()
    {
        Action accion = () => ExportadorPaquete.Exportar(Path.Combine(Fabrica.CarpetaTemporal(), "no"), Path.Combine(Fabrica.CarpetaTemporal(), "p.zip"), new OpcionesExportacion(), new FiltroSecretos());

        accion.Should().Throw<DirectoryNotFoundException>();
    }
}

public class FichaYSupuestosTests
{
    private static readonly Traductor _t = new("es");

    [Fact]
    public void Generar_Ficha_IncluyeModeloMotorAdaptadorYResultados()
    {
        ResultadoPrueba r1 = Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada) with { Ajustes = new Dictionary<string, string> { ["modelo_radio"] = "IC-7300", ["fabricante_adaptador"] = "Silicon Labs" } };
        ResultadoPrueba r2 = Fabrica.Resultado("HW-PTT-01", EstadoPrueba.Fallada);

        (string modelo, string md) = FichaCompatibilidad.Generar(new[] { r1, r2 }, "Hamlib 4.5.5", false, _t, new FiltroSecretos());

        modelo.Should().Be("IC-7300");
        md.Should().Contain("IC-7300").And.Contain("Hamlib 4.5.5").And.Contain("Silicon Labs").And.Contain("HW-PTT-01");
    }

    [Fact]
    public void Generar_Ficha_EnSoloLecturaLoIndica()
    {
        (_, string md) = FichaCompatibilidad.Generar(new[] { Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Superada) }, null, true, _t, new FiltroSecretos());

        md.Should().Contain("solo lectura");
    }

    [Theory]
    [InlineData("IC-7300", "ficha-ic-7300.md")]
    [InlineData("Yaesu FT-991A / USB", "ficha-yaesu-ft-991a-usb.md")]
    [InlineData("///", "ficha-radio.md")]
    public void NombreDeFichero_EsSeguro(string modelo, string esperado)
    {
        FichaCompatibilidad.NombreDeFichero(modelo).Should().Be(esperado);
    }

    private const string Pendientes =
        "# P\n"
        + "- [ ] **control-rig / Fase 3** - Se asume que el PTT por DTR funciona. Comprobar con la radio real.\n"
        + "- [x] **sdr / Fase 1** - Receptor SDR abre con SoapySDR. Confirmado 2026-12-01.\n"
        + "- [ ] **confirmaciones** - TQSL acepta la invocacion.\n"
        + "- [ ] **otro** - Ver HW-E2E-02 para la revocacion.\n"
        + "texto suelto\n";

    [Fact]
    public void Leer_VinculaCadaSupuestoConSusPruebasYDescartaLosQueNoTienen()
    {
        IReadOnlyList<SupuestoPendiente> l = MatrizSupuestos.Leer(Pendientes);

        l.Should().HaveCount(3);
        l[0].Pruebas.Should().Contain("HW-PTT-02");
        l[1].Pruebas.Should().Contain("HW-SDR-01");
        l[2].Pruebas.Should().Contain("HW-E2E-02");
    }

    [Fact]
    public void Leer_RecogeLaConfirmacionYSuFecha()
    {
        IReadOnlyList<SupuestoPendiente> l = MatrizSupuestos.Leer(Pendientes);

        l[0].Confirmado.Should().BeFalse();
        l[1].Confirmado.Should().BeTrue();
        l[1].FechaConfirmacion.Should().Be("2026-12-01");
    }

    [Fact]
    public void Generar_Matriz_ProduceTablaConTotales()
    {
        string md = MatrizSupuestos.Generar(Pendientes, _t, new FiltroSecretos());

        md.Should().Contain("| Supuesto |").And.Contain("Confirmado 2026-12-01").And.Contain("Pendiente").And.Contain("Total vinculados a pruebas HW: 3; confirmados: 1");
    }

    [Fact]
    public void Leer_ConElPendientesRealDelProyecto_NoLanza()
    {
        string ruta = Path.Combine(Fabrica.Raiz(), "PENDIENTES.md");
        if (!File.Exists(ruta))
        {
            return;
        }

        MatrizSupuestos.Leer(File.ReadAllText(ruta)).Should().NotBeNull();
    }
}
