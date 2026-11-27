using System.Text.Json;
using RadioAficionado.Web.Servicios.Paridad;

namespace RadioAficionado.Web.ViewModels;

/// <summary>Una serie de un grafico (etiqueta y datos).</summary>
/// <param name="Etiqueta">Texto de la serie (ya localizado).</param>
/// <param name="Datos">Valores.</param>
public sealed record SerieGraficoWeb(string Etiqueta, IReadOnlyList<double> Datos);

/// <summary>
/// Descripcion de un grafico para <c>paridadGraficos.js</c>: se serializa en el atributo <c>data-ra-grafico</c> del canvas y el
/// script solo dibuja (no lleva ningun texto). Los colores salen de la paleta del tema activo.
/// </summary>
public static class GraficoWeb
{
    private static readonly JsonSerializerOptions _opciones = new(JsonSerializerDefaults.Web);

    /// <summary>Serializa un grafico.</summary>
    /// <param name="tipo">Tipo de Chart.js (<c>bar</c>, <c>doughnut</c>, <c>line</c>).</param>
    /// <param name="etiquetas">Etiquetas del eje.</param>
    /// <param name="series">Series.</param>
    /// <param name="paleta">True para un color de la paleta por elemento (barras de una serie, donas).</param>
    /// <param name="apilado">True para barras apiladas.</param>
    /// <param name="horizontal">True para barras horizontales.</param>
    /// <returns>JSON del grafico.</returns>
    public static string Serializar(string tipo, IReadOnlyList<string> etiquetas, IReadOnlyList<SerieGraficoWeb> series, bool paleta, bool apilado = false, bool horizontal = false)
    {
        return JsonSerializer.Serialize(new { tipo, etiquetas, series, paleta, apilado, horizontal }, _opciones);
    }
}

/// <summary>Modelo comun de las paginas de paridad: origen de los datos.</summary>
public class PaginaParidadViewModel
{
    /// <summary>True si los datos son de demostracion.</summary>
    public bool EsDemo { get; set; }

    /// <summary>True si un usuario con sesion pidio la demostracion de forma explicita.</summary>
    public bool DemoExplicita { get; set; }

    /// <summary>True si el usuario tiene sesion pero no indicativo en el perfil.</summary>
    public bool SinIndicativo { get; set; }

    /// <summary>True si el visitante tiene sesion.</summary>
    public bool Autenticado { get; set; }

    /// <summary>Indicativo propio o ficticio de la demostracion.</summary>
    public string? Indicativo { get; set; }
}

/// <summary>Pagina DXCC y premios.</summary>
public sealed class DxccViewModel : PaginaParidadViewModel
{
    /// <summary>Resumen calculado.</summary>
    public ResumenDxccWeb Resumen { get; set; } = ConstructorResumenDxccWeb.Construir(Array.Empty<RadioAficionado.Dominio.Entidades.Qso>());

    /// <summary>Grafico de entidades por banda.</summary>
    public string GraficoBandas { get; set; } = string.Empty;

    /// <summary>Grafico de progreso por continente.</summary>
    public string GraficoContinentes { get; set; } = string.Empty;
}

/// <summary>Pagina de contest: calendario y ritmo.</summary>
public sealed class ContestViewModel : PaginaParidadViewModel
{
    /// <summary>Proximas ediciones de los concursos.</summary>
    public IReadOnlyList<EdicionConcursoWeb> Calendario { get; set; } = Array.Empty<EdicionConcursoWeb>();

    /// <summary>Estadisticas de ritmo.</summary>
    public RitmoContestWeb Ritmo { get; set; } = AnalizadorRitmoContestWeb.Analizar(Array.Empty<RadioAficionado.Dominio.Entidades.Qso>(), DateTimeOffset.UtcNow);

    /// <summary>Grafico de contactos por hora UTC.</summary>
    public string GraficoHoras { get; set; } = string.Empty;

    /// <summary>Grafico de contactos por dia (ultimos 30 dias).</summary>
    public string GraficoDias { get; set; } = string.Empty;
}

/// <summary>Pagina de activaciones.</summary>
public sealed class ActivacionesViewModel : PaginaParidadViewModel
{
    /// <summary>Activaciones.</summary>
    public IReadOnlyList<ActivacionWeb> Activaciones { get; set; } = Array.Empty<ActivacionWeb>();

    /// <summary>True si no se pudieron leer las activaciones propias.</summary>
    public bool Error { get; set; }

    /// <summary>Grafico de activaciones por programa.</summary>
    public string GraficoProgramas { get; set; } = string.Empty;

    /// <summary>Grafico de contactos por activacion.</summary>
    public string GraficoContactos { get; set; } = string.Empty;
}

/// <summary>Pagina de satelites (pases previstos).</summary>
public sealed class SatelitesPasesViewModel : PaginaParidadViewModel
{
    /// <summary>Resultado de la prediccion.</summary>
    public ResultadoSatelitesWeb? Resultado { get; set; }

    /// <summary>Grafico de elevacion maxima por pase.</summary>
    public string GraficoElevacion { get; set; } = string.Empty;
}

/// <summary>Pagina del roster.</summary>
public sealed class RosterViewModel : PaginaParidadViewModel
{
    /// <summary>Estaciones.</summary>
    public IReadOnlyList<EntradaRosterWeb> Entradas { get; set; } = Array.Empty<EntradaRosterWeb>();

    /// <summary>Escenarios simulados disponibles.</summary>
    public IReadOnlyList<RadioAficionado.Web.Servicios.Demo.EscenarioOperacionDemoWeb> Escenarios { get; set; } = Array.Empty<RadioAficionado.Web.Servicios.Demo.EscenarioOperacionDemoWeb>();

    /// <summary>Escenario activo.</summary>
    public string EscenarioId { get; set; } = string.Empty;

    /// <summary>Grafico de estaciones por necesidad.</summary>
    public string GraficoNecesidades { get; set; } = string.Empty;
}
