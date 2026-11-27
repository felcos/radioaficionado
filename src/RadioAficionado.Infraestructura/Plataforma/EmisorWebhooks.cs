using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>Valida que una direccion de webhook sea local o de la red del usuario (nunca una direccion publica de Internet ni la de metadatos de la nube).</summary>
public static class ValidadorDestinoWebhook
{
    /// <summary>Comprueba el formato de la direccion (sin resolver nombres).</summary>
    /// <param name="url">Direccion.</param>
    /// <param name="uri">Direccion interpretada.</param>
    /// <returns>Motivo del rechazo, o <see cref="MotivoDestinoWebhook.Ninguno"/>.</returns>
    public static MotivoDestinoWebhook ValidarFormato(string? url, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? u) || (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps))
        {
            return MotivoDestinoWebhook.Formato;
        }

        // IsNullOrEmpty intencionado: UserInfo vacio es el unico caso valido; un valor con espacios debe rechazarse.
        if (!string.IsNullOrEmpty(u.UserInfo))
        {
            return MotivoDestinoWebhook.ConCredenciales;
        }

        uri = u;
        return MotivoDestinoWebhook.Ninguno;
    }

    /// <summary>Indica si una direccion IP es local o privada (bucle local, 10/8, 172.16/12, 192.168/16, fc00::/7, fe80::/10 y localhost IPv6).</summary>
    /// <param name="ip">Direccion.</param>
    /// <returns>True si es admisible como destino.</returns>
    public static bool EsLocalOPrivada(IPAddress ip)
    {
        ArgumentNullException.ThrowIfNull(ip);
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (IPAddress.IsLoopback(ip))
        {
            return true;
        }

        byte[] b = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            // 169.254.0.0/16 (enlace local, incluye 169.254.169.254 de los metadatos de la nube) NO se admite.
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return (b[0] & 0xFE) == 0xFC || ip.IsIPv6LinkLocal;
        }

        return false;
    }

    /// <summary>Valida la direccion completa: formato y que TODAS las IP a las que resuelve el nombre sean locales o privadas.</summary>
    /// <param name="url">Direccion.</param>
    /// <param name="resolver">Resolucion de nombres (nulo: DNS del sistema).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Motivo del rechazo o ninguno.</returns>
    public static async Task<MotivoDestinoWebhook> ValidarAsync(string? url, Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null, CancellationToken ct = default)
    {
        MotivoDestinoWebhook formato = ValidarFormato(url, out Uri? uri);
        if (formato != MotivoDestinoWebhook.Ninguno || uri is null)
        {
            return formato;
        }

        IPAddress[] ips;
        if (IPAddress.TryParse(uri.Host.Trim('[', ']'), out IPAddress? literal))
        {
            ips = [literal];
        }
        else
        {
            try
            {
                ips = await (resolver is null ? Dns.GetHostAddressesAsync(uri.Host, ct) : resolver(uri.Host, ct)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SocketException or ArgumentException)
            {
                return MotivoDestinoWebhook.NoResuelve;
            }
        }

        return ips.Length > 0 && ips.All(EsLocalOPrivada) ? MotivoDestinoWebhook.Ninguno : (ips.Length == 0 ? MotivoDestinoWebhook.NoResuelve : MotivoDestinoWebhook.NoLocal);
    }
}

/// <summary>
/// Emisor generico de eventos de la estacion a direcciones locales elegidas por el usuario, con firma HMAC-SHA256 del cuerpo, validacion del destino
/// (antes de configurarlo y antes de cada envio, contra la reasignacion de DNS), sin seguir redirecciones, reintentos con espera creciente y pausa tras
/// fallos repetidos. Los secretos de firma se guardan cifrados con la clave local (<see cref="IProtectorDatosLocales"/>), nunca en claro.
/// </summary>
public sealed class EmisorWebhooks : IEmisorWebhooks
{
    /// <summary>Nombre del fichero de destinos.</summary>
    public const string NombreFichero = "webhooks.json";

    /// <summary>Fallos consecutivos tras los cuales se pausa un destino.</summary>
    public const int FallosParaPausar = 5;

    /// <summary>Intentos por envio.</summary>
    public const int IntentosPorEnvio = 4;

    private static readonly TimeSpan _pausa = TimeSpan.FromMinutes(15);

    private readonly string _ruta;
    private readonly IProtectorDatosLocales _protector;
    private readonly HttpClient _http;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>>? _resolver;
    private readonly Func<DateTimeOffset> _reloj;
    private readonly IRegistroAuditoriaConfig? _auditoria;
    private readonly IServicioModoDemo? _demo;
    private readonly SemaphoreSlim _cerrojo = new(1, 1);
    private readonly int _concurrenciaMaxima;
    private readonly TimeSpan _tiempoMaximoPorDestino;

    /// <summary>Crea el emisor.</summary>
    /// <param name="carpetaDatos">Carpeta de datos.</param>
    /// <param name="protector">Protector de datos locales (cifra los secretos).</param>
    /// <param name="http">Cliente HTTP (nulo: uno sin redirecciones y con 5 s de limite).</param>
    /// <param name="esperar">Espera entre reintentos (nulo: <see cref="Task.Delay(TimeSpan, CancellationToken)"/>); las pruebas la sustituyen.</param>
    /// <param name="resolver">Resolucion de nombres (nulo: DNS del sistema).</param>
    /// <param name="reloj">Reloj (nulo: hora UTC).</param>
    /// <param name="auditoria">Registro de cambios (opcional).</param>
    /// <param name="demo">Modo demo (opcional): en demo o reproduccion no se envia nada a ningun destino.</param>
    /// <param name="concurrenciaMaxima">Destinos a los que se envia a la vez (por defecto 4).</param>
    /// <param name="tiempoMaximoPorDestino">Tiempo maximo total (con reintentos) por destino (nulo: 30 s).</param>
    public EmisorWebhooks(
        string carpetaDatos,
        IProtectorDatosLocales protector,
        HttpClient? http = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null,
        Func<DateTimeOffset>? reloj = null,
        IRegistroAuditoriaConfig? auditoria = null,
        IServicioModoDemo? demo = null,
        int concurrenciaMaxima = 4,
        TimeSpan? tiempoMaximoPorDestino = null)
    {
        _demo = demo;
        _concurrenciaMaxima = Math.Clamp(concurrenciaMaxima, 1, 32);
        _tiempoMaximoPorDestino = tiempoMaximoPorDestino is { } t && t > TimeSpan.Zero ? t : TimeSpan.FromSeconds(30);
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _ruta = Path.Combine(carpetaDatos, NombreFichero);
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
        _http = http ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(5) };
        _esperar = esperar ?? Task.Delay;
        _resolver = resolver;
        _reloj = reloj ?? (() => DateTimeOffset.UtcNow);
        _auditoria = auditoria;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DestinoWebhook>> ListarAsync(CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return Leer().Select(Publico).ToList();
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<(DestinoWebhook? Destino, MotivoDestinoWebhook Motivo, string? Secreto)> AnadirAsync(string url, IReadOnlyCollection<string> eventos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(eventos);
        MotivoDestinoWebhook motivo = await ValidadorDestinoWebhook.ValidarAsync(url, _resolver, ct).ConfigureAwait(false);
        if (motivo != MotivoDestinoWebhook.Ninguno)
        {
            return (null, motivo, null);
        }

        string secreto = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Registro registro = new()
        {
            Id = Guid.NewGuid().ToString("N")[..10],
            Url = url.Trim(),
            Eventos = eventos.Count == 0 ? ["*"] : eventos.Distinct(StringComparer.Ordinal).ToList(),
            Activo = true,
            SecretoProtegido = Convert.ToBase64String(_protector.Proteger("webhooks.secreto", Encoding.UTF8.GetBytes(secreto)))
        };

        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<Registro> lista = Leer();
            lista.Add(registro);
            FicheroJson.Escribir(_ruta, lista);
        }
        finally
        {
            _cerrojo.Release();
        }

        await Anotar("webhook", "Destino anadido " + registro.Id, ct).ConfigureAwait(false);
        return (Publico(registro), MotivoDestinoWebhook.Ninguno, secreto);
    }

    /// <inheritdoc />
    public async Task<bool> QuitarAsync(string id, CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        bool quitado;
        try
        {
            List<Registro> lista = Leer();
            quitado = lista.RemoveAll(r => r.Id == id) > 0;
            if (quitado)
            {
                FicheroJson.Escribir(_ruta, lista);
            }
        }
        finally
        {
            _cerrojo.Release();
        }

        if (quitado)
        {
            await Anotar("webhook", "Destino quitado " + id, ct).ConfigureAwait(false);
        }

        return quitado;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EntregaWebhook>> EmitirAsync(string evento, object datos, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(evento);
        if (_demo?.EsSimulado == true)
        {
            return [];
        }

        List<Registro> destinos;
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            destinos = Leer().Where(r => r.Activo && (r.Eventos.Contains("*") || r.Eventos.Contains(evento))).ToList();
        }
        finally
        {
            _cerrojo.Release();
        }

        // En paralelo con tope: un destino lento no retiene el envio a los demas; el orden del resultado es el de los destinos.
        using SemaphoreSlim tope = new(_concurrenciaMaxima, _concurrenciaMaxima);
        Task<EntregaWebhook>[] tareas = destinos.Select(async d =>
        {
            await tope.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                return await EntregarAsync(d, evento, datos, ct).ConfigureAwait(false);
            }
            finally
            {
                tope.Release();
            }
        }).ToArray();
        return await Task.WhenAll(tareas).ConfigureAwait(false);
    }

    /// <summary>Secretos de firma en claro, solo para que el saneador del diagnostico los oculte donde aparezcan. No se expone por la interfaz del servicio.</summary>
    /// <returns>Secretos.</returns>
    public IReadOnlyList<string> SecretosEnClaro() =>
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        Leer().Select(r => Descifrar(r)).Where(s => !string.IsNullOrEmpty(s)).Select(s => s!).ToList();

    private async Task<EntregaWebhook> EntregarAsync(Registro d, string evento, object datos, CancellationToken ct)
    {
        DateTimeOffset ahora = _reloj();
        if (d.PausadoHasta is not null && d.PausadoHasta > ahora)
        {
            return new EntregaWebhook(d.Id, false, 0, "pausado");
        }

        string? secreto = Descifrar(d);
        if (secreto is null || await ValidadorDestinoWebhook.ValidarAsync(d.Url, _resolver, ct).ConfigureAwait(false) != MotivoDestinoWebhook.Ninguno)
        {
            return new EntregaWebhook(d.Id, false, 0, "destino_invalido");
        }

        string cuerpo = JsonSerializer.Serialize(new { evento, fecha = ahora, datos }, FicheroJson.Compactas);
        int intentos = 0;
        bool entregado = false;
        TimeSpan espera = TimeSpan.FromSeconds(1);
        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(_tiempoMaximoPorDestino);
        CancellationToken ctDestino = limite.Token;
        while (intentos < IntentosPorEnvio && !entregado && !ctDestino.IsCancellationRequested)
        {
            intentos++;
            long marca = _reloj().ToUnixTimeSeconds();
            using HttpRequestMessage peticion = new(HttpMethod.Post, d.Url) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };
            peticion.Headers.Add(FirmaWebhook.CabeceraMarcaTiempo, marca.ToString(System.Globalization.CultureInfo.InvariantCulture));
            peticion.Headers.Add(FirmaWebhook.CabeceraFirma, FirmaWebhook.Firmar(secreto, marca, cuerpo));
            try
            {
                using HttpResponseMessage r = await _http.SendAsync(peticion, ctDestino).ConfigureAwait(false);
                entregado = r.IsSuccessStatusCode;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                entregado = false;
            }

            if (!entregado && intentos < IntentosPorEnvio)
            {
                try
                {
                    await _esperar(espera, ctDestino).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // Se agoto el tiempo maximo del destino: se da por fallido.
                    break;
                }

                espera *= 2;
            }
        }

        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<Registro> lista = Leer();
            Registro? actual = lista.FirstOrDefault(r => r.Id == d.Id);
            if (actual is not null)
            {
                actual.Fallos = entregado ? 0 : actual.Fallos + 1;
                actual.PausadoHasta = !entregado && actual.Fallos >= FallosParaPausar ? ahora + _pausa : (entregado ? null : actual.PausadoHasta);
                FicheroJson.Escribir(_ruta, lista);
            }
        }
        finally
        {
            _cerrojo.Release();
        }

        return new EntregaWebhook(d.Id, entregado, intentos, entregado ? "ok" : "fallo");
    }

    private string? Descifrar(Registro r)
    {
        // Un registro danado (base64 invalido) solo invalida su propio destino; no tumba el resto ni el saneador del diagnostico.
        try
        {
            byte[]? claro = _protector.Desproteger("webhooks.secreto", Convert.FromBase64String(r.SecretoProtegido));
            return claro is null ? null : Encoding.UTF8.GetString(claro);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private List<Registro> Leer() => FicheroJson.Leer<List<Registro>>(_ruta, () => []);

    private static DestinoWebhook Publico(Registro r) => new(r.Id, r.Url, r.Eventos.AsReadOnly(), r.Activo, r.Fallos, r.PausadoHasta);

    private Task Anotar(string tipo, string detalle, CancellationToken ct) => _auditoria is null ? Task.CompletedTask : _auditoria.RegistrarAsync(tipo, detalle, "interfaz", ct);

    private sealed class Registro
    {
        /// <summary>Identificador unico del webhook.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>URL de destino del webhook.</summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>Eventos a los que esta suscrito el webhook.</summary>
        public List<string> Eventos { get; set; } = [];

        /// <summary>Indica si el webhook esta activo.</summary>
        public bool Activo { get; set; }

        /// <summary>Fallos consecutivos de entrega acumulados.</summary>
        public int Fallos { get; set; }

        /// <summary>Instante hasta el que el webhook esta pausado por fallos, o nulo si no lo esta.</summary>
        public DateTimeOffset? PausadoHasta { get; set; }

        /// <summary>Secreto de firma del webhook, protegido (cifrado) en disco.</summary>
        public string SecretoProtegido { get; set; } = string.Empty;
    }
}
