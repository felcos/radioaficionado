using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Movil;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>Estado de la sesion del telefono.</summary>
public enum EstadoSesion
{
    /// <summary>No hay sesion.</summary>
    SinSesion,

    /// <summary>Sesion iniciada.</summary>
    Activa,

    /// <summary>La sesion termino (revocada, caducada o contrasena cambiada): hay que iniciar sesion de nuevo.</summary>
    Caducada
}

/// <summary>Motivo del resultado de una operacion de sesion.</summary>
public enum MotivoSesion
{
    /// <summary>Correcto.</summary>
    Ninguno,

    /// <summary>Usuario o contrasena incorrectos (sin distinguir cual).</summary>
    Credenciales,

    /// <summary>Demasiados intentos o cuenta bloqueada temporalmente.</summary>
    Bloqueado,

    /// <summary>La app es demasiado antigua para el servidor.</summary>
    VersionAntigua,

    /// <summary>No hay red o el servidor no responde.</summary>
    Red,

    /// <summary>Certificado del servidor no valido: se rechaza sin opcion de continuar.</summary>
    Certificado,

    /// <summary>Direccion del servidor no valida.</summary>
    Servidor,

    /// <summary>Datos de entrada no validos.</summary>
    Datos
}

/// <summary>Resultado de iniciar sesion.</summary>
/// <param name="Exito">true si se inicio sesion.</param>
/// <param name="Motivo">Motivo si fallo.</param>
/// <param name="EsperaSegundos">Espera sugerida si esta bloqueado.</param>
/// <param name="AlmacenSeguroDisponible">false si la credencial no se pudo guardar (hay que iniciar sesion cada vez).</param>
public sealed record ResultadoSesion(bool Exito, MotivoSesion Motivo = MotivoSesion.Ninguno, int EsperaSegundos = 0, bool AlmacenSeguroDisponible = true);

/// <summary>Sesion del telefono con la web: login, renovacion transparente, ticket del hub y gestion de dispositivos.</summary>
public interface IServicioSesion
{
    /// <summary>Estado de la sesion.</summary>
    EstadoSesion Estado { get; }

    /// <summary>Servidor de la sesion (https).</summary>
    Uri? Servidor { get; }

    /// <summary>Identificador de la cuenta.</summary>
    string? UsuarioId { get; }

    /// <summary>Indicativo de la cuenta.</summary>
    string? Indicativo { get; }

    /// <summary>Identificador de este dispositivo.</summary>
    Guid? DispositivoId { get; }

    /// <summary>Se produce cuando la sesion termina de forma no pedida por el usuario (revocada, caducada...).</summary>
    event Action? SesionTerminada;

    /// <summary>Inicia sesion con la contrasena (que nunca se guarda) y guarda solo la credencial del dispositivo.</summary>
    /// <param name="servidor">Direccion del servidor.</param>
    /// <param name="usuario">Usuario o correo.</param>
    /// <param name="contrasena">Contrasena.</param>
    /// <param name="nombreDispositivo">Nombre del telefono.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoSesion> IniciarSesionAsync(string servidor, string usuario, string contrasena, string nombreDispositivo, CancellationToken ct = default);

    /// <summary>Recupera la sesion guardada en el almacen seguro y la renueva si hace falta.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si hay sesion activa.</returns>
    Task<bool> RestaurarAsync(CancellationToken ct = default);

    /// <summary>Token de acceso vigente (renovado de forma transparente), o null si no hay sesion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Token.</returns>
    Task<string?> ObtenerTokenAsync(CancellationToken ct = default);

    /// <summary>Pide un ticket de un solo uso para conectar con el hub.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Ticket o null.</returns>
    Task<TicketHubMovil?> ObtenerTicketHubAsync(CancellationToken ct = default);

    /// <summary>Cierra la sesion: revoca este dispositivo en el servidor y borra la credencial del telefono.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task CerrarSesionAsync(CancellationToken ct = default);

    /// <summary>Lista los dispositivos de la cuenta.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivos o null si fallo.</returns>
    Task<IReadOnlyList<DispositivoMovilDto>?> ListarDispositivosAsync(CancellationToken ct = default);

    /// <summary>Revoca un dispositivo. Si es el actual, la sesion termina.</summary>
    /// <param name="id">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si se reovoco.</returns>
    Task<bool> RevocarDispositivoAsync(Guid id, CancellationToken ct = default);

    /// <summary>Cierra la sesion en todos los dispositivos (incluido este).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si se hizo.</returns>
    Task<bool> RevocarTodosAsync(CancellationToken ct = default);

    /// <summary>Registra o da de baja el identificador push de este telefono.</summary>
    /// <param name="tokenPush">Identificador o null para dar de baja.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si se registro.</returns>
    Task<bool> RegistrarPushAsync(string? tokenPush, CancellationToken ct = default);
}

/// <summary>Datos que se guardan en el almacen seguro: la credencial del dispositivo, nunca la contrasena.</summary>
/// <param name="Servidor">Servidor.</param>
/// <param name="DispositivoId">Dispositivo.</param>
/// <param name="CredencialRenovacion">Credencial de renovacion vigente.</param>
/// <param name="UsuarioId">Cuenta.</param>
/// <param name="Indicativo">Indicativo.</param>
public sealed record CredencialGuardada(string Servidor, Guid DispositivoId, string CredencialRenovacion, string UsuarioId, string Indicativo);

/// <summary>Implementacion de <see cref="IServicioSesion"/> sobre HTTPS con el almacen seguro del telefono.</summary>
public sealed class ServicioSesionMovil : IServicioSesion, IDisposable
{
    private const string ClaveSesion = "sesion";
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly IAlmacenSeguroCredencial _almacen;
    private readonly ILogger<ServicioSesionMovil> _logger;
    private readonly TimeProvider _reloj;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private CredencialGuardada? _credencial;
    private string? _token;
    private DateTime _caducaTokenUtc;

    /// <inheritdoc />
    public event Action? SesionTerminada;

    /// <summary>Crea el servicio.</summary>
    /// <param name="http">Cliente HTTP (la validacion de certificados es la del sistema, sin excepciones).</param>
    /// <param name="almacen">Almacen seguro.</param>
    /// <param name="logger">Registro (nunca recibe contrasenas, credenciales ni tokens).</param>
    /// <param name="reloj">Reloj.</param>
    public ServicioSesionMovil(HttpClient http, IAlmacenSeguroCredencial almacen, ILogger<ServicioSesionMovil> logger, TimeProvider reloj)
    {
        _http = http;
        _almacen = almacen;
        _logger = logger;
        _reloj = reloj;
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    /// <inheritdoc />
    public EstadoSesion Estado { get; private set; } = EstadoSesion.SinSesion;

    /// <inheritdoc />
    public Uri? Servidor => _credencial is null ? null : new Uri(_credencial.Servidor);

    /// <inheritdoc />
    public string? UsuarioId => _credencial?.UsuarioId;

    /// <inheritdoc />
    public string? Indicativo => _credencial?.Indicativo;

    /// <inheritdoc />
    public Guid? DispositivoId => _credencial?.DispositivoId;

    /// <summary>
    /// Valida la direccion del servidor: debe ser https (salvo el propio telefono o el alias del emulador de Android para
    /// desarrollo). Nunca hay opcion de aceptar un certificado no valido.
    /// </summary>
    /// <param name="texto">Direccion escrita por el usuario.</param>
    /// <param name="direccion">Direccion normalizada (sin ruta, sin barra final).</param>
    /// <returns>true si es valida.</returns>
    public static bool ValidarServidor(string? texto, out Uri direccion)
    {
        direccion = new Uri("https://invalido.local");
        if (string.IsNullOrWhiteSpace(texto) || texto.Length > 200
            || !Uri.TryCreate(texto.Trim(), UriKind.Absolute, out Uri? uri)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        bool local = uri.IsLoopback || uri.Host == "10.0.2.2";
        if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && local))
        {
            return false;
        }

        direccion = new Uri(uri.GetLeftPart(UriPartial.Authority));
        return true;
    }

    /// <inheritdoc />
    public async Task<ResultadoSesion> IniciarSesionAsync(string servidor, string usuario, string contrasena, string nombreDispositivo, CancellationToken ct = default)
    {
        if (!ValidarServidor(servidor, out Uri direccion))
        {
            return new ResultadoSesion(false, MotivoSesion.Servidor);
        }

        string nombre = nombreDispositivo?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrEmpty(contrasena) || nombre.Length is < 1 or > 60)
        {
            return new ResultadoSesion(false, MotivoSesion.Datos);
        }

        try
        {
            SolicitudLoginMovil cuerpo = new(usuario.Trim(), contrasena, nombre, PlataformaActual(), InformacionApp.Version);
            using HttpResponseMessage respuesta = await _http.PostAsJsonAsync(new Uri(direccion, "api/movil/login"), cuerpo, _json, ct).ConfigureAwait(false);
            switch (respuesta.StatusCode)
            {
                case HttpStatusCode.OK:
                    RespuestaSesionMovil? sesion = await respuesta.Content.ReadFromJsonAsync<RespuestaSesionMovil>(_json, ct).ConfigureAwait(false);
                    if (sesion is null)
                    {
                        return new ResultadoSesion(false, MotivoSesion.Red);
                    }

                    bool guardada = await AplicarSesionAsync(direccion, sesion, ct).ConfigureAwait(false);
                    return new ResultadoSesion(true, AlmacenSeguroDisponible: guardada);
                case HttpStatusCode.TooManyRequests:
                    return new ResultadoSesion(false, MotivoSesion.Bloqueado, LeerEspera(respuesta));
                case (HttpStatusCode)426:
                    return new ResultadoSesion(false, MotivoSesion.VersionAntigua);
                case HttpStatusCode.BadRequest:
                    return new ResultadoSesion(false, MotivoSesion.Datos);
                default:
                    return new ResultadoSesion(false, MotivoSesion.Credenciales);
            }
        }
        catch (Exception ex) when (EsErrorDeRed(ex))
        {
            _logger.LogWarning("No se pudo contactar con el servidor al iniciar sesion ({Tipo})", ex.GetType().Name);
            return new ResultadoSesion(false, EsErrorDeCertificado(ex) ? MotivoSesion.Certificado : MotivoSesion.Red);
        }
    }

    private static int LeerEspera(HttpResponseMessage respuesta)
    {
        RetryConditionHeaderValue? reintento = respuesta.Headers.RetryAfter;
        return reintento?.Delta is TimeSpan delta ? (int)Math.Ceiling(delta.TotalSeconds) : 60;
    }

    private static string PlataformaActual() => OperatingSystem.IsIOS() ? "ios" : "android";

    private static bool EsErrorDeRed(Exception ex)
        => ex is HttpRequestException or TaskCanceledException or SocketException or AuthenticationException or JsonException;

    private static bool EsErrorDeCertificado(Exception ex)
    {
        for (Exception? actual = ex; actual is not null; actual = actual.InnerException)
        {
            if (actual is AuthenticationException)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Aplica una sesion recibida: guarda la credencial (si hay almacen seguro) y recuerda el token en memoria.</summary>
    private async Task<bool> AplicarSesionAsync(Uri servidor, RespuestaSesionMovil sesion, CancellationToken ct)
    {
        _credencial = new CredencialGuardada(servidor.ToString().TrimEnd('/'), sesion.DispositivoId, sesion.CredencialRenovacion, sesion.UsuarioId, sesion.Indicativo);
        _token = sesion.TokenAcceso;
        _caducaTokenUtc = sesion.CaducaTokenEn;
        Estado = EstadoSesion.Activa;
        if (!_almacen.Disponible)
        {
            return false;
        }

        return await _almacen.GuardarAsync(ClaveSesion, JsonSerializer.Serialize(_credencial, _json), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> RestaurarAsync(CancellationToken ct = default)
    {
        string? texto = await _almacen.LeerAsync(ClaveSesion, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        try
        {
            _credencial = JsonSerializer.Deserialize<CredencialGuardada>(texto, _json);
        }
        catch (JsonException)
        {
            _credencial = null;
        }

        if (_credencial is null || !ValidarServidor(_credencial.Servidor, out _))
        {
            _credencial = null;
            await _almacen.BorrarAsync(ClaveSesion, ct).ConfigureAwait(false);
            return false;
        }

        Estado = EstadoSesion.Activa;
        _caducaTokenUtc = DateTime.MinValue;
        // Sin red no se pierde la sesion: sigue activa y se renovara cuando vuelva la conexion. Solo una respuesta 401 la termina.
        await ObtenerTokenAsync(ct).ConfigureAwait(false);
        return Estado == EstadoSesion.Activa;
    }

    /// <inheritdoc />
    public async Task<string?> ObtenerTokenAsync(CancellationToken ct = default)
    {
        if (_credencial is null || Estado != EstadoSesion.Activa)
        {
            return null;
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_credencial is null)
            {
                return null;
            }

            if (_token is not null && _caducaTokenUtc - _reloj.GetUtcNow().UtcDateTime > TimeSpan.FromSeconds(60))
            {
                return _token;
            }

            return await RenovarAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _candado.Release();
        }
    }

    private async Task<string?> RenovarAsync(CancellationToken ct)
    {
        CredencialGuardada credencial = _credencial!;
        try
        {
            using HttpResponseMessage respuesta = await _http.PostAsJsonAsync(
                new Uri(new Uri(credencial.Servidor), "api/movil/renovar"),
                new SolicitudRenovarMovil(credencial.CredencialRenovacion, InformacionApp.Version), _json, ct).ConfigureAwait(false);

            if (respuesta.StatusCode == HttpStatusCode.OK)
            {
                RespuestaSesionMovil? sesion = await respuesta.Content.ReadFromJsonAsync<RespuestaSesionMovil>(_json, ct).ConfigureAwait(false);
                if (sesion is not null)
                {
                    await AplicarSesionAsync(new Uri(credencial.Servidor), sesion, ct).ConfigureAwait(false);
                    return _token;
                }

                return null;
            }

            if (respuesta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                await TerminarAsync(EstadoSesion.Caducada, ct).ConfigureAwait(false);
            }

            return null;
        }
        catch (Exception ex) when (EsErrorDeRed(ex))
        {
            // Sin red no se cierra la sesion: se reintentara cuando vuelva.
            _logger.LogWarning("No se pudo renovar la sesion por un fallo de red ({Tipo})", ex.GetType().Name);
            return null;
        }
    }

    private async Task TerminarAsync(EstadoSesion estado, CancellationToken ct)
    {
        _credencial = null;
        _token = null;
        Estado = estado;
        await _almacen.BorrarAsync(ClaveSesion, ct).ConfigureAwait(false);
        if (estado == EstadoSesion.Caducada)
        {
            SesionTerminada?.Invoke();
        }
    }

    private async Task<HttpResponseMessage?> ConTokenAsync(HttpMethod metodo, string ruta, object? cuerpo, CancellationToken ct)
    {
        string? token = await ObtenerTokenAsync(ct).ConfigureAwait(false);
        CredencialGuardada? credencial = _credencial;
        if (token is null || credencial is null)
        {
            return null;
        }

        using HttpRequestMessage peticion = new(metodo, new Uri(new Uri(credencial.Servidor), ruta));
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (cuerpo is not null)
        {
            peticion.Content = JsonContent.Create(cuerpo, options: _json);
        }

        try
        {
            HttpResponseMessage respuesta = await _http.SendAsync(peticion, ct).ConfigureAwait(false);
            if (respuesta.StatusCode == HttpStatusCode.Unauthorized)
            {
                await TerminarAsync(EstadoSesion.Caducada, ct).ConfigureAwait(false);
            }

            return respuesta;
        }
        catch (Exception ex) when (EsErrorDeRed(ex))
        {
            _logger.LogWarning("Fallo de red en {Ruta} ({Tipo})", ruta, ex.GetType().Name);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<TicketHubMovil?> ObtenerTicketHubAsync(CancellationToken ct = default)
    {
        using HttpResponseMessage? respuesta = await ConTokenAsync(HttpMethod.Post, "api/movil/ticket-hub", null, ct).ConfigureAwait(false);
        if (respuesta is null || !respuesta.IsSuccessStatusCode)
        {
            return null;
        }

        return await respuesta.Content.ReadFromJsonAsync<TicketHubMovil>(_json, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task CerrarSesionAsync(CancellationToken ct = default)
    {
        using HttpResponseMessage? respuesta = await ConTokenAsync(HttpMethod.Post, "api/movil/cerrar-sesion", null, ct).ConfigureAwait(false);
        await TerminarAsync(EstadoSesion.SinSesion, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispositivoMovilDto>?> ListarDispositivosAsync(CancellationToken ct = default)
    {
        using HttpResponseMessage? respuesta = await ConTokenAsync(HttpMethod.Get, "api/movil/dispositivos", null, ct).ConfigureAwait(false);
        if (respuesta is null || !respuesta.IsSuccessStatusCode)
        {
            return null;
        }

        return await respuesta.Content.ReadFromJsonAsync<List<DispositivoMovilDto>>(_json, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> RevocarDispositivoAsync(Guid id, CancellationToken ct = default)
    {
        bool esEste = id == _credencial?.DispositivoId;
        using HttpResponseMessage? respuesta = await ConTokenAsync(HttpMethod.Delete, "api/movil/dispositivos/" + id, null, ct).ConfigureAwait(false);
        bool hecho = respuesta is not null && respuesta.StatusCode == HttpStatusCode.NoContent;
        if (hecho && esEste)
        {
            await TerminarAsync(EstadoSesion.SinSesion, ct).ConfigureAwait(false);
        }

        return hecho;
    }

    /// <inheritdoc />
    public async Task<bool> RevocarTodosAsync(CancellationToken ct = default)
    {
        using HttpResponseMessage? respuesta = await ConTokenAsync(HttpMethod.Post, "api/movil/dispositivos/revocar-todos", null, ct).ConfigureAwait(false);
        bool hecho = respuesta is not null && respuesta.IsSuccessStatusCode;
        if (hecho)
        {
            await TerminarAsync(EstadoSesion.SinSesion, ct).ConfigureAwait(false);
        }

        return hecho;
    }

    /// <inheritdoc />
    public async Task<bool> RegistrarPushAsync(string? tokenPush, CancellationToken ct = default)
    {
        using HttpResponseMessage? respuesta = await ConTokenAsync(HttpMethod.Put, "api/movil/push", new SolicitudRegistroPush(tokenPush ?? string.Empty), ct).ConfigureAwait(false);
        return respuesta is not null && respuesta.StatusCode == HttpStatusCode.NoContent;
    }

    /// <inheritdoc />
    public void Dispose() => _candado.Dispose();
}
