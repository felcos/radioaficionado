using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Servicio.Tests.Controllers;

/// <summary>
/// Tests de i18n del panel de confirmaciones: paridad es/en y que cada clave usada en vistas y JavaScript existe.
/// </summary>
public sealed class ConfirmacionesRecursosTests
{
    private static string Raiz()
    {
        DirectoryInfo? directorio = new(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "RadioAficionado.slnx")))
            {
                return directorio.FullName;
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontró la raíz del repositorio.");
    }

    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoCompartido.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data")
            .ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);
    }

    private static IEnumerable<string> ClavesUsadas(string patron, params string[] rutasRelativas)
    {
        Regex regex = new(patron, RegexOptions.CultureInvariant);
        foreach (string relativa in rutasRelativas)
        {
            string contenido = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", relativa));
            foreach (Match m in regex.Matches(contenido))
            {
                yield return m.Groups[1].Value;
            }
        }
    }

    [Fact]
    public void RecursosDeConfirmaciones_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Act
        HashSet<string> es = Recursos("es").Keys.Where(k => k.StartsWith("Conf_") || k.EndsWith("_Confirmaciones")).ToHashSet();
        HashSet<string> en = Recursos("en").Keys.Where(k => k.StartsWith("Conf_") || k.EndsWith("_Confirmaciones")).ToHashSet();

        // Assert
        es.Should().NotBeEmpty();
        en.Should().BeEquivalentTo(es);
    }

    [Fact]
    public void ClavesConfirmaciones_CoincidenConLasClavesConfDeLosRecursos()
    {
        // Act
        HashSet<string> enRecursos = Recursos("es").Keys.Where(k => k.StartsWith("Conf_")).ToHashSet();

        // Assert
        RadioAficionado.Servicio.Resources.ClavesConfirmaciones.Todas.Should().BeEquivalentTo(enRecursos);
    }

    [Fact]
    public void RecursosDeConfirmaciones_NingunTextoEstaVacioNiIgualEnAmbosIdiomasSiEsUnaFrase()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Act
        List<string> vacios = es.Where(p => p.Key.StartsWith("Conf_") && string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key).ToList();
        List<string> sinTraducir = es.Where(p => p.Key.StartsWith("Conf_Btn_") && p.Value == en[p.Key]).Select(p => p.Key).ToList();

        // Assert
        vacios.Should().BeEmpty();
        sinTraducir.Should().BeEmpty("los botones deben estar traducidos");
    }

    [Fact]
    public void VistasYJavaScript_SoloUsanClavesQueExistenEnLosRecursos()
    {
        // Arrange
        HashSet<string> claves = Recursos("es").Keys.ToHashSet();

        // Act
        List<string> usadasEnVistas = ClavesUsadas(
            "L\\[\"((?:Conf_|Nav_Confirmaciones|Titulo_Confirmaciones)[A-Za-z_]*)\"\\]",
            Path.Combine("Views", "Paneles", "_Confirmaciones.cshtml"),
            Path.Combine("Views", "Paneles", "_Logbook.cshtml"),
            Path.Combine("Views", "Operacion", "Confirmaciones.cshtml"),
            Path.Combine("Views", "Shared", "_LayoutApp.cshtml")).ToList();
        List<string> usadasEnJs = ClavesUsadas(
            "'(Conf_[A-Za-z_]+)'",
            Path.Combine("wwwroot", "js", "confirmaciones.js"),
            Path.Combine("wwwroot", "js", "confirmacionesComun.js"),
            Path.Combine("wwwroot", "js", "logbook.js")).ToList();

        // Assert
        usadasEnVistas.Should().NotBeEmpty();
        usadasEnJs.Should().NotBeEmpty();
        // Las claves que terminan en "_" son prefijos que el JavaScript completa (se comprueban en otro test).
        usadasEnVistas.Concat(usadasEnJs).Where(k => !k.EndsWith('_') && !claves.Contains(k)).Should().BeEmpty();
    }

    [Fact]
    public void RecursosDeConfirmaciones_CubrenTodosLosServiciosYEstadosQueComponeElJavaScript()
    {
        // Arrange
        HashSet<string> claves = Recursos("en").Keys.ToHashSet();

        // Act
        IEnumerable<string> esperadas = Enum.GetNames<ServicioExterno>().Select(n => "Conf_Servicio_" + n)
            .Concat(Enum.GetNames<EstadoConfirmacion>().Select(n => "Conf_Estado_" + n));

        // Assert
        esperadas.Where(k => !claves.Contains(k)).Should().BeEmpty();
    }
}
