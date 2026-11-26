using RadioAficionado.Dominio.Estaciones;

namespace RadioAficionado.Aplicacion.Estaciones;

/// <summary>Repositorio en memoria de la estacion compartida (pruebas, modo demo y estacion sin base de datos). Seguro para uso concurrente.</summary>
public sealed class RepositorioEstacionMemoria : IRepositorioEstacionCompartida
{
    private readonly object _bloqueo = new();
    private readonly List<EstacionCompartida> _estaciones = new();
    private readonly List<MiembroEstacion> _miembros = new();
    private readonly List<PlantillaRol> _plantillas = new();
    private readonly List<InvitacionEstacion> _invitaciones = new();
    private readonly List<ReservaEstacion> _reservas = new();
    private readonly List<EntradaRegistroEstacion> _registro = new();

    /// <summary>Entradas del registro tal como estan guardadas (para que las pruebas puedan alterarlas).</summary>
    public IList<EntradaRegistroEstacion> RegistroCrudo => _registro;

    /// <inheritdoc />
    public Task<EstacionCompartida?> ObtenerPorPropietarioAsync(string propietarioId, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult(_estaciones.FirstOrDefault(e => e.PropietarioId == propietarioId));
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<EstacionCompartida>> ListarEstacionesAsync(CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult<IReadOnlyList<EstacionCompartida>>(_estaciones.ToList());
        }
    }

    /// <inheritdoc />
    public Task<EstacionCompartida?> ObtenerAsync(Guid estacionId, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult(_estaciones.FirstOrDefault(e => e.Id == estacionId));
        }
    }

    /// <inheritdoc />
    public Task AgregarEstacionAsync(EstacionCompartida estacion, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            if (_estaciones.Any(e => e.PropietarioId == estacion.PropietarioId))
            {
                throw new InvalidOperationException("Un propietario solo puede tener una estacion.");
            }

            _estaciones.Add(estacion);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<MiembroEstacion?> ObtenerMiembroAsync(Guid estacionId, string usuarioId, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult(_miembros.FirstOrDefault(m => m.EstacionId == estacionId && m.UsuarioId == usuarioId));
        }
    }

    /// <inheritdoc />
    public Task<MiembroEstacion?> ObtenerMiembroPorIdAsync(Guid estacionId, Guid miembroId, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult(_miembros.FirstOrDefault(m => m.EstacionId == estacionId && m.Id == miembroId));
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<MiembroEstacion>> ListarMiembrosAsync(Guid estacionId, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult<IReadOnlyList<MiembroEstacion>>(_miembros.Where(m => m.EstacionId == estacionId).ToList());
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<(EstacionCompartida Estacion, MiembroEstacion Miembro)>> EstacionesDeMiembroAsync(string usuarioId, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            List<(EstacionCompartida, MiembroEstacion)> lista = _miembros
                .Where(m => m.UsuarioId == usuarioId && m.Estado != EstadoMiembro.Revocado)
                .Select(m => (_estaciones.First(e => e.Id == m.EstacionId), m))
                .ToList();
            return Task.FromResult<IReadOnlyList<(EstacionCompartida, MiembroEstacion)>>(lista);
        }
    }

    /// <inheritdoc />
    public Task AgregarMiembroAsync(MiembroEstacion miembro, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            if (_miembros.Any(m => m.EstacionId == miembro.EstacionId && m.UsuarioId == miembro.UsuarioId))
            {
                throw new InvalidOperationException("La persona ya es miembro de la estacion.");
            }

            _miembros.Add(miembro);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<PlantillaRol>> ListarPlantillasAsync(Guid estacionId, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult<IReadOnlyList<PlantillaRol>>(_plantillas.Where(p => p.EstacionId == estacionId).ToList());
        }
    }

    /// <inheritdoc />
    public Task AgregarPlantillaAsync(PlantillaRol plantilla, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            _plantillas.Add(plantilla);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<InvitacionEstacion>> BuscarInvitacionesPorPrefijoAsync(string prefijo, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult<IReadOnlyList<InvitacionEstacion>>(_invitaciones.Where(i => i.Prefijo == prefijo).ToList());
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<InvitacionEstacion>> ListarInvitacionesAsync(Guid estacionId, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult<IReadOnlyList<InvitacionEstacion>>(_invitaciones.Where(i => i.EstacionId == estacionId).ToList());
        }
    }

    /// <inheritdoc />
    public Task AgregarInvitacionAsync(InvitacionEstacion invitacion, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            _invitaciones.Add(invitacion);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ReservaEstacion>> ListarReservasAsync(Guid estacionId, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult<IReadOnlyList<ReservaEstacion>>(_reservas.Where(r => r.EstacionId == estacionId && r.SeSolapaCon(desde, hasta)).OrderBy(r => r.Inicio).ToList());
        }
    }

    /// <inheritdoc />
    public Task AgregarReservaAsync(ReservaEstacion reserva, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            _reservas.Add(reserva);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task EliminarReservaAsync(ReservaEstacion reserva, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            _reservas.Remove(reserva);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<EntradaRegistroEstacion?> UltimaEntradaAsync(Guid estacionId, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            return Task.FromResult(_registro.Where(e => e.EstacionId == estacionId).LastOrDefault());
        }
    }

    /// <inheritdoc />
    public Task AgregarEntradaAsync(EntradaRegistroEstacion entrada, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            _registro.Add(entrada);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<EntradaRegistroEstacion>> ListarRegistroAsync(Guid estacionId, string? usuarioId, DateTimeOffset? desde, DateTimeOffset? hasta, int? maximo, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            IEnumerable<EntradaRegistroEstacion> consulta = _registro.Where(e => e.EstacionId == estacionId);
            if (usuarioId is not null)
            {
                consulta = consulta.Where(e => e.UsuarioId == usuarioId);
            }

            if (desde is not null)
            {
                consulta = consulta.Where(e => e.Fecha >= desde);
            }

            if (hasta is not null)
            {
                consulta = consulta.Where(e => e.Fecha <= hasta);
            }

            List<EntradaRegistroEstacion> lista = consulta.ToList();
            if (maximo is { } m && lista.Count > m)
            {
                lista = lista.Skip(lista.Count - m).ToList();
            }

            return Task.FromResult<IReadOnlyList<EntradaRegistroEstacion>>(lista);
        }
    }

    /// <inheritdoc />
    public Task<int> EliminarRegistroAnteriorAsync(Guid estacionId, DateTimeOffset antesDe, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            List<EntradaRegistroEstacion> delEstacion = _registro.Where(e => e.EstacionId == estacionId).ToList();
            int borradas = 0;
            // Solo un prefijo de la cadena y nunca la ultima entrada.
            for (int i = 0; i < delEstacion.Count - 1 && delEstacion[i].Fecha < antesDe; i++)
            {
                _registro.Remove(delEstacion[i]);
                borradas++;
            }

            return Task.FromResult(borradas);
        }
    }

    /// <inheritdoc />
    public Task<int> AnonimizarUsuarioAsync(string usuarioId, DateTimeOffset antesDe, CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            int n = 0;
            foreach (EntradaRegistroEstacion e in _registro.Where(x => x.UsuarioId == usuarioId && x.Fecha < antesDe))
            {
                e.UsuarioId = null;
                n++;
            }

            return Task.FromResult(n);
        }
    }

    /// <inheritdoc />
    public Task GuardarCambiosAsync(CancellationToken ct = default) => Task.CompletedTask;
}
