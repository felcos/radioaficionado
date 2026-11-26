using RadioAficionado.Compartido.Idiomas;

namespace RadioAficionado.Escritorio.ViewModels;

/// <summary>
/// Una opcion del selector de idioma de la configuracion: codigo y nombre en el propio idioma.
/// </summary>
/// <param name="Codigo">Codigo de idioma registrado (por ejemplo <c>es</c>, <c>en</c>).</param>
/// <param name="Nombre">Autoglotonimo (por ejemplo <c>English</c>).</param>
public sealed record OpcionIdioma(string Codigo, string Nombre)
{
    /// <summary>
    /// Construye las opciones desde el registro de idiomas: los visibles y, si hace falta, el idioma activo
    /// (por si se guardo uno aun sin revision humana).
    /// </summary>
    /// <param name="registro">Registro de idiomas.</param>
    /// <param name="activo">Codigo activo, que se incluye siempre que este registrado.</param>
    /// <returns>Lista de opciones, cada idioma en su propio idioma.</returns>
    public static IReadOnlyList<OpcionIdioma> Construir(RegistroIdiomas registro, string? activo)
    {
        ArgumentNullException.ThrowIfNull(registro);
        string codigoActivo = registro.Resolver(activo);
        return registro.Todos
            .Where(i => i.Visible || i.Codigo == codigoActivo)
            .Select(i => new OpcionIdioma(i.Codigo, i.Autoglotonimo))
            .ToList();
    }

    /// <summary>Texto que muestra el desplegable.</summary>
    /// <returns>El nombre en el propio idioma.</returns>
    public override string ToString()
    {
        return Nombre;
    }
}
