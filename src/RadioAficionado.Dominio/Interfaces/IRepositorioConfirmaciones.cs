using RadioAficionado.Dominio.Confirmaciones;

namespace RadioAficionado.Dominio.Interfaces;

/// <summary>
/// Repositorio del estado de confirmación por contacto y servicio.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> persistir <see cref="RegistroConfirmacion"/> (sin enviar, enviado, confirmado, rechazado).</para>
/// <para><b>Cómo se usa:</b> Las escrituras requieren <see cref="IUnidadDeTrabajo.GuardarCambiosAsync"/>. Las lecturas devuelven entidades con seguimiento: modificarlas y guardar basta para persistir.</para>
/// <para><b>Implementaciones:</b> <c>RadioAficionado.Infraestructura.Persistencia.RepositorioConfirmaciones</c> (EF Core).</para>
/// <para><b>Registro DI:</b> Scoped en <c>AgregarCapaDeInfraestructura()</c>.</para>
/// </remarks>
public interface IRepositorioConfirmaciones
{
    /// <summary>Obtiene el registro de un contacto en un servicio, o null si no existe.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="servicio">Servicio o medio.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>El registro o null.</returns>
    Task<RegistroConfirmacion?> ObtenerAsync(Guid qsoId, ServicioExterno servicio, CancellationToken ct);

    /// <summary>Obtiene todos los registros de un servicio.</summary>
    /// <param name="servicio">Servicio o medio.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Registros del servicio.</returns>
    Task<IReadOnlyList<RegistroConfirmacion>> ObtenerPorServicioAsync(ServicioExterno servicio, CancellationToken ct);

    /// <summary>Obtiene los registros de un servicio en un estado concreto.</summary>
    /// <param name="servicio">Servicio o medio.</param>
    /// <param name="estado">Estado buscado.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Registros que cumplen el filtro.</returns>
    Task<IReadOnlyList<RegistroConfirmacion>> ObtenerPorEstadoAsync(ServicioExterno servicio, EstadoConfirmacion estado, CancellationToken ct);

    /// <summary>Obtiene todos los registros de un contacto (uno por servicio).</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Registros del contacto.</returns>
    Task<IReadOnlyList<RegistroConfirmacion>> ObtenerPorQsoAsync(Guid qsoId, CancellationToken ct);

    /// <summary>Obtiene todos los registros de todos los servicios.</summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Todos los registros.</returns>
    Task<IReadOnlyList<RegistroConfirmacion>> ObtenerTodosAsync(CancellationToken ct);

    /// <summary>Cuenta los registros de un servicio agrupados por estado.</summary>
    /// <param name="servicio">Servicio o medio.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Recuento por estado (los estados sin registros no aparecen).</returns>
    Task<IReadOnlyDictionary<EstadoConfirmacion, int>> ContarPorEstadoAsync(ServicioExterno servicio, CancellationToken ct);

    /// <summary>Agrega un registro nuevo (se persiste al guardar la unidad de trabajo).</summary>
    /// <param name="registro">Registro a agregar.</param>
    /// <param name="ct">Token de cancelación.</param>
    Task AgregarAsync(RegistroConfirmacion registro, CancellationToken ct);
}
