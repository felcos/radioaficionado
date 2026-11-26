using RadioAficionado.Dominio.Entidades;

namespace RadioAficionado.Dominio.Movil;

/// <summary>Gestion de los dispositivos moviles de un usuario: vigencia, revocacion y push.</summary>
public interface IServicioDispositivosMovil
{
    /// <summary>Comprueba si el dispositivo existe, pertenece al usuario, no esta revocado ni caducado y su sello coincide.</summary>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <param name="usuarioId">Usuario del token.</param>
    /// <param name="sello">Sello de seguridad del token.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si puede operar.</returns>
    Task<bool> EstaVigenteAsync(Guid dispositivoId, string usuarioId, string? sello, CancellationToken ct = default);

    /// <summary>Lista los dispositivos del usuario (los revocados se incluyen marcados).</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivos.</returns>
    Task<IReadOnlyList<DispositivoMovil>> ListarAsync(string usuarioId, CancellationToken ct = default);

    /// <summary>Revoca un dispositivo del usuario.</summary>
    /// <param name="usuarioId">Usuario que pide.</param>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true revocado, false no encontrado, null si es de otro usuario.</returns>
    Task<bool?> RevocarAsync(string usuarioId, Guid dispositivoId, CancellationToken ct = default);

    /// <summary>Revoca todos los dispositivos del usuario.</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Identificadores revocados.</returns>
    Task<IReadOnlyList<Guid>> RevocarTodosAsync(string usuarioId, CancellationToken ct = default);

    /// <summary>Marca como visto un dispositivo nuevo.</summary>
    /// <param name="usuarioId">Propietario.</param>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si existia.</returns>
    Task<bool> ConfirmarNuevoAsync(string usuarioId, Guid dispositivoId, CancellationToken ct = default);

    /// <summary>Guarda (cifrado) o borra el identificador push del dispositivo.</summary>
    /// <param name="usuarioId">Propietario.</param>
    /// <param name="dispositivoId">Dispositivo.</param>
    /// <param name="tokenPush">Identificador o null para dar de baja.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si existia.</returns>
    Task<bool> RegistrarPushAsync(string usuarioId, Guid dispositivoId, string? tokenPush, CancellationToken ct = default);
}

/// <summary>Contenido de una notificacion push: solo indicativo y frecuencia (nunca credenciales ni datos de la estacion).</summary>
/// <param name="Titulo">Titulo corto.</param>
/// <param name="Indicativo">Indicativo (opcional).</param>
/// <param name="FrecuenciaHz">Frecuencia (opcional).</param>
public sealed record NotificacionPush(string Titulo, string? Indicativo, long? FrecuenciaHz);

/// <summary>Contrato de envio push. El envio real (FCM, APNs) es del PRP servicios-en-linea.</summary>
public interface IProveedorPush
{
    /// <summary>true si el proveedor esta configurado.</summary>
    bool Configurado { get; }

    /// <summary>Envia una notificacion a un dispositivo.</summary>
    /// <param name="plataforma">android o ios.</param>
    /// <param name="tokenPush">Identificador en claro del proveedor.</param>
    /// <param name="notificacion">Contenido.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si se envio.</returns>
    Task<bool> EnviarAsync(string plataforma, string tokenPush, NotificacionPush notificacion, CancellationToken ct = default);
}
