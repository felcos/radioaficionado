using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;

namespace RadioAficionado.Web.Tests.Diseno;

/// <summary>
/// Tests del pulido fase 2 de la Web: detalle de QSO, perfil de operador, hilo del foro, control remoto, claves de API,
/// dispositivos moviles, estacion compartida, "Acerca de y novedades" y privacidad. Las vistas migradas no llevan
/// estilos ni manejadores en linea (CSP con nonce), los textos fijos pasan a recursos es/en y las clases nuevas
/// estan definidas con tokens en <c>paginas.css</c>.
/// </summary>
public class PulidoPaginasFase2Tests
{
    private static string RaizWeb()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
            {
                return Path.Combine(directorio.FullName, "src", "RadioAficionado.Web");
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static string Leer(params string[] partes)
    {
        return File.ReadAllText(Path.Combine(new[] { RaizWeb() }.Concat(partes).ToArray()));
    }

    private static Dictionary<string, string> Recursos(string idioma)
    {
        XDocument documento = XDocument.Load(Path.Combine(RaizWeb(), "Resources", $"RecursoWeb.{idioma}.resx"));
        return documento.Root!.Elements("data")
            .ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")?.Value ?? string.Empty);
    }

    [Theory]
    [InlineData("Logbook/Detalle.cshtml")]
    [InlineData("Logbook/Mapa.cshtml")]
    [InlineData("Operadores/Perfil.cshtml")]
    [InlineData("Foro/Detalle.cshtml")]
    [InlineData("ControlRemoto/Index.cshtml")]
    [InlineData("ControlRemoto/Radio.cshtml")]
    [InlineData("ApiKeys/Index.cshtml")]
    [InlineData("DispositivosMovil/Index.cshtml")]
    [InlineData("EstacionCompartida/Mis.cshtml")]
    [InlineData("EstacionCompartida/Operar.cshtml")]
    [InlineData("EstacionCompartida/Unirse.cshtml")]
    [InlineData("EstacionCompartida/UnirseError.cshtml")]
    [InlineData("Inicio/Acerca.cshtml")]
    [InlineData("Inicio/Privacy.cshtml")]
    public void VistasMigradas_NoUsanBloquesStyleNiEstilosNiManejadoresEnLinea(string vista)
    {
        // Arrange
        string cshtml = Leer("Views", vista);

        // Act
        bool incumple = Regex.IsMatch(cshtml, @"<style\b|\sstyle\s*=|\son[a-z]+\s*=");

        // Assert
        incumple.Should().BeFalse("la CSP con nonce prohibe estilos y manejadores en linea");
    }

    [Theory]
    [InlineData("Logbook/Detalle.cshtml")]
    [InlineData("Operadores/Perfil.cshtml")]
    [InlineData("Foro/Detalle.cshtml")]
    [InlineData("ControlRemoto/Index.cshtml")]
    [InlineData("ControlRemoto/Radio.cshtml")]
    [InlineData("EstacionCompartida/Mis.cshtml")]
    [InlineData("EstacionCompartida/Operar.cshtml")]
    [InlineData("EstacionCompartida/Unirse.cshtml")]
    [InlineData("Inicio/Acerca.cshtml")]
    public void VistasPulidas_UsanLaCabeceraDePaginaConUnSoloH1(string vista)
    {
        // Arrange
        string cshtml = Leer("Views", vista);

        // Act
        int h1 = Regex.Matches(cshtml, @"<h1\b").Count;

        // Assert
        cshtml.Should().Contain("ra-pagina-cabecera");
        cshtml.Should().Contain("ra-pagina-titulo");
        h1.Should().Be(1);
    }

    [Fact]
    public void Vistas_DataConfirmar_NuncaLlevaTextoFijo()
    {
        // Arrange
        string carpeta = Path.Combine(RaizWeb(), "Views");
        Regex fijo = new(@"data-confirmar=""(?!@)[^""]+""", RegexOptions.CultureInvariant);

        // Act
        string[] incumplen = Directory.EnumerateFiles(carpeta, "*.cshtml", SearchOption.AllDirectories)
            .Where(f => fijo.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(carpeta, f))
            .ToArray();

        // Assert
        incumplen.Should().BeEmpty("el texto de confirmacion debe salir de los recursos es/en");
    }

    [Theory]
    [InlineData(".ra-texto-pre")]
    [InlineData(".ra-autor")]
    [InlineData(".ra-mensaje")]
    [InlineData(".ra-ficha-qso")]
    [InlineData(".ra-perfil__indicativo")]
    [InlineData(".ra-progreso")]
    [InlineData(".ra-mapa-operador")]
    [InlineData("#mapa-contactos")]
    [InlineData(".popup-tabla")]
    [InlineData(".ra-clave-nueva")]
    [InlineData(".ra-clave-nueva__valor")]
    [InlineData(".ra-clave-prefijo")]
    [InlineData(".pantalla-frecuencia")]
    [InlineData(".smeter-barra")]
    [InlineData(".ra-medidor__barra")]
    [InlineData(".btn-ptt-activo")]
    [InlineData(".ptt-countdown")]
    [InlineData(".ra-resumen-estados")]
    [InlineData(".ra-estado-fila--nuevo")]
    [InlineData(".ra-acerca")]
    [InlineData(".ra-nota-legal")]
    public void HojaPaginas_DefineLasClasesDelPulidoFase2(string selector)
    {
        // Arrange
        string css = Leer("wwwroot", "css", "paginas.css");

        // Assert
        css.Should().Contain(selector);
    }

    [Fact]
    public void HojaPaginas_Fase2_SigueSinColoresFijos()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "paginas.css");
        Regex color = new(@"#[0-9a-fA-F]{3,8}\b(?!\w)|\brgba?\(|\bhsla?\(|(?<![\w-])(white|black)(?![\w-])", RegexOptions.CultureInvariant);

        // Act
        string[] fijos = css.Split('\n')
            .Where(l => !l.TrimStart().StartsWith("#mapa", StringComparison.Ordinal) && color.IsMatch(l))
            .ToArray();

        // Assert
        fijos.Should().BeEmpty();
    }

    [Fact]
    public void ControlRemoto_BarraDePotenciaYContadorPtt_ConservanLosIdentificadoresDelScript()
    {
        // Arrange
        string cshtml = Leer("Views", "ControlRemoto", "Index.cshtml");

        // Assert
        cshtml.Should().Contain("id=\"barraPotencia\"").And.Contain("id=\"smeterBarra\"").And.Contain("id=\"pttCountdown\"").And.Contain("id=\"indicadorConexion\"");
    }

    [Fact]
    public void ApiKeys_CopiarClave_TomaLosTextosDeAtributosYNoDeLiterales()
    {
        // Arrange
        string cshtml = Leer("Views", "ApiKeys", "Index.cshtml");

        // Assert
        cshtml.Should().Contain("data-texto-copiada").And.NotContain("'Copiada'").And.NotContain("'Copiar'");
    }

    [Theory]
    [InlineData("Logbook/Detalle.cshtml")]
    [InlineData("Operadores/Perfil.cshtml")]
    [InlineData("Foro/Detalle.cshtml")]
    [InlineData("ControlRemoto/Index.cshtml")]
    [InlineData("ApiKeys/Index.cshtml")]
    [InlineData("DispositivosMovil/Index.cshtml")]
    [InlineData("EstacionCompartida/Mis.cshtml")]
    [InlineData("EstacionCompartida/Operar.cshtml")]
    [InlineData("EstacionCompartida/Unirse.cshtml")]
    [InlineData("LogbookPrivado/Index.cshtml")]
    [InlineData("LogbookPrivado/Detalle.cshtml")]
    [InlineData("Inicio/Acerca.cshtml")]
    [InlineData("Inicio/Privacy.cshtml")]
    public void ClavesUsadasEnLasVistas_ExistenEnEspanolEIngles(string vista)
    {
        // Arrange
        string cshtml = Leer("Views", vista);
        string[] claves = Regex.Matches(cshtml, @"\bL\[""([A-Za-z0-9_.]+)""")
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .ToArray();
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Act
        string[] faltan = claves.Where(c => !es.ContainsKey(c) || !en.ContainsKey(c)).ToArray();

        // Assert
        claves.Should().NotBeEmpty();
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void Acerca_TieneDiezNovedadesConFechaTituloYTextoEnAmbosIdiomas()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");
        string[] claves = Enumerable.Range(1, 10)
            .SelectMany(n => new[] { $"Aca2_N{n}_Fecha", $"Aca2_N{n}_Titulo", $"Aca2_N{n}_Texto" })
            .ToArray();

        // Act
        string[] vacias = claves
            .Where(c => string.IsNullOrWhiteSpace(es.GetValueOrDefault(c)) || string.IsNullOrWhiteSpace(en.GetValueOrDefault(c)))
            .ToArray();
        string vista = Leer("Views", "Inicio", "Acerca.cshtml");

        // Assert
        vacias.Should().BeEmpty();
        Regex.Matches(vista, "class=\"ra-novedad\"").Count.Should().Be(10);
    }

    [Fact]
    public void Privacidad_DescribeCookiesAnaliticaEstacionCompartidaYAvisaDeLaRevisionLegal()
    {
        // Arrange
        string vista = Leer("Views", "Inicio", "Privacy.cshtml");
        Dictionary<string, string> es = Recursos("es");

        // Assert
        vista.Should().Contain("Pul_Privacidad_CookiesTexto").And.Contain("Pul_Privacidad_AnaliticaTexto").And.Contain("Pul_Privacidad_EstacionTexto").And.Contain("Pul_Privacidad_RevisionLegal");
        es["Pul_Privacidad_SeguridadTexto"].Should().NotContain("cifradas", "las contrasenas se guardan con hash, no cifradas");
        es["Pul_Privacidad_RevisionLegal"].Should().Contain("revision legal");
    }

    [Theory]
    [InlineData("es", "cifrado")]
    [InlineData("en", "encrypted")]
    public void Privacidad_BuzonDeEmergencias_DiceQueSeCifraYUsaLosPlazosDelCodigo(string idioma, string palabraCifrado)
    {
        // Arrange
        string vista = Leer("Views", "Inicio", "Privacy.cshtml");
        string texto = Recursos(idioma)["Pul_Privacidad_BuzonTexto"];
        string[] cifras =
        [
            RadioAficionado.Web.Servicios.Movil.ServicioBuzonEmergenciasMovil.DiasCaducidadPendiente.ToString(),
            RadioAficionado.Web.Servicios.Movil.ServicioBuzonEmergenciasMovil.DiasRetencionFinal.ToString(),
            RadioAficionado.Web.Servicios.Movil.ServicioBuzonEmergenciasMovil.MaximoPendientes.ToString()
        ];

        // Act
        string[] cifrasQueFaltan = cifras.Where(c => !Regex.IsMatch(texto, $@"\b{c}\b")).ToArray();

        // Assert
        vista.Should().Contain("Pul_Privacidad_BuzonTexto");
        texto.Should().Contain(palabraCifrado);
        cifrasQueFaltan.Should().BeEmpty("el texto de privacidad debe coincidir con la retencion real del buzon");
    }

    [Fact]
    public void Layout_EnlazaLaPaginaAcercaYNoElFragmentoDeLaPortada()
    {
        // Arrange
        string layout = Leer("Views", "Shared", "_Layout.cshtml");

        // Assert
        layout.Should().Contain("asp-action=\"Acerca\"");
        layout.Should().NotContain("asp-fragment=\"acerca\"");
    }
}
