using Microsoft.AspNetCore.SignalR;

namespace RadioAficionado.Servicio.Hubs;

/// <summary>Metodos que el servidor invoca en el navegador para Packet y APRS por radio.</summary>
public interface IClienteHubPacket
{
    /// <summary>Una trama nueva del monitor (recibida o transmitida).</summary>
    Task Trama(object trama);

    /// <summary>Una estacion nueva o actualizada.</summary>
    Task Estacion(object estacion);

    /// <summary>Un mensaje saliente cambio de estado (enviando, confirmado, sin confirmar...).</summary>
    Task MensajeSaliente(object mensaje);

    /// <summary>Llego un mensaje para el usuario.</summary>
    Task MensajeEntrante(object mensaje);

    /// <summary>Cambio el estado del enlace, de la transmision o de otro componente.</summary>
    Task Estado(object estado);
}

/// <summary>
/// Hub local de Packet y APRS por radio. Solo el servidor emite: los clientes no pueden invocar nada (el hub no expone metodos). Lo protege
/// el middleware de proteccion local (Host y Origin) y no tiene ningun efecto sobre la transmision.
/// </summary>
public sealed class HubPacket : Hub<IClienteHubPacket>
{
}
