using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias.Persistencia;

namespace RadioAficionado.Infraestructura.Emergencias;

/// <summary>Base de los canales manuales: se ofrecen siempre, generan una salida y no confirman nada (solo el operador confirma la entrega).</summary>
public abstract class CanalManualBase : ICanalDeEnvio
{
    /// <inheritdoc />
    public abstract string Id { get; }

    /// <inheritdoc />
    public TipoCanalEnvio Tipo => TipoCanalEnvio.Manual;

    /// <inheritdoc />
    public bool EsReal => false;

    /// <inheritdoc />
    public Task<DisponibilidadCanal> ConsultarDisponibilidadAsync(CancellationToken ct = default) => Task.FromResult(new DisponibilidadCanal(true));

    /// <inheritdoc />
    public Task<ResultadoEnvioCanal> EnviarAsync(SolicitudEnvioCanal solicitud, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        SalidaManual salida = Generar(solicitud);
        return Task.FromResult(new ResultadoEnvioCanal(ResultadoEnvio.Preparado, Referencia: Id + ":" + solicitud.Mensaje.Id.ToString("N", CultureInfo.InvariantCulture), Salida: salida));
    }

    /// <inheritdoc />
    public Task<EstadoEntregaCanal> ConfirmarAsync(string referencia, CancellationToken ct = default) => Task.FromResult(EstadoEntregaCanal.Desconocido);

    /// <summary>Genera la salida para la solicitud.</summary>
    /// <param name="solicitud">Solicitud.</param>
    /// <returns>Salida.</returns>
    protected abstract SalidaManual Generar(SolicitudEnvioCanal solicitud);

    /// <summary>Nombre de fichero seguro (letras, digitos, guion y punto) derivado del incidente y del numero.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <param name="extension">Extension con punto.</param>
    /// <returns>Nombre.</returns>
    protected static string NombreFichero(MensajeEmergencia mensaje, string extension)
    {
        string basico = (mensaje.Ejercicio ? "ejercicio-" : string.Empty) + mensaje.Incidente + "-" + mensaje.Direccion + "-" + mensaje.Numero;
        StringBuilder limpio = new();
        foreach (char c in basico)
        {
            limpio.Append(char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_');
        }

        string nombre = limpio.ToString();
        return (nombre.Length > 80 ? nombre[..80] : nombre) + extension;
    }

    /// <summary>Paquete de un solo mensaje.</summary>
    /// <param name="mensaje">Mensaje.</param>
    /// <returns>Paquete.</returns>
    protected static PaqueteEmergencias PaqueteDe(MensajeEmergencia mensaje)
    {
        return new PaqueteEmergencias { Ejercicio = mensaje.Ejercicio, Mensajes = new List<MensajeEmergencia> { mensaje } };
    }
}

/// <summary>Canal "fichero o memoria USB": genera un paquete JSON abierto con el mensaje (reimportable) para copiarlo a un soporte.</summary>
public sealed class CanalPaqueteFichero : CanalManualBase
{
    /// <summary>Identificador del canal.</summary>
    public const string IdCanal = "fichero";

    /// <inheritdoc />
    public override string Id => IdCanal;

    /// <inheritdoc />
    protected override SalidaManual Generar(SolicitudEnvioCanal solicitud)
    {
        return new SalidaManual(NombreFichero(solicitud.Mensaje, ".json"), "application/json", ExportadorEmergencias.Json(PaqueteDe(solicitud.Mensaje)));
    }
}

/// <summary>Canal "impresion": genera una hoja HTML imprimible (con la marca de ejercicio si la hay).</summary>
public sealed class CanalImpresion : CanalManualBase
{
    /// <summary>Identificador del canal.</summary>
    public const string IdCanal = "impresion";

    /// <inheritdoc />
    public override string Id => IdCanal;

    /// <inheritdoc />
    protected override SalidaManual Generar(SolicitudEnvioCanal solicitud)
    {
        Dictionary<string, DefinicionFormulario> formularios = new();
        if (solicitud.Formulario is not null)
        {
            formularios[solicitud.Formulario.Codigo] = solicitud.Formulario;
        }

        return new SalidaManual(NombreFichero(solicitud.Mensaje, ".html"), "text/html", ExportadorEmergencias.HtmlImprimible(PaqueteDe(solicitud.Mensaje), formularios, solicitud.Idioma));
    }
}

/// <summary>Canal "lectura por voz": genera el texto para dictar con el alfabeto fonetico, el recuento de palabras y la hora.</summary>
public sealed class CanalLecturaVoz : CanalManualBase
{
    /// <summary>Identificador del canal.</summary>
    public const string IdCanal = "voz";

    private readonly TimeProvider _reloj;

    /// <summary>Crea el canal.</summary>
    /// <param name="reloj">Reloj.</param>
    public CanalLecturaVoz(TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public override string Id => IdCanal;

    /// <inheritdoc />
    protected override SalidaManual Generar(SolicitudEnvioCanal solicitud)
    {
        string? origen = solicitud.Mensaje.Campos.TryGetValue("estacion_origen", out string? o) ? o : null;
        LecturaVoz lectura = GeneradorLecturaVoz.Preparar(solicitud.Mensaje.Numero, origen, solicitud.Texto, _reloj.GetUtcNow(), solicitud.Mensaje.Ejercicio, solicitud.Idioma);
        return new SalidaManual(NombreFichero(solicitud.Mensaje, ".txt"), "text/plain", Encoding.UTF8.GetBytes(lectura.Texto));
    }
}

/// <summary>
/// Incluye los datos de emergencia (formularios propios, mensajes y registros) en la copia de seguridad, si el usuario no lo desactivo. Nunca copia la clave de cifrado:
/// la clave se guarda aparte y se avisa de que sin ella los datos cifrados no se pueden leer.
/// </summary>
public sealed class FuenteBackupEmergencias : IFuenteBackup
{
    private readonly Func<IDbContextFactory<ContextoEmergencias>?> _fabrica;
    private readonly Func<ConfiguracionEmergencias> _configuracion;

    /// <summary>Crea la fuente con resolucion perezosa de la fabrica (nula si el modulo no esta registrado: la fuente queda inactiva).</summary>
    /// <param name="fabrica">Proveedor de la fabrica de contextos.</param>
    /// <param name="configuracion">Proveedor de la configuracion vigente.</param>
    public FuenteBackupEmergencias(Func<IDbContextFactory<ContextoEmergencias>?> fabrica, Func<ConfiguracionEmergencias> configuracion)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <inheritdoc />
    public string Nombre => "emergencias";

    /// <inheritdoc />
    public bool Habilitada() => _configuracion().IncluirEnBackup && _fabrica() is not null;

    /// <inheritdoc />
    public async Task<(int Ficheros, IReadOnlyList<string> Avisos)> CopiarAsync(string carpetaDestino, CancellationToken ct)
    {
        Directory.CreateDirectory(carpetaDestino);
        string destino = Path.Combine(carpetaDestino, "emergencias.db");
        IDbContextFactory<ContextoEmergencias> fabrica = _fabrica() ?? throw new InvalidOperationException("El modulo de emergencias no esta disponible.");
        await using ContextoEmergencias contexto = await fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);

        // VACUUM INTO produce una copia consistente aunque haya escrituras en curso (la base de datos va en modo WAL).
        await contexto.Database.ExecuteSqlRawAsync("VACUUM INTO {0}", [destino], ct).ConfigureAwait(false);

        List<string> avisos = [];
        if (_configuracion().CifrarContenido)
        {
            avisos.Add("clave_cifrado_aparte");
        }

        return (1, avisos);
    }
}

/// <summary>Resultado de validar un PIN.</summary>
/// <param name="Estado">Resultado.</param>
/// <param name="DispositivoId">Dispositivo que coincidio (solo si fue correcto).</param>
/// <param name="EsperarSegundos">Segundos de bloqueo restantes (solo si esta bloqueado).</param>
public sealed record ResultadoAccesoPin(EstadoAccesoPin Estado, Guid? DispositivoId, int EsperarSegundos);

/// <summary>Estado de un intento de acceso con PIN.</summary>
public enum EstadoAccesoPin
{
    /// <summary>PIN correcto.</summary>
    Correcto,

    /// <summary>PIN no valido o caducado.</summary>
    Invalido,

    /// <summary>Demasiados fallos seguidos: origen bloqueado.</summary>
    Bloqueado
}

/// <summary>
/// PIN por dispositivo para usar la aplicacion desde otro equipo de la red local. El PIN (al menos 6 digitos) lo genera la app y se muestra UNA vez; solo se guarda su
/// huella PBKDF2 con sal propia y coste alto, comparada en tiempo constante. Cada dispositivo caduca y se puede revocar; tras varios fallos seguidos el origen queda
/// bloqueado un rato. Tras un PIN correcto se emite un token de sesion aleatorio (solo se guarda su huella en memoria).
/// </summary>
public sealed class GestorPinDispositivos
{
    /// <summary>Iteraciones de PBKDF2-SHA256 por defecto (coste alto).</summary>
    public const int IteracionesPorDefecto = 600_000;

    /// <summary>Numero maximo de dispositivos autorizados activos.</summary>
    public const int MaximoDispositivos = 20;

    private readonly IRepositorioEmergencias _repositorio;
    private readonly IConfiguracionEmergencias _configuracion;
    private readonly TimeProvider _reloj;
    private readonly int _iteraciones;
    private readonly object _cerrojo = new();
    private readonly SemaphoreSlim _validacion = new(1, 1);
    private readonly Dictionary<string, (int Fallos, DateTimeOffset? Hasta)> _intentos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Guid Dispositivo, DateTimeOffset Caduca, string Origen)> _tokens = new(StringComparer.Ordinal);
    private readonly Queue<DateTimeOffset> _intentosGlobales = new();
    private readonly Dictionary<string, Queue<DateTimeOffset>> _intentosPorOrigen = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int Bloqueos, DateTimeOffset Ultimo)> _bloqueosPorOrigen = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _origenesConocidos = new(StringComparer.Ordinal);

    /// <summary>Longitud maxima de un PIN aceptado antes de calcular ninguna huella.</summary>
    public const int LongitudMaximaPin = 12;

    /// <summary>Intentos de PIN (de cualquier origen) permitidos por minuto en total.</summary>
    public const int IntentosGlobalesPorMinuto = 20;

    /// <summary>
    /// Intentos de PIN permitidos por minuto desde un mismo origen (M8, auditoria 2026-11-27). Se aplica ANTES del limite global y los intentos
    /// rechazados por el no consumen cuota global: un solo atacante no puede agotar la cuota de todos los dispositivos legitimos.
    /// </summary>
    public const int IntentosPorOrigenPorMinuto = 6;

    /// <summary>
    /// Parte de la cuota global reservada a origenes ya autorizados (con un token vigente o un PIN correcto reciente; M8, auditoria 2026-11-27):
    /// los origenes desconocidos solo pueden gastar <c>IntentosGlobalesPorMinuto - CuotaReservadaAutorizados</c>, asi un atacante distribuido no
    /// deja sin entrada a los dispositivos que ya se conocen (por ejemplo al caducar su token en plena emergencia).
    /// </summary>
    public const int CuotaReservadaAutorizados = 6;

    /// <summary>Tope de la duracion de un bloqueo con espera progresiva (cada reincidencia del mismo origen duplica la espera).</summary>
    public static readonly TimeSpan BloqueoMaximo = TimeSpan.FromHours(24);

    private static readonly TimeSpan MemoriaDeOrigenAutorizado = TimeSpan.FromHours(24);
    private static readonly TimeSpan MemoriaDeReincidencia = TimeSpan.FromHours(24);
    private const int MaximoOrigenesRecordados = 1000;
    private const int MaximoTokens = 500;

    /// <summary>Crea el gestor.</summary>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="iteraciones">Iteraciones de PBKDF2 (las pruebas pueden bajarlas).</param>
    public GestorPinDispositivos(IRepositorioEmergencias repositorio, IConfiguracionEmergencias configuracion, TimeProvider? reloj = null, int iteraciones = IteracionesPorDefecto)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? TimeProvider.System;
        _iteraciones = Math.Max(1000, iteraciones);
    }

    /// <summary>Crea un dispositivo y devuelve su PIN (la unica vez que existe en claro).</summary>
    /// <param name="nombre">Nombre del dispositivo.</param>
    /// <param name="digitos">Digitos del PIN (minimo 6, maximo 12).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivo guardado y PIN en claro.</returns>
    public async Task<(DispositivoAutorizado Dispositivo, string Pin)> CrearAsync(string nombre, int digitos = 6, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nombre) || nombre.Trim().Length > 60)
        {
            throw new ErrorEmergenciasException("nombre_invalido", "El nombre del dispositivo es obligatorio (maximo 60 caracteres).");
        }

        IReadOnlyList<DispositivoAutorizado> existentes = await _repositorio.ListarDispositivosAsync(ct).ConfigureAwait(false);
        DateTimeOffset ahora = _reloj.GetUtcNow();
        if (existentes.Count(d => !d.Revocado && d.Caduca > ahora) >= MaximoDispositivos)
        {
            throw new ErrorEmergenciasException("demasiados_dispositivos", "Hay demasiados dispositivos autorizados: revoque alguno.");
        }

        int longitud = Math.Clamp(digitos, 6, 12);
        string pin = GenerarPin(longitud);
        byte[] sal = RandomNumberGenerator.GetBytes(16);
        DispositivoAutorizado dispositivo = new()
        {
            Nombre = nombre.Trim(),
            Sal = sal,
            Iteraciones = _iteraciones,
            HuellaPin = Huella(pin, sal, _iteraciones),
            Caduca = ahora.AddHours(Math.Clamp(_configuracion.Actual.CaducidadPinHoras, 1, 24 * 30)),
            Creado = ahora
        };
        await _repositorio.GuardarDispositivoAsync(dispositivo, ct).ConfigureAwait(false);
        return (dispositivo, pin);
    }

    /// <summary>Valida un PIN presentado desde un origen. Aplica el limite de intentos y el bloqueo.</summary>
    /// <param name="pin">PIN.</param>
    /// <param name="origen">Identificador del origen (direccion IP).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoAccesoPin> ValidarAsync(string pin, string origen, CancellationToken ct = default)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        string clave = string.IsNullOrWhiteSpace(origen) ? "?" : origen;
        lock (_cerrojo)
        {
            if (_intentos.TryGetValue(clave, out (int Fallos, DateTimeOffset? Hasta) estado) && estado.Hasta is DateTimeOffset hasta)
            {
                if (hasta > ahora)
                {
                    return new ResultadoAccesoPin(EstadoAccesoPin.Bloqueado, null, (int)Math.Ceiling((hasta - ahora).TotalSeconds));
                }

                _intentos.Remove(clave);
            }
        }

        string candidato = pin ?? string.Empty;
        lock (_cerrojo)
        {
            if (!AdmitirOrigenLocked(clave, ahora, out int esperaOrigen))
            {
                return new ResultadoAccesoPin(EstadoAccesoPin.Bloqueado, null, esperaOrigen);
            }

            // Limite GLOBAL de CPU de derivacion (M11): con muchas IP no se puede saturar el semaforo.
            while (_intentosGlobales.Count > 0 && ahora - _intentosGlobales.Peek() >= TimeSpan.FromMinutes(1))
            {
                _intentosGlobales.Dequeue();
            }

            int cuotaDelOrigen = EsOrigenAutorizadoLocked(clave, ahora) ? IntentosGlobalesPorMinuto : IntentosGlobalesPorMinuto - CuotaReservadaAutorizados;
            if (_intentosGlobales.Count >= cuotaDelOrigen)
            {
                return new ResultadoAccesoPin(EstadoAccesoPin.Bloqueado, null, (int)Math.Max(1, 60 - (ahora - _intentosGlobales.Peek()).TotalSeconds));
            }

            _intentosGlobales.Enqueue(ahora);

            // Un PIN fuera de longitud no puede ser valido: se rechaza sin calcular huellas.
            if (candidato.Length < 6 || candidato.Length > LongitudMaximaPin)
            {
                return RegistrarFalloLocked(clave, ahora);
            }
        }

        Guid? coincidente = null;

        // Una validacion cada vez: cada intento calcula una huella costosa por dispositivo activo y varios origenes a la vez podrian agotar la CPU.
        await _validacion.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            foreach (DispositivoAutorizado d in await _repositorio.ListarDispositivosAsync(ct).ConfigureAwait(false))
            {
                // Se calcula la huella de todos los activos aunque ya haya coincidido uno, para no revelar por tiempo cuantos hay.
                if (d.Revocado || d.Caduca <= ahora || d.Iteraciones < 1000 || d.Sal.Length == 0)
                {
                    continue;
                }

                byte[] huella = Huella(candidato, d.Sal, d.Iteraciones);
                if (CryptographicOperations.FixedTimeEquals(huella, d.HuellaPin) && candidato.Length >= 6)
                {
                    coincidente ??= d.Id;
                }
            }
        }
        finally
        {
            _validacion.Release();
        }

        lock (_cerrojo)
        {
            if (coincidente is not null)
            {
                _intentos.Remove(clave);
                _bloqueosPorOrigen.Remove(clave);
                MarcarOrigenAutorizadoLocked(clave, ahora);
                return new ResultadoAccesoPin(EstadoAccesoPin.Correcto, coincidente, 0);
            }

            return RegistrarFalloLocked(clave, ahora);
        }
    }

    /// <summary>Limite por origen (ventana de 1 minuto). Se llama bajo <c>_cerrojo</c>.</summary>
    private bool AdmitirOrigenLocked(string clave, DateTimeOffset ahora, out int espera)
    {
        espera = 0;
        if (_intentosPorOrigen.Count >= MaximoOrigenesRecordados && !_intentosPorOrigen.ContainsKey(clave))
        {
            foreach (string vieja in _intentosPorOrigen.Where(kv => kv.Value.Count == 0 || ahora - kv.Value.Peek() >= TimeSpan.FromMinutes(1)).Select(kv => kv.Key).ToList())
            {
                _intentosPorOrigen.Remove(vieja);
            }

            if (_intentosPorOrigen.Count >= MaximoOrigenesRecordados)
            {
                // Tabla llena de origenes activos: se rechaza el nuevo sin crecer (el limite global sigue protegiendo la CPU).
                espera = 60;
                return false;
            }
        }

        if (!_intentosPorOrigen.TryGetValue(clave, out Queue<DateTimeOffset>? cola))
        {
            cola = new Queue<DateTimeOffset>();
            _intentosPorOrigen[clave] = cola;
        }

        while (cola.Count > 0 && ahora - cola.Peek() >= TimeSpan.FromMinutes(1))
        {
            cola.Dequeue();
        }

        if (cola.Count >= IntentosPorOrigenPorMinuto)
        {
            espera = (int)Math.Max(1, 60 - (ahora - cola.Peek()).TotalSeconds);
            return false;
        }

        cola.Enqueue(ahora);
        return true;
    }

    private bool EsOrigenAutorizadoLocked(string clave, DateTimeOffset ahora)
        => _origenesConocidos.TryGetValue(clave, out DateTimeOffset visto) && ahora - visto < MemoriaDeOrigenAutorizado;

    private void MarcarOrigenAutorizadoLocked(string clave, DateTimeOffset ahora)
    {
        if (_origenesConocidos.Count >= MaximoOrigenesRecordados && !_origenesConocidos.ContainsKey(clave))
        {
            foreach (string viejo in _origenesConocidos.Where(kv => ahora - kv.Value >= MemoriaDeOrigenAutorizado).Select(kv => kv.Key).ToList())
            {
                _origenesConocidos.Remove(viejo);
            }

            if (_origenesConocidos.Count >= MaximoOrigenesRecordados)
            {
                return;
            }
        }

        _origenesConocidos[clave] = ahora;
    }

    /// <summary>
    /// True si las dos direcciones son iguales o estan en la misma subred (/24 en IPv4, /64 en IPv6): un telefono que cambia de IP dentro de su red
    /// (DHCP, IPv6 con privacidad) conserva la sesion; el que cambia de red debe volver a introducir el PIN (M8, auditoria 2026-11-27).
    /// </summary>
    /// <param name="a">Direccion del token.</param>
    /// <param name="b">Direccion de la peticion.</param>
    /// <returns>True si se consideran el mismo origen.</returns>
    public static bool MismaSubred(string? a, string? b)
    {
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return true;
        }

        if (!System.Net.IPAddress.TryParse(a, out System.Net.IPAddress? ipA) || !System.Net.IPAddress.TryParse(b, out System.Net.IPAddress? ipB))
        {
            return false;
        }

        if (ipA.IsIPv4MappedToIPv6)
        {
            ipA = ipA.MapToIPv4();
        }

        if (ipB.IsIPv4MappedToIPv6)
        {
            ipB = ipB.MapToIPv4();
        }

        if (ipA.AddressFamily != ipB.AddressFamily)
        {
            return false;
        }

        byte[] bytesA = ipA.GetAddressBytes();
        byte[] bytesB = ipB.GetAddressBytes();
        int prefijo = bytesA.Length == 4 ? 3 : 8;
        return bytesA.AsSpan(0, prefijo).SequenceEqual(bytesB.AsSpan(0, prefijo));
    }

    /// <summary>Registra un fallo de PIN para un origen. Se llama bajo <c>_cerrojo</c>.</summary>
    private ResultadoAccesoPin RegistrarFalloLocked(string clave, DateTimeOffset ahora)
    {
        ConfiguracionEmergencias config = _configuracion.Actual;
        if (_intentos.Count >= MaximoOrigenesRecordados && !_intentos.ContainsKey(clave))
        {
            foreach (string vieja in _intentos.Where(kv => kv.Value.Hasta is null || kv.Value.Hasta <= ahora).Select(kv => kv.Key).ToList())
            {
                _intentos.Remove(vieja);
            }
        }

        (int fallos, DateTimeOffset? _) = _intentos.TryGetValue(clave, out (int Fallos, DateTimeOffset? Hasta) previo) ? previo : (0, null);
        fallos++;
        if (fallos >= Math.Max(1, config.IntentosPinMaximos))
        {
            // Espera progresiva por origen: cada bloqueo nuevo dentro de las 24 h siguientes duplica la espera (con tope).
            int bloqueos = _bloqueosPorOrigen.TryGetValue(clave, out (int Bloqueos, DateTimeOffset Ultimo) anterior) && ahora - anterior.Ultimo < MemoriaDeReincidencia
                ? anterior.Bloqueos + 1
                : 1;
            if (_bloqueosPorOrigen.Count >= MaximoOrigenesRecordados && !_bloqueosPorOrigen.ContainsKey(clave))
            {
                foreach (string vieja in _bloqueosPorOrigen.Where(kv => ahora - kv.Value.Ultimo >= MemoriaDeReincidencia).Select(kv => kv.Key).ToList())
                {
                    _bloqueosPorOrigen.Remove(vieja);
                }
            }

            if (_bloqueosPorOrigen.Count < MaximoOrigenesRecordados || _bloqueosPorOrigen.ContainsKey(clave))
            {
                _bloqueosPorOrigen[clave] = (bloqueos, ahora);
            }

            double minutos = Math.Max(1, config.BloqueoPinMinutos) * Math.Pow(2, Math.Min(bloqueos - 1, 20));
            DateTimeOffset hasta = ahora.AddMinutes(Math.Min(minutos, BloqueoMaximo.TotalMinutes));
            _intentos[clave] = (fallos, hasta);
            return new ResultadoAccesoPin(EstadoAccesoPin.Bloqueado, null, (int)Math.Ceiling((hasta - ahora).TotalSeconds));
        }

        _intentos[clave] = (fallos, null);
        return new ResultadoAccesoPin(EstadoAccesoPin.Invalido, null, 0);
    }

    /// <summary>Emite un token de sesion para un dispositivo (caduca cuando caduca el dispositivo).</summary>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <param name="origen">Direccion desde la que entro (se liga el token a ella si la configuracion lo pide).</param>
    /// <returns>Token en claro (se entrega una vez al navegador).</returns>
    public async Task<string> EmitirTokenAsync(Guid dispositivoId, CancellationToken ct = default, string? origen = null)
    {
        DispositivoAutorizado dispositivo = await _repositorio.ObtenerDispositivoAsync(dispositivoId, ct).ConfigureAwait(false)
            ?? throw new ErrorEmergenciasException("no_encontrado", "Dispositivo no encontrado.");
        string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        lock (_cerrojo)
        {
            DateTimeOffset ahora = _reloj.GetUtcNow();
            if (_tokens.Count >= MaximoTokens)
            {
                foreach (string caducado in _tokens.Where(t => t.Value.Caduca <= ahora).Select(t => t.Key).ToList())
                {
                    _tokens.Remove(caducado);
                }

                if (_tokens.Count >= MaximoTokens)
                {
                    string masAntiguo = _tokens.OrderBy(t => t.Value.Caduca).First().Key;
                    _tokens.Remove(masAntiguo);
                }
            }

            _tokens[HuellaToken(token)] = (dispositivo.Id, dispositivo.Caduca, _configuracion.Actual.LigarTokenAIp ? origen ?? string.Empty : string.Empty);
        }

        return token;
    }

    /// <summary>Comprueba un token: debe existir, no haber caducado y su dispositivo no estar revocado.</summary>
    /// <param name="token">Token.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <param name="origen">Direccion desde la que llega la peticion (si el token esta ligado a una IP, debe coincidir).</param>
    /// <returns>Dispositivo o nulo.</returns>
    public async Task<Guid?> ValidarTokenAsync(string? token, CancellationToken ct = default, string? origen = null)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 80)
        {
            return null;
        }

        (Guid Dispositivo, DateTimeOffset Caduca, string Origen) entrada;
        lock (_cerrojo)
        {
            if (!_tokens.TryGetValue(HuellaToken(token), out entrada))
            {
                return null;
            }
        }

        if (entrada.Caduca <= _reloj.GetUtcNow())
        {
            return null;
        }

        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (!string.IsNullOrEmpty(entrada.Origen) && !MismaSubred(entrada.Origen, origen))
        {
            return null;
        }

        DispositivoAutorizado? d = await _repositorio.ObtenerDispositivoAsync(entrada.Dispositivo, ct).ConfigureAwait(false);
        if (d is null || d.Revocado || d.Caduca <= _reloj.GetUtcNow())
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(origen))
        {
            lock (_cerrojo)
            {
                MarcarOrigenAutorizadoLocked(origen, _reloj.GetUtcNow());
            }
        }

        return d.Id;
    }

    /// <summary>Revoca un dispositivo: su PIN y sus tokens dejan de valer.</summary>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    public async Task<bool> RevocarAsync(Guid dispositivoId, CancellationToken ct = default)
    {
        DispositivoAutorizado? d = await _repositorio.ObtenerDispositivoAsync(dispositivoId, ct).ConfigureAwait(false);
        if (d is null)
        {
            return false;
        }

        d.Revocado = true;
        await _repositorio.GuardarDispositivoAsync(d, ct).ConfigureAwait(false);
        lock (_cerrojo)
        {
            foreach (string clave in _tokens.Where(t => t.Value.Dispositivo == dispositivoId).Select(t => t.Key).ToList())
            {
                _tokens.Remove(clave);
            }
        }

        return true;
    }

    /// <summary>Lista los dispositivos (sin PIN ni huella).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivos.</returns>
    public Task<IReadOnlyList<DispositivoAutorizado>> ListarAsync(CancellationToken ct = default) => _repositorio.ListarDispositivosAsync(ct);

    private static string GenerarPin(int digitos)
    {
        StringBuilder pin = new(digitos);
        for (int i = 0; i < digitos; i++)
        {
            pin.Append((char)('0' + RandomNumberGenerator.GetInt32(10)));
        }

        return pin.ToString();
    }

    private static byte[] Huella(string pin, byte[] sal, int iteraciones) => Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), sal, iteraciones, HashAlgorithmName.SHA256, 32);

    private static string HuellaToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
