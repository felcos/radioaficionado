using Microsoft.AspNetCore.SignalR.Client;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Emergencias;

/// <summary>
/// Punto de entrada de los mensajes de emergencia del movil que la Web dejo en su buzon (ADR-043). La Web entrega cada mensaje por el tunel
/// (<c>RecibirEmergenciaMovil</c>); aqui se mete en la cola de emergencias con <see cref="ServicioMensajesEmergencia.RecibirAsync"/> (idempotente por
/// identificador: un reenvio no duplica) y se acusa recibo a la Web (<c>ReportarEmergenciaMovilRecibida</c>). La estacion manda: valida el mensaje
/// con la definicion de su formulario y lo rechaza con un motivo estable si no encaja; la Web solo identifica y reenvia.
/// </summary>
public sealed class RecepcionEmergenciasMovil : IHostedService
{
    /// <summary>Canal con el que queda anotado el mensaje en la cola de emergencias.</summary>
    public const string CanalMovilWeb = "movil-web";

    private readonly ServicioMensajesEmergencia _mensajes;
    private readonly ClienteRelaySignalR? _relay;
    private readonly Func<AcuseEmergenciaMovilDto, Task>? _enviarAcuse;
    private readonly ILogger<RecepcionEmergenciasMovil>? _logger;

    /// <summary>Crea la recepcion para el servicio (el acuse sale por el tunel real).</summary>
    /// <param name="mensajes">Servicio de mensajes de emergencia (cola de la estacion).</param>
    /// <param name="relay">Cliente del tunel con la Web (puede no existir: sin tunel no hay entrega).</param>
    /// <param name="logger">Registro (nunca recibe el contenido de los mensajes).</param>
    public RecepcionEmergenciasMovil(ServicioMensajesEmergencia mensajes, ClienteRelaySignalR? relay, ILogger<RecepcionEmergenciasMovil>? logger = null)
    {
        _mensajes = mensajes ?? throw new ArgumentNullException(nameof(mensajes));
        _relay = relay;
        _logger = logger;
        _enviarAcuse = relay is null ? null : acuse => relay.InvocarAsync("ReportarEmergenciaMovilRecibida", acuse);
    }

    /// <summary>Crea la recepcion con un envio de acuse propio (pruebas).</summary>
    /// <param name="mensajes">Servicio de mensajes de emergencia.</param>
    /// <param name="enviarAcuse">Envio del acuse.</param>
    public RecepcionEmergenciasMovil(ServicioMensajesEmergencia mensajes, Func<AcuseEmergenciaMovilDto, Task> enviarAcuse)
    {
        _mensajes = mensajes ?? throw new ArgumentNullException(nameof(mensajes));
        _enviarAcuse = enviarAcuse ?? throw new ArgumentNullException(nameof(enviarAcuse));
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _relay?.AgregarRegistrador(conexion => conexion.On<EmergenciaMovilTunelDto>("RecibirEmergenciaMovil", async dto => await ProcesarAsync(dto).ConfigureAwait(false)));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Mete el mensaje en la cola de emergencias y acusa a la Web. Si el mensaje ya estaba (reenvio) tambien se acusa como entregado. Un rechazo
    /// por contenido (formulario o campos que no encajan) se acusa como descartado con su motivo; un fallo inesperado NO se acusa para que la Web
    /// lo reenvie al volver a conectarse.
    /// </summary>
    /// <param name="dto">Mensaje que entrega la Web.</param>
    /// <returns>El acuse enviado, o null si no se acuso.</returns>
    public async Task<AcuseEmergenciaMovilDto?> ProcesarAsync(EmergenciaMovilTunelDto dto)
    {
        if (dto is null || dto.Id == Guid.Empty)
        {
            return null;
        }

        AcuseEmergenciaMovilDto? acuse;
        try
        {
            MensajeEmergencia mensaje = new()
            {
                Id = dto.Id,
                FormularioCodigo = dto.Formulario ?? string.Empty,
                Campos = new Dictionary<string, string>(dto.Campos ?? new Dictionary<string, string>(), StringComparer.Ordinal),
                Creado = new DateTimeOffset(DateTime.SpecifyKind(dto.CreadoUtc, DateTimeKind.Utc))
            };
            await _mensajes.RecibirAsync(mensaje, CanalMovilWeb).ConfigureAwait(false);
            acuse = new AcuseEmergenciaMovilDto(dto.Id, AcuseEmergenciaMovilDto.Entregado);
        }
        catch (ErrorEmergenciasException ex)
        {
            _logger?.LogWarning("Mensaje de emergencia del movil rechazado por la estacion: {Codigo}", ex.Codigo);
            acuse = new AcuseEmergenciaMovilDto(dto.Id, AcuseEmergenciaMovilDto.Descartado, ex.Codigo);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "No se pudo guardar un mensaje de emergencia del movil; la Web lo reenviara");
            return null;
        }

        if (_enviarAcuse is not null)
        {
            try
            {
                await _enviarAcuse(acuse).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.LogDebug(ex, "No se pudo enviar el acuse del mensaje de emergencia; la Web lo reenviara y se acusara de nuevo");
            }
        }

        return acuse;
    }
}
