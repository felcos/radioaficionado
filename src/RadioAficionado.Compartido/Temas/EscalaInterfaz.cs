namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Calcula el factor de escala de la interfaz a partir del tamano de texto elegido por el usuario (100 a 200 %) y del tamano propio del tema
/// (el tema proyector aumenta el texto un 25 %). Una unica regla para Escritorio y Movil; la web la aplica con el tamano de la raiz y el CSS del tema.
/// El tamano elegido por el usuario manda sobre el del tema cuando es mayor que el 100 %: nunca se multiplican (200 % con proyector es 200 %, no 250 %).
/// </summary>
public static class EscalaInterfaz
{
    /// <summary>Factor maximo que se aplica (200 %).</summary>
    public const double FactorMaximo = 2.0;

    /// <summary>
    /// Factor de escala efectivo.
    /// </summary>
    /// <param name="tamanoTextoPorcentaje">Tamano de texto elegido (se limita a 100 a 200).</param>
    /// <param name="escalaTema">Escala propia del tema (1 = normal).</param>
    /// <returns>Factor entre 1 y 2.</returns>
    public static double Factor(int tamanoTextoPorcentaje, double escalaTema)
    {
        double usuario = Math.Clamp(tamanoTextoPorcentaje, PreferenciasApariencia.TamanoTextoMinimo, PreferenciasApariencia.TamanoTextoMaximo) / 100.0;
        double tema = double.IsNaN(escalaTema) || escalaTema < 1.0 ? 1.0 : escalaTema;
        return Math.Min(FactorMaximo, Math.Max(usuario, tema));
    }
}
