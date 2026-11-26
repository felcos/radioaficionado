using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.Controllers;

namespace RadioAficionado.Servicio.Idiomas;

/// <summary>
/// Recuerda el idioma elegido por el usuario en la configuracion local (<c>IdiomaInterfaz</c>): si la pagina se pide
/// con prefijo de cultura y es distinto del guardado, lo guarda; si se pide sin prefijo (la raiz) y hay un idioma
/// guardado distinto del defecto, redirige a la ruta con ese prefijo. Nunca rompe la pagina: si la configuracion
/// no se puede leer o escribir se sigue con el idioma de la ruta (Art. 19).
/// </summary>
public sealed class FiltroIdiomaGuardado : IAsyncActionFilter
{
    private readonly IServicioConfiguracion _configuracion;
    private readonly RegistroIdiomas _registro;
    private readonly ILogger<FiltroIdiomaGuardado> _logger;

    /// <summary>
    /// Crea el filtro.
    /// </summary>
    /// <param name="configuracion">Configuracion local.</param>
    /// <param name="registro">Registro de idiomas.</param>
    /// <param name="logger">Logger.</param>
    public FiltroIdiomaGuardado(IServicioConfiguracion configuracion, RegistroIdiomas registro, ILogger<FiltroIdiomaGuardado> logger)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext contexto, ActionExecutionDelegate siguiente)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(siguiente);

        if (contexto.Controller is not OperacionController || !HttpMethods.IsGet(contexto.HttpContext.Request.Method))
        {
            await siguiente();
            return;
        }

        try
        {
            string primerSegmento = contexto.HttpContext.Request.Path.Value?.Trim('/').Split('/')[0] ?? string.Empty;
            bool conPrefijo = _registro.Todos.Any(i => i.Codigo == primerSegmento.ToLowerInvariant());
            ConfiguracionCompleta completa = await _configuracion.CargarAsync(contexto.HttpContext.RequestAborted);
            string guardado = _registro.Resolver(completa.General.IdiomaInterfaz);

            if (conPrefijo)
            {
                string pedido = primerSegmento.ToLowerInvariant();
                if (pedido != guardado)
                {
                    completa.General.IdiomaInterfaz = pedido;
                    await _configuracion.GuardarAsync(completa, contexto.HttpContext.RequestAborted);
                }
            }
            else if (guardado != _registro.CodigoPorDefecto)
            {
                contexto.Result = new RedirectToRouteResult("localizada", new
                {
                    cultura = guardado,
                    controller = contexto.RouteData.Values["controller"],
                    action = contexto.RouteData.Values["action"]
                });
                return;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No se pudo leer o guardar el idioma de la interfaz; se usa el de la ruta.");
        }

        await siguiente();
    }
}
