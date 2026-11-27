using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Web.Data;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>Resultado de eliminar un usuario.</summary>
/// <param name="Correcto">True si el usuario se elimino.</param>
/// <param name="HilosReasignados">Hilos del foro que pasaron a "usuario eliminado".</param>
/// <param name="RespuestasReasignadas">Respuestas del foro que pasaron a "usuario eliminado".</param>
/// <param name="Errores">Errores de Identity, si los hubo.</param>
public sealed record ResultadoEliminacionUsuario(bool Correcto, int HilosReasignados, int RespuestasReasignadas, IReadOnlyList<string> Errores);

/// <summary>Elimina usuarios sin romper el foro (L7, revision 2026-11-27).</summary>
public interface IServicioEliminacionUsuarios
{
    /// <summary>Reasigna los mensajes del foro del usuario al autor "usuario eliminado" y elimina la cuenta (con su cascada: claves de API, telefonos, estacion compartida y membresias).</summary>
    /// <param name="usuario">Usuario a eliminar.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoEliminacionUsuario> EliminarAsync(UsuarioRadio usuario, CancellationToken ct = default);
}

/// <summary>
/// Las claves foraneas de <c>autor_id</c> del foro son <c>Restrict</c> (no se pueden borrar mensajes ajenos en cascada), asi que antes de borrar la cuenta
/// los mensajes pasan a una cuenta reservada "usuario eliminado": sin contrasena, sin correo, bloqueada para siempre y oculta en el directorio y en el
/// panel. No requiere migracion: es una fila de <c>usuarios</c> con identificador fijo.
/// </summary>
public sealed class ServicioEliminacionUsuarios(
    ContextoIdentidadRadioAficionado contexto,
    UserManager<UsuarioRadio> usuarios,
    IUnidadDeTrabajoIdentidad unidad,
    ILogger<ServicioEliminacionUsuarios> logger) : IServicioEliminacionUsuarios
{
    /// <summary>Identificador fijo de la cuenta reservada "usuario eliminado".</summary>
    public const string IdUsuarioEliminado = "usuario-eliminado-0000";

    /// <summary>Indicativo de la cuenta reservada.</summary>
    public const string IndicativoUsuarioEliminado = "ELIMINADO";

    /// <summary>True si el identificador es el de la cuenta reservada.</summary>
    /// <param name="id">Identificador de usuario.</param>
    /// <returns>True si es la cuenta reservada.</returns>
    public static bool EsUsuarioEliminado(string? id) => string.Equals(id, IdUsuarioEliminado, StringComparison.Ordinal);

    /// <inheritdoc />
    public async Task<ResultadoEliminacionUsuario> EliminarAsync(UsuarioRadio usuario, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        if (EsUsuarioEliminado(usuario.Id))
        {
            return new ResultadoEliminacionUsuario(false, 0, 0, ["reservado"]);
        }

        try
        {
            // Todo o nada: si Identity no puede borrar la cuenta, los mensajes vuelven a su autor (la excepcion deshace la transaccion).
            return await unidad.EjecutarEnTransaccionAsync(async token =>
            {
                await AsegurarUsuarioReservadoAsync(token);

                List<HiloForo> hilos = await contexto.HilosForo.Where(h => h.AutorId == usuario.Id).ToListAsync(token);
                foreach (HiloForo hilo in hilos)
                {
                    hilo.AutorId = IdUsuarioEliminado;
                }

                List<RespuestaForo> respuestas = await contexto.RespuestasForo.Where(r => r.AutorId == usuario.Id).ToListAsync(token);
                foreach (RespuestaForo respuesta in respuestas)
                {
                    respuesta.AutorId = IdUsuarioEliminado;
                }

                await unidad.GuardarCambiosAsync(token);

                IdentityResult resultado = await usuarios.DeleteAsync(usuario);
                if (!resultado.Succeeded)
                {
                    throw new FalloIdentidadAlEliminarException(resultado.Errors.Select(e => e.Code).ToList());
                }

                return new ResultadoEliminacionUsuario(true, hilos.Count, respuestas.Count, []);
            }, ct);
        }
        catch (FalloIdentidadAlEliminarException ex)
        {
            logger.LogWarning("Identity no pudo eliminar al usuario {UsuarioId}: {Errores}", usuario.Id, string.Join(";", ex.Codigos));
            contexto.ChangeTracker.Clear();
            return new ResultadoEliminacionUsuario(false, 0, 0, ex.Codigos);
        }
    }

    private sealed class FalloIdentidadAlEliminarException(IReadOnlyList<string> codigos) : Exception("Identity no pudo eliminar al usuario.")
    {
        public IReadOnlyList<string> Codigos { get; } = codigos;
    }

    private async Task AsegurarUsuarioReservadoAsync(CancellationToken ct)
    {
        if (await contexto.Users.AnyAsync(u => u.Id == IdUsuarioEliminado, ct))
        {
            return;
        }

        UsuarioRadio reservado = new()
        {
            Id = IdUsuarioEliminado,
            UserName = "usuario-eliminado",
            NormalizedUserName = "USUARIO-ELIMINADO",
            Indicativo = IndicativoUsuarioEliminado,
            Nombre = "Usuario eliminado / Deleted user",
            FechaRegistro = DateTime.UtcNow,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            LockoutEnabled = true,
            LockoutEnd = DateTimeOffset.MaxValue,
            EmailConfirmed = false,
            PasswordHash = null
        };
        contexto.Users.Add(reservado);
        await unidad.GuardarCambiosAsync(ct);
    }
}
