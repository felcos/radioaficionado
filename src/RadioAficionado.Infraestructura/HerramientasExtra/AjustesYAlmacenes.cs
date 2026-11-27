using System.Text.Json;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Infraestructura.HerramientasExtra;

/// <summary>Ajustes de las herramientas externas opcionales (SatDump y simulador NEC). Todo desactivado hasta que el usuario lo configura.</summary>
public sealed class AjustesHerramientasExternas
{
    /// <summary>Ruta absoluta de SatDump elegida por el usuario.</summary>
    public string? RutaSatDump { get; set; }

    /// <summary>True si el usuario acepto la licencia de SatDump (GPL-3.0) al activarlo.</summary>
    public bool LicenciaSatDumpAceptada { get; set; }

    /// <summary>Carpeta de salida de las recepciones (null: carpeta de datos de la aplicacion).</summary>
    public string? CarpetaSalidaSatDump { get; set; }

    /// <summary>Dias que se conservan las salidas de SatDump (0: no limpiar).</summary>
    public int DiasConservarSalidas { get; set; } = 14;

    /// <summary>Fuente SDR que se pasa a SatDump.</summary>
    public string FuenteSatDump { get; set; } = "rtlsdr";

    /// <summary>Ganancia del SDR (null: la del perfil).</summary>
    public int? GananciaSatDump { get; set; }

    /// <summary>Ruta absoluta del simulador NEC (por ejemplo nec2c).</summary>
    public string? RutaNec { get; set; }

    /// <summary>True si el usuario acepto la licencia del simulador.</summary>
    public bool LicenciaNecAceptada { get; set; }

    /// <summary>Tiempo maximo de una simulacion, en segundos.</summary>
    public int TiempoMaximoNecSegundos { get; set; } = 60;

    /// <summary>Crea una copia independiente.</summary>
    /// <returns>Copia.</returns>
    public AjustesHerramientasExternas Clonar() => (AjustesHerramientasExternas)MemberwiseClone();
}

/// <summary>Repositorio de los ajustes en un fichero JSON local (no en la BD).</summary>
public sealed class RepositorioAjustesHerramientas
{
    private static readonly JsonSerializerOptions Opciones = new() { WriteIndented = true };
    private readonly string _ruta;
    private readonly object _bloqueo = new();
    private AjustesHerramientasExternas? _actual;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="ruta">Ruta del fichero JSON.</param>
    public RepositorioAjustesHerramientas(string ruta)
    {
        _ruta = ruta ?? throw new ArgumentNullException(nameof(ruta));
    }

    /// <summary>Ajustes actuales (una copia; un fichero ilegible devuelve los valores por defecto).</summary>
    public AjustesHerramientasExternas Actual
    {
        get
        {
            lock (_bloqueo)
            {
                _actual ??= Leer();
                return _actual.Clonar();
            }
        }
    }

    /// <summary>Guarda nuevos ajustes.</summary>
    /// <param name="ajustes">Ajustes.</param>
    public void Guardar(AjustesHerramientasExternas ajustes)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        lock (_bloqueo)
        {
            _actual = ajustes.Clonar();
            string? carpeta = Path.GetDirectoryName(_ruta);
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            File.WriteAllText(_ruta, JsonSerializer.Serialize(_actual, Opciones));
        }
    }

    private AjustesHerramientasExternas Leer()
    {
        try
        {
            if (File.Exists(_ruta))
            {
                return JsonSerializer.Deserialize<AjustesHerramientasExternas>(File.ReadAllText(_ruta)) ?? new AjustesHerramientasExternas();
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Fichero ilegible: se arranca con los valores por defecto (todo desactivado).
        }

        return new AjustesHerramientasExternas();
    }
}

/// <summary>Almacen de calculos guardados en un fichero JSON local de configuracion (no en la BD).</summary>
public sealed class AlmacenCalculosJson : IAlmacenCalculos
{
    private static readonly JsonSerializerOptions Opciones = new() { WriteIndented = true };
    private readonly string _ruta;
    private readonly SemaphoreSlim _bloqueo = new(1, 1);

    /// <summary>Crea el almacen.</summary>
    /// <param name="ruta">Ruta del fichero JSON.</param>
    public AlmacenCalculosJson(string ruta)
    {
        _ruta = ruta ?? throw new ArgumentNullException(nameof(ruta));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CalculoGuardado>> ListarAsync(CancellationToken ct)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return (await LeerAsync(ct).ConfigureAwait(false)).OrderByDescending(c => c.Fecha).ToList().AsReadOnly();
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task GuardarAsync(CalculoGuardado calculo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(calculo);
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<CalculoGuardado> lista = await LeerAsync(ct).ConfigureAwait(false);
            lista.RemoveAll(c => c.Id == calculo.Id);
            lista.Add(calculo);
            await EscribirAsync(lista, ct).ConfigureAwait(false);
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> EliminarAsync(Guid id, CancellationToken ct)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<CalculoGuardado> lista = await LeerAsync(ct).ConfigureAwait(false);
            int quitados = lista.RemoveAll(c => c.Id == id);
            if (quitados > 0)
            {
                await EscribirAsync(lista, ct).ConfigureAwait(false);
            }

            return quitados > 0;
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    private async Task<List<CalculoGuardado>> LeerAsync(CancellationToken ct)
    {
        try
        {
            if (File.Exists(_ruta))
            {
                string json = await File.ReadAllTextAsync(_ruta, ct).ConfigureAwait(false);
                return JsonSerializer.Deserialize<List<CalculoGuardado>>(json) ?? new List<CalculoGuardado>();
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // Fichero ilegible: se empieza con la lista vacia (el fichero malo se sobrescribe al guardar).
        }

        return new List<CalculoGuardado>();
    }

    private async Task EscribirAsync(List<CalculoGuardado> lista, CancellationToken ct)
    {
        string? carpeta = Path.GetDirectoryName(_ruta);
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        await File.WriteAllTextAsync(_ruta, JsonSerializer.Serialize(lista, Opciones), ct).ConfigureAwait(false);
    }
}

/// <summary>Proveedor del catalogo de cables que fusiona el fichero editable del usuario y lo recarga cuando cambia.</summary>
public sealed class ProveedorCatalogoCables
{
    private readonly string _ruta;
    private readonly object _bloqueo = new();
    private DateTime _ultimaEscritura = DateTime.MinValue;
    private CatalogoCables _catalogo = CatalogoCables.PorDefecto;
    private IReadOnlyList<string> _errores = Array.Empty<string>();

    /// <summary>Crea el proveedor.</summary>
    /// <param name="ruta">Ruta del fichero <c>cables-usuario.json</c> (puede no existir).</param>
    public ProveedorCatalogoCables(string ruta)
    {
        _ruta = ruta ?? throw new ArgumentNullException(nameof(ruta));
    }

    /// <summary>Ruta del fichero editable por el usuario.</summary>
    public string Ruta => _ruta;

    /// <summary>Devuelve el catalogo vigente y los errores del fichero del usuario (vacio si todo bien).</summary>
    /// <param name="errores">Codigos de los cables descartados.</param>
    /// <returns>Catalogo de serie fusionado con el del usuario.</returns>
    public CatalogoCables Obtener(out IReadOnlyList<string> errores)
    {
        lock (_bloqueo)
        {
            DateTime escritura = File.Exists(_ruta) ? File.GetLastWriteTimeUtc(_ruta) : DateTime.MinValue;
            if (escritura != _ultimaEscritura)
            {
                _ultimaEscritura = escritura;
                if (escritura == DateTime.MinValue)
                {
                    _catalogo = CatalogoCables.PorDefecto;
                    _errores = Array.Empty<string>();
                }
                else
                {
                    string json;
                    try
                    {
                        json = File.ReadAllText(_ruta);
                    }
                    catch (IOException)
                    {
                        json = string.Empty;
                    }

                    _catalogo = CatalogoCables.PorDefecto.ConPersonalizados(json, out IReadOnlyList<string> errs);
                    _errores = errs;
                }
            }

            errores = _errores;
            return _catalogo;
        }
    }
}
