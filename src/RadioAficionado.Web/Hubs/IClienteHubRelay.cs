using RadioAficionado.Compartido.Contratos;

namespace RadioAficionado.Web.Hubs;

/// <summary>
/// Interfaz que define los metodos que el servidor web puede invocar
/// en el navegador del usuario a traves del hub de relay.
/// </summary>
public interface IClienteHubRelay
{
    /// <summary>
    /// Envia el estado actual del rig al navegador del usuario.
    /// </summary>
    /// <param name="estado">Estado actualizado del rig.</param>
    Task RecibirEstadoRig(EstadoRigRemotoDto estado);

    /// <summary>
    /// Envia la respuesta de un comando al navegador del usuario.
    /// </summary>
    /// <param name="respuesta">Respuesta del comando ejecutado.</param>
    Task RecibirRespuestaComando(RespuestaRemotoRig respuesta);

    /// <summary>
    /// Notifica al navegador si el servicio local esta conectado o desconectado.
    /// </summary>
    /// <param name="conectado">True si el servicio esta conectado, false si se desconecto.</param>
    Task RecibirConexionServicio(bool conectado);

    /// <summary>
    /// Envia una linea de espectro (waterfall) al browser para visualizacion remota.
    /// </summary>
    /// <param name="linea">Linea de espectro comprimida.</param>
    Task RecibirLineaEspectro(LineaEspectroRemotaDto linea);

    /// <summary>
    /// Envia un mensaje decodificado (FT8, CW, etc.) al browser.
    /// </summary>
    /// <param name="mensaje">Mensaje decodificado.</param>
    Task RecibirMensajeDecodificado(MensajeDecodificadoRemotoDto mensaje);

    /// <summary>
    /// Envia al navegador del propietario un spot del DX Cluster de su Servicio local (solo lectura).
    /// </summary>
    /// <param name="spot">Spot.</param>
    Task RecibirSpotDx(SpotDxRemotoDto spot);

    /// <summary>
    /// Envia señalizacion WebRTC al browser (SDP offer/answer o candidato ICE).
    /// </summary>
    /// <param name="senalizacion">Mensaje de señalizacion.</param>
    Task RecibirSenalizacion(SenalizacionWebRtc senalizacion);

    /// <summary>
    /// Estado del seguimiento de un satelite (solo lectura: azimut, elevacion y estado, sin ubicacion ni configuracion del rotor).
    /// </summary>
    /// <param name="estado">Estado del seguimiento.</param>
    /// <returns>Tarea.</returns>
    Task RecibirEstadoSeguimiento(EstadoSeguimientoRemotoDto estado);

    /// <summary>Aviso de la estacion compartida para esta persona (turno concedido o perdido, cuota, propietario ha tomado la radio, proteccion...).</summary>
    /// <param name="aviso">Aviso con codigo estable.</param>
    /// <returns>Tarea.</returns>
    Task RecibirAvisoEstacion(AvisoEstacionDto aviso);

    /// <summary>Estado del turno y de la estacion compartida.</summary>
    /// <param name="estado">Estado.</param>
    /// <returns>Tarea.</returns>
    Task RecibirEstadoEstacion(EstadoEstacionDto estado);

    /// <summary>El propietario (o una suspension, revocacion o corte) saco a esta conexion de la estacion.</summary>
    /// <param name="codigo">Codigo estable del motivo.</param>
    /// <returns>Tarea.</returns>
    Task RecibirExpulsion(string codigo);

    /// <summary>Senalizacion WebRTC del par de audio de esta conexion con la estacion compartida.</summary>
    /// <param name="senalizacion">Senalizacion.</param>
    /// <returns>Tarea.</returns>
    Task RecibirSenalizacionEstacion(SenalizacionEstacionDto senalizacion);

}
