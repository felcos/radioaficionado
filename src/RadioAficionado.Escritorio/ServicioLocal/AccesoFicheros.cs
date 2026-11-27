using System.Text;

namespace RadioAficionado.Escritorio.ServicioLocal;

/// <summary>Lectura y escritura de ficheros de texto para los paneles (importar y exportar). Permite sustituirla en las pruebas.</summary>
public interface IAccesoFicheros
{
    /// <summary>Lee un fichero de texto (maximo 1 MB).</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Contenido.</returns>
    /// <exception cref="InvalidDataException">El fichero supera el limite.</exception>
    /// <exception cref="IOException">No se pudo leer.</exception>
    Task<string> LeerTextoAsync(string ruta, CancellationToken ct = default);

    /// <summary>Escribe un fichero de texto en UTF-8 sin marca de orden de bytes (no sobrescribe si <paramref name="sobrescribir"/> es false).</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <param name="texto">Contenido.</param>
    /// <param name="sobrescribir">Permite reemplazar un fichero existente.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <exception cref="IOException">El fichero ya existe o no se pudo escribir.</exception>
    Task EscribirTextoAsync(string ruta, string texto, bool sobrescribir, CancellationToken ct = default);

    /// <summary>Indica si existe el fichero.</summary>
    /// <param name="ruta">Ruta.</param>
    /// <returns>True si existe.</returns>
    bool Existe(string ruta);
}

/// <summary>Implementacion sobre el sistema de ficheros.</summary>
public sealed class AccesoFicheros : IAccesoFicheros
{
    /// <summary>Tamano maximo de un fichero importado (igual que el limite del Servicio).</summary>
    public const long MaximoBytes = 1_048_576;

    /// <inheritdoc />
    public async Task<string> LeerTextoAsync(string ruta, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        FileInfo info = new(ruta);
        if (info.Exists && info.Length > MaximoBytes)
        {
            throw new InvalidDataException("El fichero supera 1 MB.");
        }

        return await File.ReadAllTextAsync(ruta, Encoding.UTF8, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task EscribirTextoAsync(string ruta, string texto, bool sobrescribir, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruta);
        ArgumentNullException.ThrowIfNull(texto);
        if (!sobrescribir && File.Exists(ruta))
        {
            throw new IOException("El fichero ya existe.");
        }

        await File.WriteAllTextAsync(ruta, texto, new UTF8Encoding(false), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public bool Existe(string ruta) => File.Exists(ruta);
}
