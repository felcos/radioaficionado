using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Informe;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Seguridad;

namespace RadioAficionado.Hardware.Tests;

public class FiltroSecretosTests
{
    private readonly FiltroSecretos _filtro = new();

    [Theory]
    [InlineData("password=abc123Ejemplo", "abc123Ejemplo")]
    [InlineData("clave: MiClaveSecreta", "MiClaveSecreta")]
    [InlineData("{\"password\": \"hunter2Ejemplo\"}", "hunter2Ejemplo")]
    [InlineData("apikey=ZZZ-9999", "ZZZ-9999")]
    [InlineData("Server=x;Pwd=topsecretEjemplo;Trusted=no", "topsecretEjemplo")]
    [InlineData("contraseña = Abcdef1!", "Abcdef1!")]
    public void Filtrar_ConParejaClaveValor_SustituyeElValor(string texto, string secreto)
    {
        ResultadoFiltro r = _filtro.Filtrar(texto);

        r.Texto.Should().NotContain(secreto);
        r.Texto.Should().Contain(FiltroSecretos.MarcaSecreto);
        r.HuboSustituciones.Should().BeTrue();
    }

    [Fact]
    public void Filtrar_ConBearerYJwt_LosSustituye()
    {
        string jwt = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abcdefghijklmnop";

        ResultadoFiltro r = _filtro.Filtrar($"Authorization: Bearer abcdef123456789 y token {jwt}");

        r.Texto.Should().NotContain("abcdef123456789").And.NotContain(jwt);
    }

    [Theory]
    [InlineData("conectado a 192.168.1.50:4532", "192.168.1.50")]
    [InlineData("host 10.0.0.1", "10.0.0.1")]
    [InlineData("ipv6 2001:0db8:85a3:0000:0000:8a2e:0370:7334 ok", "2001:0db8")]
    [InlineData("ipv6 fe80::1ff:fe23:4567:890a ok", "fe80::")]
    public void Filtrar_ConDireccionIp_LaSustituye(string texto, string ip)
    {
        ResultadoFiltro r = _filtro.Filtrar(texto);

        r.Texto.Should().NotContain(ip);
        r.Texto.Should().Contain(FiltroSecretos.MarcaIp);
        r.Categorias.Should().Contain("ip");
    }

    [Fact]
    public void Filtrar_ConCorreo_LoSustituye()
    {
        ResultadoFiltro r = _filtro.Filtrar("contacto: ea1xyz@example.org");

        r.Texto.Should().Contain(FiltroSecretos.MarcaCorreo).And.NotContain("example.org");
    }

    [Fact]
    public void Filtrar_ConClavePrivada_SustituyeElBloque()
    {
        ResultadoFiltro r = _filtro.Filtrar("-----BEGIN RSA " + "PRIVATE KEY-----\nMIIEow\nAAAA\n-----END RSA " + "PRIVATE KEY-----\nfin");

        r.Texto.Should().NotContain("MIIEow").And.Contain("fin");
    }

    [Fact]
    public void Filtrar_ConTokenLargoMixto_LoSustituye()
    {
        string token = "aB3dE5gH7jK9mN1pQ3sT5vW7yZ9bC1eF3hJ5kL7mN9pQ1sT3";

        ResultadoFiltro r = _filtro.Filtrar("valor " + token);

        r.Texto.Should().NotContain(token);
    }

    [Fact]
    public void Filtrar_ConHuellaVersionYFecha_NoLosToca()
    {
        string huella = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";
        string texto = $"sello {huella} version ra-pruebas 1.0.0 fecha 2026-11-25T10:20:30.1234567+00:00 Linux 6.8.0-1012-oracle";

        ResultadoFiltro r = _filtro.Filtrar(texto);

        r.Texto.Should().Be(texto);
        r.HuboSustituciones.Should().BeFalse();
    }

    [Fact]
    public void Filtrar_ConIndicativoPropio_LoOcultaSoloSiSePide()
    {
        FiltroSecretos oculta = new(new[] { "EA1XYZ" });

        oculta.Filtrar("operador ea1xyz en 20m").Texto.Should().Contain(FiltroSecretos.MarcaIndicativo).And.NotContainEquivalentOf("EA1XYZ");
        _filtro.Filtrar("operador EA1XYZ en 20m").Texto.Should().Contain("EA1XYZ");
    }

    [Fact]
    public void Filtrar_ConTextoVacio_DevuelveVacio()
    {
        _filtro.Filtrar(null).Texto.Should().BeEmpty();
        _filtro.Filtrar(string.Empty).Sustituciones.Should().Be(0);
    }

    [Fact]
    public void Filtrar_CuentaLasSustituciones()
    {
        ResultadoFiltro r = _filtro.Filtrar("password=a1 y 10.1.2.3 y 10.1.2.4");

        r.Sustituciones.Should().Be(3);
    }
}

public class CatalogoPruebasTests
{
    private static readonly string[] _idsDelPrp =
    {
        "HW-ENT-01", "HW-ENT-02", "HW-ENT-03", "HW-ENT-04", "HW-ENT-05",
        "HW-RIG-01", "HW-RIG-02", "HW-RIG-03", "HW-RIG-04", "HW-RIG-05", "HW-RIG-06", "HW-RIG-07", "HW-RIG-08", "HW-RIG-09",
        "HW-PTT-01", "HW-PTT-02", "HW-PTT-03", "HW-PTT-04", "HW-PTT-05", "HW-PTT-06",
        "HW-SDR-01", "HW-SDR-02", "HW-SDR-03", "HW-SDR-04", "HW-SDR-05", "HW-SDR-06",
        "HW-MOV-01", "HW-MOV-02", "HW-MOV-03", "HW-MOV-04", "HW-MOV-05", "HW-MOV-06", "HW-MOV-07", "HW-MOV-08",
        "HW-E2E-01", "HW-E2E-02", "HW-E2E-03", "HW-E2E-04"
    };

    [Fact]
    public void Todas_ContieneTodosLosIdentificadoresDelPrp()
    {
        CatalogoPruebas.Todas.Select(d => d.Id).Should().Contain(_idsDelPrp);
    }

    [Fact]
    public void Todas_TieneIdentificadoresUnicosYConFormatoValido()
    {
        CatalogoPruebas.Todas.Select(d => d.Id).Should().OnlyHaveUniqueItems();
        CatalogoPruebas.Todas.Should().OnlyContain(d => CatalogoPruebas.IdValido(d.Id));
    }

    [Fact]
    public void Todas_NingunIdentificadorEstaRetirado()
    {
        CatalogoPruebas.Todas.Select(d => d.Id).Should().NotIntersectWith(CatalogoPruebas.IdsRetirados);
    }

    [Fact]
    public void Todas_CadaPruebaTieneAccionYResultadoEsperado()
    {
        CatalogoPruebas.Todas.Should().OnlyContain(d => !string.IsNullOrWhiteSpace(d.Accion) && !string.IsNullOrWhiteSpace(d.Esperado) && !string.IsNullOrWhiteSpace(d.TituloEn));
    }

    [Fact]
    public void Todas_SoloLasExcepcionesDeDuracionTienenTopeDeDoceSegundos()
    {
        string[] excepciones = CatalogoPruebas.Todas.Where(d => d.TopeTransmisionSegundos > 2).Select(d => d.Id).ToArray();

        excepciones.Should().BeEquivalentTo(new[] { "HW-PTT-06", "HW-MOV-04", "HW-MOV-05", "HW-E2E-05" });
        CatalogoPruebas.Todas.Where(d => d.TopeTransmisionSegundos > 2).Should().OnlyContain(d => d.ConfirmacionAdicional && d.TopeTransmisionSegundos == 12 && d.Transmite);
    }

    [Fact]
    public void Todas_NingunaPruebaSuperaElTopeDuroDeDoceSegundos()
    {
        CatalogoPruebas.Todas.Should().OnlyContain(d => d.TopeTransmisionSegundos <= 12);
    }

    [Fact]
    public void DeEscenario_Rig_NoIncluyeLaPruebaDeLargaDuracion()
    {
        CatalogoPruebas.DeEscenario(EscenarioPrueba.Rig).Select(d => d.Id).Should().NotContain(CatalogoPruebas.IdLarga);
        CatalogoPruebas.Buscar(CatalogoPruebas.IdLarga).Should().NotBeNull();
    }

    [Fact]
    public void Prefijo_CoincideConElIdentificadorDeSusPruebas()
    {
        foreach (EscenarioPrueba e in Enum.GetValues<EscenarioPrueba>())
        {
            CatalogoPruebas.DeEscenario(e).Should().OnlyContain(d => d.Id.StartsWith(CatalogoPruebas.Prefijo(e), StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("HW-RIG-03", true)]
    [InlineData("HW-XXX-01", false)]
    [InlineData("hw-rig-03", false)]
    [InlineData("HW-RIG-3", false)]
    [InlineData("", false)]
    public void IdValido_ComprueboElFormato(string id, bool esperado)
    {
        CatalogoPruebas.IdValido(id).Should().Be(esperado);
    }

    [Fact]
    public void Todas_LasPruebasQueTransmitenSonLasEsperadas()
    {
        CatalogoPruebas.Todas.Where(d => d.Transmite).Select(d => d.Id).Should().Contain(new[] { "HW-RIG-04", "HW-PTT-01", "HW-PTT-02", "HW-PTT-06", "HW-MOV-05" });
        CatalogoPruebas.Todas.Where(d => d.Escenario == EscenarioPrueba.Sdr || d.Escenario == EscenarioPrueba.Entorno).Should().OnlyContain(d => !d.Transmite);
    }
}

public class TraductorTests
{
    private static readonly Regex _marcador = new(@"\{(\d+)\}", RegexOptions.Compiled);

    [Fact]
    public void Todos_CadaClaveTieneEspanolEIngles()
    {
        Traductor.Todos.Should().OnlyContain(p => !string.IsNullOrWhiteSpace(p.Value.Es) && !string.IsNullOrWhiteSpace(p.Value.En));
    }

    [Fact]
    public void Todos_LosMarcadoresDeFormatoCoincidenEnLosDosIdiomas()
    {
        foreach (KeyValuePair<string, (string Es, string En)> p in Traductor.Todos)
        {
            string[] es = _marcador.Matches(p.Value.Es).Select(m => m.Value).Distinct().OrderBy(x => x).ToArray();
            string[] en = _marcador.Matches(p.Value.En).Select(m => m.Value).Distinct().OrderBy(x => x).ToArray();

            en.Should().Equal(es, $"la clave {p.Key} debe usar los mismos marcadores en es y en");
        }
    }

    [Fact]
    public void T_ConClaveDesconocida_DevuelveLaClave()
    {
        new Traductor("es").T("no.existe").Should().Be("no.existe");
    }

    [Fact]
    public void T_ConIdiomaIngles_DevuelveTextoEnIngles()
    {
        new Traductor("en").T("res.titulo").Should().Be("Final summary:");
        new Traductor("es").T("res.titulo").Should().Be("Resumen final:");
    }

    [Fact]
    public void T_ConIdiomaDesconocido_UsaEspanol()
    {
        new Traductor("fr").Idioma.Should().Be("es");
    }

    [Fact]
    public void T_FormateaConCulturaInvariante()
    {
        new Traductor("es").T("lat.cumple", "12.5", "500").Should().Contain("12.5").And.Contain("500");
    }

    [Fact]
    public void Todos_LasClavesDeLosTextosDelCodigoExisten()
    {
        string raiz = Path.Combine(Fabrica.Raiz(), "tools", "RadioAficionado.PruebasHardware");
        Regex patron = new("T\\(\"(?<k>[a-zA-Z0-9_.]+)\"", RegexOptions.Compiled);
        List<string> faltan = new();
        foreach (string f in Directory.GetFiles(raiz, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            foreach (Match m in patron.Matches(File.ReadAllText(f)))
            {
                string clave = m.Groups["k"].Value;
                if (!clave.EndsWith('.') && !Traductor.Todos.ContainsKey(clave))
                {
                    faltan.Add(clave);
                }
            }
        }

        faltan.Should().BeEmpty();
    }
}

public class ArgumentosPruebasTests
{
    [Fact]
    public void Analizar_ConOrdenYOpciones_LasSepara()
    {
        ArgumentosPruebas a = ArgumentosPruebas.Analizar(new[] { "rig", "--simulado", "--muestras", "60", "--rig=host:4532" });

        a.Orden.Should().Be("rig");
        a.Tiene("--simulado").Should().BeTrue();
        a.Numero("--muestras").Should().Be(60);
        a.Valor("--rig").Should().Be("host:4532");
        a.Error.Should().BeNull();
    }

    [Theory]
    [InlineData("--clave")]
    [InlineData("--password")]
    [InlineData("--token")]
    [InlineData("--usuario")]
    [InlineData("--apikey")]
    [InlineData("--contrasena")]
    public void Analizar_ConCredencialPorArgumento_LaRechaza(string opcion)
    {
        ArgumentosPruebas a = ArgumentosPruebas.Analizar(new[] { "remoto", opcion, "valorsecreto" });

        a.CredencialPorArgumento.Should().BeTrue();
        a.Error.Should().NotBeNull();
    }

    [Fact]
    public void Analizar_ConOpcionDesconocida_DaError()
    {
        ArgumentosPruebas.Analizar(new[] { "rig", "--inventada" }).Error.Should().StartWith("opcion_desconocida");
    }

    [Fact]
    public void Analizar_ConOpcionSinValor_DaError()
    {
        ArgumentosPruebas.Analizar(new[] { "rig", "--muestras" }).Error.Should().StartWith("falta_valor");
    }

    [Fact]
    public void Numero_ConComaDecimal_LaInterpreta()
    {
        ArgumentosPruebas.Analizar(new[] { "sdr", "--referencia-mhz", "145,5" }).Numero("--referencia-mhz").Should().Be(145.5);
    }

    [Fact]
    public void Analizar_ConPosicionales_LosGuarda()
    {
        ArgumentosPruebas a = ArgumentosPruebas.Analizar(new[] { "guiada", "rig" });

        a.Posicionales.Should().Equal("rig");
    }
}

public class ResumenFinalTests
{
    private static ResultadoPrueba R(string id, EstadoPrueba e, bool sim = false) => Fabrica.Resultado(id, e, sim);

    [Fact]
    public void Calcular_UnaNoProbadaNuncaCuentaComoSuperada()
    {
        ResumenFinal r = ResumenFinal.Calcular(new[] { R("HW-RIG-01", EstadoPrueba.Superada), R("HW-RIG-02", EstadoPrueba.NoProbada) });

        r.Superadas.Should().Be(1);
        r.NoProbadas.Should().Be(1);
        r.PorcentajeConfirmado.Should().Be(50);
        r.IdsNoProbadas.Should().Equal("HW-RIG-02");
    }

    [Fact]
    public void Calcular_TodoSuperadoRealmente_EsVerdeConCodigoCero()
    {
        ResumenFinal r = ResumenFinal.Calcular(new[] { R("HW-RIG-01", EstadoPrueba.Superada) });

        r.Semaforo.Should().Be(Semaforo.Verde);
        r.CodigoSalida.Should().Be(0);
        r.PorcentajeConfirmado.Should().Be(100);
    }

    [Fact]
    public void Calcular_ConUnaFallada_EsRojoConCodigoUno()
    {
        ResumenFinal r = ResumenFinal.Calcular(new[] { R("A", EstadoPrueba.Superada), R("HW-RIG-02", EstadoPrueba.Fallada) });

        r.Semaforo.Should().Be(Semaforo.Rojo);
        r.CodigoSalida.Should().Be(1);
    }

    [Fact]
    public void Calcular_ConObligatoriasSinProbar_DaCodigoDosYAmbar()
    {
        ResumenFinal r = ResumenFinal.Calcular(
            new[] { R("HW-RIG-01", EstadoPrueba.Superada), R("HW-RIG-02", EstadoPrueba.NoProbada) },
            new HashSet<string> { "HW-RIG-02" });

        r.Semaforo.Should().Be(Semaforo.Ambar);
        r.CodigoSalida.Should().Be(2);
        r.ObligatoriasSinProbar.Should().Equal("HW-RIG-02");
    }

    [Fact]
    public void Calcular_ConNoProbadasNoObligatorias_DaCodigoCero()
    {
        ResumenFinal r = ResumenFinal.Calcular(
            new[] { R("HW-RIG-01", EstadoPrueba.Superada), R("HW-RIG-04", EstadoPrueba.NoProbada) },
            new HashSet<string> { "HW-RIG-01" });

        r.CodigoSalida.Should().Be(0);
    }

    [Fact]
    public void Calcular_ConCancelada_DaCodigoCuatro()
    {
        ResumenFinal r = ResumenFinal.Calcular(new[] { R("HW-PTT-01", EstadoPrueba.Cancelada) });

        r.CodigoSalida.Should().Be(4);
        r.Semaforo.Should().Be(Semaforo.Ambar);
    }

    [Fact]
    public void Calcular_TodoSimulado_NoCuentaComoConfirmadoYSeMarcaSimulado()
    {
        ResumenFinal r = ResumenFinal.Calcular(new[] { R("HW-RIG-01", EstadoPrueba.Superada, true), R("HW-RIG-02", EstadoPrueba.Superada, true) });

        r.Simulado.Should().BeTrue();
        r.Semaforo.Should().Be(Semaforo.Simulado);
        r.PorcentajeConfirmado.Should().Be(0);
    }

    [Fact]
    public void Renderizar_IncluyeSemaforoConTextoYListaDeNoProbadas()
    {
        ResumenFinal r = ResumenFinal.Calcular(new[] { R("HW-RIG-02", EstadoPrueba.NoProbada) }, new HashSet<string> { "HW-RIG-02" });

        string texto = string.Join("\n", r.Renderizar(new Traductor("es")));

        texto.Should().Contain("[AMBAR]").And.Contain("HW-RIG-02").And.Contain("INCOMPLETA");
    }
}
