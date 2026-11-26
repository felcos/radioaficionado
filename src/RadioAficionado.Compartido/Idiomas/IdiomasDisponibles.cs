namespace RadioAficionado.Compartido.Idiomas;

/// <summary>
/// Registro de idiomas de la plataforma. Espanol es el idioma por defecto y de referencia; el ingles es
/// obligatorio y completo. Portugues, catalan, gallego y euskera estan registrados pero ocultos hasta su
/// revision humana (<c>PENDIENTES.md</c>): sus ficheros de textos caen al espanol.
/// </summary>
public static class IdiomasDisponibles
{
    /// <summary>Codigo del idioma por defecto y de respaldo.</summary>
    public const string CodigoPorDefecto = "es";

    /// <summary>Prefijo de las claves de recurso que se entregan a los scripts.</summary>
    public const string PrefijoJs = "js.";

    /// <summary>Nombre de la cookie de idioma de la Web (formato estandar de ASP.NET: <c>c=es|uic=es</c>).</summary>
    public const string NombreCookie = ".AspNetCore.Culture";

    /// <summary>Registro vigente de idiomas.</summary>
    public static RegistroIdiomas Registro { get; } = new RegistroIdiomas(
        new[]
        {
            new DefinicionIdioma("es", "Español", Visible: true),
            new DefinicionIdioma("en", "English", Visible: true),
            new DefinicionIdioma("pt", "Português", Visible: false),
            new DefinicionIdioma("ca", "Català", Visible: false),
            new DefinicionIdioma("gl", "Galego", Visible: false),
            new DefinicionIdioma("eu", "Euskara", Visible: false)
        },
        CodigoPorDefecto);
}
