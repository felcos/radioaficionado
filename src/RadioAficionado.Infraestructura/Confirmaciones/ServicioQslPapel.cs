using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Registro manual de QSL en papel. Reutiliza <see cref="RegistroConfirmacion"/> con el medio
/// <see cref="ServicioExterno.QslPapel"/>: Enviado = tarjeta enviada, Confirmado = tarjeta recibida.
/// </summary>
public sealed class ServicioQslPapel : IServicioQslPapel
{
    private readonly IRepositorioQso _repositorioQso;
    private readonly IRepositorioConfirmaciones _repositorioConfirmaciones;
    private readonly IUnidadDeTrabajo _unidadDeTrabajo;
    private readonly TimeProvider _tiempo;

    /// <summary>
    /// Inicializa el servicio.
    /// </summary>
    /// <param name="repositorioQso">Repositorio de contactos.</param>
    /// <param name="repositorioConfirmaciones">Repositorio de estado de confirmaciones.</param>
    /// <param name="unidadDeTrabajo">Unidad de trabajo.</param>
    /// <param name="tiempo">Proveedor de hora.</param>
    public ServicioQslPapel(
        IRepositorioQso repositorioQso,
        IRepositorioConfirmaciones repositorioConfirmaciones,
        IUnidadDeTrabajo unidadDeTrabajo,
        TimeProvider tiempo)
    {
        ArgumentNullException.ThrowIfNull(repositorioQso);
        ArgumentNullException.ThrowIfNull(repositorioConfirmaciones);
        ArgumentNullException.ThrowIfNull(unidadDeTrabajo);
        ArgumentNullException.ThrowIfNull(tiempo);

        _repositorioQso = repositorioQso;
        _repositorioConfirmaciones = repositorioConfirmaciones;
        _unidadDeTrabajo = unidadDeTrabajo;
        _tiempo = tiempo;
    }

    /// <inheritdoc />
    public async Task<bool> RegistrarEnviadaAsync(Guid qsoId, CancellationToken ct = default)
    {
        if (await _repositorioQso.ObtenerPorIdAsync(qsoId, ct).ConfigureAwait(false) is null)
        {
            return false;
        }

        RegistroConfirmacion? registro = await _repositorioConfirmaciones.ObtenerAsync(qsoId, ServicioExterno.QslPapel, ct).ConfigureAwait(false);
        if (registro is null)
        {
            registro = RegistroConfirmacion.Crear(qsoId, ServicioExterno.QslPapel);
            await _repositorioConfirmaciones.AgregarAsync(registro, ct).ConfigureAwait(false);
        }
        else if (registro.Estado is EstadoConfirmacion.Enviado or EstadoConfirmacion.Confirmado)
        {
            return false;
        }

        registro.MarcarEnviado(_tiempo.GetUtcNow());
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> RegistrarRecibidaAsync(Guid qsoId, DateTimeOffset? fechaRecepcion, CancellationToken ct = default)
    {
        if (await _repositorioQso.ObtenerPorIdAsync(qsoId, ct).ConfigureAwait(false) is null)
        {
            return false;
        }

        RegistroConfirmacion? registro = await _repositorioConfirmaciones.ObtenerAsync(qsoId, ServicioExterno.QslPapel, ct).ConfigureAwait(false);
        if (registro is null)
        {
            registro = RegistroConfirmacion.Crear(qsoId, ServicioExterno.QslPapel);
            await _repositorioConfirmaciones.AgregarAsync(registro, ct).ConfigureAwait(false);
        }
        else if (registro.Estado == EstadoConfirmacion.Confirmado)
        {
            return false;
        }

        registro.MarcarConfirmado(fechaRecepcion ?? _tiempo.GetUtcNow());
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Qso>> ObtenerPendientesDeEnvioAsync(CancellationToken ct = default)
    {
        IReadOnlyList<Qso> todos = await _repositorioQso.ObtenerTodosAsync(ct).ConfigureAwait(false);
        IReadOnlyList<RegistroConfirmacion> registros = await _repositorioConfirmaciones
            .ObtenerPorServicioAsync(ServicioExterno.QslPapel, ct)
            .ConfigureAwait(false);

        HashSet<Guid> conEstado = registros
            .Where(r => r.Estado is EstadoConfirmacion.Enviado or EstadoConfirmacion.Confirmado)
            .Select(r => r.QsoId)
            .ToHashSet();

        return todos.Where(q => !conEstado.Contains(q.Id)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Qso>> ObtenerPendientesDeRecepcionAsync(CancellationToken ct = default)
    {
        IReadOnlyList<RegistroConfirmacion> enviadas = await _repositorioConfirmaciones
            .ObtenerPorEstadoAsync(ServicioExterno.QslPapel, EstadoConfirmacion.Enviado, ct)
            .ConfigureAwait(false);

        if (enviadas.Count == 0)
        {
            return Array.Empty<Qso>();
        }

        HashSet<Guid> ids = enviadas.Select(r => r.QsoId).ToHashSet();
        IReadOnlyList<Qso> todos = await _repositorioQso.ObtenerTodosAsync(ct).ConfigureAwait(false);
        return todos.Where(q => ids.Contains(q.Id)).ToList();
    }
}
