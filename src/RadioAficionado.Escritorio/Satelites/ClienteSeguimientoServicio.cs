using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RadioAficionado.Escritorio.Rig;

namespace RadioAficionado.Escritorio.Satelites;

/// <summary>Estado del seguimiento recibido del Servicio (espejo del DTO de la API local).</summary>
public sealed record EstadoSeguimientoDto
{
    /// <summary>inactivo, preparando, siguiendo, pausado, emergencia o finalizado.</summary>
    public string Estado { get; init; } = "inactivo";

    /// <summary>Motivo de la pausa.</summary>
    public string Motivo { get; init; } = "ninguno";

    /// <summary>Satelite seguido.</summary>
    public string Satelite { get; init; } = string.Empty;

    /// <summary>Transpondedor seguido.</summary>
    public string Transpondedor { get; init; } = string.Empty;

    /// <summary>Azimut en grados.</summary>
    public double Azimut { get; init; }

    /// <summary>Elevacion en grados.</summary>
    public double Elevacion { get; init; }

    /// <summary>Distancia en km.</summary>
    public double DistanciaKm { get; init; }

    /// <summary>Doppler de bajada en Hz.</summary>
    public long DopplerBajadaHz { get; init; }

    /// <summary>Frecuencia de bajada corregida en Hz.</summary>
    public long BajadaHz { get; init; }

    /// <summary>Frecuencia de subida corregida en Hz.</summary>
    public long SubidaHz { get; init; }

    /// <summary>Objetivo de azimut del rotor.</summary>
    public double? RotorAzimutObjetivo { get; init; }

    /// <summary>Objetivo de elevacion del rotor.</summary>
    public double? RotorElevacionObjetivo { get; init; }

    /// <summary>Estado del radio.</summary>
    public string Radio { get; init; } = "nousado";

    /// <summary>Estado del rotor.</summary>
    public string Rotor { get; init; } = "nousado";

    /// <summary>Segundos hasta el fin del paso.</summary>
    public double SegundosRestantes { get; init; }

    /// <summary>Segundos hasta el inicio del paso.</summary>
    public double SegundosParaInicio { get; init; }

    /// <summary>Modo solo mostrar.</summary>
    public bool SoloMostrar { get; init; }

    /// <summary>Modo simulacion.</summary>
    public bool Simulacion { get; init; }

    /// <summary>Codigos de aviso.</summary>
    public List<string> Avisos { get; init; } = new();
}

/// <summary>Resultado de una orden al Servicio.</summary>
/// <param name="Exito">La orden se acepto.</param>
/// <param name="Codigo">Codigo de mensaje estable.</param>
/// <param name="Detalle">Detalle no localizado.</param>
public sealed record ResultadoOrdenCliente(bool Exito, string Codigo, string? Detalle);

/// <summary>Un paso devuelto por la API de pasos.</summary>
public sealed record PasoServicioDto
{
    /// <summary>Nombre del satelite.</summary>
    public string Satelite { get; init; } = string.Empty;

    /// <summary>Numero NORAD.</summary>
    public int Norad { get; init; }

    /// <summary>Inicio (UTC, ISO).</summary>
    public string Aos { get; init; } = string.Empty;

    /// <summary>Fin (UTC, ISO).</summary>
    public string Los { get; init; } = string.Empty;

    /// <summary>Elevacion maxima.</summary>
    public double ElevacionMaxima { get; init; }

    /// <summary>Direccion (por ejemplo SW&gt;NE).</summary>
    public string Direccion { get; init; } = string.Empty;

    /// <summary>Duracion en segundos.</summary>
    public int DuracionSegundos { get; init; }
}

/// <summary>Cliente del seguimiento de satelites del Servicio (Escritorio solo pide y muestra; el Servicio es dueno del hardware).</summary>
public interface IClienteSeguimiento
{
    /// <summary>Lee el estado actual del seguimiento.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado, o null si el Servicio no responde.</returns>
    Task<EstadoSeguimientoDto?> ObtenerEstadoAsync(CancellationToken ct = default);

    /// <summary>Pide los pasos de un satelite con la ubicacion de la estacion que tiene el Servicio.</summary>
    /// <param name="norad">Satelite.</param>
    /// <param name="horas">Periodo en horas.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Pasos y si falta la ubicacion.</returns>
    Task<(IReadOnlyList<PasoServicioDto> Pasos, bool RequiereUbicacion, string? Error)> ObtenerPasosAsync(int norad, int horas, CancellationToken ct = default);

    /// <summary>Inicia un seguimiento.</summary>
    /// <param name="norad">Satelite.</param>
    /// <param name="aosUtc">Inicio del paso (null: proximo).</param>
    /// <param name="soloMostrar">Solo mostrar.</param>
    /// <param name="simulacion">Simulacion con reloj acelerado.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la orden.</returns>
    Task<ResultadoOrdenCliente> IniciarAsync(int norad, DateTime? aosUtc, bool soloMostrar, bool simulacion, CancellationToken ct = default);

    /// <summary>Envia una orden sin cuerpo: pausar, reanudar, detener o emergencia.</summary>
    /// <param name="orden">Nombre de la orden.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la orden.</returns>
    Task<ResultadoOrdenCliente> EnviarOrdenAsync(string orden, CancellationToken ct = default);
}

/// <summary>Implementacion HTTP contra la API local del Servicio (con la cabecera del panel local en las ordenes).</summary>
public sealed class ClienteSeguimientoServicio : IClienteSeguimiento
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly string _urlBase;
    private readonly ILogger<ClienteSeguimientoServicio>? _logger;

    /// <summary>Crea el cliente.</summary>
    /// <param name="opciones">Opciones del Servicio local (URL base).</param>
    /// <param name="http">Cliente HTTP (opcional, para pruebas).</param>
    /// <param name="logger">Registro opcional.</param>
    public ClienteSeguimientoServicio(OpcionesServicioLocal opciones, HttpClient? http = null, ILogger<ClienteSeguimientoServicio>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        _urlBase = opciones.UrlBase.TrimEnd('/');
        // Credencial de sesion local automatica (PRP plataforma-accesibilidad): la interfaz /api/* del Servicio exige credencial a los clientes que no son un navegador.
        _http = http ?? RadioAficionado.Compartido.Plataforma.SesionLocal.CrearCliente(TimeSpan.FromSeconds(6));
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<EstadoSeguimientoDto?> ObtenerEstadoAsync(CancellationToken ct = default)
    {
        try
        {
            return await _http.GetFromJsonAsync<EstadoSeguimientoDto>(_urlBase + "/api/seguimiento-satelites/estado", _json, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger?.LogDebug(ex, "El Servicio no responde al pedir el estado del seguimiento.");
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<(IReadOnlyList<PasoServicioDto> Pasos, bool RequiereUbicacion, string? Error)> ObtenerPasosAsync(int norad, int horas, CancellationToken ct = default)
    {
        try
        {
            using HttpResponseMessage r = await _http.GetAsync($"{_urlBase}/api/satelites/pasos?norad={norad}&horas={horas}", ct).ConfigureAwait(false);
            if (!r.IsSuccessStatusCode)
            {
                return (Array.Empty<PasoServicioDto>(), false, await CodigoDeErrorAsync(r, ct).ConfigureAwait(false));
            }

            using JsonDocument doc = await JsonDocument.ParseAsync(await r.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
            if (doc.RootElement.TryGetProperty("requiereUbicacion", out JsonElement req) && req.GetBoolean())
            {
                return (Array.Empty<PasoServicioDto>(), true, null);
            }

            List<PasoServicioDto> pasos = doc.RootElement.GetProperty("pases").Deserialize<List<PasoServicioDto>>(_json) ?? new List<PasoServicioDto>();
            return (pasos, false, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            _logger?.LogDebug(ex, "No se pudieron pedir los pasos al Servicio.");
            return (Array.Empty<PasoServicioDto>(), false, "no_disponible");
        }
    }

    /// <inheritdoc />
    public Task<ResultadoOrdenCliente> IniciarAsync(int norad, DateTime? aosUtc, bool soloMostrar, bool simulacion, CancellationToken ct = default)
    {
        object cuerpo = new { norad, transpondedor = string.Empty, aosUtc, soloMostrar, simulacion, factorSimulacion = 60.0, confirmoElementosAntiguos = false, confirmoZonaDespejada = false };
        return EnviarAsync(HttpMethod.Post, "/api/seguimiento-satelites/iniciar", cuerpo, ct);
    }

    /// <inheritdoc />
    public Task<ResultadoOrdenCliente> EnviarOrdenAsync(string orden, CancellationToken ct = default)
    {
        string[] permitidas = { "pausar", "reanudar", "detener", "emergencia" };
        if (!permitidas.Contains(orden, StringComparer.Ordinal))
        {
            throw new ArgumentException("Orden no permitida.", nameof(orden));
        }

        return EnviarAsync(HttpMethod.Post, "/api/seguimiento-satelites/" + orden, null, ct);
    }

    private async Task<ResultadoOrdenCliente> EnviarAsync(HttpMethod metodo, string ruta, object? cuerpo, CancellationToken ct)
    {
        try
        {
            using HttpRequestMessage p = new(metodo, _urlBase + ruta);
            p.Headers.Add("X-Panel-Rig", "1");
            if (cuerpo is not null)
            {
                p.Content = JsonContent.Create(cuerpo, options: _json);
            }

            using HttpResponseMessage r = await _http.SendAsync(p, ct).ConfigureAwait(false);
            string texto = await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            string codigo = r.IsSuccessStatusCode ? "ok" : "otro";
            string? detalle = null;
            if (!string.IsNullOrWhiteSpace(texto))
            {
                using JsonDocument doc = JsonDocument.Parse(texto);
                if (doc.RootElement.TryGetProperty("codigo", out JsonElement c) && c.ValueKind == JsonValueKind.String)
                {
                    codigo = c.GetString() ?? codigo;
                }

                if (doc.RootElement.TryGetProperty("detalle", out JsonElement d) && d.ValueKind == JsonValueKind.String)
                {
                    detalle = d.GetString();
                }
            }

            return new ResultadoOrdenCliente(r.IsSuccessStatusCode, codigo, detalle);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger?.LogWarning(ex, "No se pudo enviar la orden {Ruta} al Servicio.", ruta);
            return new ResultadoOrdenCliente(false, "no_disponible", null);
        }
    }

    private static async Task<string?> CodigoDeErrorAsync(HttpResponseMessage r, CancellationToken ct)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            return doc.RootElement.TryGetProperty("codigo", out JsonElement c) ? c.GetString() : "otro";
        }
        catch (JsonException)
        {
            return "otro";
        }
    }
}
