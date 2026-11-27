using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Seguridad;

/// <summary>
/// Almacén de credenciales cifradas con Microsoft.AspNetCore.DataProtection en una carpeta de datos del usuario.
/// </summary>
/// <remarks>
/// <para>Cada secreto se cifra con un protector distinto derivado de (servicio, cuenta, nombre), de modo que un valor
/// copiado a otra entrada no se puede descifrar. El anillo de claves se guarda en la subcarpeta <c>claves</c>; en Windows
/// se protege con DPAPI (ligado al usuario del sistema operativo). En Linux y macOS el anillo queda en un fichero con
/// permisos restringidos a su propietario (limitación documentada en DEUDA.md).</para>
/// <para>Las credenciales no salen del equipo y no se escriben en registros (Art. 6). Si el usuario cambia de equipo
/// debe volver a introducirlas.</para>
/// </remarks>
public sealed class AlmacenCredencialesProtegido : IAlmacenCredenciales, IDisposable
{
    private const string PropositoBase = "RadioAficionado.Credenciales.v1";
    private const string NombreFichero = "credenciales.dat";

    private readonly ServiceProvider _servicios;
    private readonly IDataProtectionProvider _proveedor;
    private readonly string _rutaFichero;
    private readonly SemaphoreSlim _bloqueo = new(1, 1);

    /// <summary>
    /// Crea el almacén en la carpeta indicada (se crea si no existe).
    /// </summary>
    /// <param name="carpetaDatos">Carpeta de datos del usuario donde se guardan claves y credenciales cifradas.</param>
    public AlmacenCredencialesProtegido(string carpetaDatos)
    {
        if (string.IsNullOrWhiteSpace(carpetaDatos))
        {
            throw new ArgumentException("La carpeta de datos es obligatoria.", nameof(carpetaDatos));
        }

        Directory.CreateDirectory(carpetaDatos);
        string carpetaClaves = Path.Combine(carpetaDatos, "claves");
        Directory.CreateDirectory(carpetaClaves);
        RestringirPermisos(carpetaDatos);
        RestringirPermisos(carpetaClaves);

        _rutaFichero = Path.Combine(carpetaDatos, NombreFichero);

        // Contenedor propio y privado: el almacén no depende del DataProtection de la aplicación anfitriona.
        ServiceCollection coleccion = new();
        IDataProtectionBuilder constructor = coleccion
            .AddDataProtection()
            .SetApplicationName("RadioAficionado")
            .PersistKeysToFileSystem(new DirectoryInfo(carpetaClaves));
        if (OperatingSystem.IsWindows())
        {
            constructor.ProtectKeysWithDpapi();
        }

        _servicios = coleccion.BuildServiceProvider();
        _proveedor = _servicios.GetRequiredService<IDataProtectionProvider>();
    }

    /// <summary>
    /// Carpeta de datos por defecto del usuario (LocalApplicationData/RadioAficionado/seguridad).
    /// </summary>
    /// <returns>Ruta absoluta de la carpeta, fuera del repositorio.</returns>
    public static string ObtenerCarpetaPorDefecto()
    {
        string baseLocal = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseLocal))
        {
            baseLocal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }

        return Path.Combine(baseLocal, "RadioAficionado", "seguridad");
    }

    /// <inheritdoc />
    public async Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default)
    {
        ValidarClave(cuenta, nombreSecreto);
        // IsNullOrEmpty intencionado: una contrasena o secreto puede ser legitimamente solo espacios; se rechaza solo la cadena vacia.
        if (string.IsNullOrEmpty(secreto))
        {
            throw new ArgumentException("El secreto no puede estar vacío.", nameof(secreto));
        }

        string clave = CrearClave(servicio, cuenta, nombreSecreto);
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Dictionary<string, string> datos = await LeerAsync(ct).ConfigureAwait(false);
            datos[clave] = CrearProtector(clave).Protect(secreto);
            await EscribirAsync(datos, ct).ConfigureAwait(false);
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
    {
        ValidarClave(cuenta, nombreSecreto);
        string clave = CrearClave(servicio, cuenta, nombreSecreto);

        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Dictionary<string, string> datos = await LeerAsync(ct).ConfigureAwait(false);
            if (!datos.TryGetValue(clave, out string? cifrado))
            {
                return null;
            }

            try
            {
                return CrearProtector(clave).Unprotect(cifrado);
            }
            catch (CryptographicException)
            {
                return null;
            }
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default)
    {
        ValidarClave(cuenta, nombreSecreto);
        string clave = CrearClave(servicio, cuenta, nombreSecreto);

        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Dictionary<string, string> datos = await LeerAsync(ct).ConfigureAwait(false);
            if (!datos.Remove(clave))
            {
                return false;
            }

            await EscribirAsync(datos, ct).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <summary>
    /// Libera el semáforo interno y el contenedor de DataProtection.
    /// </summary>
    public void Dispose()
    {
        _bloqueo.Dispose();
        _servicios.Dispose();
    }

    private IDataProtector CrearProtector(string clave) => _proveedor.CreateProtector(PropositoBase, clave);

    private static string CrearClave(ServicioExterno servicio, string cuenta, string nombreSecreto)
    {
        return $"{servicio}|{cuenta.Trim().ToUpperInvariant()}|{nombreSecreto.Trim().ToLowerInvariant()}";
    }

    private static void ValidarClave(string cuenta, string nombreSecreto)
    {
        if (string.IsNullOrWhiteSpace(cuenta))
        {
            throw new ArgumentException("La cuenta es obligatoria.", nameof(cuenta));
        }

        if (string.IsNullOrWhiteSpace(nombreSecreto))
        {
            throw new ArgumentException("El nombre del secreto es obligatorio.", nameof(nombreSecreto));
        }
    }

    private async Task<Dictionary<string, string>> LeerAsync(CancellationToken ct)
    {
        if (!File.Exists(_rutaFichero))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        try
        {
            string json = await File.ReadAllTextAsync(_rutaFichero, ct).ConfigureAwait(false);
            Dictionary<string, string>? datos = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            return datos is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(datos, StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            // Fichero corrupto: se trata como vacío; el usuario deberá volver a introducir las credenciales.
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    private async Task EscribirAsync(Dictionary<string, string> datos, CancellationToken ct)
    {
        string json = JsonSerializer.Serialize(datos);
        // M8: escritura atomica con permisos solo del usuario desde la creacion.
        await Task.Run(() => RadioAficionado.Compartido.Seguridad.ArchivoSecreto.EscribirTexto(_rutaFichero, json), ct).ConfigureAwait(false);
    }

    private static void RestringirPermisos(string carpeta)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.SetUnixFileMode(
            carpeta,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
