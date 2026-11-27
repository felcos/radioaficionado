namespace RadioAficionado.Web.Resources;

/// <summary>
/// Marcador del recurso de textos de la demostracion y de la vista de operacion de la Web (<c>RecursoDemoWeb.es.resx</c> y
/// <c>RecursoDemoWeb.en.resx</c>), en un fichero propio para no mezclarlo con <c>RecursoWeb</c>.
/// </summary>
public sealed class RecursoDemoWeb
{
}

/// <summary>
/// Claves de la vista de operacion que se entregan al JavaScript.
/// </summary>
public static class ClavesDemoWebScript
{
    /// <summary>Claves que usa <c>operacionDemo.js</c>.</summary>
    public static readonly IReadOnlyList<string> Todas = new[]
    {
        "Demo_Op_Cargando",
        "Demo_Op_ErrorCarga",
        "Demo_Op_Reintentar",
        "Demo_Op_SinSenales",
        "Demo_Op_Interferencia",
        "Demo_Op_Pausar",
        "Demo_Op_Reanudar",
        "Demo_Op_EnPausa",
        "Demo_Op_Recepcion",
        "Demo_Op_WaterfallResumen"
    };
}
