namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Paleta de datos de un tema: colores para series de graficos, rampa del waterfall y
/// ajustes de las teselas de mapa. Todos los colores son hexadecimales estrictos (#rrggbb).
/// </summary>
/// <param name="Series">Colores categoricos para graficos (siempre 8). Cada uno alcanza 3:1 contra los fondos del tema.</param>
/// <param name="Waterfall">Paradas de la rampa del waterfall, de senal baja a senal alta (entre 5 y 9, interpolacion lineal).</param>
/// <param name="FiltroTeselas">Valor de la propiedad CSS <c>filter</c> que se aplica a las teselas de mapa (constante del codigo, nunca importada).</param>
public sealed record PaletaDatos(
    IReadOnlyList<string> Series,
    IReadOnlyList<string> Waterfall,
    string FiltroTeselas)
{
    /// <summary>Numero de colores de serie que debe tener toda paleta.</summary>
    public const int NumeroDeSeries = 8;

    /// <summary>Numero minimo de paradas del waterfall.</summary>
    public const int MinimoParadasWaterfall = 5;

    /// <summary>Numero maximo de paradas del waterfall.</summary>
    public const int MaximoParadasWaterfall = 9;
}
