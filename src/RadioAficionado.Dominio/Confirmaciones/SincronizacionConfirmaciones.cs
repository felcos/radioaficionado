using System.Text.Json.Serialization;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Dominio.Confirmaciones;

/// <summary>
/// Foto del estado de confirmación de un contacto en un servicio, tal como viaja de la app de casa a la Web (Fase 7 del PRP).
/// Solo lleva el estado: nunca credenciales, usuarios de los servicios ni contenido del ADIF.
/// </summary>
/// <param name="QsoId">Contacto.</param>
/// <param name="Servicio">Servicio o medio (LoTW, eQSL, Club Log o QSL de papel).</param>
/// <param name="Estado">Estado actual.</param>
/// <param name="FechaEnvio">Fecha de envío, si la hay.</param>
/// <param name="FechaConfirmacion">Fecha de confirmación, si la hay.</param>
/// <param name="Motivo">Motivo del rechazo, si lo hay.</param>
public sealed record RegistroConfirmacionRemoto(
    Guid QsoId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] ServicioExterno Servicio,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] EstadoConfirmacion Estado,
    DateTimeOffset? FechaEnvio,
    DateTimeOffset? FechaConfirmacion,
    string? Motivo);

/// <summary>
/// Cuerpo de la petición de sincronización de estados hacia la Web.
/// </summary>
/// <param name="Registros">Estados a reflejar (la Web los aplica por pareja contacto-servicio, de forma idempotente).</param>
public sealed record SolicitudConfirmacionesWeb(IReadOnlyList<RegistroConfirmacionRemoto> Registros);

/// <summary>
/// Respuesta de la Web a una sincronización de estados.
/// </summary>
/// <param name="Aplicados">Registros creados o actualizados.</param>
/// <param name="SinCambios">Registros que ya estaban igual.</param>
/// <param name="SinContacto">Contactos que la Web aún no tiene (o que no son del usuario): se reintentarán en el siguiente ciclo.</param>
/// <param name="Errores">Mensajes de registros inválidos.</param>
public sealed record RespuestaConfirmacionesWeb(
    int Aplicados,
    int SinCambios,
    IReadOnlyList<Guid> SinContacto,
    IReadOnlyList<string> Errores);

/// <summary>
/// Resultado de un ciclo de sincronización de estados con la Web.
/// </summary>
/// <param name="Omitida">True si no se hizo nada (desactivada, sin dirección o sin clave).</param>
/// <param name="Enviados">Registros enviados en este ciclo.</param>
/// <param name="Aplicados">Registros que la Web creó o actualizó.</param>
/// <param name="Pendientes">Registros que quedan para otro ciclo (contacto aún no sincronizado o lote fallido).</param>
/// <param name="Mensaje">Explicación para el usuario (clave de texto estable en español).</param>
public sealed record ResultadoSincronizacionConfirmaciones(
    bool Omitida,
    int Enviados,
    int Aplicados,
    int Pendientes,
    string Mensaje);

/// <summary>
/// Puerta de salida hacia la Web publica para los estados de confirmación.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> aísla la red del sincronizador, que así se prueba con un doble en memoria (Art. 7).</para>
/// <para><b>Implementaciones:</b> <c>PuertaConfirmacionesWebHttp</c> (HTTPS con la clave de API del relay).</para>
/// <para><b>Contrato:</b> lanza <see cref="HttpRequestException"/> ante fallos de red o respuestas no exitosas; el sincronizador los captura.</para>
/// </remarks>
public interface IPuertaConfirmacionesWeb
{
    /// <summary>Envía un lote de estados a la Web.</summary>
    /// <param name="registros">Lote (máximo <see cref="SincronizacionWebConfirmaciones.TamanoMaximoLote"/>).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Respuesta de la Web.</returns>
    Task<RespuestaConfirmacionesWeb> EnviarAsync(IReadOnlyList<RegistroConfirmacionRemoto> registros, CancellationToken ct);

    /// <summary>Indica si hay dirección y clave configuradas (sin hacer ninguna petición).</summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>True si se puede intentar enviar.</returns>
    Task<bool> EstaConfiguradaAsync(CancellationToken ct);
}

/// <summary>
/// Sincroniza el estado de confirmaciones de la app de casa con el logbook privado de la Web (opcional, desactivado por defecto).
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> que el logbook web muestre si cada contacto está enviado, confirmado o rechazado en LoTW, eQSL, Club Log o papel.</para>
/// <para><b>Cómo se usa:</b> la automatización lo invoca en cada ciclo si <c>SincronizacionWeb.Activada</c>; también a mano desde la API local.</para>
/// <para><b>Registro DI:</b> Scoped en <c>AgregarCapaDeInfraestructura()</c>.</para>
/// </remarks>
public interface ISincronizadorConfirmaciones
{
    /// <summary>Sincroniza solo los estados nuevos o cambiados desde el último envío correcto.</summary>
    /// <param name="forzar">True para ignorar la memoria de lo ya enviado y reenviarlo todo (la Web es idempotente).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resultado del ciclo. No lanza por fallos de red.</returns>
    Task<ResultadoSincronizacionConfirmaciones> SincronizarAsync(bool forzar, CancellationToken ct);
}
