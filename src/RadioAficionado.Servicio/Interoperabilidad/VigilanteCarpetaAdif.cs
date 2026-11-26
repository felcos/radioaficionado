using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Servicio.Interoperabilidad;

/// <summary>Resumen de la importacion de un fichero de la carpeta vigilada.</summary>
/// <param name="Fichero">Nombre del fichero.</param>
/// <param name="Hora">Momento de la importacion.</param>
/// <param name="Nuevos">Contactos nuevos.</param>
/// <param name="Duplicados">Contactos duplicados.</param>
/// <param name="Rechazados">Contactos rechazados.</param>
/// <param name="Error">Motivo si el fichero no se pudo leer.</param>
public sealed record ResumenFicheroVigilado(string Fichero, DateTimeOffset Hora, int Nuevos, int Duplicados, int Rechazados, string? Error);

/// <summary>
/// Vigila una carpeta de ADIF para los loggers que solo escriben ficheros: cada fichero nuevo se importa UNA sola vez (se recuerda
/// su huella) y se guarda el resumen de nuevos, duplicados y rechazados. Espera a que el fichero deje de crecer antes de leerlo.
/// Desactivado por defecto.
/// </summary>
public sealed class VigilanteCarpetaAdif : BackgroundService
{
    private const long MaximoBytesFichero = 20L * 1024 * 1024;
    private static readonly TimeSpan _intervalo = TimeSpan.FromSeconds(15);

    private readonly ProveedorAjustesInterop _ajustes;
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<VigilanteCarpetaAdif> _logger;
    private readonly string _rutaEstado;
    private readonly object _candado = new();
    private readonly Dictionary<string, long> _tamanoAnterior = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ResumenFicheroVigilado> _resumenes = new();
    private HashSet<string>? _importados;

    /// <summary>Crea el vigilante.</summary>
    /// <param name="ajustes">Ajustes de interoperabilidad.</param>
    /// <param name="ambitos">Fabrica de ambitos.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="rutaEstado">Fichero donde se recuerdan las huellas importadas (por defecto, en la carpeta de datos del usuario).</param>
    public VigilanteCarpetaAdif(ProveedorAjustesInterop ajustes, IServiceScopeFactory ambitos, ILogger<VigilanteCarpetaAdif> logger, string? rutaEstado = null)
    {
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _ambitos = ambitos ?? throw new ArgumentNullException(nameof(ambitos));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _rutaEstado = rutaEstado ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado", "adif-importados.json");
    }

    /// <summary>Ultimos resumenes (los mas recientes primero).</summary>
    public IReadOnlyList<ResumenFicheroVigilado> Resumenes()
    {
        lock (_candado)
        {
            return _resumenes.OrderByDescending(r => r.Hora).ToList();
        }
    }

    /// <summary>Revisa la carpeta una vez. Publico para poder probarlo sin esperar al temporizador.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de ficheros importados en esta pasada.</returns>
    public async Task<int> EscanearAsync(CancellationToken ct)
    {
        ConfiguracionAdifInterop config = _ajustes.Interop.Adif;
        if (!config.VigilanciaActiva || string.IsNullOrWhiteSpace(config.CarpetaVigilada) || !Directory.Exists(config.CarpetaVigilada))
        {
            return 0;
        }

        int importados = 0;
        IEnumerable<string> ficheros = Directory.EnumerateFiles(config.CarpetaVigilada)
            .Where(f => f.EndsWith(".adi", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".adif", StringComparison.OrdinalIgnoreCase))
            .Take(200);

        foreach (string ruta in ficheros)
        {
            ct.ThrowIfCancellationRequested();
            FileInfo info = new(ruta);
            if (info.Length == 0 || info.Length > MaximoBytesFichero)
            {
                continue;
            }

            // El fichero debe haber dejado de crecer desde la pasada anterior.
            if (!_tamanoAnterior.TryGetValue(ruta, out long anterior) || anterior != info.Length)
            {
                _tamanoAnterior[ruta] = info.Length;
                continue;
            }

            byte[] contenido;
            try
            {
                contenido = await File.ReadAllBytesAsync(ruta, ct).ConfigureAwait(false);
            }
            catch (IOException)
            {
                continue;
            }

            string huella = Convert.ToHexString(SHA256.HashData(contenido));
            HashSet<string> vistos = await CargarImportadosAsync(ct).ConfigureAwait(false);
            if (vistos.Contains(huella))
            {
                continue;
            }

            ResumenFicheroVigilado resumen = await ImportarAsync(Path.GetFileName(ruta), Encoding.UTF8.GetString(contenido), config, ct).ConfigureAwait(false);
            lock (_candado)
            {
                _resumenes.Add(resumen);
                if (_resumenes.Count > 20)
                {
                    _resumenes.RemoveAt(0);
                }
            }

            vistos.Add(huella);
            await GuardarImportadosAsync(vistos, ct).ConfigureAwait(false);
            importados++;
        }

        return importados;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _ajustes.RecargarAsync(stoppingToken).ConfigureAwait(false);
        using PeriodicTimer temporizador = new(_intervalo);
        try
        {
            while (await temporizador.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await EscanearAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Error al revisar la carpeta de ADIF vigilada.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }
    }

    private async Task<ResumenFicheroVigilado> ImportarAsync(string nombre, string texto, ConfiguracionAdifInterop config, CancellationToken ct)
    {
        try
        {
            using IServiceScope ambito = _ambitos.CreateScope();
            IServicioImportacionContactos importador = ambito.ServiceProvider.GetRequiredService<IServicioImportacionContactos>();
            ResumenImportacion resumen = await importador.ImportarAdifAsync(texto, "adif", config.Perfil, TimeSpan.FromMinutes(config.ToleranciaDuplicadoMin), ct).ConfigureAwait(false);
            return new ResumenFicheroVigilado(nombre, DateTimeOffset.UtcNow, resumen.Nuevos, resumen.Duplicados, resumen.Rechazados, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No se pudo importar el fichero ADIF {Fichero}.", nombre);
            return new ResumenFicheroVigilado(nombre, DateTimeOffset.UtcNow, 0, 0, 0, "no se pudo leer el fichero");
        }
    }

    private async Task<HashSet<string>> CargarImportadosAsync(CancellationToken ct)
    {
        if (_importados is not null)
        {
            return _importados;
        }

        _importados = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (File.Exists(_rutaEstado))
            {
                string json = await File.ReadAllTextAsync(_rutaEstado, ct).ConfigureAwait(false);
                string[]? huellas = JsonSerializer.Deserialize<string[]>(json);
                if (huellas is not null)
                {
                    foreach (string huella in huellas.Take(5000))
                    {
                        _importados.Add(huella);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            _logger.LogWarning(ex, "No se pudo leer el registro de ficheros ADIF ya importados.");
        }

        return _importados;
    }

    private async Task GuardarImportadosAsync(HashSet<string> huellas, CancellationToken ct)
    {
        try
        {
            string? carpeta = Path.GetDirectoryName(_rutaEstado);
            if (!string.IsNullOrEmpty(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            await File.WriteAllTextAsync(_rutaEstado, JsonSerializer.Serialize(huellas.TakeLast(5000)), ct).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "No se pudo guardar el registro de ficheros ADIF importados.");
        }
    }
}
