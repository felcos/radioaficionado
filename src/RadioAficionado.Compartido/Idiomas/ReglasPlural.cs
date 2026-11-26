namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Reglas de plural por idioma (categorias CLDR simplificadas: <c>one</c> y <c>other</c>) y seleccion de la
/// forma correcta de un texto.
/// </summary>
public static class ReglasPlural
{
    /// <summary>
    /// Devuelve la categoria de plural de un numero en un idioma.
    /// </summary>
    /// <param name="codigoIdioma">Codigo de idioma (<c>es</c>, <c>en</c>, <c>pt</c>, <c>ca</c>, <c>gl</c>, <c>eu</c>).</param>
    /// <param name="cantidad">Cantidad (se usa el valor absoluto).</param>
    /// <returns><c>one</c> u <c>other</c>.</returns>
    public static string Categoria(string? codigoIdioma, double cantidad)
    {
        string idioma = (codigoIdioma ?? string.Empty).Trim().ToLowerInvariant();
        double valor = Math.Abs(cantidad);

        // Portugues: 0 y 1 son singular (CLDR); resto de idiomas registrados: solo el entero 1.
        if (idioma.StartsWith("pt", StringComparison.Ordinal))
        {
            return valor < 2 ? "one" : "other";
        }

        return valor == 1 ? "one" : "other";
    }

    /// <summary>
    /// Elige entre la forma singular y la plural de un texto segun el idioma.
    /// </summary>
    /// <param name="codigoIdioma">Idioma.</param>
    /// <param name="cantidad">Cantidad.</param>
    /// <param name="singular">Forma para <c>one</c>.</param>
    /// <param name="plural">Forma para <c>other</c>.</param>
    /// <returns>La forma correcta.</returns>
    public static string Elegir(string? codigoIdioma, double cantidad, string singular, string plural)
    {
        return Categoria(codigoIdioma, cantidad) == "one" ? singular : plural;
    }
}
