using Microsoft.AspNetCore.SignalR;

namespace RadioAficionado.Servicio.Hubs;

/// <summary>Metodos que el servidor invoca en el navegador para el correo de radio (Winlink).</summary>
public interface IClienteHubCorreo
{
    /// <summary>Progreso de la sesion en curso (fase y texto tecnico, sin credenciales ni cuerpos).</summary>
    Task Sesion(object progreso);

    /// <summary>Llegaron mensajes nuevos (solo remitente y asunto, para notificar).</summary>
    Task MensajesNuevos(object mensajes);
}

/// <summary>
/// Hub local del correo de radio. Solo el servidor emite: los clientes no pueden invocar nada (no expone metodos). Lo protege el middleware de proteccion local
/// (Host y Origin) y solo se ofrece en el equipo del usuario: no existe en la web publica.
/// </summary>
public sealed class HubCorreo : Hub<IClienteHubCorreo>
{
    /// <inheritdoc />
    public override Task OnConnectedAsync()
    {
        System.Net.IPAddress? origen = Context.GetHttpContext()?.Connection.RemoteIpAddress;
        if (origen is not null && !System.Net.IPAddress.IsLoopback(origen))
        {
            Context.Abort();
            return Task.CompletedTask;
        }

        return base.OnConnectedAsync();
    }
}
