using System.Text.RegularExpressions;
using FluentAssertions;

namespace RadioAficionado.Compartido.Tests.Repositorio;

/// <summary>
/// Prueba de arquitectura (PRP saneamiento-tecnico, Fase 6): las referencias entre proyectos de <c>src/</c> deben respetar las
/// dependencias permitidas de <c>ARQUITECTURA.md</c>. Si se anade una referencia nueva no permitida, esta prueba falla y nombra el par.
/// </summary>
public sealed class ArquitecturaDeDependenciasTests
{
    private const string Prefijo = "RadioAficionado.";

    private static readonly string[] _todosLosNativos =
    [
        "Nativo.Dsp", "Nativo.Audio", "Nativo.ModosDigitales", "Nativo.Rotador", "Nativo.Rig", "Nativo.Sdr", "Nativo.Packet"
    ];

    /// <summary>Dependencias permitidas por proyecto (referencias de proyecto directas).</summary>
    private static readonly Dictionary<string, string[]> _permitidas = new()
    {
        ["Compartido"] = [],
        ["Dominio"] = ["Compartido"],
        ["Aplicacion"] = ["Dominio", "Compartido"],
        ["Infraestructura"] = ["Dominio", "Aplicacion", "Compartido"],
        ["Infraestructura.Sqlite"] = ["Infraestructura"],
        ["Infraestructura.Postgres"] = ["Dominio", "Infraestructura"],
        ["Nativo.Rig"] = ["Compartido", "Dominio"],
        ["Nativo.Dsp"] = ["Compartido", "Dominio"],
        ["Nativo.Audio"] = ["Compartido", "Dominio"],
        ["Nativo.ModosDigitales"] = ["Compartido", "Dominio"],
        ["Nativo.Rotador"] = ["Compartido", "Dominio"],
        // Enlaces con el TNC (KISS por TCP y serie, AGW) y proceso de Direwolf: I/O de bajo nivel aislado (PRP packet-kiss-direwolf, ADR-018).
        ["Nativo.Packet"] = ["Compartido", "Dominio"],
        ["Nativo.Sdr"] = ["Dominio", "Nativo.Dsp"],
        ["IA"] = ["Compartido", "Dominio"],
        ["Servicio"] = ["Dominio", "Aplicacion", "Infraestructura", "Infraestructura.Sqlite", "Compartido", "IA", .. _todosLosNativos],
        // La Web no referencia Nativo.* (ADR-006 y ADR-007): no toca hardware ni decodifica.
        ["Web"] = ["Dominio", "Aplicacion", "Infraestructura", "Infraestructura.Postgres", "Compartido", "IA"],
        ["Escritorio"] = ["Dominio", "Aplicacion", "Infraestructura", "Infraestructura.Sqlite", "Compartido", "IA", .. _todosLosNativos],
        ["Lanzador"] = [],
        ["Mobile"] = ["Dominio", "Aplicacion", "Infraestructura", "Infraestructura.Sqlite", "Compartido"],
        ["Mobile.Android"] = ["Mobile", "Dominio", "Aplicacion", "Infraestructura", "Infraestructura.Sqlite", "Nativo.Dsp", "Nativo.ModosDigitales", "IA"],
        ["Mobile.iOS"] = ["Mobile", "Dominio", "Aplicacion", "Infraestructura", "Infraestructura.Sqlite", "Nativo.Dsp", "Nativo.ModosDigitales", "IA"],
        ["Herramientas.Hamlib"] = ["Nativo.Rig"],
        // Herramienta de consola del banco de pruebas de decodificadores (PRP calidad-decodificadores): raiz de composicion.
        ["Benchmark"] = ["Dominio", "Aplicacion", "Infraestructura", "Nativo.ModosDigitales"],
        // Herramienta de linea de comandos (PRP plataforma-accesibilidad): solo usa la interfaz local por HTTP; Compartido para firmar manifiestos del actualizador.
        ["Cli"] = ["Compartido"]
    };

    private static string? BuscarRaiz()
    {
        DirectoryInfo? carpeta = new(AppContext.BaseDirectory);
        while (carpeta is not null)
        {
            if (File.Exists(Path.Combine(carpeta.FullName, "RadioAficionado.slnx")))
            {
                return carpeta.FullName;
            }

            carpeta = carpeta.Parent;
        }

        return null;
    }

    private static Dictionary<string, List<string>> LeerReferencias(string raiz)
    {
        Dictionary<string, List<string>> referencias = new();
        foreach (string proyecto in Directory.GetFiles(Path.Combine(raiz, "src"), "*.csproj", SearchOption.AllDirectories))
        {
            string nombre = Path.GetFileNameWithoutExtension(proyecto)[Prefijo.Length..];
            List<string> lista = new();
            foreach (Match m in Regex.Matches(File.ReadAllText(proyecto), "ProjectReference Include=\"([^\"]+)\""))
            {
                lista.Add(Path.GetFileNameWithoutExtension(m.Groups[1].Value.Replace('\\', '/'))[Prefijo.Length..]);
            }

            referencias[nombre] = lista;
        }

        return referencias;
    }

    [Fact]
    public void ReferenciasDeProyecto_RespetanLasDependenciasPermitidas()
    {
        // Arrange
        string? raiz = BuscarRaiz();
        raiz.Should().NotBeNull();
        Dictionary<string, List<string>> referencias = LeerReferencias(raiz!);
        List<string> violaciones = new();

        // Act
        foreach ((string proyecto, List<string> destinos) in referencias)
        {
            if (!_permitidas.TryGetValue(proyecto, out string[]? permitidos))
            {
                violaciones.Add($"{proyecto}: proyecto nuevo sin reglas en ARQUITECTURA.md (anadelo a la tabla y a esta prueba)");
                continue;
            }

            foreach (string destino in destinos.Where(d => !permitidos.Contains(d)))
            {
                violaciones.Add($"{proyecto} -> {destino}");
            }
        }

        // Assert
        violaciones.Should().BeEmpty("las dependencias permitidas estan en ARQUITECTURA.md");
    }

    [Fact]
    public void Web_NoReferenciaNingunProyectoNativo()
    {
        // Arrange
        string? raiz = BuscarRaiz();
        raiz.Should().NotBeNull();

        // Act
        List<string> referenciasDeWeb = LeerReferencias(raiz!)["Web"];

        // Assert
        referenciasDeWeb.Should().NotContain(r => r.StartsWith("Nativo.", StringComparison.Ordinal));
    }

    [Fact]
    public void LasCapasInternas_NoDependenDeLasExternas()
    {
        // Arrange
        string? raiz = BuscarRaiz();
        raiz.Should().NotBeNull();
        Dictionary<string, List<string>> referencias = LeerReferencias(raiz!);

        // Act & Assert
        referencias["Compartido"].Should().BeEmpty();
        referencias["Dominio"].Should().OnlyContain(r => r == "Compartido");
        referencias["Aplicacion"].Should().NotContain(r => r.StartsWith("Infraestructura", StringComparison.Ordinal) || r.StartsWith("Nativo.", StringComparison.Ordinal));
    }

    [Fact]
    public void TodosLosProyectosDeSrc_TienenReglas()
    {
        // Arrange
        string? raiz = BuscarRaiz();
        raiz.Should().NotBeNull();

        // Act
        IEnumerable<string> sinRegla = LeerReferencias(raiz!).Keys.Where(k => !_permitidas.ContainsKey(k));

        // Assert
        sinRegla.Should().BeEmpty();
    }
}
