using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Web.Hubs;

namespace RadioAficionado.Web.Servicios.Movil;

/// <summary>
/// Entrega a la estacion de casa las ordenes de turno que llegan por la API REST del movil. La web SOLO identifica (fija el actor y el
/// cliente con la sesion autenticada) y reenvia: la estacion decide. Es el equivalente REST del reenvio que hace el hub del relay.
/// </summary>
public sealed class EmisorOrdenesEstacionMovil
{
    private readonly IHubContext<HubTunelServicio, IClienteHubTunel> _tunel;
    private readonly RegistroServiciosConectados _servicios;
    private readonly RegistroEstacionesConectadas _estaciones;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el emisor.</summary>
    /// <param name="tunel">Contexto del hub de la estacion de casa.</param>
    /// <param name="servicios">Estaciones de casa conectadas.</param>
    /// <param name="estaciones">Registro de comandos de miembros (la respuesta se descarta: el estado llega por el hub).</param>
    /// <param name="reloj">Reloj.</param>
    public EmisorOrdenesEstacionMovil(
        IHubContext<HubTunelServicio, IClienteHubTunel> tunel,
        RegistroServiciosConectados servicios,
        RegistroEstacionesConectadas estaciones,
        TimeProvider reloj)
    {
        _tunel = tunel ?? throw new ArgumentNullException(nameof(tunel));
        _servicios = servicios ?? throw new ArgumentNullException(nameof(servicios));
        _estaciones = estaciones ?? throw new ArgumentNullException(nameof(estaciones));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>true si la estacion de casa del propietario esta conectada.</summary>
    /// <param name="propietarioId">Propietario.</param>
    /// <returns>true si hay conexion.</returns>
    public bool EstaConectada(string propietarioId) => !string.IsNullOrWhiteSpace(_servicios.ObtenerConnectionId(propietarioId));

    /// <summary>Envia una orden de turno (o de estado) a la estacion de casa en nombre de una persona.</summary>
    /// <param name="propietarioId">Propietario de la estacion.</param>
    /// <param name="actorId">Persona (de la sesion).</param>
    /// <param name="estacionId">Estacion compartida.</param>
    /// <param name="dispositivoId">Dispositivo movil (identifica al cliente ante el arbitro de PTT).</param>
    /// <param name="tipo">Orden.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>false si la estacion no esta conectada.</returns>
    public async Task<bool> EnviarAsync(string propietarioId, string actorId, Guid estacionId, Guid dispositivoId, TipoComandoRig tipo, CancellationToken ct = default)
    {
        string? conexion = _servicios.ObtenerConnectionId(propietarioId);
        if (string.IsNullOrWhiteSpace(conexion))
        {
            return false;
        }

        Dictionary<string, string> carga = new() { ["clienteId"] = HubRelayRig.PrefijoClienteMovil + dispositivoId.ToString("N") };
        ComandoRemotoRig orden = new(Guid.NewGuid(), tipo, propietarioId, carga, _reloj.GetUtcNow().UtcDateTime) { ActorId = actorId, EstacionId = estacionId };
        _estaciones.RegistrarComando(orden.Id, RegistroEstacionesConectadas.SinDestino, _reloj.GetUtcNow());
        await _tunel.Clients.Client(conexion).EjecutarComandoRig(orden).ConfigureAwait(false);
        return true;
    }
}
