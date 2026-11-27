using System.Globalization;
using System.Net;
using System.Xml;
using System.Xml.Linq;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Infraestructura.ServiciosLinea;

/// <summary>Respuesta HTTP reducida a lo que necesitan los clientes (sin excepciones).</summary>
/// <param name="Estado">Codigo HTTP (nulo si no hubo respuesta).</param>
/// <param name="Cuerpo">Cuerpo.</param>
/// <param name="Fecha">Cabecera Date del servidor.</param>
/// <param name="Espera">Retry-After si lo hay.</param>
/// <param name="Fallo">Fallo de transporte controlado.</param>
internal sealed record RespuestaHttp(HttpStatusCode? Estado, string Cuerpo, DateTimeOffset? Fecha, TimeSpan? Espera, ResultadoFuente? Fallo)
{
    /// <summary>Convierte un fallo de transporte o un codigo de error en una respuesta de fuente (nulo si es un 2xx).</summary>
    /// <typeparam name="T">Tipo de dato.</typeparam>
    /// <returns>Respuesta de fuente o nulo si hay cuerpo util.</returns>
    public RespuestaFuente<T>? ComoError<T>()
    {
        if (Fallo is not null)
        {
            return RespuestaFuente<T>.Sin(Fallo.Value, Fallo == ResultadoFuente.SinRespuesta ? "sin_conexion" : null, Espera, Fecha);
        }

        return Estado switch
        {
            HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable when Espera is not null || Estado == HttpStatusCode.TooManyRequests => RespuestaFuente<T>.Sin(ResultadoFuente.Limitado, "limite_del_servicio", Espera ?? TimeSpan.FromMinutes(1), Fecha),
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => RespuestaFuente<T>.Sin(ResultadoFuente.CredencialesRechazadas, "credenciales_rechazadas", null, Fecha),
            >= HttpStatusCode.InternalServerError => RespuestaFuente<T>.Sin(ResultadoFuente.SinRespuesta, "error_del_servidor", null, Fecha),
            HttpStatusCode.NotFound => RespuestaFuente<T>.Sin(ResultadoFuente.NoEncontrado, "no_encontrado", null, Fecha),
            _ when Estado is null || (int)Estado < 200 || (int)Estado >= 300 => RespuestaFuente<T>.Sin(ResultadoFuente.FormatoNoReconocido, "estado_http_inesperado", null, Fecha),
            _ => null
        };
    }
}

/// <summary>Ayudas HTTP comunes: nunca se registra la direccion (puede llevar credenciales) ni se propaga el texto de las excepciones.</summary>
internal static class AyudaHttp
{
    /// <summary>Nombre y version de la aplicacion en el User-Agent (sin datos personales).</summary>
    public const string UserAgent = "RadioAficionado/1.0";

    /// <summary>Prepara un cliente HTTP con el User-Agent y el tiempo de espera.</summary>
    /// <param name="http">Cliente.</param>
    /// <param name="segundos">Tiempo de espera.</param>
    public static void Preparar(HttpClient http, int segundos)
    {
        http.Timeout = TimeSpan.FromSeconds(segundos);
        if (!http.DefaultRequestHeaders.UserAgent.Any())
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        }
    }

    /// <summary>Hace un GET y devuelve la respuesta reducida.</summary>
    /// <param name="http">Cliente.</param>
    /// <param name="uri">Destino.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Respuesta.</returns>
    public static async Task<RespuestaHttp> GetAsync(HttpClient http, Uri uri, CancellationToken ct)
    {
        try
        {
            using HttpResponseMessage r = await http.GetAsync(uri, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            string cuerpo = r.IsSuccessStatusCode ? await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false) : string.Empty;
            return new RespuestaHttp(r.StatusCode, cuerpo, r.Headers.Date, r.Headers.RetryAfter?.Delta ?? (r.Headers.RetryAfter?.Date is DateTimeOffset d ? d - DateTimeOffset.UtcNow : null), null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new RespuestaHttp(null, string.Empty, null, null, ResultadoFuente.SinRespuesta);
        }
        catch (HttpRequestException)
        {
            return new RespuestaHttp(null, string.Empty, null, null, ResultadoFuente.SinRespuesta);
        }
    }

    /// <summary>Lee un elemento por nombre local (ignora el espacio de nombres XML).</summary>
    /// <param name="raiz">Raiz.</param>
    /// <param name="nombre">Nombre local.</param>
    /// <returns>Texto recortado o nulo.</returns>
    public static string? Texto(XElement raiz, string nombre)
    {
        string? v = raiz.Descendants().FirstOrDefault(e => string.Equals(e.Name.LocalName, nombre, StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    /// <summary>Convierte a entero si es posible.</summary>
    /// <param name="texto">Texto.</param>
    /// <returns>Entero o nulo.</returns>
    public static int? Entero(string? texto) => int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : null;

    /// <summary>Interpreta un documento XML; nulo si no es valido (sin resolver entidades externas).</summary>
    /// <param name="xml">Texto XML.</param>
    /// <returns>Documento o nulo.</returns>
    public static XDocument? CargarXml(string xml)
    {
        try
        {
            XmlReaderSettings s = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using StringReader sr = new(xml);
            using XmlReader xr = XmlReader.Create(sr, s);
            return XDocument.Load(xr);
        }
        catch (XmlException)
        {
            return null;
        }
    }
}

/// <summary>Cliente de datos de indicativo de QRZ.com (XML con clave de sesion; la sesion se renueva sola una vez). Formato y limites: no verificados contra la documentacion actual.</summary>
public sealed class ClienteQrz : IFuenteIndicativos, IFuenteConSesion
{
    /// <summary>Direccion fija del servicio (las credenciales nunca viajan a otra).</summary>
    public const string UrlBase = "https://xmldata.qrz.com/xml/current/";

    private readonly HttpClient _http;
    private readonly IAlmacenCredenciales _almacen;
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly TimeProvider _reloj;
    private readonly SemaphoreSlim _sesion = new(1, 1);
    private string? _clave;

    /// <summary>Crea el cliente. El HttpClient debe registrarse SIN registradores de peticiones.</summary>
    /// <param name="http">Cliente HTTP.</param>
    /// <param name="almacen">Almacen cifrado de credenciales.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="reloj">Reloj inyectable (por defecto el del sistema); permite tests con reloj fijo.</param>
    public ClienteQrz(HttpClient http, IAlmacenCredenciales almacen, IConfiguracionServiciosLinea configuracion, TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        AyudaHttp.Preparar(_http, 6);
    }

    /// <inheritdoc />
    public FuenteServicioLinea Fuente => FuenteServicioLinea.Qrz;

    /// <inheritdoc />
    public void CerrarSesion() => _clave = null;

    /// <inheritdoc />
    public async Task<RespuestaFuente<string>> ProbarAsync(CancellationToken ct = default)
    {
        _clave = null;
        RespuestaFuente<string> r = await IniciarSesionAsync(ct).ConfigureAwait(false);
        return r;
    }

    /// <inheritdoc />
    public async Task<RespuestaFuente<DatosIndicativo>> ConsultarAsync(string indicativo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(indicativo))
        {
            return RespuestaFuente<DatosIndicativo>.Sin(ResultadoFuente.NoEncontrado, "indicativo_vacio");
        }

        for (int intento = 0; intento < 2; intento++)
        {
            if (_clave is null)
            {
                RespuestaFuente<string> login = await IniciarSesionAsync(ct).ConfigureAwait(false);
                if (login.Resultado != ResultadoFuente.Ok)
                {
                    return RespuestaFuente<DatosIndicativo>.Sin(login.Resultado, login.Mensaje, login.EsperaSugerida, login.FechaServidor);
                }
            }

            Uri uri = new(UrlBase + "?s=" + Uri.EscapeDataString(_clave!) + ";callsign=" + Uri.EscapeDataString(indicativo));
            RespuestaHttp http = await AyudaHttp.GetAsync(_http, uri, ct).ConfigureAwait(false);
            RespuestaFuente<DatosIndicativo>? error = http.ComoError<DatosIndicativo>();
            if (error is not null)
            {
                return error;
            }

            (ResultadoFuente res, DatosIndicativo? datos, string? mensaje, string? clave) = Interpretar(http.Cuerpo, indicativo, _reloj.GetUtcNow());
            if (res == ResultadoFuente.SinRespuesta && mensaje == "sesion_caducada" && intento == 0)
            {
                _clave = null;
                continue;
            }

            if (clave is not null)
            {
                _clave = clave;
            }

            return new RespuestaFuente<DatosIndicativo>(res, datos, null, http.Fecha, mensaje);
        }

        return RespuestaFuente<DatosIndicativo>.Sin(ResultadoFuente.CredencialesRechazadas, "sesion_no_renovada");
    }

    /// <summary>Interpreta una respuesta XML de QRZ (publico para probarlo con respuestas de ejemplo).</summary>
    /// <param name="xml">Cuerpo.</param>
    /// <param name="indicativo">Indicativo consultado.</param>
    /// <param name="ahora">Hora.</param>
    /// <returns>Resultado, datos, motivo y clave de sesion si la respuesta la trae.</returns>
    public static (ResultadoFuente Resultado, DatosIndicativo? Datos, string? Mensaje, string? Clave) Interpretar(string xml, string indicativo, DateTimeOffset ahora)
    {
        XDocument? doc = AyudaHttp.CargarXml(xml);
        if (doc?.Root is null || !string.Equals(doc.Root.Name.LocalName, "QRZDatabase", StringComparison.OrdinalIgnoreCase))
        {
            return (ResultadoFuente.FormatoNoReconocido, null, "formato_no_reconocido", null);
        }

        string? clave = AyudaHttp.Texto(doc.Root, "Key");
        string? error = AyudaHttp.Texto(doc.Root, "Error");
        if (error is not null)
        {
            string e = error.ToLowerInvariant();
            if (e.Contains("not found", StringComparison.Ordinal))
            {
                return (ResultadoFuente.NoEncontrado, null, "no_encontrado", clave);
            }

            if (e.Contains("password", StringComparison.Ordinal) || e.Contains("username", StringComparison.Ordinal) || e.Contains("incorrect", StringComparison.Ordinal))
            {
                return (ResultadoFuente.CredencialesRechazadas, null, "credenciales_rechazadas", null);
            }

            if (e.Contains("timeout", StringComparison.Ordinal) || e.Contains("invalid session", StringComparison.Ordinal))
            {
                return (ResultadoFuente.SinRespuesta, null, "sesion_caducada", null);
            }

            return (ResultadoFuente.FormatoNoReconocido, null, "error_no_reconocido", clave);
        }

        XElement? c = doc.Root.Descendants().FirstOrDefault(x => string.Equals(x.Name.LocalName, "Callsign", StringComparison.OrdinalIgnoreCase));
        if (c is null)
        {
            return clave is not null ? (ResultadoFuente.Ok, null, null, clave) : (ResultadoFuente.FormatoNoReconocido, null, "sin_datos", null);
        }

        string nombre = string.Join(' ', new[] { AyudaHttp.Texto(c, "fname"), AyudaHttp.Texto(c, "name") }.Where(x => x is not null));
        DatosIndicativo datos = new(
            (AyudaHttp.Texto(c, "call") ?? indicativo).ToUpperInvariant(),
            nombre.Length == 0 ? null : nombre,
            AyudaHttp.Texto(c, "addr2"),
            AyudaHttp.Texto(c, "country"),
            AyudaHttp.Texto(c, "grid"),
            AyudaHttp.Entero(AyudaHttp.Texto(c, "cqzone")),
            AyudaHttp.Entero(AyudaHttp.Texto(c, "ituzone")),
            AyudaHttp.Texto(c, "iota"),
            AyudaHttp.Texto(c, "state"),
            AyudaHttp.Texto(c, "qslmgr"),
            null,
            "QRZ.com",
            ahora,
            false,
            AyudaHttp.Texto(c, "addr1"),
            AyudaHttp.Texto(c, "email"));
        return (ResultadoFuente.Ok, datos, null, clave);
    }

    private async Task<RespuestaFuente<string>> IniciarSesionAsync(CancellationToken ct)
    {
        await _sesion.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            AjustesServiciosLinea cfg = _configuracion.Actual;
            if (string.IsNullOrWhiteSpace(cfg.UsuarioQrz))
            {
                return RespuestaFuente<string>.Sin(ResultadoFuente.NoDisponible, "sin_credenciales");
            }

            string? password = await _almacen.ObtenerAsync(ServicioExterno.Qrz, cfg.UsuarioQrz, GestorCredencialesServiciosLinea.NombrePassword, ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(password))
            {
                return RespuestaFuente<string>.Sin(ResultadoFuente.NoDisponible, "sin_credenciales");
            }

            Uri uri = new(UrlBase + "?username=" + Uri.EscapeDataString(cfg.UsuarioQrz) + ";password=" + Uri.EscapeDataString(password) + ";agent=" + Uri.EscapeDataString(AyudaHttp.UserAgent));
            RespuestaHttp http = await AyudaHttp.GetAsync(_http, uri, ct).ConfigureAwait(false);
            RespuestaFuente<string>? error = http.ComoError<string>();
            if (error is not null)
            {
                return error;
            }

            (ResultadoFuente res, _, string? mensaje, string? clave) = Interpretar(http.Cuerpo, string.Empty, _reloj.GetUtcNow());
            if (res == ResultadoFuente.Ok && clave is not null)
            {
                _clave = clave;
                return new RespuestaFuente<string>(ResultadoFuente.Ok, "ok", null, http.Fecha);
            }

            return RespuestaFuente<string>.Sin(res == ResultadoFuente.Ok ? ResultadoFuente.FormatoNoReconocido : res, mensaje, null, http.Fecha);
        }
        finally
        {
            _sesion.Release();
        }
    }
}

/// <summary>Cliente de datos de indicativo de HamQTH (XML con identificador de sesion). Formato y limites: no verificados contra la documentacion actual.</summary>
public sealed class ClienteHamQth : IFuenteIndicativos, IFuenteConSesion
{
    /// <summary>Direccion fija del servicio.</summary>
    public const string UrlBase = "https://www.hamqth.com/xml.php";

    private readonly HttpClient _http;
    private readonly IAlmacenCredenciales _almacen;
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly TimeProvider _reloj;
    private readonly SemaphoreSlim _sesion = new(1, 1);
    private string? _id;

    /// <summary>Crea el cliente. El HttpClient debe registrarse SIN registradores de peticiones.</summary>
    /// <param name="http">Cliente HTTP.</param>
    /// <param name="almacen">Almacen cifrado.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="reloj">Reloj inyectable (por defecto el del sistema); permite tests con reloj fijo.</param>
    public ClienteHamQth(HttpClient http, IAlmacenCredenciales almacen, IConfiguracionServiciosLinea configuracion, TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        AyudaHttp.Preparar(_http, 6);
    }

    /// <inheritdoc />
    public FuenteServicioLinea Fuente => FuenteServicioLinea.HamQth;

    /// <inheritdoc />
    public void CerrarSesion() => _id = null;

    /// <inheritdoc />
    public async Task<RespuestaFuente<string>> ProbarAsync(CancellationToken ct = default)
    {
        _id = null;
        return await IniciarSesionAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<RespuestaFuente<DatosIndicativo>> ConsultarAsync(string indicativo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(indicativo))
        {
            return RespuestaFuente<DatosIndicativo>.Sin(ResultadoFuente.NoEncontrado, "indicativo_vacio");
        }

        for (int intento = 0; intento < 2; intento++)
        {
            if (_id is null)
            {
                RespuestaFuente<string> login = await IniciarSesionAsync(ct).ConfigureAwait(false);
                if (login.Resultado != ResultadoFuente.Ok)
                {
                    return RespuestaFuente<DatosIndicativo>.Sin(login.Resultado, login.Mensaje, login.EsperaSugerida, login.FechaServidor);
                }
            }

            Uri uri = new(UrlBase + "?id=" + Uri.EscapeDataString(_id!) + "&callsign=" + Uri.EscapeDataString(indicativo) + "&prg=RadioAficionado");
            RespuestaHttp http = await AyudaHttp.GetAsync(_http, uri, ct).ConfigureAwait(false);
            RespuestaFuente<DatosIndicativo>? error = http.ComoError<DatosIndicativo>();
            if (error is not null)
            {
                return error;
            }

            (ResultadoFuente res, DatosIndicativo? datos, string? mensaje, string? id) = Interpretar(http.Cuerpo, indicativo, _reloj.GetUtcNow());
            if (res == ResultadoFuente.SinRespuesta && mensaje == "sesion_caducada" && intento == 0)
            {
                _id = null;
                continue;
            }

            return new RespuestaFuente<DatosIndicativo>(res, datos, null, http.Fecha, mensaje);
        }

        return RespuestaFuente<DatosIndicativo>.Sin(ResultadoFuente.CredencialesRechazadas, "sesion_no_renovada");
    }

    /// <summary>Interpreta una respuesta XML de HamQTH (publico para probarlo con respuestas de ejemplo).</summary>
    /// <param name="xml">Cuerpo.</param>
    /// <param name="indicativo">Indicativo consultado.</param>
    /// <param name="ahora">Hora.</param>
    /// <returns>Resultado, datos, motivo e identificador de sesion si lo trae.</returns>
    public static (ResultadoFuente Resultado, DatosIndicativo? Datos, string? Mensaje, string? SesionId) Interpretar(string xml, string indicativo, DateTimeOffset ahora)
    {
        XDocument? doc = AyudaHttp.CargarXml(xml);
        if (doc?.Root is null || !string.Equals(doc.Root.Name.LocalName, "HamQTH", StringComparison.OrdinalIgnoreCase))
        {
            return (ResultadoFuente.FormatoNoReconocido, null, "formato_no_reconocido", null);
        }

        string? id = AyudaHttp.Texto(doc.Root, "session_id");
        string? error = AyudaHttp.Texto(doc.Root, "error");
        if (error is not null)
        {
            string e = error.ToLowerInvariant();
            if (e.Contains("not found", StringComparison.Ordinal))
            {
                return (ResultadoFuente.NoEncontrado, null, "no_encontrado", null);
            }

            if (e.Contains("wrong user", StringComparison.Ordinal) || e.Contains("password", StringComparison.Ordinal))
            {
                return (ResultadoFuente.CredencialesRechazadas, null, "credenciales_rechazadas", null);
            }

            if (e.Contains("expired", StringComparison.Ordinal) || e.Contains("does not exist", StringComparison.Ordinal))
            {
                return (ResultadoFuente.SinRespuesta, null, "sesion_caducada", null);
            }

            return (ResultadoFuente.FormatoNoReconocido, null, "error_no_reconocido", null);
        }

        XElement? s = doc.Root.Descendants().FirstOrDefault(x => string.Equals(x.Name.LocalName, "search", StringComparison.OrdinalIgnoreCase));
        if (s is null)
        {
            return id is not null ? (ResultadoFuente.Ok, null, null, id) : (ResultadoFuente.FormatoNoReconocido, null, "sin_datos", null);
        }

        DatosIndicativo datos = new(
            (AyudaHttp.Texto(s, "callsign") ?? indicativo).ToUpperInvariant(),
            AyudaHttp.Texto(s, "adr_name") ?? AyudaHttp.Texto(s, "nick"),
            AyudaHttp.Texto(s, "adr_city"),
            AyudaHttp.Texto(s, "country"),
            AyudaHttp.Texto(s, "grid"),
            AyudaHttp.Entero(AyudaHttp.Texto(s, "cq")),
            AyudaHttp.Entero(AyudaHttp.Texto(s, "itu")),
            AyudaHttp.Texto(s, "iota"),
            AyudaHttp.Texto(s, "us_state"),
            AyudaHttp.Texto(s, "qsl_via"),
            AyudaHttp.Texto(s, "continent"),
            "HamQTH",
            ahora,
            false,
            AyudaHttp.Texto(s, "adr_street1"),
            AyudaHttp.Texto(s, "email"));
        return (ResultadoFuente.Ok, datos, null, id);
    }

    private async Task<RespuestaFuente<string>> IniciarSesionAsync(CancellationToken ct)
    {
        await _sesion.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            AjustesServiciosLinea cfg = _configuracion.Actual;
            if (string.IsNullOrWhiteSpace(cfg.UsuarioHamQth))
            {
                return RespuestaFuente<string>.Sin(ResultadoFuente.NoDisponible, "sin_credenciales");
            }

            string? password = await _almacen.ObtenerAsync(ServicioExterno.HamQth, cfg.UsuarioHamQth, GestorCredencialesServiciosLinea.NombrePassword, ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(password))
            {
                return RespuestaFuente<string>.Sin(ResultadoFuente.NoDisponible, "sin_credenciales");
            }

            Uri uri = new(UrlBase + "?u=" + Uri.EscapeDataString(cfg.UsuarioHamQth) + "&p=" + Uri.EscapeDataString(password));
            RespuestaHttp http = await AyudaHttp.GetAsync(_http, uri, ct).ConfigureAwait(false);
            RespuestaFuente<string>? error = http.ComoError<string>();
            if (error is not null)
            {
                return error;
            }

            (ResultadoFuente res, _, string? mensaje, string? id) = Interpretar(http.Cuerpo, string.Empty, _reloj.GetUtcNow());
            if (res == ResultadoFuente.Ok && id is not null)
            {
                _id = id;
                return new RespuestaFuente<string>(ResultadoFuente.Ok, "ok", null, http.Fecha);
            }

            return RespuestaFuente<string>.Sin(res == ResultadoFuente.Ok ? ResultadoFuente.FormatoNoReconocido : res, mensaje, null, http.Fecha);
        }
        finally
        {
            _sesion.Release();
        }
    }
}
