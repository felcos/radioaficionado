namespace RadioAficionado.Dominio.ObjetosDeValor;

/// <summary>
/// Etiqueta corta y legible de una banda ("20m", "1.25m", "70cm") para informes y listados.
/// </summary>
public static class EtiquetaBanda
{
    /// <summary>
    /// Obtiene la etiqueta corta de una banda a partir del nombre del enumerado (Banda20m devuelve "20m", Banda1_25m devuelve "1.25m").
    /// </summary>
    /// <param name="banda">Banda a describir; null (frecuencia fuera de bandas) devuelve texto vacío.</param>
    /// <returns>Etiqueta corta o cadena vacía.</returns>
    public static string ObtenerEtiqueta(this BandaRadio? banda)
    {
        if (banda is null)
        {
            return string.Empty;
        }

        string nombre = banda.Value.ToString();
        string sinPrefijo = nombre.StartsWith("Banda", StringComparison.Ordinal) ? nombre["Banda".Length..] : nombre;
        return sinPrefijo.Replace('_', '.');
    }
}
