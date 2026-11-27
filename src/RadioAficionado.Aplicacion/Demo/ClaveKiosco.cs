using System.Security.Cryptography;
using System.Text;

namespace RadioAficionado.Aplicacion.Demo;

/// <summary>
/// Clave opcional de salida del modo kiosco. Nunca se guarda en claro: solo su huella PBKDF2-SHA256 con sal aleatoria
/// (<c>pbkdf2$iteraciones$sal$huella</c>, en base 64) y no se escribe en los registros.
/// </summary>
public static class ClaveKiosco
{
    /// <summary>Iteraciones de PBKDF2.</summary>
    public const int Iteraciones = 100_000;

    private const int BytesSal = 16;
    private const int BytesHuella = 32;

    /// <summary>Calcula la huella con sal de una clave.</summary>
    /// <param name="clave">Clave en claro.</param>
    /// <returns>Cadena con la huella, lista para guardar.</returns>
    /// <exception cref="ArgumentException">Si la clave esta vacia.</exception>
    public static string Crear(string clave)
    {
        if (string.IsNullOrWhiteSpace(clave))
        {
            throw new ArgumentException("La clave no puede estar vacia.", nameof(clave));
        }

        byte[] sal = RandomNumberGenerator.GetBytes(BytesSal);
        byte[] huella = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(clave), sal, Iteraciones, HashAlgorithmName.SHA256, BytesHuella);
        return string.Join('$', "pbkdf2", Iteraciones.ToString(System.Globalization.CultureInfo.InvariantCulture), Convert.ToBase64String(sal), Convert.ToBase64String(huella));
    }

    /// <summary>Comprueba una clave contra la huella guardada, en tiempo constante.</summary>
    /// <param name="clave">Clave escrita.</param>
    /// <param name="guardada">Huella guardada (o nulo si no hay clave).</param>
    /// <returns>True si coincide, o si no hay clave configurada.</returns>
    public static bool Verificar(string? clave, string? guardada)
    {
        if (string.IsNullOrWhiteSpace(guardada))
        {
            return true;
        }

        string[] partes = guardada.Split('$');
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (partes.Length != 4 || partes[0] != "pbkdf2" || !int.TryParse(partes[1], out int iteraciones) || iteraciones < 1000 || string.IsNullOrEmpty(clave))
        {
            return false;
        }

        try
        {
            byte[] sal = Convert.FromBase64String(partes[2]);
            byte[] esperada = Convert.FromBase64String(partes[3]);
            byte[] calculada = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(clave), sal, iteraciones, HashAlgorithmName.SHA256, esperada.Length);
            return CryptographicOperations.FixedTimeEquals(calculada, esperada);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
