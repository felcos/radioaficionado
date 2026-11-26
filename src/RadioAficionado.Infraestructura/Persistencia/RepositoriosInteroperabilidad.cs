using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Infraestructura.Persistencia;

/// <summary>Repositorio EF Core del estado de entrega de contactos a destinos externos.</summary>
public sealed class RepositorioEntregas : IRepositorioEntregas
{
    private readonly ContextoRadioAficionado _contexto;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="contexto">Contexto de base de datos.</param>
    public RepositorioEntregas(ContextoRadioAficionado contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
    }

    /// <inheritdoc />
    public async Task<EntregaQso?> ObtenerAsync(Guid qsoId, DestinoEntrega destino, CancellationToken ct)
    {
        return await _contexto.EntregasQso.FirstOrDefaultAsync(e => e.QsoId == qsoId && e.Destino == destino, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EntregaQso>> ObtenerPorDestinoAsync(DestinoEntrega destino, CancellationToken ct)
    {
        List<EntregaQso> lista = await _contexto.EntregasQso.Where(e => e.Destino == destino).ToListAsync(ct).ConfigureAwait(false);
        return lista.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<EstadoEntrega, int>> ContarPorEstadoAsync(DestinoEntrega destino, CancellationToken ct)
    {
        List<EstadoEntrega> estados = await _contexto.EntregasQso.AsNoTracking().Where(e => e.Destino == destino).Select(e => e.Estado).ToListAsync(ct).ConfigureAwait(false);
        return estados.GroupBy(e => e).ToDictionary(g => g.Key, g => g.Count());
    }

    /// <inheritdoc />
    public async Task AgregarAsync(EntregaQso entrega, CancellationToken ct)
    {
        await _contexto.EntregasQso.AddAsync(entrega, ct).ConfigureAwait(false);
    }
}

/// <summary>Repositorio EF Core de los campos ADIF no interpretados.</summary>
public sealed class RepositorioCamposAdif : IRepositorioCamposAdif
{
    private readonly ContextoRadioAficionado _contexto;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="contexto">Contexto de base de datos.</param>
    public RepositorioCamposAdif(ContextoRadioAficionado contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
    }

    /// <inheritdoc />
    public async Task<CamposAdifQso?> ObtenerAsync(Guid qsoId, CancellationToken ct)
    {
        return await _contexto.CamposAdifQsos.FirstOrDefaultAsync(c => c.QsoId == qsoId, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, string>> ObtenerVariosAsync(IReadOnlyCollection<Guid> qsoIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(qsoIds);
        Dictionary<Guid, string> resultado = new();
        foreach (Guid[] bloque in qsoIds.Chunk(400))
        {
            List<CamposAdifQso> lista = await _contexto.CamposAdifQsos.AsNoTracking().Where(c => bloque.Contains(c.QsoId)).ToListAsync(ct).ConfigureAwait(false);
            foreach (CamposAdifQso c in lista)
            {
                resultado[c.QsoId] = c.CamposJson;
            }
        }

        return resultado;
    }

    /// <inheritdoc />
    public async Task GuardarAsync(Guid qsoId, string camposJson, CancellationToken ct)
    {
        CamposAdifQso? existente = await _contexto.CamposAdifQsos.FirstOrDefaultAsync(c => c.QsoId == qsoId, ct).ConfigureAwait(false);
        if (existente is null)
        {
            await _contexto.CamposAdifQsos.AddAsync(CamposAdifQso.Crear(qsoId, camposJson), ct).ConfigureAwait(false);
        }
        else
        {
            existente.Actualizar(camposJson);
        }
    }
}
