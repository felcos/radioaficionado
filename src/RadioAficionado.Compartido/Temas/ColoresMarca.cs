namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Colores de identidad de la marca ETER (marino, dorado y crema) adaptados a cada tema. Se emiten como variables
/// <c>--marca-*</c> (no forman parte de los tokens semanticos del catalogo). En los temas de alto contraste y en la sala
/// nocturna no se aplica la marca: se usan los tokens del propio tema para no perder los ratios AAA ni la vision nocturna.
/// </summary>
public static class ColoresMarca
{
    /// <summary>Azul marino de la marca.</summary>
    public const string Marino = "#0e1f35";

    /// <summary>Marino algo mas claro (superficie elevada sobre el marino).</summary>
    public const string MarinoElevado = "#162b48";

    /// <summary>Dorado de la marca.</summary>
    public const string Dorado = "#e3a92b";

    /// <summary>Dorado claro para estados de foco y hover sobre marino.</summary>
    public const string DoradoClaro = "#f0c25e";

    /// <summary>Crema de la marca.</summary>
    public const string Crema = "#f5e6c4";

    /// <summary>Crema atenuada para texto secundario sobre marino.</summary>
    public const string CremaTenue = "#c9b98f";

    /// <summary>Borde sutil sobre marino.</summary>
    public const string BordeMarino = "#2c4466";

    /// <summary>
    /// Nombres de las variables de marca, en el orden en que se emiten.
    /// </summary>
    public static IReadOnlyList<string> Nombres { get; } =
        ["fondo", "fondo-elevado", "texto", "texto-tenue", "acento", "acento-hover", "borde"];

    /// <summary>
    /// Indica si el tema usa los colores de marca fijos (true) o se apoya en sus propios tokens (false).
    /// </summary>
    /// <param name="tema">Tema a evaluar.</param>
    /// <returns>true si aplica la marca marino y dorado.</returns>
    public static bool UsaMarca(DefinicionTema tema)
    {
        ArgumentNullException.ThrowIfNull(tema);
        return !tema.AltoContraste && !string.Equals(tema.Id, CatalogoTemas.IdSalaNocturna, StringComparison.Ordinal);
    }

    /// <summary>
    /// Devuelve los siete colores de marca del tema (fondo, fondo elevado, texto, texto tenue, acento, acento hover, borde).
    /// </summary>
    /// <param name="tema">Tema del que se derivan.</param>
    /// <returns>Colores hexadecimales en el orden de <see cref="Nombres"/>.</returns>
    public static IReadOnlyList<string> Para(DefinicionTema tema)
    {
        ArgumentNullException.ThrowIfNull(tema);
        if (UsaMarca(tema))
        {
            return [Marino, MarinoElevado, Crema, CremaTenue, Dorado, DoradoClaro, BordeMarino];
        }

        return
        [
            tema.Valor(NombresToken.FondoElevado), tema.Valor(NombresToken.Fondo), tema.Valor(NombresToken.Texto),
            tema.Valor(NombresToken.TextoTenue), tema.Valor(NombresToken.Acento), tema.Valor(NombresToken.AcentoHover),
            tema.Valor(NombresToken.Borde)
        ];
    }
}
