using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Options;

namespace RadioAficionado.Web.Servicios.Movil;

/// <summary>Resultado de comprobar el anillo de claves de Data Protection.</summary>
/// <param name="Persistente">true si las claves sobreviven a un reinicio (almacen en disco).</param>
/// <param name="Ruta">Ruta del almacen (vacia si no es de ficheros).</param>
/// <param name="ClavesActivas">Numero de claves no revocadas ni caducadas.</param>
/// <param name="Aviso">Texto de aviso si el anillo no es persistente.</param>
public sealed record EstadoAnilloClaves(bool Persistente, string Ruta, int ClavesActivas, string? Aviso);

/// <summary>
/// Persistencia y verificacion del anillo de claves de Data Protection de la Web. Los tokens del movil y el identificador de push
/// dependen de el: si se pierde al reiniciar, todos los telefonos quedan sin sesion. La ruta es configurable
/// (<c>DataProtection:RutaClaves</c> o la variable de entorno <c>DataProtection__RutaClaves</c>), debe estar fuera del repositorio y
/// se crea con permisos restringidos (700 en Linux).
/// </summary>
public static class ConfiguracionDataProtectionWeb
{
    /// <summary>Nombre de aplicacion del anillo (igual en todos los procesos de la Web).</summary>
    public const string NombreAplicacion = "RadioAficionado.Web";

    /// <summary>Clave de configuracion con la ruta del anillo.</summary>
    public const string ClaveRuta = "DataProtection:RutaClaves";

    /// <summary>Registra Data Protection con el nombre de aplicacion y, si hay ruta configurada, el almacen en disco.</summary>
    /// <param name="servicios">Servicios.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <returns>Los servicios.</returns>
    public static IServiceCollection AgregarDataProtectionWeb(this IServiceCollection servicios, IConfiguration configuracion)
    {
        IDataProtectionBuilder constructor = servicios.AddDataProtection().SetApplicationName(NombreAplicacion);
        string? ruta = configuracion[ClaveRuta];
        if (!string.IsNullOrWhiteSpace(ruta))
        {
            DirectoryInfo carpeta = PrepararCarpeta(ruta);
            constructor.PersistKeysToFileSystem(carpeta);
        }

        servicios.AddSingleton<VerificadorAnilloClaves>();
        return servicios;
    }

    /// <summary>Crea la carpeta del anillo y restringe sus permisos (solo propietario en Linux y macOS).</summary>
    /// <param name="ruta">Ruta de la carpeta.</param>
    /// <returns>La carpeta.</returns>
    public static DirectoryInfo PrepararCarpeta(string ruta)
    {
        DirectoryInfo carpeta = Directory.CreateDirectory(Path.GetFullPath(ruta));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(carpeta.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return carpeta;
    }
}

/// <summary>Comprueba si el anillo de claves es persistente y cuantas claves activas tiene.</summary>
public sealed class VerificadorAnilloClaves(IKeyManager gestor, IOptions<KeyManagementOptions> opciones, ILogger<VerificadorAnilloClaves> logger)
{
    /// <summary>Evalua el estado del anillo (crea una clave si aun no hay ninguna, como haria el primer uso).</summary>
    /// <returns>Estado del anillo.</returns>
    public EstadoAnilloClaves Comprobar()
    {
        IXmlRepository? repositorio = opciones.Value.XmlRepository;
        string ruta = repositorio is FileSystemXmlRepository fs ? fs.Directory.FullName : string.Empty;
        bool persistente = repositorio is FileSystemXmlRepository;
        int activas = gestor.GetAllKeys().Count(k => !k.IsRevoked && k.ExpirationDate > DateTimeOffset.UtcNow);
        string? aviso = persistente
            ? null
            : "El anillo de claves de Data Protection no es persistente: los tokens de los moviles se invalidaran al reiniciar. Configure DataProtection:RutaClaves.";
        return new EstadoAnilloClaves(persistente, ruta, activas, aviso);
    }

    /// <summary>Escribe el resultado en el registro (aviso si no es persistente). Nunca registra material de claves.</summary>
    public void Registrar()
    {
        EstadoAnilloClaves estado = Comprobar();
        if (estado.Persistente)
        {
            logger.LogInformation("Anillo de claves de Data Protection persistente en {Ruta} ({Activas} claves activas)", estado.Ruta, estado.ClavesActivas);
        }
        else
        {
            logger.LogWarning("{Aviso}", estado.Aviso);
        }
    }
}
