namespace RadioAficionado.Compartido.Plataforma;

/// <summary>
/// Raiz de la carpeta de datos del usuario para los componentes que no reciben la ruta por configuracion
/// (copias de seguridad, configuracion JSON, cache de TLE, bloqueo de automatizacion...). Por defecto es
/// <c>%APPDATA%/RadioAficionado</c>; el Servicio la redirige al arrancar si hay modo portable, puntero o variable de entorno
/// (<see cref="Establecer"/>). Sin redireccion el comportamiento es el de siempre.
/// </summary>
public static class RaizDatos
{
    private static string? _redirigida;

    /// <summary>Carpeta de datos vigente.</summary>
    /// <returns>La carpeta redirigida o, si no hay, <c>%APPDATA%/RadioAficionado</c>.</returns>
    public static string Obtener() =>
        _redirigida ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

    /// <summary>Redirige la carpeta de datos (llamar una sola vez, al arrancar, antes de crear los servicios).</summary>
    /// <param name="carpeta">Carpeta nueva; nulo o vacio vuelve a la predeterminada.</param>
    public static void Establecer(string? carpeta)
    {
        _redirigida = string.IsNullOrWhiteSpace(carpeta) ? null : Path.GetFullPath(carpeta);
    }
}
