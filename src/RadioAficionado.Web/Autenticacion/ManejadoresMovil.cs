using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using RadioAficionado.Web.Servicios.Movil;

namespace RadioAficionado.Web.Autenticacion;

/// <summary>Nombres de los esquemas de autenticacion de la app movil.</summary>
public static class ManejadoresMovil
{
    /// <summary>Esquema Bearer (cabecera Authorization) con el token de acceso corto del dispositivo.</summary>
    public const string EsquemaBearer = "MovilBearer";

    /// <summary>Esquema del ticket de un solo uso para conectar con el hub.</summary>
    public const string EsquemaTicketHub = "TicketHub";

    /// <summary>Ruta del hub al que se aplica el ticket.</summary>
    public const string RutaHub = "/hubs/relay-rig";

    /// <summary>Esquemas que acepta el hub del relay: cookie de navegador o ticket del movil.</summary>
    public const string EsquemasHub = "Identity.Application," + EsquemaTicketHub;

    /// <summary>Esquemas que aceptan los endpoints del movil con sesion de navegador o Bearer.</summary>
    public const string EsquemasCookieOBearer = "Identity.Application," + EsquemaBearer;
}

/// <summary>
/// Autentica el token de acceso del movil (cabecera <c>Authorization: Bearer</c>): token protegido con Data Protection, caducidad y,
/// en cada peticion, vigencia del dispositivo (revocacion, caducidad, cambio de sello) con una cache de pocos segundos.
/// </summary>
public sealed class MovilBearerAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> opciones,
    ILoggerFactory fabricaLogger,
    UrlEncoder codificador,
    FormatoTokenMovil formato,
    ComprobadorVigenciaMovil vigencia,
    TimeProvider reloj)
    : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, fabricaLogger, codificador)
{
    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? cabecera = Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(cabecera) || !cabecera.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        string token = cabecera["Bearer ".Length..].Trim();
        AuthenticationTicket? ticket = token.Length > 4096 ? null : formato.Desproteger(token);
        if (ticket is null || ticket.Properties.ExpiresUtc is null || ticket.Properties.ExpiresUtc <= reloj.GetUtcNow())
        {
            return AuthenticateResult.Fail("No autorizado.");
        }

        string? usuarioId = ticket.Principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        Guid? dispositivo = ClaimsMovil.ObtenerDispositivo(ticket.Principal);
        if (string.IsNullOrWhiteSpace(usuarioId) || dispositivo is null
            || !await vigencia.EstaVigenteAsync(dispositivo.Value, usuarioId, ticket.Principal.FindFirst(ClaimsMovil.Sello)?.Value, Context.RequestAborted))
        {
            return AuthenticateResult.Fail("No autorizado.");
        }

        return AuthenticateResult.Success(new AuthenticationTicket(ticket.Principal, EsquemaNombre));
    }

    private string EsquemaNombre => Scheme.Name;
}

/// <summary>
/// Autentica la conexion al hub con un ticket de un solo uso (<c>?ticket=</c>), solo en la ruta del hub del relay. El ticket se
/// consume al usarlo y la identidad incluye el dispositivo.
/// </summary>
public sealed class TicketHubAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> opciones,
    ILoggerFactory fabricaLogger,
    UrlEncoder codificador,
    TicketsHub tickets,
    ComprobadorVigenciaMovil vigencia)
    : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, fabricaLogger, codificador)
{
    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Path.StartsWithSegments(ManejadoresMovil.RutaHub, StringComparison.OrdinalIgnoreCase)
            || !Request.Query.TryGetValue("ticket", out Microsoft.Extensions.Primitives.StringValues valor))
        {
            return AuthenticateResult.NoResult();
        }

        (string Usuario, string Nombre, Guid Dispositivo, string Sello)? datos = tickets.Consumir(valor.FirstOrDefault());
        if (datos is null || !await vigencia.EstaVigenteAsync(datos.Value.Dispositivo, datos.Value.Usuario, datos.Value.Sello, Context.RequestAborted))
        {
            Logger.LogWarning("Ticket de hub invalido, caducado o ya usado");
            return AuthenticateResult.Fail("No autorizado.");
        }

        List<Claim> claims =
        [
            new Claim(ClaimTypes.NameIdentifier, datos.Value.Usuario),
            new Claim(ClaimTypes.Name, datos.Value.Nombre),
            new Claim(ClaimsMovil.DispositivoId, datos.Value.Dispositivo.ToString()),
            new Claim(ClaimsMovil.Sello, datos.Value.Sello)
        ];
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name));
    }
}
