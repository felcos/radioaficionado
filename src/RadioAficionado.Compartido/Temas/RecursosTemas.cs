using System.Reflection;
using System.Text;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Recursos web de temas embebidos en el ensamblado (unico origen compartido por la app de casa y la
/// Web publica, sin duplicar ficheros): puente de Bootstrap, script de cambio en caliente y script de
/// arranque que aplica el tema antes del primer pintado.
/// </summary>
public static class RecursosTemas
{
    private static readonly Lazy<string> _puente = new(() => Leer("ra-puente-bootstrap.css"));
    private static readonly Lazy<string> _avisos = new(() => LeerOpcional("NOTICES.md", "Los avisos de licencia de terceros estan en NOTICES.md (raiz del proyecto)."));
    private static readonly Lazy<string> _componentes = new(() => Leer("ra-componentes.css"));
    private static readonly Lazy<string> _scriptTemas = new(() =>
        Leer("ra-temas.js") + "\n" + Leer("ra-componentes.js").Replace("{{SIMULADOR_SVG}}", EscaparParaCadenaJs(SimuladorDaltonismo.GenerarSvgFiltros()), StringComparison.Ordinal));
    private static readonly string _plantillaArranque = Leer("ra-arranque.js");

    /// <summary>Hoja que reasigna las variables y componentes de Bootstrap 5.3 a los tokens del tema.</summary>
    public static string PuenteBootstrap => _puente.Value;

    /// <summary>Script <c>ra-temas.js</c>: cambio en caliente, persistencia y API de paleta de datos.</summary>
    public static string ScriptTemas => _scriptTemas.Value;

    /// <summary>
    /// Script de arranque minimo para incrustar en la cabecera (sin parpadeo): resuelve el tema antes de pintar.
    /// </summary>
    public static string ScriptArranque => RellenarArranque(_plantillaArranque);

    /// <summary>Avisos de licencia de los recursos de terceros usados como base (contenido de <c>NOTICES.md</c>).</summary>
    public static string Avisos => _avisos.Value;

    /// <summary>Hoja de componentes comunes (estados vacio, carga y error, tarjetas, avisos, recorrido) que se sirve junto a la de temas.</summary>
    public static string Componentes => _componentes.Value;

    private static string EscaparParaCadenaJs(string texto)
    {
        return texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal);
    }

    /// <summary>Version de contenido de <see cref="ScriptTemas"/> (para ETag y cache).</summary>
    public static string VersionScriptTemas => ExportadorTemaCss.CalcularVersion(ScriptTemas);

    private static string RellenarArranque(string plantilla)
    {
        // Incluye los temas propios importados (identificadores validados: solo [a-z0-9-]).
        IReadOnlyList<DefinicionTema> todos = CatalogoTemas.Todos.Concat(RegistroTemasPropios.Todos).ToList();
        string ids = "[" + string.Join(",", todos.Select(t => "\"" + t.Id + "\"")) + "]";
        string esquemas = "{" + string.Join(",", todos.Select(t =>
            "\"" + t.Id + "\":\"" + (t.Esquema == EsquemaColor.Oscuro ? "dark" : "light") + "\"")) + "}";
        return plantilla
            .Replace("{{IDS}}", ids, StringComparison.Ordinal)
            .Replace("{{ESQUEMAS}}", esquemas, StringComparison.Ordinal)
            .Replace("{{AUTOMATICO}}", CatalogoTemas.IdAutomatico, StringComparison.Ordinal)
            .Replace("{{DEFECTO}}", CatalogoTemas.IdPorDefecto, StringComparison.Ordinal)
            .Replace("{{CONTRASTE_CLARO}}", CatalogoTemas.IdContrasteClaro, StringComparison.Ordinal)
            .Replace("{{CONTRASTE_OSCURO}}", CatalogoTemas.IdContrasteOscuro, StringComparison.Ordinal)
            .Replace("{{OSCURO}}", CatalogoTemas.IdOscuro, StringComparison.Ordinal);
    }

    private static string LeerOpcional(string nombre, string respaldo)
    {
        using Stream? flujo = typeof(RecursosTemas).Assembly.GetManifestResourceStream("RadioAficionado.Compartido.Recursos." + nombre);
        if (flujo is null)
        {
            return respaldo;
        }

        using StreamReader lector = new(flujo, Encoding.UTF8);
        return lector.ReadToEnd();
    }

    private static string Leer(string nombre)
    {
        Assembly ensamblado = typeof(RecursosTemas).Assembly;
        string recurso = "RadioAficionado.Compartido.Recursos." + nombre;
        using Stream? flujo = ensamblado.GetManifestResourceStream(recurso);
        if (flujo is null)
        {
            throw new InvalidOperationException($"Recurso embebido no encontrado: {recurso}");
        }

        using StreamReader lector = new(flujo, Encoding.UTF8);
        return lector.ReadToEnd();
    }
}
