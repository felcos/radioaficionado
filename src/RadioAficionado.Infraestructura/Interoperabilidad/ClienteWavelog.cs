using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Infraestructura.Interoperabilidad;

/// <summary>
/// Cliente HTTP de la API de Wavelog o Cloudlog (<c>POST {instancia}/index.php/api/qso</c> con JSON
/// <c>{key, station_profile_id, type:"adif", string}</c>). Rutas y respuestas verificadas contra el codigo fuente de Wavelog
/// (<c>application/controllers/Api.php</c>): 201 creado, 400 "abort" con mensajes (los duplicados dicen "Duplicate for"),
/// 401 clave incorrecta, 403 sin permiso de escritura. La clave solo viaja en el cuerpo y nunca se escribe en los registros.
/// </summary>
public sealed class ClienteWavelog : IClienteWavelog
{
    /// <summary>Segundos de espera maxima de una peticion.</summary>
    public const int SegundosDeEspera = 30;

    private static readonly Regex _etiquetas = new("<[^>]*>", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly HttpClient _http;

    /// <summary>Crea el cliente. El HttpClient debe registrarse SIN registradores de peticiones (RemoveAllLoggers).</summary>
    /// <param name="http">Cliente HTTP.</param>
    public ClienteWavelog(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _http.Timeout = TimeSpan.FromSeconds(SegundosDeEspera);
    }

    /// <summary>Normaliza y valida la direccion de la instancia; null si no es valida.</summary>
    /// <param name="url">Direccion escrita por el usuario.</param>
    public static Uri? NormalizarDireccion(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        // IsNullOrEmpty intencionado: UserInfo vacio es el unico caso valido; un valor con espacios debe rechazarse.
        if ((uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            return null;
        }

        string ruta = uri.AbsolutePath.TrimEnd('/');
        if (ruta.EndsWith("/index.php", StringComparison.OrdinalIgnoreCase))
        {
            ruta = ruta[..^"/index.php".Length];
        }

        UriBuilder constructor = new(uri) { Path = ruta, Query = string.Empty, Fragment = string.Empty };
        return constructor.Uri;
    }

    /// <summary>Direccion apta para mostrarla (sin ruta de usuario ni parametros).</summary>
    /// <param name="url">Direccion guardada.</param>
    public static string Mostrar(string? url)
    {
        Uri? uri = NormalizarDireccion(url);
        return uri is null ? string.Empty : uri.GetLeftPart(UriPartial.Authority) + uri.AbsolutePath.TrimEnd('/');
    }

    /// <inheritdoc />
    public Task<ResultadoWavelog> ValidarAsync(string urlBase, string clave, string perfilEstacion, CancellationToken ct)
    {
        return EnviarAsync(urlBase, clave, perfilEstacion, "<call:5>TEST0<eor>", true, ct);
    }

    /// <inheritdoc />
    public Task<ResultadoWavelog> SubirAsync(string urlBase, string clave, string perfilEstacion, string adif, CancellationToken ct)
    {
        return EnviarAsync(urlBase, clave, perfilEstacion, adif, false, ct);
    }

    private async Task<ResultadoWavelog> EnviarAsync(string urlBase, string clave, string perfilEstacion, string adif, bool pruebaSinCrear, CancellationToken ct)
    {
        Uri? baseUri = NormalizarDireccion(urlBase);
        if (baseUri is null)
        {
            return new ResultadoWavelog(TipoResultadoWavelog.Rechazado, "La direccion de la instancia no es valida.", 0);
        }

        if (string.IsNullOrWhiteSpace(clave))
        {
            return new ResultadoWavelog(TipoResultadoWavelog.ClaveInvalida, "Falta la clave de la API.", 0);
        }

        string ruta = baseUri.AbsolutePath.TrimEnd('/') + "/index.php/api/qso" + (pruebaSinCrear ? "/true" : string.Empty);
        Uri destino = new UriBuilder(baseUri) { Path = ruta }.Uri;
        object cuerpo = new { key = clave, station_profile_id = perfilEstacion, type = "adif", @string = adif };

        try
        {
            using HttpResponseMessage respuesta = await _http.PostAsJsonAsync(destino, cuerpo, ct).ConfigureAwait(false);
            string texto = await respuesta.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return Interpretar(respuesta.StatusCode, texto, respuesta.Headers.RetryAfter?.Delta);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ResultadoWavelog(TipoResultadoWavelog.SinRespuesta, "La instancia no respondio a tiempo.", 0);
        }
        catch (HttpRequestException ex)
        {
            // El texto de la excepcion puede incluir la direccion: se resume sin ella ni la clave.
            return new ResultadoWavelog(TipoResultadoWavelog.SinRespuesta, "No se pudo conectar con la instancia (" + (ex.HttpRequestError.ToString()) + ").", 0);
        }
    }

    /// <summary>Interpreta la respuesta HTTP de la instancia (publico para poder probarlo con respuestas de ejemplo).</summary>
    /// <param name="estado">Codigo HTTP.</param>
    /// <param name="cuerpo">Cuerpo de la respuesta.</param>
    /// <param name="esperar">Valor de Retry-After si lo hay.</param>
    public static ResultadoWavelog Interpretar(HttpStatusCode estado, string cuerpo, TimeSpan? esperar = null)
    {
        (string? status, string mensaje, int aceptados) = LeerCuerpo(cuerpo);

        switch ((int)estado)
        {
            case 201:
                return new ResultadoWavelog(TipoResultadoWavelog.Creado, "Contactos creados.", aceptados);
            case 401:
                return mensaje.Contains("station", StringComparison.OrdinalIgnoreCase)
                    ? new ResultadoWavelog(TipoResultadoWavelog.Rechazado, "El perfil de estacion no pertenece a esa clave de API.", 0)
                    : new ResultadoWavelog(TipoResultadoWavelog.ClaveInvalida, "La instancia rechazo la clave.", 0);
            case 403:
                return new ResultadoWavelog(TipoResultadoWavelog.SinPermisos, "La clave no tiene permiso de escritura.", 0);
            case 429:
                return new ResultadoWavelog(TipoResultadoWavelog.LimiteExcedido, esperar.HasValue ? $"La instancia pide esperar {(int)esperar.Value.TotalSeconds} s." : "La instancia pide esperar.", 0);
            case 400:
                return mensaje.Contains("Duplicate", StringComparison.OrdinalIgnoreCase)
                    ? new ResultadoWavelog(TipoResultadoWavelog.Duplicado, "La instancia ya tenia el contacto.", 0)
                    : new ResultadoWavelog(TipoResultadoWavelog.Rechazado, mensaje.Length == 0 ? "La instancia rechazo los contactos." : mensaje, 0);
            case 200:
                // Wavelog responde 200 con {"status":"failed","reason":...} ante un JSON o unos campos invalidos.
                return status is "failed"
                    ? new ResultadoWavelog(TipoResultadoWavelog.Rechazado, mensaje.Length == 0 ? "La instancia rechazo la peticion." : mensaje, 0)
                    : new ResultadoWavelog(TipoResultadoWavelog.Creado, "Contactos creados.", aceptados);
            default:
                return (int)estado >= 500 || (int)estado == 408
                    ? new ResultadoWavelog(TipoResultadoWavelog.SinRespuesta, $"Error del servidor de la instancia ({(int)estado}).", 0)
                    : new ResultadoWavelog(TipoResultadoWavelog.Rechazado, $"Respuesta inesperada de la instancia ({(int)estado}).", 0);
        }
    }

    private static (string? Status, string Mensaje, int Aceptados) LeerCuerpo(string cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return (null, string.Empty, 0);
        }

        try
        {
            using JsonDocument documento = JsonDocument.Parse(cuerpo);
            JsonElement raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
            {
                return (null, string.Empty, 0);
            }

            string? status = raiz.TryGetProperty("status", out JsonElement s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            List<string> partes = new();
            if (raiz.TryGetProperty("reason", out JsonElement r) && r.ValueKind == JsonValueKind.String)
            {
                partes.Add(r.GetString() ?? string.Empty);
            }

            if (raiz.TryGetProperty("messages", out JsonElement m) && m.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement elemento in m.EnumerateArray().Take(10))
                {
                    if (elemento.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(elemento.GetString()))
                    {
                        partes.Add(elemento.GetString()!);
                    }
                }
            }

            int aceptados = raiz.TryGetProperty("adif_count", out JsonElement c) && c.TryGetInt32(out int n) ? n : 0;
            string mensaje = _etiquetas.Replace(string.Join(" ", partes), " ").Trim();
            return (status, mensaje.Length > 300 ? mensaje[..300] : mensaje, aceptados);
        }
        catch (JsonException)
        {
            return (null, string.Empty, 0);
        }
    }
}
