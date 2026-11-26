using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Salida HTTPS hacia <c>POST {url}/api/confirmaciones/sincronizar</c> de la Web publica, autenticada con la clave de API del relay
/// (cabecera <c>X-Api-Key</c>, guardada cifrada). La clave nunca se escribe en registros ni en la dirección.
/// </summary>
/// <remarks>Registro DI: cliente tipado (<c>AddHttpClient</c>) sin registro de peticiones.</remarks>
public sealed class PuertaConfirmacionesWebHttp : IPuertaConfirmacionesWeb
{
    /// <summary>Cuenta bajo la que el Servicio guarda la clave del relay (debe coincidir con <c>ResolutorClaveRelay.Cuenta</c>).</summary>
    public const string CuentaRelay = "relay-web";

    /// <summary>Nombre del secreto de la clave del relay (debe coincidir con <c>ResolutorClaveRelay.NombreSecreto</c>).</summary>
    public const string SecretoRelay = "claveapi";

    /// <summary>Ruta relativa del endpoint de la Web.</summary>
    public const string RutaEndpoint = "/api/confirmaciones/sincronizar";

    private static readonly JsonSerializerOptions _opcionesJson = CrearOpciones();

    private readonly HttpClient _http;
    private readonly IServicioConfiguracion _configuracion;
    private readonly IAlmacenCredenciales _almacen;

    /// <summary>
    /// Crea la puerta.
    /// </summary>
    /// <param name="http">Cliente HTTP.</param>
    /// <param name="configuracion">Configuración guardada (dirección de la Web).</param>
    /// <param name="almacen">Almacén cifrado de credenciales (clave del relay).</param>
    public PuertaConfirmacionesWebHttp(HttpClient http, IServicioConfiguracion configuracion, IAlmacenCredenciales almacen)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(almacen);

        _http = http;
        _configuracion = configuracion;
        _almacen = almacen;
    }

    /// <summary>Opciones JSON del contrato (camelCase, estados como texto). Las comparte la Web para recibirlo igual.</summary>
    /// <returns>Opciones nuevas.</returns>
    public static JsonSerializerOptions CrearOpciones()
    {
        JsonSerializerOptions opciones = new(JsonSerializerDefaults.Web);
        opciones.Converters.Add(new JsonStringEnumConverter());
        return opciones;
    }

    /// <summary>
    /// Valida una dirección base: HTTPS obligatorio salvo en localhost (la clave de API viaja en una cabecera).
    /// </summary>
    /// <param name="url">Dirección candidata.</param>
    /// <param name="baseValida">Dirección normalizada, sin barra final.</param>
    /// <returns>True si es válida.</returns>
    public static bool TryNormalizarUrl(string? url, out Uri baseValida)
    {
        baseValida = null!;
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        bool permitida = uri.Scheme == Uri.UriSchemeHttps || (uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp);
        if (!permitida)
        {
            return false;
        }

        baseValida = new Uri(uri.GetLeftPart(UriPartial.Authority) + uri.AbsolutePath.TrimEnd('/'));
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> EstaConfiguradaAsync(CancellationToken ct)
    {
        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        if (!TryNormalizarUrl(completa.Confirmaciones.SincronizacionWeb.UrlServidor, out _))
        {
            return false;
        }

        string? clave = await _almacen.ObtenerAsync(ServicioExterno.RelayWeb, CuentaRelay, SecretoRelay, ct).ConfigureAwait(false);
        return !string.IsNullOrWhiteSpace(clave);
    }

    /// <inheritdoc />
    public async Task<RespuestaConfirmacionesWeb> EnviarAsync(IReadOnlyList<RegistroConfirmacionRemoto> registros, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(registros);
        if (registros.Count > SincronizacionWebConfirmaciones.TamanoMaximoLote)
        {
            throw new ArgumentException($"El lote supera {SincronizacionWebConfirmaciones.TamanoMaximoLote} registros.", nameof(registros));
        }

        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        if (!TryNormalizarUrl(completa.Confirmaciones.SincronizacionWeb.UrlServidor, out Uri baseUri))
        {
            throw new InvalidOperationException("La dirección de la Web no es válida (se exige HTTPS).");
        }

        string? clave = await _almacen.ObtenerAsync(ServicioExterno.RelayWeb, CuentaRelay, SecretoRelay, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(clave))
        {
            throw new InvalidOperationException("No hay clave de API del relay guardada.");
        }

        Uri destino = new(baseUri.ToString().TrimEnd('/') + RutaEndpoint);
        using HttpRequestMessage peticion = new(HttpMethod.Post, destino)
        {
            Content = JsonContent.Create(new SolicitudConfirmacionesWeb(registros), options: _opcionesJson)
        };
        peticion.Headers.Add("X-Api-Key", clave);

        using HttpResponseMessage respuesta = await _http.SendAsync(peticion, ct).ConfigureAwait(false);
        if (!respuesta.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"La Web respondió {(int)respuesta.StatusCode}.", null, respuesta.StatusCode);
        }

        RespuestaConfirmacionesWeb? cuerpo = await respuesta.Content
            .ReadFromJsonAsync<RespuestaConfirmacionesWeb>(_opcionesJson, ct)
            .ConfigureAwait(false);
        return cuerpo ?? throw new HttpRequestException("La respuesta de la Web está vacía.");
    }
}
