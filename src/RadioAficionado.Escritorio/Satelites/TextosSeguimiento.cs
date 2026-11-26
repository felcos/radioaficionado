using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RadioAficionado.Escritorio.Satelites;

/// <summary>
/// Textos localizados (es/en) del seguimiento de satelites en Escritorio (PRP satelites-doppler-rotor, Fase 7). Mismo patron que
/// <c>TextosRig</c> y <c>TextosConfirmaciones</c>. En AXAML: <c>{Binding Textos[Seg_Seguir]}</c>. Cualquier idioma distinto de "en" usa
/// espanol.
/// </summary>
public sealed class TextosSeguimiento : ObservableObject
{
    private static readonly Dictionary<string, string> _es = new(StringComparer.Ordinal)
    {
        ["Seg_Titulo"] = "SEGUIMIENTO AUTOMÁTICO",
        ["Seg_Ayuda"] = "El Servicio de esta estación sintoniza el radio con Doppler y apunta el rotor. Elige un satélite, pulsa «Seguir» y se usa el próximo paso. El seguimiento nunca activa el PTT. Los ajustes y el rotor se configuran en la pantalla de seguimiento del Servicio.",
        ["Seg_Vacio"] = "Todavía no hay seguimiento. Elige un satélite de la lista, comprueba que tu ubicación está configurada y pulsa «Seguir». Con «Solo mostrar» no se envía nada al radio ni al rotor.",
        ["Seg_Seguir"] = "Seguir",
        ["Seg_Pausar"] = "Pausar",
        ["Seg_Reanudar"] = "Reanudar",
        ["Seg_Terminar"] = "Terminar",
        ["Seg_Emergencia"] = "PARADA DE EMERGENCIA",
        ["Seg_SoloMostrar"] = "Solo mostrar",
        ["Seg_Simulacion"] = "Simular el paso",
        ["Seg_Estado"] = "Estado",
        ["Seg_Azimut"] = "Azimut",
        ["Seg_Elevacion"] = "Elevación",
        ["Seg_Distancia"] = "Distancia",
        ["Seg_Doppler"] = "Doppler bajada",
        ["Seg_Bajada"] = "Bajada",
        ["Seg_Subida"] = "Subida",
        ["Seg_Rotor"] = "Rotor",
        ["Seg_Radio"] = "Radio",
        ["Seg_Restante"] = "Restante",
        ["Seg_ParaInicio"] = "Inicio en",
        ["Seg_Calculando"] = "Calculando los pasos de {0}...",
        ["Seg_Pasos"] = "{0} paso(s) en las próximas 24 h para tu estación",
        ["Seg_SinUbicacion"] = "Falta la ubicación de tu estación: configúrala (cuadrícula o coordenadas) en Configuración. No se usa ninguna ubicación de ejemplo.",
        ["Seg_SinServicio"] = "El Servicio local no responde: inícialo y vuelve a intentarlo.",
        ["Seg_SinSatelite"] = "Elige primero un satélite de la lista.",
        ["Seg_Iniciado"] = "Seguimiento iniciado.",
        ["Seg_EmergenciaHecha"] = "Parada de emergencia ejecutada: rotor detenido y transmisión liberada.",
        ["Seg_Error"] = "No se pudo completar: {0}",
        ["Seg_Estado_inactivo"] = "Inactivo",
        ["Seg_Estado_preparando"] = "Preparando",
        ["Seg_Estado_siguiendo"] = "Siguiendo",
        ["Seg_Estado_pausado"] = "En pausa",
        ["Seg_Estado_emergencia"] = "PARADA DE EMERGENCIA",
        ["Seg_Estado_finalizado"] = "Paso terminado",
        ["Seg_Equipo_nousado"] = "No usado",
        ["Seg_Equipo_correcto"] = "Correcto",
        ["Seg_Equipo_fallo"] = "Fallo",
        ["Seg_Equipo_solomostrar"] = "Solo mostrar",
        ["Seg_Equipo_nodisponible"] = "No disponible",
        ["Seg_Err_seguimiento_en_curso"] = "Ya hay un seguimiento en curso.",
        ["Seg_Err_modo_demo"] = "El modo demo está activo.",
        ["Seg_Err_sin_ubicacion"] = "Falta la ubicación de la estación.",
        ["Seg_Err_sin_elementos_orbitales"] = "No hay elementos orbitales de este satélite.",
        ["Seg_Err_elementos_caducados"] = "Los elementos orbitales tienen más de 30 días: confírmalo en la pantalla de seguimiento del Servicio.",
        ["Seg_Err_rotor_sin_limites"] = "El rotor está activado pero sus límites no están confirmados.",
        ["Seg_Err_paso_imposible"] = "Este paso no se puede hacer sin salir de los límites del rotor.",
        ["Seg_Err_paso_no_encontrado"] = "No se encontró un paso.",
        ["Seg_Err_sin_seguimiento_activo"] = "No hay ningún seguimiento activo.",
        ["Seg_Err_sin_pausa"] = "El seguimiento no está en pausa.",
        ["Seg_Err_no_disponible"] = "El Servicio local no responde.",
        ["Seg_Err_otro"] = "Error inesperado."
    };

    private static readonly Dictionary<string, string> _en = new(StringComparer.Ordinal)
    {
        ["Seg_Titulo"] = "AUTOMATIC TRACKING",
        ["Seg_Ayuda"] = "This station's Service tunes the radio with Doppler and points the rotor. Pick a satellite, press \"Follow\" and the next pass is used. Tracking never keys the PTT. Settings and the rotor are configured on the Service's tracking page.",
        ["Seg_Vacio"] = "There is no tracking yet. Pick a satellite from the list, make sure your location is configured and press \"Follow\". With \"Display only\" nothing is sent to the radio or the rotor.",
        ["Seg_Seguir"] = "Follow",
        ["Seg_Pausar"] = "Pause",
        ["Seg_Reanudar"] = "Resume",
        ["Seg_Terminar"] = "Finish",
        ["Seg_Emergencia"] = "EMERGENCY STOP",
        ["Seg_SoloMostrar"] = "Display only",
        ["Seg_Simulacion"] = "Simulate the pass",
        ["Seg_Estado"] = "State",
        ["Seg_Azimut"] = "Azimuth",
        ["Seg_Elevacion"] = "Elevation",
        ["Seg_Distancia"] = "Range",
        ["Seg_Doppler"] = "Downlink Doppler",
        ["Seg_Bajada"] = "Downlink",
        ["Seg_Subida"] = "Uplink",
        ["Seg_Rotor"] = "Rotor",
        ["Seg_Radio"] = "Radio",
        ["Seg_Restante"] = "Left",
        ["Seg_ParaInicio"] = "Starts in",
        ["Seg_Calculando"] = "Calculating the passes of {0}...",
        ["Seg_Pasos"] = "{0} pass(es) in the next 24 h for your station",
        ["Seg_SinUbicacion"] = "Your station location is missing: set it (grid square or coordinates) in Settings. No sample location is used.",
        ["Seg_SinServicio"] = "The local Service does not respond: start it and try again.",
        ["Seg_SinSatelite"] = "Pick a satellite from the list first.",
        ["Seg_Iniciado"] = "Tracking started.",
        ["Seg_EmergenciaHecha"] = "Emergency stop done: rotor stopped and transmission released.",
        ["Seg_Error"] = "Could not complete: {0}",
        ["Seg_Estado_inactivo"] = "Idle",
        ["Seg_Estado_preparando"] = "Preparing",
        ["Seg_Estado_siguiendo"] = "Tracking",
        ["Seg_Estado_pausado"] = "Paused",
        ["Seg_Estado_emergencia"] = "EMERGENCY STOP",
        ["Seg_Estado_finalizado"] = "Pass finished",
        ["Seg_Equipo_nousado"] = "Not used",
        ["Seg_Equipo_correcto"] = "OK",
        ["Seg_Equipo_fallo"] = "Failed",
        ["Seg_Equipo_solomostrar"] = "Display only",
        ["Seg_Equipo_nodisponible"] = "Unavailable",
        ["Seg_Err_seguimiento_en_curso"] = "A tracking session is already in progress.",
        ["Seg_Err_modo_demo"] = "Demo mode is active.",
        ["Seg_Err_sin_ubicacion"] = "The station location is missing.",
        ["Seg_Err_sin_elementos_orbitales"] = "There are no orbital elements for this satellite.",
        ["Seg_Err_elementos_caducados"] = "The orbital elements are over 30 days old: confirm it on the Service's tracking page.",
        ["Seg_Err_rotor_sin_limites"] = "The rotor is enabled but its limits are not confirmed.",
        ["Seg_Err_paso_imposible"] = "This pass cannot be done without leaving the rotor limits.",
        ["Seg_Err_paso_no_encontrado"] = "No pass was found.",
        ["Seg_Err_sin_seguimiento_activo"] = "There is no active tracking.",
        ["Seg_Err_sin_pausa"] = "Tracking is not paused.",
        ["Seg_Err_no_disponible"] = "The local Service does not respond.",
        ["Seg_Err_otro"] = "Unexpected error."
    };

    private Dictionary<string, string> _actual = _es;

    /// <summary>Instancia compartida.</summary>
    public static TextosSeguimiento Instancia { get; } = new();

    /// <summary>Claves en espanol (tabla de referencia).</summary>
    public static IReadOnlyCollection<string> ClavesEs => _es.Keys;

    /// <summary>Claves en ingles.</summary>
    public static IReadOnlyCollection<string> ClavesEn => _en.Keys;

    /// <summary>Texto de una clave; si no existe, la propia clave (visible para detectarla).</summary>
    /// <param name="clave">Clave, por ejemplo <c>Seg_Seguir</c>.</param>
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

    /// <summary>Texto de un codigo de error de la API (o el texto generico).</summary>
    /// <param name="codigo">Codigo devuelto por el Servicio.</param>
    /// <returns>Texto localizado.</returns>
    public string TextoDeError(string? codigo)
    {
        string clave = "Seg_Err_" + codigo;
        return _actual.ContainsKey(clave) ? _actual[clave] : this["Seg_Err_otro"];
    }
}
