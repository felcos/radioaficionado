using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>
/// Textos de la app movil en espanol e ingles (Art. 1). Las vistas los leen con <c>{Binding Textos[clave]}</c>; al cambiar el
/// idioma se notifica el indexador y todas las pantallas se actualizan sin reiniciar. Una clave sin texto devuelve la propia clave.
/// </summary>
public sealed class TextosMovil : ObservableObject
{
    /// <summary>Codigos de idioma admitidos.</summary>
    public static readonly IReadOnlyList<string> IdiomasAdmitidos = new[] { "es", "en" };

    private static readonly Dictionary<string, (string Es, string En)> _textos = Construir();

    private string _idioma = "es";

    /// <summary>Idioma actual (es o en).</summary>
    public string Idioma
    {
        get => _idioma;
        set
        {
            string normalizado = value is not null && value.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "es";
            if (SetProperty(ref _idioma, normalizado))
            {
                OnPropertyChanged("Item[]");
            }
        }
    }

    /// <summary>Todas las claves definidas.</summary>
    public static IReadOnlyCollection<string> Claves => _textos.Keys;

    /// <summary>Texto de una clave en un idioma concreto (para pruebas y paridad).</summary>
    /// <param name="clave">Clave.</param>
    /// <param name="idioma">es o en.</param>
    /// <returns>Texto o null si no existe.</returns>
    public static string? De(string clave, string idioma)
        => _textos.TryGetValue(clave, out (string Es, string En) par) ? (idioma == "en" ? par.En : par.Es) : null;

    /// <summary>Texto en el idioma actual.</summary>
    /// <param name="clave">Clave.</param>
    public string this[string clave] => De(clave, _idioma) ?? clave;

    /// <summary>Texto con marcadores <c>{0}</c> sustituidos (cultura invariante).</summary>
    /// <param name="clave">Clave.</param>
    /// <param name="argumentos">Valores.</param>
    /// <returns>Texto formateado.</returns>
    public string Formato(string clave, params object[] argumentos)
        => string.Format(CultureInfo.InvariantCulture, this[clave], argumentos);

    private static Dictionary<string, (string Es, string En)> Construir()
    {
        Dictionary<string, (string, string)> d = new(StringComparer.Ordinal);
        void T(string clave, string es, string en) => d[clave] = (es, en);

        T("nav.radio", "Radio", "Radio");
        T("nav.espectro", "Espectro", "Spectrum");
        T("nav.decod", "Decod.", "Decodes");
        T("nav.logbook", "Logbook", "Logbook");
        T("nav.mapa", "Mapa", "Map");
        T("nav.propagacion", "Propag.", "Propag.");
        T("nav.ajustes", "Ajustes", "Settings");

        T("estado.conectando", "Conectando...", "Connecting...");
        T("estado.conectado", "Conectado", "Connected");
        T("estado.reconectando", "Reconectando...", "Reconnecting...");
        T("estado.pausado", "Reintentos en pausa. Pulsa Reintentar.", "Retries paused. Tap Retry.");
        T("estado.sinConexion", "Sin conexión. Último estado a las {0}.", "Offline. Last state at {0}.");
        T("estado.versionAntigua", "Actualiza la app: esta versión ya no es compatible con el servidor.", "Update the app: this version is no longer compatible with the server.");
        T("estado.sesionCaducada", "La sesión ha terminado. Inicia sesión de nuevo.", "The session has ended. Sign in again.");
        T("estado.radioNoDisponible", "Radio no disponible: la app de casa no está conectada.", "Radio unavailable: the home app is not connected.");
        T("estado.desconectado", "Desconectado", "Disconnected");
        T("estado.demo", "DEMO: radio simulada, no se transmite nada real.", "DEMO: simulated radio, nothing real is transmitted.");
        T("estado.reintentar", "Reintentar", "Retry");
        T("demo.marca", "DEMO", "DEMO");

        T("conexion.titulo", "Conectar con tu radio", "Connect to your radio");
        T("conexion.ayuda", "Inicia sesión con tu cuenta de la web. La contraseña nunca se guarda en el teléfono: solo una credencial de este dispositivo, que puedes revocar desde la web.", "Sign in with your web account. The password is never stored on the phone: only a credential for this device, which you can revoke from the web.");
        T("conexion.servidor", "Servidor", "Server");
        T("conexion.usuario", "Usuario o correo", "Username or email");
        T("conexion.contrasena", "Contraseña", "Password");
        T("conexion.nombre", "Nombre de este teléfono", "Name of this phone");
        T("conexion.entrar", "Iniciar sesión", "Sign in");
        T("conexion.demo", "Probar en modo demostración", "Try demo mode");
        T("conexion.cargando", "Iniciando sesión...", "Signing in...");
        T("conexion.error.credenciales", "Usuario o contraseña incorrectos.", "Wrong username or password.");
        T("conexion.error.bloqueado", "Demasiados intentos. Espera {0} segundos.", "Too many attempts. Wait {0} seconds.");
        T("conexion.error.version", "Actualiza la app para poder conectar.", "Update the app to connect.");
        T("conexion.error.red", "No se puede contactar con el servidor. Comprueba la conexión.", "Cannot reach the server. Check your connection.");
        T("conexion.error.certificado", "El certificado del servidor no es válido: la conexión se rechaza.", "The server certificate is not valid: the connection is refused.");
        T("conexion.error.servidor", "Dirección del servidor no válida: debe empezar por https://.", "Invalid server address: it must start with https://.");
        T("conexion.error.datos", "Rellena servidor, usuario, contraseña y un nombre de hasta 60 caracteres.", "Fill in server, username, password and a name of up to 60 characters.");
        T("conexion.sinAlmacen", "Este teléfono no ofrece almacén seguro: tendrás que iniciar sesión cada vez.", "This phone has no secure storage: you will have to sign in every time.");
        T("conexion.caducada", "Tu sesión ha caducado, se ha revocado o se ha cambiado la contraseña. Inicia sesión de nuevo.", "Your session expired, was revoked or the password was changed. Sign in again.");

        T("radio.titulo", "Radio de casa", "Home radio");
        T("radio.vacio", "Esperando el estado de la radio...", "Waiting for the radio state...");
        T("radio.frecuencia", "Frecuencia", "Frequency");
        T("radio.modo", "Modo", "Mode");
        T("radio.banda", "Banda", "Band");
        T("radio.potencia", "Potencia", "Power");
        T("radio.smeter", "S-meter", "S-meter");
        T("radio.swr", "SWR", "SWR");
        T("radio.alc", "ALC", "ALC");
        T("radio.sintonizar", "Sintonizar", "Tune");
        T("radio.subir", "Subir", "Up");
        T("radio.bajar", "Bajar", "Down");
        T("radio.paso", "Paso", "Step");
        T("radio.split", "Split", "Split");
        T("radio.vfo", "VFO", "VFO");
        T("radio.aplicarPotencia", "Aplicar potencia", "Apply power");
        T("radio.ayuda.frecuencia", "Escribe una frecuencia en MHz (14.074), kHz (14074k) o Hz (14074000).", "Type a frequency in MHz (14.074), kHz (14074k) or Hz (14074000).");
        T("radio.error.frecuencia", "Frecuencia no válida.", "Invalid frequency.");
        T("radio.rechazado", "La radio rechazó la orden: {0}", "The radio rejected the command: {0}");
        T("radio.sinRespuesta", "La radio no respondió a tiempo.", "The radio did not answer in time.");
        T("radio.swrAlto", "SWR alto: {0}. Deja de transmitir y revisa la antena.", "High SWR: {0}. Stop transmitting and check the antenna.");
        T("radio.perfiles", "Perfiles de radio", "Radio profiles");
        T("radio.perfiles.cargar", "Actualizar perfiles", "Refresh profiles");
        T("radio.perfiles.vacio", "No hay perfiles. Se crean y se aprueban en el PC de casa.", "No profiles. They are created and approved on the home PC.");
        T("radio.perfiles.activar", "Activar", "Activate");
        T("radio.perfiles.activo", "Activo", "Active");
        T("radio.perfiles.pendiente", "Pendiente de aprobar en el PC de casa", "Pending approval on the home PC");
        T("radio.perfiles.confirmarTx", "La radio está transmitiendo. Cambiar de perfil la detendrá. ¿Continuar?", "The radio is transmitting. Changing profile will stop it. Continue?");
        T("radio.perfiles.confirmarOrden", "El perfil necesita confirmación. ¿Continuar?", "The profile needs confirmation. Continue?");
        T("radio.perfiles.confirmar", "Sí, cambiar", "Yes, change");
        T("radio.perfiles.cancelar", "Cancelar", "Cancel");
        T("radio.perfiles.cambiado", "Perfil activado.", "Profile activated.");
        T("radio.favoritas", "Frecuencias favoritas", "Favourite frequencies");
        T("radio.favoritas.vacio", "Aún no hay favoritas. Sintoniza una y pulsa Guardar.", "No favourites yet. Tune one and tap Save.");
        T("radio.favoritas.guardar", "Guardar la actual", "Save current");
        T("radio.favoritas.nombre", "Nombre (opcional)", "Name (optional)");
        T("radio.favoritas.quitar", "Quitar", "Remove");
        T("radio.satelite", "Satélite: {0}  Az {1}  El {2}  (solo lectura)", "Satellite: {0}  Az {1}  El {2}  (read only)");

        T("ptt.titulo", "Transmisión", "Transmit");
        T("ptt.armar", "Armar PTT", "Arm PTT");
        T("ptt.desarmar", "Desarmar PTT", "Disarm PTT");
        T("ptt.armado", "PTT armado", "PTT armed");
        T("ptt.noArmado", "PTT sin armar: arma el PTT para poder transmitir.", "PTT not armed: arm the PTT to be able to transmit.");
        T("ptt.mantener", "Mantén pulsado para transmitir", "Hold to transmit");
        T("ptt.transmitiendo", "TRANSMITIENDO {0} s de {1} s", "TRANSMITTING {0} s of {1} s");
        T("ptt.reposo", "En recepción", "Receiving");
        T("ptt.ocupado", "Otro cliente tuyo tiene el PTT. Espera a que lo suelte.", "Another client of yours holds the PTT. Wait until it lets go.");
        T("ptt.noDisponible", "PTT no disponible: la radio o el servidor no lo permiten ahora.", "PTT unavailable: the radio or the server do not allow it right now.");
        T("ptt.biometria.motivo", "Confirma que eres tú para armar la transmisión", "Confirm it is you to arm transmission");
        T("ptt.biometria.fallo", "No se confirmó la identidad: el PTT sigue sin armar.", "Identity not confirmed: the PTT stays disarmed.");
        T("ptt.biometria.noDisponible", "La biometría está activada pero este teléfono no la ofrece: el PTT no se puede armar.", "Biometrics is on but this phone does not offer it: the PTT cannot be armed.");
        T("ptt.aviso.titulo", "Operación remota", "Remote operation");
        T("ptt.aviso.texto", "Vas a transmitir con tu indicativo a distancia. Eres responsable de la emisión y de cumplir la normativa de tu país. Cada transmisión queda anotada en el registro de este teléfono.", "You are about to transmit remotely under your callsign. You are responsible for the emission and for complying with your country's regulations. Every transmission is logged on this phone.");
        T("ptt.aviso.aceptar", "Lo entiendo y acepto", "I understand and accept");
        T("ptt.liberado.usuario", "PTT soltado.", "PTT released.");
        T("ptt.liberado.limite", "PTT liberado por el límite de transmisión continua.", "PTT released by the continuous transmission limit.");
        T("ptt.liberado.latido", "PTT liberado por falta de latido o por la radio.", "PTT released for lack of heartbeat or by the radio.");
        T("ptt.liberado.red", "PTT liberado: se perdió la conexión.", "PTT released: connection lost.");
        T("ptt.liberado.segundoPlano", "PTT liberado: la app pasó a segundo plano.", "PTT released: the app went to the background.");

        T("espectro.titulo", "Espectro en vivo", "Live spectrum");
        T("espectro.ayuda", "Toca el espectro para sintonizar esa frecuencia (redondeada al paso elegido).", "Tap the spectrum to tune that frequency (rounded to the chosen step).");
        T("espectro.vacio", "Sin espectro todavía. Comprueba que la radio de casa está conectada.", "No spectrum yet. Check that the home radio is connected.");
        T("espectro.bajoConsumo", "Modo de bajo consumo (menos datos y batería)", "Low data mode (less data and battery)");
        T("espectro.datos", "Datos de esta sesión: {0} recibidos, {1} enviados", "Data this session: {0} received, {1} sent");
        T("espectro.pausado", "Espectro en pausa (segundo plano).", "Spectrum paused (background).");

        T("decod.titulo", "Decodificaciones", "Decodes");
        T("decod.ayuda", "Mensajes que decodifica la radio de casa. Toca uno para sintonizar su frecuencia.", "Messages decoded by the home radio. Tap one to tune its frequency.");
        T("decod.vacio", "Sin decodificaciones todavía.", "No decodes yet.");
        T("decod.vacioFiltro", "Ninguna decodificación cumple los filtros.", "No decode matches the filters.");
        T("decod.filtro.indicativo", "Indicativo", "Callsign");
        T("decod.filtro.banda", "Banda", "Band");
        T("decod.filtro.modo", "Modo", "Mode");
        T("decod.filtro.cq", "Solo CQ", "CQ only");
        T("decod.todas", "Todas", "All");
        T("decod.exportar", "Exportar a texto", "Export to text");
        T("decod.exportado", "Exportadas {0} líneas.", "Exported {0} lines.");
        T("decod.sintonizar", "Sintonizar", "Tune");
        T("decod.ficha", "Ficha", "Profile");

        T("ajustes.titulo", "Ajustes", "Settings");
        T("ajustes.sesion", "Sesión", "Session");
        T("ajustes.servidor", "Servidor", "Server");
        T("ajustes.indicativo", "Cuenta", "Account");
        T("ajustes.sinSesion", "Sin sesión iniciada.", "Not signed in.");
        T("ajustes.cerrarSesion", "Cerrar sesión en este teléfono", "Sign out of this phone");
        T("ajustes.dispositivos", "Dispositivos autorizados", "Authorised devices");
        T("ajustes.dispositivos.actualizar", "Actualizar lista", "Refresh list");
        T("ajustes.dispositivos.vacio", "No hay dispositivos que mostrar.", "No devices to show.");
        T("ajustes.dispositivos.cargando", "Cargando dispositivos...", "Loading devices...");
        T("ajustes.dispositivos.error", "No se pudo cargar la lista de dispositivos.", "The device list could not be loaded.");
        T("ajustes.revocar", "Revocar", "Revoke");
        T("ajustes.revocarTodos", "Cerrar sesión en todos los dispositivos", "Sign out of all devices");
        T("ajustes.esteDispositivo", "(este teléfono)", "(this phone)");
        T("ajustes.nuevo", "Nuevo", "New");
        T("ajustes.revocado", "Revocado", "Revoked");
        T("ajustes.consumo", "Consumo de datos", "Data usage");
        T("ajustes.consumo.sesion", "Esta sesión: {0} recibidos, {1} enviados.", "This session: {0} received, {1} sent.");
        T("ajustes.consumo.dia", "Hoy: {0} recibidos, {1} enviados.", "Today: {0} received, {1} sent.");
        T("ajustes.apariencia", "Apariencia", "Appearance");
        T("ajustes.tema", "Tema", "Theme");
        T("ajustes.idioma", "Idioma", "Language");
        T("ajustes.operacion", "Operación", "Operation");
        T("ajustes.umbralSwr", "Aviso de SWR a partir de", "SWR warning from");
        T("ajustes.vibracion", "Vibrar al transmitir, soltar y avisar", "Vibrate on transmit, release and warnings");
        T("ajustes.biometria", "Pedir huella o rostro para armar el PTT", "Ask for fingerprint or face to arm the PTT");
        T("ajustes.unaMano", "Modo de una mano", "One-hand mode");
        T("ajustes.unaMano.ninguno", "Desactivado", "Off");
        T("ajustes.unaMano.izquierda", "Mano izquierda", "Left hand");
        T("ajustes.unaMano.derecha", "Mano derecha", "Right hand");
        T("ajustes.portatil", "Modo portátil (alto contraste, botones grandes)", "Portable mode (high contrast, big buttons)");
        T("ajustes.pantalla", "Mantener la pantalla encendida", "Keep the screen on");
        T("ajustes.notificaciones", "Notificaciones", "Notifications");
        T("ajustes.push", "Notificaciones push", "Push notifications");
        T("ajustes.push.noDisponible", "Las notificaciones push aún no están disponibles en esta versión (pendiente de la cuenta del proveedor). Las alertas dentro de la app funcionan.", "Push notifications are not available in this version yet (pending the provider account). In-app alerts work.");
        T("ajustes.push.activadas", "Notificaciones activadas.", "Notifications enabled.");
        T("ajustes.push.desactivadas", "Notificaciones desactivadas.", "Notifications disabled.");
        T("ajustes.registro", "Registro de transmisiones", "Transmission log");
        T("ajustes.registro.vacio", "Todavía no has transmitido desde este teléfono.", "You have not transmitted from this phone yet.");
        T("ajustes.registro.exportar", "Exportar registro", "Export log");
        T("ajustes.registro.exportado", "Registro exportado ({0} transmisiones).", "Log exported ({0} transmissions).");
        T("ajustes.version", "Versión de la app: {0}", "App version: {0}");
        T("ajustes.ayuda", "Los cambios se guardan solos.", "Changes are saved automatically.");

        T("alertas.titulo", "Alertas", "Alerts");
        T("alertas.vacio", "Sin alertas.", "No alerts.");
        T("alertas.borrar", "Borrar alertas", "Clear alerts");
        T("alerta.radioDesconectada", "La radio de casa se ha desconectado.", "The home radio has disconnected.");
        T("alerta.radioConectada", "La radio de casa está conectada.", "The home radio is connected.");
        T("alerta.pttLiberado", "PTT liberado: {0}", "PTT released: {0}");
        T("alerta.swr", "SWR alto: {0}", "High SWR: {0}");
        T("alerta.sinConexion", "Se perdió la conexión con el servidor.", "Connection to the server was lost.");
        T("alerta.reconectado", "Conexión recuperada.", "Connection restored.");

        // Paneles de Logbook, Mapa y Propagacion (PRP i18n-web, Fase 7): sustituyen a los literales que tenian las vistas.
        T("logbook.buscarIndicativo", "Buscar indicativo...", "Search callsign...");
        T("logbook.buscar", "Buscar", "Search");
        T("logbook.banda", "Banda", "Band");
        T("logbook.modo", "Modo", "Mode");
        T("logbook.limpiar", "Limpiar", "Clear");
        T("logbook.anterior", "◀ Anterior", "◀ Previous");
        T("logbook.siguiente", "Siguiente ▶", "Next ▶");
        T("logbook.nuevoQso", "Nuevo QSO", "New QSO");
        T("logbook.indicativoEj", "Indicativo (ej: EA4FKR)", "Callsign (e.g. EA4FKR)");
        T("logbook.frecuenciaEj", "Frecuencia MHz (ej: 14.076)", "Frequency MHz (e.g. 14.076)");
        T("logbook.modoEj", "Modo (ej: SSB, FT8)", "Mode (e.g. SSB, FT8)");
        T("logbook.rstEnviado", "RST enviado", "RST sent");
        T("logbook.rstRecibido", "RST recibido", "RST received");
        T("logbook.registrar", "Registrar QSO", "Log QSO");
        T("logbook.nuevoContacto", "Nuevo contacto", "New contact");
        T("mapa.titulo", "Mapa de Contactos", "Contact map");
        T("comun.actualizar", "Actualizar", "Refresh");
        T("mapa.bandas", "Bandas", "Bands");
        T("mapa.modos", "Modos", "Modes");
        T("mapa.porRegion", "Contactos por Región", "Contacts by region");
        T("prop.titulo", "Propagación HF", "HF propagation");
        T("prop.indices", "Índices Solares", "Solar indices");
        T("prop.geomagnetico", "Estado geomagnético:", "Geomagnetic state:");
        T("prop.predicciones", "Predicciones por Banda", "Band forecasts");
        T("prop.hora", "Hora:", "Time:");
        T("prop.regiones", "Regiones:", "Regions:");
        T("logbook.pagina", "Página {0} de {1}", "Page {0} of {1}");
        T("logbook.error.cargar", "Error al cargar QSOs: {0}", "Could not load QSOs: {0}");
        T("logbook.error.indicativo", "El indicativo es obligatorio.", "The callsign is required.");
        T("logbook.error.frecuencia", "La frecuencia debe ser un número válido en MHz.", "The frequency must be a valid number in MHz.");
        T("logbook.error.modo", "Modo no reconocido: {0}", "Unrecognised mode: {0}");
        T("logbook.error.crear", "Error al crear QSO: {0}", "Could not create the QSO: {0}");
        T("logbook.registrado", "QSO con {0} registrado.", "QSO with {0} logged.");
        T("mapa.estado.espera", "Esperando carga de datos...", "Waiting for data...");
        T("mapa.estado.cargando", "Cargando estadísticas...", "Loading statistics...");
        T("mapa.estado.cargado", "Estadísticas cargadas: {0} QSOs, {1} DXCC.", "Statistics loaded: {0} QSOs, {1} DXCC.");
        T("mapa.error.cargar", "Error al cargar estadísticas: {0}", "Could not load statistics: {0}");
        T("mapa.continente.desconocido", "Desconocido", "Unknown");
        T("mapa.continente.otros", "Otros", "Other");
        T("prop.sinDatos", "Sin datos", "No data");
        T("prop.estado.espera", "Esperando datos de propagación...", "Waiting for propagation data...");
        T("prop.estado.consultandoIndices", "Consultando índices solares...", "Fetching solar indices...");
        T("prop.estado.indices", "Índices actualizados — SFI: {0}, Kp: {1}", "Indices updated — SFI: {0}, Kp: {1}");
        T("prop.error.indices", "Error al obtener índices: {0}", "Could not get the indices: {0}");
        T("prop.estado.calculando", "Calculando predicciones de propagación...", "Calculating propagation forecasts...");
        T("prop.estado.predicciones", "Predicciones actualizadas — {0} bandas evaluadas", "Forecasts updated — {0} bands evaluated");
        T("prop.error.predicciones", "Error al calcular predicciones: {0}", "Could not calculate the forecasts: {0}");
        T("prop.geo.perturbado", "Perturbado", "Disturbed");
        T("prop.geo.excelente", "Excelente", "Excellent");
        T("prop.geo.bajo", "Bajo", "Low");
        T("prop.geo.estable", "Estable", "Stable");

        TextosMasMovil.Agregar(d);

        return d;
    }
}
