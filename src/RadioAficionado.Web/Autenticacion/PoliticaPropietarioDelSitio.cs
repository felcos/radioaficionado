using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace RadioAficionado.Web.Autenticacion;

/// <summary>
/// Nombre de la politica que limita las operaciones de escritura de la API de QSO al propietario del sitio.
/// </summary>
public static class PoliticasWeb
{
    /// <summary>Politica "propietario del sitio": solo las cuentas listadas en <c>Sitio:Propietarios</c>.</summary>
    public const string PropietarioDelSitio = "PropietarioDelSitio";

    /// <summary>Clave de configuracion con la lista de propietarios (nombres de usuario/indicativos o identificadores).</summary>
    public const string ClaveConfiguracionPropietarios = "Sitio:Propietarios";

    /// <summary>
    /// Registra la politica <see cref="PropietarioDelSitio"/> y su manejador. Por defecto la lista de propietarios esta vacia:
    /// ningun usuario registrado (con cookie o con clave de API) puede escribir en el log global.
    /// </summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarPoliticaPropietarioDelSitio(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        servicios.AddSingleton<IAuthorizationHandler, ManejadorPropietarioDelSitio>();
        servicios.AddAuthorizationBuilder()
            .AddPolicy(PropietarioDelSitio, politica => politica
                .AddAuthenticationSchemes(ApiKeyAuthenticationHandler.NombreEsquema, IdentityConstants.ApplicationScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new RequisitoPropietarioDelSitio()));
        return servicios;
    }
}

/// <summary>Requisito: el usuario autenticado es propietario del sitio segun la configuracion.</summary>
public sealed class RequisitoPropietarioDelSitio : IAuthorizationRequirement
{
}

/// <summary>
/// Manejador del requisito de propietario del sitio. Compara SOLO el identificador del usuario (<c>NameIdentifier</c>, inmutable) con
/// <c>Sitio:Propietarios</c> (sin distinguir mayusculas). El nombre de usuario NO se usa: es editable y se registra sin verificar, asi que
/// compararlo permitiria a cualquiera tomar el panel de administracion (auditoria 2026-11-27, H1). Con la lista vacia o ausente, deniega siempre.
/// </summary>
public sealed class ManejadorPropietarioDelSitio : AuthorizationHandler<RequisitoPropietarioDelSitio>
{
    private readonly IConfiguration _configuracion;

    /// <summary>Crea el manejador.</summary>
    /// <param name="configuracion">Configuracion de la aplicacion.</param>
    public ManejadorPropietarioDelSitio(IConfiguration configuracion)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <inheritdoc />
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext contexto, RequisitoPropietarioDelSitio requisito)
    {
        string[] propietarios = _configuracion.GetSection(PoliticasWeb.ClaveConfiguracionPropietarios).Get<string[]>() ?? Array.Empty<string>();
        if (propietarios.Length == 0 || contexto.User.Identity?.IsAuthenticated != true)
        {
            return Task.CompletedTask;
        }

        string? id = contexto.User.FindFirstValue(ClaimTypes.NameIdentifier);
        foreach (string propietario in propietarios)
        {
            if (string.IsNullOrWhiteSpace(propietario))
            {
                continue;
            }

            if (string.Equals(propietario, id, StringComparison.OrdinalIgnoreCase))
            {
                contexto.Succeed(requisito);
                break;
            }
        }

        return Task.CompletedTask;
    }
}
