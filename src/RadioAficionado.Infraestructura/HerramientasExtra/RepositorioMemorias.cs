using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.HerramientasExtra;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.HerramientasExtra;

/// <summary>Repositorio EF Core de la libreta de memorias (guarda en cada operacion; la libreta no necesita transacciones largas).</summary>
public sealed class RepositorioMemorias : IRepositorioMemorias
{
    private readonly ContextoRadioAficionado _contexto;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="contexto">Contexto de base de datos.</param>
    public RepositorioMemorias(ContextoRadioAficionado contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemoriaRadio>> ListarAsync(string? grupo, CancellationToken ct)
    {
        IQueryable<MemoriaRadio> consulta = _contexto.MemoriasRadio.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(grupo))
        {
            consulta = consulta.Where(m => m.Grupo == grupo);
        }

        List<MemoriaRadio> lista = await consulta.OrderBy(m => m.Grupo).ThenBy(m => m.Orden).ThenBy(m => m.Nombre).ToListAsync(ct).ConfigureAwait(false);
        return lista.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<MemoriaRadio?> ObtenerAsync(Guid id, CancellationToken ct)
    {
        return await _contexto.MemoriasRadio.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task AgregarAsync(IReadOnlyList<MemoriaRadio> memorias, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(memorias);
        if (memorias.Count == 0)
        {
            return;
        }

        await _contexto.MemoriasRadio.AddRangeAsync(memorias, ct).ConfigureAwait(false);
        await _contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        _contexto.ChangeTracker.Clear();
    }

    /// <inheritdoc />
    public async Task<bool> ActualizarAsync(MemoriaRadio memoria, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(memoria);
        bool existe = await _contexto.MemoriasRadio.AnyAsync(m => m.Id == memoria.Id, ct).ConfigureAwait(false);
        if (!existe)
        {
            return false;
        }

        _contexto.MemoriasRadio.Update(memoria);
        await _contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        _contexto.ChangeTracker.Clear();
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> EliminarAsync(Guid id, CancellationToken ct)
    {
        MemoriaRadio? existente = await _contexto.MemoriasRadio.FirstOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
        if (existente is null)
        {
            return false;
        }

        _contexto.MemoriasRadio.Remove(existente);
        await _contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        _contexto.ChangeTracker.Clear();
        return true;
    }

    /// <inheritdoc />
    public async Task<int> ContarAsync(CancellationToken ct)
    {
        return await _contexto.MemoriasRadio.CountAsync(ct).ConfigureAwait(false);
    }
}
