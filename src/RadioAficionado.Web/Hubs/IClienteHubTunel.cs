using RadioAficionado.Compartido.Contratos;

namespace RadioAficionado.Web.Hubs;

/// <summary>
/// Interfaz que define los metodos que el servidor web puede invocar
/// en el servicio local (RadioAficionado.Servicio) a traves del hub de tunel.
/// </summary>
public interface IClienteHubTunel
{
    /// <summary>
    /// Envia un comando al servicio local para que lo ejecute en el rig.
    /// </summary>
    /// <param name="comando">Comando remoto a ejecutar.</param>
    Task EjecutarComandoRig(ComandoRemotoRig comando);

    /// <summary>
    /// Comunica al servicio local quien es su propietario (el usuario de la clave de API con la que se conecto): el servicio rechaza
    /// los comandos de cualquier otro usuario.
    /// </summary>
    /// <param name="usuarioId">Identificador del usuario propietario.</param>
    Task RecibirPropietario(string usuarioId);

    /// <summary>
    /// Envia un ping al servicio local para verificar que sigue activo.
    /// </summary>
    Task Ping();

    /// <summary>
    /// Envia señalizacion WebRTC al servicio local (SDP offer/answer o candidato ICE).
    /// </summary>
    /// <param name="senalizacion">Mensaje de señalizacion.</param>
    Task RecibirSenalizacion(SenalizacionWebRtc senalizacion);

    /// <summary>Un invitado de SDR quiere unirse (el Servicio valida su token).</summary>
    /// <param name="union">Datos de la union.</param>
    Task UnirseSdr(UnirseSdrDto union);

    /// <summary>Un comando de un invitado de SDR.</summary>
    /// <param name="comando">Comando.</param>
    Task ComandoSdr(ComandoSdrDto comando);

    /// <summary>Un invitado de SDR se fue.</summary>
    /// <param name="idConexion">Conexion del invitado.</param>
    Task SalirSdr(string idConexion);

    /// <summary>Senalizacion WebRTC de una persona de la estacion compartida hacia el gestor de pares de casa (el actor lo fija la web).</summary>
    /// <param name="senalizacion">Senalizacion con actor y conexion.</param>
    /// <returns>Tarea.</returns>
    Task RecibirSenalizacionEstacion(SenalizacionEstacionDto senalizacion);

    /// <summary>
    /// Entrega a la estacion de casa un mensaje de emergencia que el movil de su propietario dejo en el buzon de la Web (ADR-043). La estacion
    /// lo mete en su cola de emergencias (idempotente por identificador) y acusa con <c>ReportarEmergenciaMovilRecibida</c>.
    /// </summary>
    /// <param name="mensaje">Mensaje saneado por la Web.</param>
    /// <returns>Tarea.</returns>
    Task RecibirEmergenciaMovil(EmergenciaMovilTunelDto mensaje);

}
