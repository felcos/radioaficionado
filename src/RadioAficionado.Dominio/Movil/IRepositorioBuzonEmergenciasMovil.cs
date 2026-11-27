using RadioAficionado.Dominio.Entidades;

namespace RadioAficionado.Dominio.Movil;

/// <summary>Almacen del buzon de emergencias de la Web (ADR-043). Todas las consultas estan acotadas por persona (aislamiento).</summary>
public interface IRepositorioBuzonEmergenciasMovil
{
    /// <summary>Guarda el mensaje si no existe ya uno con el mismo (persona, identificador). Es la barrera de idempotencia.</summary>
    /// <param name="mensaje">Mensaje nuevo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>El mensaje guardado y true si es nuevo; el existente y false si ya estaba.</returns>
    Task<(MensajeEmergenciaMovil Mensaje, bool Nuevo)> AgregarSiNoExisteAsync(MensajeEmergenciaMovil mensaje, CancellationToken ct = default);

    /// <summary>Obtiene un mensaje de la persona (sin seguimiento de cambios).</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje o null (tambien si es de otra persona).</returns>
    Task<MensajeEmergenciaMovil?> ObtenerAsync(string usuarioId, Guid id, CancellationToken ct = default);

    /// <summary>Ultimos mensajes de la persona, del mas reciente al mas antiguo.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="maximo">Maximo de filas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensajes.</returns>
    Task<IReadOnlyList<MensajeEmergenciaMovil>> ListarAsync(string usuarioId, int maximo, CancellationToken ct = default);

    /// <summary>Mensajes en estado Recibido de la persona, del mas antiguo al mas nuevo.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="maximo">Maximo de filas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Pendientes de entregar.</returns>
    Task<IReadOnlyList<MensajeEmergenciaMovil>> ListarPendientesAsync(string usuarioId, int maximo, CancellationToken ct = default);

    /// <summary>Cuenta los mensajes en estado Recibido de la persona (cuota del buzon).</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de pendientes.</returns>
    Task<int> ContarPendientesAsync(string usuarioId, CancellationToken ct = default);

    /// <summary>Anota un envio por el tunel (incrementa el contador de intentos).</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AnotarIntentoAsync(string usuarioId, Guid id, CancellationToken ct = default);

    /// <summary>Cambia el estado de un mensaje Recibido a Entregado o Descartado. Un estado final no se vuelve a cambiar.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="id">Identificador.</param>
    /// <param name="estado">Entregado o Descartado.</param>
    /// <param name="motivo">Codigo estable del descarte.</param>
    /// <param name="ahora">Instante UTC.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si cambio.</returns>
    Task<bool> CambiarEstadoAsync(string usuarioId, Guid id, EstadoMensajeEmergenciaMovil estado, string? motivo, DateTime ahora, CancellationToken ct = default);

    /// <summary>Retencion: pasa a Descartado (caducado) los Recibido anteriores a <paramref name="recibidosAntesDe"/> y elimina los ya finales anteriores a <paramref name="finalesAntesDe"/>.</summary>
    /// <param name="usuarioId">Persona.</param>
    /// <param name="recibidosAntesDe">Corte de los pendientes.</param>
    /// <param name="finalesAntesDe">Corte de los entregados o descartados.</param>
    /// <param name="ahora">Instante UTC.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AplicarRetencionAsync(string usuarioId, DateTime recibidosAntesDe, DateTime finalesAntesDe, DateTime ahora, CancellationToken ct = default);
}
