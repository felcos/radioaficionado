using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>Resultado normalizado de una llamada a la API del servidor (nunca lanza por fallos de red).</summary>
public enum EstadoApi
{
    /// <summary>Respuesta correcta.</summary>
    Ok,

    /// <summary>No hay sesion (demostracion o sesion terminada).</summary>
    SinSesion,

    /// <summary>El servidor no ofrece esta funcion (404 sin cuerpo de la API o 501).</summary>
    NoDisponible,

    /// <summary>La cuenta no tiene permiso (403).</summary>
    SinPermiso,

    /// <summary>El recurso no existe (404 con codigo de la API).</summary>
    NoEncontrado,

    /// <summary>Conflicto (409): por ejemplo, el mensaje ya se recibio.</summary>
    Conflicto,

    /// <summary>Caducado, agotado o revocado (410).</summary>
    Caducada,

    /// <summary>Demasiadas peticiones (429).</summary>
    Limitado,

    /// <summary>Sin red o tiempo agotado.</summary>
    Red,

    /// <summary>Cualquier otro error del servidor o respuesta ilegible.</summary>
    Error
}

/// <summary>Resultado de una llamada a la API.</summary>
/// <typeparam name="T">Tipo del cuerpo.</typeparam>
/// <param name="Estado">Estado normalizado.</param>
/// <param name="Valor">Cuerpo si fue correcta.</param>
/// <param name="EsperaSegundos">Espera sugerida (429).</param>
/// <param name="Codigo">Codigo de error estable del servidor, si lo envio.</param>
public sealed record ResultadoApi<T>(EstadoApi Estado, T? Valor = default, int EsperaSegundos = 0, string? Codigo = null)
{
    /// <summary>true si la llamada fue correcta.</summary>
    public bool Exito => Estado == EstadoApi.Ok;
}

/// <summary>Cliente de la API movil del servidor: JSON con el token de acceso de la sesion. Solo admite rutas <c>api/movil/...</c>.</summary>
public interface IClienteApiMovil
{
    /// <summary>GET que devuelve un cuerpo JSON.</summary>
    /// <typeparam name="T">Tipo del cuerpo.</typeparam>
    /// <param name="ruta">Ruta relativa (api/movil/...).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoApi<T>> GetAsync<T>(string ruta, CancellationToken ct = default);

    /// <summary>POST con cuerpo JSON que devuelve un cuerpo JSON (o nada si T es <see cref="object"/>).</summary>
    /// <typeparam name="T">Tipo de la respuesta.</typeparam>
    /// <param name="ruta">Ruta relativa (api/movil/...).</param>
    /// <param name="cuerpo">Cuerpo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoApi<T>> PostAsync<T>(string ruta, object? cuerpo, CancellationToken ct = default);
}

/// <summary>Implementacion con <see cref="HttpClient"/>: usa el servidor y el token de <see cref="IServicioSesion"/> (renovado de forma transparente).</summary>
public sealed class ClienteApiMovil : IClienteApiMovil
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IServicioSesion _sesion;

    /// <summary>Crea el cliente.</summary>
    /// <param name="http">Cliente HTTP (validacion de certificados del sistema, sin excepciones).</param>
    /// <param name="sesion">Sesion.</param>
    public ClienteApiMovil(HttpClient http, IServicioSesion sesion)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    /// <summary>Comprueba que la ruta es relativa y esta dentro de la API movil (impide enviar el token a otro destino).</summary>
    /// <param name="ruta">Ruta.</param>
    /// <returns>true si es valida.</returns>
    public static bool RutaValida(string? ruta)
        => !string.IsNullOrWhiteSpace(ruta) && ruta.StartsWith("api/movil/", StringComparison.Ordinal)
            && !ruta.Contains("..", StringComparison.Ordinal) && !ruta.Contains("://", StringComparison.Ordinal) && !ruta.Contains('\\');

    /// <inheritdoc />
    public Task<ResultadoApi<T>> GetAsync<T>(string ruta, CancellationToken ct = default) => EnviarAsync<T>(HttpMethod.Get, ruta, null, ct);

    /// <inheritdoc />
    public Task<ResultadoApi<T>> PostAsync<T>(string ruta, object? cuerpo, CancellationToken ct = default) => EnviarAsync<T>(HttpMethod.Post, ruta, cuerpo ?? new object(), ct);

    private async Task<ResultadoApi<T>> EnviarAsync<T>(HttpMethod metodo, string ruta, object? cuerpo, CancellationToken ct)
    {
        if (!RutaValida(ruta))
        {
            return new ResultadoApi<T>(EstadoApi.Error);
        }

        Uri? servidor = _sesion.Servidor;
        string? acceso = servidor is null ? null : await _sesion.ObtenerTokenAsync(ct).ConfigureAwait(false);
        if (servidor is null || string.IsNullOrEmpty(acceso))
        {
            return new ResultadoApi<T>(EstadoApi.SinSesion);
        }

        try
        {
            using HttpRequestMessage peticion = new(metodo, new Uri(servidor, ruta));
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", acceso);
            if (cuerpo is not null)
            {
                peticion.Content = JsonContent.Create(cuerpo, cuerpo.GetType(), options: _json);
            }

            using HttpResponseMessage respuesta = await _http.SendAsync(peticion, ct).ConfigureAwait(false);
            return await InterpretarAsync<T>(respuesta, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or SocketException or JsonException)
        {
            if (ct.IsCancellationRequested)
            {
                throw;
            }

            return new ResultadoApi<T>(ex is JsonException ? EstadoApi.Error : EstadoApi.Red);
        }
    }

    private static async Task<ResultadoApi<T>> InterpretarAsync<T>(HttpResponseMessage respuesta, CancellationToken ct)
    {
        switch (respuesta.StatusCode)
        {
            case HttpStatusCode.OK:
            case HttpStatusCode.Created:
            case HttpStatusCode.Accepted:
            case HttpStatusCode.NoContent:
                if (typeof(T) == typeof(object) || respuesta.StatusCode == HttpStatusCode.NoContent)
                {
                    return new ResultadoApi<T>(EstadoApi.Ok);
                }

                T? valor = await respuesta.Content.ReadFromJsonAsync<T>(_json, ct).ConfigureAwait(false);
                return valor is null ? new ResultadoApi<T>(EstadoApi.Error) : new ResultadoApi<T>(EstadoApi.Ok, valor);
            case HttpStatusCode.Unauthorized:
                return new ResultadoApi<T>(EstadoApi.SinSesion);
            case HttpStatusCode.Forbidden:
                return new ResultadoApi<T>(EstadoApi.SinPermiso, Codigo: await LeerCodigoAsync(respuesta, ct).ConfigureAwait(false));
            case HttpStatusCode.NotFound:
                string? codigo = await LeerCodigoAsync(respuesta, ct).ConfigureAwait(false);
                return new ResultadoApi<T>(codigo is null ? EstadoApi.NoDisponible : EstadoApi.NoEncontrado, Codigo: codigo);
            case HttpStatusCode.NotImplemented:
                return new ResultadoApi<T>(EstadoApi.NoDisponible);
            case HttpStatusCode.Conflict:
                return new ResultadoApi<T>(EstadoApi.Conflicto, Codigo: await LeerCodigoAsync(respuesta, ct).ConfigureAwait(false));
            case HttpStatusCode.Gone:
                return new ResultadoApi<T>(EstadoApi.Caducada, Codigo: await LeerCodigoAsync(respuesta, ct).ConfigureAwait(false));
            case HttpStatusCode.TooManyRequests:
                int espera = respuesta.Headers.RetryAfter?.Delta is TimeSpan delta ? (int)Math.Ceiling(delta.TotalSeconds) : 60;
                return new ResultadoApi<T>(EstadoApi.Limitado, EsperaSegundos: espera);
            case HttpStatusCode.ServiceUnavailable:
            case HttpStatusCode.BadGateway:
            case HttpStatusCode.GatewayTimeout:
                return new ResultadoApi<T>(EstadoApi.Red);
            default:
                return new ResultadoApi<T>(EstadoApi.Error, Codigo: await LeerCodigoAsync(respuesta, ct).ConfigureAwait(false));
        }
    }

    private static async Task<string?> LeerCodigoAsync(HttpResponseMessage respuesta, CancellationToken ct)
    {
        try
        {
            string cuerpo = await respuesta.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(cuerpo) || cuerpo.Length > 4096)
            {
                return null;
            }

            using JsonDocument documento = JsonDocument.Parse(cuerpo);
            if (documento.RootElement.ValueKind == JsonValueKind.Object
                && documento.RootElement.TryGetProperty("codigo", out JsonElement c) && c.ValueKind == JsonValueKind.String)
            {
                string? texto = c.GetString();
                return texto is { Length: > 0 and <= 64 } ? texto : null;
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }
}
