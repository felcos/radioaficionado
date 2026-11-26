using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Dominio.Movil;

namespace RadioAficionado.Web.Servicios.Movil;

/// <summary>Opciones de la autenticacion movil (seccion <c>Movil</c> de la configuracion).</summary>
public sealed class OpcionesMovil
{
    /// <summary>Nombre de la seccion.</summary>
    public const string Seccion = "Movil";

    /// <summary>Version minima de la app admitida.</summary>
    public string VersionMinimaApp { get; set; } = "1.0.0";

    /// <summary>Enlace de actualizacion que se devuelve con el 426 (vacio si no hay).</summary>
    public string UrlActualizacion { get; set; } = string.Empty;

    /// <summary>Maximo de dispositivos activos por usuario.</summary>
    public int MaxDispositivosPorUsuario { get; set; } = 10;

    /// <summary>Duracion del token de acceso en minutos.</summary>
    public int DuracionTokenMinutos { get; set; } = 15;

    /// <summary>Dias de inactividad tras los que caduca el dispositivo.</summary>
    public int DiasInactividad { get; set; } = 30;

    /// <summary>Tope absoluto en dias desde el alta.</summary>
    public int DiasAbsolutos { get; set; } = 90;

    /// <summary>Ventana de gracia de la rotacion en segundos.</summary>
    public int GraciaRotacionSegundos { get; set; } = 60;

    /// <summary>Intentos de inicio de sesion por minuto y direccion.</summary>
    public int LoginPorMinutoYDireccion { get; set; } = 10;

    /// <summary>Segundos de validez del ticket del hub.</summary>
    public int SegundosTicketHub { get; set; } = 30;

    /// <summary>Cada cuantos segundos el vigilante revisa las conexiones abiertas (cierra las de dispositivos ya no vigentes).</summary>
    public int SegundosVigilancia { get; set; } = 5;
}

/// <summary>Identidad de un dispositivo en el token y el ticket.</summary>
public static class ClaimsMovil
{
    /// <summary>Claim con el identificador del dispositivo.</summary>
    public const string DispositivoId = "dispositivo_id";

    /// <summary>Claim con el sello de seguridad de la cuenta al emitir.</summary>
    public const string Sello = "sello";

    /// <summary>Obtiene el dispositivo del usuario autenticado, o null si es una sesion de navegador.</summary>
    /// <param name="usuario">Usuario autenticado.</param>
    /// <returns>Identificador o null.</returns>
    public static Guid? ObtenerDispositivo(ClaimsPrincipal? usuario)
    {
        string? valor = usuario?.FindFirst(DispositivoId)?.Value;
        return Guid.TryParse(valor, out Guid id) ? id : null;
    }
}

/// <summary>Protege y desprotege el token de acceso con Data Protection (mismo mecanismo que el token Bearer de ASP.NET Core).</summary>
public sealed class FormatoTokenMovil
{
    private readonly TicketDataFormat _formato;

    /// <summary>Crea el formato sobre el proveedor de proteccion de datos.</summary>
    /// <param name="proveedor">Proveedor de Data Protection.</param>
    public FormatoTokenMovil(IDataProtectionProvider proveedor)
    {
        _formato = new TicketDataFormat(proveedor.CreateProtector("RadioAficionado.Movil.TokenAcceso.v1"));
    }

    /// <summary>Protege un ticket.</summary>
    /// <param name="ticket">Ticket con la identidad y la caducidad.</param>
    /// <returns>Texto opaco.</returns>
    public string Proteger(AuthenticationTicket ticket) => _formato.Protect(ticket);

    /// <summary>Desprotege un token; null si esta manipulado o no es valido.</summary>
    /// <param name="token">Token recibido.</param>
    /// <returns>Ticket o null.</returns>
    public AuthenticationTicket? Desproteger(string token) => _formato.Unprotect(token);
}

/// <summary>Registro en memoria de los dispositivos revocados (consulta rapida en cada peticion y comando).</summary>
public sealed class RegistroDispositivosRevocados
{
    private readonly ConcurrentDictionary<Guid, DateTime> _revocados = new();

    /// <summary>Evento al revocar un dispositivo.</summary>
    public event Action<Guid>? Revocado;

    /// <summary>Marca un dispositivo como revocado.</summary>
    /// <param name="dispositivoId">Dispositivo.</param>
    public void Marcar(Guid dispositivoId)
    {
        _revocados[dispositivoId] = DateTime.UtcNow;
        Revocado?.Invoke(dispositivoId);
    }

    /// <summary>true si el dispositivo se revoco en este proceso.</summary>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <returns>true si esta revocado.</returns>
    public bool EstaRevocado(Guid dispositivoId) => _revocados.ContainsKey(dispositivoId);
}

/// <summary>Conexiones abiertas del hub por dispositivo, para cerrarlas al revocar.</summary>
public sealed class RegistroConexionesMovil
{
    private readonly ConcurrentDictionary<string, (Guid Dispositivo, string Usuario, HubCallerContext Contexto)> _conexiones = new();

    /// <summary>Anota una conexion.</summary>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="contexto">Contexto de la conexion.</param>
    public void Registrar(Guid dispositivoId, string usuarioId, HubCallerContext contexto)
    {
        _conexiones[contexto.ConnectionId] = (dispositivoId, usuarioId, contexto);
    }

    /// <summary>Quita una conexion.</summary>
    /// <param name="connectionId">Conexion.</param>
    public void Quitar(string connectionId) => _conexiones.TryRemove(connectionId, out _);

    /// <summary>Dispositivos con alguna conexion abierta.</summary>
    /// <returns>Instantanea (dispositivo, usuario).</returns>
    public IReadOnlyList<(Guid Dispositivo, string Usuario)> Dispositivos()
        => _conexiones.Values.Select(v => (v.Dispositivo, v.Usuario)).Distinct().ToList();

    /// <summary>Numero de conexiones abiertas.</summary>
    public int Cantidad => _conexiones.Count;

    /// <summary>Cierra todas las conexiones de un dispositivo.</summary>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <returns>Conexiones cerradas.</returns>
    public int Abortar(Guid dispositivoId)
    {
        int cerradas = 0;
        foreach (KeyValuePair<string, (Guid Dispositivo, string Usuario, HubCallerContext Contexto)> par in _conexiones.ToArray())
        {
            if (par.Value.Dispositivo == dispositivoId)
            {
                par.Value.Contexto.Abort();
                _conexiones.TryRemove(par.Key, out _);
                cerradas++;
            }
        }

        return cerradas;
    }
}

/// <summary>Suscripciones de espectro y decodificaciones de cada conexion. Los navegadores quedan suscritos por defecto.</summary>
public sealed class RegistroSuscripciones
{
    private readonly ConcurrentDictionary<string, Suscripcion> _porConexion = new();

    private sealed record Suscripcion(string Usuario, bool Espectro, bool Bajo, bool Decodificaciones);

    /// <summary>Alta de un navegador: espectro normal y decodificaciones.</summary>
    /// <param name="connectionId">Conexion.</param>
    /// <param name="usuarioId">Usuario.</param>
    public void SuscribirPorDefecto(string connectionId, string usuarioId)
        => _porConexion[connectionId] = new Suscripcion(usuarioId, true, false, true);

    /// <summary>Alta de un movil: sin suscripciones hasta que las pida.</summary>
    /// <param name="connectionId">Conexion.</param>
    /// <param name="usuarioId">Usuario.</param>
    public void SinSuscripciones(string connectionId, string usuarioId)
        => _porConexion[connectionId] = new Suscripcion(usuarioId, false, false, false);

    /// <summary>Cambia la suscripcion de espectro.</summary>
    /// <param name="connectionId">Conexion.</param>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="peticion">Peticion (tasa 1 a 10).</param>
    public void EstablecerEspectro(string connectionId, string usuarioId, SuscripcionEspectro peticion)
    {
        int lineas = Math.Clamp(peticion.LineasPorSegundo, 1, 10);
        SuscripcionEspectro limpia = peticion with { LineasPorSegundo = lineas };
        _porConexion.AddOrUpdate(
            connectionId,
            _ => new Suscripcion(usuarioId, limpia.Activa, limpia.EsBajoConsumo, false),
            (_, actual) => actual with { Espectro = limpia.Activa, Bajo = limpia.EsBajoConsumo });
    }

    /// <summary>Cambia la suscripcion de decodificaciones.</summary>
    /// <param name="connectionId">Conexion.</param>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="activa">true para recibirlas.</param>
    public void EstablecerDecodificaciones(string connectionId, string usuarioId, bool activa)
    {
        _porConexion.AddOrUpdate(
            connectionId,
            _ => new Suscripcion(usuarioId, false, false, activa),
            (_, actual) => actual with { Decodificaciones = activa });
    }

    /// <summary>Quita una conexion.</summary>
    /// <param name="connectionId">Conexion.</param>
    public void Quitar(string connectionId) => _porConexion.TryRemove(connectionId, out _);

    /// <summary>Conexiones del usuario suscritas al espectro en un nivel.</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="bajoConsumo">true para el nivel de bajo consumo.</param>
    /// <returns>Identificadores de conexion.</returns>
    public IReadOnlyList<string> ConexionesEspectro(string usuarioId, bool bajoConsumo)
        => _porConexion.Where(p => p.Value.Usuario == usuarioId && p.Value.Espectro && p.Value.Bajo == bajoConsumo).Select(p => p.Key).ToList();

    /// <summary>Conexiones del usuario suscritas a decodificaciones.</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <returns>Identificadores de conexion.</returns>
    public IReadOnlyList<string> ConexionesDecodificaciones(string usuarioId)
        => _porConexion.Where(p => p.Value.Usuario == usuarioId && p.Value.Decodificaciones).Select(p => p.Key).ToList();
}

/// <summary>Reduce la resolucion de una linea de espectro conservando los maximos (nivel de bajo consumo).</summary>
public static class ReductorEspectro
{
    /// <summary>Numero maximo de bins del nivel de bajo consumo.</summary>
    public const int MaxBinsBajoConsumo = 512;

    /// <summary>Reduce la linea a como mucho <paramref name="maxBins"/> bins (maximo de cada grupo).</summary>
    /// <param name="linea">Linea original.</param>
    /// <param name="maxBins">Bins maximos.</param>
    /// <returns>Linea reducida (la misma si ya cabe).</returns>
    public static LineaEspectroRemotaDto Reducir(LineaEspectroRemotaDto linea, int maxBins = MaxBinsBajoConsumo)
    {
        byte[] origen = linea.MagnitudesComprimidas ?? Array.Empty<byte>();
        if (origen.Length <= maxBins || maxBins <= 0)
        {
            return linea;
        }

        int factor = (int)Math.Ceiling(origen.Length / (double)maxBins);
        int total = (origen.Length + factor - 1) / factor;
        byte[] destino = new byte[total];
        for (int i = 0; i < total; i++)
        {
            byte maximo = 0;
            int fin = Math.Min(origen.Length, (i + 1) * factor);
            for (int j = i * factor; j < fin; j++)
            {
                maximo = Math.Max(maximo, origen[j]);
            }

            destino[i] = maximo;
        }

        return linea with { MagnitudesComprimidas = destino, ResolucionHz = linea.ResolucionHz * factor };
    }
}

/// <summary>Tickets de un solo uso para conectar con el hub sin poner el token en la URL.</summary>
public sealed class TicketsHub
{
    private readonly ConcurrentDictionary<string, (string Usuario, string Nombre, Guid Dispositivo, string Sello, DateTimeOffset Caduca)> _tickets = new();
    private readonly TimeProvider _reloj;
    private readonly int _segundos;

    /// <summary>Crea el almacen.</summary>
    /// <param name="reloj">Reloj.</param>
    /// <param name="segundos">Validez en segundos.</param>
    public TicketsHub(TimeProvider reloj, int segundos = 30)
    {
        _reloj = reloj;
        _segundos = segundos;
    }

    /// <summary>Emite un ticket para un dispositivo.</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="nombre">Indicativo.</param>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <param name="sello">Sello de seguridad.</param>
    /// <returns>Ticket y caducidad.</returns>
    public TicketHubMovil Emitir(string usuarioId, string nombre, Guid dispositivoId, string sello)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        foreach (KeyValuePair<string, (string Usuario, string Nombre, Guid Dispositivo, string Sello, DateTimeOffset Caduca)> par in _tickets.ToArray())
        {
            if (par.Value.Caduca <= ahora)
            {
                _tickets.TryRemove(par.Key, out _);
            }
        }

        string valor = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        DateTimeOffset caduca = ahora.AddSeconds(_segundos);
        _tickets[valor] = (usuarioId, nombre, dispositivoId, sello, caduca);
        return new TicketHubMovil(valor, caduca.UtcDateTime);
    }

    /// <summary>Consume un ticket (solo vale una vez).</summary>
    /// <param name="ticket">Valor recibido.</param>
    /// <returns>Identidad o null si no existe, ya se uso o caduco.</returns>
    public (string Usuario, string Nombre, Guid Dispositivo, string Sello)? Consumir(string? ticket)
    {
        if (string.IsNullOrWhiteSpace(ticket) || !_tickets.TryRemove(ticket, out (string Usuario, string Nombre, Guid Dispositivo, string Sello, DateTimeOffset Caduca) datos) || datos.Caduca <= _reloj.GetUtcNow())
        {
            return null;
        }

        return (datos.Usuario, datos.Nombre, datos.Dispositivo, datos.Sello);
    }
}

/// <summary>Enmascara el ticket en cualquier texto que vaya a un registro.</summary>
public static class EnmascaradorTickets
{
    /// <summary>Sustituye el valor de <c>ticket=</c> y de <c>access_token=</c> por asteriscos.</summary>
    /// <param name="texto">Texto original (por ejemplo una URL).</param>
    /// <returns>Texto sin el valor secreto.</returns>
    public static string Enmascarar(string? texto)
    {
        if (string.IsNullOrEmpty(texto))
        {
            return string.Empty;
        }

        return System.Text.RegularExpressions.Regex.Replace(
            texto, @"(ticket|access_token)=[^&\s]+", "$1=***", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
}

/// <summary>Limitador de intentos de inicio de sesion por direccion (ventana de un minuto).</summary>
public sealed class LimitadorLoginMovil
{
    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> _intentos = new();
    private readonly TimeProvider _reloj;
    private readonly int _limite;

    /// <summary>Crea el limitador.</summary>
    /// <param name="reloj">Reloj.</param>
    /// <param name="limite">Intentos por minuto y direccion.</param>
    public LimitadorLoginMovil(TimeProvider reloj, int limite)
    {
        _reloj = reloj;
        _limite = Math.Max(1, limite);
    }

    /// <summary>Anota un intento y dice si se permite.</summary>
    /// <param name="direccion">Direccion del cliente.</param>
    /// <returns>(permitido, segundos de espera).</returns>
    public (bool Permitido, int EsperaSegundos) Intentar(string direccion)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        List<DateTimeOffset> lista = _intentos.GetOrAdd(direccion, _ => new List<DateTimeOffset>());
        lock (lista)
        {
            lista.RemoveAll(t => (ahora - t).TotalSeconds >= 60);
            if (lista.Count >= _limite)
            {
                int espera = (int)Math.Ceiling(60 - (ahora - lista[0]).TotalSeconds);
                return (false, Math.Max(1, espera));
            }

            lista.Add(ahora);
            return (true, 0);
        }
    }
}

/// <summary>Cache de la respuesta de rotacion para la ventana de gracia, y candados para serializar rotaciones.</summary>
public sealed class CacheGraciaRotacion
{
    private readonly ConcurrentDictionary<string, (RespuestaSesionMovil Respuesta, DateTimeOffset Caduca)> _cache = new();
    private readonly SemaphoreSlim[] _candados = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private readonly TimeProvider _reloj;

    /// <summary>Crea la cache.</summary>
    /// <param name="reloj">Reloj.</param>
    public CacheGraciaRotacion(TimeProvider reloj) => _reloj = reloj;

    /// <summary>Candado asociado a un hash (rotaciones simultaneas del mismo dispositivo se serializan).</summary>
    /// <param name="hash">Hash de la credencial.</param>
    /// <returns>Semaforo.</returns>
    public SemaphoreSlim Candado(string hash) => _candados[(hash.GetHashCode() & int.MaxValue) % _candados.Length];

    /// <summary>Guarda el resultado de rotar la credencial con ese hash.</summary>
    /// <param name="hashAnterior">Hash de la credencial consumida.</param>
    /// <param name="respuesta">Respuesta emitida.</param>
    /// <param name="segundos">Segundos de gracia.</param>
    public void Guardar(string hashAnterior, RespuestaSesionMovil respuesta, int segundos)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        foreach (KeyValuePair<string, (RespuestaSesionMovil Respuesta, DateTimeOffset Caduca)> par in _cache.ToArray())
        {
            if (par.Value.Caduca <= ahora)
            {
                _cache.TryRemove(par.Key, out _);
            }
        }

        _cache[hashAnterior] = (respuesta, ahora.AddSeconds(segundos));
    }

    /// <summary>Recupera la respuesta de una rotacion reciente.</summary>
    /// <param name="hashAnterior">Hash de la credencial consumida.</param>
    /// <returns>Respuesta o null.</returns>
    public RespuestaSesionMovil? Obtener(string hashAnterior)
        => _cache.TryGetValue(hashAnterior, out (RespuestaSesionMovil Respuesta, DateTimeOffset Caduca) v) && v.Caduca > _reloj.GetUtcNow() ? v.Respuesta : null;
}

/// <summary>Comprueba la vigencia de un dispositivo con una cache corta (menos de 10 s de retraso ante revocaciones).</summary>
public sealed class ComprobadorVigenciaMovil
{
    /// <summary>Segundos que se recuerda una comprobacion.</summary>
    public const int SegundosCache = 3;

    private readonly IServiceScopeFactory _fabrica;
    private readonly IMemoryCache _cache;
    private readonly RegistroDispositivosRevocados _revocados;

    /// <summary>Crea el comprobador.</summary>
    /// <param name="fabrica">Fabrica de ambitos (el servicio de dispositivos es de ambito).</param>
    /// <param name="cache">Cache en memoria.</param>
    /// <param name="revocados">Registro de revocados.</param>
    public ComprobadorVigenciaMovil(IServiceScopeFactory fabrica, IMemoryCache cache, RegistroDispositivosRevocados revocados)
    {
        _fabrica = fabrica;
        _cache = cache;
        _revocados = revocados;
        _revocados.Revocado += id => _cache.Remove(Clave(id));
    }

    private static string Clave(Guid id) => "movil-vigente:" + id.ToString("N");

    /// <summary>true si el dispositivo puede operar.</summary>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="sello">Sello del token.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si es vigente.</returns>
    public async Task<bool> EstaVigenteAsync(Guid dispositivoId, string usuarioId, string? sello, CancellationToken ct = default)
    {
        if (_revocados.EstaRevocado(dispositivoId))
        {
            return false;
        }

        string clave = Clave(dispositivoId) + ":" + usuarioId + ":" + sello;
        if (_cache.TryGetValue(clave, out bool vigente))
        {
            return vigente;
        }

        using IServiceScope ambito = _fabrica.CreateScope();
        IServicioDispositivosMovil servicio = ambito.ServiceProvider.GetRequiredService<IServicioDispositivosMovil>();
        vigente = await servicio.EstaVigenteAsync(dispositivoId, usuarioId, sello, ct);
        _cache.Set(clave, vigente, TimeSpan.FromSeconds(SegundosCache));
        return vigente;
    }
}

/// <summary>Proveedor push sin configurar: el envio real (FCM, APNs) es del PRP servicios-en-linea.</summary>
public sealed class ProveedorPushNulo : IProveedorPush
{
    /// <inheritdoc />
    public bool Configurado => false;

    /// <inheritdoc />
    public Task<bool> EnviarAsync(string plataforma, string tokenPush, NotificacionPush notificacion, CancellationToken ct = default)
        => Task.FromResult(false);
}


/// <summary>
/// Revisa cada pocos segundos las conexiones abiertas del movil y cierra las de dispositivos que ya no son vigentes (cambio de
/// contrasena, caducidad, revocacion hecha en otro proceso). Asi una conexion inactiva tambien se cierra en menos de 10 s.
/// </summary>
public sealed class VigilanteConexionesMovil(
    RegistroConexionesMovil conexiones,
    IServiceScopeFactory fabrica,
    Microsoft.Extensions.Options.IOptions<OpcionesMovil> opciones,
    ILogger<VigilanteConexionesMovil> logger) : BackgroundService
{
    /// <summary>Revisa una vez todos los dispositivos con conexion abierta.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de conexiones cerradas.</returns>
    public async Task<int> RevisarAsync(CancellationToken ct)
    {
        int cerradas = 0;
        foreach ((Guid dispositivo, string usuario) in conexiones.Dispositivos())
        {
            using IServiceScope ambito = fabrica.CreateScope();
            IServicioDispositivosMovil servicio = ambito.ServiceProvider.GetRequiredService<IServicioDispositivosMovil>();
            if (!await servicio.EstaVigenteAsync(dispositivo, usuario, null, ct))
            {
                cerradas += conexiones.Abortar(dispositivo);
                logger.LogInformation("Conexion del dispositivo {DispositivoId} cerrada: ya no es vigente", dispositivo);
            }
        }

        return cerradas;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        TimeSpan periodo = TimeSpan.FromSeconds(Math.Max(1, opciones.Value.SegundosVigilancia));
        using PeriodicTimer temporizador = new(periodo);
        try
        {
            while (await temporizador.WaitForNextTickAsync(ct))
            {
                try
                {
                    await RevisarAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning("Fallo al revisar las conexiones del movil ({Tipo})", ex.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal del servicio.
        }
    }
}