using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Demo;

/// <summary>
/// Libro de practica en memoria: guarda los contactos de la demo aparte del libro real (sin cambios de esquema). Se vacia al salir de
/// la demo salvo que el usuario los exporte antes; nunca se importa al libro real sin una orden explicita.
/// </summary>
public sealed class RepositorioQsoDemo : IRepositorioQso
{
    private readonly object _bloqueo = new();
    private readonly List<Qso> _qsos = new();

    /// <inheritdoc />
    public Task<Qso?> ObtenerPorIdAsync(Guid id, CancellationToken ct)
    {
        lock (_bloqueo)
        {
            return Task.FromResult(_qsos.FirstOrDefault(q => q.Id == id));
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<Qso>> ObtenerTodosAsync(CancellationToken ct) => Task.FromResult(Copia());

    /// <inheritdoc />
    public Task<IReadOnlyList<Qso>> BuscarPorIndicativoAsync(Indicativo indicativo, CancellationToken ct)
    {
        IReadOnlyList<Qso> resultado = Copia().Where(q => q.IndicativoContacto.Valor == indicativo.Valor || q.IndicativoPropio.Valor == indicativo.Valor).ToList();
        return Task.FromResult(resultado);
    }

    /// <inheritdoc />
    public Task AgregarAsync(Qso qso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(qso);
        lock (_bloqueo)
        {
            _qsos.Add(qso);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ActualizarAsync(Qso qso, CancellationToken ct) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<int> ContarAsync(CancellationToken ct)
    {
        lock (_bloqueo)
        {
            return Task.FromResult(_qsos.Count);
        }
    }

    /// <inheritdoc />
    public Task<ResultadoPaginado<Qso>> ObtenerPaginadoAsync(int pagina, int tamano, FiltroQso? filtro, CancellationToken ct)
    {
        IReadOnlyList<Qso> filtrados = Filtrar(filtro);
        int omitir = Math.Max(0, (Math.Max(1, pagina) - 1) * Math.Max(1, tamano));
        IReadOnlyList<Qso> elementos = filtrados.Skip(omitir).Take(Math.Max(1, tamano)).ToList();
        return Task.FromResult(new ResultadoPaginado<Qso>(elementos, filtrados.Count));
    }

    /// <inheritdoc />
    public Task<int> ContarConFiltroAsync(FiltroQso? filtro, CancellationToken ct) => Task.FromResult(Filtrar(filtro).Count);

    /// <inheritdoc />
    public Task EliminarAsync(Qso qso, CancellationToken ct)
    {
        lock (_bloqueo)
        {
            _qsos.Remove(qso);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<bool> ExisteDuplicadoAsync(Indicativo indicativoContacto, DateTimeOffset fechaHoraInicio, Frecuencia frecuencia, ModoOperacion modo, CancellationToken ct)
    {
        lock (_bloqueo)
        {
            bool existe = _qsos.Any(q => q.IndicativoContacto.Valor == indicativoContacto.Valor && q.FechaHoraInicio == fechaHoraInicio && q.Frecuencia.Hz == frecuencia.Hz && q.Modo == modo);
            return Task.FromResult(existe);
        }
    }

    /// <summary>Vacia el libro de practica (al salir de la demo).</summary>
    public void Vaciar()
    {
        lock (_bloqueo)
        {
            _qsos.Clear();
        }
    }

    private IReadOnlyList<Qso> Copia()
    {
        lock (_bloqueo)
        {
            return _qsos.OrderByDescending(q => q.FechaHoraInicio).ToList();
        }
    }

    private IReadOnlyList<Qso> Filtrar(FiltroQso? filtro)
    {
        IEnumerable<Qso> consulta = Copia();
        if (filtro is null)
        {
            return consulta.ToList();
        }

        if (!string.IsNullOrWhiteSpace(filtro.Indicativo))
        {
            consulta = consulta.Where(q => q.IndicativoContacto.Valor.Contains(filtro.Indicativo, StringComparison.OrdinalIgnoreCase));
        }

        if (filtro.Banda is not null)
        {
            consulta = consulta.Where(q => q.Frecuencia.ObtenerBanda() == filtro.Banda);
        }

        if (filtro.Modo is not null)
        {
            consulta = consulta.Where(q => q.Modo == filtro.Modo);
        }

        if (filtro.FechaDesde is not null)
        {
            consulta = consulta.Where(q => q.FechaHoraInicio >= filtro.FechaDesde);
        }

        if (filtro.FechaHasta is not null)
        {
            consulta = consulta.Where(q => q.FechaHoraInicio <= filtro.FechaHasta);
        }

        return consulta.ToList();
    }
}
