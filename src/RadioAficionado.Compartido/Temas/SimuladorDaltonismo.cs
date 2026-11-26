using System.Globalization;
using System.Text;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Simulador de daltonismo para comprobar paletas sobre la pantalla actual: protanopia, deuteranopia y tritanopia.
/// Las matrices son las de Machado, Oliveira y Fernandes (2009) con severidad maxima, aplicadas en RGB lineal
/// (el espacio por defecto de <c>feColorMatrix</c>). Un unico origen genera el SVG de filtros que usan la web
/// (<c>filter: url(#ra-sim-...)</c>); el navegador no lleva copias de las matrices.
/// </summary>
public static class SimuladorDaltonismo
{
    /// <summary>Identificador de la simulacion de protanopia (sin rojo).</summary>
    public const string Protanopia = "protanopia";

    /// <summary>Identificador de la simulacion de deuteranopia (sin verde).</summary>
    public const string Deuteranopia = "deuteranopia";

    /// <summary>Identificador de la simulacion de tritanopia (sin azul).</summary>
    public const string Tritanopia = "tritanopia";

    private static readonly IReadOnlyDictionary<string, double[]> _matrices = new Dictionary<string, double[]>(StringComparer.Ordinal)
    {
        [Protanopia] = [0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998],
        [Deuteranopia] = [0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881],
        [Tritanopia] = [1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900]
    };

    /// <summary>Identificadores de las simulaciones disponibles.</summary>
    public static IReadOnlyList<string> Ids { get; } = new[] { Protanopia, Deuteranopia, Tritanopia };

    /// <summary>
    /// Indica si el identificador es una simulacion conocida.
    /// </summary>
    /// <param name="id">Identificador.</param>
    /// <returns>true si existe.</returns>
    public static bool EsValido(string? id) => id is not null && _matrices.ContainsKey(id);

    /// <summary>
    /// Matriz 3x3 (por filas) de una simulacion.
    /// </summary>
    /// <param name="id">Identificador valido.</param>
    /// <returns>Nueve coeficientes.</returns>
    /// <exception cref="ArgumentException">Si el identificador no existe.</exception>
    public static IReadOnlyList<double> Matriz(string id)
    {
        if (!_matrices.TryGetValue(id, out double[]? matriz))
        {
            throw new ArgumentException($"Simulacion desconocida: '{id}'.", nameof(id));
        }

        return matriz;
    }

    /// <summary>
    /// Simula como ve un color una persona con la deficiencia indicada (para pruebas y para el informe).
    /// </summary>
    /// <param name="colorHex">Color <c>#rrggbb</c>.</param>
    /// <param name="id">Simulacion.</param>
    /// <returns>Color simulado <c>#rrggbb</c>.</returns>
    public static string Simular(string colorHex, string id)
    {
        IReadOnlyList<double> m = Matriz(id);
        (int r, int g, int b) = CalculadorContraste.ObtenerComponentes(colorHex);
        double[] lineal = { ALineal(r), ALineal(g), ALineal(b) };
        int[] salida = new int[3];
        for (int fila = 0; fila < 3; fila++)
        {
            double valor = (m[fila * 3] * lineal[0]) + (m[(fila * 3) + 1] * lineal[1]) + (m[(fila * 3) + 2] * lineal[2]);
            salida[fila] = ASrgb(Math.Clamp(valor, 0, 1));
        }

        return string.Create(CultureInfo.InvariantCulture, $"#{salida[0]:x2}{salida[1]:x2}{salida[2]:x2}");
    }

    /// <summary>
    /// Genera el elemento SVG (oculto) con un filtro por simulacion, identificados como <c>ra-sim-{id}</c>.
    /// </summary>
    /// <returns>Texto SVG.</returns>
    public static string GenerarSvgFiltros()
    {
        StringBuilder svg = new();
        svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"0\" height=\"0\" style=\"position:absolute\" aria-hidden=\"true\" focusable=\"false\"><defs>");
        foreach (string id in Ids)
        {
            IReadOnlyList<double> m = Matriz(id);
            string valores = string.Join(' ', m.Take(3).Select(Formato)) + " 0 0 "
                + string.Join(' ', m.Skip(3).Take(3).Select(Formato)) + " 0 0 "
                + string.Join(' ', m.Skip(6).Take(3).Select(Formato)) + " 0 0 0 0 0 1 0";
            svg.Append("<filter id=\"ra-sim-").Append(id).Append("\"><feColorMatrix type=\"matrix\" values=\"").Append(valores).Append("\"/></filter>");
        }

        svg.Append("</defs></svg>");
        return svg.ToString();
    }

    private static string Formato(double valor) => valor.ToString("0.######", CultureInfo.InvariantCulture);

    private static double ALineal(int canal)
    {
        double c = canal / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static int ASrgb(double lineal)
    {
        double c = lineal <= 0.0031308 ? lineal * 12.92 : (1.055 * Math.Pow(lineal, 1 / 2.4)) - 0.055;
        return (int)Math.Round(Math.Clamp(c, 0, 1) * 255);
    }
}
