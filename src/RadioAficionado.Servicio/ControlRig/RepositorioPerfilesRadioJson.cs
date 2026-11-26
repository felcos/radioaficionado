using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>
/// Guarda los perfiles de radio y el perfil activo en un archivo JSON local (<c>perfiles-radio.json</c>), sin tocar la base de datos.
/// </summary>
/// <remarks>
/// <para>Escritura atomica (archivo temporal y renombrado). Si el archivo esta corrupto se aparta como <c>.corrupto-*</c> y se empieza de cero.</para>
/// <para>No contiene credenciales. Es un archivo por instalacion de casa: el aislamiento por usuario lo da la propia instalacion.</para>
/// </remarks>
public sealed class RepositorioPerfilesRadioJson : IRepositorioPerfilesRadio
{
    private const int VersionArchivo = 1;

    private static readonly JsonSerializerOptions _opciones = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _ruta;
    private readonly ILogger<RepositorioPerfilesRadioJson>? _logger;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private ContenidoArchivo? _contenido;

    /// <summary>
    /// Crea el repositorio.
    /// </summary>
    /// <param name="ruta">Ruta completa del archivo de perfiles.</param>
    /// <param name="logger">Registro (opcional).</param>
    public RepositorioPerfilesRadioJson(string ruta, ILogger<RepositorioPerfilesRadioJson>? logger = null)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("La ruta es obligatoria.", nameof(ruta)) : ruta;
        _logger = logger;
    }

    /// <summary>Ruta del archivo.</summary>
    public string Ruta => _ruta;

    /// <inheritdoc />
    public async Task<IReadOnlyList<PerfilRadio>> ListarAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return Cargar().Perfiles.ToList();
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task<PerfilRadio?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return Cargar().Perfiles.FirstOrDefault(p => p.Id == id);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task GuardarAsync(PerfilRadio perfil, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(perfil);

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ContenidoArchivo contenido = Cargar();
            int indice = contenido.Perfiles.FindIndex(p => p.Id == perfil.Id);
            if (indice >= 0)
            {
                contenido.Perfiles[indice] = perfil;
            }
            else
            {
                contenido.Perfiles.Add(perfil);
            }

            Escribir(contenido);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ContenidoArchivo contenido = Cargar();
            int eliminados = contenido.Perfiles.RemoveAll(p => p.Id == id);
            if (contenido.ActivoId == id)
            {
                contenido.ActivoId = null;
            }

            if (eliminados > 0)
            {
                Escribir(contenido);
            }

            return eliminados > 0;
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task<Guid?> ObtenerActivoAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ContenidoArchivo contenido = Cargar();
            return contenido.ActivoId is { } activo && contenido.Perfiles.Any(p => p.Id == activo) ? activo : null;
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task EstablecerActivoAsync(Guid? id, CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ContenidoArchivo contenido = Cargar();
            if (id.HasValue && !contenido.Perfiles.Any(p => p.Id == id.Value))
            {
                throw new InvalidOperationException("El perfil indicado no existe.");
            }

            contenido.ActivoId = id;
            Escribir(contenido);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>True si ya se hizo la migracion de la configuracion anterior (para no repetirla aunque se borren todos los perfiles).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si ya se migro.</returns>
    public async Task<bool> MigracionRealizadaAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ContenidoArchivo contenido = Cargar();
            return contenido.MigracionRealizada || contenido.Perfiles.Count > 0;
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Anota que la migracion ya se hizo.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    public async Task MarcarMigracionRealizadaAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ContenidoArchivo contenido = Cargar();
            contenido.MigracionRealizada = true;
            Escribir(contenido);
        }
        finally
        {
            _candado.Release();
        }
    }

    private ContenidoArchivo Cargar()
    {
        if (_contenido is not null)
        {
            return _contenido;
        }

        _contenido = LeerDeDisco();
        return _contenido;
    }

    private ContenidoArchivo LeerDeDisco()
    {
        try
        {
            if (!File.Exists(_ruta))
            {
                return new ContenidoArchivo();
            }

            ContenidoArchivo? leido = JsonSerializer.Deserialize<ContenidoArchivo>(ConReintentos(() => File.ReadAllText(_ruta)), _opciones);
            if (leido is null || leido.Version > VersionArchivo)
            {
                throw new JsonException("Version o contenido no soportado.");
            }

            leido.Perfiles ??= new List<PerfilRadio>();
            return leido;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Un fallo de E/S que persiste tras los reintentos NO significa que el archivo este corrupto: no se aparta
            // ni se empieza de cero (se perderian los perfiles); se propaga para que el llamador lo vea.
            _logger?.LogError(ex, "El archivo de perfiles de radio no se pudo leer por un error de entrada y salida.");
            throw;
        }
        catch (JsonException ex)
        {
            _logger?.LogError(ex, "El archivo de perfiles de radio no se pudo leer; se aparta y se empieza de cero.");
            ApartarArchivoCorrupto();
            return new ContenidoArchivo();
        }
    }

    private void ApartarArchivoCorrupto()
    {
        try
        {
            if (File.Exists(_ruta))
            {
                File.Move(_ruta, _ruta + ".corrupto-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"), overwrite: true);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo apartar el archivo de perfiles corrupto.");
        }
    }

    private void Escribir(ContenidoArchivo contenido)
    {
        string? carpeta = Path.GetDirectoryName(_ruta);
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        contenido.Version = VersionArchivo;
        string temporal = _ruta + ".tmp";
        string texto = JsonSerializer.Serialize(contenido, _opciones);
        ConReintentos(() =>
        {
            File.WriteAllText(temporal, texto);
            File.Move(temporal, _ruta, overwrite: true);
            return true;
        });
    }

    /// <summary>
    /// Ejecuta una operacion de archivo reintentando ante bloqueos transitorios (antivirus, indexador, otro proceso),
    /// causa raiz del test fragil <c>EscriturasConcurrentes_NoPierdenPerfiles</c>.
    /// </summary>
    private static T ConReintentos<T>(Func<T> operacion)
    {
        const int MaximoIntentos = 8;
        for (int intento = 1; ; intento++)
        {
            try
            {
                return operacion();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && intento < MaximoIntentos)
            {
                Thread.Sleep(40 * intento);
            }
        }
    }

    private sealed class ContenidoArchivo
    {
        public int Version { get; set; } = VersionArchivo;

        public Guid? ActivoId { get; set; }

        public bool MigracionRealizada { get; set; }

        public List<PerfilRadio> Perfiles { get; set; } = new();
    }
}
