using FluentAssertions;
using RadioAficionado.Compartido.Accesibilidad;

namespace RadioAficionado.Compartido.Tests.Accesibilidad;

/// <summary>
/// Escaneo de accesibilidad sobre las vistas Razor y las hojas de estilo reales de la app de casa y de la Web publica (PRP de plataforma y
/// accesibilidad, Fase 6). Falla con fichero y linea si aparece un control sin etiqueta, un boton sin nombre, un lienzo sin equivalente, etc.
/// Es el mismo patron que el escaneo de colores fijos: una regresion nueva rompe el test, no depende de una revision manual.
/// </summary>
public class EscaneoAccesibilidadVistasTests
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
        foreach (string proyecto in new[] { "RadioAficionado.Servicio", "RadioAficionado.Web" })
        {
            string carpeta = Path.Combine(src, proyecto, "Views");
            if (Directory.Exists(carpeta))
            {
                ficheros.AddRange(Directory.GetFiles(carpeta, "*.cshtml", SearchOption.AllDirectories));
            }
        }

        return ficheros;
    }

    private static IReadOnlyList<string> Estilos()
    {
        string src = Path.Combine(Raiz(), "src");
        List<string> ficheros = new();
        foreach (string proyecto in new[] { "RadioAficionado.Servicio", "RadioAficionado.Web" })
        {
            string carpeta = Path.Combine(src, proyecto, "wwwroot", "css");
            if (Directory.Exists(carpeta))
            {
                ficheros.AddRange(Directory.GetFiles(carpeta, "*.css"));
            }
        }

        ficheros.AddRange(Directory.GetFiles(Path.Combine(src, "RadioAficionado.Compartido", "Temas", "Recursos"), "*.css"));
        return ficheros;
    }

    private static string Corto(string ruta) => Path.GetRelativePath(Path.Combine(Raiz(), "src"), ruta).Replace('\\', '/');

    [Fact]
    public void Informe_DeAccesibilidad_SeEscribeEnLaCarpetaDeSalida()
    {
        // Act
        List<string> lineas = Vistas()
            .SelectMany(f => AuditorAccesibilidad.AuditarVista(File.ReadAllText(f), Corto(f)))
            .Concat(Estilos().SelectMany(f => AuditorAccesibilidad.AuditarEstilos(File.ReadAllText(f), Corto(f))))
            .Select(h => $"{h.Gravedad,-6} {h}")
            .ToList();
        string ruta = Path.Combine(AppContext.BaseDirectory, "informe-accesibilidad.txt");
        File.WriteAllLines(ruta, lineas);

        // Assert
        File.Exists(ruta).Should().BeTrue();
    }

    [Fact]
    public void Vistas_Razor_NoTienenErroresDeAccesibilidad()
    {
        // Act
        List<string> errores = Vistas()
            .SelectMany(f => AuditorAccesibilidad.AuditarVista(File.ReadAllText(f), Corto(f)))
            .Where(h => h.Gravedad == GravedadAccesibilidad.Error)
            .Select(h => h.ToString())
            .ToList();

        // Assert
        errores.Should().BeEmpty("cada control debe tener etiqueta, cada boton y enlace un nombre, cada grafico un equivalente de texto");
    }

    [Fact]
    public void Estilos_NoEliminanElFocoSinSustituto()
    {
        // Act
        List<string> errores = Estilos()
            .SelectMany(f => AuditorAccesibilidad.AuditarEstilos(File.ReadAllText(f), Corto(f)))
            .Where(h => h.Gravedad == GravedadAccesibilidad.Error)
            .Select(h => h.ToString())
            .ToList();

        // Assert
        errores.Should().BeEmpty("el foco de teclado siempre debe verse (WCAG 2.4.7)");
    }

    [Fact]
    public void Avisos_DeAccesibilidad_NoCrecenPorEncimaDeLaLineaBase()
    {
        // Arrange: linea base de la primera auditoria; solo puede bajar. Un aviso nuevo obliga a corregirlo o a subir la cifra con motivo.
        const int LineaBaseDeAvisos = 30;

        // Act
        int avisos = Vistas().SelectMany(f => AuditorAccesibilidad.AuditarVista(File.ReadAllText(f), Corto(f))).Count(h => h.Gravedad == GravedadAccesibilidad.Aviso)
            + Estilos().SelectMany(f => AuditorAccesibilidad.AuditarEstilos(File.ReadAllText(f), Corto(f))).Count(h => h.Gravedad == GravedadAccesibilidad.Aviso);

        // Assert
        avisos.Should().BeLessThanOrEqualTo(LineaBaseDeAvisos);
    }
}
