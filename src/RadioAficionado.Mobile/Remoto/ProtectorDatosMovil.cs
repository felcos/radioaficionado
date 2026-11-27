using System.Security.Cryptography;
using System.Text;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>
/// Cifrado en reposo de los datos sensibles del telefono (cola de emergencias y borrador). Usa AES-256-GCM con una clave aleatoria de 32 bytes
/// que se guarda SOLO en el almacen seguro del sistema (<see cref="IAlmacenSeguroCredencial"/>: Android Keystore, iOS Keychain); el archivo
/// local nunca contiene la clave. Sin almacen seguro (o sin AES-GCM en la plataforma) el protector queda inactivo y los datos se guardan
/// como hasta ahora, sin cifrar (degradacion elegante, Art. 19): una emergencia nunca se pierde por falta de cifrado.
/// Formato protegido: <c>ra1:</c> + Base64(nonce 12 bytes | etiqueta 16 bytes | texto cifrado).
/// </summary>
public sealed class ProtectorDatosMovil
{
    /// <summary>Prefijo de un texto protegido (version 1 del formato).</summary>
    public const string Prefijo = "ra1:";

    private const string ClaveAlmacen = "clave-datos-movil";
    private const int BytesClave = 32;
    private const int BytesNonce = 12;
    private const int BytesEtiqueta = 16;
    private readonly IAlmacenSeguroCredencial _almacen;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private byte[]? _clave;
    private volatile bool _inicializado;
    private volatile bool _claveIrrecuperable;

    /// <summary>Crea el protector.</summary>
    /// <param name="almacen">Almacen seguro del sistema donde vive la clave.</param>
    public ProtectorDatosMovil(IAlmacenSeguroCredencial almacen)
    {
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
    }

    /// <summary>true si ya se intento obtener la clave (haya salido bien o no).</summary>
    public bool Inicializado => _inicializado;

    /// <summary>true si hay clave y se cifra.</summary>
    public bool Activo => _clave is not null;

    /// <summary>
    /// true si ya existian datos cifrados pero el almacen seguro no devolvio la clave (error de lectura, copia restaurada en otro telefono...).
    /// En ese caso NO se genera una clave nueva (H5, auditoria 2026-11-27): una clave nueva dejaria ilegible lo ya guardado. El protector queda
    /// inactivo y quien lo usa debe conservar los ficheros y avisar.
    /// </summary>
    public bool ClaveIrrecuperable => _claveIrrecuperable;

    /// <summary>Obtiene la clave del almacen seguro (la crea la primera vez). Es idempotente y seguro entre hilos.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si el cifrado queda activo.</returns>
    public Task<bool> InicializarAsync(CancellationToken ct = default) => InicializarAsync(null, ct);

    /// <summary>Obtiene la clave del almacen seguro; si no existe y no hay datos protegidos previos, la crea.</summary>
    /// <param name="hayDatosProtegidos">Dice si ya hay datos cifrados en disco (si los hay y falta la clave, no se genera una nueva). Null = no hay.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si el cifrado queda activo.</returns>
    public async Task<bool> InicializarAsync(Func<bool>? hayDatosProtegidos, CancellationToken ct = default)
    {
        if (_inicializado)
        {
            return Activo;
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_inicializado)
            {
                return Activo;
            }

            _clave = await ObtenerClaveAsync(hayDatosProtegidos, ct).ConfigureAwait(false);
            _inicializado = true;
            return Activo;
        }
        finally
        {
            _candado.Release();
        }
    }

    private async Task<byte[]?> ObtenerClaveAsync(Func<bool>? hayDatosProtegidos, CancellationToken ct)
    {
        if (!AesGcm.IsSupported || !_almacen.Disponible)
        {
            return null;
        }

        string? guardada = await _almacen.LeerAsync(ClaveAlmacen, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(guardada))
        {
            try
            {
                byte[] existente = Convert.FromBase64String(guardada);
                if (existente.Length == BytesClave)
                {
                    return existente;
                }
            }
            catch (FormatException)
            {
                // Clave danada: se genera una nueva (lo cifrado con la anterior ya no se podra leer).
            }
        }

        if (hayDatosProtegidos is not null && hayDatosProtegidos())
        {
            _claveIrrecuperable = true;
            return null;
        }

        byte[] nueva = RandomNumberGenerator.GetBytes(BytesClave);
        bool guardadaOk = await _almacen.GuardarAsync(ClaveAlmacen, Convert.ToBase64String(nueva), ct).ConfigureAwait(false);
        return guardadaOk ? nueva : null;
    }

    /// <summary>true si el texto tiene el formato protegido.</summary>
    /// <param name="texto">Texto leido del almacen local.</param>
    /// <returns>true si empieza por el prefijo.</returns>
    public static bool EstaProtegido(string? texto) => texto is not null && texto.StartsWith(Prefijo, StringComparison.Ordinal);

    /// <summary>Cifra un texto. Con el protector inactivo lo devuelve tal cual.</summary>
    /// <param name="texto">Texto en claro.</param>
    /// <returns>Texto protegido o el original si no hay clave.</returns>
    public string Proteger(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        byte[]? clave = _clave;
        if (clave is null || texto.Length == 0)
        {
            return texto;
        }

        byte[] claro = Encoding.UTF8.GetBytes(texto);
        byte[] nonce = RandomNumberGenerator.GetBytes(BytesNonce);
        byte[] cifrado = new byte[claro.Length];
        byte[] etiqueta = new byte[BytesEtiqueta];
        using (AesGcm aes = new(clave, BytesEtiqueta))
        {
            aes.Encrypt(nonce, claro, cifrado, etiqueta);
        }

        byte[] salida = new byte[BytesNonce + BytesEtiqueta + cifrado.Length];
        Buffer.BlockCopy(nonce, 0, salida, 0, BytesNonce);
        Buffer.BlockCopy(etiqueta, 0, salida, BytesNonce, BytesEtiqueta);
        Buffer.BlockCopy(cifrado, 0, salida, BytesNonce + BytesEtiqueta, cifrado.Length);
        return Prefijo + Convert.ToBase64String(salida);
    }

    /// <summary>Descifra un texto protegido; un texto en claro (formato anterior) se devuelve tal cual.</summary>
    /// <param name="texto">Texto leido del almacen local.</param>
    /// <returns>Texto en claro, o null si esta protegido y no se puede abrir (sin clave, clave distinta o dato alterado).</returns>
    public string? Desproteger(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        if (!EstaProtegido(texto))
        {
            return texto;
        }

        byte[]? clave = _clave;
        if (clave is null)
        {
            return null;
        }

        try
        {
            byte[] datos = Convert.FromBase64String(texto[Prefijo.Length..]);
            if (datos.Length < BytesNonce + BytesEtiqueta)
            {
                return null;
            }

            byte[] claro = new byte[datos.Length - BytesNonce - BytesEtiqueta];
            using (AesGcm aes = new(clave, BytesEtiqueta))
            {
                aes.Decrypt(datos.AsSpan(0, BytesNonce), datos.AsSpan(BytesNonce + BytesEtiqueta), datos.AsSpan(BytesNonce, BytesEtiqueta), claro);
            }

            return Encoding.UTF8.GetString(claro);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }
}
