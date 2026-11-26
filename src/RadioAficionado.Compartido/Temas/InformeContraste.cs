using System.Globalization;
using System.Text;

namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Genera el informe de contraste por tema (Markdown): para cada tema, cada par declarado con su razon medida,
/// la razon minima exigida y si se cumple. Lo genera la bateria de pruebas y se anexa al diagnostico de accesibilidad.
/// </summary>
public static class InformeContraste
{
    /// <summary>
    /// Construye el informe de todos los temas base (y de los propios que haya registrados).
    /// </summary>
    /// <returns>Texto Markdown.</returns>
    public static string Generar()
    {
        return Generar(CatalogoTemas.Todos.Concat(RegistroTemasPropios.Todos).ToList());
    }

    /// <summary>
    /// Construye el informe de una lista de temas.
    /// </summary>
    /// <param name="temas">Temas a informar.</param>
    /// <returns>Texto Markdown.</returns>
    public static string Generar(IReadOnlyList<DefinicionTema> temas)
    {
        ArgumentNullException.ThrowIfNull(temas);
        StringBuilder md = new();
        md.AppendLine("# Informe de contraste por tema");
        md.AppendLine();
        md.AppendLine("Generado por la bateria de pruebas a partir de `CatalogoTemas` (razon WCAG 2.x de cada par declarado).");
        md.AppendLine();
        md.AppendLine("| Tema | Esquema | Exigencia texto | Pares | Cumplen | Peor par | Peor razon |");
        md.AppendLine("|---|---|---|---|---|---|---|");

        foreach (DefinicionTema tema in temas)
        {
            List<(ParContraste Par, double Razon)> medidas = Medir(tema);
            int cumplen = medidas.Count(m => m.Razon >= m.Par.RazonMinima);
            (ParContraste Par, double Razon) peor = medidas.OrderBy(m => m.Razon - m.Par.RazonMinima).First();
            md.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"| {tema.Nombre} (`{tema.Id}`) | {(tema.Esquema == EsquemaColor.Oscuro ? "oscuro" : "claro")} | {(tema.AltoContraste ? "AAA 7:1" : "AA 4.5:1")} | {medidas.Count} | {cumplen} | {peor.Par.PrimerPlano}/{peor.Par.Fondo} | {peor.Razon:0.00}:1 |"));
        }

        foreach (DefinicionTema tema in temas)
        {
            md.AppendLine();
            md.AppendLine($"## {tema.Nombre} (`{tema.Id}`)");
            md.AppendLine();
            md.AppendLine("| Par | Razon | Minimo | Resultado |");
            md.AppendLine("|---|---|---|---|");
            foreach ((ParContraste par, double razon) in Medir(tema))
            {
                md.AppendLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"| {par.PrimerPlano} sobre {par.Fondo} | {razon:0.00}:1 | {par.RazonMinima:0.0}:1 | {(razon >= par.RazonMinima ? "cumple" : "NO CUMPLE")} |"));
            }
        }

        return md.ToString();
    }

    /// <summary>
    /// Mide todos los pares declarados de un tema.
    /// </summary>
    /// <param name="tema">Tema.</param>
    /// <returns>Cada par con su razon medida.</returns>
    public static List<(ParContraste Par, double Razon)> Medir(DefinicionTema tema)
    {
        ArgumentNullException.ThrowIfNull(tema);
        return tema.Pares
            .Select(p => (p, CalculadorContraste.Razon(tema.Valor(p.PrimerPlano), tema.Valor(p.Fondo))))
            .ToList();
    }
}
