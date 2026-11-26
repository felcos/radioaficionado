using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Servicio.Emergencias;

namespace RadioAficionado.Servicio.Hubs;

/// <summary>Metodos que el servidor invoca en el navegador para el modulo de emergencias.</summary>
public interface IClienteHubEmergencias
{
    /// <summary>Cambio en la cola o en un canal (sin contenidos de mensajes): la pantalla vuelve a pedir el estado.</summary>
    Task Aviso(AvisoCola aviso);
}

/// <summary>
/// Hub de avisos de emergencias. Solo el servidor emite: los clientes no pueden invocar nada. Acepta al propio equipo y a los dispositivos de la red local que el
/// middleware de emergencias autentico con PIN (el resto se cierra).
/// </summary>
public sealed class HubEmergencias : Hub<IClienteHubEmergencias>
{
    /// <inheritdoc />
    public override Task OnConnectedAsync()
    {
        Microsoft.AspNetCore.Http.HttpContext? http = Context.GetHttpContext();
        bool autenticado = http is not null && http.Items.ContainsKey(AccesoEmergenciasMiddleware.ItemDispositivo);
        if (http is not null && !AccesoEmergenciasMiddleware.EsLocal(http) && !autenticado)
        {
            Context.Abort();
            return Task.CompletedTask;
        }

        return base.OnConnectedAsync();
    }
}
