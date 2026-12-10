using System.Collections.Concurrent;

namespace RadioAficionado.Web.Servicios;

/// <summary>
/// Pasarela del servidor hacia las APIs publicas de NOAA SWPC. El navegador no puede llamar a NOAA directamente
/// porque la CSP del sitio solo permite <c>connect-src 'self'</c>; por eso el panel de propagacion pide los datos aqui.
/// Solo se atienden fuentes de una lista cerrada (nunca una URL del cliente, para evitar SSRF) y se cachean unos minutos.
/// </summary>
public static class ProxyDatosSolares
{
    private static readonly TimeSpan _vigencia = TimeSpan.FromMinutes(3);
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly ConcurrentDictionary<string, (DateTime Hasta, string Cuerpo)> _cache = new();

    private static readonly IReadOnlyDictionary<string, string> _fuentes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["campo"] = "https://services.swpc.noaa.gov/products/summary/solar-wind-mag-field.json",
        ["viento"] = "https://services.swpc.noaa.gov/products/summary/solar-wind-speed.json",
        ["flujo10"] = "https://services.swpc.noaa.gov/products/summary/10cm-flux.json",
        ["manchas"] = "https://services.swpc.noaa.gov/json/solar-cycle/sunspots.json",
        // NOAA retiro products/noaa-estimated-planetary-k-index-1-minute.json (404 desde 2026-12)
        ["kp1min"] = "https://services.swpc.noaa.gov/json/planetary_k_index_1m.json",
        ["rayosx"] = "https://services.swpc.noaa.gov/json/goes/primary/xray-flares-latest.json",
        ["kp"] = "https://services.swpc.noaa.gov/products/noaa-planetary-k-index.json",
        // Un valor por dia, en orden ascendente (f107_cm_flux.json trae varios por dia y del mas nuevo al mas viejo)
        ["sfi"] = "https://services.swpc.noaa.gov/products/10cm-flux-30-day.json",
        ["alertas"] = "https://services.swpc.noaa.gov/products/alerts.json",
    };

    /// <summary>Indica si la fuente pedida esta en la lista cerrada.</summary>
    /// <param name="fuente">Nombre de la fuente.</param>
    /// <returns>Verdadero si se puede atender.</returns>
    public static bool EsFuenteValida(string? fuente) => !string.IsNullOrWhiteSpace(fuente) && _fuentes.ContainsKey(fuente);

    /// <summary>Obtiene el JSON de una fuente (con cache de unos minutos; si NOAA falla, devuelve la copia anterior si existe).</summary>
    /// <param name="fuente">Nombre de la fuente, ya validada.</param>
    /// <param name="cancelacion">Token de cancelacion.</param>
    /// <returns>Cuerpo JSON o nulo si no hay datos.</returns>
    public static async Task<string?> ObtenerAsync(string fuente, CancellationToken cancelacion)
    {
        if (!_fuentes.TryGetValue(fuente, out string? url))
        {
            return null;
        }

        if (_cache.TryGetValue(fuente, out (DateTime Hasta, string Cuerpo) vigente) && vigente.Hasta > DateTime.UtcNow)
        {
            return vigente.Cuerpo;
        }

        try
        {
            string cuerpo = await _http.GetStringAsync(url, cancelacion);
            _cache[fuente] = (DateTime.UtcNow + _vigencia, cuerpo);
            return cuerpo;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return _cache.TryGetValue(fuente, out (DateTime Hasta, string Cuerpo) previo) ? previo.Cuerpo : null;
        }
    }
}
