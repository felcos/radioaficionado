namespace RadioAficionado.Infraestructura.Tests.Rig.Dobles;

/// <summary>
/// Acceso a las capturas reales de Hamlib 4.6.1 guardadas como fixtures (rigctl -l y rigctl -m N -u).
/// </summary>
public static class CapturasHamlib
{
    /// <summary>Salida completa de <c>rigctl -l</c> de Hamlib 4.6.1 (304 modelos).</summary>
    public static string ListadoModelos => Leer("rigctl-l-4.6.1.txt");

    /// <summary>Cabecera y lineas utiles de <c>rigctl -m N -u</c> para un modelo capturado.</summary>
    /// <param name="idHamlib">Modelo (1, 1036, 2029, 2036, 2037, 3073 o 3085).</param>
    /// <returns>Texto de la captura.</returns>
    public static string Capacidades(int idHamlib) => Leer($"caps-{idHamlib}.txt");

    private static string Leer(string nombre)
    {
        string ruta = Path.Combine(AppContext.BaseDirectory, "Rig", "Fixtures", nombre);
        return File.ReadAllText(ruta);
    }
}
