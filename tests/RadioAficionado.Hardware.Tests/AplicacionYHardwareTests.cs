using System.Text;
using FluentAssertions;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Dispositivos;
using RadioAficionado.PruebasHardware.Entorno;
using RadioAficionado.PruebasHardware.Informe;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Pruebas;
using RadioAficionado.PruebasHardware.Seguridad;

namespace RadioAficionado.Hardware.Tests;

public class AplicacionPruebasTests
{
    private static async Task<(int Codigo, string Salida)> Ejecutar(string[] args, string entrada = "", Func<string, string?>? entorno = null)
    {
        using StringWriter salida = new();
        int codigo = await AplicacionPruebas.EjecutarAsync(args, new StringReader(entrada), salida, entorno ?? (_ => null));
        return (codigo, salida.ToString());
    }

    private static string[] ConCarpeta(string carpeta, params string[] args)
        => args.Concat(new[] { "--resultados", carpeta, "--pendientes", Path.Combine(carpeta, "PENDIENTES.md"), "--idioma", "es" }).ToArray();

    [Fact]
    public async Task Ejecutar_SinArgumentos_MuestraLaAyudaConCodigoTres()
    {
        (int codigo, string salida) = await Ejecutar(new[] { "--idioma", "es" });

        codigo.Should().Be(CodigosSalida.Uso);
        salida.Should().Contain("Uso: ra-pruebas");
    }

    [Fact]
    public async Task Ejecutar_ConOrdenDesconocida_CodigoTres()
    {
        (int codigo, _) = await Ejecutar(new[] { "bailar" });

        codigo.Should().Be(CodigosSalida.Uso);
    }

    [Theory]
    [InlineData("--clave")]
    [InlineData("--password")]
    [InlineData("--token")]
    public async Task Ejecutar_ConCredencialPorArgumento_LaRechazaYNoLaRepite(string opcion)
    {
        (int codigo, string salida) = await Ejecutar(new[] { "remoto", opcion, "MiSecretoRaro123", "--idioma", "es" });

        codigo.Should().Be(CodigosSalida.Uso);
        salida.Should().NotContain("MiSecretoRaro123");
        salida.Should().Contain("credenciales");
    }

    [Fact]
    public async Task Ejecutar_Ayuda_CodigoCero()
    {
        (int codigo, string salida) = await Ejecutar(new[] { "ayuda", "--idioma", "en" });

        codigo.Should().Be(CodigosSalida.Correcto);
        salida.Should().Contain("Usage:");
    }

    [Fact]
    public async Task Ejecutar_RigSimuladoConTransmision_SuperaTodoYMarcaSimulado()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "rig", "--simulado", "--transmitir"));

        codigo.Should().Be(CodigosSalida.Correcto, salida);
        salida.Should().Contain("MODO SIMULADO").And.Contain("[SIMULADO]").And.Contain("0.0 %");
        string sesion = Directory.GetDirectories(carpeta).Single();
        File.Exists(Path.Combine(sesion, "informe.json")).Should().BeTrue();
        File.Exists(Path.Combine(sesion, "informe.md")).Should().BeTrue();
        File.Exists(Path.Combine(sesion, "pendientes-bloque.md")).Should().BeTrue();
        Directory.GetFiles(sesion, "ficha-*.md").Should().HaveCount(1);
        Directory.GetFiles(sesion, "HW-RIG-*.json").Should().HaveCount(CatalogoPruebas.DeEscenario(EscenarioPrueba.Rig).Count);
    }

    [Fact]
    public async Task Ejecutar_RigSimuladoSinTransmitir_DaIncompletoYNoTransmite()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "rig", "--simulado"));

        codigo.Should().Be(CodigosSalida.Incompleto, salida);
        salida.Should().Contain("HW-RIG-04").And.Contain("INCOMPLETA");
    }

    [Fact]
    public async Task Ejecutar_RigSimuladoSoloLectura_NoExigeLasQueTransmitenYLoIndicaEnLaFicha()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "rig", "--simulado", "--solo-lectura"));

        codigo.Should().Be(CodigosSalida.Correcto, salida);
        string ficha = File.ReadAllText(Directory.GetFiles(Directory.GetDirectories(carpeta).Single(), "ficha-*.md").Single());
        ficha.Should().Contain("solo lectura");
    }

    [Fact]
    public async Task Ejecutar_RigRealSinMotorEnEscucha_NingunaFallaYDaIncompleto()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "rig", "--rig", "127.0.0.1:1"));

        codigo.Should().Be(CodigosSalida.Incompleto, salida);
        string sesion = Directory.GetDirectories(carpeta).Single();
        RegistroResultados.Cargar(sesion).Should().NotContain(r => r.Estado == EstadoPrueba.Fallada);
        RegistroResultados.Cargar(sesion).Where(r => r.Id is "HW-RIG-01" or "HW-RIG-02").Should().OnlyContain(r => r.Estado == EstadoPrueba.NoProbada);
    }

    [Fact]
    public async Task Ejecutar_PttRealSinOrdenTransmitir_NoTransmiteNiCancela()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, _) = await Ejecutar(ConCarpeta(carpeta, "ptt", "--rig", "127.0.0.1:1"));

        codigo.Should().Be(CodigosSalida.Incompleto);
        RegistroResultados.Cargar(Directory.GetDirectories(carpeta).Single()).Should().OnlyContain(r => r.Estado == EstadoPrueba.NoProbada);
    }

    [Fact]
    public async Task Ejecutar_PttRealConOrdenPeroSinVariable_AbortaPorSeguridadConCodigoCuatro()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "ptt", "--transmitir", "--rig", "127.0.0.1:1"), "TRANSMITIR\nTRANSMITIR\n");

        codigo.Should().Be(CodigosSalida.Seguridad, salida);
        salida.Should().Contain("RA_HW_PERMITIR_TX");
    }

    [Fact]
    public async Task Ejecutar_Entorno_ListaElSemaforoYNoFalla()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "entorno"));

        codigo.Should().BeOneOf(CodigosSalida.Correcto, CodigosSalida.Incompleto);
        salida.Should().Contain("Entorno de pruebas:").And.Contain("HW-ENT-01");
    }

    [Fact]
    public async Task Ejecutar_EntornoSimulado_TodoSimuladoYNingunoPresente()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (_, string salida) = await Ejecutar(ConCarpeta(carpeta, "entorno", "--simulado"));

        salida.Should().Contain("[SIM] HW-ENT-01").And.NotContain("[OK] HW-ENT-01");
    }

    [Fact]
    public async Task Ejecutar_Latencia_SoloMideLaFrecuenciaSiNoSeTransmite()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "latencia", "--simulado"));

        codigo.Should().Be(CodigosSalida.Correcto, salida);
        string sesion = Directory.GetDirectories(carpeta).Single();
        Directory.GetFiles(sesion, "HW-*.json").Select(Path.GetFileNameWithoutExtension).Should().Equal("HW-RIG-02");
    }

    [Fact]
    public async Task Ejecutar_LatenciaConTransmision_MideTambienElPtt()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "latencia", "--simulado", "--transmitir"));

        codigo.Should().Be(CodigosSalida.Correcto, salida);
        Directory.GetFiles(Directory.GetDirectories(carpeta).Single(), "HW-*.json").Should().HaveCount(2);
    }

    [Fact]
    public async Task Ejecutar_Larga_SoloEjecutaLaPruebaDeLargaDuracionSinTransmitir()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "rig", "--simulado", "--larga", "--horas", "0.005", "--transmitir"));

        codigo.Should().Be(CodigosSalida.Correcto, salida);
        Directory.GetFiles(Directory.GetDirectories(carpeta).Single(), "HW-*.json").Select(Path.GetFileNameWithoutExtension).Should().Equal("HW-RIG-10");
    }

    [Fact]
    public async Task Ejecutar_GuiadaMovilSimulada_RecorreLasManualesYMarcaTodoSimulado()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "guiada", "movil", "--simulado", "--transmitir"));

        codigo.Should().Be(CodigosSalida.Correcto, salida);
        RegistroResultados.Cargar(Directory.GetDirectories(carpeta).Single()).Should().OnlyContain(r => r.Simulado);
    }

    [Fact]
    public async Task Ejecutar_GuiadaInterrumpidaPorFinDeEntrada_GuardaLoObtenido()
    {
        string carpeta = Fabrica.CarpetaTemporal();

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "guiada", "movil", "--rig", "127.0.0.1:1"), "s\n\ns\n\n");

        codigo.Should().Be(CodigosSalida.Incompleto, salida);
        IReadOnlyList<ResultadoPrueba> r = RegistroResultados.Cargar(Directory.GetDirectories(carpeta).Single());
        r.Should().HaveCount(CatalogoPruebas.DeEscenario(EscenarioPrueba.Movil).Count);
        r.Count(x => x.Estado == EstadoPrueba.Superada).Should().BeGreaterThanOrEqualTo(2);
        r.Should().NotContain(x => x.Estado == EstadoPrueba.Fallada);
        r.Count(x => x.Estado == EstadoPrueba.NoProbada).Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Ejecutar_GuiadaSinEscenario_CodigoTres()
    {
        (int codigo, _) = await Ejecutar(new[] { "guiada" });

        codigo.Should().Be(CodigosSalida.Uso);
    }

    [Fact]
    public async Task Ejecutar_InformeYAnadirPendientes_NoTocanLasLineasExistentes()
    {
        string carpeta = Fabrica.CarpetaTemporal();
        string pendientes = Path.Combine(carpeta, "PENDIENTES.md");
        string previo = "# P\n\n- [ ] linea uno con ñ\n- [x] linea dos\n";
        File.WriteAllText(pendientes, previo);
        await Ejecutar(ConCarpeta(carpeta, "tnc", "--simulado"));

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "anadir-pendientes"));

        codigo.Should().Be(CodigosSalida.Correcto, salida);
        string final = File.ReadAllText(pendientes);
        final.Should().StartWith(previo);
        final.Should().Contain("## Resultados de pruebas reales").And.Contain("**HW-TNC-01**");
    }

    [Fact]
    public async Task Ejecutar_AnadirPendientesSinSesion_CodigoTres()
    {
        (int codigo, _) = await Ejecutar(ConCarpeta(Fabrica.CarpetaTemporal(), "anadir-pendientes"));

        codigo.Should().Be(CodigosSalida.Uso);
    }

    [Fact]
    public async Task Ejecutar_VerificarSello_DetectaLaEdicionManual()
    {
        string carpeta = Fabrica.CarpetaTemporal();
        await Ejecutar(ConCarpeta(carpeta, "tnc", "--simulado"));
        string informe = Path.Combine(Directory.GetDirectories(carpeta).Single(), "informe.json");

        (int bien, string salidaBien) = await Ejecutar(ConCarpeta(carpeta, "verificar-sello", informe));
        File.WriteAllText(informe, File.ReadAllText(informe).Replace("\"superada\"", "\"fallada\"", StringComparison.Ordinal));
        (int mal, string salidaMal) = await Ejecutar(ConCarpeta(carpeta, "verificar-sello", informe));

        bien.Should().Be(CodigosSalida.Correcto);
        salidaBien.Should().Contain("Sello correcto");
        mal.Should().Be(CodigosSalida.Fallo);
        salidaMal.Should().Contain("NO coincide");
    }

    [Fact]
    public async Task Ejecutar_ExportarSinRegistros_CreaElZip()
    {
        string carpeta = Fabrica.CarpetaTemporal();
        await Ejecutar(ConCarpeta(carpeta, "tnc", "--simulado"));
        string sesion = Directory.GetDirectories(carpeta).Single();
        File.WriteAllText(Path.Combine(sesion, "app.log"), "password=zzzEjemplo");
        string destino = Path.Combine(carpeta, "salida.zip");

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "exportar", "--destino", destino));

        codigo.Should().Be(CodigosSalida.Correcto, salida);
        File.Exists(destino).Should().BeTrue();
        using System.IO.Compression.ZipArchive zip = System.IO.Compression.ZipFile.OpenRead(destino);
        zip.Entries.Select(e => e.Name).Should().NotContain("app.log");
    }

    [Fact]
    public async Task Ejecutar_Supuestos_GeneraLaMatrizDesdePendientes()
    {
        string carpeta = Fabrica.CarpetaTemporal();
        File.WriteAllText(Path.Combine(carpeta, "PENDIENTES.md"), "- [ ] **x** - El PTT por DTR libera siempre.\n");

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "supuestos"));

        codigo.Should().Be(CodigosSalida.Correcto);
        salida.Should().Contain("HW-PTT-02").And.Contain("Matriz de supuestos");
    }

    [Fact]
    public async Task Ejecutar_Catalogo_ListaLasPruebasConAccionYResultadoEsperado()
    {
        (int codigo, string salida) = await Ejecutar(new[] { "catalogo", "ptt", "--idioma", "es" });

        codigo.Should().Be(CodigosSalida.Correcto);
        salida.Should().Contain("HW-PTT-06").And.Contain("Resultado esperado").And.Contain("[transmite]").And.NotContain("HW-RIG-01");
    }

    [Fact]
    public async Task Ejecutar_Informe_RegeneraElInformeYAvisaDeLosSecretos()
    {
        string carpeta = Fabrica.CarpetaTemporal();
        RegistroResultados registro = new(carpeta);
        string sesion = registro.NuevaSesion(DateTimeOffset.UtcNow, "rig");
        registro.Guardar(sesion, Fabrica.Resultado("HW-RIG-01", EstadoPrueba.Fallada, nota: "falla en 10.2.3.4"), new FiltroSecretos());

        (int codigo, string salida) = await Ejecutar(ConCarpeta(carpeta, "informe"));

        codigo.Should().Be(CodigosSalida.Correcto);
        salida.Should().Contain("HW-RIG-01").And.NotContain("10.2.3.4");
    }

    [Fact]
    public async Task Ejecutar_InformeEnIngles_UsaTextosEnIngles()
    {
        string carpeta = Fabrica.CarpetaTemporal();
        (_, string salida) = await Ejecutar(new[] { "tnc", "--simulado", "--resultados", carpeta, "--pendientes", Path.Combine(carpeta, "P.md"), "--idioma", "en" });

        salida.Should().Contain("Final summary:").And.Contain("Passed");
    }

    [Fact]
    public async Task Ejecutar_ElInformeGeneradoNoContieneSecretosNiIps()
    {
        string carpeta = Fabrica.CarpetaTemporal();
        await Ejecutar(ConCarpeta(carpeta, "rig", "--rig", "192.168.50.20:4532"));

        string todo = string.Concat(Directory.GetFiles(carpeta, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".zip", StringComparison.Ordinal)).Select(File.ReadAllText));

        todo.Should().NotContain("192.168.50.20");
    }

    [Fact]
    public void ElegirIdioma_UsaLaOpcionLaVariableOLaCultura()
    {
        AplicacionPruebas.ElegirIdioma(ArgumentosPruebas.Analizar(new[] { "rig", "--idioma", "en" }), _ => null).Should().Be("en");
        AplicacionPruebas.ElegirIdioma(ArgumentosPruebas.Analizar(new[] { "rig" }), n => n == "RA_IDIOMA" ? "en-GB" : null).Should().Be("en");
        AplicacionPruebas.ElegirIdioma(ArgumentosPruebas.Analizar(new[] { "rig", "--idioma", "es" }), n => "en").Should().Be("es");
    }
}

public class ProveedorRealTests
{
    [Theory]
    [InlineData("host:4532", "host", 4532)]
    [InlineData("localhost", "localhost", 4532)]
    [InlineData(null, "localhost", 4532)]
    [InlineData("equipo:abc", "equipo:abc", 4532)]
    [InlineData("equipo:99999", "equipo:99999", 4532)]
    public void ParsearDestino_InterpretaHostYPuerto(string? texto, string host, int puerto)
    {
        ProveedorReal.ParsearDestino(texto, 4532).Should().Be((host, puerto));
    }

    [Fact]
    public async Task ObtenerRig_ConPuertoCerrado_DevuelveElMotivoSinLanzar()
    {
        ProveedorReal p = new(new Traductor("es"), new RelojReal(), _ => null, "127.0.0.1:1");

        Disponibilidad<RadioAficionado.Dominio.Interfaces.IControlRig> d = await p.ObtenerRigAsync(CancellationToken.None);

        d.Disponible.Should().BeFalse();
        d.Motivo.Should().NotBeNullOrWhiteSpace();
        await p.DisposeAsync();
    }

    [Fact]
    public async Task ObtenerCoordinador_SinRadio_DevuelveElMotivo()
    {
        ProveedorReal p = new(new Traductor("es"), new RelojReal(), _ => null, "127.0.0.1:1");

        Disponibilidad<RadioAficionado.Dominio.ControlRig.ICoordinadorPtt> d = await p.ObtenerCoordinadorAsync(MetodoSalida.Dtr, null, CancellationToken.None);

        d.Disponible.Should().BeFalse();
    }

    [Fact]
    public async Task ObtenerCoordinador_Gpio_SinVariable_DevuelveElMotivo()
    {
        ProveedorReal p = new(new Traductor("es"), new RelojReal(), _ => null);

        Disponibilidad<RadioAficionado.Dominio.ControlRig.ICoordinadorPtt> d = await p.ObtenerCoordinadorAsync(MetodoSalida.Gpio, null, CancellationToken.None);

        d.Disponible.Should().BeFalse();
        d.Motivo.Should().Contain("RA_HW_GPIO");
    }

    [Fact]
    public async Task ObtenerTnc_SinVariable_DevuelveElMotivo()
    {
        ProveedorReal p = new(new Traductor("es"), new RelojReal(), _ => null);

        (await p.ObtenerTncAsync(CancellationToken.None)).Motivo.Should().Contain("RA_HW_TNC");
    }

    [Fact]
    public async Task ObtenerSdr_ConCapturaInexistente_DevuelveElMotivo()
    {
        ProveedorReal p = new(new Traductor("es"), new RelojReal(), _ => null);

        Disponibilidad<RadioAficionado.Dominio.Interfaces.IReceptorSdr> d = await p.ObtenerSdrAsync(new OpcionesEjecucion { ReproducirCaptura = "no-existe.iq" }, CancellationToken.None);

        d.Disponible.Should().BeFalse();
    }
}

public class ComprobadorWebTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ftp://x")]
    [InlineData("no es una url")]
    public async Task Comprobar_ConUrlNoValida_DevuelveSinUrl(string? url)
    {
        (await new ComprobadorWebHttp(url).ComprobarAsync(CancellationToken.None)).Should().Be("sin_url");
    }

    [Fact]
    public async Task Comprobar_ConServidorCaido_DevuelveElMotivoSinLanzar()
    {
        string? motivo = await new ComprobadorWebHttp("http://127.0.0.1:1").ComprobarAsync(CancellationToken.None);

        motivo.Should().NotBeNull();
    }
}

public class FactHardwareAttributeTests
{
    [Fact]
    public void FactHardware_SinVariable_SeSaltaConElIdentificadorYNoFalla()
    {
        FactHardwareAttribute a = new("HW-RIG-01", "RA_HW_RIG", false, _ => null);

        a.Skip.Should().Contain("HW-RIG-01").And.Contain("no probada").And.Contain("RA_HW_RIG");
    }

    [Fact]
    public void FactHardware_ConVariable_NoSeSalta()
    {
        new FactHardwareAttribute("HW-RIG-01", "RA_HW_RIG", false, n => n == "RA_HW_RIG" ? "localhost:4532" : null).Skip.Should().BeNull();
    }

    [Fact]
    public void FactHardware_QueTransmiteSinPermiso_SeSalta()
    {
        FactHardwareAttribute a = new("HW-PTT-01", "RA_HW_RIG", true, n => n == "RA_HW_RIG" ? "x" : null);

        a.Skip.Should().Contain("RA_HW_PERMITIR_TX");
    }

    [Fact]
    public void FactHardware_QueTransmiteConPermiso_NoSeSalta()
    {
        new FactHardwareAttribute("HW-PTT-01", "RA_HW_RIG", true, n => n is "RA_HW_RIG" or "RA_HW_PERMITIR_TX" ? "SI" : null).Skip.Should().BeNull();
    }
}

public class ArquitecturaPruebasHardwareTests
{
    [Fact]
    public void NingunProyectoDelProductoReferenciaLasHerramientasNiLasPruebasDeHardware()
    {
        string src = Path.Combine(Fabrica.Raiz(), "src");

        string[] ofensores = Directory.GetFiles(src, "*.csproj", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("PruebasHardware", StringComparison.Ordinal) || File.ReadAllText(f).Contains("Hardware.Tests", StringComparison.Ordinal))
            .ToArray();

        ofensores.Should().BeEmpty();
    }

    [Fact]
    public void LaHerramientaNoUsaVarNiClavesFijasDeColor()
    {
        string raiz = Path.Combine(Fabrica.Raiz(), "tools", "RadioAficionado.PruebasHardware");
        string sep = Path.DirectorySeparatorChar.ToString();
        List<string> usan = new();
        foreach (string f in Directory.GetFiles(raiz, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(sep + "obj" + sep, StringComparison.Ordinal) && !f.Contains(sep + "bin" + sep, StringComparison.Ordinal)))
        {
            string texto = File.ReadAllText(f);
            if (System.Text.RegularExpressions.Regex.IsMatch(texto, @"(^|\s)var\s+\w+\s*=", System.Text.RegularExpressions.RegexOptions.Multiline) || texto.Contains("ConsoleColor", StringComparison.Ordinal))
            {
                usan.Add(f);
            }
        }

        usan.Should().BeEmpty("el estilo del proyecto prohibe var y el estado nunca debe depender solo del color");
    }

    [Fact]
    public void LaHerramientaNiPidePermisosNiTocaLaRedFueraDeLoDeclarado()
    {
        string raiz = Path.Combine(Fabrica.Raiz(), "tools", "RadioAficionado.PruebasHardware");
        string sep = Path.DirectorySeparatorChar.ToString();
        string codigo = string.Concat(Directory.GetFiles(raiz, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(sep + "obj" + sep, StringComparison.Ordinal))
            .Select(File.ReadAllText));

        codigo.Should().NotContain("SmtpClient").And.NotContain("PostAsync").And.NotContain("UploadString");
    }
}

[Trait("Category", "Hardware")]
public class PruebasConHardwareReal
{
    private static ContextoPruebas Contexto(ProveedorReal proveedor, OpcionesEjecucion? opciones = null)
    {
        Traductor t = new("es");
        RelojReal reloj = new();
        return new ContextoPruebas
        {
            Simulado = false,
            OrdenTransmitir = false,
            Interactor = new InteractorGuionizado(),
            Traductor = t,
            Reloj = reloj,
            Dispositivos = proveedor,
            Fallos = new InyectorFallosManual(new InteractorGuionizado(), t),
            VerificadorEntorno = new VerificadorEntorno(new SondasEntornoSistema(), t),
            Opciones = opciones ?? new OpcionesEjecucion(),
            Web = new ComprobadorWebHttp(Environment.GetEnvironmentVariable(ComprobadorWebHttp.VariableUrl))
        };
    }

    [FactHardware("HW-RIG-01", "RA_HW_RIG")]
    public async Task Rig01_ConLaRadioReal_LeeLaFrecuenciaEnMenosDeCincoSegundos()
    {
        await using ProveedorReal proveedor = new(new Traductor("es"), new RelojReal(), null, null);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-RIG-01")! }, Contexto(proveedor), null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Superada, r[0].Nota);
    }

    [FactHardware("HW-RIG-02", "RA_HW_RIG")]
    public async Task Rig02_ConLaRadioReal_ElP95DelCambioDeFrecuenciaCumpleElUmbral()
    {
        await using ProveedorReal proveedor = new(new Traductor("es"), new RelojReal(), null, null);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-RIG-02")! }, Contexto(proveedor), null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Superada, r[0].Nota);
    }

    [FactHardware("HW-SDR-01", "RA_HW_SDR")]
    public async Task Sdr01_ConElReceptorReal_ListaYAbre()
    {
        await using ProveedorReal proveedor = new(new Traductor("es"), new RelojReal(), null, null);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-SDR-01")! }, Contexto(proveedor), null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Superada, r[0].Nota);
    }

    [FactHardware("HW-SDR-02", "RA_HW_SDR")]
    public async Task Sdr02_ConElReceptorReal_CapturaDiezSegundosSinPerdidasInformadas()
    {
        await using ProveedorReal proveedor = new(new Traductor("es"), new RelojReal(), null, null);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-SDR-02")! }, Contexto(proveedor), null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Superada, r[0].Nota);
        r[0].Medidas.Should().Contain(m => m.Nombre == "muestras_perdidas_estimadas");
    }

    [FactHardware("HW-ENT-04", "RA_HW_ANDROID")]
    public async Task Ent04_ConAndroid_ElSdkTieneAdbYEmulador()
    {
        VerificadorEntorno v = new(new SondasEntornoSistema(), new Traductor("es"));

        IReadOnlyList<ElementoEntorno> e = await v.VerificarAsync(CancellationToken.None);

        e.Single(x => x.Id == "HW-ENT-04").Estado.Should().Be(EstadoElemento.Presente);
    }

    [FactHardware("HW-TNC-02", "RA_HW_TNC")]
    public async Task Tnc02_ConElTncReal_ConectaYEscuchaSinTransmitir()
    {
        await using ProveedorReal proveedor = new(new Traductor("es"), new RelojReal(), null, null);

        IReadOnlyList<ResultadoPrueba> r = await new MotorPruebas().EjecutarAsync(new[] { CatalogoPruebas.Buscar("HW-TNC-02")! }, Contexto(proveedor), null, CancellationToken.None);

        r[0].Estado.Should().Be(EstadoPrueba.Superada, r[0].Nota);
    }

    [FactHardware("HW-E2E-01", "RA_HW_WEB_URL")]
    public async Task E2e_ConLaWebDisponible_ElHealthResponde()
    {
        string? motivo = await new ComprobadorWebHttp(Environment.GetEnvironmentVariable(ComprobadorWebHttp.VariableUrl)).ComprobarAsync(CancellationToken.None);

        motivo.Should().BeNull();
    }
}
