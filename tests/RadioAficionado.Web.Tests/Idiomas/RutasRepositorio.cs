namespace RadioAficionado.Web.Tests.Idiomas;

/// <summary>
/// Localiza la raiz del repositorio (donde esta <c>RadioAficionado.slnx</c>) para leer vistas, scripts y recursos.
/// </summary>
public static class RutasRepositorio
{
    /// <summary>Raiz del repositorio.</summary>
    public static string Raiz { get; } = Buscar();

    /// <summary>
    /// Combina una ruta relativa al repositorio.
    /// </summary>
    /// <param name="partes">Partes de la ruta.</param>
    /// <returns>Ruta absoluta.</returns>
    public static string De(params string[] partes)
    {
        return Path.Combine(new[] { Raiz }.Concat(partes).ToArray());
    }

    private static string Buscar()
    {
        DirectoryInfo? actual = new(AppContext.BaseDirectory);
        while (actual is not null)
        {
            if (File.Exists(Path.Combine(actual.FullName, "RadioAficionado.slnx")))
            {
                return actual.FullName;
            }

            actual = actual.Parent;
        }

        throw new DirectoryNotFoundException("No se encontro la raiz del repositorio (RadioAficionado.slnx).");
    }
}
