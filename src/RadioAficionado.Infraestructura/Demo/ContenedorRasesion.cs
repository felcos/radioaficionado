using System.IO.Compression;
using RadioAficionado.Aplicacion.Demo;

namespace RadioAficionado.Infraestructura.Demo;

/// <summary>Flujo de solo lectura que falla si se leen mas bytes de los declarados (defensa contra bombas de compresion).</summary>
internal sealed class FlujoLimitado : Stream
{
    private readonly Stream _interno;
    private readonly long _maximo;
    private long _leidos;

    /// <summary>Crea el flujo limitado.</summary>
    /// <param name="interno">Flujo original.</param>
    /// <param name="maximo">Bytes maximos que se pueden leer.</param>
    public FlujoLimitado(Stream interno, long maximo)
    {
        _interno = interno;
        _maximo = maximo;
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int n = _interno.Read(buffer, offset, count);
        _leidos += n;
        if (_leidos > _maximo)
        {
            throw new InvalidDataException("La parte contiene mas datos de los declarados.");
        }

        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _interno.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Contenido de un archivo <c>.rasesion</c> (contenedor ZIP). Nada se extrae al disco: se lee en flujo y con limites.</summary>
public sealed class ContenidoZipSesion : IContenidoSesion, IDisposable
{
    private readonly ZipArchive _zip;
    private readonly Dictionary<string, ZipArchiveEntry> _entradas = new(StringComparer.Ordinal);

    /// <summary>Abre el archivo.</summary>
    /// <param name="ruta">Ruta del <c>.rasesion</c>.</param>
    /// <exception cref="InvalidDataException">Si no es un contenedor valido.</exception>
    public ContenidoZipSesion(string ruta)
    {
        _zip = ZipFile.OpenRead(ruta);
        foreach (ZipArchiveEntry entrada in _zip.Entries)
        {
            // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
            if (string.IsNullOrEmpty(entrada.Name))
            {
                continue; // Entrada de directorio.
            }

            // Si hay nombres repetidos se conserva el ultimo; una ruta insegura la rechaza el validador.
            _entradas[entrada.FullName] = entrada;
        }
    }

    /// <inheritdoc />
    public IReadOnlyCollection<EntradaContenido> Entradas => _entradas.Select(e => new EntradaContenido(e.Key, e.Value.Length)).ToList();

    /// <inheritdoc />
    public Stream Abrir(string ruta)
    {
        ZipArchiveEntry entrada = _entradas[ruta];
        return new FlujoLimitado(entrada.Open(), entrada.Length);
    }

    /// <inheritdoc />
    public void Dispose() => _zip.Dispose();
}

/// <summary>Contenido de una carpeta de trabajo de sesion (grabacion sin cerrar).</summary>
public sealed class ContenidoCarpetaSesion : IContenidoSesion
{
    private readonly string _carpeta;

    /// <summary>Crea el contenido sobre una carpeta.</summary>
    /// <param name="carpeta">Carpeta de trabajo.</param>
    public ContenidoCarpetaSesion(string carpeta)
    {
        _carpeta = Path.GetFullPath(carpeta);
    }

    /// <inheritdoc />
    public IReadOnlyCollection<EntradaContenido> Entradas
    {
        get
        {
            List<EntradaContenido> lista = new();
            foreach (string fichero in Directory.EnumerateFiles(_carpeta, "*", SearchOption.AllDirectories))
            {
                FileInfo info = new(fichero);
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                string relativa = Path.GetRelativePath(_carpeta, fichero).Replace('\\', '/');
                lista.Add(new EntradaContenido(relativa, info.Length));
            }

            return lista;
        }
    }

    /// <inheritdoc />
    public Stream Abrir(string ruta)
    {
        string completa = Path.GetFullPath(Path.Combine(_carpeta, ruta));
        if (!completa.StartsWith(_carpeta + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Ruta fuera de la carpeta de sesion.");
        }

        return new FileStream(completa, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    }
}

/// <summary>Empaqueta una carpeta de trabajo en un archivo <c>.rasesion</c>.</summary>
public static class EmpaquetadorRasesion
{
    /// <summary>Extension del archivo de sesion.</summary>
    public const string Extension = ".rasesion";

    /// <summary>Empaqueta la carpeta escribiendo primero a un temporal y renombrando al final (nunca queda un archivo a medias).</summary>
    /// <param name="carpetaTrabajo">Carpeta con <c>manifiesto.json</c>, <c>eventos.jsonl</c> y <c>audio/</c>.</param>
    /// <param name="rutaDestino">Ruta del <c>.rasesion</c> final.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public static async Task EmpaquetarAsync(string carpetaTrabajo, string rutaDestino, CancellationToken ct = default)
    {
        string temporal = rutaDestino + ".tmp";
        if (File.Exists(temporal))
        {
            File.Delete(temporal);
        }

        await using (FileStream destino = new(temporal, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (ZipArchive zip = new(destino, ZipArchiveMode.Create))
        {
            string raiz = Path.GetFullPath(carpetaTrabajo);
            foreach (string fichero in Directory.EnumerateFiles(raiz, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                ct.ThrowIfCancellationRequested();
                string nombre = Path.GetRelativePath(raiz, fichero).Replace('\\', '/');
                ZipArchiveEntry entrada = zip.CreateEntry(nombre, CompressionLevel.Fastest);
                await using Stream salida = entrada.Open();
                await using FileStream entradaFichero = new(fichero, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                await entradaFichero.CopyToAsync(salida, ct).ConfigureAwait(false);
            }
        }

        File.Move(temporal, rutaDestino, overwrite: true);
    }
}
