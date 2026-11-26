using System.Reflection;
using System.Resources;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Web.Resources;
using RadioAficionado.Web.Servicios;
using RadioAficionado.Web.Servicios.Idiomas;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Idioma de la Web: cambio de idioma (cookie y, con sesion, perfil) y diccionario de textos de los scripts.
/// Contrato de errores del diccionario: 404 "Idioma no disponible" si el idioma no existe; 304 si la version
/// vigente ya la tiene el cliente.
/// </summary>
public sealed class IdiomaController : Controller
{
    private static readonly ResourceManager _recursos = new(typeof(RecursoWeb));
    private static readonly string _versionAplicacion =
        typeof(IdiomaController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0";

    private readonly RegistroIdiomas _registro;
    private readonly IRepositorioPreferenciasUi _repositorioPreferencias;
    private readonly ILogger<IdiomaController> _logger;

    /// <summary>
    /// Crea el controlador.
    /// </summary>
    /// <param name="registro">Registro de idiomas.</param>
    /// <param name="repositorioPreferencias">Preferencias del usuario (<c>preferencias_ui</c>).</param>
    /// <param name="logger">Logger.</param>
    public IdiomaController(RegistroIdiomas registro, IRepositorioPreferenciasUi repositorioPreferencias, ILogger<IdiomaController> logger)
    {
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _repositorioPreferencias = repositorioPreferencias ?? throw new ArgumentNullException(nameof(repositorioPreferencias));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Establece el idioma elegido: escribe la cookie y, si hay sesion, lo guarda en el perfil. Un idioma no
    /// registrado se sustituye por espanol. Redirige a una URL local (nunca a un sitio externo).
    /// </summary>
    /// <param name="codigo">Idioma elegido.</param>
    /// <param name="urlRetorno">URL local a la que volver.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Redireccion.</returns>
    [HttpPost("/idioma/establecer")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Establecer(string? codigo, string? urlRetorno, CancellationToken ct)
    {
        string elegido = _registro.Resolver(codigo);
        CookieIdioma.Escribir(Response, elegido, Request.IsHttps);

        string? usuarioId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (usuarioId is not null)
        {
            try
            {
                string? actual = await _repositorioPreferencias.ObtenerJsonAsync(usuarioId, ct);
                await _repositorioPreferencias.GuardarJsonAsync(usuarioId, PreferenciaIdioma.Fusionar(actual, elegido), ct);
            }
            catch (Exception ex)
            {
                // El idioma sigue funcionando por cookie (Art. 19).
                _logger.LogWarning(ex, "No se pudo guardar el idioma en el perfil ({CorrelationId}).", HttpContext.TraceIdentifier);
            }
        }

        if (!string.IsNullOrWhiteSpace(urlRetorno) && Url.IsLocalUrl(urlRetorno))
        {
            return LocalRedirect(urlRetorno);
        }

        return LocalRedirect("/");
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
    /// Diccionario de textos de los scripts como script que asigna <c>window.RA_I18N</c> (carga sincrona).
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

        DiccionarioConstruido diccionario = DiccionarioJs.Construir(_recursos, _registro, cultura, _versionAplicacion);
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
