namespace RadioAficionado.Compartido.Contratos;

/// <summary>
/// Tipos de comando que se pueden enviar al rig de forma remota.
/// </summary>
public enum TipoComandoRig
{
    /// <summary>Cambiar frecuencia del VFO activo.</summary>
    CambiarFrecuencia,

    /// <summary>Cambiar modo de operacion (USB, LSB, FT8, etc.).</summary>
    CambiarModo,

    /// <summary>Cambiar banda activa.</summary>
    CambiarBanda,

    /// <summary>Activar o desactivar PTT.</summary>
    CambiarPtt,

    /// <summary>Cambiar VFO activo (A/B).</summary>
    CambiarVfo,

    /// <summary>Conectar al radio con configuracion especifica.</summary>
    Conectar,

    /// <summary>Desconectar del radio.</summary>
    Desconectar,

    /// <summary>Solicitar estado actual del rig.</summary>
    ObtenerEstado,

    /// <summary>Cambiar potencia de transmision.</summary>
    CambiarPotencia,

    /// <summary>Activar o desactivar modo split.</summary>
    CambiarSplit,

    // ---- Control de radio por perfiles (PRP control-rig-hamlib, Fase 4). Se anaden al final: no se renumera nada. ----
    // NO existe un comando para aprobar perfiles: la aprobacion es una ruta solo local del PC de casa.

    /// <summary>Listar el catalogo de radios (fabricantes y modelos).</summary>
    ListarCatalogo,

    /// <summary>Listar los perfiles de radio guardados.</summary>
    ListarPerfiles,

    /// <summary>Crear o editar un perfil (queda pendiente de aprobacion local). Payload: perfil (JSON).</summary>
    GuardarPerfil,

    /// <summary>Eliminar un perfil. Payload: perfilId, confirmado.</summary>
    EliminarPerfil,

    /// <summary>Activar un perfil aprobado. Payload: perfilId, confirmado.</summary>
    ActivarPerfil,

    /// <summary>Probar el CAT de un perfil aprobado. Payload: perfilId.</summary>
    ProbarCat,

    /// <summary>Probar el PTT de un perfil aprobado (maximo 2 s). Payload: perfilId.</summary>
    ProbarPtt,

    /// <summary>Obtener el estado del control de radio (conexion, motor, modo respaldo).</summary>
    ObtenerEstadoControlRig,

    /// <summary>Latido de quien mantiene el PTT: sin latido durante 2 s el PTT se libera.</summary>
    LatidoPtt,

    /// <summary>El cliente remoto se desconecto: se libera su PTT si lo tenia.</summary>
    ClienteDesconectado,

    /// <summary>Listar los puertos serie del PC de casa.</summary>
    ListarPuertos,

    /// <summary>Proponer un perfil con los valores derivados de las capacidades de un modelo. Payload: idHamlib, nombre, modeloNativo (opcional).</summary>
    ProponerPerfil,

    /// <summary>
    /// Parada de emergencia del seguimiento de satelites (solo la ordena el propietario): detiene el rotor, libera el PTT y pausa el
    /// seguimiento. Es la unica orden remota del seguimiento: detener nunca aumenta el riesgo.
    /// </summary>
    DetenerSeguimiento,

    // ---- Estacion compartida con roles (PRP estacion-compartida-roles). Se anaden al final: no se renumera nada. ----
    // NO existe un comando para aprobar miembros ni para cambiar sus privilegios: la aprobacion en modo estricto es solo local.

    /// <summary>Pedir el turno de transmision (un tercero o el propietario).</summary>
    PedirTurno,

    /// <summary>Liberar el turno o salir de la cola.</summary>
    LiberarTurno,

    /// <summary>El titular cede el turno a otra persona. Payload: destinoId.</summary>
    CederTurno,

    /// <summary>La web entrega a la estacion la politica (miembros, limites, invitaciones). Solo la envia el servidor web; payload: politica (JSON).</summary>
    SincronizarPolitica,

    /// <summary>Corte general o levantamiento del corte. Payload: activo (true o false). Cortar nunca aumenta el riesgo; levantarlo solo lo ordena el propietario.</summary>
    CorteGeneral,

    /// <summary>Expulsa a un miembro (revocacion o suspension). Payload: miembroId (usuario).</summary>
    ExpulsarMiembro,

    /// <summary>Senal de presencia del propietario (modo estricto).</summary>
    PresenciaPropietario,

    /// <summary>Obtener el estado de la estacion compartida (turno, cola, miembros conectados, cuotas propias).</summary>
    ObtenerEstadoEstacion
}
