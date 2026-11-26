using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Web.ViewComponents;

/// <summary>
/// Bloque "Confirmaciones del contacto" del detalle del logbook privado: muestra el estado que la app de casa sincronizó (Fase 7 del PRP).
/// </summary>
/// <remarks>
/// Degradación elegante (Art. 19): mientras la tabla <c>registros_confirmacion</c> no exista en PostgreSQL (migración preparada pero no
/// aplicada) o falle la consulta, el bloque se omite y el resto del detalle sigue funcionando. El contacto ya fue comprobado como propio
/// por el controlador.
/// </remarks>
public sealed class EstadoConfirmacionesViewComponent : ViewComponent
{
    private static readonly ServicioExterno[] _orden =
    {
        ServicioExterno.LoTW, ServicioExterno.EQsl, ServicioExterno.ClubLog, ServicioExterno.QslPapel
    };

    private readonly IRepositorioConfirmaciones _repositorio;
    private readonly ILogger<EstadoConfirmacionesViewComponent> _logger;

    /// <summary>
    /// Crea el componente.
    /// </summary>
    /// <param name="repositorio">Repositorio de estados de confirmación.</param>
    /// <param name="logger">Registro.</param>
    public EstadoConfirmacionesViewComponent(IRepositorioConfirmaciones repositorio, ILogger<EstadoConfirmacionesViewComponent> logger)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Carga los estados del contacto y los ordena por servicio.
    /// </summary>
    /// <param name="qsoId">Contacto (ya verificado como propio).</param>
    /// <returns>Vista con los estados, o contenido vacío si la consulta falla.</returns>
    public async Task<IViewComponentResult> InvokeAsync(Guid qsoId)
    {
        try
        {
            IReadOnlyList<RegistroConfirmacion> registros = await _repositorio.ObtenerPorQsoAsync(qsoId, HttpContext.RequestAborted);
            IReadOnlyList<RegistroConfirmacion> ordenados = registros
                .Where(r => Array.IndexOf(_orden, r.Servicio) >= 0)
                .OrderBy(r => Array.IndexOf(_orden, r.Servicio))
                .ToList();
            return View(ordenados);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo leer el estado de confirmaciones del contacto {QsoId}.", qsoId);
            return Content(string.Empty);
        }
    }
}
