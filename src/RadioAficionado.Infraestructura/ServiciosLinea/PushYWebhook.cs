using System.Collections.Concurrent;
using System.Net.Http.Json;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Infraestructura.ServiciosLinea;

/// <summary>
/// Proveedor push simulado (pruebas, demo y desarrollo): guarda lo que se enviaria y no sale a ninguna red.
/// El envio real a Google y Apple requiere credenciales de servidor que no estan en el repositorio (ver PENDIENTES.md).
/// </summary>
public sealed class ProveedorPushSimulado : IProveedorPush
{
    private readonly ConcurrentQueue<(string Plataforma, string Token, NotificacionPush Notificacion)> _enviados = new();

    /// <summary>Si es false, el proveedor se comporta como no configurado.</summary>
    public bool Habilitado { get; set; } = true;

    /// <inheritdoc />
    public bool Configurado => Habilitado;

    /// <summary>Notificaciones que se habrian enviado.</summary>
    public IReadOnlyList<(string Plataforma, string Token, NotificacionPush Notificacion)> Enviados => _enviados.ToList();

    /// <inheritdoc />
    public Task<bool> EnviarAsync(string plataforma, string tokenPush, NotificacionPush notificacion, CancellationToken ct = default)
    {
        if (!Habilitado || string.IsNullOrWhiteSpace(tokenPush) || notificacion is null)
        {
            return Task.FromResult(false);
        }

        _enviados.Enqueue((plataforma, tokenPush, notificacion));
        return Task.FromResult(true);
    }
}

/// <summary>
/// Canal webhook: sale directamente del Servicio hacia la direccion elegida por el usuario (guardada cifrada, nunca en la Web).
/// Respeta ritmo, tope, circuito, modo sin conexion y demo; en modo de contenido minimo solo envia un aviso generico.
/// </summary>
public sealed class NotificadorWebhook : INotificador
{
    private readonly HttpClient _http;
    private readonly IAlmacenCredenciales _almacen;
    private readonly EjecutorFuente _ejecutor;

    /// <summary>Crea el notificador. El HttpClient debe registrarse SIN registradores de peticiones (la direccion puede llevar un token).</summary>
    /// <param name="http">Cliente HTTP.</param>
    /// <param name="almacen">Almacen cifrado.</param>
    /// <param name="ejecutor">Ejecutor con guardas.</param>
    public NotificadorWebhook(HttpClient http, IAlmacenCredenciales almacen, EjecutorFuente ejecutor)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _ejecutor = ejecutor ?? throw new ArgumentNullException(nameof(ejecutor));
        AyudaHttp.Preparar(_http, 8);
    }

    /// <inheritdoc />
    public CanalAlerta Canal => CanalAlerta.Webhook;

    /// <summary>Valida la direccion del webhook: http o https absoluta, sin usuario ni fragmento.</summary>
    /// <param name="url">Direccion.</param>
    /// <returns>Uri o nulo.</returns>
    public static Uri? Validar(string? url)
    {
        // IsNullOrEmpty intencionado: UserInfo vacio es el unico caso valido; un valor con espacios debe rechazarse.
        return Uri.TryCreate(url?.Trim(), UriKind.Absolute, out Uri? u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) && string.IsNullOrEmpty(u.UserInfo) && string.IsNullOrEmpty(u.Fragment) ? u : null;
    }

    /// <summary>Construye el cuerpo segun el modo de contenido.</summary>
    /// <param name="evento">Evento.</param>
    /// <param name="contenidoMinimo">true para un aviso generico.</param>
    /// <returns>Objeto serializable.</returns>
    public static object Construir(EventoNotificacion evento, bool contenidoMinimo)
    {
        ArgumentNullException.ThrowIfNull(evento);
        return contenidoMinimo
            ? new { titulo = NotificadorMovil.TituloGenerico, hora = evento.Hora }
            : new { titulo = evento.Titulo, mensaje = evento.Mensaje, indicativo = evento.Indicativo, frecuenciaHz = evento.FrecuenciaHz, hora = evento.Hora };
    }

    /// <inheritdoc />
    public async Task<bool> NotificarAsync(EventoNotificacion evento, bool contenidoMinimo, CancellationToken ct = default)
    {
        string? url = await _almacen.ObtenerAsync(ServicioExterno.Webhook, GestorCredencialesServiciosLinea.CuentaWebhook, GestorCredencialesServiciosLinea.NombreUrlWebhook, ct).ConfigureAwait(false);
        Uri? destino = Validar(url);
        if (destino is null)
        {
            return false;
        }

        object cuerpo = Construir(evento, contenidoMinimo);
        RespuestaFuente<string> r = await _ejecutor.EjecutarAsync(FuenteServicioLinea.Webhook, async token =>
        {
            try
            {
                using HttpResponseMessage resp = await _http.PostAsJsonAsync(destino, cuerpo, token).ConfigureAwait(false);
                return resp.IsSuccessStatusCode
                    ? new RespuestaFuente<string>(ResultadoFuente.Ok, "ok", null, resp.Headers.Date)
                    : RespuestaFuente<string>.Sin((int)resp.StatusCode == 429 ? ResultadoFuente.Limitado : ResultadoFuente.SinRespuesta, "estado_http", resp.Headers.RetryAfter?.Delta);
            }
            catch (HttpRequestException)
            {
                return RespuestaFuente<string>.Sin(ResultadoFuente.SinRespuesta, "sin_conexion");
            }
        }, ct).ConfigureAwait(false);
        return r.Resultado == ResultadoFuente.Ok;
    }
}
