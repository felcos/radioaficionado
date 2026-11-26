using System.Security.Cryptography;
using System.Text;

namespace RadioAficionado.Compartido.Plataforma;

/// <summary>
/// Cifra datos con una frase de paso: PBKDF2-SHA256 (600000 iteraciones) para derivar la clave y AES-GCM (cifrado autenticado) de la biblioteca base.
/// </summary>
/// <remarks>
/// Formato: cabecera <c>RAPS1</c> (5 bytes), sal (16), nonce (12), etiqueta (16) y texto cifrado. La cabecera va como dato asociado autenticado.
/// Una frase incorrecta o un sobre alterado devuelven nulo al descifrar (nunca datos corruptos).
/// </remarks>
public static class CifradorFrasePaso
{
    private const int Iteraciones = 600_000;
    private const int TamanoSal = 16;
    private const int TamanoNonce = 12;
    private const int TamanoEtiqueta = 16;
    private static readonly byte[] _cabecera = Encoding.ASCII.GetBytes("RAPS1");

    /// <summary>Cifra los datos con la frase de paso.</summary>
    /// <param name="datos">Datos en claro.</param>
    /// <param name="frase">Frase de paso (obligatoria).</param>
    /// <returns>Sobre cifrado.</returns>
    public static byte[] Cifrar(byte[] datos, string frase)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentException.ThrowIfNullOrWhiteSpace(frase);

        byte[] sal = RandomNumberGenerator.GetBytes(TamanoSal);
        byte[] nonce = RandomNumberGenerator.GetBytes(TamanoNonce);
        byte[] clave = Rfc2898DeriveBytes.Pbkdf2(frase, sal, Iteraciones, HashAlgorithmName.SHA256, 32);
        byte[] cifrado = new byte[datos.Length];
        byte[] etiqueta = new byte[TamanoEtiqueta];
        using (AesGcm aes = new(clave, TamanoEtiqueta))
        {
            aes.Encrypt(nonce, datos, cifrado, etiqueta, _cabecera);
        }

        CryptographicOperations.ZeroMemory(clave);
        byte[] salida = new byte[_cabecera.Length + TamanoSal + TamanoNonce + TamanoEtiqueta + cifrado.Length];
        int posicion = 0;
        foreach (byte[] parte in new[] { _cabecera, sal, nonce, etiqueta, cifrado })
        {
            Buffer.BlockCopy(parte, 0, salida, posicion, parte.Length);
            posicion += parte.Length;
        }

        return salida;
    }

    /// <summary>Descifra un sobre creado con <see cref="Cifrar"/>.</summary>
    /// <param name="sobre">Sobre cifrado.</param>
    /// <param name="frase">Frase de paso.</param>
    /// <returns>Datos en claro, o nulo si la frase es incorrecta o el sobre esta alterado o no es valido.</returns>
    public static byte[]? Descifrar(byte[] sobre, string frase)
    {
        if (sobre is null || string.IsNullOrWhiteSpace(frase) || sobre.Length < _cabecera.Length + TamanoSal + TamanoNonce + TamanoEtiqueta)
        {
            return null;
        }

        if (!sobre.AsSpan(0, _cabecera.Length).SequenceEqual(_cabecera))
        {
            return null;
        }

        int posicion = _cabecera.Length;
        byte[] sal = sobre.AsSpan(posicion, TamanoSal).ToArray();
        posicion += TamanoSal;
        byte[] nonce = sobre.AsSpan(posicion, TamanoNonce).ToArray();
        posicion += TamanoNonce;
        byte[] etiqueta = sobre.AsSpan(posicion, TamanoEtiqueta).ToArray();
        posicion += TamanoEtiqueta;
        byte[] cifrado = sobre.AsSpan(posicion).ToArray();
        byte[] clave = Rfc2898DeriveBytes.Pbkdf2(frase, sal, Iteraciones, HashAlgorithmName.SHA256, 32);
        try
        {
            byte[] claro = new byte[cifrado.Length];
            using AesGcm aes = new(clave, TamanoEtiqueta);
            aes.Decrypt(nonce, cifrado, etiqueta, claro, _cabecera);
            return claro;
        }
        catch (CryptographicException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clave);
        }
    }
}
