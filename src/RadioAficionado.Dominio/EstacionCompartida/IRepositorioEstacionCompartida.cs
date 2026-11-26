namespace RadioAficionado.Dominio.Estaciones;

/// <summary>
/// Persistencia de la estacion compartida (estaciones, miembros, plantillas, invitaciones, reservas y registro). La implementacion EF vive en
/// la Web (contexto de identidad). Las entidades devueltas estan "seguidas": los cambios se confirman con <see cref="GuardarCambiosAsync"/>.
/// </summary>
public interface IRepositorioEstacionCompartida
{
    /// <summary>Estacion de un propietario.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estacion o null.</returns>
    Task<EstacionCompartida?> ObtenerPorPropietarioAsync(string propietarioId, CancellationToken ct = default);

    /// <summary>Todas las estaciones (para las tareas periodicas de mantenimiento).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estaciones.</returns>
    Task<IReadOnlyList<EstacionCompartida>> ListarEstacionesAsync(CancellationToken ct = default);

    /// <summary>Estacion por identificador.</summary>
    /// <param name="estacionId">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estacion o null.</returns>
    Task<EstacionCompartida?> ObtenerAsync(Guid estacionId, CancellationToken ct = default);

    /// <summary>Anade una estacion.</summary>
    /// <param name="estacion">Estacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AgregarEstacionAsync(EstacionCompartida estacion, CancellationToken ct = default);

    /// <summary>Miembro de una estacion.</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Miembro o null.</returns>
    Task<MiembroEstacion?> ObtenerMiembroAsync(Guid estacionId, string usuarioId, CancellationToken ct = default);

    /// <summary>Miembro por identificador (siempre acotado a una estacion).</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="miembroId">Identificador del miembro.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Miembro o null.</returns>
    Task<MiembroEstacion?> ObtenerMiembroPorIdAsync(Guid estacionId, Guid miembroId, CancellationToken ct = default);

    /// <summary>Miembros de una estacion.</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lista.</returns>
    Task<IReadOnlyList<MiembroEstacion>> ListarMiembrosAsync(Guid estacionId, CancellationToken ct = default);

    /// <summary>Estaciones de las que una persona es miembro (no revocado).</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Pares estacion y miembro.</returns>
    Task<IReadOnlyList<(EstacionCompartida Estacion, MiembroEstacion Miembro)>> EstacionesDeMiembroAsync(string usuarioId, CancellationToken ct = default);

    /// <summary>Anade un miembro.</summary>
    /// <param name="miembro">Miembro.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AgregarMiembroAsync(MiembroEstacion miembro, CancellationToken ct = default);

    /// <summary>Plantillas de una estacion.</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lista.</returns>
    Task<IReadOnlyList<PlantillaRol>> ListarPlantillasAsync(Guid estacionId, CancellationToken ct = default);

    /// <summary>Anade una plantilla.</summary>
    /// <param name="plantilla">Plantilla.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AgregarPlantillaAsync(PlantillaRol plantilla, CancellationToken ct = default);

    /// <summary>Invitaciones candidatas por prefijo del codigo (puede haber colisiones: se comprueba el hash).</summary>
    /// <param name="prefijo">Prefijo de 8 caracteres.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Candidatas.</returns>
    Task<IReadOnlyList<InvitacionEstacion>> BuscarInvitacionesPorPrefijoAsync(string prefijo, CancellationToken ct = default);

    /// <summary>Invitaciones de una estacion.</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lista.</returns>
    Task<IReadOnlyList<InvitacionEstacion>> ListarInvitacionesAsync(Guid estacionId, CancellationToken ct = default);

    /// <summary>Anade una invitacion.</summary>
    /// <param name="invitacion">Invitacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AgregarInvitacionAsync(InvitacionEstacion invitacion, CancellationToken ct = default);

    /// <summary>Reservas que se solapan con un intervalo.</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="desde">Inicio.</param>
    /// <param name="hasta">Fin.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lista ordenada por inicio.</returns>
    Task<IReadOnlyList<ReservaEstacion>> ListarReservasAsync(Guid estacionId, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default);

    /// <summary>Anade una reserva.</summary>
    /// <param name="reserva">Reserva.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AgregarReservaAsync(ReservaEstacion reserva, CancellationToken ct = default);

    /// <summary>Elimina una reserva.</summary>
    /// <param name="reserva">Reserva.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task EliminarReservaAsync(ReservaEstacion reserva, CancellationToken ct = default);

    /// <summary>Ultima entrada del registro de una estacion.</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Entrada o null.</returns>
    Task<EntradaRegistroEstacion?> UltimaEntradaAsync(Guid estacionId, CancellationToken ct = default);

    /// <summary>Anade una entrada al registro (solo anadir).</summary>
    /// <param name="entrada">Entrada.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AgregarEntradaAsync(EntradaRegistroEstacion entrada, CancellationToken ct = default);

    /// <summary>Entradas del registro filtradas (de la mas antigua a la mas reciente).</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="usuarioId">Solo de este actor (null = todos; solo lo usa el propietario).</param>
    /// <param name="desde">Desde (null = sin limite).</param>
    /// <param name="hasta">Hasta (null = sin limite).</param>
    /// <param name="maximo">Maximo de entradas (null = todas).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Entradas.</returns>
    Task<IReadOnlyList<EntradaRegistroEstacion>> ListarRegistroAsync(Guid estacionId, string? usuarioId, DateTimeOffset? desde, DateTimeOffset? hasta, int? maximo, CancellationToken ct = default);

    /// <summary>Borra las entradas anteriores a una fecha (politica de retencion; nunca la ultima de la cadena).</summary>
    /// <param name="estacionId">Estacion.</param>
    /// <param name="antesDe">Fecha limite.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Entradas borradas.</returns>
    Task<int> EliminarRegistroAnteriorAsync(Guid estacionId, DateTimeOffset antesDe, CancellationToken ct = default);

    /// <summary>Anonimiza (borra el identificador del actor) las entradas de un usuario anteriores a una fecha; la huella conserva la cadena.</summary>
    /// <param name="usuarioId">Usuario.</param>
    /// <param name="antesDe">Solo las anteriores a esta fecha.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Entradas anonimizadas.</returns>
    Task<int> AnonimizarUsuarioAsync(string usuarioId, DateTimeOffset antesDe, CancellationToken ct = default);

    /// <summary>Confirma los cambios.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task GuardarCambiosAsync(CancellationToken ct = default);
}
