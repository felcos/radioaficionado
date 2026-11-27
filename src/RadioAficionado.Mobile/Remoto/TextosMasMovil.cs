namespace RadioAficionado.Mobile.Remoto;

/// <summary>
/// Textos (es y en) de las pantallas de la pestana "Mas" (estacion compartida, emergencias, servicios en linea y consulta rapida), de los
/// errores de la API y de los ajustes de accesibilidad. Se suman a los de <see cref="TextosMovil"/>; la paridad es/en la comprueba una prueba.
/// </summary>
internal static class TextosMasMovil
{
    /// <summary>Anade los textos al diccionario.</summary>
    /// <param name="d">Diccionario de <see cref="TextosMovil"/>.</param>
    internal static void Agregar(Dictionary<string, (string Es, string En)> d)
    {
        void T(string clave, string es, string en) => d[clave] = (es, en);

        // Navegacion y menu
        T("nav.mas", "Mas", "More");
        T("mas.titulo", "Mas funciones", "More features");
        T("mas.ayuda", "Estacion compartida, emergencias, servicios en linea y consulta rapida del logbook.", "Shared station, emergencies, online services and quick logbook lookup.");
        T("mas.estacion", "Estacion compartida", "Shared station");
        T("mas.estacion.d", "Unirte con una invitacion, ver el turno y la radio en vivo.", "Join with an invitation, see whose turn it is and watch the live radio.");
        T("mas.emergencias", "Emergencias", "Emergencies");
        T("mas.emergencias.d", "Formularios y mensajes que se guardan sin conexion.", "Forms and messages saved while you are offline.");
        T("mas.servicios", "Servicios en linea", "Online services");
        T("mas.servicios.d", "Indicativos, spots de POTA y SOTA y calendario de concursos.", "Callsigns, POTA and SOTA spots, and the contest calendar.");
        T("mas.consulta", "Consulta rapida", "Quick lookup");
        T("mas.consulta.d", "Ya lo he trabajado? Registrar un contacto con un toque.", "Worked before? Log a contact with one tap.");
        T("mas.volver", "Volver", "Back");

        // Errores de la API
        T("api.error.sinSesion", "Inicia sesion con tu cuenta para usar esta funcion.", "Sign in with your account to use this feature.");
        T("api.error.noDisponible", "El servidor todavia no ofrece esta funcion. Prueba mas tarde o actualiza la app.", "The server does not offer this feature yet. Try later or update the app.");
        T("api.error.sinPermiso", "Tu cuenta no tiene permiso para esto.", "Your account does not have permission for this.");
        T("api.error.noEncontrado", "No se encontro lo que buscas.", "What you are looking for was not found.");
        T("api.error.conflicto", "Ya estaba hecho o hay un conflicto. Actualiza e intentalo de nuevo.", "This was already done, or there is a conflict. Refresh and try again.");
        T("api.error.caducada", "La invitacion ha caducado, esta agotada o se ha revocado.", "The invitation has expired, has no uses left or was revoked.");
        T("api.error.limitado", "Demasiadas peticiones. Espera {0} segundos.", "Too many requests. Wait {0} seconds.");
        T("api.error.red", "No hay conexion con el servidor. Comprueba la red.", "No connection to the server. Check your network.");
        T("api.error.generico", "Ha ocurrido un error. Intentalo de nuevo.", "An error occurred. Try again.");

        // Estacion compartida
        T("estacion.titulo", "Estacion compartida", "Shared station");
        T("estacion.ayuda", "Usa la radio de otra persona con su permiso. El PTT se maneja en la pestana Radio, con sus salvaguardas.", "Use someone else's radio with their permission. PTT is controlled from the Radio tab, with its safeguards.");
        T("estacion.unirse.titulo", "Unirme con una invitacion", "Join with an invitation");
        T("estacion.codigo", "Codigo o enlace de la invitacion", "Invitation code or link");
        T("estacion.codigo.ayuda", "Pega el enlace o el codigo que te envio el propietario, o escanea su QR.", "Paste the link or code the owner sent you, or scan their QR.");
        T("estacion.aceptaAviso", "Acepto el aviso legal: soy responsable de lo que transmito.", "I accept the legal notice: I am responsible for what I transmit.");
        T("estacion.aceptaReglas", "Acepto las reglas de la casa.", "I accept the house rules.");
        T("estacion.unirse", "Unirme", "Join");
        T("estacion.escanear", "Escanear QR", "Scan QR");
        T("estacion.actualizar", "Actualizar", "Refresh");
        T("estacion.cargando", "Cargando...", "Loading...");
        T("estacion.vacio", "Aun no perteneces a ninguna estacion compartida. Pide una invitacion al propietario.", "You are not part of any shared station yet. Ask the owner for an invitation.");
        T("estacion.mis", "Mis estaciones", "My stations");
        T("estacion.item", "{0} · {1} · {2}", "{0} · {1} · {2}");
        T("estacion.rol.propietario", "Propietario", "Owner");
        T("estacion.rol.operador", "Operador", "Operator");
        T("estacion.rol.invitado", "Invitado", "Guest");
        T("estacion.rol.soloescucha", "Solo escucha", "Listen only");
        T("estacion.rol.personalizado", "Rol propio", "Custom role");
        T("estacion.miembro.pendiente", "Pendiente de aprobacion", "Pending approval");
        T("estacion.miembro.activo", "Activo", "Active");
        T("estacion.miembro.suspendido", "Suspendido", "Suspended");
        T("estacion.miembro.revocado", "Revocado", "Revoked");
        T("estacion.miembro.caducado", "Caducado", "Expired");
        T("estacion.disponible", "Estacion conectada", "Station online");
        T("estacion.noDisponible", "Estacion sin conexion", "Station offline");
        T("estacion.error.codigo", "El codigo o el enlace de la invitacion no es valido.", "The invitation code or link is not valid.");
        T("estacion.error.servidorDistinto", "El enlace es de otro servidor distinto al de tu sesion: no se usa.", "This link points to a different server than your current session, so it was not used.");
        T("estacion.error.aceptar", "Debes aceptar el aviso legal y las reglas para unirte.", "You must accept the legal notice and the rules to join.");
        T("estacion.error.invitacionCaducada", "La invitacion ha caducado, esta agotada o se ha revocado. Pide otra.", "The invitation has expired, has no uses left or was revoked. Ask for a new one.");
        T("estacion.error.sinCamara", "Este telefono no ofrece lectura de QR: pega el enlace o escribe el codigo.", "This phone cannot scan QR codes: paste the link or type the code.");
        T("estacion.error.sinPermisoTransmitir", "Tu rol no permite transmitir en esta estacion.", "Your role does not allow transmitting at this station.");
        T("estacion.unido", "Te has unido a la estacion.", "You joined the station.");
        T("estacion.unido.pendiente", "Solicitud enviada: el propietario debe aprobarla.", "Request sent: the owner must approve it.");
        T("estacion.turno.titulo", "Turno de transmision", "Transmit turn");
        T("estacion.turno.libre", "Turno libre", "Turn available");
        T("estacion.turno.titular", "Transmite: {0}", "Transmitting: {0}");
        T("estacion.turno.cola", "{0} en cola", "{0} queued");
        T("estacion.turno.corte", "Acceso cortado por el propietario", "Access cut off by the owner");
        T("estacion.turno.suspendido", "Turno suspendido", "Turn suspended");
        T("estacion.turno.pedido", "Turno pedido.", "Turn requested.");
        T("estacion.turno.liberado", "Turno liberado.", "Turn released.");
        T("estacion.posicion.tienes", "Tienes el turno.", "You have the turn.");
        T("estacion.posicion.cola", "Eres el numero {0} de la cola.", "You are number {0} in the queue.");
        T("estacion.pedirTurno", "Pedir turno", "Request turn");
        T("estacion.liberarTurno", "Liberar turno", "Release turn");
        T("estacion.ptt.sinEstacion", "Elige una estacion para ver tu permiso de transmision.", "Choose a station to see your transmit permission.");
        T("estacion.ptt.soloLectura", "Rol de solo lectura: puedes mirar la radio pero no transmitir ni sintonizar.", "Read-only role: you can watch the radio but not transmit or tune.");
        T("estacion.ptt.pestanaRadio", "Cuando tengas el turno, el PTT se maneja en la pestana Radio (armar, mantener pulsado).", "When it is your turn, use PTT in the Radio tab (arm it, then hold to talk).");
        T("estacion.ptt.sinPermiso", "No puedes transmitir ahora: falta aprobacion, aviso legal vigente o permiso.", "You cannot transmit right now: approval, an up-to-date legal notice acceptance or permission is missing.");
        T("estacion.vivo.titulo", "Radio en vivo (solo lectura)", "Live radio (read only)");
        T("estacion.vivo.vacio", "Esperando el estado de la radio...", "Waiting for the radio state...");
        T("estacion.vivo", "{0} · {1} · S{2} · SWR {3} · {4}", "{0} · {1} · S{2} · SWR {3} · {4}");
        T("estacion.vivo.tx", "TX", "TX");
        T("estacion.vivo.rx", "RX", "RX");

        // Emergencias
        T("emerg.titulo", "Emergencias", "Emergencies");
        T("emerg.ayuda", "Rellena un formulario y se guarda en el telefono; sale solo cuando hay conexion.", "Fill in a form and it is saved on your phone; it is sent automatically once you are back online.");
        T("emerg.aviso", "Esta app no sustituye a los servicios de emergencia: ante un peligro real llama al 112.", "This app is not a substitute for emergency services: if you are in real danger, call 112.");
        T("emerg.sinConexion", "Sin conexion: los mensajes se guardan y saldran al volver.", "Offline: messages are saved and will be sent when the connection returns.");
        T("emerg.formulario", "Formulario", "Form");
        T("emerg.f.ics213", "Mensaje general (ICS-213)", "General message (ICS-213)");
        T("emerg.f.ics213.d", "Mensaje formal entre dos personas o puestos.", "Formal message between two people or positions.");
        T("emerg.f.checkin", "Registro de check-in", "Check-in log");
        T("emerg.f.checkin.d", "Quien eres, donde estas y como estas.", "Who you are, where you are and how you are doing.");
        T("emerg.f.bienestar", "Bienestar y salud", "Welfare and health");
        T("emerg.f.bienestar.d", "Aviso sobre el estado de una persona.", "Report on a person's condition.");
        T("emerg.f.danos", "Evaluacion de danos", "Damage assessment");
        T("emerg.f.danos.d", "Danos observados, su gravedad y ubicacion.", "Observed damage, its severity and location.");
        T("emerg.f.ics213rr", "Solicitud de recursos (ICS-213RR)", "Resource request (ICS-213RR)");
        T("emerg.f.ics213rr.d", "Pedir material o personal a un lugar concreto.", "Request supplies or people at a given place.");
        T("emerg.c.para", "Para", "To");
        T("emerg.c.de", "De", "From");
        T("emerg.c.asunto", "Asunto", "Subject");
        T("emerg.c.prioridad", "Prioridad", "Priority");
        T("emerg.c.mensaje", "Mensaje", "Message");
        T("emerg.c.indicativo", "Indicativo", "Callsign");
        T("emerg.c.nombre", "Nombre", "Name");
        T("emerg.c.lugar", "Lugar", "Place");
        T("emerg.c.estado", "Estado", "Status");
        T("emerg.c.traeTrafico", "Trae trafico", "Has traffic");
        T("emerg.c.notas", "Notas", "Notes");
        T("emerg.c.persona", "Persona", "Person");
        T("emerg.c.ubicacion", "Ubicacion", "Location");
        T("emerg.c.contacto", "Contacto", "Contact");
        T("emerg.c.tipoDano", "Tipo de dano", "Type of damage");
        T("emerg.c.gravedad", "Gravedad", "Severity");
        T("emerg.c.personas", "Personas afectadas", "People affected");
        T("emerg.c.descripcion", "Descripcion", "Description");
        T("emerg.c.recurso", "Recurso", "Resource");
        T("emerg.c.cantidad", "Cantidad", "Quantity");
        T("emerg.c.lugarEntrega", "Lugar de entrega", "Delivery place");
        T("emerg.c.justificacion", "Justificacion", "Justification");
        T("emerg.op.rutina", "Rutina", "Routine");
        T("emerg.op.prioritario", "Prioritario", "Priority");
        T("emerg.op.inmediato", "Inmediato", "Immediate");
        T("emerg.op.operativo", "Operativo", "Operational");
        T("emerg.op.necesita-ayuda", "Necesita ayuda", "Needs help");
        T("emerg.op.herido", "Herido", "Injured");
        T("emerg.op.relevo", "Necesita relevo", "Needs relief");
        T("emerg.op.ileso", "Ileso", "Unharmed");
        T("emerg.op.necesita-asistencia", "Necesita asistencia", "Needs assistance");
        T("emerg.op.desconocido", "Desconocido", "Unknown");
        T("emerg.op.vivienda", "Vivienda", "Housing");
        T("emerg.op.via", "Via o carretera", "Road");
        T("emerg.op.puente", "Puente", "Bridge");
        T("emerg.op.servicio", "Servicio basico", "Basic utility");
        T("emerg.op.otro", "Otro", "Other");
        T("emerg.op.leve", "Leve", "Minor");
        T("emerg.op.moderado", "Moderado", "Moderate");
        T("emerg.op.grave", "Grave", "Severe");
        T("emerg.op.destruido", "Destruido", "Destroyed");
        T("emerg.op.si", "Si", "Yes");
        T("emerg.op.no", "No", "No");
        T("emerg.obligatorio", "obligatorio", "required");
        T("emerg.enviar", "Guardar y enviar", "Save and send");
        T("emerg.procesar", "Enviar pendientes", "Send pending");
        T("emerg.error.campo", "Revisa este campo.", "Check this field.");
        T("emerg.error.revisar", "Revisa {0} campo(s) marcados.", "Check the {0} marked field(s).");
        T("emerg.error.sinConexion", "Sin conexion: los mensajes siguen guardados en el telefono.", "No connection: messages are still kept on the phone.");
        T("emerg.error.fallidos", "{0} mensaje(s) no se pudieron entregar: revisalos en la cola.", "{0} message(s) could not be delivered: review them in the queue.");
        T("emerg.guardado", "Mensaje guardado y enviado a la cola.", "Message saved and queued.");
        T("emerg.guardadoSinConexion", "Mensaje guardado en el telefono. Saldra cuando haya conexion.", "Message saved on the phone. It will go out when there is a connection.");
        T("emerg.enviados", "{0} mensaje(s) entregados.", "{0} message(s) delivered.");
        T("emerg.cancelado", "Mensaje cancelado.", "Message cancelled.");
        T("emerg.pendientes", "{0} pendiente(s) de enviar", "{0} waiting to be sent");
        T("emerg.estado.pendiente", "Pendiente", "Pending");
        T("emerg.estado.enviado", "Entregado", "Delivered");
        T("emerg.estado.fallido", "Fallido", "Failed");
        T("emerg.estado.cancelado", "Cancelado", "Cancelled");
        T("emerg.cola.titulo", "Cola de mensajes", "Message queue");
        T("emerg.cola.vacia", "No hay mensajes. Los que envies apareceran aqui con su estado.", "No messages. The ones you send will appear here with their status.");
        T("emerg.cancelarMensaje", "Cancelar mensaje {0}", "Cancel message {0}");
        T("emerg.reintentarMensaje", "Reintentar mensaje {0}", "Retry message {0}");
        T("emerg.enviando", "Enviando...", "Sending...");

        // Servicios en linea
        T("servicios.titulo", "Servicios en linea", "Online services");
        T("servicios.ayuda", "Datos de fuentes publicas. Se guardan en el telefono para verlos sin conexion.", "Data from public sources. They are kept on the phone to view offline.");
        T("servicios.indicativo.titulo", "Consultar un indicativo", "Look up a callsign");
        T("servicios.indicativo.ph", "Indicativo (ej: EA4FKR)", "Callsign (e.g. EA4FKR)");
        T("servicios.consultar", "Consultar", "Look up");
        T("servicios.error.indicativo", "Escribe un indicativo valido.", "Type a valid callsign.");
        T("servicios.error.limitado", "La fuente limita el uso: espera un poco.", "The source is limiting requests: wait a moment.");
        T("servicios.error.formato", "La fuente respondio con un formato que no se reconoce.", "The source answered in an unrecognised format.");
        T("servicios.error.sinRespuesta", "La fuente no responde ahora.", "The source is not answering now.");
        T("servicios.indicativo.noEncontrado", "No se conoce ese indicativo ni su prefijo.", "That callsign and its prefix are unknown.");
        T("servicios.indicativo.aproximado", "Datos aproximados deducidos del prefijo (sin servicio o sin conexion).", "Approximate data worked out from the prefix (service unavailable or offline).");
        T("servicios.dato.nombre", "Nombre", "Name");
        T("servicios.dato.localidad", "Localidad", "Town");
        T("servicios.dato.pais", "Pais", "Country");
        T("servicios.dato.continente", "Continente", "Continent");
        T("servicios.dato.cuadricula", "Cuadricula", "Grid");
        T("servicios.dato.zonaCq", "Zona CQ", "CQ zone");
        T("servicios.dato.zonaItu", "Zona ITU", "ITU zone");
        T("servicios.dato.qsl", "QSL via", "QSL via");
        T("servicios.dato.fuente", "Fuente", "Source");
        T("servicios.spots.titulo", "Spots de POTA y SOTA", "POTA and SOTA spots");
        T("servicios.spots.vacio", "No hay spots con estos filtros.", "No spots with these filters.");
        T("servicios.programa", "Programa", "Program");
        T("servicios.banda", "Banda", "Band");
        T("servicios.actualizar", "Actualizar", "Refresh");
        T("servicios.sintonizar", "Sintonizar", "Tune");
        T("servicios.sintonizado", "Radio sintonizada en la frecuencia de {0}.", "Radio tuned to {0}'s frequency.");
        T("servicios.copia", "Datos guardados de {0} UTC (sin conexion con la fuente).", "Saved data from {0} UTC (could not reach the source).");
        T("servicios.actualizado", "Actualizado {0} UTC.", "Updated {0} UTC.");
        T("servicios.concursos.titulo", "Calendario de concursos", "Contest calendar");
        T("servicios.concursos.vacio", "No hay concursos en este periodo.", "No contests in this period.");
        T("servicios.concursos.dias", "Dias", "Days");
        T("servicios.concursos.atribucion", "Fuente: WA7BNM Contest Calendar (contestcalendar.com).", "Source: WA7BNM Contest Calendar (contestcalendar.com).");
        T("servicios.concurso.enCurso", "En curso", "In progress");
        T("servicios.concurso.proximo", "Proximo", "Upcoming");
        T("servicios.cargando", "Cargando...", "Loading...");

        // Consulta rapida
        T("consulta.titulo", "Consulta rapida", "Quick lookup");
        T("consulta.ayuda", "Escribe un indicativo para ver si ya lo has trabajado y registrarlo con la frecuencia y el modo de tu radio.", "Type a callsign to see if you have worked it and log it with your radio's frequency and mode.");
        T("consulta.indicativo.ph", "Indicativo (ej: EA4FKR)", "Callsign (e.g. EA4FKR)");
        T("consulta.consultar", "Consultar", "Look up");
        T("consulta.senal", "Senal enviada", "Report sent");
        T("consulta.permitirDuplicado", "Permitir duplicado reciente", "Allow recent duplicate");
        T("consulta.registrar", "Registrar contacto", "Log contact");
        T("consulta.previos.titulo", "Contactos anteriores", "Previous contacts");
        T("consulta.vacio", "Escribe un indicativo y pulsa Consultar.", "Type a callsign and tap Look up.");
        T("consulta.error.indicativo", "Escribe un indicativo valido.", "Type a valid callsign.");
        T("consulta.error.logbook", "No se pudo leer el logbook.", "The logbook could not be read.");
        T("consulta.error.sinRadio", "No hay estado de la radio: conecta con tu radio para registrar con su frecuencia.", "No radio data: connect to your radio to log with its frequency.");
        T("consulta.error.modo", "El modo de la radio ({0}) no se reconoce: usa el registro del Logbook.", "The radio mode ({0}) is not recognised: use the Logbook form.");
        T("consulta.error.senal", "La senal debe tener entre 1 y 4 caracteres.", "The report must be 1 to 4 characters.");
        T("consulta.error.duplicado", "Ya hay un contacto igual en los ultimos {0} minutos. Activa permitir duplicado si es otro.", "You already logged an identical contact in the last {0} minutes. Turn on Allow recent duplicate if this is a different one.");
        T("consulta.error.registrar", "No se pudo registrar el contacto.", "The contact could not be logged.");
        T("consulta.entidad", "{0} · {1} · CQ {2} · ITU {3}", "{0} · {1} · CQ {2} · ITU {3}");
        T("consulta.entidad.desconocida", "Prefijo desconocido.", "Unknown prefix.");
        T("consulta.nuevo", "Nunca trabajado: seria un contacto nuevo.", "Never worked before: this would be a new contact.");
        T("consulta.trabajado", "Trabajado {0} vez/veces. Bandas: {1}.", "Worked {0} time(s). Bands: {1}.");
        T("consulta.radio", "Radio: {0} · {1}", "Radio: {0} · {1}");
        T("consulta.radio.sinEstado", "Sin estado de la radio.", "No radio state.");
        T("consulta.yaEnBandaModo", "Ya trabajado en {0} {1}.", "Already worked on {0} {1}.");
        T("consulta.nuevoModo", "Nuevo modo en {0}: {1}.", "New mode on {0}: {1}.");
        T("consulta.nuevaBanda", "Nueva banda: {0}.", "New band: {0}.");
        T("consulta.registrado", "Contacto con {0} registrado.", "Contact with {0} logged.");

        // Accesibilidad en ajustes
        T("ajustes.accesibilidad", "Accesibilidad", "Accessibility");
        T("ajustes.escala", "Tamano de la interfaz", "Interface size");
        T("ajustes.escala.ayuda", "Agranda textos y controles en toda la app.", "Makes text and controls larger across the whole app.");
        T("ajustes.reducirMovimiento", "Reducir movimiento", "Reduce motion");
        T("ajustes.reducirMovimiento.ayuda", "El espectro se actualiza una vez por segundo y se evitan las animaciones.", "The spectrum refreshes once per second and animations are turned off.");
    }
}
