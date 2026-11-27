using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Pagina de invitado del SDR compartido: el invitado, con su sesion de Identity, escucha el receptor de otro usuario por
/// <c>/hubs/relay-sdr</c>. SOLO ESCUCHA: la pagina no tiene PTT, no envia ordenes de transmision y no toca hardware (la web solo enruta, ADR-007).
/// </summary>
/// <remarks>
/// Contrato de errores: 302 a inicio de sesion si no hay sesion. La pagina no valida la invitacion (la valida el Servicio de casa): muestra los
/// estados vacio, carga, error, caducada, revocada y no disponible. El token se pasa por <c>?token=</c> o por el fragmento <c>#token=</c> (el
/// fragmento no llega al servidor ni a los registros de acceso); el navegador lo retira de la barra de direcciones.
/// </remarks>
[Authorize]
public sealed partial class SdrController : Controller
{
    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex FormatoPropietario();

    /// <summary>Pagina de escucha de un invitado.</summary>
    /// <param name="propietario">Identificador de la estacion que comparte el receptor.</param>
    /// <param name="bajaTasa">True para unirse en baja tasa de datos.</param>
    /// <returns>Vista de la pagina de invitado.</returns>
    [HttpGet]
    public IActionResult Invitado(string? propietario, bool bajaTasa = false)
    {
        // La URL puede llevar un token: que nada la guarde en cache ni la reenvie como referer.
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";

        string? valido = !string.IsNullOrWhiteSpace(propietario) && FormatoPropietario().IsMatch(propietario) ? propietario : null;
        return View(new InvitadoSdrViewModel(valido, bajaTasa));
    }
}
