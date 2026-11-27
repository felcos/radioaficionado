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
            ProtegerAnilloEnReposo(constructor, configuracion);
        }

        servicios.AddSingleton<VerificadorAnilloClaves>();
        return servicios;
    }

    /// <summary>Clave de configuracion con el .pfx que cifra el anillo de claves en reposo (L8, revision 2026-11-27). Opcional.</summary>
    public const string ClaveCertificado = "DataProtection:CertificadoClaves";

    /// <summary>Clave de configuracion con la contrasena del .pfx (mejor por variable de entorno <c>DataProtection__CertificadoClavesContrasena</c>).</summary>
    public const string ClaveCertificadoContrasena = "DataProtection:CertificadoClavesContrasena";

    /// <summary>Clave de configuracion (bool) para cifrar el anillo con DPAPI en Windows.</summary>
    public const string ClaveDpapi = "DataProtection:ProtegerConDpapi";

    /// <summary>
    /// Cifra las claves del anillo en reposo si la configuracion lo pide: con un certificado (<see cref="ClaveCertificado"/>, multiplataforma) o con
    /// DPAPI en Windows (<see cref="ClaveDpapi"/>). Sin ninguno de los dos el anillo se guarda en claro (como hasta ahora). Las claves ya escritas en
    /// claro se siguen leyendo, asi que activarlo no rompe los tokens existentes; las nuevas claves salen cifradas.
    /// </summary>
    /// <param name="constructor">Constructor de Data Protection.</param>
    /// <param name="configuracion">Configuracion.</param>
    private static void ProtegerAnilloEnReposo(IDataProtectionBuilder constructor, IConfiguration configuracion)
    {
        string? rutaCertificado = configuracion[ClaveCertificado];
        if (!string.IsNullOrWhiteSpace(rutaCertificado))
        {
            System.Security.Cryptography.X509Certificates.X509Certificate2 certificado = System.Security.Cryptography.X509Certificates.X509CertificateLoader
                .LoadPkcs12FromFile(Path.GetFullPath(rutaCertificado), configuracion[ClaveCertificadoContrasena]);
            constructor.ProtectKeysWithCertificate(certificado);
            constructor.UnprotectKeysWithAnyCertificate(certificado);
            return;
        }

        if (OperatingSystem.IsWindows() && configuracion.GetValue<bool>(ClaveDpapi))
        {
            constructor.ProtectKeysWithDpapi();
        }
    }

    /// <summary>
    /// Crea la carpeta del anillo y restringe sus permisos (solo propietario en Linux y macOS). Solo cambia los permisos de una carpeta que ya existia
    /// si esta es DEDICADA (vacia o con solo ficheros de la Web): una ruta que apunta a una carpeta compartida (por ejemplo la raiz de la aplicacion)
    /// no se toca (L8, revision 2026-11-27).
    /// </summary>
    /// <param name="ruta">Ruta de la carpeta.</param>
    /// <returns>La carpeta.</returns>
    public static DirectoryInfo PrepararCarpeta(string ruta)
    {
        string completa = Path.GetFullPath(ruta);
        bool existia = Directory.Exists(completa);
        DirectoryInfo carpeta = Directory.CreateDirectory(completa);
        if (!OperatingSystem.IsWindows() && (!existia || EsCarpetaDedicada(carpeta)))
        {
            File.SetUnixFileMode(carpeta.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return carpeta;
    }

    /// <summary>True si la carpeta solo contiene ficheros propios de la Web (claves de Data Protection, ajustes y auditoria del panel).</summary>
    /// <param name="carpeta">Carpeta a examinar.</param>
    /// <returns>True si es dedicada.</returns>
    public static bool EsCarpetaDedicada(DirectoryInfo carpeta)
    {
        ArgumentNullException.ThrowIfNull(carpeta);
        foreach (FileSystemInfo entrada in carpeta.EnumerateFileSystemInfos())
        {
            bool propio = entrada is FileInfo
                && ((entrada.Name.StartsWith("key-", StringComparison.OrdinalIgnoreCase) && entrada.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                    || entrada.Name.StartsWith("ajustes-correo", StringComparison.OrdinalIgnoreCase)
                    || entrada.Name.StartsWith("auditoria-panel", StringComparison.OrdinalIgnoreCase));
            if (!propio)
            {
                return false;
            }
        }

        return true;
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
