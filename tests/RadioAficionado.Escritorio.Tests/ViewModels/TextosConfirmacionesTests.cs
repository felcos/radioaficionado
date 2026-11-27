using System.ComponentModel;
using System.Text.RegularExpressions;
using FluentAssertions;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Escritorio.ViewModels;

namespace RadioAficionado.Escritorio.Tests.ViewModels;

/// <summary>
/// Tests de los textos localizados (es/en) de Escritorio: paridad de claves, formato y cobertura de lo que usan las vistas.
/// </summary>
[Collection("TextosConfirmaciones")]
public sealed class TextosConfirmacionesTests : IDisposable
{
    public TextosConfirmacionesTests()
    {
        TextosConfirmaciones.Instancia.EstablecerIdioma("es");
    }

    public void Dispose()
    {
        TextosConfirmaciones.Instancia.EstablecerIdioma("es");
    }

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

    [Fact]
    public void Tablas_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Assert
        TextosConfirmaciones.ClavesEn.Should().BeEquivalentTo(TextosConfirmaciones.ClavesEs);
    }

    [Fact]
    public void Instancia_PorDefectoEstaEnEspanol()
    {
        // Act
        string texto = new TextosConfirmaciones()["Conf_Btn_Enviar"];

        // Assert
        texto.Should().Be("Enviar");
    }

    [Fact]
    public void EstablecerIdioma_ConIngles_CambiaLosTextosYNotificaLosEnlaces()
    {
        // Arrange
        TextosConfirmaciones textos = new();
        List<string?> cambios = new();
        ((INotifyPropertyChanged)textos).PropertyChanged += (_, e) => cambios.Add(e.PropertyName);

        // Act
        textos.EstablecerIdioma("en");

        // Assert
        textos["Conf_Btn_Enviar"].Should().Be("Send");
        cambios.Should().Contain("Item[]");
    }

    [Theory]
    [InlineData("fr")]
    [InlineData(null)]
    [InlineData("")]
    public void EstablecerIdioma_ConIdiomaNoSoportado_UsaEspanol(string? idioma)
    {
        // Arrange
        TextosConfirmaciones textos = new();
        textos.EstablecerIdioma("en");

        // Act
        textos.EstablecerIdioma(idioma);

        // Assert
        textos["Conf_Btn_Enviar"].Should().Be("Enviar");
    }

    [Fact]
    public void Indexador_ConClaveInexistente_DevuelveLaPropiaClave()
    {
        // Act
        string texto = new TextosConfirmaciones()["Clave_Que_No_Existe"];

        // Assert
        texto.Should().Be("Clave_Que_No_Existe");
    }

    [Fact]
    public void Formatear_SustituyeLosMarcadoresPosicionales()
    {
        // Act
        string texto = new TextosConfirmaciones().Formatear("Conf_Env_Resumen", 5, 1, 2);

        // Assert
        texto.Should().Be("Enviados: 5 · Rechazados: 1 · Pendientes: 2");
    }

    [Fact]
    public void Tablas_CubrenTodosLosServiciosYEstadosQueComponeElCodigo()
    {
        // Act
        IEnumerable<string> esperadas = Enum.GetNames<ServicioExterno>().Select(n => "Conf_Servicio_" + n)
            .Concat(Enum.GetNames<EstadoConfirmacion>().Select(n => "Conf_Estado_" + n));

        // Assert
        esperadas.Where(k => !TextosConfirmaciones.ClavesEs.Contains(k)).Should().BeEmpty();
    }

    [Fact]
    public void Vistas_SoloUsanClavesDeTextosQueExisten()
    {
        // Arrange
        string carpeta = Path.Combine(Raiz(), "src", "RadioAficionado.Escritorio");
        Regex regex = new(@"Textos\[([A-Za-z0-9_]+)\]", RegexOptions.CultureInvariant);
        string[] ficheros =
        {
            Path.Combine(carpeta, "Vistas", "PanelConfirmaciones.axaml"),
            Path.Combine(carpeta, "Vistas", "PanelLogbook.axaml"),
            Path.Combine(carpeta, "Vistas", "VentanaPrincipal.axaml")
        };

        // Act
        List<string> usadas = ficheros
            .SelectMany(f => regex.Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .ToList();

        // Assert
        usadas.Should().NotBeEmpty();

        // VentanaPrincipal tambien usa los textos del panel de radio (TextosRig, Fase 6 de control-rig-hamlib), del roster (TextosRoster) y de los paneles del Servicio (TextosPaneles).
        usadas.Where(k => !TextosConfirmaciones.ClavesEs.Contains(k) && !RadioAficionado.Escritorio.Rig.TextosRig.ClavesEs.Contains(k) && !TextosRoster.ClavesEs.Contains(k) && !TextosPaneles.ClavesEs.Contains(k)).Should().BeEmpty();
    }

    [Fact]
    public void ViewModels_SoloUsanClavesDeTextosQueExisten()
    {
        // Arrange
        string carpeta = Path.Combine(Raiz(), "src", "RadioAficionado.Escritorio", "ViewModels");
        Regex regex = new("Textos(?:\\.Formatear\\(|\\[)\"(Conf_[A-Za-z0-9_]+)\"", RegexOptions.CultureInvariant);

        // Act
        List<string> usadas = new[] { "PanelConfirmacionesViewModel.cs", "PanelLogbookViewModel.cs" }
            .SelectMany(f => regex.Matches(File.ReadAllText(Path.Combine(carpeta, f))).Select(m => m.Groups[1].Value))
            .ToList();

        // Assert (las claves terminadas en "_" son prefijos que el código completa con el servicio o el estado: se comprueban en otro test)
        usadas.Should().NotBeEmpty();
        usadas.Where(k => !k.EndsWith('_') && !TextosConfirmaciones.ClavesEs.Contains(k)).Should().BeEmpty();
    }

    [Fact]
    public void Tablas_LosBotonesEstanTraducidos()
    {
        // Arrange
        TextosConfirmaciones es = new();
        TextosConfirmaciones en = new();
        en.EstablecerIdioma("en");

        // Act
        List<string> iguales = TextosConfirmaciones.ClavesEs
            .Where(k => k.StartsWith("Conf_Btn_") && es[k] == en[k])
            .ToList();

        // Assert
        iguales.Should().BeEmpty();
    }
}
