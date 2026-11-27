using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Infraestructura.ServiciosLinea;

/// <summary>Convierte horas de concurso y construye identificadores estables.</summary>
internal static class AyudaCalendario
{
    /// <summary>Genera un identificador estable para un evento a partir de su nombre y su inicio.</summary>
    public static string Identificador(string nombre, DateTimeOffset inicio)
    {
        byte[] h = SHA256.HashData(Encoding.UTF8.GetBytes(nombre.Trim().ToUpperInvariant() + "|" + inicio.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)));
        return Convert.ToHexString(h)[..16].ToLowerInvariant();
    }
}

/// <summary>
/// Cliente del calendario de concursos de WA7BNM (RSS publico, sin cuenta). La atribucion es obligatoria y visible en la lista.
/// Formato y terminos: no verificados contra la fuente actual; si el formato cambia falla de forma controlada.
/// </summary>
public sealed partial class ClienteCalendarioWa7bnm : IClienteCalendarioConcursos
{
    /// <summary>Direccion fija de la fuente.</summary>
    public const string Url = "https://www.contestcalendar.com/calendar.rss";

    private static readonly string[] _meses = ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];
    private readonly HttpClient _http;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el cliente.</summary>
    /// <param name="http">Cliente HTTP.</param>
    /// <param name="reloj">Reloj (para deducir el ano de las fechas sin ano).</param>
    public ClienteCalendarioWa7bnm(HttpClient http, TimeProvider reloj)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        AyudaHttp.Preparar(_http, 10);
    }

    [GeneratedRegex(@"(\d{4})Z?,?\s*([A-Za-z]{3})[a-z]*\s+(\d{1,2})\s+to\s+(\d{4})Z?,?\s*([A-Za-z]{3})[a-z]*\s+(\d{1,2})", RegexOptions.CultureInvariant)]
    private static partial Regex PatronLargo();

    [GeneratedRegex(@"(\d{4})Z?\s*-\s*(\d{4})Z?,?\s*([A-Za-z]{3})[a-z]*\s+(\d{1,2})", RegexOptions.CultureInvariant)]
    private static partial Regex PatronMismoDia();

    /// <inheritdoc />
    public async Task<RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>> ObtenerAsync(CancellationToken ct = default)
    {
        RespuestaHttp http = await AyudaHttp.GetAsync(_http, new Uri(Url), ct).ConfigureAwait(false);
        RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>? error = http.ComoError<IReadOnlyList<EntradaCalendarioConcurso>>();
        if (error is not null)
        {
            return error;
        }

        (bool valido, IReadOnlyList<EntradaCalendarioConcurso> entradas) = Interpretar(http.Cuerpo, _reloj.GetUtcNow());
        return valido
            ? new RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>(ResultadoFuente.Ok, entradas, null, http.Fecha)
            : RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>.Sin(ResultadoFuente.FormatoNoReconocido, "formato_no_reconocido", null, http.Fecha);
    }

    /// <summary>Interpreta el RSS (publico para probarlo con muestras).</summary>
    /// <param name="rss">Texto del RSS.</param>
    /// <param name="ahora">Hora actual (referencia del ano).</param>
    /// <returns>Si el documento tiene la forma esperada y las entradas que se pudieron leer.</returns>
    public static (bool Valido, IReadOnlyList<EntradaCalendarioConcurso> Entradas) Interpretar(string rss, DateTimeOffset ahora)
    {
        XDocument? doc = AyudaHttp.CargarXml(rss);
        if (doc?.Root is null || !string.Equals(doc.Root.Name.LocalName, "rss", StringComparison.OrdinalIgnoreCase))
        {
            return (false, []);
        }

        List<XElement> items = doc.Descendants().Where(e => e.Name.LocalName == "item").ToList();
        List<EntradaCalendarioConcurso> lista = [];
        foreach (XElement item in items)
        {
            string? titulo = AyudaHttp.Texto(item, "title");
            string? descripcion = AyudaHttp.Texto(item, "description");
            string? enlace = AyudaHttp.Texto(item, "link");
            if (titulo is null || descripcion is null || !TryFechas(descripcion, ahora, out DateTimeOffset ini, out DateTimeOffset fin))
            {
                continue;
            }

            string? url = Uri.TryCreate(enlace, UriKind.Absolute, out Uri? u) && u.Scheme == Uri.UriSchemeHttps ? u.ToString() : null;
            lista.Add(new EntradaCalendarioConcurso(AyudaCalendario.Identificador(titulo, ini), titulo, ini, fin, [], [], url, "WA7BNM Contest Calendar", ahora, null));
        }

        return (items.Count == 0 || lista.Count > 0, lista);
    }

    private static bool TryFechas(string d, DateTimeOffset ahora, out DateTimeOffset inicio, out DateTimeOffset fin)
    {
        inicio = default;
        fin = default;
        Match m = PatronLargo().Match(d);
        if (m.Success)
        {
            return Construir(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value, m.Groups[6].Value, ahora, out inicio, out fin);
        }

        MatchCollection dias = PatronMismoDia().Matches(d);
        if (dias.Count == 0)
        {
            return false;
        }

        Match primero = dias[0];
        Match ultimo = dias[^1];
        return Construir(primero.Groups[1].Value, primero.Groups[3].Value, primero.Groups[4].Value, ultimo.Groups[2].Value, ultimo.Groups[3].Value, ultimo.Groups[4].Value, ahora, out inicio, out fin);
    }

    private static bool Construir(string h1, string mes1, string dia1, string h2, string mes2, string dia2, DateTimeOffset ahora, out DateTimeOffset inicio, out DateTimeOffset fin)
    {
        inicio = default;
        fin = default;
        int i1 = Array.IndexOf(_meses, mes1.ToUpperInvariant());
        int i2 = Array.IndexOf(_meses, mes2.ToUpperInvariant());
        if (i1 < 0 || i2 < 0 || !int.TryParse(dia1, out int d1) || !int.TryParse(dia2, out int d2) || !int.TryParse(h1, out int a) || !int.TryParse(h2, out int b))
        {
            return false;
        }

        try
        {
            int anio = ahora.UtcDateTime.Year;
            DateTimeOffset s = new(anio, i1 + 1, d1, a / 100, a % 100, 0, TimeSpan.Zero);
            if (s < ahora.AddDays(-180))
            {
                s = s.AddYears(1);
                anio++;
            }

            int anioFin = i2 < i1 ? s.Year + 1 : s.Year;
            DateTimeOffset f = new(anioFin, i2 + 1, d2, b / 100, b % 100, 0, TimeSpan.Zero);
            if (f < s)
            {
                f = f.AddDays(1);
            }

            inicio = s;
            fin = f;
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}

/// <summary>Cliente de una fuente alternativa de calendario en formato iCalendar (direccion https elegida por el usuario, sin credenciales).</summary>
public sealed class ClienteCalendarioIcs : IClienteCalendarioConcursos
{
    private readonly HttpClient _http;
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el cliente.</summary>
    /// <param name="http">Cliente HTTP.</param>
    /// <param name="configuracion">Configuracion (direccion alternativa).</param>
    /// <param name="reloj">Reloj.</param>
    public ClienteCalendarioIcs(HttpClient http, IConfiguracionServiciosLinea configuracion, TimeProvider reloj)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        AyudaHttp.Preparar(_http, 10);
    }

    /// <summary>Valida la direccion alternativa: https, absoluta, sin usuario ni parametros.</summary>
    /// <param name="url">Direccion.</param>
    /// <returns>Uri valida o nulo.</returns>
    public static Uri? Validar(string? url)
    {
        // IsNullOrEmpty intencionado: UserInfo vacio es el unico caso valido; un valor con espacios debe rechazarse.
        return Uri.TryCreate(url?.Trim(), UriKind.Absolute, out Uri? u) && u.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(u.UserInfo) && string.IsNullOrEmpty(u.Query) ? u : null;
    }

    /// <inheritdoc />
    public async Task<RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>> ObtenerAsync(CancellationToken ct = default)
    {
        Uri? uri = Validar(_configuracion.Actual.UrlCalendarioAlternativo);
        if (uri is null)
        {
            return RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>.Sin(ResultadoFuente.NoDisponible, "sin_fuente_alternativa");
        }

        RespuestaHttp http = await AyudaHttp.GetAsync(_http, uri, ct).ConfigureAwait(false);
        RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>? error = http.ComoError<IReadOnlyList<EntradaCalendarioConcurso>>();
        if (error is not null)
        {
            return error;
        }

        IReadOnlyList<EntradaCalendarioConcurso>? lista = Interpretar(http.Cuerpo, uri.Host, _reloj.GetUtcNow());
        return lista is null
            ? RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>.Sin(ResultadoFuente.FormatoNoReconocido, "formato_no_reconocido", null, http.Fecha)
            : new RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>>(ResultadoFuente.Ok, lista, null, http.Fecha);
    }

    /// <summary>Interpreta un iCalendar (eventos con horas UTC). Publico para probarlo y para importar ficheros.</summary>
    /// <param name="ics">Texto.</param>
    /// <param name="fuente">Nombre de la fuente.</param>
    /// <param name="ahora">Hora de obtencion.</param>
    /// <returns>Entradas o nulo si no es un iCalendar.</returns>
    public static IReadOnlyList<EntradaCalendarioConcurso>? Interpretar(string ics, string fuente, DateTimeOffset ahora)
    {
        if (string.IsNullOrWhiteSpace(ics) || !ics.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string desplegado = Regex.Replace(ics, "\r?\n[ \t]", string.Empty);
        List<EntradaCalendarioConcurso> lista = [];
        foreach (Match bloque in Regex.Matches(desplegado, "BEGIN:VEVENT(.*?)END:VEVENT", RegexOptions.Singleline | RegexOptions.CultureInvariant))
        {
            Dictionary<string, string> campos = new(StringComparer.OrdinalIgnoreCase);
            foreach (string linea in bloque.Groups[1].Value.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string l = linea.TrimEnd('\r');
                int i = l.IndexOf(':', StringComparison.Ordinal);
                if (i > 0)
                {
                    string clave = l[..i];
                    int p = clave.IndexOf(';', StringComparison.Ordinal);
                    campos[p > 0 ? clave[..p] : clave] = l[(i + 1)..];
                }
            }

            if (!campos.TryGetValue("SUMMARY", out string? nombre) || !TryFecha(campos.GetValueOrDefault("DTSTART"), out DateTimeOffset ini) || !TryFecha(campos.GetValueOrDefault("DTEND"), out DateTimeOffset fin))
            {
                continue;
            }

            string? url = Uri.TryCreate(campos.GetValueOrDefault("URL"), UriKind.Absolute, out Uri? u) && u.Scheme == Uri.UriSchemeHttps ? u.ToString() : null;
            lista.Add(new EntradaCalendarioConcurso(AyudaCalendario.Identificador(nombre, ini), nombre.Replace("\\,", ",", StringComparison.Ordinal).Replace("\\;", ";", StringComparison.Ordinal), ini, fin, [], [], url, fuente, ahora, null));
        }

        return lista;
    }

    private static bool TryFecha(string? v, out DateTimeOffset t)
    {
        t = default;
        if (v is null)
        {
            return false;
        }

        string s = v.Trim();
        string[] formatos = ["yyyyMMdd'T'HHmmss'Z'", "yyyyMMdd'T'HHmmss", "yyyyMMdd"];
        return DateTimeOffset.TryParseExact(s, formatos, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t);
    }
}

/// <summary>Lectura tolerante de JSON de spots (numeros y textos intercambiables).</summary>
internal static class AyudaJson
{
    /// <summary>Lee una propiedad de texto del JSON; devuelve nulo si no existe o no es texto.</summary>
    public static string? Texto(JsonElement e, string nombre)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(nombre, out JsonElement v))
        {
            return null;
        }

        string? s = v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null
        };
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    /// <summary>Intenta interpretar un texto como fecha y hora; devuelve falso si no es valido.</summary>
    public static bool TryHora(string? texto, out DateTimeOffset hora)
    {
        hora = default;
        return texto is not null && DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out hora);
    }

    /// <summary>Intenta interpretar un texto como numero decimal (cultura invariante); devuelve falso si no es valido.</summary>
    public static bool TryDecimal(string? texto, out double valor)
    {
        valor = 0;
        return texto is not null && double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
    }
}

/// <summary>Cliente de los spots de Parks on the Air (API publica de lectura, sin clave). No documentada oficialmente como soportada: no verificado.</summary>
public sealed class ClientePotaSpots : IFuenteSpotsActivaciones
{
    /// <summary>Direccion fija de la fuente.</summary>
    public const string Url = "https://api.pota.app/spot/activator";

    private readonly HttpClient _http;

    /// <summary>Crea el cliente.</summary>
    /// <param name="http">Cliente HTTP.</param>
    public ClientePotaSpots(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        AyudaHttp.Preparar(_http, 10);
    }

    /// <inheritdoc />
    public OrigenSpot Programa => OrigenSpot.Pota;

    /// <inheritdoc />
    public async Task<RespuestaFuente<IReadOnlyList<SpotActivacion>>> ObtenerAsync(CancellationToken ct = default)
    {
        RespuestaHttp http = await AyudaHttp.GetAsync(_http, new Uri(Url), ct).ConfigureAwait(false);
        RespuestaFuente<IReadOnlyList<SpotActivacion>>? error = http.ComoError<IReadOnlyList<SpotActivacion>>();
        if (error is not null)
        {
            return error;
        }

        IReadOnlyList<SpotActivacion>? spots = Interpretar(http.Cuerpo);
        return spots is null
            ? RespuestaFuente<IReadOnlyList<SpotActivacion>>.Sin(ResultadoFuente.FormatoNoReconocido, "formato_no_reconocido", null, http.Fecha)
            : new RespuestaFuente<IReadOnlyList<SpotActivacion>>(ResultadoFuente.Ok, spots, null, http.Fecha);
    }

    /// <summary>Interpreta el JSON de POTA (publico para probarlo con muestras).</summary>
    /// <param name="json">Cuerpo.</param>
    /// <returns>Spots o nulo si no es una lista JSON.</returns>
    public static IReadOnlyList<SpotActivacion>? Interpretar(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            List<SpotActivacion> lista = [];
            foreach (JsonElement e in doc.RootElement.EnumerateArray())
            {
                string? activador = AyudaJson.Texto(e, "activator");
                string? referencia = AyudaJson.Texto(e, "reference");
                if (activador is null || referencia is null || !AyudaJson.TryDecimal(AyudaJson.Texto(e, "frequency"), out double khz) || !AyudaJson.TryHora(AyudaJson.Texto(e, "spotTime"), out DateTimeOffset hora))
                {
                    continue;
                }

                lista.Add(new SpotActivacion(OrigenSpot.Pota, referencia.ToUpperInvariant(), activador.ToUpperInvariant(), (long)Math.Round(khz * 1000), AyudaJson.Texto(e, "mode") ?? string.Empty, hora, AyudaJson.Texto(e, "name"), AyudaJson.Texto(e, "grid6") ?? AyudaJson.Texto(e, "grid4"), AyudaJson.Texto(e, "comments")));
            }

            return lista;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Cliente de los spots de SOTA (lectura publica sin clave; publicar spots queda fuera de alcance). No verificado contra la documentacion actual.</summary>
public sealed class ClienteSotaSpots : IFuenteSpotsActivaciones
{
    /// <summary>Direccion fija de la fuente (ultimos 20 spots).</summary>
    public const string Url = "https://api2.sota.org.uk/api/spots/20/all";

    private readonly HttpClient _http;

    /// <summary>Crea el cliente.</summary>
    /// <param name="http">Cliente HTTP.</param>
    public ClienteSotaSpots(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        AyudaHttp.Preparar(_http, 10);
    }

    /// <inheritdoc />
    public OrigenSpot Programa => OrigenSpot.Sota;

    /// <inheritdoc />
    public async Task<RespuestaFuente<IReadOnlyList<SpotActivacion>>> ObtenerAsync(CancellationToken ct = default)
    {
        RespuestaHttp http = await AyudaHttp.GetAsync(_http, new Uri(Url), ct).ConfigureAwait(false);
        RespuestaFuente<IReadOnlyList<SpotActivacion>>? error = http.ComoError<IReadOnlyList<SpotActivacion>>();
        if (error is not null)
        {
            return error;
        }

        IReadOnlyList<SpotActivacion>? spots = Interpretar(http.Cuerpo);
        return spots is null
            ? RespuestaFuente<IReadOnlyList<SpotActivacion>>.Sin(ResultadoFuente.FormatoNoReconocido, "formato_no_reconocido", null, http.Fecha)
            : new RespuestaFuente<IReadOnlyList<SpotActivacion>>(ResultadoFuente.Ok, spots, null, http.Fecha);
    }

    /// <summary>Interpreta el JSON de SOTA (publico para probarlo con muestras).</summary>
    /// <param name="json">Cuerpo.</param>
    /// <returns>Spots o nulo si no es una lista JSON.</returns>
    public static IReadOnlyList<SpotActivacion>? Interpretar(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            List<SpotActivacion> lista = [];
            foreach (JsonElement e in doc.RootElement.EnumerateArray())
            {
                string? activador = AyudaJson.Texto(e, "activatorCallsign");
                string? asociacion = AyudaJson.Texto(e, "associationCode");
                string? cumbre = AyudaJson.Texto(e, "summitCode");
                if (activador is null || asociacion is null || cumbre is null || !AyudaJson.TryDecimal(AyudaJson.Texto(e, "frequency"), out double mhz) || !AyudaJson.TryHora(AyudaJson.Texto(e, "timeStamp"), out DateTimeOffset hora))
                {
                    continue;
                }

                lista.Add(new SpotActivacion(OrigenSpot.Sota, (asociacion + "/" + cumbre).ToUpperInvariant(), activador.ToUpperInvariant(), (long)Math.Round(mhz * 1_000_000), AyudaJson.Texto(e, "mode") ?? string.Empty, hora, AyudaJson.Texto(e, "summitDetails"), null, AyudaJson.Texto(e, "comments")));
            }

            return lista;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
