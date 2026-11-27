using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using RadioAficionado.Compartido.Seguridad;

namespace RadioAficionado.Web.Servicios.Admin;

/// <summary>
/// Ajustes de correo guardados desde el panel de administracion. Se serializan a JSON y el JSON completo se cifra con
/// Data Protection antes de escribirse a disco: el fichero nunca contiene la contrasena en claro.
/// </summary>
public sealed class AjustesCorreoGuardados
{
    /// <summary>Servidor SMTP.</summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>Puerto SMTP (1-65535).</summary>
    public int Puerto { get; set; } = 587;

    /// <summary>Usuario de autenticacion (opcional).</summary>
    public string? Usuario { get; set; }

    /// <summary>Contrasena (opcional). Nunca se muestra en el panel.</summary>
    public string? Contrasena { get; set; }

    /// <summary>Usar SSL/StartTLS.</summary>
    public bool UsarSsl { get; set; } = true;

    /// <summary>Direccion del remitente.</summary>
    public string Remitente { get; set; } = string.Empty;

    /// <summary>Nombre visible del remitente.</summary>
    public string NombreRemitente { get; set; } = "RadioAficionado";

    /// <summary>URL publica base para los enlaces de los correos (opcional).</summary>
    public string? UrlBase { get; set; }
}

/// <summary>Almacen de los ajustes de correo del panel (fichero cifrado, sin base de datos).</summary>
public interface IAlmacenAjustesCorreo
{
    /// <summary>Ruta completa del fichero de ajustes.</summary>
    string RutaFichero { get; }

    /// <summary>Indica si el fichero existe pero no se pudo descifrar (por ejemplo, anillo de claves perdido).</summary>
    bool Ilegible { get; }

    /// <summary>Lee los ajustes guardados.</summary>
    /// <returns>Los ajustes o null si no hay ninguno (o son ilegibles).</returns>
    AjustesCorreoGuardados? Leer();

    /// <summary>Guarda los ajustes cifrados de forma atomica.</summary>
    /// <param name="ajustes">Ajustes a guardar.</param>
    void Guardar(AjustesCorreoGuardados ajustes);

    /// <summary>Elimina los ajustes del panel: vuelve a mandar la configuracion Email:*.</summary>
    void Restablecer();
}

/// <inheritdoc />
public sealed class AlmacenAjustesCorreo : IAlmacenAjustesCorreo
{
    /// <summary>Clave de configuracion con la carpeta de los ajustes del panel.</summary>
    public const string ClaveRuta = "Sitio:RutaAjustes";

    /// <summary>Nombre del fichero de ajustes.</summary>
    public const string NombreFichero = "ajustes-correo.protegido";

    private const string Proposito = "RadioAficionado.Web.Admin.AjustesCorreo.v1";

    private readonly IDataProtector _protector;
    private readonly ILogger<AlmacenAjustesCorreo> _logger;
    private readonly object _cerrojo = new();
    private AjustesCorreoGuardados? _cache;
    private DateTime _marcaCache = DateTime.MinValue;
    private long _longitudCache = -1;

    /// <summary>Crea el almacen.</summary>
    /// <param name="proveedor">Proveedor de Data Protection (anillo persistente).</param>
    /// <param name="configuracion">Configuracion (carpeta de ajustes y de claves).</param>
    /// <param name="entorno">Entorno de alojamiento.</param>
    /// <param name="logger">Registro.</param>
    public AlmacenAjustesCorreo(IDataProtectionProvider proveedor, IConfiguration configuracion, IWebHostEnvironment entorno, ILogger<AlmacenAjustesCorreo> logger)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(entorno);
        _protector = proveedor.CreateProtector(Proposito);
        _logger = logger;
        RutaFichero = Path.Combine(ResolverCarpeta(configuracion, entorno), NombreFichero);
    }

    /// <summary>Carpeta donde viven los ficheros del panel (ajustes y auditoria): <c>Sitio:RutaAjustes</c>, si no <c>DataProtection:RutaClaves</c>, si no <c>datos</c> junto a la aplicacion.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="entorno">Entorno de alojamiento.</param>
    /// <returns>Ruta absoluta de la carpeta.</returns>
    public static string ResolverCarpeta(IConfiguration configuracion, IWebHostEnvironment entorno)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(entorno);
        string? carpeta = configuracion[ClaveRuta];
        if (string.IsNullOrWhiteSpace(carpeta))
        {
            carpeta = configuracion["DataProtection:RutaClaves"];
        }

        if (string.IsNullOrWhiteSpace(carpeta))
        {
            carpeta = Path.Combine(entorno.ContentRootPath, "datos");
        }

        return Path.GetFullPath(carpeta);
    }

    /// <inheritdoc />
    public string RutaFichero { get; }

    /// <inheritdoc />
    public bool Ilegible { get; private set; }

    /// <inheritdoc />
    public AjustesCorreoGuardados? Leer()
    {
        lock (_cerrojo)
        {
            FileInfo fichero = new(RutaFichero);
            if (!fichero.Exists)
            {
                _cache = null;
                Ilegible = false;
                _marcaCache = DateTime.MinValue;
                _longitudCache = -1;
                return null;
            }

            if (_cache is not null && fichero.LastWriteTimeUtc == _marcaCache && fichero.Length == _longitudCache)
            {
                return Clonar(_cache);
            }

            try
            {
                string protegido = File.ReadAllText(RutaFichero);
                string json = _protector.Unprotect(protegido);
                AjustesCorreoGuardados? ajustes = JsonSerializer.Deserialize<AjustesCorreoGuardados>(json);
                _cache = ajustes;
                _marcaCache = fichero.LastWriteTimeUtc;
                _longitudCache = fichero.Length;
                Ilegible = ajustes is null;
                return ajustes is null ? null : Clonar(ajustes);
            }
            catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or JsonException or IOException)
            {
                _logger.LogError(ex, "No se pudieron leer los ajustes de correo del panel ({Fichero}); se usa la configuracion Email:*.", NombreFichero);
                _cache = null;
                Ilegible = true;
                return null;
            }
        }
    }

    /// <inheritdoc />
    public void Guardar(AjustesCorreoGuardados ajustes)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        lock (_cerrojo)
        {
            string? carpeta = Path.GetDirectoryName(RutaFichero);
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Movil.ConfiguracionDataProtectionWeb.PrepararCarpeta(carpeta);
            }

            string protegido = _protector.Protect(JsonSerializer.Serialize(ajustes));
            // L8 (revision 2026-11-27): el fichero nace ya con permisos privados (0600 o ACL), sin la ventana de la escritura normal.
            ArchivoSecreto.EscribirTexto(RutaFichero, protegido);
            _cache = Clonar(ajustes);
            FileInfo fichero = new(RutaFichero);
            _marcaCache = fichero.LastWriteTimeUtc;
            _longitudCache = fichero.Length;
            Ilegible = false;
        }
    }

    /// <inheritdoc />
    public void Restablecer()
    {
        lock (_cerrojo)
        {
            if (File.Exists(RutaFichero))
            {
                File.Delete(RutaFichero);
            }

            _cache = null;
            Ilegible = false;
            _marcaCache = DateTime.MinValue;
            _longitudCache = -1;
        }
    }

    private static AjustesCorreoGuardados Clonar(AjustesCorreoGuardados origen) => new()
    {
        Host = origen.Host,
        Puerto = origen.Puerto,
        Usuario = origen.Usuario,
        Contrasena = origen.Contrasena,
        UsarSsl = origen.UsarSsl,
        Remitente = origen.Remitente,
        NombreRemitente = origen.NombreRemitente,
        UrlBase = origen.UrlBase
    };
}
