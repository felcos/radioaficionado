using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Servicios.Mensajeria;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Protege el panel: solo el propietario del sitio pasa. Todos los demas (anonimos incluidos) reciben un 404 uniforme.</summary>
public sealed class FiltroAccesoAdminAttribute : TypeFilterAttribute
{
    /// <summary>Crea el atributo.</summary>
    public FiltroAccesoAdminAttribute() : base(typeof(FiltroAccesoAdmin))
    {
    }
}

/// <summary>Filtro de autorizacion del panel con limite de intentos y registro de accesos denegados.</summary>
public sealed class FiltroAccesoAdmin(
    IAuthorizationService autorizacion,
    ILimitadorEnviosCorreo limitador,
    RegistroPanelAdmin registro,
    ILogger<FiltroAccesoAdmin> logger) : IAsyncAuthorizationFilter
{
    /// <summary>Intentos denegados permitidos por IP en la ventana.</summary>
    public const int MaximoDenegadosPorIp = 10;

    /// <summary>Ventana del limite.</summary>
    public static readonly TimeSpan Ventana = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public async Task OnAuthorizationAsync(AuthorizationFilterContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        AuthorizationResult resultado = await autorizacion.AuthorizeAsync(contexto.HttpContext.User, PoliticasWeb.PropietarioDelSitio);
        if (resultado.Succeeded)
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return;
        }

        string ip = contexto.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
        string usuario = contexto.HttpContext.User.Identity?.Name ?? string.Empty;
        string ruta = contexto.HttpContext.Request.Path.Value ?? string.Empty;
        // M5 (auditoria 2026-11-27): el limite solo frena el registro de denegaciones; la respuesta es siempre el 404 uniforme
        // (un 429 delataria que /Admin existe: una ruta inexistente nunca lo devuelve).
        // M6 (revision 2026-11-27): pasado el limite por IP no se anotan mas denegaciones, asi un atacante no llena el registro ni el fichero.
        if (limitador.Permitir("admin:denegado:" + ip, MaximoDenegadosPorIp, Ventana))
        {
            registro.AnotarDenegado(ip, usuario, ruta);
            logger.LogWarning("Acceso denegado al panel de administracion: IP {Ip}, usuario {Usuario}, ruta {Ruta}.", ip, string.IsNullOrWhiteSpace(usuario) ? "anonimo" : usuario, ruta);
        }

        contexto.Result = new NotFoundResult();
    }
}
