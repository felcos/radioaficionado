using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RadioAficionado.Compartido.Plataforma;

/// <summary>Un componente descargable de una version (por ejemplo el Escritorio para win-x64).</summary>
/// <param name="Nombre">Nombre del componente (Escritorio, Servicio, Lanzador).</param>
/// <param name="Plataforma">Identificador de plataforma (win-x64, linux-x64, osx-arm64...).</param>
/// <param name="Url">Direccion de descarga (HTTPS) o ruta relativa al manifiesto.</param>
/// <param name="Sha256">Suma SHA-256 del paquete en hexadecimal minusculas.</param>
/// <param name="Tamano">Tamano en bytes.</param>
public sealed record ComponenteActualizacion(string Nombre, string Plataforma, string Url, string Sha256, long Tamano);

/// <summary>Contenido firmado del manifiesto de una version.</summary>
/// <param name="Version">Version (por ejemplo 1.4.0).</param>
/// <param name="Canal">Canal: <c>estable</c> o <c>beta</c>.</param>
/// <param name="Publicado">Fecha de publicacion.</param>
/// <param name="Novedades">Novedades por idioma (<c>es</c>, <c>en</c>).</param>
/// <param name="Componentes">Componentes con su suma de control (la lista tambien se publica aparte para que cualquiera verifique la descarga).</param>
public sealed record ManifiestoActualizacion(string Version, string Canal, DateTimeOffset Publicado, IReadOnlyDictionary<string, string> Novedades, IReadOnlyList<ComponenteActualizacion> Componentes);

/// <summary>Sobre firmado: la carga (el JSON exacto que se firmo) y la firma ECDSA P-256 en base64.</summary>
/// <param name="Carga">JSON del manifiesto tal cual se firmo.</param>
/// <param name="Firma">Firma ECDSA P-256 / SHA-256 (formato IEEE P1363) en base64.</param>
public sealed record SobreManifiestoFirmado(string Carga, string Firma);

/// <summary>Resultado de verificar un sobre firmado.</summary>
/// <param name="Valido">True si la firma es autentica y el contenido se entiende.</param>
/// <param name="Manifiesto">Manifiesto (solo si es valido).</param>
/// <param name="Motivo">Motivo del rechazo (vacio si es valido).</param>
public sealed record ResultadoVerificacionManifiesto(bool Valido, ManifiestoActualizacion? Manifiesto, string Motivo);

/// <summary>Utilidades comunes de manifiestos de actualizacion (serializacion y sumas).</summary>
public static class ManifiestoActualizacionJson
{
    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false };

    /// <summary>Serializa un manifiesto.</summary>
    /// <param name="manifiesto">Manifiesto.</param>
    /// <returns>JSON.</returns>
    public static string Serializar(ManifiestoActualizacion manifiesto) => JsonSerializer.Serialize(manifiesto, _json);

    /// <summary>Lee un manifiesto.</summary>
    /// <param name="json">JSON.</param>
    /// <returns>Manifiesto o nulo.</returns>
    public static ManifiestoActualizacion? Leer(string json)
    {
        try
        {
            ManifiestoActualizacion? m = JsonSerializer.Deserialize<ManifiestoActualizacion>(json, _json);
            return m is null || string.IsNullOrWhiteSpace(m.Version) || m.Componentes is null ? null : m;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Serializa un sobre.</summary>
    /// <param name="sobre">Sobre.</param>
    /// <returns>JSON.</returns>
    public static string SerializarSobre(SobreManifiestoFirmado sobre) => JsonSerializer.Serialize(sobre, _json);

    /// <summary>Lee un sobre.</summary>
    /// <param name="json">JSON.</param>
    /// <returns>Sobre o nulo.</returns>
    public static SobreManifiestoFirmado? LeerSobre(string json)
    {
        try
        {
            SobreManifiestoFirmado? s = JsonSerializer.Deserialize<SobreManifiestoFirmado>(json, _json);
            return s is null || string.IsNullOrWhiteSpace(s.Carga) || string.IsNullOrWhiteSpace(s.Firma) ? null : s;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Calcula la suma SHA-256 de un flujo en hexadecimal minusculas.</summary>
    /// <param name="flujo">Flujo a leer entero.</param>
    /// <returns>Suma.</returns>
    public static string Sha256Hex(Stream flujo)
    {
        ArgumentNullException.ThrowIfNull(flujo);
        return Convert.ToHexString(SHA256.HashData(flujo)).ToLowerInvariant();
    }

    /// <summary>Calcula la suma SHA-256 de unos bytes en hexadecimal minusculas.</summary>
    /// <param name="datos">Datos.</param>
    /// <returns>Suma.</returns>
    public static string Sha256Hex(byte[] datos) => Convert.ToHexString(SHA256.HashData(datos)).ToLowerInvariant();
}

/// <summary>
/// Firma manifiestos de actualizacion con ECDSA P-256. Lo usa solo el mantenedor (la clave privada nunca viaja con la aplicacion).
/// </summary>
public static class FirmadorManifiesto
{
    /// <summary>Genera un par de claves nuevo.</summary>
    /// <returns>Clave privada PKCS#8 y clave publica SPKI, ambas en base64.</returns>
    public static (string Privada, string Publica) GenerarPar()
    {
        using ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey()), Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo()));
    }

    /// <summary>Firma un manifiesto.</summary>
    /// <param name="manifiesto">Manifiesto a firmar.</param>
    /// <param name="clavePrivadaPkcs8">Clave privada PKCS#8 en base64.</param>
    /// <returns>Sobre firmado.</returns>
    public static SobreManifiestoFirmado Firmar(ManifiestoActualizacion manifiesto, string clavePrivadaPkcs8)
    {
        ArgumentNullException.ThrowIfNull(manifiesto);
        ArgumentException.ThrowIfNullOrWhiteSpace(clavePrivadaPkcs8);

        string carga = ManifiestoActualizacionJson.Serializar(manifiesto);
        using ECDsa ecdsa = ECDsa.Create();
        ecdsa.ImportPkcs8PrivateKey(Convert.FromBase64String(clavePrivadaPkcs8), out _);
        byte[] firma = ecdsa.SignData(Encoding.UTF8.GetBytes(carga), HashAlgorithmName.SHA256);
        return new SobreManifiestoFirmado(carga, Convert.ToBase64String(firma));
    }
}

/// <summary>
/// Verifica la firma de un manifiesto de actualizacion con la clave publica incrustada (ECDSA P-256, SHA-256). Sin clave publica configurada,
/// todo se rechaza: nunca se acepta un manifiesto sin poder comprobarlo.
/// </summary>
public sealed class VerificadorFirmaActualizacion
{
    private readonly string _clavePublicaSpki;

    /// <summary>Crea el verificador.</summary>
    /// <param name="clavePublicaSpki">Clave publica SPKI en base64 (vacia: se rechaza todo).</param>
    public VerificadorFirmaActualizacion(string? clavePublicaSpki)
    {
        _clavePublicaSpki = clavePublicaSpki?.Trim() ?? string.Empty;
    }

    /// <summary>True si hay una clave publica con la que verificar.</summary>
    public bool TieneClave => _clavePublicaSpki.Length > 0;

    /// <summary>Verifica la firma y lee el contenido.</summary>
    /// <param name="sobre">Sobre firmado.</param>
    /// <returns>Resultado de la verificacion.</returns>
    public ResultadoVerificacionManifiesto Verificar(SobreManifiestoFirmado? sobre)
    {
        if (sobre is null)
        {
            return new ResultadoVerificacionManifiesto(false, null, "sobre_invalido");
        }

        if (!TieneClave)
        {
            return new ResultadoVerificacionManifiesto(false, null, "sin_clave_publica");
        }

        try
        {
            using ECDsa ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(_clavePublicaSpki), out _);
            byte[] firma = Convert.FromBase64String(sobre.Firma);
            if (!ecdsa.VerifyData(Encoding.UTF8.GetBytes(sobre.Carga), firma, HashAlgorithmName.SHA256))
            {
                return new ResultadoVerificacionManifiesto(false, null, "firma_invalida");
            }
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return new ResultadoVerificacionManifiesto(false, null, "firma_invalida");
        }

        ManifiestoActualizacion? manifiesto = ManifiestoActualizacionJson.Leer(sobre.Carga);
        return manifiesto is null
            ? new ResultadoVerificacionManifiesto(false, null, "contenido_invalido")
            : new ResultadoVerificacionManifiesto(true, manifiesto, string.Empty);
    }

    /// <summary>Comprueba que un paquete descargado coincide con la suma del componente (comparacion en tiempo constante).</summary>
    /// <param name="componente">Componente del manifiesto.</param>
    /// <param name="sha256Real">Suma calculada del fichero descargado.</param>
    /// <param name="tamanoReal">Tamano real del fichero.</param>
    /// <returns>True si coinciden suma y tamano.</returns>
    public static bool CoincideSuma(ComponenteActualizacion componente, string sha256Real, long tamanoReal)
    {
        ArgumentNullException.ThrowIfNull(componente);
        if (string.IsNullOrWhiteSpace(sha256Real) || componente.Tamano != tamanoReal)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(componente.Sha256.Trim().ToLowerInvariant()),
            Encoding.ASCII.GetBytes(sha256Real.Trim().ToLowerInvariant()));
    }
}
