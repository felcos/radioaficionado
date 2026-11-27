using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Web.Hubs;

namespace RadioAficionado.Web.Servicios.Movil;

/// <summary>Resultado de dejar un mensaje en el buzon.</summary>
public enum ResultadoBuzonEmergencias
{
    /// <summary>Guardado como nuevo.</summary>
    Aceptado,

    /// <summary>Ya estaba (reintento idempotente del telefono).</summary>
    Duplicado,

    /// <summary>Identificador vacio o codigo de formulario invalido.</summary>
    Invalido,

    /// <summary>Campos ausentes, con claves invalidas o en exceso.</summary>
    CamposInvalidos,

    /// <summary>El contenido saneado supera el tope del buzon.</summary>
    TamanoExcedido,

    /// <summary>La persona tiene demasiados mensajes pendientes de entregar.</summary>
    BuzonLleno
}

/// <summary>Resultado de <see cref="ServicioBuzonEmergenciasMovil.RecibirAsync"/>.</summary>
/// <param name="Resultado">Resultado.</param>
/// <param name="Mensaje">Mensaje guardado o ya existente (null si se rechazo).</param>
public sealed record ResultadoRecepcionBuzon(ResultadoBuzonEmergencias Resultado, MensajeEmergenciaMovil? Mensaje);

/// <summary>
/// Buzon minimo de emergencias de la Web (ADR-043): recibe el mensaje del movil, lo sanea y acota, lo guarda de forma idempotente y lo entrega
/// a la estacion de casa de ESA persona por el tunel. La Web no interpreta ni procesa el mensaje: la estacion lo mete en su cola de emergencias
/// y acusa recibo. Sin tunel conectado el mensaje espera en estado Recibido y se reenvia al conectarse la estacion.
/// </summary>
public sealed partial class ServicioBuzonEmergenciasMovil
{
    /// <summary>Tope de campos por mensaje.</summary>
    public const int MaximoCampos = 40;

    /// <summary>Longitud maxima de un valor tras sanear (el campo mas largo del movil es de 1500).</summary>
    public const int MaximoValor = 2_000;

    /// <summary>Tope del JSON de campos saneado, en bytes UTF-8.</summary>
    public const int MaximoBytesCuerpo = 16_384;

    /// <summary>Mensajes pendientes de entregar por persona.</summary>
    public const int MaximoPendientes = 200;

    /// <summary>Dias que un mensaje sin entregar espera antes de caducar.</summary>
    public const int DiasCaducidadPendiente = 14;

    /// <summary>Dias que se conserva un mensaje ya entregado o descartado (solo para consultar su estado).</summary>
    public const int DiasRetencionFinal = 30;

    private static readonly TimeSpan _adelantoReloj = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _antiguedadMaxima = TimeSpan.FromDays(30);

    private readonly IRepositorioBuzonEmergenciasMovil _repositorio;
    private readonly IHubContext<HubTunelServicio, IClienteHubTunel> _tunel;
    private readonly RegistroServiciosConectados _servicios;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioBuzonEmergenciasMovil> _logger;

    [GeneratedRegex("^[A-Za-z0-9_-]{1,32}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronFormulario();

    [GeneratedRegex("^[A-Za-z0-9_]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronClave();

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Almacen del buzon.</param>
    /// <param name="tunel">Contexto del hub de la estacion de casa.</param>
    /// <param name="servicios">Estaciones de casa conectadas.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro (nunca recibe el contenido de los mensajes).</param>
    public ServicioBuzonEmergenciasMovil(
        IRepositorioBuzonEmergenciasMovil repositorio,
        IHubContext<HubTunelServicio, IClienteHubTunel> tunel,
        RegistroServiciosConectados servicios,
        TimeProvider reloj,
        ILogger<ServicioBuzonEmergenciasMovil> logger)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _tunel = tunel ?? throw new ArgumentNullException(nameof(tunel));
        _servicios = servicios ?? throw new ArgumentNullException(nameof(servicios));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Quita caracteres de control (salvo saltos de linea), recorta y limita la longitud. Nunca interpreta el texto.</summary>
    /// <param name="texto">Texto recibido.</param>
    /// <returns>Texto saneado.</returns>
    public static string Sanear(string? texto)
    {
        StringBuilder sb = new();
        foreach (char c in texto ?? string.Empty)
        {
            if (c == '\r')
            {
                continue;
            }

            if (!char.IsControl(c) || c == '\n')
            {
                sb.Append(c);
            }
        }

        string limpio = sb.ToString().Trim();
        return limpio.Length > MaximoValor ? limpio[..MaximoValor] : limpio;
    }

    /// <summary>Deja un mensaje en el buzon de la persona (idempotente) y, si su estacion esta conectada, se lo entrega por el tunel.</summary>
    /// <param name="usuarioId">Persona autenticada.</param>
    /// <param name="id">Identificador generado por el telefono.</param>
    /// <param name="formulario">Codigo del formulario.</param>
    /// <param name="campos">Campos sin sanear.</param>
    /// <param name="creadoUtc">Fecha declarada por el telefono (se acota si es absurda).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado y mensaje.</returns>
    public async Task<ResultadoRecepcionBuzon> RecibirAsync(string usuarioId, Guid id, string? formulario, IReadOnlyDictionary<string, string>? campos, DateTime? creadoUtc, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuarioId);
        string codigo = formulario?.Trim().ToUpperInvariant() ?? string.Empty;
        if (id == Guid.Empty || !PatronFormulario().IsMatch(codigo))
        {
            return new ResultadoRecepcionBuzon(ResultadoBuzonEmergencias.Invalido, null);
        }

        if (campos is null || campos.Count == 0 || campos.Count > MaximoCampos || campos.Keys.Any(k => !PatronClave().IsMatch(k)))
        {
            return new ResultadoRecepcionBuzon(ResultadoBuzonEmergencias.CamposInvalidos, null);
        }

        Dictionary<string, string> limpios = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> par in campos)
        {
            string valor = Sanear(par.Value);
            if (valor.Length > 0)
            {
                limpios[par.Key] = valor;
            }
        }

        if (limpios.Count == 0)
        {
            return new ResultadoRecepcionBuzon(ResultadoBuzonEmergencias.CamposInvalidos, null);
        }

        string json = JsonSerializer.Serialize(limpios);
        if (Encoding.UTF8.GetByteCount(json) > MaximoBytesCuerpo)
        {
            return new ResultadoRecepcionBuzon(ResultadoBuzonEmergencias.TamanoExcedido, null);
        }

        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        await _repositorio.AplicarRetencionAsync(usuarioId, ahora.AddDays(-DiasCaducidadPendiente), ahora.AddDays(-DiasRetencionFinal), ahora, ct).ConfigureAwait(false);

        // El reintento de un mensaje ya guardado no consume cuota.
        MensajeEmergenciaMovil? previo = await _repositorio.ObtenerAsync(usuarioId, id, ct).ConfigureAwait(false);
        if (previo is null && await _repositorio.ContarPendientesAsync(usuarioId, ct).ConfigureAwait(false) >= MaximoPendientes)
        {
            return new ResultadoRecepcionBuzon(ResultadoBuzonEmergencias.BuzonLleno, null);
        }

        DateTime creado = creadoUtc is { } c && c.Kind != DateTimeKind.Unspecified ? c.ToUniversalTime() : ahora;
        if (creado > ahora + _adelantoReloj || creado < ahora - _antiguedadMaxima)
        {
            creado = ahora;
        }

        MensajeEmergenciaMovil nuevo = new()
        {
            Id = id,
            UsuarioId = usuarioId,
            Formulario = codigo,
            CamposJson = json,
            Estado = EstadoMensajeEmergenciaMovil.Recibido,
            CreadoEnCliente = DateTime.SpecifyKind(creado, DateTimeKind.Utc),
            RecibidoEn = ahora,
            ActualizadoEn = ahora
        };
        (MensajeEmergenciaMovil guardado, bool esNuevo) = await _repositorio.AgregarSiNoExisteAsync(nuevo, ct).ConfigureAwait(false);
        if (guardado.Estado == EstadoMensajeEmergenciaMovil.Recibido)
        {
            await IntentarEntregarAsync(guardado, ct).ConfigureAwait(false);
        }

        return new ResultadoRecepcionBuzon(esNuevo ? ResultadoBuzonEmergencias.Aceptado : ResultadoBuzonEmergencias.Duplicado, guardado);
    }

    /// <summary>Estado de un mensaje propio.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje o null (tambien si es de otra persona).</returns>
    public Task<MensajeEmergenciaMovil?> ObtenerAsync(string usuarioId, Guid id, CancellationToken ct = default)
        => _repositorio.ObtenerAsync(usuarioId, id, ct);

    /// <summary>Ultimos mensajes propios.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="maximo">Maximo (1 a 200).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensajes recientes primero.</returns>
    public Task<IReadOnlyList<MensajeEmergenciaMovil>> ListarAsync(string usuarioId, int maximo, CancellationToken ct = default)
        => _repositorio.ListarAsync(usuarioId, maximo, ct);

    /// <summary>Reenvia por el tunel los mensajes pendientes de la persona (se llama al conectarse su estacion de casa).</summary>
    /// <param name="usuarioId">Propietario de la estacion que acaba de conectarse.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de mensajes reenviados.</returns>
    public async Task<int> EntregarPendientesAsync(string usuarioId, CancellationToken ct = default)
    {
        IReadOnlyList<MensajeEmergenciaMovil> pendientes = await _repositorio.ListarPendientesAsync(usuarioId, 100, ct).ConfigureAwait(false);
        int enviados = 0;
        foreach (MensajeEmergenciaMovil m in pendientes)
        {
            if (await IntentarEntregarAsync(m, ct).ConfigureAwait(false))
            {
                enviados++;
            }
        }

        return enviados;
    }

    /// <summary>Procesa el acuse de la estacion de casa. Solo afecta a mensajes de ESA persona (el hub pasa el propietario de la conexion).</summary>
    /// <param name="propietarioId">Propietario de la conexion del tunel.</param>
    /// <param name="acuse">Acuse.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si el mensaje cambio de estado.</returns>
    public async Task<bool> RegistrarAcuseAsync(string propietarioId, AcuseEmergenciaMovilDto acuse, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(acuse);
        if (string.IsNullOrWhiteSpace(propietarioId) || acuse.Id == Guid.Empty)
        {
            return false;
        }

        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        if (string.Equals(acuse.Resultado, AcuseEmergenciaMovilDto.Entregado, StringComparison.Ordinal))
        {
            return await _repositorio.CambiarEstadoAsync(propietarioId, acuse.Id, EstadoMensajeEmergenciaMovil.Entregado, null, ahora, ct).ConfigureAwait(false);
        }

        if (string.Equals(acuse.Resultado, AcuseEmergenciaMovilDto.Descartado, StringComparison.Ordinal))
        {
            string motivo = string.IsNullOrWhiteSpace(acuse.Motivo) || !PatronClave().IsMatch(acuse.Motivo) ? "rechazado" : acuse.Motivo;
            return await _repositorio.CambiarEstadoAsync(propietarioId, acuse.Id, EstadoMensajeEmergenciaMovil.Descartado, motivo, ahora, ct).ConfigureAwait(false);
        }

        return false;
    }

    private async Task<bool> IntentarEntregarAsync(MensajeEmergenciaMovil mensaje, CancellationToken ct)
    {
        string? conexion = _servicios.ObtenerConnectionId(mensaje.UsuarioId);
        if (string.IsNullOrWhiteSpace(conexion))
        {
            return false;
        }

        Dictionary<string, string>? campos = JsonSerializer.Deserialize<Dictionary<string, string>>(mensaje.CamposJson);
        if (campos is null)
        {
            return false;
        }

        try
        {
            await _repositorio.AnotarIntentoAsync(mensaje.UsuarioId, mensaje.Id, ct).ConfigureAwait(false);
            await _tunel.Clients.Client(conexion).RecibirEmergenciaMovil(new EmergenciaMovilTunelDto(mensaje.Id, mensaje.Formulario, campos, mensaje.CreadoEnCliente)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // La estacion no respondio: el mensaje sigue en el buzon y se reenviara al reconectarse.
            _logger.LogWarning(ex, "No se pudo entregar un mensaje de emergencia del buzon a la estacion de casa; queda pendiente");
            return false;
        }
    }
}
