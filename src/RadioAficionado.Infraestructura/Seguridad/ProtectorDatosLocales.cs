using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Infraestructura.Seguridad;

/// <summary>
/// Cifrado local con una unica clave maestra de 256 bits (AES-GCM) ligada al usuario del sistema y exportable con una frase de paso.
/// </summary>
/// <remarks>
/// <para><b>Clave:</b> se genera al primer uso y se guarda en <c>clave-local.bin</c> protegida con Data Protection (DPAPI en Windows; en Linux y macOS
/// el anillo queda con permisos restringidos al propietario, limitacion ya documentada para el almacen de credenciales).</para>
/// <para><b>Sobre:</b> version (1 byte), nonce (12), etiqueta (16) y texto cifrado; el proposito del modulo va como dato asociado autenticado, de modo que un
/// sobre de un modulo no se puede descifrar como si fuera de otro.</para>
/// <para><b>Copia de la clave:</b> <see cref="ExportarClave"/> cifra la clave maestra con PBKDF2-SHA256 (600000 iteraciones) y AES-GCM; sin ella, si se
/// pierde la clave del equipo, el contenido cifrado no se puede leer (se avisa en la interfaz).</para>
/// <para><b>Seguridad:</b> si el fichero de clave existe pero no se puede descifrar (otro usuario u otro equipo), NO se crea una clave nueva: eso dejaria
/// ilegible lo ya guardado sin avisar. <see cref="Proteger"/> lanza <see cref="InvalidOperationException"/> y <see cref="Desproteger"/> devuelve nulo.</para>
/// </remarks>
public sealed class ProtectorDatosLocales : IProtectorDatosLocales, IDisposable
{
    private const string PropositoClave = "RadioAficionado.ClaveLocal.v1";
    private const string NombreFichero = "clave-local.bin";
    private const byte VersionSobre = 1;
    private const int TamanoNonce = 12;
    private const int TamanoEtiqueta = 16;
    private const int TamanoSal = 16;
    private const int IteracionesFrase = 600_000;
    private static readonly byte[] _cabeceraCopia = Encoding.ASCII.GetBytes("RAKEY1");

    private readonly ServiceProvider _servicios;
    private readonly IDataProtector _protectorClave;
    private readonly string _rutaClave;
    private readonly object _cerrojo = new();
    private byte[]? _clave;
    private bool _cargada;

    /// <summary>Crea el protector en la carpeta indicada (se crea si no existe).</summary>
    /// <param name="carpetaDatos">Carpeta de datos del usuario.</param>
    public ProtectorDatosLocales(string carpetaDatos)
    {
        if (string.IsNullOrWhiteSpace(carpetaDatos))
        {
            throw new ArgumentException("La carpeta de datos es obligatoria.", nameof(carpetaDatos));
        }

        Directory.CreateDirectory(carpetaDatos);
        string carpetaAnillo = Path.Combine(carpetaDatos, "anillo-local");
        Directory.CreateDirectory(carpetaAnillo);
        if (!OperatingSystem.IsWindows())
        {
            UnixFileMode soloPropietario = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            File.SetUnixFileMode(carpetaDatos, soloPropietario);
            File.SetUnixFileMode(carpetaAnillo, soloPropietario);
        }

        _rutaClave = Path.Combine(carpetaDatos, NombreFichero);
        ServiceCollection coleccion = new();
        IDataProtectionBuilder constructor = coleccion
            .AddDataProtection()
            .SetApplicationName("RadioAficionado.Local")
            .PersistKeysToFileSystem(new DirectoryInfo(carpetaAnillo));
        if (OperatingSystem.IsWindows())
        {
            constructor.ProtectKeysWithDpapi();
        }

        _servicios = coleccion.BuildServiceProvider();
        _protectorClave = _servicios.GetRequiredService<IDataProtectionProvider>().CreateProtector(PropositoClave);
    }

    /// <summary>True si hay una clave maestra utilizable.</summary>
    public bool TieneClave
    {
        get
        {
            lock (_cerrojo)
            {
                CargarSiHaceFalta(crear: false);
                return _clave is not null;
            }
        }
    }

    /// <inheritdoc />
    public byte[] Proteger(string proposito, byte[] datos)
    {
        ValidarProposito(proposito);
        ArgumentNullException.ThrowIfNull(datos);
        byte[] clave = ObtenerClave(crear: true)
            ?? throw new InvalidOperationException("No se puede leer la clave local: restaurela desde su copia antes de guardar mas datos cifrados.");

        byte[] nonce = RandomNumberGenerator.GetBytes(TamanoNonce);
        byte[] cifrado = new byte[datos.Length];
        byte[] etiqueta = new byte[TamanoEtiqueta];
        using AesGcm aes = new(clave, TamanoEtiqueta);
        aes.Encrypt(nonce, datos, cifrado, etiqueta, Encoding.UTF8.GetBytes(proposito));

        byte[] sobre = new byte[1 + TamanoNonce + TamanoEtiqueta + cifrado.Length];
        sobre[0] = VersionSobre;
        Buffer.BlockCopy(nonce, 0, sobre, 1, TamanoNonce);
        Buffer.BlockCopy(etiqueta, 0, sobre, 1 + TamanoNonce, TamanoEtiqueta);
        Buffer.BlockCopy(cifrado, 0, sobre, 1 + TamanoNonce + TamanoEtiqueta, cifrado.Length);
        return sobre;
    }

    /// <inheritdoc />
    public byte[]? Desproteger(string proposito, byte[] sobre)
    {
        ValidarProposito(proposito);
        ArgumentNullException.ThrowIfNull(sobre);
        if (sobre.Length < 1 + TamanoNonce + TamanoEtiqueta || sobre[0] != VersionSobre)
        {
            return null;
        }

        byte[]? clave = ObtenerClave(crear: false);
        if (clave is null)
        {
            return null;
        }

        try
        {
            byte[] nonce = sobre.AsSpan(1, TamanoNonce).ToArray();
            byte[] etiqueta = sobre.AsSpan(1 + TamanoNonce, TamanoEtiqueta).ToArray();
            byte[] cifrado = sobre.AsSpan(1 + TamanoNonce + TamanoEtiqueta).ToArray();
            byte[] claro = new byte[cifrado.Length];
            using AesGcm aes = new(clave, TamanoEtiqueta);
            aes.Decrypt(nonce, cifrado, etiqueta, claro, Encoding.UTF8.GetBytes(proposito));
            return claro;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public byte[] ExportarClave(string fraseDePaso)
    {
        if (string.IsNullOrWhiteSpace(fraseDePaso) || fraseDePaso.Length < 8)
        {
            throw new ArgumentException("La frase de paso necesita al menos 8 caracteres.", nameof(fraseDePaso));
        }

        byte[] clave = ObtenerClave(crear: true)
            ?? throw new InvalidOperationException("No se puede leer la clave local.");
        byte[] sal = RandomNumberGenerator.GetBytes(TamanoSal);
        byte[] derivada = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(fraseDePaso), sal, IteracionesFrase, HashAlgorithmName.SHA256, 32);
        byte[] nonce = RandomNumberGenerator.GetBytes(TamanoNonce);
        byte[] cifrado = new byte[clave.Length];
        byte[] etiqueta = new byte[TamanoEtiqueta];
        using AesGcm aes = new(derivada, TamanoEtiqueta);
        aes.Encrypt(nonce, clave, cifrado, etiqueta, _cabeceraCopia);
        CryptographicOperations.ZeroMemory(derivada);

        using MemoryStream salida = new();
        salida.Write(_cabeceraCopia);
        salida.Write(sal);
        salida.Write(nonce);
        salida.Write(etiqueta);
        salida.Write(cifrado);
        return salida.ToArray();
    }

    /// <inheritdoc />
    public bool ImportarClave(byte[] copia, string fraseDePaso)
    {
        ArgumentNullException.ThrowIfNull(copia);
        // IsNullOrEmpty intencionado: una contrasena o secreto puede ser legitimamente solo espacios; se rechaza solo la cadena vacia.
        if (string.IsNullOrEmpty(fraseDePaso))
        {
            return false;
        }

        int minimo = _cabeceraCopia.Length + TamanoSal + TamanoNonce + TamanoEtiqueta + 32;
        if (copia.Length != minimo || !copia.AsSpan(0, _cabeceraCopia.Length).SequenceEqual(_cabeceraCopia))
        {
            return false;
        }

        try
        {
            int pos = _cabeceraCopia.Length;
            byte[] sal = copia.AsSpan(pos, TamanoSal).ToArray();
            pos += TamanoSal;
            byte[] nonce = copia.AsSpan(pos, TamanoNonce).ToArray();
            pos += TamanoNonce;
            byte[] etiqueta = copia.AsSpan(pos, TamanoEtiqueta).ToArray();
            pos += TamanoEtiqueta;
            byte[] cifrado = copia.AsSpan(pos).ToArray();
            byte[] derivada = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(fraseDePaso), sal, IteracionesFrase, HashAlgorithmName.SHA256, 32);
            byte[] clave = new byte[cifrado.Length];
            using AesGcm aes = new(derivada, TamanoEtiqueta);
            aes.Decrypt(nonce, cifrado, etiqueta, clave, _cabeceraCopia);
            CryptographicOperations.ZeroMemory(derivada);

            lock (_cerrojo)
            {
                RadioAficionado.Compartido.Seguridad.ArchivoSecreto.Escribir(_rutaClave, _protectorClave.Protect(clave));
                _clave = clave;
                _cargada = true;
            }

            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_cerrojo)
        {
            if (_clave is not null)
            {
                CryptographicOperations.ZeroMemory(_clave);
            }
        }

        _servicios.Dispose();
    }

    private byte[]? ObtenerClave(bool crear)
    {
        lock (_cerrojo)
        {
            CargarSiHaceFalta(crear);
            return _clave;
        }
    }

    private void CargarSiHaceFalta(bool crear)
    {
        if (_cargada && _clave is not null)
        {
            return;
        }

        if (File.Exists(_rutaClave))
        {
            try
            {
                _clave = _protectorClave.Unprotect(File.ReadAllBytes(_rutaClave));
            }
            catch (CryptographicException)
            {
                _clave = null;
            }

            _cargada = true;
            return;
        }

        if (!crear)
        {
            return;
        }

        byte[] nueva = RandomNumberGenerator.GetBytes(32);
        RadioAficionado.Compartido.Seguridad.ArchivoSecreto.Escribir(_rutaClave, _protectorClave.Protect(nueva));
        _clave = nueva;
        _cargada = true;
    }

    private static void ValidarProposito(string proposito)
    {
        if (string.IsNullOrWhiteSpace(proposito))
        {
            throw new ArgumentException("El proposito es obligatorio.", nameof(proposito));
        }
    }
}
