namespace RadioAficionado.Dominio.Emergencias;

/// <summary>Disponibilidad de un canal de envio.</summary>
/// <param name="Disponible">Si se puede usar ahora.</param>
/// <param name="Causa">Codigo de la causa si no esta disponible (por ejemplo <c>sin_pasarela</c>).</param>
/// <param name="Accion">Codigo de la accion recomendada (por ejemplo <c>configurar_winlink</c>).</param>
public sealed record DisponibilidadCanal(bool Disponible, string? Causa = null, string? Accion = null);

/// <summary>Resultado de intentar enviar un mensaje por un canal.</summary>
public enum ResultadoEnvio
{
    /// <summary>El canal acepto el mensaje; falta su confirmacion de entrega.</summary>
    Aceptado,

    /// <summary>Se preparo la salida manual (paquete, hoja, texto de voz); falta que el operador la confirme.</summary>
    Preparado,

    /// <summary>Fallo (ver motivo); el mensaje no se pierde.</summary>
    Fallo
}

/// <summary>Salida generada por un canal manual.</summary>
/// <param name="NombreFichero">Nombre sugerido.</param>
/// <param name="TipoContenido">Tipo de contenido (por ejemplo <c>application/json</c>).</param>
/// <param name="Contenido">Bytes.</param>
public sealed record SalidaManual(string NombreFichero, string TipoContenido, byte[] Contenido);

/// <summary>Solicitud de envio de un mensaje por un canal.</summary>
/// <param name="Mensaje">Mensaje con su contenido en claro.</param>
/// <param name="Formulario">Definicion del formulario (para dar formato al texto), o nula.</param>
/// <param name="Texto">Texto plano del mensaje ya formateado en el idioma activo.</param>
/// <param name="Idioma">Idioma de presentacion.</param>
public sealed record SolicitudEnvioCanal(MensajeEmergencia Mensaje, DefinicionFormulario? Formulario, string Texto, string Idioma);

/// <summary>Resultado de un envio por un canal.</summary>
/// <param name="Resultado">Resultado.</param>
/// <param name="Referencia">Referencia del canal para consultar la entrega despues.</param>
/// <param name="Motivo">Codigo del motivo si fallo (nunca el contenido del mensaje).</param>
/// <param name="Salida">Salida manual generada, si la hay.</param>
public sealed record ResultadoEnvioCanal(ResultadoEnvio Resultado, string? Referencia = null, string? Motivo = null, SalidaManual? Salida = null);

/// <summary>Estado de entrega que informa un canal para una referencia.</summary>
public enum EstadoEntregaCanal
{
    /// <summary>Aun en curso.</summary>
    EnCurso,

    /// <summary>Entregado y confirmado por el canal.</summary>
    Entregado,

    /// <summary>La entrega fallo.</summary>
    Fallido,

    /// <summary>El canal no sabe (referencia desconocida).</summary>
    Desconocido
}

/// <summary>
/// Canal por el que sale un mensaje de emergencia. Los automaticos los usa la cola sola; los manuales solo se ofrecen y la entrega la confirma el operador.
/// Toda transmision por radio pasa por el controlador de transmision y el coordinador de PTT: un canal nunca transmite por su cuenta.
/// </summary>
public interface ICanalDeEnvio
{
    /// <summary>Identificador estable (<c>fichero</c>, <c>impresion</c>, <c>voz</c>, <c>winlink</c>, <c>aprs</c>).</summary>
    string Id { get; }

    /// <summary>Automatico o manual.</summary>
    TipoCanalEnvio Tipo { get; }

    /// <summary>True si sale del equipo hacia otras personas o por radio (exige confirmacion expresa con mensajes de ejercicio).</summary>
    bool EsReal { get; }

    /// <summary>Consulta si el canal se puede usar ahora.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Disponibilidad.</returns>
    Task<DisponibilidadCanal> ConsultarDisponibilidadAsync(CancellationToken ct = default);

    /// <summary>Envia (o prepara, si es manual) un mensaje.</summary>
    /// <param name="solicitud">Solicitud.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<ResultadoEnvioCanal> EnviarAsync(SolicitudEnvioCanal solicitud, CancellationToken ct = default);

    /// <summary>Consulta si el canal confirmo la entrega de una referencia devuelta por <see cref="EnviarAsync"/>.</summary>
    /// <param name="referencia">Referencia.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado. Los canales manuales devuelven <see cref="EstadoEntregaCanal.Desconocido"/>: solo el operador confirma.</returns>
    Task<EstadoEntregaCanal> ConfirmarAsync(string referencia, CancellationToken ct = default);
}

/// <summary>Almacen local (solo SQLite) de formularios, mensajes, redes y dispositivos de emergencias.</summary>
public interface IRepositorioEmergencias
{
    /// <summary>Lista los formularios guardados.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Formularios.</returns>
    Task<IReadOnlyList<FormularioGuardado>> ListarFormulariosAsync(CancellationToken ct = default);

    /// <summary>Obtiene un formulario por codigo.</summary>
    /// <param name="codigo">Codigo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Formulario o nulo.</returns>
    Task<FormularioGuardado?> ObtenerFormularioAsync(string codigo, CancellationToken ct = default);

    /// <summary>Guarda o sustituye un formulario (por codigo).</summary>
    /// <param name="formulario">Formulario.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task GuardarFormularioAsync(FormularioGuardado formulario, CancellationToken ct = default);

    /// <summary>Borra un formulario propio (nunca uno de fabrica).</summary>
    /// <param name="codigo">Codigo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia y era propio.</returns>
    Task<bool> EliminarFormularioPropioAsync(string codigo, CancellationToken ct = default);

    /// <summary>Guarda o actualiza una sesion de red.</summary>
    /// <param name="sesion">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task GuardarSesionAsync(SesionRed sesion, CancellationToken ct = default);

    /// <summary>Obtiene una sesion.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesion o nula.</returns>
    Task<SesionRed?> ObtenerSesionAsync(Guid id, CancellationToken ct = default);

    /// <summary>Lista las sesiones, mas recientes primero.</summary>
    /// <param name="ejercicio">Solo ejercicio (true), solo reales (false) o todas (nulo).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesiones.</returns>
    Task<IReadOnlyList<SesionRed>> ListarSesionesAsync(bool? ejercicio, CancellationToken ct = default);

    /// <summary>Guarda un check-in; si el indicativo ya esta en la sesion, actualiza su registro y conserva el historial de horas.</summary>
    /// <param name="checkIn">Check-in.</param>
    /// <param name="cifrar">Si los datos personales se cifran.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Check-in guardado (con su historial) y si era nuevo.</returns>
    Task<(CheckInRed CheckIn, bool EsNuevo)> GuardarCheckInAsync(CheckInRed checkIn, bool cifrar, CancellationToken ct = default);

    /// <summary>Lista los check-ins de una sesion por hora de primer registro.</summary>
    /// <param name="sesionId">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Check-ins.</returns>
    Task<IReadOnlyList<CheckInRed>> ListarCheckInsAsync(Guid sesionId, CancellationToken ct = default);

    /// <summary>Guarda varias anotaciones o check-ins de una vez (importacion) sin duplicar por identificador.</summary>
    /// <param name="checkIns">Check-ins.</param>
    /// <param name="trafico">Anotaciones.</param>
    /// <param name="cifrar">Si se cifran los datos personales.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de check-ins y anotaciones nuevos.</returns>
    Task<(int CheckIns, int Trafico)> ImportarRegistroAsync(IReadOnlyList<CheckInRed> checkIns, IReadOnlyList<EntradaTrafico> trafico, bool cifrar, CancellationToken ct = default);

    /// <summary>Agrega una anotacion de trafico.</summary>
    /// <param name="entrada">Anotacion.</param>
    /// <param name="cifrar">Si se cifra la descripcion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task AgregarTraficoAsync(EntradaTrafico entrada, bool cifrar, CancellationToken ct = default);

    /// <summary>Lista las anotaciones de una sesion por hora.</summary>
    /// <param name="sesionId">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Anotaciones.</returns>
    Task<IReadOnlyList<EntradaTrafico>> ListarTraficoAsync(Guid sesionId, CancellationToken ct = default);

    /// <summary>Guarda un mensaje. Si no tiene numero, se asigna el siguiente del incidente y sentido en una transaccion. Si ya existe uno con el mismo identificador, no lo duplica.</summary>
    /// <param name="mensaje">Mensaje (se rellena su numero).</param>
    /// <param name="cifrar">Si el contenido se cifra.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si es nuevo; false si ya existia con ese identificador (no se modifica nada).</returns>
    Task<bool> GuardarMensajeAsync(MensajeEmergencia mensaje, bool cifrar, CancellationToken ct = default);

    /// <summary>Actualiza campos, estado y marcas de un mensaje que ya existe.</summary>
    /// <param name="mensaje">Mensaje con los datos nuevos.</param>
    /// <param name="cifrar">Si el contenido se cifra.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existia.</returns>
    Task<bool> ActualizarMensajeAsync(MensajeEmergencia mensaje, bool cifrar, CancellationToken ct = default);

    /// <summary>Obtiene un mensaje con su contenido descifrado.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje o nulo.</returns>
    Task<MensajeEmergencia?> ObtenerMensajeAsync(Guid id, CancellationToken ct = default);

    /// <summary>Indica si existe un mensaje con ese identificador.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si existe.</returns>
    Task<bool> ExisteMensajeAsync(Guid id, CancellationToken ct = default);

    /// <summary>Lista resumenes de mensajes.</summary>
    /// <param name="filtro">Filtro.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumenes, mas recientes primero.</returns>
    Task<IReadOnlyList<ResumenMensajeEmergencia>> ListarMensajesAsync(FiltroMensajesEmergencia filtro, CancellationToken ct = default);

    /// <summary>Mensajes salientes en un estado (para la cola), mas antiguos primero.</summary>
    /// <param name="estado">Estado.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Identificadores.</returns>
    Task<IReadOnlyList<Guid>> ListarIdsPorEstadoAsync(EstadoMensajeEmergencia estado, CancellationToken ct = default);

    /// <summary>Cuenta mensajes por estado.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Recuento por estado.</returns>
    Task<IReadOnlyDictionary<EstadoMensajeEmergencia, int>> ContarPorEstadoAsync(CancellationToken ct = default);

    /// <summary>Devuelve a pendiente los mensajes que quedaron "enviando" por un cierre brusco sin referencia de canal.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensajes restablecidos.</returns>
    Task<int> RestablecerEnviandoSinReferenciaAsync(CancellationToken ct = default);

    /// <summary>Registra un evento de entrega.</summary>
    /// <param name="entrega">Entrega.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task RegistrarEntregaAsync(EntregaMensaje entrega, CancellationToken ct = default);

    /// <summary>Lista los eventos de entrega de un mensaje, del mas antiguo al mas reciente.</summary>
    /// <param name="mensajeId">Mensaje.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entregas.</returns>
    Task<IReadOnlyList<EntregaMensaje>> ListarEntregasAsync(Guid mensajeId, CancellationToken ct = default);

    /// <summary>Guarda o actualiza un dispositivo autorizado.</summary>
    /// <param name="dispositivo">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task GuardarDispositivoAsync(DispositivoAutorizado dispositivo, CancellationToken ct = default);

    /// <summary>Obtiene un dispositivo.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivo o nulo.</returns>
    Task<DispositivoAutorizado?> ObtenerDispositivoAsync(Guid id, CancellationToken ct = default);

    /// <summary>Lista los dispositivos.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivos.</returns>
    Task<IReadOnlyList<DispositivoAutorizado>> ListarDispositivosAsync(CancellationToken ct = default);

    /// <summary>Cuenta lo que borraria una purga (sin borrar).</summary>
    /// <param name="criterio">Criterio.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Recuento.</returns>
    Task<RecuentoPurga> ContarPurgaAsync(CriterioPurga criterio, CancellationToken ct = default);

    /// <summary>Borra lo que cumple el criterio (solo se llama tras la confirmacion del usuario).</summary>
    /// <param name="criterio">Criterio.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Recuento de lo borrado.</returns>
    Task<RecuentoPurga> PurgarAsync(CriterioPurga criterio, CancellationToken ct = default);

    /// <summary>Fecha de cierre mas reciente de las sesiones de cada incidente (nulo si alguna sigue abierta).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Incidente y fecha de su ultimo cierre; solo incidentes sin sesiones abiertas.</returns>
    Task<IReadOnlyList<(string Incidente, DateTimeOffset Cierre, bool Ejercicio)>> ListarIncidentesCerradosAsync(CancellationToken ct = default);
}

/// <summary>Propuesta de contacto del logbook a partir de un check-in (hay que confirmarla).</summary>
/// <param name="Indicativo">Indicativo de la estacion.</param>
/// <param name="Frecuencia">Frecuencia o canal de la sesion (texto).</param>
/// <param name="Modo">Modo de la sesion.</param>
/// <param name="Hora">Hora del check-in.</param>
public sealed record PropuestaContactoLogbook(string Indicativo, string Frecuencia, string Modo, DateTimeOffset Hora);

/// <summary>Registra un contacto propuesto en el logbook (lo implementa el Servicio sobre el logbook existente).</summary>
public interface IRegistradorContactoEmergencia
{
    /// <summary>Registra el contacto confirmado.</summary>
    /// <param name="propuesta">Propuesta confirmada.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Cadena vacia si se registro; si no, el codigo del motivo (por ejemplo <c>frecuencia_invalida</c>).</returns>
    Task<string> RegistrarAsync(PropuestaContactoLogbook propuesta, CancellationToken ct = default);
}

/// <summary>Control de las tareas secundarias que se suspenden en modo emergencia (DX cluster, PSK Reporter, sincronizacion, IA, propagacion).</summary>
public interface IControlTareasSecundarias
{
    /// <summary>Suspende las tareas secundarias.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Nombres de las tareas suspendidas.</returns>
    Task<IReadOnlyList<string>> SuspenderAsync(CancellationToken ct = default);

    /// <summary>Restaura las tareas suspendidas por <see cref="SuspenderAsync"/>.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Nombres de las tareas restauradas.</returns>
    Task<IReadOnlyList<string>> RestaurarAsync(CancellationToken ct = default);
}
