using System.Reflection;
using System.Text;

namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Recursos web de idiomas embebidos (un unico origen para el Servicio y la Web): el script <c>ra-i18n.js</c>.
/// </summary>
public static class RecursosIdiomas
{
    private static readonly Lazy<string> _scriptI18n = new(() => Leer("ra-i18n.js"));

    /// <summary>Script <c>ra-i18n.js</c>: <c>RA.i18n.t</c>, plurales, formatos y selector.</summary>
    public static string ScriptI18n => _scriptI18n.Value;

    /// <summary>Version de contenido del script (para ETag y cache).</summary>
    public static string VersionScriptI18n => DiccionarioJs.CalcularVersion(ScriptI18n, "script");

    private static string Leer(string nombre)
    {
        Assembly ensamblado = typeof(RecursosIdiomas).Assembly;
        string recurso = "RadioAficionado.Compartido.RecursosIdiomas." + nombre;
        using Stream? flujo = ensamblado.GetManifestResourceStream(recurso);
        if (flujo is null)
        {
            throw new InvalidOperationException($"Recurso embebido no encontrado: {recurso}");
        }

        using StreamReader lector = new(flujo, Encoding.UTF8);
        return lector.ReadToEnd();
    }
}
