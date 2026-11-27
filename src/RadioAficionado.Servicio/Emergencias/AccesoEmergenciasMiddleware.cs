using System.Net;
using Microsoft.AspNetCore.Http;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Infraestructura.Emergencias;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Emergencias;

/// <summary>
/// Acceso a emergencias desde otros dispositivos de la red local. Va ANTES de la proteccion local. Reglas:
/// <list type="bullet">
/// <item>Una peticion del propio equipo (conexion de loopback y sin cabeceras de reenvio) pasa sin cambios.</item>
/// <item>Desde la red, con el acceso desactivado (por defecto), TODAS las rutas responden 403 «Acceso desde la red desactivado» (M3).</item>
/// <item>Desde la red, con el acceso activado, solo se admite una lista CERRADA de rutas de emergencias (pagina, API, hub, estaticos de solo lectura) y solo con la
/// sesion de un dispositivo autorizado por PIN. Cualquier otra ruta (control del radio, PTT, configuracion, buzon de Winlink...) responde 403 y se registra.</item>
/// </list>
/// El token de sesion va en una cookie HttpOnly con SameSite estricto; en los metodos que modifican se exige ademas que el origen coincida con el host.
/// </summary>
public sealed class AccesoEmergenciasMiddleware
{
    /// <summary>Nombre de la cookie con el token de sesion del dispositivo.</summary>
    public const string NombreCookie = "ra_emg";

    /// <summary>Clave de <c>HttpContext.Items</c> con el identificador del dispositivo autenticado.</summary>
    public const string ItemDispositivo = "emergencias.dispositivo";

    /// <summary>Clave de <c>HttpContext.Items</c> que indica a la proteccion local que esta peticion ya la valido este middleware.</summary>
    public const string ItemValidada = "emergencias.acceso.validado";

    private static readonly string[] _estaticos = ["/css/", "/js/", "/lib/", "/temas/", "/i18n/", "/img/", "/fonts/"];
    private static readonly string[] _rutasAcceso = ["/api/emergencias/acceso/entrar"];

    private readonly RequestDelegate _siguiente;
    private readonly IServiceProvider _servicios;
    private readonly ILogger<AccesoEmergenciasMiddleware> _logger;
    private IConfiguracionEmergencias? _configuracion;
    private GestorPinDispositivos? _gestor;
    private bool _resuelto;

    /// <summary>Crea el middleware. Las dependencias del modulo se resuelven al primer uso desde la red: si el modulo no esta registrado (degradacion elegante), el acceso desde la red queda cerrado y el resto de la aplicacion no cambia.</summary>
    /// <param name="siguiente">Siguiente paso.</param>
    /// <param name="servicios">Proveedor de servicios.</param>
    /// <param name="logger">Registro.</param>
    public AccesoEmergenciasMiddleware(RequestDelegate siguiente, IServiceProvider servicios, ILogger<AccesoEmergenciasMiddleware> logger)
    {
        _siguiente = siguiente ?? throw new ArgumentNullException(nameof(siguiente));
        _servicios = servicios ?? throw new ArgumentNullException(nameof(servicios));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private bool Resolver()
    {
        if (!_resuelto)
        {
            try
            {
                _configuracion = _servicios.GetService<IConfiguracionEmergencias>();
                _gestor = _configuracion is null ? null : _servicios.GetService<GestorPinDispositivos>();
            }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
            {
                _configuracion = null;
                _gestor = null;
            }

            _resuelto = true;
        }

        return _configuracion is not null && _gestor is not null;
    }

    /// <summary>True si la peticion viene del propio equipo (loopback y sin cabeceras de reenvio).</summary>
    /// <param name="contexto">Contexto.</param>
    /// <returns>True si es local.</returns>
    public static bool EsLocal(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        IPAddress? origen = contexto.Connection.RemoteIpAddress;
        bool reenviada = contexto.Request.Headers.ContainsKey("X-Forwarded-For") || contexto.Request.Headers.ContainsKey("Forwarded") || contexto.Request.Headers.ContainsKey("X-Real-IP");
        return (origen is null || IPAddress.IsLoopback(origen)) && !reenviada;
    }

    /// <summary>True si la ruta es una de la lista cerrada de emergencias (pagina, API o hub), sin contar los estaticos.</summary>
    /// <param name="ruta">Ruta de la peticion.</param>
    /// <returns>True si es de emergencias.</returns>
    public static bool EsRutaDeEmergencias(PathString ruta)
    {
        string texto = (ruta.Value ?? string.Empty).ToLowerInvariant();
        if (texto.StartsWith("/api/emergencias/", StringComparison.Ordinal) || texto == "/api/emergencias" || texto.StartsWith("/hubs/emergencias", StringComparison.Ordinal))
        {
            return true;
        }

        string[] segmentos = texto.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return (segmentos.Length >= 1 && segmentos[0] == "emergencias") || (segmentos.Length >= 2 && EsCultura(segmentos[0]) && segmentos[1] == "emergencias");
    }

    /// <summary>Un prefijo de cultura son 2 o 3 letras con una region opcional (<c>es</c>, <c>en</c>, <c>pt-br</c>): asi <c>/Correo/Emergencias</c> no cuenta como ruta de emergencias.</summary>
    private static bool EsCultura(string segmento)
    {
        string[] partes = segmento.Split('-');
        return partes.Length <= 2
            && partes[0].Length is 2 or 3 && partes[0].All(char.IsAsciiLetter)
            && (partes.Length == 1 || (partes[1].Length is >= 2 and <= 8 && partes[1].All(char.IsAsciiLetterOrDigit)));
    }

    private static bool EsEstatico(HttpContext contexto)
    {
        if (!HttpMethods.IsGet(contexto.Request.Method) && !HttpMethods.IsHead(contexto.Request.Method))
        {
            return false;
        }

        string ruta = (contexto.Request.Path.Value ?? string.Empty).ToLowerInvariant();
        return !ruta.Contains("..", StringComparison.Ordinal) && _estaticos.Any(p => ruta.StartsWith(p, StringComparison.Ordinal));
    }

    /// <summary>Aplica las reglas de acceso.</summary>
    /// <param name="contexto">Contexto HTTP.</param>
    /// <returns>Tarea.</returns>
    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (EsLocal(contexto))
        {
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        bool deEmergencias = EsRutaDeEmergencias(contexto.Request.Path);
        if (!Resolver() || !_configuracion!.Actual.AccesoRedLocalActivo)
        {
            // M3 (auditoria 2026-11-26): con el acceso por red desactivado un cliente remoto no obtiene NADA, tampoco las rutas ajenas a
            // emergencias: no se confia en Host ni en Sec-Fetch-Site, que un cliente que no es navegador controla.
            if (!deEmergencias)
            {
                _logger.LogWarning("Peticion remota rechazada con el acceso por red desactivado: {Ruta}", RegistroAuditoriaRemota.Limpiar(contexto.Request.Path.Value ?? string.Empty, 80));
            }

            await Rechazar(contexto, StatusCodes.Status403Forbidden, "acceso_red_desactivado", "Acceso desde la red desactivado").ConfigureAwait(false);
            return;
        }

        string ruta = contexto.Request.Path.Value ?? string.Empty;
        if (_rutasAcceso.Contains(ruta.ToLowerInvariant()) && HttpMethods.IsPost(contexto.Request.Method))
        {
            contexto.Items[ItemValidada] = true;
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        if (!deEmergencias && !EsEstatico(contexto))
        {
            _logger.LogWarning("Acceso desde la red a una ruta ajena a emergencias rechazado: {Ruta}", RegistroAuditoriaRemota.Limpiar(ruta, 80));
            await Rechazar(contexto, StatusCodes.Status403Forbidden, "ruta_no_permitida", "Ruta no permitida").ConfigureAwait(false);
            return;
        }

        if (EsEstatico(contexto))
        {
            contexto.Items[ItemValidada] = true;
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        string? token = contexto.Request.Cookies[NombreCookie];
        Guid? dispositivo = await _gestor!.ValidarTokenAsync(token, contexto.RequestAborted, contexto.Connection.RemoteIpAddress?.ToString() ?? "local").ConfigureAwait(false);
        if (dispositivo is null)
        {
            bool esPagina = !ruta.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) && !ruta.StartsWith("/hubs/", StringComparison.OrdinalIgnoreCase);
            if (esPagina && HttpMethods.IsGet(contexto.Request.Method))
            {
                // La pagina se sirve para poder mostrar el formulario del PIN; sus datos siguen exigiendo la sesion.
                contexto.Items[ItemValidada] = true;
                await _siguiente(contexto).ConfigureAwait(false);
                return;
            }

            await Rechazar(contexto, StatusCodes.Status401Unauthorized, "pin_invalido", "PIN no valido o caducado").ConfigureAwait(false);
            return;
        }

        bool modifica = !HttpMethods.IsGet(contexto.Request.Method) && !HttpMethods.IsHead(contexto.Request.Method) && !HttpMethods.IsOptions(contexto.Request.Method);
        string? origen = contexto.Request.Headers.Origin.ToString();
        if (modifica && !string.IsNullOrWhiteSpace(origen) && !ProteccionLocalCoincide(origen, contexto.Request))
        {
            await Rechazar(contexto, StatusCodes.Status403Forbidden, "origen_no_permitido", "Origen no permitido").ConfigureAwait(false);
            return;
        }

        contexto.Items[ItemDispositivo] = dispositivo.Value;
        contexto.Items[ItemValidada] = true;
        await _siguiente(contexto).ConfigureAwait(false);
    }

    private static bool ProteccionLocalCoincide(string origen, HttpRequest peticion) => Seguridad.ProteccionLocalMiddleware.OrigenCoincide(origen, peticion);

    private static async Task Rechazar(HttpContext contexto, int codigo, string clave, string mensaje)
    {
        contexto.Response.StatusCode = codigo;
        contexto.Response.ContentType = "application/json; charset=utf-8";
        await contexto.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new { mensaje, codigoMensaje = clave })).ConfigureAwait(false);
    }
}
