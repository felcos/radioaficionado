namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Opcion de un selector de tema: un tema del catalogo o la opcion "automatico" (sigue al sistema).
/// </summary>
/// <param name="Id">Identificador guardado en las preferencias.</param>
/// <param name="Nombre">Nombre visible (espanol).</param>
/// <param name="Descripcion">Texto de ayuda de la opcion (Art. 12).</param>
public sealed record OpcionTema(string Id, string Nombre, string Descripcion)
{
    /// <summary>Texto que muestran los selectores (el nombre).</summary>
    /// <returns>El nombre visible.</returns>
    public override string ToString() => Nombre;

    /// <summary>
    /// Construye la lista de opciones de un selector: "automatico" primero y despues los temas del catalogo.
    /// </summary>
    /// <returns>Opciones en orden de presentacion.</returns>
    public static IReadOnlyList<OpcionTema> Construir()
    {
        List<OpcionTema> opciones = new()
        {
            new OpcionTema(
                CatalogoTemas.IdAutomatico,
                "Automático (sigue al sistema)",
                "Usa el tema claro u oscuro del sistema y cambia solo con él; si el sistema pide alto contraste, se aplica un tema de contraste.")
        };

        foreach (DefinicionTema tema in CatalogoTemas.Todos.Concat(RegistroTemasPropios.Todos))
        {
            opciones.Add(new OpcionTema(tema.Id, tema.Nombre, tema.Descripcion));
        }

        return opciones;
    }
}
