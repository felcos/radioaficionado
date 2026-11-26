using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Pagina "Mis dispositivos moviles" (sesion de navegador con cookie y antifalsificacion): lista los telefonos autorizados,
/// los revoca, cierra sesion en todos y confirma los dispositivos nuevos. No emite credenciales ni muestra datos secretos.
/// </summary>
[Authorize]
public sealed class DispositivosMovilController(IServicioDispositivosMovil _dispositivos) : Controller
{
    /// <summary>Lista los dispositivos del usuario.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Vista con los dispositivos.</returns>
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        IReadOnlyList<DispositivoMovil> lista = await _dispositivos.ListarAsync(UsuarioId(), ct);
        return View(lista);
    }

    /// <summary>Revoca un dispositivo del usuario.</summary>
    /// <param name="id">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Redireccion al listado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revocar(Guid id, CancellationToken ct)
    {
        bool? resultado = await _dispositivos.RevocarAsync(UsuarioId(), id, ct);
        TempData["Resultado"] = resultado switch { true => "revocado", null => "ajeno", _ => "no_encontrado" };
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Cierra la sesion en todos los dispositivos del usuario.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Redireccion al listado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevocarTodos(CancellationToken ct)
    {
        await _dispositivos.RevocarTodosAsync(UsuarioId(), ct);
        TempData["Resultado"] = "todos";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Marca como visto un dispositivo nuevo.</summary>
    /// <param name="id">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Redireccion al listado.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirmar(Guid id, CancellationToken ct)
    {
        bool existe = await _dispositivos.ConfirmarNuevoAsync(UsuarioId(), id, ct);
        TempData["Resultado"] = existe ? "confirmado" : "no_encontrado";
        return RedirectToAction(nameof(Index));
    }

    private string UsuarioId()
        => User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? throw new InvalidOperationException("No se pudo obtener el identificador del usuario.");
}
