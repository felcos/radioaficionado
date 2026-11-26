using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RadioAficionado.Escritorio.Rig;

/// <summary>
/// Textos localizados (es/en) del panel de radio de Escritorio cuando actua como cliente del Servicio (PRP control-rig-hamlib, Fase 6).
/// </summary>
/// <remarks>
/// Mismo patron que <c>TextosConfirmaciones</c>: Escritorio no tiene sistema de recursos, asi que este contenedor da i18n es/en a los
/// textos nuevos. En AXAML: <c>{Binding PanelRig.Textos[Rig_Perfil]}</c>. Cualquier idioma distinto de "en" usa espanol.
/// </remarks>
public sealed class TextosRig : ObservableObject
{
    /// <summary>Direccion de la pantalla de radio del Servicio, que se muestra en los textos de ayuda.</summary>
    public const string DireccionPantallaRadio = "http://localhost:5200/es/Operacion/Radio";

    private static readonly Dictionary<string, string> _es = new(StringComparer.Ordinal)
    {
        ["Rig_Titulo"] = "RADIO",
        ["Rig_Perfil"] = "Perfil de radio:",
        ["Rig_Ayuda"] = "El radio lo controla el Servicio de esta estación. Aquí solo eliges qué perfil usar; el modelo, el puerto y el PTT se configuran en la pantalla de radio del Servicio: {0}",
        ["Rig_Vacio_Perfiles"] = "Todavía no hay perfiles de radio. Crea uno en la pantalla de radio del Servicio ({0}) y pulsa Recargar.",
        ["Rig_Cargando"] = "Cargando perfiles…",
        ["Rig_Conectando"] = "Conectando…",
        ["Rig_Conectado"] = "Conectado: {0}",
        ["Rig_Desconectado"] = "Desconectado",
        ["Rig_Desconectando"] = "Desconectando…",
        ["Rig_ModoRespaldo"] = "MODO RESPALDO (control directo del Servicio)",
        ["Rig_SinPerfil"] = "Elige un perfil de radio en la lista.",
        ["Rig_Pendiente"] = "El perfil está pendiente de aprobación en el PC de casa y no se puede usar todavía.",
        ["Rig_Etiqueta_Pendiente"] = "pendiente de aprobar",
        ["Rig_ConfirmarTransmitiendo"] = "El radio está transmitiendo. Pulsa CONECTAR de nuevo para confirmar el cambio de perfil.",
        ["Rig_Error_Servicio"] = "No se pudo hablar con el Servicio: {0}",
        ["Rig_Error_Carga"] = "No se pudieron cargar los perfiles: {0}",
        ["Rig_Error_Accion"] = "La operación falló: {0}",
        ["Rig_Btn_Recargar"] = "Recargar",
        ["Rig_Servicio_Ok"] = "Servicio local disponible.",
        ["Rig_Servicio_Iniciado"] = "Servicio local iniciado.",
        ["Rig_Servicio_NoEncontrado"] = "No se encontró RadioAficionado.Servicio junto a esta aplicación. Inícialo a mano (ejecuta RadioAficionado.Servicio.exe, o «dotnet run --project src/RadioAficionado.Servicio») y pulsa Recargar. Se espera en {0}.",
        ["Rig_Servicio_NoArranca"] = "Se inició el Servicio pero no respondió en {0} s en {1}. Revisa su registro (carpeta logs del Servicio) y que ningún otro programa use el puerto.",
        ["Rig_Servicio_ErrorLanzar"] = "No se pudo iniciar el Servicio: {0}. Inícialo a mano y pulsa Recargar. Se espera en {1}.",
        ["Rig_Sintonizar_SinRadio"] = "Sintonizar: {0} — {1} (no hay radio conectado)",
        ["Rig_Sintonizar_Hecho"] = "Sintonizado: {0} — {1}",
        ["Rig_Sintonizar_Error"] = "No se pudo sintonizar {0}: {1}"
    };

    private static readonly Dictionary<string, string> _en = new(StringComparer.Ordinal)
    {
        ["Rig_Titulo"] = "RADIO",
        ["Rig_Perfil"] = "Radio profile:",
        ["Rig_Ayuda"] = "The radio is controlled by this station's Service. Here you only choose which profile to use; model, port and PTT are set on the Service's radio page: {0}",
        ["Rig_Vacio_Perfiles"] = "There are no radio profiles yet. Create one on the Service's radio page ({0}) and press Reload.",
        ["Rig_Cargando"] = "Loading profiles…",
        ["Rig_Conectando"] = "Connecting…",
        ["Rig_Conectado"] = "Connected: {0}",
        ["Rig_Desconectado"] = "Disconnected",
        ["Rig_Desconectando"] = "Disconnecting…",
        ["Rig_ModoRespaldo"] = "FALLBACK MODE (direct control by the Service)",
        ["Rig_SinPerfil"] = "Choose a radio profile from the list.",
        ["Rig_Pendiente"] = "The profile is awaiting approval on the home PC and cannot be used yet.",
        ["Rig_Etiqueta_Pendiente"] = "awaiting approval",
        ["Rig_ConfirmarTransmitiendo"] = "The radio is transmitting. Press CONNECT again to confirm the profile change.",
        ["Rig_Error_Servicio"] = "Could not talk to the Service: {0}",
        ["Rig_Error_Carga"] = "Could not load the profiles: {0}",
        ["Rig_Error_Accion"] = "The operation failed: {0}",
        ["Rig_Btn_Recargar"] = "Reload",
        ["Rig_Servicio_Ok"] = "Local Service available.",
        ["Rig_Servicio_Iniciado"] = "Local Service started.",
        ["Rig_Servicio_NoEncontrado"] = "RadioAficionado.Servicio was not found next to this application. Start it by hand (run RadioAficionado.Servicio.exe, or \"dotnet run --project src/RadioAficionado.Servicio\") and press Reload. It is expected at {0}.",
        ["Rig_Servicio_NoArranca"] = "The Service was started but did not answer within {0} s at {1}. Check its log (the Service's logs folder) and that no other program uses the port.",
        ["Rig_Servicio_ErrorLanzar"] = "The Service could not be started: {0}. Start it by hand and press Reload. It is expected at {1}.",
        ["Rig_Sintonizar_SinRadio"] = "Tune: {0} — {1} (no radio connected)",
        ["Rig_Sintonizar_Hecho"] = "Tuned: {0} — {1}",
        ["Rig_Sintonizar_Error"] = "Could not tune {0}: {1}"
    };

    private Dictionary<string, string> _actual = _es;

    /// <summary>Instancia compartida por el panel de radio, el localizador y el DX Cluster.</summary>
    public static TextosRig Instancia { get; } = new();

    /// <summary>Claves en espanol (tabla de referencia).</summary>
    public static IReadOnlyCollection<string> ClavesEs => _es.Keys;

    /// <summary>Claves en ingles.</summary>
    public static IReadOnlyCollection<string> ClavesEn => _en.Keys;

    /// <summary>Texto de una clave; si no existe, la propia clave (visible para detectarla).</summary>
    /// <param name="clave">Clave, por ejemplo <c>Rig_Perfil</c>.</param>
    /// <returns>Texto en el idioma actual.</returns>
    public string this[string clave] => _actual.TryGetValue(clave, out string? texto) ? texto : clave;

    /// <summary>Cambia el idioma y avisa a los enlaces.</summary>
    /// <param name="codigoIdioma">"es" o "en"; otro valor usa espanol.</param>
    public void EstablecerIdioma(string? codigoIdioma)
    {
        _actual = string.Equals(codigoIdioma, "en", StringComparison.OrdinalIgnoreCase) ? _en : _es;
        OnPropertyChanged("Item[]");
    }

    /// <summary>Devuelve un texto sustituyendo {0}, {1}... por los argumentos.</summary>
    /// <param name="clave">Clave.</param>
    /// <param name="argumentos">Valores.</param>
    /// <returns>Texto formateado.</returns>
    public string Formatear(string clave, params object[] argumentos)
    {
        string plantilla = this[clave];
        for (int i = 0; i < argumentos.Length; i++)
        {
            plantilla = plantilla.Replace("{" + i.ToString(CultureInfo.InvariantCulture) + "}",
                Convert.ToString(argumentos[i], CultureInfo.CurrentCulture) ?? string.Empty, StringComparison.Ordinal);
        }

        return plantilla;
    }
}
