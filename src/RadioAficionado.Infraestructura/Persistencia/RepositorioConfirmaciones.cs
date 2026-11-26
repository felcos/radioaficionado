using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Persistencia;

/// <summary>
/// Implementación EF Core del repositorio de estado de confirmaciones.
/// Las lecturas devuelven entidades con seguimiento para poder modificarlas y guardar con la unidad de trabajo.
/// </summary>
public sealed class RepositorioConfirmaciones : IRepositorioConfirmaciones
{
    private readonly ContextoRadioAficionado _contexto;

    /// <summary>
    /// Crea el repositorio.
    /// </summary>
    /// <param name="contexto">Contexto de base de datos.</param>
    public RepositorioConfirmaciones(ContextoRadioAficionado contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
    }

    /// <inheritdoc />
    public async Task<RegistroConfirmacion?> ObtenerAsync(Guid qsoId, ServicioExterno servicio, CancellationToken ct)
    {
        return await _contexto.RegistrosConfirmacion
            .FirstOrDefaultAsync(r => r.QsoId == qsoId && r.Servicio == servicio, ct)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistroConfirmacion>> ObtenerPorServicioAsync(ServicioExterno servicio, CancellationToken ct)
    {
        List<RegistroConfirmacion> lista = await _contexto.RegistrosConfirmacion
            .Where(r => r.Servicio == servicio)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return lista.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistroConfirmacion>> ObtenerPorEstadoAsync(ServicioExterno servicio, EstadoConfirmacion estado, CancellationToken ct)
    {
        List<RegistroConfirmacion> lista = await _contexto.RegistrosConfirmacion
            .Where(r => r.Servicio == servicio && r.Estado == estado)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return lista.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistroConfirmacion>> ObtenerPorQsoAsync(Guid qsoId, CancellationToken ct)
    {
        List<RegistroConfirmacion> lista = await _contexto.RegistrosConfirmacion
            .Where(r => r.QsoId == qsoId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return lista.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistroConfirmacion>> ObtenerTodosAsync(CancellationToken ct)
    {
        List<RegistroConfirmacion> lista = await _contexto.RegistrosConfirmacion
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return lista.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<EstadoConfirmacion, int>> ContarPorEstadoAsync(ServicioExterno servicio, CancellationToken ct)
    {
        List<EstadoConfirmacion> estados = await _contexto.RegistrosConfirmacion
            .AsNoTracking()
            .Where(r => r.Servicio == servicio)
            .Select(r => r.Estado)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return estados
            .GroupBy(e => e)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    /// <inheritdoc />
    public async Task AgregarAsync(RegistroConfirmacion registro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(registro);
        await _contexto.RegistrosConfirmacion.AddAsync(registro, ct).ConfigureAwait(false);
    }
}
