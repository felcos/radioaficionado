using Microsoft.AspNetCore.Http;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Servicio.Plataforma;

/// <summary>
/// Exige una credencial local con permisos a todo programa externo que use la interfaz <c>/api/*</c> del Servicio y protege las escrituras frente a
/// paginas web ajenas.
/// </summary>
/// <remarks>
/// <para><b>Reglas (en este orden):</b> (1) modo <c>apagado</c> deja pasar; (2) una credencial valida con el permiso que exige
/// <see cref="PoliticaPermisosApi"/> pasa; una credencial presentada pero invalida es 401 y sin el permiso es 403; (3) sin credencial, la propia interfaz del
/// navegador pasa (cabecera <c>Sec-Fetch-Site: same-origin</c>, que las paginas no pueden falsificar; las escrituras exigen exactamente ese valor) y una
/// peticion marcada <c>same-site</c> o <c>cross-site</c> es 403; (4) cualquier otra (programas sin credencial) es 401, o solo se anota en modo
/// <c>avisar</c>.</para>
/// <para><b>Limite:</b> un programa hostil ya instalado en el mismo equipo puede imitar las cabeceras de un navegador; la defensa es del sistema operativo
/// (ver ADR). Lo que SI cubre es el navegador del usuario con paginas de terceros y los programas legitimos, que deben identificarse.</para>
/// <para>Las respuestas no revelan el motivo exacto del rechazo (credencial ausente, caducada o revocada: mismo 401). Los puntos de acceso fuera de
/// <c>/api/</c> (paginas, SignalR y <c>/health</c>) no pasan por aqui; los hubs ya los protege <see cref="Seguridad.ProteccionLocalMiddleware"/> por origen.</para>
/// </remarks>
public sealed class CredencialLocalMiddleware
{
    /// <summary>Clave de configuracion que fuerza el modo (<c>exigir</c>, <c>avisar</c> o <c>apagado</c>); tiene prioridad sobre los ajustes del usuario.</summary>
    public const string ClaveModo = "Seguridad:CredencialLocal:Modo";

    /// <summary>Cabecera alternativa para la credencial (ademas de <c>Authorization: Bearer</c>).</summary>
    public const string CabeceraCredencial = "X-Credencial-Local";

    private readonly RequestDelegate _siguiente;
    private readonly IAlmacenCredencialesLocales _almacen;
    private readonly ServicioAjustesPlataforma _ajustes;
    private readonly string? _modoForzado;
    private readonly ILogger<CredencialLocalMiddleware> _logger;

    /// <summary>Crea el middleware.</summary>
    /// <param name="siguiente">Siguiente paso.</param>
    /// <param name="almacen">Almacen de credenciales locales.</param>
    /// <param name="ajustes">Ajustes de la plataforma.</param>
    /// <param name="configuracion">Configuracion (modo forzado).</param>
    /// <param name="entorno">Entorno: en <c>Testing</c> y sin modo forzado se apaga, para no depender de la carpeta de datos real.</param>
    /// <param name="logger">Registro.</param>
    public CredencialLocalMiddleware(
        RequestDelegate siguiente,
        IAlmacenCredencialesLocales almacen,
        ServicioAjustesPlataforma ajustes,
        IConfiguration configuracion,
        IHostEnvironment entorno,
        ILogger<CredencialLocalMiddleware> logger)
    {
        _siguiente = siguiente ?? throw new ArgumentNullException(nameof(siguiente));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        string? forzado = configuracion?[ClaveModo];
        _modoForzado = !string.IsNullOrWhiteSpace(forzado)
            ? forzado.Trim().ToLowerInvariant()
            : (entorno is not null && string.Equals(entorno.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase) ? "apagado" : null);
    }

    /// <summary>Aplica las reglas a una peticion.</summary>
    /// <param name="contexto">Contexto HTTP.</param>
    /// <returns>Tarea.</returns>
    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (!contexto.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        // Acceso a emergencias desde la red local: ya lo valido el PIN del dispositivo (lista cerrada de rutas) en AccesoEmergenciasMiddleware.
        if (contexto.Items.TryGetValue(RadioAficionado.Servicio.Emergencias.AccesoEmergenciasMiddleware.ItemValidada, out object? validada) && validada is true)
        {
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        string modo = _modoForzado ?? _ajustes.Obtener().Seguridad.CredencialExterna;
        if (modo == "apagado")
        {
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        string metodo = contexto.Request.Method;
        string ruta = contexto.Request.Path.Value ?? string.Empty;
        string requerido = PoliticaPermisosApi.Requerido(metodo, ruta);
        string? credencial = LeerCredencial(contexto.Request);
        EstadoCredencial estado = _almacen.Validar(credencial, requerido);
        if (estado == EstadoCredencial.Valida)
        {
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        if (estado == EstadoCredencial.Invalida)
        {
            await RechazarAsync(contexto, StatusCodes.Status401Unauthorized, "No autorizado", modo, "credencial invalida", ruta).ConfigureAwait(false);
            return;
        }

        if (estado == EstadoCredencial.SinPermiso)
        {
            await RechazarAsync(contexto, StatusCodes.Status403Forbidden, "Permiso insuficiente", modo, "sin permiso " + requerido, ruta).ConfigureAwait(false);
            return;
        }

        // Sin credencial: la propia interfaz del navegador o un programa externo.
        string sitio = contexto.Request.Headers["Sec-Fetch-Site"].ToString();
        bool escritura = !(HttpMethods.IsGet(metodo) || HttpMethods.IsHead(metodo) || HttpMethods.IsOptions(metodo));
        if (string.Equals(sitio, "same-origin", StringComparison.OrdinalIgnoreCase)
            || (!escritura && string.Equals(sitio, "none", StringComparison.OrdinalIgnoreCase)))
        {
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        if (string.Equals(sitio, "same-site", StringComparison.OrdinalIgnoreCase) || string.Equals(sitio, "cross-site", StringComparison.OrdinalIgnoreCase) || (sitio == "none" && escritura))
        {
            await RechazarAsync(contexto, StatusCodes.Status403Forbidden, "Permiso insuficiente", modo, "origen " + sitio, ruta).ConfigureAwait(false);
            return;
        }

        // Navegadores antiguos sin Sec-Fetch-Site: la validacion de Origin ya la hizo ProteccionLocalMiddleware; si hay Origin, es la propia interfaz.
        if (string.IsNullOrEmpty(sitio) && !string.IsNullOrWhiteSpace(contexto.Request.Headers.Origin.ToString()))
        {
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        await RechazarAsync(contexto, StatusCodes.Status401Unauthorized, "No autorizado", modo, "sin credencial", ruta).ConfigureAwait(false);
    }

    private static string? LeerCredencial(HttpRequest peticion)
    {
        string auth = peticion.Headers.Authorization.ToString();
        if (!string.IsNullOrWhiteSpace(auth))
        {
            return auth;
        }

        string cabecera = peticion.Headers[CabeceraCredencial].ToString();
        return string.IsNullOrWhiteSpace(cabecera) ? null : cabecera;
    }

    private async Task RechazarAsync(HttpContext contexto, int codigo, string texto, string modo, string motivo, string ruta)
    {
        // El motivo exacto solo va al registro (con la ruta saneada de saltos de linea), nunca al cliente.
        _logger.LogWarning("API local: {Motivo} en {Metodo} {Ruta} (modo {Modo}).", motivo, contexto.Request.Method, ruta.ReplaceLineEndings(" "), modo);
        if (modo == "avisar")
        {
            await _siguiente(contexto).ConfigureAwait(false);
            return;
        }

        contexto.Response.StatusCode = codigo;
        contexto.Response.ContentType = "application/json; charset=utf-8";
        await contexto.Response.WriteAsync("{\"error\":\"" + (codigo == StatusCodes.Status401Unauthorized ? "no_autorizado" : "permiso_insuficiente") + "\",\"mensaje\":\"" + texto + "\"}").ConfigureAwait(false);
    }
}
