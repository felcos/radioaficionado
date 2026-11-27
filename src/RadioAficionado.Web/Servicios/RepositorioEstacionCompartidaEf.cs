using Microsoft.EntityFrameworkCore;
using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Web.Autenticacion;
using RadioAficionado.Web.Data;

namespace RadioAficionado.Web.Servicios;

/// <summary>Repositorio EF de la estacion compartida sobre el contexto de identidad. Todas las consultas estan acotadas por estacion (aislamiento entre propietarios).</summary>
public sealed class RepositorioEstacionCompartidaEf : IRepositorioEstacionCompartida
{
    private readonly ContextoIdentidadRadioAficionado _contexto;
    private readonly IUnidadDeTrabajoIdentidad _unidad;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="contexto">Contexto de identidad.</param>
    public RepositorioEstacionCompartidaEf(ContextoIdentidadRadioAficionado contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
        _unidad = new UnidadDeTrabajoIdentidad(_contexto);
    }

    /// <inheritdoc />
    public Task<EstacionCompartida?> ObtenerPorPropietarioAsync(string propietarioId, CancellationToken ct = default)
        => _contexto.EstacionesCompartidas.FirstOrDefaultAsync(e => e.PropietarioId == propietarioId, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<EstacionCompartida>> ListarEstacionesAsync(CancellationToken ct = default)
        => await _contexto.EstacionesCompartidas.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);

    /// <inheritdoc />
    public Task<EstacionCompartida?> ObtenerAsync(Guid estacionId, CancellationToken ct = default)
        => _contexto.EstacionesCompartidas.FirstOrDefaultAsync(e => e.Id == estacionId, ct);

    /// <inheritdoc />
    public Task AgregarEstacionAsync(EstacionCompartida estacion, CancellationToken ct = default)
    {
        _contexto.EstacionesCompartidas.Add(estacion);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<MiembroEstacion?> ObtenerMiembroAsync(Guid estacionId, string usuarioId, CancellationToken ct = default)
        => _contexto.MiembrosEstacion.FirstOrDefaultAsync(m => m.EstacionId == estacionId && m.UsuarioId == usuarioId, ct);

    /// <inheritdoc />
    public Task<MiembroEstacion?> ObtenerMiembroPorIdAsync(Guid estacionId, Guid miembroId, CancellationToken ct = default)
        => _contexto.MiembrosEstacion.FirstOrDefaultAsync(m => m.EstacionId == estacionId && m.Id == miembroId, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MiembroEstacion>> ListarMiembrosAsync(Guid estacionId, CancellationToken ct = default)
        => await _contexto.MiembrosEstacion.Where(m => m.EstacionId == estacionId).OrderBy(m => m.AltaEn).ToListAsync(ct).ConfigureAwait(false);

    private sealed record EstacionYMiembro(EstacionCompartida Estacion, MiembroEstacion Miembro);

    /// <inheritdoc />
    public async Task<IReadOnlyList<(EstacionCompartida Estacion, MiembroEstacion Miembro)>> EstacionesDeMiembroAsync(string usuarioId, CancellationToken ct = default)
    {
        List<EstacionYMiembro> filas = await (from m in _contexto.MiembrosEstacion
                                              join e in _contexto.EstacionesCompartidas on m.EstacionId equals e.Id
                                              where m.UsuarioId == usuarioId && m.Estado != EstadoMiembro.Revocado
                                              select new EstacionYMiembro(e, m)).ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(f => (f.Estacion, f.Miembro)).ToList();
    }

    /// <inheritdoc />
    public Task AgregarMiembroAsync(MiembroEstacion miembro, CancellationToken ct = default)
    {
        _contexto.MiembrosEstacion.Add(miembro);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PlantillaRol>> ListarPlantillasAsync(Guid estacionId, CancellationToken ct = default)
        => await _contexto.PlantillasRol.Where(p => p.EstacionId == estacionId).OrderBy(p => p.Nombre).ToListAsync(ct).ConfigureAwait(false);

    /// <inheritdoc />
    public Task AgregarPlantillaAsync(PlantillaRol plantilla, CancellationToken ct = default)
    {
        _contexto.PlantillasRol.Add(plantilla);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvitacionEstacion>> BuscarInvitacionesPorPrefijoAsync(string prefijo, CancellationToken ct = default)
        => await _contexto.InvitacionesEstacion.Where(i => i.Prefijo == prefijo).ToListAsync(ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvitacionEstacion>> ListarInvitacionesAsync(Guid estacionId, CancellationToken ct = default)
        => await _contexto.InvitacionesEstacion.Where(i => i.EstacionId == estacionId).OrderByDescending(i => i.CreadaEn).ToListAsync(ct).ConfigureAwait(false);

    /// <inheritdoc />
    public Task AgregarInvitacionAsync(InvitacionEstacion invitacion, CancellationToken ct = default)
    {
        _contexto.InvitacionesEstacion.Add(invitacion);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReservaEstacion>> ListarReservasAsync(Guid estacionId, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default)
    {
        // Solape: inicio < hasta y desde < fin.
        List<ReservaEstacion> lista = await _contexto.ReservasEstacion.Where(r => r.EstacionId == estacionId && r.Inicio < hasta && desde < r.Fin).ToListAsync(ct).ConfigureAwait(false);
        return lista.OrderBy(r => r.Inicio).ToList();
    }

    /// <inheritdoc />
    public Task AgregarReservaAsync(ReservaEstacion reserva, CancellationToken ct = default)
    {
        _contexto.ReservasEstacion.Add(reserva);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task EliminarReservaAsync(ReservaEstacion reserva, CancellationToken ct = default)
    {
        _contexto.ReservasEstacion.Remove(reserva);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<EntradaRegistroEstacion?> UltimaEntradaAsync(Guid estacionId, CancellationToken ct = default)
        => await _contexto.RegistroActividadEstacion.Where(e => e.EstacionId == estacionId).OrderByDescending(e => e.Secuencia).FirstOrDefaultAsync(ct).ConfigureAwait(false);

    /// <inheritdoc />
    public Task AgregarEntradaAsync(EntradaRegistroEstacion entrada, CancellationToken ct = default)
    {
        _contexto.RegistroActividadEstacion.Add(entrada);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EntradaRegistroEstacion>> ListarRegistroAsync(Guid estacionId, string? usuarioId, DateTimeOffset? desde, DateTimeOffset? hasta, int? maximo, CancellationToken ct = default)
    {
        IQueryable<EntradaRegistroEstacion> q = _contexto.RegistroActividadEstacion.AsNoTracking().Where(e => e.EstacionId == estacionId);
        if (usuarioId is not null)
        {
            q = q.Where(e => e.UsuarioId == usuarioId);
        }

        if (desde is { } d)
        {
            q = q.Where(e => e.Fecha >= d);
        }

        if (hasta is { } h)
        {
            q = q.Where(e => e.Fecha <= h);
        }

        if (maximo is { } m)
        {
            // Las ultimas m entradas, devueltas de la mas antigua a la mas reciente.
            List<EntradaRegistroEstacion> ultimas = await q.OrderByDescending(e => e.Secuencia).Take(m).ToListAsync(ct).ConfigureAwait(false);
            ultimas.Reverse();
            return ultimas;
        }

        return await q.OrderBy(e => e.Secuencia).ToListAsync(ct).ConfigureAwait(false);
    }

    private sealed record PuntoDeCadena(Guid Id, DateTimeOffset Fecha, long Secuencia);

    /// <inheritdoc />
    public async Task<int> EliminarRegistroAnteriorAsync(Guid estacionId, DateTimeOffset antesDe, CancellationToken ct = default)
    {
        // Solo un prefijo antiguo de la cadena (se corta en la primera entrada reciente) y nunca la ultima entrada (ancla de la verificacion).
        List<PuntoDeCadena> puntos = await _contexto.RegistroActividadEstacion.AsNoTracking()
            .Where(e => e.EstacionId == estacionId)
            .OrderBy(e => e.Secuencia)
            .Select(e => new PuntoDeCadena(e.Id, e.Fecha, e.Secuencia))
            .ToListAsync(ct).ConfigureAwait(false);
        List<Guid> ids = new();
        for (int i = 0; i < puntos.Count - 1 && puntos[i].Fecha < antesDe; i++)
        {
            ids.Add(puntos[i].Id);
        }

        if (ids.Count == 0)
        {
            return 0;
        }

        List<EntradaRegistroEstacion> aBorrar = await _contexto.RegistroActividadEstacion.Where(e => ids.Contains(e.Id)).ToListAsync(ct).ConfigureAwait(false);
        _contexto.RegistroActividadEstacion.RemoveRange(aBorrar);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return aBorrar.Count;
    }

    /// <inheritdoc />
    public async Task<int> AnonimizarUsuarioAsync(string usuarioId, DateTimeOffset antesDe, CancellationToken ct = default)
    {
        List<EntradaRegistroEstacion> entradas = await _contexto.RegistroActividadEstacion.Where(e => e.UsuarioId == usuarioId && e.Fecha < antesDe).ToListAsync(ct).ConfigureAwait(false);
        foreach (EntradaRegistroEstacion e in entradas)
        {
            // La huella (dentro del hash) conserva la cadena; el identificador y cualquier dato libre desaparecen.
            e.UsuarioId = null;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return entradas.Count;
    }

    /// <inheritdoc />
    public Task GuardarCambiosAsync(CancellationToken ct = default) => _unidad.GuardarCambiosAsync(ct);
}

/// <summary>Datos de usuario que necesita la estacion, leidos de Identity.</summary>
public sealed class ProveedorDatosUsuarioEstacion : IProveedorDatosUsuarioEstacion
{
    private readonly ContextoIdentidadRadioAficionado _contexto;

    /// <summary>Crea el proveedor.</summary>
    /// <param name="contexto">Contexto de identidad.</param>
    public ProveedorDatosUsuarioEstacion(ContextoIdentidadRadioAficionado contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
    }

    /// <inheritdoc />
    public async Task<DatosUsuarioEstacion?> ObtenerAsync(string usuarioId, CancellationToken ct = default)
    {
        return await _contexto.Users.AsNoTracking()
            .Where(x => x.Id == usuarioId)
            .Select(x => new DatosUsuarioEstacion(
                x.Indicativo,
                x.RegionItu,
                _contexto.UserClaims.Any(c => c.UserId == x.Id && c.ClaimType == ClaimsCuenta.IndicativoVerificado && c.ClaimValue == ClaimsCuenta.ValorSi)))
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }
}
