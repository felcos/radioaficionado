using System.Reflection;
using System.Resources;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Diccionario de textos de los scripts del Servicio local. Contrato de errores: 404 "Idioma no disponible" si el
/// idioma no existe; 304 si el cliente ya tiene la version vigente.
/// </summary>
public sealed class IdiomaController : Controller
{
    private static readonly ResourceManager _recursos = new(typeof(RecursoCompartido));
    private static readonly string _versionAplicacion =
        typeof(IdiomaController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";

    /// <summary>
    /// Nombres antiguos de <c>window.i18n</c> (camelCase) y la clave de recurso de la que salen. Se conservan para no
    /// romper los scripts existentes; los textos nuevos usan claves <c>js.*</c> con <c>RA.i18n.t</c>.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> MapaLegado = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "sinConexion", "Rig_SinConexion" },
        { "decodificaciones", "Panel_Decodificaciones" },
        { "transmision", "Panel_Transmision" },
        { "textoLibre", "TX_TextoLibre" },
        { "qsoEnCurso", "Panel_QsoEnCurso" },
        { "indicativo", "QSO_Indicativo" },
        { "logQso", "QSO_LogQso" },
        { "buscarIndicativo", "Logbook_BuscarIndicativo" },
        { "exportarAdif", "Logbook_ExportarAdif" },
        { "importarAdif", "Logbook_ImportarAdif" },
        { "arrastraAdif", "Logbook_ArrastraAdif" },
        { "todasBandas", "DxCluster_TodasBandas" },
        { "todosModos", "DxCluster_TodosModos" },
        { "desconectado", "DxCluster_Desconectado" },
        { "trabajados", "Dxcc_Trabajados" },
        { "confirmados", "Dxcc_Confirmados" },
        { "actualizar", "Prop_Actualizar" },
        { "sinDatos", "Prop_SinDatos" },
        { "cargando", "Prop_Cargando" },
        { "buena", "Prop_Buena" },
        { "regular", "Prop_Regular" },
        { "mala", "Prop_Mala" },
        { "cerrada", "Prop_Cerrada" },
        { "buscarReferencia", "Act_BuscarReferencia" },
        { "seleccionarContest", "Contest_Seleccionar" },
        { "iniciarContest", "Contest_Iniciar" },
        { "seleccionarSatelite", "Sat_Seleccionar" },
        { "seleccioneSatelite", "Sat_SeleccioneSatelite" },
        { "conectar", "Config_Conectar" },
        { "desconectar", "Config_Desconectar" },
        { "refrescar", "Config_Refrescar" },
        { "buscar", "Espectro_Buscar" }
    };

    private readonly RegistroIdiomas _registro;

    /// <summary>
    /// Crea el controlador.
    /// </summary>
    /// <param name="registro">Registro de idiomas.</param>
    public IdiomaController(RegistroIdiomas registro)
    {
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
    }

    /// <summary>
    /// Diccionario de textos de los scripts en JSON.
    /// </summary>
    /// <param name="cultura">Codigo de idioma.</param>
    /// <returns>JSON, 304 o 404.</returns>
    [HttpGet("/i18n/{cultura}.json")]
    public IActionResult DiccionarioJson(string cultura)
    {
        return Servir(cultura, comoScript: false);
    }

    /// <summary>
    /// Diccionario como script que asigna <c>window.RA_I18N</c> (carga sincrona antes de los demas scripts).
    /// </summary>
    /// <param name="cultura">Codigo de idioma.</param>
    /// <returns>JavaScript, 304 o 404.</returns>
    [HttpGet("/i18n/{cultura}.js")]
    public IActionResult DiccionarioScript(string cultura)
    {
        return Servir(cultura, comoScript: true);
    }

    /// <summary>
    /// Script <c>ra-i18n.js</c> (<c>RA.i18n.t</c>, plurales y formatos).
    /// </summary>
    /// <returns>JavaScript o 304.</returns>
    [HttpGet("/i18n/ra-i18n.js")]
    public IActionResult ScriptI18n()
    {
        return ServirContenido(RecursosIdiomas.ScriptI18n, "text/javascript", RecursosIdiomas.VersionScriptI18n);
    }

    private IActionResult Servir(string cultura, bool comoScript)
    {
        if (string.IsNullOrWhiteSpace(cultura) || _registro.Todos.All(i => i.Codigo != cultura.ToLowerInvariant()))
        {
            return NotFound(new { mensaje = "Idioma no disponible" });
        }

        DiccionarioConstruido diccionario = DiccionarioJs.Construir(_recursos, _registro, cultura, _versionAplicacion, MapaLegado);
        return comoScript
            ? ServirContenido(DiccionarioJs.EnvolverComoScript(diccionario.Json), "text/javascript", diccionario.Version)
            : ServirContenido(diccionario.Json, "application/json", diccionario.Version);
    }

    private IActionResult ServirContenido(string contenido, string tipo, string version)
    {
        string etag = $"\"{version}\"";
        Response.Headers.ETag = etag;
        Response.Headers.CacheControl = "no-cache";

        if (Request.Headers.IfNoneMatch.ToString() == etag)
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        return Content(contenido, tipo + "; charset=utf-8");
    }
}
