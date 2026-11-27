using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace RadioAficionado.Web.Hubs;

/// <summary>Opciones del limite de invocaciones de metodos de hub por conexion (seccion <c>Hubs:LimiteInvocaciones</c>).</summary>
public sealed class OpcionesLimiteInvocacionesHub
{
    /// <summary>Nombre de la seccion de configuracion.</summary>
    public const string Seccion = "Hubs:LimiteInvocaciones";

    /// <summary>Invocaciones maximas por conexion dentro de la ventana (por defecto 120).</summary>
    public int Maximo { get; set; } = 120;

    /// <summary>Longitud de la ventana deslizante en segundos (por defecto 10: 12 invocaciones/s de media con rafagas de hasta 120).</summary>
    public int VentanaSegundos { get; set; } = 10;
}

/// <summary>
/// Filtro de hub con ventana deslizante por conexion: el middleware HTTP solo ve la negociacion, no las invocaciones sobre un WebSocket ya abierto,
/// asi que una conexion autenticada podria inundar el hub. Al superar el limite la invocacion se rechaza con <see cref="HubException"/> (la conexion sigue viva).
/// </summary>
public sealed class FiltroLimiteInvocacionesHub : IHubFilter
{
    private readonly OpcionesLimiteInvocacionesHub _opciones;
    private readonly Func<DateTime> _reloj;
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _invocaciones = new();

    /// <summary>Crea el filtro.</summary>
    /// <param name="opciones">Limite y ventana.</param>
    /// <param name="reloj">Reloj (null = UTC real; las pruebas inyectan uno propio).</param>
    public FiltroLimiteInvocacionesHub(OpcionesLimiteInvocacionesHub opciones, Func<DateTime>? reloj = null)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        _opciones = new OpcionesLimiteInvocacionesHub
        {
            Maximo = opciones.Maximo > 0 ? opciones.Maximo : 120,
            VentanaSegundos = opciones.VentanaSegundos > 0 ? opciones.VentanaSegundos : 10
        };
        _reloj = reloj ?? (() => DateTime.UtcNow);
    }

    /// <summary>Conexiones con registro de invocaciones (para pruebas y diagnostico).</summary>
    public int ConexionesSeguidas => _invocaciones.Count;

    /// <summary>Registra una invocacion de la conexion y dice si cabe en la ventana.</summary>
    /// <param name="idConexion">Identificador de la conexion.</param>
    /// <returns>True si se admite.</returns>
    public bool Admitir(string idConexion)
    {
        DateTime ahora = _reloj();
        Queue<DateTime> cola = _invocaciones.GetOrAdd(idConexion, _ => new Queue<DateTime>());

        lock (cola)
        {
            while (cola.Count > 0 && (ahora - cola.Peek()).TotalSeconds >= _opciones.VentanaSegundos)
            {
                cola.Dequeue();
            }

            if (cola.Count >= _opciones.Maximo)
            {
                return false;
            }

            cola.Enqueue(ahora);
            return true;
        }
    }

    /// <inheritdoc />
    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext contexto, Func<HubInvocationContext, ValueTask<object?>> siguiente)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(siguiente);

        if (!Admitir(contexto.Context.ConnectionId))
        {
            throw new HubException("Demasiadas invocaciones: espera un momento.");
        }

        return await siguiente(contexto);
    }

    /// <inheritdoc />
    public Task OnDisconnectedAsync(HubLifetimeContext contexto, Exception? excepcion, Func<HubLifetimeContext, Exception?, Task> siguiente)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(siguiente);

        _invocaciones.TryRemove(contexto.Context.ConnectionId, out _);
        return siguiente(contexto, excepcion);
    }
}
