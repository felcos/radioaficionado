namespace RadioAficionado.Web.Resources;

/// <summary>
/// Marcador del recurso de textos de temas de la Web publica (es y en), en un fichero propio para no mezclarlo con otros recursos.
/// </summary>
public sealed class RecursoTemasWeb
{
}

/// <summary>
/// Claves del recurso. Un test comprueba que coinciden con las de los dos ficheros de recursos y que espanol e ingles tienen las mismas
/// claves y los mismos marcadores.
/// </summary>
public static class ClavesTemasWeb
{
    /// <summary>Todas las claves del recurso.</summary>
    public static readonly IReadOnlyList<string> Todas = new[]
    {
        "Tem_AvisosLicencias",
        "Tem_Comp_Cargando",
        "Tem_Comp_ErrorMensaje",
        "Tem_Comp_ErrorTitulo",
        "Tem_Comp_Reintentar",
        "Tem_Comp_VacioMensaje",
        "Tem_Comp_VacioTitulo",
        "Tem_Comp_VistaPreviaConfirmar",
        "Tem_Comp_VistaPreviaDeshacer",
        "Tem_Comp_VistaPreviaEtiqueta",
        "Tem_Comp_VistaPreviaMensaje"
    };
}
