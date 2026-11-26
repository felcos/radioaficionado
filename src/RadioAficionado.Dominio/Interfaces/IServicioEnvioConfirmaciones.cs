namespace RadioAficionado.Dominio.Interfaces;

/// <summary>
/// Tipo de incidencia detectada al validar un contacto antes de enviarlo.
/// </summary>
public enum TipoIncidenciaEnvio
{
    /// <summary>Falta un dato que el servicio exige (por ejemplo el indicativo propio).</summary>
    DatosFaltantes,

    /// <summary>Fecha imposible (futura, anterior a la radioafición o con fin anterior al inicio).</summary>
    FechaImposible,

    /// <summary>Parece repetido de otro contacto (mismo indicativo, banda y modo con horas muy próximas).</summary>
    Duplicado,

    /// <summary>No hay ubicación de estación de TQSL para el indicativo propio del contacto.</summary>
    SinUbicacion,

    /// <summary>La frecuencia no pertenece a ninguna banda de radioaficionado.</summary>
    BandaDesconocida
}

/// <summary>
/// Problema detectado en un contacto durante la validación previa.
/// </summary>
/// <param name="QsoId">Contacto afectado.</param>
/// <param name="Tipo">Tipo de incidencia.</param>
/// <param name="Mensaje">Qué pasa y cómo corregirlo.</param>
public sealed record IncidenciaEnvio(Guid QsoId, TipoIncidenciaEnvio Tipo, string Mensaje);

/// <summary>
/// Vista previa de un envío: qué se enviaría y qué contactos tienen problemas. No envía nada.
/// </summary>
/// <param name="Servicio">Servicio de destino.</param>
/// <param name="TotalContactos">Contactos en el log.</param>
/// <param name="YaEnviados">Contactos que ya están enviados o confirmados en ese servicio.</param>
/// <param name="ParaEnviar">Contactos válidos que se enviarían ahora.</param>
/// <param name="Incidencias">Contactos pendientes que NO se enviarían por tener errores.</param>
/// <param name="ParaEnviarPorIndicativo">Cuántos se enviarían con cada indicativo propio.</param>
public sealed record VistaPreviaEnvio(
    ServicioExterno Servicio,
    int TotalContactos,
    int YaEnviados,
    IReadOnlyList<Guid> ParaEnviar,
    IReadOnlyList<IncidenciaEnvio> Incidencias,
    IReadOnlyDictionary<string, int> ParaEnviarPorIndicativo);

/// <summary>
/// Resultado de un envío de pendientes.
/// </summary>
/// <param name="Servicio">Servicio de destino.</param>
/// <param name="Enviados">Contactos que quedaron en estado Enviado.</param>
/// <param name="Rechazados">Contactos que quedaron en estado Rechazado (con motivo).</param>
/// <param name="Pendientes">Contactos que siguen sin enviar (fallo de conexión, pausa o interrupción).</param>
/// <param name="Pausado">True si el disyuntor está abierto por fallos repetidos.</param>
/// <param name="EnCurso">True si ya había un envío en curso para ese servicio (no se hizo nada).</param>
/// <param name="Mensaje">Mensaje para el usuario: qué pasó y qué hacer.</param>
/// <param name="Incidencias">Incidencias de validación de los contactos rechazados localmente.</param>
public sealed record ResumenEnvio(
    ServicioExterno Servicio,
    int Enviados,
    int Rechazados,
    int Pendientes,
    bool Pausado,
    bool EnCurso,
    string? Mensaje,
    IReadOnlyList<IncidenciaEnvio> Incidencias);

/// <summary>
/// Casos de uso de envío de contactos a LoTW, eQSL y Club Log: vista previa, validación y envío incremental e idempotente.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> enviar solo los contactos que aún no están enviados a un servicio, sin duplicados, con reintentos con espera creciente y pausa tras fallos repetidos.</para>
/// <para><b>Implementaciones:</b> <c>RadioAficionado.Infraestructura.Confirmaciones.ServicioEnvioConfirmaciones</c>.</para>
/// <para><b>Registro DI:</b> Scoped en <c>AgregarCapaDeInfraestructura()</c>.</para>
/// </remarks>
public interface IServicioEnvioConfirmaciones
{
    /// <summary>
    /// Calcula qué se enviaría y qué contactos tienen errores, sin enviar nada ni modificar el estado.
    /// </summary>
    /// <param name="servicio">Servicio de destino (LoTW, eQSL o Club Log).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Vista previa del envío.</returns>
    Task<VistaPreviaEnvio> PrepararVistaPreviaAsync(ServicioExterno servicio, CancellationToken ct = default);

    /// <summary>
    /// Envía los contactos pendientes (sin registro Enviado ni Confirmado en ese servicio) y actualiza su estado.
    /// </summary>
    /// <param name="servicio">Servicio de destino (LoTW, eQSL o Club Log).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resumen del envío.</returns>
    Task<ResumenEnvio> EnviarPendientesAsync(ServicioExterno servicio, CancellationToken ct = default);
}
