using System.Globalization;
using RadioAficionado.Compartido.Idiomas;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Web.Servicios.Idiomas;

/// <summary>
/// Etiquetas de radio (bandas) en el idioma de la petición. Solo para mostrar: las claves y filtros siguen usando el nombre corto.
/// </summary>
public static class EtiquetasRadioWeb
{
    /// <summary>Nombre de la banda en el idioma de la interfaz actual ("40 metros" o "40 meters").</summary>
    /// <param name="banda">Banda, o null si la frecuencia no pertenece a ninguna.</param>
    /// <returns>Nombre localizado o null si no hay banda.</returns>
    public static string? Banda(BandaRadio? banda)
        => banda.HasValue ? NombresRadio.Banda(banda.Value.ToString(), CultureInfo.CurrentUICulture.Name) : null;

    /// <summary>Nombre de la banda en el idioma de la interfaz actual.</summary>
    /// <param name="banda">Banda.</param>
    /// <returns>Nombre localizado.</returns>
    public static string Banda(BandaRadio banda)
        => NombresRadio.Banda(banda.ToString(), CultureInfo.CurrentUICulture.Name);
}
