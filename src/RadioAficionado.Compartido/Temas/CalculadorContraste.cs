using System.Globalization;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Calculos de color segun WCAG 2.x: luminancia relativa y razon de contraste, mas utilidades
/// de saturacion para los temas suaves. Sin dependencias de interfaz.
/// </summary>
public static class CalculadorContraste
{
    /// <summary>
    /// Convierte un color <c>#rrggbb</c> a sus componentes 0-255.
    /// </summary>
    /// <param name="color">Color hexadecimal estricto.</param>
    /// <returns>Componentes rojo, verde y azul.</returns>
    /// <exception cref="ArgumentException">Si el color no es hexadecimal estricto.</exception>
    public static (int Rojo, int Verde, int Azul) ObtenerComponentes(string color)
    {
        if (!ValidadorColor.EsHexadecimalEstricto(color))
        {
            throw new ArgumentException($"Color no valido (se espera #rrggbb): '{color}'.", nameof(color));
        }

        int rojo = int.Parse(color.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int verde = int.Parse(color.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int azul = int.Parse(color.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (rojo, verde, azul);
    }

    /// <summary>
    /// Luminancia relativa WCAG 2.x (0 = negro, 1 = blanco).
    /// </summary>
    /// <param name="color">Color hexadecimal estricto.</param>
    /// <returns>Luminancia relativa.</returns>
    public static double LuminanciaRelativa(string color)
    {
        (int rojo, int verde, int azul) = ObtenerComponentes(color);
        return (0.2126 * Linealizar(rojo)) + (0.7152 * Linealizar(verde)) + (0.0722 * Linealizar(azul));
    }

    /// <summary>
    /// Razon de contraste WCAG 2.x entre dos colores (entre 1 y 21), independiente del orden.
    /// </summary>
    /// <param name="colorA">Primer color.</param>
    /// <param name="colorB">Segundo color.</param>
    /// <returns>Razon de contraste.</returns>
    public static double Razon(string colorA, string colorB)
    {
        double luminanciaA = LuminanciaRelativa(colorA);
        double luminanciaB = LuminanciaRelativa(colorB);
        double mayor = Math.Max(luminanciaA, luminanciaB);
        double menor = Math.Min(luminanciaA, luminanciaB);
        return (mayor + 0.05) / (menor + 0.05);
    }

    /// <summary>
    /// Saturacion en el modelo HSV (croma / maximo), entre 0 y 1. Es la definicion que usan los
    /// editores de imagen y la que fija el limite de los temas suaves (35 %).
    /// </summary>
    /// <param name="color">Color hexadecimal estricto.</param>
    /// <returns>Saturacion entre 0 y 1.</returns>
    public static double SaturacionHsv(string color)
    {
        (int rojo, int verde, int azul) = ObtenerComponentes(color);
        int maximo = Math.Max(rojo, Math.Max(verde, azul));
        int minimo = Math.Min(rojo, Math.Min(verde, azul));
        return maximo == 0 ? 0.0 : (maximo - minimo) / (double)maximo;
    }

    /// <summary>
    /// Indica si el color es blanco (#ffffff) o negro (#000000) puro.
    /// </summary>
    /// <param name="color">Color hexadecimal estricto.</param>
    /// <returns>true si es blanco o negro puro.</returns>
    public static bool EsBlancoONegroPuro(string color)
    {
        (int rojo, int verde, int azul) = ObtenerComponentes(color);
        return (rojo == 255 && verde == 255 && azul == 255) || (rojo == 0 && verde == 0 && azul == 0);
    }

    private static double Linealizar(int componente)
    {
        double valor = componente / 255.0;
        return valor <= 0.03928 ? valor / 12.92 : Math.Pow((valor + 0.055) / 1.055, 2.4);
    }
}
