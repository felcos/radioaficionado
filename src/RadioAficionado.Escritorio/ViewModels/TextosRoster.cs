using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Textos localizados (es/en) del panel de roster de Escritorio, con las mismas claves <c>Int_*</c> que los recursos del Servicio web.
/// Se usa en AXAML como <c>{Binding Textos[Int_Col_Indicativo]}</c>. Español por defecto; cualquier valor distinto de "en" usa español.
/// </summary>
public sealed class TextosRoster : ObservableObject
{
    private static readonly Dictionary<string, string> _es = new(StringComparer.Ordinal)
    {
        ["Nav_Roster"] = "Roster",
        ["Titulo_Roster"] = "Lista de llamadas (roster)",
        ["Int_Roster_Ayuda_Titulo"] = "Cómo funciona el roster",
        ["Int_Roster_Ayuda_Texto"] = "Muestra en vivo las estaciones decodificadas con lo que aportan a tu logbook: entidad nueva, cuadrícula nueva, banda nueva o ya trabajada. Cada etiqueta lleva icono y texto además del color. Pulsa «Responder» para preparar la respuesta a una estación.",
        ["Int_Roster_Vacio"] = "Todavía no hay decodificaciones. Para empezar, activa un modo digital en Operación.",
        ["Int_Roster_SinFiltro"] = "Ninguna estación cumple los filtros actuales.",
        ["Int_Roster_SinLocalizador"] = "Define tu localizador en la configuración de la estación para ver distancia y rumbo.",
        ["Int_Roster_SoloTrabajado"] = "Aún no hay datos de confirmación: solo se distingue entre trabajado y no trabajado.",
        ["Int_Roster_Total"] = "Estaciones: {0} de {1}",
        ["Int_Filtro_SoloCq"] = "Solo CQ",
        ["Int_Filtro_SoloNecesarias"] = "Solo necesarias",
        ["Int_Btn_Limpiar"] = "Limpiar",
        ["Int_Btn_Responder"] = "Responder",
        ["Int_Btn_Recargar"] = "Recargar",
        ["Int_Cargando"] = "Cargando…",
        ["Int_Reintentar"] = "Reintentar",
        ["Int_ErrorCarga"] = "No se pudo cargar: {0}",
        ["Int_Responder_Local"] = "Respuesta preparada para {0}.",
        ["Int_Responder_Error"] = "No se pudo responder: {0}",
        ["Int_Col_Indicativo"] = "Indicativo",
        ["Int_Col_Entidad"] = "Entidad",
        ["Int_Col_Cuadricula"] = "Cuadrícula",
        ["Int_Col_Distancia"] = "Distancia / rumbo",
        ["Int_Col_Senal"] = "SNR",
        ["Int_Col_BandaModo"] = "Banda / modo",
        ["Int_Col_Edad"] = "Edad",
        ["Int_Col_Necesidades"] = "Necesidades",
        ["Int_Col_Acciones"] = "Acciones",
        ["Int_Edad_Seg"] = "{0} s",
        ["Int_Edad_Min"] = "{0} min",
        ["Int_Km"] = "{0} km",
        ["Int_Cat_EntidadNueva"] = "Entidad nueva",
        ["Int_Cat_EntidadNuevaEnBanda"] = "Entidad nueva en banda",
        ["Int_Cat_EntidadNuevaEnModo"] = "Entidad nueva en modo",
        ["Int_Cat_ZonaCqNueva"] = "Zona CQ nueva",
        ["Int_Cat_CuadriculaNueva"] = "Cuadrícula nueva",
        ["Int_Cat_CuadriculaNuevaEnBanda"] = "Cuadrícula nueva en banda",
        ["Int_Cat_ContinenteNuevo"] = "Continente nuevo",
        ["Int_Cat_YaTrabajado"] = "Ya trabajado",
        ["Int_Cat_YaConfirmado"] = "Ya confirmado",
        ["Int_Cat_EntidadDesconocida"] = "Entidad desconocida",
        ["Int_Cat_ZonaNoSegura"] = "Zona no segura",
        ["Int_Cat_Resaltada"] = "Resaltada por otra aplicación",
        ["Int_Cq_Cq"] = "CQ",
        ["Int_Cq_Dx"] = "CQ DX",
        ["Int_Cq_Pota"] = "CQ POTA",
        ["Int_Cq_Sota"] = "CQ SOTA",
        ["Int_Cq_Test"] = "CQ TEST",
        ["Int_Cq_Region"] = "CQ {0}",
    };

    private static readonly Dictionary<string, string> _en = new(StringComparer.Ordinal)
    {
        ["Nav_Roster"] = "Roster",
        ["Titulo_Roster"] = "Call roster",
        ["Int_Roster_Ayuda_Titulo"] = "How the roster works",
        ["Int_Roster_Ayuda_Texto"] = "Shows decoded stations live with what each one adds to your logbook: new entity, new grid, new band or already worked. Every tag has an icon and text as well as colour. Press \"Reply\" to prepare the answer to a station.",
        ["Int_Roster_Vacio"] = "No decodes yet. To start, enable a digital mode in Operation.",
        ["Int_Roster_SinFiltro"] = "No station matches the current filters.",
        ["Int_Roster_SinLocalizador"] = "Set your grid locator in the station settings to see distance and bearing.",
        ["Int_Roster_SoloTrabajado"] = "There is no confirmation data yet: only worked and not worked can be told apart.",
        ["Int_Roster_Total"] = "Stations: {0} of {1}",
        ["Int_Filtro_SoloCq"] = "CQ only",
        ["Int_Filtro_SoloNecesarias"] = "Needed only",
        ["Int_Btn_Limpiar"] = "Clear",
        ["Int_Btn_Responder"] = "Reply",
        ["Int_Btn_Recargar"] = "Reload",
        ["Int_Cargando"] = "Loading…",
        ["Int_Reintentar"] = "Retry",
        ["Int_ErrorCarga"] = "Could not load: {0}",
        ["Int_Responder_Local"] = "Reply prepared for {0}.",
        ["Int_Responder_Error"] = "Could not reply: {0}",
        ["Int_Col_Indicativo"] = "Callsign",
        ["Int_Col_Entidad"] = "Entity",
        ["Int_Col_Cuadricula"] = "Grid",
        ["Int_Col_Distancia"] = "Distance / bearing",
        ["Int_Col_Senal"] = "SNR",
        ["Int_Col_BandaModo"] = "Band / mode",
        ["Int_Col_Edad"] = "Age",
        ["Int_Col_Necesidades"] = "Needs",
        ["Int_Col_Acciones"] = "Actions",
        ["Int_Edad_Seg"] = "{0} s",
        ["Int_Edad_Min"] = "{0} min",
        ["Int_Km"] = "{0} km",
        ["Int_Cat_EntidadNueva"] = "New entity",
        ["Int_Cat_EntidadNuevaEnBanda"] = "New entity on band",
        ["Int_Cat_EntidadNuevaEnModo"] = "New entity on mode",
        ["Int_Cat_ZonaCqNueva"] = "New CQ zone",
        ["Int_Cat_CuadriculaNueva"] = "New grid",
        ["Int_Cat_CuadriculaNuevaEnBanda"] = "New grid on band",
        ["Int_Cat_ContinenteNuevo"] = "New continent",
        ["Int_Cat_YaTrabajado"] = "Already worked",
        ["Int_Cat_YaConfirmado"] = "Already confirmed",
        ["Int_Cat_EntidadDesconocida"] = "Unknown entity",
        ["Int_Cat_ZonaNoSegura"] = "Zone not certain",
        ["Int_Cat_Resaltada"] = "Highlighted by another application",
        ["Int_Cq_Cq"] = "CQ",
        ["Int_Cq_Dx"] = "CQ DX",
        ["Int_Cq_Pota"] = "CQ POTA",
        ["Int_Cq_Sota"] = "CQ SOTA",
        ["Int_Cq_Test"] = "CQ TEST",
        ["Int_Cq_Region"] = "CQ {0}",
    };

    private Dictionary<string, string> _actual = _es;

    /// <summary>Instancia compartida por el panel.</summary>
    public static TextosRoster Instancia { get; } = new();

    /// <summary>Claves en español (tabla de referencia).</summary>
    public static IReadOnlyCollection<string> ClavesEs => _es.Keys;

    /// <summary>Claves en inglés.</summary>
    public static IReadOnlyCollection<string> ClavesEn => _en.Keys;

    /// <summary>Texto de una clave; si no existe devuelve la propia clave (visible para detectarla).</summary>
    /// <param name="clave">Clave, por ejemplo <c>Int_Col_Indicativo</c>.</param>
    public string this[string clave] => _actual.TryGetValue(clave, out string? texto) ? texto : clave;

    /// <summary>Cambia el idioma y avisa a los enlaces.</summary>
    /// <param name="codigoIdioma">"es" o "en"; otro valor usa español.</param>
    public void EstablecerIdioma(string? codigoIdioma)
    {
        _actual = string.Equals(codigoIdioma, "en", StringComparison.OrdinalIgnoreCase) ? _en : _es;
        OnPropertyChanged("Item[]");
    }

    /// <summary>Texto con {0}, {1}... sustituidos.</summary>
    /// <param name="clave">Clave del texto.</param>
    /// <param name="argumentos">Valores a insertar.</param>
    public string Formatear(string clave, params object[] argumentos)
    {
        string plantilla = this[clave];
        for (int i = 0; i < argumentos.Length; i++)
        {
            plantilla = plantilla.Replace("{" + i.ToString(CultureInfo.InvariantCulture) + "}", Convert.ToString(argumentos[i], CultureInfo.CurrentCulture) ?? string.Empty, StringComparison.Ordinal);
        }

        return plantilla;
    }
}
