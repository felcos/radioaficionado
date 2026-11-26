using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Servicio.Satelites;

/// <summary>Repositorio de los ajustes de seguimiento (un archivo JSON en la carpeta de datos del Servicio).</summary>
public interface IRepositorioAjustesSeguimiento
{
    /// <summary>Ajustes actuales (copia en memoria, siempre disponible).</summary>
    ConfiguracionSeguimiento Actual { get; }

    /// <summary>Se produce al guardar nuevos ajustes.</summary>
    event EventHandler? Cambiado;

    /// <summary>Valida y guarda unos ajustes nuevos.</summary>
    /// <param name="ajustes">Ajustes a guardar.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lista de campos invalidos (vacia si se guardo).</returns>
    Task<IReadOnlyList<string>> GuardarAsync(ConfiguracionSeguimiento ajustes, CancellationToken ct = default);
}

/// <summary>Registro persistente de los resumenes de pasos seguidos.</summary>
public interface IRegistroPasosSeguidos
{
    /// <summary>Anade un resumen.</summary>
    /// <param name="resumen">Resumen del paso.</param>
    /// <param name="ct">Token de cancelacion.</param>
    Task RegistrarAsync(ResumenPasoSeguido resumen, CancellationToken ct = default);

    /// <summary>Lista los ultimos resumenes, del mas reciente al mas antiguo.</summary>
    /// <param name="maximo">Numero maximo de resumenes.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resumenes.</returns>
    Task<IReadOnlyList<ResumenPasoSeguido>> ListarAsync(int maximo, CancellationToken ct = default);
}

/// <summary>Ajustes de seguimiento en <c>seguimiento-satelites.json</c> con escritura atomica.</summary>
public sealed class RepositorioAjustesSeguimientoJson : IRepositorioAjustesSeguimiento
{
    private static readonly JsonSerializerOptions _opciones = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _ruta;
    private readonly ILogger<RepositorioAjustesSeguimientoJson>? _logger;
    private readonly SemaphoreSlim _candado = new(1, 1);

    /// <summary>Crea el repositorio y carga el archivo si existe.</summary>
    /// <param name="ruta">Ruta del archivo.</param>
    /// <param name="logger">Registro opcional.</param>
    public RepositorioAjustesSeguimientoJson(string ruta, ILogger<RepositorioAjustesSeguimientoJson>? logger = null)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("La ruta es obligatoria.", nameof(ruta)) : ruta;
        _logger = logger;
        Actual = Cargar();
    }

    /// <inheritdoc />
    public ConfiguracionSeguimiento Actual { get; private set; }

    /// <inheritdoc />
    public event EventHandler? Cambiado;

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GuardarAsync(ConfiguracionSeguimiento ajustes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        ajustes.Rotor ??= new PerfilRotor();
        ajustes.Rotor.Limites ??= new LimitesRotor();
        ajustes.Favoritos ??= new List<FavoritoSatelite>();
        IReadOnlyList<string> errores = ajustes.Validar();
        if (errores.Count > 0)
        {
            return errores;
        }

        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
            if (!string.IsNullOrEmpty(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            string temporal = _ruta + ".tmp";
            await File.WriteAllTextAsync(temporal, JsonSerializer.Serialize(ajustes, _opciones), ct).ConfigureAwait(false);
            if (File.Exists(_ruta))
            {
                File.Replace(temporal, _ruta, null);
            }
            else
            {
                File.Move(temporal, _ruta);
            }

            Actual = ajustes;
        }
        finally
        {
            _candado.Release();
        }

        Cambiado?.Invoke(this, EventArgs.Empty);
        return Array.Empty<string>();
    }

    private ConfiguracionSeguimiento Cargar()
    {
        try
        {
            if (File.Exists(_ruta))
            {
                ConfiguracionSeguimiento? leido = JsonSerializer.Deserialize<ConfiguracionSeguimiento>(File.ReadAllText(_ruta), _opciones);
                if (leido is not null)
                {
                    leido.Rotor ??= new PerfilRotor();
                    leido.Rotor.Limites ??= new LimitesRotor();
                    leido.Favoritos ??= new List<FavoritoSatelite>();
                    return leido.Validar().Count == 0 ? leido : new ConfiguracionSeguimiento();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "No se pudieron leer los ajustes de seguimiento {Ruta}; se usan los valores por defecto.", _ruta);
        }

        return new ConfiguracionSeguimiento();
    }
}

/// <summary>Resumenes de pasos en <c>pasos-seguidos.json</c> (ultimos 200).</summary>
public sealed class RegistroPasosSeguidosJson : IRegistroPasosSeguidos
{
    private const int Maximo = 200;
    private static readonly JsonSerializerOptions _opciones = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _ruta;
    private readonly SemaphoreSlim _candado = new(1, 1);

    /// <summary>Crea el registro.</summary>
    /// <param name="ruta">Ruta del archivo.</param>
    public RegistroPasosSeguidosJson(string ruta)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("La ruta es obligatoria.", nameof(ruta)) : ruta;
    }

    /// <inheritdoc />
    public async Task RegistrarAsync(ResumenPasoSeguido resumen, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(resumen);
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<ResumenPasoSeguido> lista = Leer();
            lista.Insert(0, resumen);
            if (lista.Count > Maximo)
            {
                lista.RemoveRange(Maximo, lista.Count - Maximo);
            }

            string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
            if (!string.IsNullOrEmpty(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            string temporal = _ruta + ".tmp";
            await File.WriteAllTextAsync(temporal, JsonSerializer.Serialize(lista, _opciones), ct).ConfigureAwait(false);
            if (File.Exists(_ruta))
            {
                File.Replace(temporal, _ruta, null);
            }
            else
            {
                File.Move(temporal, _ruta);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // El resumen es informativo: un fallo de disco no debe afectar al seguimiento.
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ResumenPasoSeguido>> ListarAsync(int maximo, CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return Leer().Take(Math.Clamp(maximo, 1, Maximo)).ToList();
        }
        finally
        {
            _candado.Release();
        }
    }

    private List<ResumenPasoSeguido> Leer()
    {
        try
        {
            if (File.Exists(_ruta))
            {
                return JsonSerializer.Deserialize<List<ResumenPasoSeguido>>(File.ReadAllText(_ruta), _opciones) ?? new List<ResumenPasoSeguido>();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // Archivo ilegible: se empieza de nuevo.
        }

        return new List<ResumenPasoSeguido>();
    }
}
