namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Un idioma registrado en la plataforma.
/// </summary>
/// <param name="Codigo">Codigo de cultura en minusculas (por ejemplo <c>es</c>, <c>en</c>, <c>pt</c>).</param>
/// <param name="Autoglotonimo">Nombre del idioma escrito en el propio idioma (se muestra asi en el selector).</param>
/// <param name="Visible">Si aparece en el selector. Los idiomas sin revision humana (pt, ca, gl, eu) quedan ocultos.</param>
/// <param name="Direccion">Direccion del texto: <c>ltr</c> (por defecto) o <c>rtl</c>.</param>
public sealed record DefinicionIdioma(string Codigo, string Autoglotonimo, bool Visible, string Direccion = "ltr");
