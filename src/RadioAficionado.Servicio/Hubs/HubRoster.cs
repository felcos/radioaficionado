using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Servicio.Dtos;
using RadioAficionado.Servicio.Interoperabilidad;

namespace RadioAficionado.Servicio.Hubs;

/// <summary>Metodos que el servidor invoca en el navegador para el roster, el mapa en vivo y el monitor de UDP.</summary>
public interface IClienteHubRoster
{
    /// <summary>Una estacion nueva o actualizada.</summary>
    Task EstacionActualizada(EstacionRosterDto estacion, bool esNueva);

    /// <summary>Claves de estaciones que caducaron.</summary>
    Task EstacionesCaducadas(IReadOnlyList<string> claves);

    /// <summary>El roster se vacio (con el motivo).</summary>
    Task RosterLimpiado(string motivo);

    /// <summary>Aviso por necesidad.</summary>
    Task AvisoNecesidad(AvisoRosterDto aviso);

    /// <summary>Una linea nueva del monitor de UDP.</summary>
    Task EntradaMonitor(EntradaMonitorDto entrada);

    /// <summary>Cambio del diagnostico de un componente.</summary>
    Task DiagnosticoCambiado(DiagnosticoUdp diagnostico);
}

/// <summary>
/// Hub local del roster, del mapa en vivo y del monitor de UDP. Solo el servidor emite; los clientes no pueden invocar nada
/// (el hub no expone metodos). Lo protege el middleware de proteccion local (Host y Origin).
/// </summary>
public sealed class HubRoster : Hub<IClienteHubRoster>
{
}
