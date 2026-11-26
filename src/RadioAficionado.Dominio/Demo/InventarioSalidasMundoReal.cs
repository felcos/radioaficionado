namespace RadioAficionado.Dominio.Demo;

/// <summary>
/// Inventario unico de las salidas del mundo real (red externa, hardware, programas locales, relay y libro real) que el modo demo cierra.
/// Una prueba automatica recorre las clases del Servicio, la Infraestructura y los proyectos nativos y falla si aparece un cliente,
/// servidor, emisor, receptor o enlace que no este aqui: asi un servicio nuevo con salida al exterior no puede olvidarse.
/// </summary>
/// <remarks>
/// Valores de <see cref="SalidaMundoReal.CierreEnDemo"/>: <c>conmutador</c> (el orquestador cambia la fuente por la simulada),
/// <c>servicio_lo_respeta</c> (el propio servicio consulta <see cref="IServicioModoDemo"/>), <c>participante_pausa</c> (se detiene al
/// entrar), <c>inactivo_por_defecto</c> (solo actua si el usuario lo activo y los servicios que lo usan estan cerrados) y
/// <c>sin_uso_en_demo</c> (no hay camino hacia el desde la demo; ver notas).
/// </remarks>
public static class InventarioSalidasMundoReal
{
    /// <summary>Valores validos de <see cref="SalidaMundoReal.CierreEnDemo"/>.</summary>
    public static readonly IReadOnlyList<string> CierresValidos = new[]
    {
        "conmutador", "servicio_lo_respeta", "participante_pausa", "inactivo_por_defecto", "sin_uso_en_demo"
    };

    /// <summary>Salidas inventariadas.</summary>
    public static IReadOnlyList<SalidaMundoReal> Todas { get; } = new List<SalidaMundoReal>
    {
        // Relay hacia la Web propia
        new("ClienteRelaySignalR", TipoSalidaMundoReal.WebPropia, "Relay de estado, espectro y decodificaciones hacia la Web propia", "servicio_lo_respeta"),
        new("PuertaConfirmacionesWebHttp", TipoSalidaMundoReal.WebPropia, "Estado de confirmaciones hacia la Web propia (solo estado, con la clave del relay; opcional y desactivado por defecto; el sincronizador no envia en demo)", "servicio_lo_respeta"),

        // Programas de la red local
        new("EmisorUdpWsjtx", TipoSalidaMundoReal.ProgramaLocal, "Emision UDP compatible con WSJT-X hacia JTAlert y GridTracker", "servicio_lo_respeta"),
        new("ReceptorUdpWsjtx", TipoSalidaMundoReal.ProgramaLocal, "Entrada UDP de contactos y ordenes de programas externos", "servicio_lo_respeta"),
        new("ServidorUdpWsjtx", TipoSalidaMundoReal.ProgramaLocal, "Servidor UDP antiguo (ya no se registra en DI)", "sin_uso_en_demo"),
        new("ServidorProxyRigctl", TipoSalidaMundoReal.ProgramaLocal, "Proxy rigctl local para otras aplicaciones", "conmutador"),
        new("ServidorB2fSimulado", TipoSalidaMundoReal.ProgramaLocal, "Servidor B2F simulado de pruebas (solo loopback, ya es simulado)", "sin_uso_en_demo"),

        // Servicios externos de confirmacion, informes y spots
        new("ClienteLoTW", TipoSalidaMundoReal.ServicioExterno, "Subida y descarga de LoTW", "servicio_lo_respeta"),
        new("ClienteEQsl", TipoSalidaMundoReal.ServicioExterno, "Subida y descarga de eQSL", "servicio_lo_respeta"),
        new("ClienteClubLog", TipoSalidaMundoReal.ServicioExterno, "Subida a Club Log", "servicio_lo_respeta"),
        new("ClientePskReporter", TipoSalidaMundoReal.ServicioExterno, "Informes de recepcion a PSKReporter (nadie lo invoca desde la aplicacion)", "inactivo_por_defecto"),
        new("ClienteWavelog", TipoSalidaMundoReal.ServicioExterno, "Subida de contactos a Wavelog o Cloudlog", "servicio_lo_respeta"),
        new("ClienteDxCluster", TipoSalidaMundoReal.ServicioExterno, "Cliente DX Cluster del escritorio", "sin_uso_en_demo"),
        new("ClienteDxClusterTelnet", TipoSalidaMundoReal.ServicioExterno, "Conexion telnet al DX Cluster con el indicativo del usuario", "servicio_lo_respeta"),
        new("ClienteDatosSolares", TipoSalidaMundoReal.ServicioExterno, "Descarga de datos solares (solo lectura, sin datos del usuario)", "inactivo_por_defecto"),
        new("ClienteSntpUdp", TipoSalidaMundoReal.ServicioExterno, "Consulta de hora por SNTP (solo lectura, sin datos del usuario)", "inactivo_por_defecto"),
        new("ClienteAprsIs", TipoSalidaMundoReal.ServicioExterno, "Conexion APRS-IS con el indicativo y el codigo de acceso", "servicio_lo_respeta"),

        // Servicios en linea (PRP servicios-en-linea): todos pasan por PuertaDeSalida, que consulta el conmutador de demo y el modo sin conexion
        new("ClienteQrz", TipoSalidaMundoReal.ServicioExterno, "Consulta de indicativos en QRZ.com con la cuenta del usuario", "servicio_lo_respeta"),
        new("ClienteHamQth", TipoSalidaMundoReal.ServicioExterno, "Consulta de indicativos en HamQTH con la cuenta del usuario", "servicio_lo_respeta"),
        new("ClienteCalendarioWa7bnm", TipoSalidaMundoReal.ServicioExterno, "Calendario de concursos de WA7BNM (solo lectura, sin datos del usuario)", "servicio_lo_respeta"),
        new("ClienteCalendarioIcs", TipoSalidaMundoReal.ServicioExterno, "Calendario alternativo en iCalendar elegido por el usuario (solo lectura)", "servicio_lo_respeta"),
        new("ClientePotaSpots", TipoSalidaMundoReal.ServicioExterno, "Spots de POTA (solo lectura, sin datos del usuario)", "servicio_lo_respeta"),
        new("ClienteSotaSpots", TipoSalidaMundoReal.ServicioExterno, "Spots de SOTA (solo lectura, sin datos del usuario)", "servicio_lo_respeta"),
        new("NotificadorWebhook", TipoSalidaMundoReal.ServicioExterno, "Webhook de alertas hacia la direccion elegida por el usuario", "servicio_lo_respeta"),

        // Plataforma (PRP plataforma-accesibilidad): todo desactivado o sin destino por defecto; en demo y reproduccion no envian nada
        new("EmisorWebhooks", TipoSalidaMundoReal.ProgramaLocal, "Eventos firmados (contacto guardado, alerta) a direcciones locales elegidas por el usuario; nunca a direcciones publicas", "servicio_lo_respeta"),
        new("DestinoTelemetriaHttp", TipoSalidaMundoReal.ServicioExterno, "Informes de fallo anonimos a un destino propio; desactivados por defecto, sin destino no se envia nada y solo los aprobados tras ver su contenido (ServicioTelemetria respeta la demo)", "servicio_lo_respeta"),
        new("FuenteActualizacionesAjustes", TipoSalidaMundoReal.ServicioExterno, "Consulta de manifiestos y descarga de paquetes de actualizacion (desactivado y sin servidor por defecto; ServicioActualizaciones respeta la demo)", "servicio_lo_respeta"),

        // Hardware real: radio, rotor, TNC, PTT, SDR, audio
        new("ClienteRigctld", TipoSalidaMundoReal.Hardware, "Control del radio por rigctld", "conmutador"),
        new("ClienteCatSerial", TipoSalidaMundoReal.Hardware, "CAT nativo por puerto serie", "conmutador"),
        new("ClienteRotctld", TipoSalidaMundoReal.Hardware, "Control del rotor por rotctld", "participante_pausa"),
        new("GestorProcesoRigctld", TipoSalidaMundoReal.Hardware, "Proceso hijo rigctld", "conmutador"),
        new("GestorProcesoRotctld", TipoSalidaMundoReal.Hardware, "Proceso hijo rotctld", "participante_pausa"),
        new("GestorProcesoDirewolf", TipoSalidaMundoReal.Hardware, "Proceso hijo Direwolf", "participante_pausa"),
        new("ClienteAgw", TipoSalidaMundoReal.Hardware, "Enlace AGW con el TNC", "participante_pausa"),
        new("ClienteKissSerie", TipoSalidaMundoReal.Hardware, "Enlace KISS por puerto serie", "participante_pausa"),
        new("ClienteKissTcp", TipoSalidaMundoReal.Hardware, "Enlace KISS por TCP", "participante_pausa"),
        new("ClienteAprsRf", TipoSalidaMundoReal.Hardware, "Transmision APRS por radio", "participante_pausa"),
        new("EmisorAprsRf", TipoSalidaMundoReal.Hardware, "Emisor de tramas APRS por radio", "participante_pausa"),
        new("EnlaceKiss", TipoSalidaMundoReal.Hardware, "Enlace KISS generico", "participante_pausa"),
        new("EnlaceTncBase", TipoSalidaMundoReal.Hardware, "Base de los enlaces con TNC", "participante_pausa"),
        new("EnlaceTncConmutable", TipoSalidaMundoReal.Hardware, "Enlace TNC conmutable entre KISS y AGW", "participante_pausa"),
        new("ProveedorGpioSistema", TipoSalidaMundoReal.Hardware, "PTT por GPIO del sistema", "conmutador"),
        new("ProveedorGpioSysfs", TipoSalidaMundoReal.Hardware, "PTT por GPIO sysfs", "conmutador"),
        new("ProveedorHidSharp", TipoSalidaMundoReal.Hardware, "PTT por tarjeta CM108 (HID)", "conmutador"),
        new("ReceptorSoapySdr", TipoSalidaMundoReal.Hardware, "Receptor SDR por SoapySDR", "participante_pausa"),
        new("PipelineAudioNAudio", TipoSalidaMundoReal.Hardware, "Captura y salida de audio por la tarjeta de sonido", "conmutador"),

        // Libro real
        new("RepositorioQso", TipoSalidaMundoReal.LibroReal, "Libro de contactos real (EF Core)", "conmutador")
    };

    /// <summary>Busca una salida por nombre de clase.</summary>
    /// <param name="tipo">Nombre de la clase sin espacio de nombres.</param>
    /// <returns>La salida o nulo si no esta inventariada.</returns>
    public static SalidaMundoReal? Buscar(string tipo) =>
        Todas.FirstOrDefault(s => string.Equals(s.Tipo, tipo, StringComparison.Ordinal));
}
