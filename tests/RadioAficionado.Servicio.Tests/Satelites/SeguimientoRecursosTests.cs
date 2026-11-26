using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Satelites;

/// <summary>i18n del seguimiento de satelites: paridad es/en, marcadores, claves usadas por el script y codigos emitidos por el servidor.</summary>
public sealed class SeguimientoRecursosTests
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

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoCompartido.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
    }

    private static string Fuente(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz(), "src", "RadioAficionado.Servicio" }.Concat(partes).ToArray()));

    private static bool EsDeSeguimiento(string clave) => clave.StartsWith("Seg_", StringComparison.Ordinal) || clave is "Nav_Seguimiento" or "Titulo_Seguimiento";

    [Fact]
    public void Recursos_TienenLasMismasClavesEnEspanolEIngles()
    {
        // Act
        HashSet<string> es = Recursos("es").Keys.Where(EsDeSeguimiento).ToHashSet();
        HashSet<string> en = Recursos("en").Keys.Where(EsDeSeguimiento).ToHashSet();

        // Assert
        es.Should().HaveCountGreaterThan(200);
        en.Should().BeEquivalentTo(es);
    }

    [Fact]
    public void ClavesSeguimiento_CoincidenConLasClavesSegDeLosRecursos()
    {
        // Act
        HashSet<string> enRecursos = Recursos("es").Keys.Where(k => k.StartsWith("Seg_", StringComparison.Ordinal)).ToHashSet();

        // Assert
        ClavesSeguimiento.Todas.Should().BeEquivalentTo(enRecursos);
    }

    [Fact]
    public void Textos_NingunoEstaVacioLosMarcadoresCoincidenYLasFrasesSeTraducen()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");
        Regex marcador = new(@"\{\d+\}");

        // Act
        List<string> vacios = es.Where(p => EsDeSeguimiento(p.Key) && p.Key != "Seg_Motivo_ninguno" && string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key).ToList();
        List<string> marcadoresDistintos = es.Where(p => EsDeSeguimiento(p.Key))
            .Where(p => !marcador.Matches(p.Value).Select(m => m.Value).OrderBy(x => x).SequenceEqual(marcador.Matches(en[p.Key]).Select(m => m.Value).OrderBy(x => x)))
            .Select(p => p.Key).ToList();
        List<string> sinTraducir = es.Where(p => EsDeSeguimiento(p.Key) && p.Value.Split(' ').Length >= 6 && en[p.Key] == p.Value).Select(p => p.Key).ToList();

        // Assert
        vacios.Should().BeEmpty();
        marcadoresDistintos.Should().BeEmpty();
        sinTraducir.Should().BeEmpty();
    }

    [Fact]
    public void ElScript_UsaSoloClavesQueExisten()
    {
        // Arrange
        string js = Fuente("wwwroot", "js", "seguimientoSatelites.js");
        Dictionary<string, string> es = Recursos("es");

        // Act
        List<string> usadas = Regex.Matches(js, "'(Seg_[A-Za-z0-9_]+)'").Select(m => m.Groups[1].Value).Where(k => !k.EndsWith('_')).Distinct().ToList();

        // Assert
        usadas.Should().NotBeEmpty();
        usadas.Where(k => !es.ContainsKey(k)).Should().BeEmpty();
    }

    [Fact]
    public void LasVistas_UsanSoloClavesQueExisten()
    {
        // Arrange
        string vista = Fuente("Views", "Operacion", "SeguimientoSatelites.cshtml");
        Dictionary<string, string> es = Recursos("es");

        // Act
        List<string> usadas = Regex.Matches(vista, "L\\[\"([A-Za-z0-9_]+)\"\\]").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert
        usadas.Should().NotBeEmpty();
        usadas.Where(k => !es.ContainsKey(k)).Should().BeEmpty();
    }

    [Fact]
    public void LosEstadosMotivosYEquipos_TienenTextoParaCadaValorDelEnumerado()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");

        // Act
        List<string> faltan = new();
        faltan.AddRange(Enum.GetNames<EstadoSeguimiento>().Select(n => "Seg_Estado_" + n.ToLowerInvariant()).Where(k => !es.ContainsKey(k)));
        faltan.AddRange(Enum.GetNames<MotivoPausaSeguimiento>().Select(n => "Seg_Motivo_" + n.ToLowerInvariant()).Where(k => !es.ContainsKey(k)));
        faltan.AddRange(Enum.GetNames<EstadoEquipoSeguimiento>().Select(n => "Seg_Equipo_" + n.ToLowerInvariant()).Where(k => !es.ContainsKey(k)));

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void LosCodigosDeErrorQueEmiteElServidor_TienenTexto()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        string servicio = Fuente("Satelites", "ServicioSeguimientoSatelite.cs");
        string controlador = Fuente("Controllers", "SeguimientoSatelitesApiController.cs") + Fuente("Controllers", "SatelitesApiController.cs");
        string elementos = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Infraestructura", "Satelites", "ServicioSatelites.cs"));
        string rotor = File.ReadAllText(Path.Combine(Raiz(), "src", "RadioAficionado.Nativo.Rotador", "GestorProcesoRotctld.cs"));
        string conexion = Fuente("Satelites", "EquiposSeguimiento.cs");

        // Act
        HashSet<string> codigos = new();
        foreach (Match m in Regex.Matches(servicio, "(?:Rechazar|ResultadoOrdenSeguimiento\\.Error)\\(\"([a-z_]+)\""))
        {
            codigos.Add(m.Groups[1].Value);
        }

        foreach (Match m in Regex.Matches(controlador, "codigo = \"([a-z_]+)\"|Error\\(\"([a-z_]+)\""))
        {
            codigos.Add(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        }

        foreach (Match m in Regex.Matches(elementos, "\"(sin_conexion|contenido_invalido|espera_reintento|url_no_https|archivo_invalido|sin_elementos_validos)\""))
        {
            codigos.Add(m.Groups[1].Value);
        }

        foreach (Match m in Regex.Matches(rotor + conexion, "ResultadoMotorRotor\\([^,]+, \"([a-z_]+)\""))
        {
            codigos.Add(m.Groups[1].Value);
        }

        List<string> sinTexto = codigos.Where(c => c != "ok" && c != "ya_activo" && c != "ya_conectado" && !es.ContainsKey("Seg_Err_" + c)).ToList();

        // Assert
        codigos.Should().Contain(new[] { "sin_ubicacion", "rotor_sin_limites", "paso_imposible", "elementos_caducados", "rotctld_no_encontrado" });
        sinTexto.Should().BeEmpty();
    }

    [Fact]
    public void LosAvisosYAccionesDelAutodiagnostico_TienenTexto()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        string servicio = Fuente("Satelites", "ServicioSeguimientoSatelite.cs");
        string auxiliares = Fuente("Satelites", "ServiciosAuxiliaresSeguimiento.cs");

        // Act
        List<string> avisos = Regex.Matches(servicio, "(?:avisos|Avisos|AvisosCiclo)\\.Add\\(\"([a-z_]+)\"\\)").Select(m => m.Groups[1].Value).Distinct().ToList();
        avisos.AddRange(new[] { "rotor_no_disponible", "rotor_sin_conexion" });
        List<string> acciones = Regex.Matches(auxiliares, "ResultadoDiagnostico\\(\"\\w+\", \"\\w+\", \"([a-z_]+)\"").Select(m => m.Groups[1].Value).Distinct().ToList();
        List<string> ids = Regex.Matches(auxiliares, "ResultadoDiagnostico\\(\"([a-z]+)\"").Select(m => m.Groups[1].Value).Distinct().ToList();

        // Assert
        avisos.Should().NotBeEmpty();
        avisos.Where(a => !es.ContainsKey("Seg_Av_" + a)).Should().BeEmpty();
        acciones.Should().NotBeEmpty();
        acciones.Where(a => !es.ContainsKey("Seg_Acc_" + a)).Should().BeEmpty();
        ids.Where(i => !es.ContainsKey("Seg_D_" + i)).Should().BeEmpty();
    }
}
