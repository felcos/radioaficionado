namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Resultado de construir el diccionario de un idioma para los scripts.
/// </summary>
/// <param name="Cultura">Codigo de idioma efectivo.</param>
/// <param name="Json">JSON serializado por el framework.</param>
/// <param name="Version">Version para el ETag.</param>
public sealed record DiccionarioConstruido(string Cultura, string Json, string Version);
