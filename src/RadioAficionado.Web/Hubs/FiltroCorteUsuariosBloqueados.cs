using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace RadioAficionado.Web.Hubs;

/// <summary>
/// Registro singleton de las conexiones SignalR abiertas por usuario. Permite cortarlas todas cuando el administrador bloquea una cuenta
/// (auditoria 2026-11-27, H4): sin esto, una conexion ya abierta (hub tunel, relay de SDR o de rig) seguiria viva tras el bloqueo.
/// </summary>
public sealed class RegistroConexionesHub
{
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, HubCallerContext>> _porUsuario = new();

    /// <summary>Numero de conexiones abiertas del usuario.</summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <returns>Conexiones registradas.</returns>
    public int Contar(string usuarioId)
    {
        return !string.IsNullOrWhiteSpace(usuarioId) && _porUsuario.TryGetValue(usuarioId, out ConcurrentDictionary<string, HubCallerContext>? conexiones)
            ? conexiones.Count
            : 0;
    }

    /// <summary>Registra una conexion.</summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <param name="contexto">Contexto de la conexion.</param>
    public void Registrar(string usuarioId, HubCallerContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return;
        }

        _porUsuario.GetOrAdd(usuarioId, _ => new ConcurrentDictionary<string, HubCallerContext>())[contexto.ConnectionId] = contexto;
    }

    /// <summary>Quita una conexion cerrada.</summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <param name="idConexion">Identificador de la conexion.</param>
    public void Quitar(string usuarioId, string idConexion)
    {
        if (!string.IsNullOrWhiteSpace(usuarioId) && _porUsuario.TryGetValue(usuarioId, out ConcurrentDictionary<string, HubCallerContext>? conexiones))
        {
            conexiones.TryRemove(idConexion, out _);
        }
    }

    /// <summary>Aborta todas las conexiones abiertas del usuario.</summary>
    /// <param name="usuarioId">Identificador del usuario.</param>
    /// <returns>Cuantas conexiones se abortaron.</returns>
    public int Cortar(string usuarioId)
    {
        if (string.IsNullOrWhiteSpace(usuarioId) || !_porUsuario.TryRemove(usuarioId, out ConcurrentDictionary<string, HubCallerContext>? conexiones))
        {
            return 0;
        }

        int cortadas = 0;
        foreach (HubCallerContext contexto in conexiones.Values)
        {
            contexto.Abort();
            cortadas++;
        }

        return cortadas;
    }
}

/// <summary>Filtro de hub que alimenta el <see cref="RegistroConexionesHub"/> al conectar y desconectar.</summary>
public sealed class FiltroCorteUsuariosBloqueados(RegistroConexionesHub registro) : IHubFilter
{
    /// <inheritdoc />
    public async Task OnConnectedAsync(HubLifetimeContext contexto, Func<HubLifetimeContext, Task> siguiente)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(siguiente);
        registro.Registrar(IdUsuario(contexto.Context), contexto.Context);
        await siguiente(contexto);
    }

    /// <inheritdoc />
    public async Task OnDisconnectedAsync(HubLifetimeContext contexto, Exception? excepcion, Func<HubLifetimeContext, Exception?, Task> siguiente)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(siguiente);
        registro.Quitar(IdUsuario(contexto.Context), contexto.Context.ConnectionId);
        await siguiente(contexto, excepcion);
    }

    private static string IdUsuario(HubCallerContext contexto)
    {
        return contexto.UserIdentifier ?? contexto.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
    }
}
