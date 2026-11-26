namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Definicion completa de un tema: tokens semanticos, paleta de datos y pares de contraste declarados.
/// Un tema es solo datos: ningun valor contiene codigo ni CSS libre.
/// </summary>
/// <param name="Id">Identificador estable (kebab-case) usado en preferencias, cookies y atributos HTML.</param>
/// <param name="ClaveNombre">Clave i18n del nombre visible.</param>
/// <param name="Nombre">Nombre visible por defecto (espanol).</param>
/// <param name="Descripcion">Texto de ayuda breve del tema (Art. 12).</param>
/// <param name="Esquema">Esquema claro u oscuro.</param>
/// <param name="AltoContraste">Si es de alto contraste (exige AAA 7:1).</param>
/// <param name="Suave">Si es un tema suave para los ojos (sin blanco ni negro puros, saturacion contenida).</param>
/// <param name="Daltonismo">Si es un tema para daltonismo (par correcto/error por luminosidad).</param>
/// <param name="Version">Version del tema; sube cuando cambian sus valores.</param>
/// <param name="Tokens">Valor hexadecimal de cada token de <see cref="NombresToken.Todos"/>.</param>
/// <param name="Datos">Paleta de datos del tema.</param>
/// <param name="EscalaTexto">Factor de tamano de texto propio del tema (1 = normal; el tema proyector usa 1,25).</param>
/// <param name="Propio">Si es un tema importado por el usuario (no forma parte del catalogo base).</param>
public sealed record DefinicionTema(
    string Id,
    string ClaveNombre,
    string Nombre,
    string Descripcion,
    EsquemaColor Esquema,
    bool AltoContraste,
    bool Suave,
    bool Daltonismo,
    int Version,
    IReadOnlyDictionary<string, string> Tokens,
    PaletaDatos Datos,
    double EscalaTexto = 1.0,
    bool Propio = false)
{
    /// <summary>
    /// Pares texto/fondo, estado/superficie, borde/fondo y acento/fondo cuyo contraste es obligatorio.
    /// </summary>
    public IReadOnlyList<ParContraste> Pares => GeneradorDePares.Para(AltoContraste);

    /// <summary>
    /// Devuelve el valor de un token o, si falta o no es un color valido, el del tema por defecto
    /// (nunca queda un texto ilegible).
    /// </summary>
    /// <param name="token">Nombre del token.</param>
    /// <returns>Color hexadecimal.</returns>
    public string Valor(string token)
    {
        if (Tokens.TryGetValue(token, out string? valor) && ValidadorColor.EsHexadecimalEstricto(valor))
        {
            return valor;
        }

        return CatalogoTemas.TemaPorDefecto.Tokens[token];
    }
}
