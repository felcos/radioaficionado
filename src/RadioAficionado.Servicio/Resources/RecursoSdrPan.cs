namespace RadioAficionado.Servicio.Resources;

/// <summary>
/// Marcador del recurso de textos del panadapter del SDR (RecursoSdrPan.es.resx y RecursoSdrPan.en.resx), en un fichero propio. Lo usan las vistas con IStringLocalizer de este tipo.
/// </summary>
public sealed class RecursoSdrPan
{
}

/// <summary>Claves de los textos de este recurso que se entregan al JavaScript. Un test comprueba que coinciden con las de los dos recursos.</summary>
public static class ClavesSdrPan
{
    /// <summary>Todas las claves del recurso.</summary>
    public static readonly IReadOnlyList<string> Todas = new[]
    {
        "SdrPan_Acercar",
        "SdrPan_Alejar",
        "SdrPan_Alt",
        "SdrPan_Ayuda",
        "SdrPan_Barra",
        "SdrPan_Centrar",
        "SdrPan_Cursor",
        "SdrPan_Filtro",
        "SdrPan_Marca_Memoria",
        "SdrPan_Paso",
        "SdrPan_Picos",
        "SdrPan_Piso",
        "SdrPan_Reiniciar",
        "SdrPan_SinCursor",
        "SdrPan_Sintonizado",
        "SdrPan_Techo",
        "SdrPan_Vista"
    };
}
