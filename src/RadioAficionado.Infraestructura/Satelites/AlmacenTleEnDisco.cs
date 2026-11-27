using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Infraestructura.Satelites;

/// <summary>
/// Almacen de elementos orbitales en un archivo de texto con fecha en la primera linea. La escritura es atomica (archivo
/// temporal y sustitucion) para no dejar nunca una copia a medias, y la lectura valida que el contenido sea utilizable.
/// </summary>
public sealed class AlmacenTleEnDisco : IAlmacenTle
{
    private const string Cabecera = "# RA-TLE v1";
    private readonly string _ruta;
    private readonly ILogger<AlmacenTleEnDisco>? _logger;
    private readonly SemaphoreSlim _candado = new(1, 1);

    /// <summary>Crea el almacen.</summary>
    /// <param name="ruta">Ruta del archivo de copia (por ejemplo tle-cache.txt).</param>
    /// <param name="logger">Registro opcional.</param>
    public AlmacenTleEnDisco(string ruta, ILogger<AlmacenTleEnDisco>? logger = null)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("La ruta es obligatoria.", nameof(ruta)) : ruta;
        _logger = logger;
    }

    /// <summary>Ruta del archivo.</summary>
    public string Ruta => _ruta;

    /// <inheritdoc />
    public async Task<TleGuardado?> LeerAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_ruta))
            {
                return null;
            }

            string contenido = await File.ReadAllTextAsync(_ruta, Encoding.UTF8, ct).ConfigureAwait(false);
            string[] lineas = contenido.Split('\n');
            DateTime fecha = File.GetLastWriteTimeUtc(_ruta);
            string origen = "archivo";
            int primera = 0;
            if (lineas.Length > 0 && lineas[0].StartsWith(Cabecera, StringComparison.Ordinal))
            {
                primera = 1;
                foreach (string parte in lineas[0].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (parte.StartsWith("fecha=", StringComparison.Ordinal)
                        && DateTime.TryParse(parte[6..], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime f))
                    {
                        fecha = f;
                    }
                    else if (parte.StartsWith("origen=", StringComparison.Ordinal))
                    {
                        origen = parte[7..];
                    }
                }
            }

            string texto = string.Join('\n', lineas.Skip(primera)).Trim();
            if (CalculadorOrbital.AnalizarTle(texto, true).Elementos.Count == 0)
            {
                _logger?.LogWarning("La copia local de elementos orbitales {Ruta} no contiene elementos validos y se ignora.", _ruta);
                return null;
            }

            return new TleGuardado(texto, fecha, origen);
        }
        catch (IOException ex)
        {
            _logger?.LogWarning(ex, "No se pudo leer la copia de elementos orbitales {Ruta}.", _ruta);
            return null;
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task GuardarAsync(TleGuardado copia, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(copia);
        if (CalculadorOrbital.AnalizarTle(copia.Texto, true).Elementos.Count == 0)
        {
            throw new ArgumentException("No se guarda una copia sin elementos validos.", nameof(copia));
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            string temporal = _ruta + ".tmp";
            string contenido = $"{Cabecera} fecha={copia.FechaUtc.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ} origen={copia.Origen}\n{copia.Texto.Trim()}\n";
            await File.WriteAllTextAsync(temporal, contenido, new UTF8Encoding(false), ct).ConfigureAwait(false);
            if (File.Exists(_ruta))
            {
                File.Replace(temporal, _ruta, null);
            }
            else
            {
                File.Move(temporal, _ruta);
            }
        }
        finally
        {
            _candado.Release();
        }
    }
}
