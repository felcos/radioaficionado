using FluentAssertions;
using RadioAficionado.Compartido.Accesibilidad;

namespace RadioAficionado.Compartido.Tests.Accesibilidad;

/// <summary>
/// Escaneo de accesibilidad sobre las vistas Avalonia reales del Escritorio y del movil (PRP de plataforma y accesibilidad, Fase 6): los controles
/// necesitan un nombre accesible (<c>AutomationProperties.Name</c>, texto de contenido o <c>LabeledBy</c>) para UI Automation, VoiceOver y TalkBack.
/// </summary>
public class EscaneoAccesibilidadAvaloniaTests
{
    private static string Raiz()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
            {
                return d.FullName;
            }

            d = d.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio (RadioAficionado.slnx).");
    }

    private static IReadOnlyList<string> Vistas()
    {
        string src = Path.Combine(Raiz(), "src");
        List<string> ficheros = new();
        foreach (string proyecto in new[] { "RadioAficionado.Escritorio", "RadioAficionado.Mobile" })
        {
            foreach (string f in Directory.GetFiles(Path.Combine(src, proyecto), "*.axaml", SearchOption.AllDirectories))
            {
                if (!f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    ficheros.Add(f);
                }
            }
        }

        return ficheros;
    }

    private static string Corto(string ruta) => Path.GetRelativePath(Path.Combine(Raiz(), "src"), ruta).Replace('\\', '/');

    [Fact]
    public void Informe_AvaloniaSeEscribeEnLaCarpetaDeSalida()
    {
        // Act
        List<string> lineas = Vistas()
            .SelectMany(f => AuditorAccesibilidadAxaml.Auditar(File.ReadAllText(f), Corto(f)))
            .Select(h => $"{h.Gravedad,-6} {h}")
            .ToList();
        string ruta = Path.Combine(AppContext.BaseDirectory, "informe-accesibilidad-avalonia.txt");
        File.WriteAllLines(ruta, lineas);

        // Assert
        File.Exists(ruta).Should().BeTrue();
    }

    [Fact]
    public void Vistas_Avalonia_NoTienenErroresDeAccesibilidad()
    {
        // Act
        List<string> errores = Vistas()
            .SelectMany(f => AuditorAccesibilidadAxaml.Auditar(File.ReadAllText(f), Corto(f)))
            .Where(h => h.Gravedad == GravedadAccesibilidad.Error)
            .Select(h => h.ToString())
            .ToList();

        // Assert
        errores.Should().BeEmpty("cada boton, campo, casilla e imagen debe tener nombre accesible y ser alcanzable con teclado");
    }

    [Fact]
    public void Avisos_Avalonia_NoCrecenPorEncimaDeLaLineaBase()
    {
        // Arrange: linea base de la primera auditoria; solo puede bajar.
        const int LineaBaseDeAvisos = 35;

        // Act
        int avisos = Vistas().SelectMany(f => AuditorAccesibilidadAxaml.Auditar(File.ReadAllText(f), Corto(f))).Count(h => h.Gravedad == GravedadAccesibilidad.Aviso);

        // Assert
        avisos.Should().BeLessThanOrEqualTo(LineaBaseDeAvisos);
    }

    [Fact]
    public void EstadoDeConexionDelEscritorio_SeAnunciaYElIndicadorDeColorEsDecorativo()
    {
        // Arrange
        string axaml = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Escritorio", "Vistas", "VentanaPrincipal.axaml"));

        // Assert
        axaml.Should().Contain("AutomationProperties.LiveSetting=\"Polite\"");
        axaml.Should().Contain("<Ellipse Width=\"7\" Height=\"7\" AutomationProperties.AccessibilityView=\"Raw\"");
    }

    [Fact]
    public void ElMovil_TieneRegionesVivasEnLosEstadosCriticos()
    {
        // Arrange
        string carpeta = Path.Combine(Raiz(), "src", "RadioAficionado.Mobile", "Vistas");

        // Act
        int conLiveSetting = Directory.GetFiles(carpeta, "*.axaml").Count(f => File.ReadAllText(f).Contains("AutomationProperties.LiveSetting", StringComparison.Ordinal));

        // Assert
        conLiveSetting.Should().BeGreaterThanOrEqualTo(4);
    }
}
