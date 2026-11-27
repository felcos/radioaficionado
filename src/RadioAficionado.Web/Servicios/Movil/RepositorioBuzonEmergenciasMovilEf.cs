using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Web.Data;

namespace RadioAficionado.Web.Servicios.Movil;

/// <summary>Repositorio EF del buzon de emergencias sobre el contexto de identidad. Toda consulta lleva el filtro de persona.</summary>
public sealed class RepositorioBuzonEmergenciasMovilEf : IRepositorioBuzonEmergenciasMovil
{
    private readonly ContextoIdentidadRadioAficionado _contexto;
    private readonly IUnidadDeTrabajoIdentidad _unidad;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="contexto">Contexto de identidad.</param>
    public RepositorioBuzonEmergenciasMovilEf(ContextoIdentidadRadioAficionado contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
        _unidad = new UnidadDeTrabajoIdentidad(_contexto);
    }

    /// <inheritdoc />
    public async Task<(MensajeEmergenciaMovil Mensaje, bool Nuevo)> AgregarSiNoExisteAsync(MensajeEmergenciaMovil mensaje, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        MensajeEmergenciaMovil? existente = await _contexto.MensajesEmergenciaMovil.AsNoTracking()
            .FirstOrDefaultAsync(m => m.UsuarioId == mensaje.UsuarioId && m.Id == mensaje.Id, ct).ConfigureAwait(false);
        if (existente is not null)
        {
            return (existente, false);
        }

        _contexto.MensajesEmergenciaMovil.Add(mensaje);
        try
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            _contexto.Entry(mensaje).State = EntityState.Detached;
            return (mensaje, true);
        }
        catch (DbUpdateException)
        {
            // Carrera: otro reintento del mismo telefono inserto la misma clave entre la lectura y la escritura.
            _contexto.Entry(mensaje).State = EntityState.Detached;
            MensajeEmergenciaMovil? ganador = await _contexto.MensajesEmergenciaMovil.AsNoTracking()
                .FirstOrDefaultAsync(m => m.UsuarioId == mensaje.UsuarioId && m.Id == mensaje.Id, ct).ConfigureAwait(false);
            if (ganador is null)
            {
                throw;
            }

            return (ganador, false);
        }
    }

    /// <inheritdoc />
    public Task<MensajeEmergenciaMovil?> ObtenerAsync(string usuarioId, Guid id, CancellationToken ct = default)
        => _contexto.MensajesEmergenciaMovil.AsNoTracking().FirstOrDefaultAsync(m => m.UsuarioId == usuarioId && m.Id == id, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MensajeEmergenciaMovil>> ListarAsync(string usuarioId, int maximo, CancellationToken ct = default)
        => await _contexto.MensajesEmergenciaMovil.AsNoTracking().Where(m => m.UsuarioId == usuarioId)
            .OrderByDescending(m => m.RecibidoEn).Take(Math.Clamp(maximo, 1, 200)).ToListAsync(ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MensajeEmergenciaMovil>> ListarPendientesAsync(string usuarioId, int maximo, CancellationToken ct = default)
        => await _contexto.MensajesEmergenciaMovil.AsNoTracking()
            .Where(m => m.UsuarioId == usuarioId && m.Estado == EstadoMensajeEmergenciaMovil.Recibido)
            .OrderBy(m => m.RecibidoEn).Take(Math.Clamp(maximo, 1, 500)).ToListAsync(ct).ConfigureAwait(false);

    /// <inheritdoc />
    public Task<int> ContarPendientesAsync(string usuarioId, CancellationToken ct = default)
        => _contexto.MensajesEmergenciaMovil.CountAsync(m => m.UsuarioId == usuarioId && m.Estado == EstadoMensajeEmergenciaMovil.Recibido, ct);

    /// <inheritdoc />
    public async Task AnotarIntentoAsync(string usuarioId, Guid id, CancellationToken ct = default)
    {
        MensajeEmergenciaMovil? m = await _contexto.MensajesEmergenciaMovil.FirstOrDefaultAsync(x => x.UsuarioId == usuarioId && x.Id == id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return;
        }

        m.Intentos++;
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        _contexto.Entry(m).State = EntityState.Detached;
    }

    /// <inheritdoc />
    public async Task<bool> CambiarEstadoAsync(string usuarioId, Guid id, EstadoMensajeEmergenciaMovil estado, string? motivo, DateTime ahora, CancellationToken ct = default)
    {
        MensajeEmergenciaMovil? m = await _contexto.MensajesEmergenciaMovil.FirstOrDefaultAsync(x => x.UsuarioId == usuarioId && x.Id == id, ct).ConfigureAwait(false);
        if (m is null || m.Estado != EstadoMensajeEmergenciaMovil.Recibido || estado == EstadoMensajeEmergenciaMovil.Recibido)
        {
            return false;
        }

        m.Estado = estado;
        m.ActualizadoEn = ahora;
        m.EntregadoEn = estado == EstadoMensajeEmergenciaMovil.Entregado ? ahora : null;
        m.MotivoDescarte = estado == EstadoMensajeEmergenciaMovil.Descartado ? motivo : null;
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        _contexto.Entry(m).State = EntityState.Detached;
        return true;
    }

    /// <inheritdoc />
    public async Task AplicarRetencionAsync(string usuarioId, DateTime recibidosAntesDe, DateTime finalesAntesDe, DateTime ahora, CancellationToken ct = default)
    {
        List<MensajeEmergenciaMovil> afectados = await _contexto.MensajesEmergenciaMovil
            .Where(m => m.UsuarioId == usuarioId
                && ((m.Estado == EstadoMensajeEmergenciaMovil.Recibido && m.RecibidoEn < recibidosAntesDe)
                    || (m.Estado != EstadoMensajeEmergenciaMovil.Recibido && m.ActualizadoEn < finalesAntesDe)))
            .ToListAsync(ct).ConfigureAwait(false);
        if (afectados.Count == 0)
        {
            return;
        }

        foreach (MensajeEmergenciaMovil m in afectados)
        {
            if (m.Estado == EstadoMensajeEmergenciaMovil.Recibido)
            {
                m.Estado = EstadoMensajeEmergenciaMovil.Descartado;
                m.MotivoDescarte = "caducado";
                m.ActualizadoEn = ahora;
            }
            else
            {
                _contexto.MensajesEmergenciaMovil.Remove(m);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        _contexto.ChangeTracker.Clear();
    }
}
