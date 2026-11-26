using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Aplicacion.Emergencias;

/// <summary>
/// Formularios de fabrica del modulo de emergencias. Reproducen solo la ESTRUCTURA de campos de formularios publicos (los ICS son documentos del gobierno de
/// Estados Unidos, que se asumen de dominio publico; el radiograma sigue la estructura del sistema de trafico de la ARRL); las etiquetas y ayudas estan
/// redactadas por el proyecto en espanol e ingles. Los formularios sin fuente publica (bienestar, danos, check-in) usan una estructura generica propia.
/// La licencia de cada fuente esta sin verificar contra el original: queda anotado en <c>PENDIENTES.md</c> y cada formulario indica su fuente.
/// </summary>
public static class FormulariosDeFabrica
{
    private const string FuenteIcs = "Estructura de campos del formulario {0} de FEMA/NIMS (obra del gobierno de EE. UU., que se asume de dominio publico; licencia sin verificar, ver PENDIENTES.md). Etiquetas propias del proyecto.";
    private const string FuenteArrl = "Estructura del radiograma del sistema de trafico de la ARRL (preambulo: numero, precedencia, estacion de origen, recuento de palabras, lugar, hora y fecha). Etiquetas propias del proyecto; sin material copiado.";
    private const string FuentePropia = "Estructura generica propia del proyecto RadioAficionado (no copia ningun formulario de terceros).";

    /// <summary>Codigos de los formularios de fabrica.</summary>
    public static readonly IReadOnlyList<string> Codigos = new[]
    {
        "ICS-213", "ICS-213RR", "ICS-214", "ICS-309", "ICS-205", "RADIOGRAMA", "BIENESTAR", "DANOS", "CHECKIN"
    };

    /// <summary>Construye todos los formularios de fabrica.</summary>
    /// <returns>Definiciones.</returns>
    public static IReadOnlyList<DefinicionFormulario> Crear()
    {
        return new[] { Ics213(), Ics213RR(), Ics214(), Ics309(), Ics205(), Radiograma(), Bienestar(), Danos(), CheckIn() };
    }

    private static DefinicionFormulario Ics213() => Formulario(
        "ICS-213", string.Format(FuenteIcs, "ICS-213"),
        ("Mensaje general (ICS-213)", "General message (ICS-213)"),
        ("Mensaje corto entre estaciones o puestos de mando con remitente, destinatario, asunto, fecha, hora y texto.", "Short message between stations or command posts with sender, recipient, subject, date, time and text."),
        Texto("incidente", "Incidente", "Incident", true, grupo: "cabecera"),
        Texto("para", "Para (nombre y cargo)", "To (name and position)", true, grupo: "cabecera"),
        Texto("de", "De (nombre y cargo)", "From (name and position)", true, grupo: "cabecera"),
        Texto("asunto", "Asunto", "Subject", true, grupo: "cabecera"),
        Tipo("fecha", TipoCampoFormulario.Fecha, "Fecha", "Date", true, grupo: "cabecera"),
        Tipo("hora", TipoCampoFormulario.Hora, "Hora", "Time", true, grupo: "cabecera"),
        Largo("mensaje", "Mensaje", "Message", true),
        Texto("aprobado_por", "Aprobado por (nombre)", "Approved by (name)", true, grupo: "aprobacion"),
        Texto("cargo_aprobador", "Cargo de quien aprueba", "Approver position", false, grupo: "aprobacion"),
        Largo("respuesta", "Respuesta", "Reply", false),
        Texto("respondido_por", "Respondido por (nombre y cargo)", "Replied by (name and position)", false));

    private static DefinicionFormulario Ics213RR() => Formulario(
        "ICS-213RR", string.Format(FuenteIcs, "ICS-213RR"),
        ("Solicitud de recursos (ICS-213RR)", "Resource request (ICS-213RR)"),
        ("Pide personal, material o equipo: cantidad, tipo, descripcion, lugar y fecha de entrega, y quien lo solicita.", "Request for personnel, supplies or equipment: quantity, type, description, delivery place and date, and who requests it."),
        Texto("incidente", "Incidente", "Incident", true, grupo: "cabecera"),
        Tipo("fecha_hora", TipoCampoFormulario.FechaHora, "Fecha y hora de la solicitud", "Request date and time", true, grupo: "cabecera"),
        Tipo("cantidad", TipoCampoFormulario.Numero, "Cantidad", "Quantity", true, grupo: "recurso", minimo: 1),
        Texto("tipo_recurso", "Clase o tipo de recurso", "Resource kind or type", true, grupo: "recurso"),
        Largo("descripcion", "Descripcion del recurso", "Resource description", true),
        Tipo("entrega", TipoCampoFormulario.FechaHora, "Entrega solicitada (fecha y hora)", "Requested delivery (date and time)", false, grupo: "entrega"),
        Texto("lugar_entrega", "Lugar de entrega", "Delivery location", true, grupo: "entrega"),
        Texto("fuente_sugerida", "Fuente sugerida", "Suggested source", false, grupo: "entrega"),
        Texto("sustitutos", "Sustitutos aceptables", "Acceptable substitutes", false, grupo: "entrega"),
        Seleccion("prioridad", "Prioridad", "Priority", true, ("urgente", "Urgente", "Urgent"), ("prioritaria", "Prioritaria", "Priority"), ("rutina", "Rutina", "Routine")),
        Texto("solicitante", "Solicitante (nombre y cargo)", "Requested by (name and position)", true, grupo: "aprobacion"),
        Texto("aprobador", "Aprobado por", "Approved by", false, grupo: "aprobacion"));

    private static DefinicionFormulario Ics214() => Formulario(
        "ICS-214", string.Format(FuenteIcs, "ICS-214"),
        ("Registro de actividad (ICS-214)", "Activity log (ICS-214)"),
        ("Diario de actividades de una persona o unidad durante un periodo operativo.", "Activity diary of a person or unit during an operational period."),
        Texto("incidente", "Incidente", "Incident", true, grupo: "cabecera"),
        Tipo("periodo_desde", TipoCampoFormulario.FechaHora, "Periodo operativo: desde", "Operational period: from", true, grupo: "cabecera"),
        Tipo("periodo_hasta", TipoCampoFormulario.FechaHora, "Periodo operativo: hasta", "Operational period: to", false, grupo: "cabecera"),
        Texto("nombre", "Nombre", "Name", true, grupo: "persona"),
        Texto("cargo", "Cargo o posicion", "Position", false, grupo: "persona"),
        Texto("organizacion", "Organizacion de origen", "Home agency", false, grupo: "persona"),
        Largo("recursos", "Recursos asignados", "Resources assigned", false),
        Largo("actividades", "Registro de actividades (hora y actividad)", "Activity log (time and activity)", true),
        Texto("preparado_por", "Preparado por", "Prepared by", true));

    private static DefinicionFormulario Ics309() => Formulario(
        "ICS-309", string.Format(FuenteIcs, "ICS-309"),
        ("Registro de comunicaciones (ICS-309)", "Communications log (ICS-309)"),
        ("Lista de mensajes y anotaciones de una red en orden de hora. La app lo genera sola a partir de una sesion de red.", "List of messages and notes of a net in time order. The app builds it from a net session."),
        Texto("incidente", "Incidente", "Incident", true, grupo: "cabecera"),
        Tipo("periodo_desde", TipoCampoFormulario.FechaHora, "Periodo: desde", "Period: from", true, grupo: "cabecera"),
        Tipo("periodo_hasta", TipoCampoFormulario.FechaHora, "Periodo: hasta", "Period: to", false, grupo: "cabecera"),
        Texto("red", "Nombre de la red o canal", "Radio net or channel name", true, grupo: "cabecera"),
        Texto("operador", "Operador de radio", "Radio operator", true, grupo: "cabecera"),
        Largo("registro", "Registro (hora, de, a, mensaje)", "Log (time, from, to, message)", true),
        Texto("preparado_por", "Preparado por", "Prepared by", false));

    private static DefinicionFormulario Ics205() => Formulario(
        "ICS-205", string.Format(FuenteIcs, "ICS-205"),
        ("Plan de comunicaciones por radio (ICS-205)", "Radio communications plan (ICS-205)"),
        ("Canales, frecuencias, funciones y asignaciones de la operacion.", "Channels, frequencies, functions and assignments of the operation."),
        Texto("incidente", "Incidente", "Incident", true, grupo: "cabecera"),
        Tipo("fecha_hora", TipoCampoFormulario.FechaHora, "Fecha y hora de preparacion", "Date and time prepared", true, grupo: "cabecera"),
        Texto("periodo", "Periodo operativo", "Operational period", false, grupo: "cabecera"),
        Largo("canales", "Canales (numero, funcion, frecuencia o tono, asignacion, observaciones)", "Channels (number, function, frequency or tone, assignment, remarks)", true),
        Largo("instrucciones", "Instrucciones especiales", "Special instructions", false),
        Texto("preparado_por", "Preparado por", "Prepared by", true));

    private static DefinicionFormulario Radiograma() => Formulario(
        "RADIOGRAMA", FuenteArrl,
        ("Radiograma de trafico", "Traffic radiogram"),
        ("Mensaje de trafico con preambulo (numero, precedencia, origen, palabras, lugar, hora, fecha), destinatario, texto y firma.", "Traffic message with preamble (number, precedence, origin, word count, place, time, date), addressee, text and signature."),
        Texto("numero", "Numero del mensaje", "Message number", false, grupo: "preambulo"),
        Seleccion("precedencia", "Precedencia", "Precedence", true, ("emergencia", "Emergencia", "Emergency"), ("prioritario", "Prioritario", "Priority"), ("bienestar", "Bienestar", "Welfare"), ("rutina", "Rutina", "Routine")),
        Texto("instrucciones", "Instrucciones de manejo (HX)", "Handling instructions (HX)", false, grupo: "preambulo"),
        Tipo("estacion_origen", TipoCampoFormulario.Indicativo, "Estacion de origen", "Station of origin", true, grupo: "preambulo"),
        Tipo("palabras", TipoCampoFormulario.Numero, "Recuento de palabras", "Word count", true, grupo: "preambulo", minimo: 1),
        Texto("lugar_origen", "Lugar de origen", "Place of origin", true, grupo: "preambulo"),
        Tipo("hora", TipoCampoFormulario.Hora, "Hora", "Time", true, grupo: "preambulo"),
        Tipo("fecha", TipoCampoFormulario.Fecha, "Fecha", "Date", true, grupo: "preambulo"),
        Texto("destinatario", "Destinatario (nombre)", "Addressee (name)", true, grupo: "destino"),
        Texto("direccion", "Direccion", "Address", false, grupo: "destino"),
        Tipo("telefono", TipoCampoFormulario.Telefono, "Telefono", "Phone", false, grupo: "destino"),
        Largo("texto", "Texto del mensaje (maximo 25 palabras recomendado)", "Message text (25 words recommended maximum)", true),
        Texto("firma", "Firma", "Signature", true));

    private static DefinicionFormulario Bienestar() => Formulario(
        "BIENESTAR", FuentePropia,
        ("Bienestar y salud", "Welfare and health"),
        ("Consulta o informe sobre el estado de una persona. Contiene datos personales: se cifra en reposo y se trata segun la normativa.", "Inquiry or report on a person's condition. Contains personal data: encrypted at rest and handled according to local regulations."),
        Texto("persona", "Nombre de la persona", "Person's name", true, grupo: "persona"),
        Texto("ultimo_lugar", "Ultimo lugar conocido", "Last known place", true, grupo: "persona"),
        Seleccion("estado", "Estado", "Condition", true, ("bien", "Bien", "Well"), ("herido_leve", "Herido leve", "Minor injury"), ("herido_grave", "Herido grave", "Serious injury"), ("evacuado", "Evacuado", "Evacuated"), ("desaparecido", "Desaparecido", "Missing"), ("desconocido", "Desconocido", "Unknown")),
        Largo("necesidades", "Necesidades (medicacion, alimentos, transporte...)", "Needs (medication, food, transport...)", false),
        Texto("contacto", "Contacto de la familia", "Family contact", false, grupo: "contacto"),
        Tipo("telefono", TipoCampoFormulario.Telefono, "Telefono de contacto", "Contact phone", false, grupo: "contacto"),
        Tipo("ultima_noticia", TipoCampoFormulario.FechaHora, "Ultima noticia (fecha y hora)", "Last news (date and time)", false, grupo: "contacto"));

    private static DefinicionFormulario Danos() => Formulario(
        "DANOS", FuentePropia,
        ("Evaluacion de danos", "Damage assessment"),
        ("Informe rapido de danos en un lugar: nivel, personas afectadas, servicios y necesidades urgentes.", "Quick damage report for a place: level, people affected, services and urgent needs."),
        Texto("lugar", "Lugar o direccion", "Place or address", true, grupo: "cabecera"),
        Tipo("fecha_hora", TipoCampoFormulario.FechaHora, "Fecha y hora de la evaluacion", "Assessment date and time", true, grupo: "cabecera"),
        Seleccion("tipo", "Tipo de infraestructura", "Infrastructure type", true, ("vivienda", "Vivienda", "Housing"), ("via", "Via o puente", "Road or bridge"), ("sanitaria", "Instalacion sanitaria", "Health facility"), ("servicios", "Servicios (agua, luz, gas)", "Utilities (water, power, gas)"), ("otro", "Otro", "Other")),
        Seleccion("nivel", "Nivel de dano", "Damage level", true, ("ninguno", "Sin danos", "No damage"), ("leve", "Leve", "Minor"), ("moderado", "Moderado", "Moderate"), ("grave", "Grave", "Severe"), ("destruido", "Destruido", "Destroyed")),
        Tipo("afectados", TipoCampoFormulario.Numero, "Personas afectadas (estimacion)", "People affected (estimate)", false, minimo: 0),
        Largo("servicios_afectados", "Servicios afectados", "Services affected", false),
        Largo("necesidades", "Necesidades urgentes", "Urgent needs", false),
        Largo("observaciones", "Observaciones", "Remarks", false),
        Texto("evaluador", "Evaluador", "Assessor", true));

    private static DefinicionFormulario CheckIn() => Formulario(
        "CHECKIN", FuentePropia,
        ("Registro de check-in", "Check-in record"),
        ("Registro de una estacion que se incorpora a la red, con su estado y si trae trafico.", "Record of a station joining the net, with its status and whether it has traffic."),
        Tipo("indicativo", TipoCampoFormulario.Indicativo, "Indicativo", "Call sign", true, grupo: "estacion"),
        Texto("nombre", "Nombre", "Name", false, grupo: "estacion"),
        Texto("lugar", "Lugar", "Location", false, grupo: "estacion"),
        Seleccion("estado", "Estado", "Status", true, ("ok", "Todo en orden", "All well"), ("espera", "En espera", "Standing by"), ("prioridad", "Prioridad", "Priority"), ("otro", "Otro", "Other")),
        Tipo("trae_trafico", TipoCampoFormulario.Casilla, "Trae trafico", "Has traffic", false),
        Tipo("hora", TipoCampoFormulario.Hora, "Hora", "Time", true),
        Largo("notas", "Notas", "Notes", false));

    private static DefinicionFormulario Formulario(
        string codigo,
        string fuente,
        (string Es, string En) titulo,
        (string Es, string En) descripcion,
        params CampoFormulario[] campos)
    {
        return new DefinicionFormulario
        {
            Codigo = codigo,
            Version = 1,
            Fuente = fuente,
            Titulo = new Dictionary<string, string> { ["es"] = titulo.Es, ["en"] = titulo.En },
            Descripcion = new Dictionary<string, string> { ["es"] = descripcion.Es, ["en"] = descripcion.En },
            Campos = campos.ToList()
        };
    }

    private static CampoFormulario Texto(string id, string es, string en, bool obligatorio, string? grupo = null)
        => Tipo(id, TipoCampoFormulario.Texto, es, en, obligatorio, grupo, longitud: 300);

    private static CampoFormulario Largo(string id, string es, string en, bool obligatorio)
        => Tipo(id, TipoCampoFormulario.TextoLargo, es, en, obligatorio, null, longitud: 5000);

    private static CampoFormulario Tipo(string id, TipoCampoFormulario tipo, string es, string en, bool obligatorio, string? grupo = null, int? longitud = null, double? minimo = null)
    {
        return new CampoFormulario
        {
            Id = id,
            Tipo = tipo,
            Etiqueta = new Dictionary<string, string> { ["es"] = es, ["en"] = en },
            Obligatorio = obligatorio,
            Grupo = grupo,
            LongitudMaxima = longitud,
            Minimo = minimo
        };
    }

    private static CampoFormulario Seleccion(string id, string es, string en, bool obligatorio, params (string Valor, string Es, string En)[] opciones)
    {
        CampoFormulario campo = Tipo(id, TipoCampoFormulario.Seleccion, es, en, obligatorio);
        campo.Opciones = opciones
            .Select(o => new OpcionCampo { Valor = o.Valor, Etiqueta = new Dictionary<string, string> { ["es"] = o.Es, ["en"] = o.En } })
            .ToList();
        return campo;
    }
}
