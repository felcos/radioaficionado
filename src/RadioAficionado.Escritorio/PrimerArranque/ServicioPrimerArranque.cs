namespace RadioAficionado.Escritorio.PrimerArranque;

/// <summary>
/// Decide si hay que mostrar el asistente de primer arranque y recuerda que ya se completo (o se omitio),
/// con un fichero marcador en la carpeta de datos del usuario. Repetible desde Ajustes borrando el marcador.
/// </summary>
/// <param name="carpetaDatos">Carpeta de datos del usuario donde vive el marcador.</param>
public sealed class ServicioPrimerArranque(string carpetaDatos)
{
    /// <summary>Nombre del fichero marcador.</summary>
    public const string NombreMarcador = "primer-arranque.completado";

    private readonly string _ruta = Path.Combine(carpetaDatos, NombreMarcador);

    /// <summary>Indica si el asistente debe mostrarse (aun no se completo ni se omitio).</summary>
    /// <returns>Verdadero si no existe el marcador.</returns>
    public bool DebeMostrarse() => !File.Exists(_ruta);

    /// <summary>Guarda el marcador. Un fallo de escritura no impide arrancar: el asistente volvera a mostrarse.</summary>
    public void MarcarCompletado()
    {
        try
        {
            Directory.CreateDirectory(carpetaDatos);
            File.WriteAllText(_ruta, DateTimeOffset.UtcNow.ToString("O"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Degradacion elegante (Art. 19): se volvera a preguntar en el siguiente arranque.
        }
    }

    /// <summary>Borra el marcador para repetir el asistente (opcion de Ajustes).</summary>
    public void Reiniciar()
    {
        try
        {
            File.Delete(_ruta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sin marcador que borrar o sin permisos: nada que hacer.
        }
    }
}
