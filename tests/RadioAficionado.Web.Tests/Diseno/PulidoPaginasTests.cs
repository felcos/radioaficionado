using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;

namespace RadioAficionado.Web.Tests.Diseno;

/// <summary>
/// Tests del pulido pagina a pagina de la Web (ADR-036, capa de componentes): la hoja paginas.css existe, se carga en
/// el layout, define los componentes y estados acordados, no usa colores fijos y las paginas principales usan la
/// cabecera de pagina, los estados vacios y los textos en espanol e ingles.
/// </summary>
public class PulidoPaginasTests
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

    [Fact]
    public void Layout_CargaPaginasCssDespuesDeDisenoCss()
    {
        // Arrange
        string layout = Leer("Views", "Shared", "_Layout.cshtml");

        // Act
        int diseno = layout.IndexOf("css/diseno.css", StringComparison.Ordinal);
        int paginas = layout.IndexOf("css/paginas.css", StringComparison.Ordinal);

        // Assert
        diseno.Should().BeGreaterThan(0);
        paginas.Should().BeGreaterThan(diseno);
    }

    [Theory]
    [InlineData(".ra-pagina-cabecera")]
    [InlineData(".ra-pagina-titulo")]
    [InlineData(".ra-pagina-subtitulo")]
    [InlineData(".ra-vacio")]
    [InlineData(".ra-cargando")]
    [InlineData(".ra-error")]
    [InlineData(".ra-insignia--correcto")]
    [InlineData(".ra-insignia--aviso")]
    [InlineData(".ra-insignia--error")]
    [InlineData(".ra-insignia--info")]
    [InlineData(".ra-kpi")]
    [InlineData(".btn-ra-secundario")]
    [InlineData(".btn-ra-peligro")]
    [InlineData(".ra-auth")]
    [InlineData(".ra-captura")]
    [InlineData(".ra-pasos")]
    [InlineData(".ra-novedades")]
    [InlineData(".ra-error-pagina")]
    [InlineData(".pagination")]
    [InlineData(".field-validation-error")]
    public void HojaPaginas_DefineLosComponentesAcordados(string selector)
    {
        // Arrange
        string css = Leer("wwwroot", "css", "paginas.css");

        // Assert
        css.Should().Contain(selector);
    }

    [Theory]
    [InlineData("prefers-reduced-motion")]
    [InlineData("prefers-contrast")]
    [InlineData("forced-colors")]
    [InlineData(":focus-visible")]
    [InlineData("position: sticky")]
    public void HojaPaginas_RespetaPreferenciasDeAccesibilidad(string fragmento)
    {
        // Arrange
        string css = Leer("wwwroot", "css", "paginas.css");

        // Assert
        css.Should().Contain(fragmento);
    }

    [Fact]
    public void HojaPaginas_Insignias_LlevanIconoAdemasDelColor()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "paginas.css");

        // Act
        int variantes = Regex.Matches(css, @"\.ra-insignia--(correcto|aviso|error|info)::before\s*\{\s*content:").Count;

        // Assert
        variantes.Should().Be(4);
    }

    [Fact]
    public void HojaPaginas_NoUsaColoresFijosNiCdnNiTokensInexistentes()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "paginas.css");
        Regex color = new(@"#[0-9a-fA-F]{3,8}\b|\brgba?\(|\bhsla?\(", RegexOptions.CultureInvariant);

        // Assert
        color.IsMatch(css).Should().BeFalse();
        css.Should().NotContain("http");
        css.Should().NotContain("@import");
    }

    [Theory]
    [InlineData("Activaciones/Index.cshtml")]
    [InlineData("Contest/Index.cshtml")]
    [InlineData("Dxcc/Index.cshtml")]
    [InlineData("Roster/Index.cshtml")]
    [InlineData("Satelites/Index.cshtml")]
    [InlineData("Estadisticas/Index.cshtml")]
    [InlineData("Logbook/Index.cshtml")]
    [InlineData("Logbook/Mapa.cshtml")]
    [InlineData("LogbookPrivado/Index.cshtml")]
    [InlineData("Operadores/Index.cshtml")]
    [InlineData("Foro/Index.cshtml")]
    [InlineData("Foro/CrearHilo.cshtml")]
    [InlineData("Operacion/Index.cshtml")]
    [InlineData("ApiKeys/Index.cshtml")]
    [InlineData("DispositivosMovil/Index.cshtml")]
    [InlineData("EstacionCompartida/Index.cshtml")]
    [InlineData("Utilidades/Herramientas.cshtml")]
    [InlineData("Utilidades/Propagacion.cshtml")]
    [InlineData("Inicio/Privacy.cshtml")]
    public void Paginas_Principales_UsanLaCabeceraDePaginaConUnSoloH1(string vista)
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

    [Theory]
    [InlineData("Cuenta/IniciarSesion.cshtml")]
    [InlineData("Cuenta/Registrar.cshtml")]
    [InlineData("Cuenta/OlvideContrasena.cshtml")]
    [InlineData("Cuenta/RestablecerContrasena.cshtml")]
    [InlineData("Cuenta/CambiarContrasena.cshtml")]
    [InlineData("Cuenta/EditarPerfil.cshtml")]
    public void PaginasDeCuenta_UsanTarjetaConMarcaYFormularioValidado(string vista)
    {
        // Arrange
        string cshtml = Leer("Views", vista);

        // Assert
        cshtml.Should().Contain("ra-auth");
        cshtml.Should().Contain("_MarcaAuth");
        cshtml.Should().Contain("asp-validation-for");
    }

    [Theory]
    [InlineData("Logbook/Index.cshtml")]
    [InlineData("LogbookPrivado/Index.cshtml")]
    [InlineData("Operadores/Index.cshtml")]
    [InlineData("Foro/Index.cshtml")]
    [InlineData("DispositivosMovil/Index.cshtml")]
    public void Listados_EstadoVacio_UsaElComponenteRaVacioConAvisoParaLectoresDePantalla(string vista)
    {
        // Arrange
        string cshtml = Leer("Views", vista);

        // Assert
        cshtml.Should().Contain("class=\"ra-vacio\" role=\"status\"");
    }

    [Fact]
    public void Portada_TieneSeccionesDeValorCapturasPasosYNovedades()
    {
        // Arrange
        string cshtml = Leer("Views", "Inicio", "Index.cshtml");

        // Assert
        cshtml.Should().Contain("id=\"que-es\"");
        cshtml.Should().Contain("id=\"vista-previa\"");
        cshtml.Should().Contain("id=\"empezar\"");
        cshtml.Should().Contain("id=\"acerca\"");
        cshtml.Should().Contain("ra-captura");
        cshtml.Should().Contain("ra-pasos");
        cshtml.Should().Contain("ra-novedades");
    }

    [Fact]
    public void Portada_CapturasSimuladas_SonDecorativasOTienenAlternativaDeTexto()
    {
        // Arrange
        string cshtml = Leer("Views", "Inicio", "Index.cshtml");

        // Act
        int graficos = Regex.Matches(cshtml, @"class=""ra-(waterfall-mock|barras-mock|rig__medidor)""[^>]*").Count;
        int conAlternativa = Regex.Matches(cshtml, @"class=""ra-(waterfall-mock|barras-mock|rig__medidor)""[^>]*role=""img"" aria-label=").Count;

        // Assert
        graficos.Should().Be(3);
        conAlternativa.Should().Be(3);
    }

    [Fact]
    public void PaginasDeError_UsanLaMarcaYOfreceAccionesParaSalir()
    {
        // Arrange
        string error = Leer("Views", "Shared", "Error.cshtml");
        string noEncontrado = Leer("Views", "Shared", "NoEncontrado.cshtml");

        // Assert
        error.Should().Contain("ra-error-pagina").And.Contain("_Isotipo").And.Contain("btn-ra-acento");
        noEncontrado.Should().Contain("ra-error-pagina").And.Contain("_Isotipo").And.Contain("btn-ra-acento");
    }

    [Fact]
    public void VistasPulidas_NoUsanEstilosEnLineaNiManejadoresOn()
    {
        // Arrange
        string[] vistas = ["Inicio/Index.cshtml", "Shared/Error.cshtml", "Shared/NoEncontrado.cshtml", "Shared/_MarcaAuth.cshtml", "Cuenta/IniciarSesion.cshtml", "Cuenta/MiCuenta.cshtml", "Foro/Index.cshtml"];

        // Act
        string[] incumplen = vistas
            .Where(v => Regex.IsMatch(Leer("Views", v), @"\sstyle\s*=|\son[a-z]+\s*="))
            .ToArray();

        // Assert
        incumplen.Should().BeEmpty("la CSP con nonce prohibe estilos y manejadores en linea");
    }

    [Theory]
    [InlineData("es")]
    [InlineData("en")]
    public void Recursos_Pulido_TienenTextoNoVacioEnCadaIdioma(string idioma)
    {
        // Arrange
        XDocument documento = XDocument.Load(Path.Combine(RaizWeb(), "Resources", $"RecursoWeb.{idioma}.resx"));
        Dictionary<string, string> datos = documento.Root!.Elements("data")
            .ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")?.Value ?? string.Empty);
        string[] claves = ["Pul_Vacio_Titulo", "Pul_Ini_QueEs_Titulo", "Pul_Ini_Paso1_Titulo", "Pul_Auth_Login_Subtitulo", "Pul_Error_Texto", "Pul_404_Titulo", "Acerca_Titulo", "Acerca_Nov1_Titulo", "Acerca_Nov5_Texto", "Acerca_Enlace", "Pul_Privacidad_SeguridadTexto"];

        // Act
        string[] faltan = claves.Where(c => !datos.TryGetValue(c, out string? v) || string.IsNullOrWhiteSpace(v)).ToArray();

        // Assert
        faltan.Should().BeEmpty();
    }
}
