namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Genera la lista de pares de contraste declarados de un tema (fuente unica para tests y
/// para la validacion de temas importados).
/// </summary>
public static class GeneradorDePares
{
    /// <summary>Razon minima WCAG AA para texto normal.</summary>
    public const double MinimoAa = 4.5;

    /// <summary>Razon minima WCAG AAA para texto normal (alto contraste).</summary>
    public const double MinimoAaa = 7.0;

    /// <summary>Razon minima para texto grande, bordes de controles y foco.</summary>
    public const double MinimoComponentes = 3.0;

    /// <summary>
    /// Construye los pares declarados.
    /// </summary>
    /// <param name="altoContraste">Si es true los pares de texto exigen 7:1 (AAA).</param>
    /// <returns>Lista de pares.</returns>
    public static IReadOnlyList<ParContraste> Para(bool altoContraste)
    {
        double texto = altoContraste ? MinimoAaa : MinimoAa;
        List<ParContraste> pares = new();

        foreach (string fondo in new[] { NombresToken.Fondo, NombresToken.FondoElevado, NombresToken.FondoHundido, NombresToken.FondoHover })
        {
            pares.Add(new ParContraste(NombresToken.Texto, fondo, texto));
        }

        foreach (string fondo in new[] { NombresToken.Fondo, NombresToken.FondoElevado, NombresToken.FondoHundido })
        {
            pares.Add(new ParContraste(NombresToken.TextoTenue, fondo, texto));
        }

        foreach (string fondo in new[] { NombresToken.Fondo, NombresToken.FondoElevado })
        {
            pares.Add(new ParContraste(NombresToken.Acento, fondo, texto));
            pares.Add(new ParContraste(NombresToken.AcentoHover, fondo, texto));
            pares.Add(new ParContraste(NombresToken.Borde, fondo, MinimoComponentes));
            pares.Add(new ParContraste(NombresToken.Foco, fondo, MinimoComponentes));
        }

        pares.Add(new ParContraste(NombresToken.SobreAcento, NombresToken.Acento, texto));
        pares.Add(new ParContraste(NombresToken.SobreAcento, NombresToken.AcentoHover, texto));

        foreach (string estado in NombresToken.Estados)
        {
            pares.Add(new ParContraste(estado, NombresToken.Fondo, texto));
            pares.Add(new ParContraste(estado, NombresToken.FondoElevado, texto));
            pares.Add(new ParContraste(estado + "-texto", estado + "-fondo", texto));
            pares.Add(new ParContraste("sobre-" + estado, estado, texto));
        }

        return pares;
    }
}
