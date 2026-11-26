using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Textos localizados (es/en) del panel de confirmaciones y de las columnas de confirmación del logbook de Escritorio.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> Escritorio no tiene aún un sistema de recursos; este contenedor ofrece i18n es/en a los paneles
/// nuevos con la misma clave que los recursos del Servicio web (<c>Conf_*</c>). Se usa en AXAML como <c>{Binding Textos[Conf_Btn_Enviar]}</c>.</para>
/// <para><b>Idioma:</b> español por defecto; <see cref="EstablecerIdioma"/> lo cambia en caliente con el idioma de la configuración
/// (cualquier valor distinto de "en" usa español).</para>
/// </remarks>
public sealed class TextosConfirmaciones : ObservableObject
{
    private static readonly Dictionary<string, string> _es = new(StringComparer.Ordinal)
    {
        ["Nav_Confirmaciones"] = "Confirmaciones",
        ["Titulo_Confirmaciones"] = "Confirmaciones de QSO",
        ["Conf_Ayuda_Titulo"] = "Ayuda",
        ["Conf_Ayuda_Texto"] = "Envía tus contactos a LoTW, eQSL y Club Log y descarga las confirmaciones. LoTW firma con TQSL (debe estar instalado, con tu certificado y una ubicación de estación). Las contraseñas se guardan cifradas en este equipo y nunca se muestran ni salen a ningún otro servidor. Un contacto solo cuenta como confirmado cuando el servicio lo ha confirmado: «Enviado» no basta. Club Log no devuelve confirmaciones.",
        ["Conf_Estado_SinEnviar"] = "Sin enviar",
        ["Conf_Estado_Enviado"] = "Enviado",
        ["Conf_Estado_Confirmado"] = "Confirmado",
        ["Conf_Estado_Rechazado"] = "Rechazado",
        ["Conf_Servicio_LoTW"] = "LoTW",
        ["Conf_Servicio_EQsl"] = "eQSL",
        ["Conf_Servicio_ClubLog"] = "Club Log",
        ["Conf_Servicio_QslPapel"] = "QSL en papel",
        ["Conf_Servicio_Wavelog"] = "Wavelog / Cloudlog",
        ["Conf_Servicio_RelayWeb"] = "Clave del relay con la Web",
        ["Conf_Servicio_AprsIs"] = "Código de acceso de APRS-IS",
        ["Conf_Servicio_Winlink"] = "Contraseña de Winlink",
        ["Conf_Servicio_Qrz"] = "Contraseña de QRZ.com",
        ["Conf_Servicio_HamQth"] = "Contraseña de HamQTH",
        ["Conf_Servicio_Webhook"] = "Dirección del webhook de alertas",
        ["Conf_Resumen_Titulo"] = "Servicios",
        ["Conf_Configurado"] = "Configurado",
        ["Conf_SinConfigurar"] = "Sin configurar",
        ["Conf_Pausado"] = "En pausa hasta {0}",
        ["Conf_EnCurso"] = "Envío en curso",
        ["Conf_Contador_PorEnviar"] = "Por enviar",
        ["Conf_Contador_Enviados"] = "Enviados",
        ["Conf_Contador_Confirmados"] = "Confirmados",
        ["Conf_Contador_Rechazados"] = "Rechazados",
        ["Conf_Btn_Probar"] = "Probar",
        ["Conf_Btn_VistaPrevia"] = "Vista previa",
        ["Conf_Btn_Enviar"] = "Enviar",
        ["Conf_Btn_Descargar"] = "Descargar confirmaciones",
        ["Conf_Btn_Configurar"] = "Configurar",
        ["Conf_Btn_Guardar"] = "Guardar ajustes",
        ["Conf_Btn_GuardarCredencial"] = "Guardar contraseña",
        ["Conf_Btn_GuardarClaveApi"] = "Guardar clave de API",
        ["Conf_Btn_Eliminar"] = "Eliminar credenciales",
        ["Conf_Btn_Exportar"] = "Exportar pendientes (CSV)",
        ["Conf_Btn_Reintentar"] = "Reintentar",
        ["Conf_Btn_MarcarEnviada"] = "Marcar enviada",
        ["Conf_Btn_MarcarRecibida"] = "Marcar recibida",
        ["Conf_Btn_LeerAvisos"] = "Marcar avisos como leídos",
        ["Conf_Btn_AnadirUbicacion"] = "Añadir ubicación",
        ["Conf_Btn_Quitar"] = "Quitar",
        ["Conf_Cargando"] = "Cargando…",
        ["Conf_Error_Carga"] = "No se pudo cargar el panel: {0}",
        ["Conf_Error_Accion"] = "La operación falló: {0}",
        ["Conf_Vacio_Avisos"] = "Sin avisos.",
        ["Conf_Vacio_Papel"] = "No hay QSL de papel pendientes.",
        ["Conf_Vacio_Incidencias"] = "Sin problemas: todos los contactos pendientes son válidos.",
        ["Conf_Campo_Usuario"] = "Usuario",
        ["Conf_Campo_Correo"] = "Correo",
        ["Conf_Campo_Contrasena"] = "Contraseña",
        ["Conf_Campo_ClaveApi"] = "Clave de API",
        ["Conf_Campo_Indicativo"] = "Indicativo",
        ["Conf_Campo_RutaTqsl"] = "Ruta de TQSL (vacía = detectar)",
        ["Conf_Campo_Ubicacion"] = "Ubicación de estación de TQSL",
        ["Conf_Campo_Plantilla"] = "Argumentos de TQSL (avanzado)",
        ["Conf_Campo_TiempoTqsl"] = "Tiempo máximo de TQSL (s)",
        ["Conf_Ubicaciones_Titulo"] = "Ubicaciones por indicativo (varios indicativos)",
        ["Conf_Credencial_Guardada"] = "Contraseña guardada (cifrada)",
        ["Conf_Credencial_Ausente"] = "Sin contraseña guardada",
        ["Conf_ClaveApi_Guardada"] = "Clave de API guardada (cifrada)",
        ["Conf_ClaveApi_Ausente"] = "Sin clave de API guardada",
        ["Conf_Tqsl_Detectada"] = "TQSL detectada",
        ["Conf_Tqsl_Ausente"] = "TQSL no encontrada",
        ["Conf_Auto_Titulo"] = "Automatización (desactivada por defecto)",
        ["Conf_Auto_Modo"] = "Envío automático",
        ["Conf_Auto_Modo_Desactivado"] = "Desactivado",
        ["Conf_Auto_Modo_AlGuardar"] = "Al guardar un contacto (en menos de 60 s)",
        ["Conf_Auto_Modo_Periodico"] = "Periódico",
        ["Conf_Auto_IntervaloEnvio"] = "Intervalo de envío (minutos, mínimo 5)",
        ["Conf_Auto_Descarga"] = "Descarga periódica de confirmaciones",
        ["Conf_Auto_IntervaloDescarga"] = "Intervalo de descarga (horas)",
        ["Conf_Auto_ServiciosEnvio"] = "Enviar automáticamente a",
        ["Conf_Auto_ServiciosDescarga"] = "Descargar automáticamente de",
        ["Conf_Auto_Avisar"] = "Avisar de novedades",
        ["Conf_Papel_Titulo"] = "QSL en papel",
        ["Conf_Papel_PorEnviar"] = "Por enviar",
        ["Conf_Papel_PorRecibir"] = "Enviadas, por recibir",
        ["Conf_Avisos_Titulo"] = "Avisos de la automatización",
        ["Conf_Vista_Titulo"] = "Vista previa del envío",
        ["Conf_Vista_Resumen"] = "Se enviarían {0} contacto(s); {1} ya enviados; {2} con problemas.",
        ["Conf_Env_Resumen"] = "Enviados: {0} · Rechazados: {1} · Pendientes: {2}",
        ["Conf_Desc_Resumen"] = "Descargadas: {0} · Confirmadas nuevas: {1} · Ya confirmadas: {2} · Ignoradas: {3} · Duplicadas: {4}",
        ["Conf_Config_Guardada"] = "Ajustes guardados.",
        ["Conf_Credencial_OK"] = "Contraseña guardada y cifrada.",
        ["Conf_Prueba_OK"] = "Configuración completa.",
        ["Conf_Confirmar_Eliminar"] = "¿Eliminar las credenciales guardadas de este servicio?",
        ["Conf_Confirmar_Enviar"] = "¿Enviar los contactos pendientes a {0}?",
        ["Conf_Papel_Marcada"] = "QSL de papel actualizada.",
        ["Conf_Logbook_Filtro_Servicio"] = "Servicio",
        ["Conf_Logbook_Filtro_Estado"] = "Estado",
        ["Conf_Logbook_Filtro_Todos"] = "Todos",
        ["Conf_Logbook_Filtro_Desde"] = "Último envío desde",
        ["Conf_Logbook_Filtro_Hasta"] = "hasta",
        ["Conf_Logbook_Col_Estado"] = "Confirmaciones",
        ["Conf_Logbook_Vacio"] = "No hay contactos que cumplan el filtro.",
        ["Conf_Logbook_Error"] = "No se pudo cargar el logbook.",
        ["Conf_Logbook_Cargando"] = "Cargando contactos…",
        ["Conf_Motivo"] = "Motivo",
        ["Conf_FechaEnvio"] = "Enviado el",
        ["Conf_FechaConfirmacion"] = "Confirmado el",
        ["Conf_Esc_Titulo"] = "Confirmaciones de QSO",
        ["Conf_Esc_TabLogbookEstado"] = "Confirmaciones",
        ["Conf_Esc_Todos"] = "Todos",
        ["Conf_Esc_ColEstados"] = "Estado por servicio",
        ["Conf_Esc_ColConfirmado"] = "Confirmado",
        ["Conf_Esc_Filtrar"] = "Filtrar",
        ["Conf_Esc_ExportadoEn"] = "Informe guardado: {0}",
        ["Conf_Esc_SinVentana"] = "No se pudo abrir el diálogo de guardado.",
        ["Conf_Esc_ConfirmarEnviar"] = "Pulsa de nuevo «Enviar» para confirmar el envío a {0}.",
        ["Conf_Esc_ConfirmarEliminar"] = "Pulsa de nuevo «Eliminar credenciales» para confirmar.",
        ["Conf_Esc_NivelInfo"] = "Info",
        ["Conf_Esc_NivelAviso"] = "Aviso",
        ["Conf_Esc_NivelError"] = "Error",
        ["Conf_Esc_Indicativo"] = "Indicativo",
        ["Conf_Esc_Ubicacion"] = "Ubicación",
        ["Conf_Esc_UbicacionesAyuda"] = "Una por línea con el formato INDICATIVO=Ubicación",
        ["Conf_Esc_Ajustes"] = "Ajustes",
        ["Conf_Esc_Papel"] = "QSL en papel",
        ["Conf_Esc_Pendientes"] = "Pendientes",
        ["Conf_Esc_Recargar"] = "Recargar",
        ["Conf_Esc_ModoDesactivado"] = "Desactivado",
        ["Conf_Esc_ModoAlGuardar"] = "Al guardar un contacto (en menos de 60 s)",
        ["Conf_Esc_ModoPeriodico"] = "Periódico",
        ["Conf_Esc_Seleccion"] = "Selecciona un contacto de la lista",
    };

    private static readonly Dictionary<string, string> _en = new(StringComparer.Ordinal)
    {
        ["Nav_Confirmaciones"] = "Confirmations",
        ["Titulo_Confirmaciones"] = "QSO confirmations",
        ["Conf_Ayuda_Titulo"] = "Help",
        ["Conf_Ayuda_Texto"] = "Send your contacts to LoTW, eQSL and Club Log and download confirmations. LoTW signs with TQSL (it must be installed, with your certificate and a station location). Passwords are stored encrypted on this computer and are never shown or sent to any other server. A contact only counts as confirmed once the service has confirmed it: \"Sent\" is not enough. Club Log does not return confirmations.",
        ["Conf_Estado_SinEnviar"] = "Not sent",
        ["Conf_Estado_Enviado"] = "Sent",
        ["Conf_Estado_Confirmado"] = "Confirmed",
        ["Conf_Estado_Rechazado"] = "Rejected",
        ["Conf_Servicio_LoTW"] = "LoTW",
        ["Conf_Servicio_EQsl"] = "eQSL",
        ["Conf_Servicio_ClubLog"] = "Club Log",
        ["Conf_Servicio_QslPapel"] = "Paper QSL",
        ["Conf_Servicio_Wavelog"] = "Wavelog / Cloudlog",
        ["Conf_Servicio_RelayWeb"] = "Web relay key",
        ["Conf_Servicio_AprsIs"] = "APRS-IS passcode",
        ["Conf_Servicio_Winlink"] = "Winlink password",
        ["Conf_Servicio_Qrz"] = "QRZ.com password",
        ["Conf_Servicio_HamQth"] = "HamQTH password",
        ["Conf_Servicio_Webhook"] = "Alert webhook address",
        ["Conf_Resumen_Titulo"] = "Services",
        ["Conf_Configurado"] = "Configured",
        ["Conf_SinConfigurar"] = "Not configured",
        ["Conf_Pausado"] = "Paused until {0}",
        ["Conf_EnCurso"] = "Sending in progress",
        ["Conf_Contador_PorEnviar"] = "To send",
        ["Conf_Contador_Enviados"] = "Sent",
        ["Conf_Contador_Confirmados"] = "Confirmed",
        ["Conf_Contador_Rechazados"] = "Rejected",
        ["Conf_Btn_Probar"] = "Test",
        ["Conf_Btn_VistaPrevia"] = "Preview",
        ["Conf_Btn_Enviar"] = "Send",
        ["Conf_Btn_Descargar"] = "Download confirmations",
        ["Conf_Btn_Configurar"] = "Configure",
        ["Conf_Btn_Guardar"] = "Save settings",
        ["Conf_Btn_GuardarCredencial"] = "Save password",
        ["Conf_Btn_GuardarClaveApi"] = "Save API key",
        ["Conf_Btn_Eliminar"] = "Delete credentials",
        ["Conf_Btn_Exportar"] = "Export pending (CSV)",
        ["Conf_Btn_Reintentar"] = "Retry",
        ["Conf_Btn_MarcarEnviada"] = "Mark sent",
        ["Conf_Btn_MarcarRecibida"] = "Mark received",
        ["Conf_Btn_LeerAvisos"] = "Mark notices as read",
        ["Conf_Btn_AnadirUbicacion"] = "Add location",
        ["Conf_Btn_Quitar"] = "Remove",
        ["Conf_Cargando"] = "Loading…",
        ["Conf_Error_Carga"] = "Could not load the panel: {0}",
        ["Conf_Error_Accion"] = "The operation failed: {0}",
        ["Conf_Vacio_Avisos"] = "No notices.",
        ["Conf_Vacio_Papel"] = "No pending paper QSLs.",
        ["Conf_Vacio_Incidencias"] = "No problems: all pending contacts are valid.",
        ["Conf_Campo_Usuario"] = "Username",
        ["Conf_Campo_Correo"] = "Email",
        ["Conf_Campo_Contrasena"] = "Password",
        ["Conf_Campo_ClaveApi"] = "API key",
        ["Conf_Campo_Indicativo"] = "Callsign",
        ["Conf_Campo_RutaTqsl"] = "TQSL path (empty = auto-detect)",
        ["Conf_Campo_Ubicacion"] = "TQSL station location",
        ["Conf_Campo_Plantilla"] = "TQSL arguments (advanced)",
        ["Conf_Campo_TiempoTqsl"] = "TQSL timeout (s)",
        ["Conf_Ubicaciones_Titulo"] = "Locations per callsign (multiple callsigns)",
        ["Conf_Credencial_Guardada"] = "Password saved (encrypted)",
        ["Conf_Credencial_Ausente"] = "No password saved",
        ["Conf_ClaveApi_Guardada"] = "API key saved (encrypted)",
        ["Conf_ClaveApi_Ausente"] = "No API key saved",
        ["Conf_Tqsl_Detectada"] = "TQSL detected",
        ["Conf_Tqsl_Ausente"] = "TQSL not found",
        ["Conf_Auto_Titulo"] = "Automation (off by default)",
        ["Conf_Auto_Modo"] = "Automatic sending",
        ["Conf_Auto_Modo_Desactivado"] = "Off",
        ["Conf_Auto_Modo_AlGuardar"] = "When a contact is saved (within 60 s)",
        ["Conf_Auto_Modo_Periodico"] = "Periodic",
        ["Conf_Auto_IntervaloEnvio"] = "Send interval (minutes, minimum 5)",
        ["Conf_Auto_Descarga"] = "Periodic download of confirmations",
        ["Conf_Auto_IntervaloDescarga"] = "Download interval (hours)",
        ["Conf_Auto_ServiciosEnvio"] = "Send automatically to",
        ["Conf_Auto_ServiciosDescarga"] = "Download automatically from",
        ["Conf_Auto_Avisar"] = "Notify about news",
        ["Conf_Papel_Titulo"] = "Paper QSL",
        ["Conf_Papel_PorEnviar"] = "To send",
        ["Conf_Papel_PorRecibir"] = "Sent, awaiting reply",
        ["Conf_Avisos_Titulo"] = "Automation notices",
        ["Conf_Vista_Titulo"] = "Send preview",
        ["Conf_Vista_Resumen"] = "{0} contact(s) would be sent; {1} already sent; {2} with problems.",
        ["Conf_Env_Resumen"] = "Sent: {0} · Rejected: {1} · Pending: {2}",
        ["Conf_Desc_Resumen"] = "Downloaded: {0} · Newly confirmed: {1} · Already confirmed: {2} · Ignored: {3} · Duplicates: {4}",
        ["Conf_Config_Guardada"] = "Settings saved.",
        ["Conf_Credencial_OK"] = "Password saved and encrypted.",
        ["Conf_Prueba_OK"] = "Configuration is complete.",
        ["Conf_Confirmar_Eliminar"] = "Delete the saved credentials for this service?",
        ["Conf_Confirmar_Enviar"] = "Send pending contacts to {0}?",
        ["Conf_Papel_Marcada"] = "Paper QSL updated.",
        ["Conf_Logbook_Filtro_Servicio"] = "Service",
        ["Conf_Logbook_Filtro_Estado"] = "Status",
        ["Conf_Logbook_Filtro_Todos"] = "All",
        ["Conf_Logbook_Filtro_Desde"] = "Last sent from",
        ["Conf_Logbook_Filtro_Hasta"] = "to",
        ["Conf_Logbook_Col_Estado"] = "Confirmations",
        ["Conf_Logbook_Vacio"] = "No contacts match the filter.",
        ["Conf_Logbook_Error"] = "Could not load the logbook.",
        ["Conf_Logbook_Cargando"] = "Loading contacts…",
        ["Conf_Motivo"] = "Reason",
        ["Conf_FechaEnvio"] = "Sent on",
        ["Conf_FechaConfirmacion"] = "Confirmed on",
        ["Conf_Esc_Titulo"] = "QSO confirmations",
        ["Conf_Esc_TabLogbookEstado"] = "Confirmations",
        ["Conf_Esc_Todos"] = "All",
        ["Conf_Esc_ColEstados"] = "Status by service",
        ["Conf_Esc_ColConfirmado"] = "Confirmed",
        ["Conf_Esc_Filtrar"] = "Filter",
        ["Conf_Esc_ExportadoEn"] = "Report saved: {0}",
        ["Conf_Esc_SinVentana"] = "Could not open the save dialog.",
        ["Conf_Esc_ConfirmarEnviar"] = "Press \"Send\" again to confirm sending to {0}.",
        ["Conf_Esc_ConfirmarEliminar"] = "Press \"Delete credentials\" again to confirm.",
        ["Conf_Esc_NivelInfo"] = "Info",
        ["Conf_Esc_NivelAviso"] = "Warning",
        ["Conf_Esc_NivelError"] = "Error",
        ["Conf_Esc_Indicativo"] = "Callsign",
        ["Conf_Esc_Ubicacion"] = "Location",
        ["Conf_Esc_UbicacionesAyuda"] = "One per line as CALLSIGN=Location",
        ["Conf_Esc_Ajustes"] = "Settings",
        ["Conf_Esc_Papel"] = "Paper QSL",
        ["Conf_Esc_Pendientes"] = "Pending",
        ["Conf_Esc_Recargar"] = "Reload",
        ["Conf_Esc_ModoDesactivado"] = "Off",
        ["Conf_Esc_ModoAlGuardar"] = "When a contact is saved (within 60 s)",
        ["Conf_Esc_ModoPeriodico"] = "Periodic",
        ["Conf_Esc_Seleccion"] = "Select a contact from the list",
    };

    private Dictionary<string, string> _actual;

    /// <summary>Instancia compartida por los ViewModels de confirmaciones y del logbook.</summary>
    public static TextosConfirmaciones Instancia { get; } = new();

    /// <summary>
    /// Crea el contenedor en español (idioma por defecto, Art. 1); el idioma elegido en la configuración se aplica con <see cref="EstablecerIdioma"/>.
    /// </summary>
    public TextosConfirmaciones()
    {
        _actual = _es;
    }

    /// <summary>Claves disponibles en español (la tabla de referencia).</summary>
    public static IReadOnlyCollection<string> ClavesEs => _es.Keys;

    /// <summary>Claves disponibles en inglés.</summary>
    public static IReadOnlyCollection<string> ClavesEn => _en.Keys;

    /// <summary>
    /// Devuelve el texto de una clave; si no existe, devuelve la propia clave (visible para detectarla).
    /// </summary>
    /// <param name="clave">Clave, por ejemplo <c>Conf_Btn_Enviar</c>.</param>
    /// <returns>Texto en el idioma actual.</returns>
    public string this[string clave] => _actual.TryGetValue(clave, out string? texto) ? texto : clave;

    /// <summary>
    /// Cambia el idioma y avisa a los enlaces para que se refresquen.
    /// </summary>
    /// <param name="codigoIdioma">Código de idioma ("es" o "en"); otro valor usa español.</param>
    public void EstablecerIdioma(string? codigoIdioma)
    {
        _actual = SeleccionarTabla(codigoIdioma);
        OnPropertyChanged("Item[]");
    }

    /// <summary>
    /// Devuelve un texto sustituyendo {0}, {1}... por los argumentos.
    /// </summary>
    /// <param name="clave">Clave del texto.</param>
    /// <param name="argumentos">Valores a insertar.</param>
    /// <returns>Texto formateado.</returns>
    public string Formatear(string clave, params object[] argumentos)
    {
        string plantilla = this[clave];
        for (int i = 0; i < argumentos.Length; i++)
        {
            plantilla = plantilla.Replace("{" + i.ToString(CultureInfo.InvariantCulture) + "}",
                Convert.ToString(argumentos[i], CultureInfo.CurrentCulture) ?? string.Empty,
                StringComparison.Ordinal);
        }

        return plantilla;
    }

    private static Dictionary<string, string> SeleccionarTabla(string? codigoIdioma)
    {
        return string.Equals(codigoIdioma, "en", StringComparison.OrdinalIgnoreCase) ? _en : _es;
    }
}
