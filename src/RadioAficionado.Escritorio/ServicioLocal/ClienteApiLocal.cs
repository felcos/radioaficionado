using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RadioAficionado.Escritorio.Rig;

namespace RadioAficionado.Escritorio.ServicioLocal;

/// <summary>
/// Respuesta de la API local del Servicio ya leida: estado HTTP y cuerpo JSON (clonado, sin depender del documento original).
/// </summary>
/// <param name="Exito">La respuesta fue 2xx.</param>
/// <param name="Estado">Codigo HTTP (0 si el Servicio no responde).</param>
/// <param name="Datos">Cuerpo JSON; <see cref="JsonValueKind.Undefined"/> si no habia cuerpo.</param>
public sealed record ResultadoApi(bool Exito, int Estado, JsonElement Datos)
{
    /// <summary>El Servicio no respondio (apagado o sin red).</summary>
    public bool SinServicio => Estado == 0;

    /// <summary>Codigo estable de error del cuerpo (<c>codigoMensaje</c>, <c>codigo</c>, <c>mensaje</c>), o cadena vacia.</summary>
    public string Codigo
    {
        get
        {
            foreach (string nombre in new[] { "codigoMensaje", "codigo", "mensaje" })
            {
                string texto = JsonLector.Texto(Datos, nombre);
                if (texto.Length > 0)
                {
                    return texto;
                }
            }

            return string.Empty;
        }
    }

    /// <summary>Resultado de "el Servicio no responde".</summary>
    public static ResultadoApi NoDisponible { get; } = new(false, 0, default);
}

/// <summary>Respuesta de texto plano de la API local (por ejemplo un CSV exportado).</summary>
/// <param name="Exito">La respuesta fue 2xx.</param>
/// <param name="Estado">Codigo HTTP (0 si el Servicio no responde).</param>
/// <param name="Texto">Cuerpo tal cual llego.</param>
public sealed record ResultadoTexto(bool Exito, int Estado, string Texto)
{
    /// <summary>El Servicio no respondio (apagado o sin red).</summary>
    public bool SinServicio => Estado == 0;

    /// <summary>Resultado de "el Servicio no responde".</summary>
    public static ResultadoTexto NoDisponible { get; } = new(false, 0, string.Empty);
}

/// <summary>Cliente generico de la API local del Servicio (<c>/api/*</c>). Escritorio pide y muestra; el Servicio es dueno de los datos.</summary>
public interface IClienteApiLocal
{
    /// <summary>GET de una ruta relativa (por ejemplo <c>/api/emergencias/estado</c>).</summary>
    /// <param name="ruta">Ruta con barra inicial y consulta opcional.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado; nunca lanza por fallo de red.</returns>
    Task<ResultadoApi> ObtenerAsync(string ruta, CancellationToken ct = default);

    /// <summary>Orden (POST, PUT o DELETE) con cuerpo JSON opcional y la cabecera del panel local.</summary>
    /// <param name="metodo">Metodo HTTP.</param>
    /// <param name="ruta">Ruta relativa.</param>
    /// <param name="cuerpo">Objeto a serializar (null: sin cuerpo).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado; nunca lanza por fallo de red.</returns>
    Task<ResultadoApi> EnviarAsync(HttpMethod metodo, string ruta, object? cuerpo = null, CancellationToken ct = default);

    /// <summary>GET que devuelve el cuerpo como texto sin interpretarlo (exportaciones CSV). Por defecto: Servicio no disponible.</summary>
    /// <param name="ruta">Ruta con barra inicial y consulta opcional.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado; nunca lanza por fallo de red.</returns>
    Task<ResultadoTexto> ObtenerTextoAsync(string ruta, CancellationToken ct = default) => Task.FromResult(ResultadoTexto.NoDisponible);
}

/// <summary>Implementacion HTTP contra el Servicio local, con la credencial de sesion local automatica.</summary>
public sealed class ClienteApiLocal : IClienteApiLocal
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly string _urlBase;
    private readonly ILogger<ClienteApiLocal>? _logger;

    /// <summary>Crea el cliente.</summary>
    /// <param name="opciones">Opciones del Servicio local (URL base).</param>
    /// <param name="http">Cliente HTTP (opcional, para pruebas).</param>
    /// <param name="logger">Registro opcional.</param>
    public ClienteApiLocal(OpcionesServicioLocal opciones, HttpClient? http = null, ILogger<ClienteApiLocal>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        _urlBase = opciones.UrlBase.TrimEnd('/');
        _http = http ?? RadioAficionado.Compartido.Plataforma.SesionLocal.CrearCliente(TimeSpan.FromSeconds(8));
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<ResultadoApi> ObtenerAsync(string ruta, CancellationToken ct = default) => LlamarAsync(HttpMethod.Get, ruta, null, ct);

    /// <inheritdoc />
    public Task<ResultadoApi> EnviarAsync(HttpMethod metodo, string ruta, object? cuerpo = null, CancellationToken ct = default) =>
        LlamarAsync(metodo, ruta, cuerpo, ct);

    /// <inheritdoc />
    public async Task<ResultadoTexto> ObtenerTextoAsync(string ruta, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        try
        {
            using HttpRequestMessage peticion = new(HttpMethod.Get, _urlBase + ruta);
            using HttpResponseMessage respuesta = await _http.SendAsync(peticion, ct).ConfigureAwait(false);
            string texto = await respuesta.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return new ResultadoTexto(respuesta.IsSuccessStatusCode, (int)respuesta.StatusCode, texto);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            _logger?.LogDebug(ex, "El Servicio local no responde a GET {Ruta}.", ruta);
            return ResultadoTexto.NoDisponible;
        }
    }

    private async Task<ResultadoApi> LlamarAsync(HttpMethod metodo, string ruta, object? cuerpo, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        try
        {
            using HttpRequestMessage peticion = new(metodo, _urlBase + ruta);
            if (metodo != HttpMethod.Get)
            {
                peticion.Headers.Add("X-Panel-Rig", "1");
            }

            if (cuerpo is not null)
            {
                peticion.Content = JsonContent.Create(cuerpo, options: _json);
            }

            using HttpResponseMessage respuesta = await _http.SendAsync(peticion, ct).ConfigureAwait(false);
            string texto = await respuesta.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            JsonElement datos = default;
            if (!string.IsNullOrWhiteSpace(texto))
            {
                try
                {
                    using JsonDocument documento = JsonDocument.Parse(texto);
                    datos = documento.RootElement.Clone();
                }
                catch (JsonException)
                {
                    // Cuerpo que no es JSON (texto plano): se ignora; el estado HTTP basta.
                }
            }

            return new ResultadoApi(respuesta.IsSuccessStatusCode, (int)respuesta.StatusCode, datos);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            _logger?.LogDebug(ex, "El Servicio local no responde a {Metodo} {Ruta}.", metodo, ruta);
            return ResultadoApi.NoDisponible;
        }
    }
}

/// <summary>Lectura tolerante de JSON (nombres sin distinguir mayusculas): un campo ausente da el valor por defecto, nunca lanza.</summary>
public static class JsonLector
{
    /// <summary>Busca una propiedad por nombre sin distinguir mayusculas.</summary>
    /// <param name="objeto">Objeto JSON.</param>
    /// <param name="nombre">Nombre.</param>
    /// <param name="valor">Valor encontrado.</param>
    /// <returns>True si existe.</returns>
    public static bool Propiedad(JsonElement objeto, string nombre, out JsonElement valor)
    {
        valor = default;
        if (objeto.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (JsonProperty p in objeto.EnumerateObject())
        {
            if (string.Equals(p.Name, nombre, StringComparison.OrdinalIgnoreCase))
            {
                valor = p.Value;
                return true;
            }
        }

        return false;
    }

    /// <summary>Texto de una propiedad (numeros y booleanos se convierten); vacio si falta o es nulo.</summary>
    /// <param name="objeto">Objeto JSON.</param>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Texto.</returns>
    public static string Texto(JsonElement objeto, string nombre) =>
        Propiedad(objeto, nombre, out JsonElement v) ? ValorComoTexto(v) : string.Empty;

    /// <summary>Entero de una propiedad (0 si falta).</summary>
    /// <param name="objeto">Objeto JSON.</param>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Valor.</returns>
    public static long Entero(JsonElement objeto, string nombre) =>
        Propiedad(objeto, nombre, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : 0;

    /// <summary>Decimal de una propiedad (0 si falta).</summary>
    /// <param name="objeto">Objeto JSON.</param>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Valor.</returns>
    public static double Decimal(JsonElement objeto, string nombre) =>
        Propiedad(objeto, nombre, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double n) ? n : 0.0;

    /// <summary>Booleano de una propiedad (false si falta).</summary>
    /// <param name="objeto">Objeto JSON.</param>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Valor.</returns>
    public static bool Booleano(JsonElement objeto, string nombre) =>
        Propiedad(objeto, nombre, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    /// <summary>Elemento hijo (valor por defecto si falta).</summary>
    /// <param name="objeto">Objeto JSON.</param>
    /// <param name="nombre">Nombre.</param>
    /// <returns>Elemento hijo.</returns>
    public static JsonElement Hijo(JsonElement objeto, string nombre) => Propiedad(objeto, nombre, out JsonElement v) ? v : default;

    /// <summary>Elementos de una matriz: la propiedad indicada, o el propio elemento si es una matriz y no se da nombre.</summary>
    /// <param name="objeto">Elemento JSON.</param>
    /// <param name="nombre">Nombre de la propiedad matriz (null: el elemento mismo).</param>
    /// <returns>Elementos (vacio si no es matriz).</returns>
    public static IReadOnlyList<JsonElement> Lista(JsonElement objeto, string? nombre = null)
    {
        JsonElement matriz = nombre is null ? objeto : Hijo(objeto, nombre);
        return matriz.ValueKind == JsonValueKind.Array ? matriz.EnumerateArray().ToList() : Array.Empty<JsonElement>();
    }

    /// <summary>Aplana un objeto a pares clave y valor (un nivel de anidado con <c>padre.hijo</c>), ignorando nulos y vacios.</summary>
    /// <param name="objeto">Objeto JSON.</param>
    /// <returns>Pares en orden de aparicion.</returns>
    public static IReadOnlyList<KeyValuePair<string, string>> Aplanar(JsonElement objeto)
    {
        List<KeyValuePair<string, string>> pares = new();
        if (objeto.ValueKind != JsonValueKind.Object)
        {
            return pares;
        }

        foreach (JsonProperty p in objeto.EnumerateObject())
        {
            if (p.Value.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty h in p.Value.EnumerateObject())
                {
                    string t = ValorComoTexto(h.Value);
                    if (t.Length > 0)
                    {
                        pares.Add(new KeyValuePair<string, string>(p.Name + "." + h.Name, t));
                    }
                }

                continue;
            }

            string texto = ValorComoTexto(p.Value);
            if (texto.Length > 0)
            {
                pares.Add(new KeyValuePair<string, string>(p.Name, texto));
            }
        }

        return pares;
    }

    /// <summary>Texto de un valor JSON suelto (cadena, numero, booleano o matriz de ellos); vacio para nulos y objetos.</summary>
    /// <param name="valor">Valor JSON.</param>
    /// <returns>Texto.</returns>
    public static string ComoTexto(JsonElement valor) => ValorComoTexto(valor);

    private static string ValorComoTexto(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() ?? string.Empty,
        JsonValueKind.Number => v.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Array => string.Join(", ", v.EnumerateArray().Select(ValorComoTexto).Where(s => s.Length > 0)),
        _ => string.Empty
    };
}
