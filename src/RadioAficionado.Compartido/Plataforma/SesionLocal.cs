using System.Net.Http.Headers;

namespace RadioAficionado.Compartido.Plataforma;

/// <summary>
/// Credencial de sesion local automatica: el Servicio deja su valor en <c>sesion-local.token</c> (carpeta de datos del usuario) al arrancar y los clientes
/// locales que no son un navegador (el Escritorio, la herramienta de linea de comandos) la leen y la envian en <c>Authorization: Bearer</c>, de modo que
/// no piden credencial manual. Es el mismo mecanismo de credenciales locales con permisos que usan los programas externos.
/// </summary>
public static class SesionLocal
{
    /// <summary>Nombre del fichero con la credencial de sesion.</summary>
    public const string NombreFichero = "sesion-local.token";

    /// <summary>Lee la credencial de sesion del equipo.</summary>
    /// <param name="carpetaDatos">Carpeta de datos (nulo: la del usuario, o la de la variable <c>RADIOAFICIONADO_DATOS</c>).</param>
    /// <returns>La credencial, o nulo si no existe o no se puede leer.</returns>
    public static string? LeerCredencial(string? carpetaDatos = null)
    {
        string carpeta = carpetaDatos
            ?? Environment.GetEnvironmentVariable("RADIOAFICIONADO_DATOS")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");
        try
        {
            string ruta = Path.Combine(carpeta, NombreFichero);
            return File.Exists(ruta) ? File.ReadAllText(ruta).Trim() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Crea un cliente HTTP que envia la credencial de sesion local en todas las peticiones (si existe).</summary>
    /// <param name="tiempoLimite">Tiempo limite de las peticiones.</param>
    /// <param name="carpetaDatos">Carpeta de datos (nulo: la del usuario).</param>
    /// <returns>El cliente.</returns>
    public static HttpClient CrearCliente(TimeSpan tiempoLimite, string? carpetaDatos = null)
    {
        HttpClient cliente = new() { Timeout = tiempoLimite };
        string? credencial = LeerCredencial(carpetaDatos);
        if (!string.IsNullOrWhiteSpace(credencial))
        {
            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", credencial);
        }

        return cliente;
    }
}
