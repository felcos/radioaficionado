using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Hamlib;

/// <summary>
/// Catalogo de radios: lo pide al motor (<c>rigctl -l</c>), guarda la ultima copia valida junto con la version del motor
/// y, si el motor no esta o falla, usa la copia o, como ultimo recurso, los 41 modelos del respaldo nativo.
/// </summary>
public sealed class ServicioCatalogoRadios : ICatalogoRadios
{
    private static readonly JsonSerializerOptions _opcionesJson = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IProveedorSalidaHamlib _proveedor;
    private readonly string _rutaCopia;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioCatalogoRadios>? _logger;
    private readonly SemaphoreSlim _semaforo = new(1, 1);
    private readonly Dictionary<int, CapacidadesModelo> _capacidades = new();
    private CatalogoRadios? _enMemoria;

    /// <summary>
    /// Crea el servicio de catalogo.
    /// </summary>
    /// <param name="proveedor">Fuente de la salida de Hamlib.</param>
    /// <param name="rutaCopia">Ruta del archivo donde se guarda la ultima copia valida.</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    /// <param name="logger">Registro (opcional).</param>
    public ServicioCatalogoRadios(
        IProveedorSalidaHamlib proveedor,
        string rutaCopia,
        TimeProvider? reloj = null,
        ILogger<ServicioCatalogoRadios>? logger = null)
    {
        _proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
        _rutaCopia = string.IsNullOrWhiteSpace(rutaCopia) ? throw new ArgumentException("La ruta de la copia es obligatoria.", nameof(rutaCopia)) : rutaCopia;
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<CatalogoRadios> ObtenerAsync(bool forzarActualizacion = false, CancellationToken ct = default)
    {
        await _semaforo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_enMemoria is not null && !forzarActualizacion && _enMemoria.Origen == OrigenCatalogo.Motor)
            {
                return _enMemoria;
            }

            CatalogoRadios? delMotor = await IntentarDelMotorAsync(ct).ConfigureAwait(false);
            if (delMotor is not null)
            {
                _enMemoria = delMotor;
                return delMotor;
            }

            CatalogoRadios? copia = LeerCopia();
            if (copia is not null)
            {
                _enMemoria = copia;
                return copia;
            }

            _enMemoria = new CatalogoRadios(EquivalenciasModeloRadio.ModelosDelRespaldo(), OrigenCatalogo.Respaldo, null, null);
            return _enMemoria;
        }
        finally
        {
            _semaforo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<CapacidadesModelo?> ObtenerCapacidadesAsync(int idHamlib, CancellationToken ct = default)
    {
        if (idHamlib <= 0)
        {
            return null;
        }

        await _semaforo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_capacidades.TryGetValue(idHamlib, out CapacidadesModelo? guardadas))
            {
                return guardadas;
            }

            if (!_proveedor.Disponible)
            {
                return null;
            }

            try
            {
                string volcado = await _proveedor.VolcarCapacidadesAsync(idHamlib, ct).ConfigureAwait(false);
                CapacidadesModelo capacidades = ParserCapacidadesHamlib.Parsear(volcado, idHamlib);
                _capacidades[idHamlib] = capacidades;
                return capacidades;
            }
            catch (Exception ex) when (ex is FormatoHamlibInesperadoException or IOException or TimeoutException or InvalidOperationException)
            {
                _logger?.LogWarning(ex, "No se pudieron leer las capacidades del modelo {IdHamlib}.", idHamlib);
                return null;
            }
        }
        finally
        {
            _semaforo.Release();
        }
    }

    private async Task<CatalogoRadios?> IntentarDelMotorAsync(CancellationToken ct)
    {
        if (!_proveedor.Disponible)
        {
            return null;
        }

        try
        {
            string texto = await _proveedor.ListarModelosAsync(ct).ConfigureAwait(false);
            ResultadoParseoCatalogo resultado = ParserCatalogoHamlib.Parsear(texto);
            string? version = await _proveedor.ObtenerVersionAsync(ct).ConfigureAwait(false);

            if (resultado.LineasIgnoradas > 0)
            {
                _logger?.LogWarning("El listado de modelos tenia {Lineas} lineas sin interpretar.", resultado.LineasIgnoradas);
            }

            List<ModeloCatalogo> modelos = resultado.Modelos
                .Select(m => m with { ModeloNativo = EquivalenciasModeloRadio.ObtenerPorIdHamlib(m.IdHamlib)?.Nativo.ToString() })
                .ToList();

            CatalogoRadios catalogo = new(modelos, OrigenCatalogo.Motor, version, _reloj.GetUtcNow());
            GuardarCopia(catalogo);
            return catalogo;
        }
        catch (Exception ex) when (ex is FormatoHamlibInesperadoException or IOException or TimeoutException or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            _logger?.LogWarning(ex, "No se pudo obtener el catalogo del motor; se usara la ultima copia valida.");
            return null;
        }
    }

    private void GuardarCopia(CatalogoRadios catalogo)
    {
        try
        {
            string? carpeta = Path.GetDirectoryName(_rutaCopia);
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            CopiaCatalogo copia = new(catalogo.VersionMotor, catalogo.FechaObtencion ?? _reloj.GetUtcNow(), catalogo.Modelos.ToList());
            string temporal = _rutaCopia + ".tmp";
            File.WriteAllText(temporal, JsonSerializer.Serialize(copia, _opcionesJson));
            File.Move(temporal, _rutaCopia, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo guardar la copia del catalogo en {Ruta}.", _rutaCopia);
        }
    }

    private CatalogoRadios? LeerCopia()
    {
        try
        {
            if (!File.Exists(_rutaCopia))
            {
                return null;
            }

            CopiaCatalogo? copia = JsonSerializer.Deserialize<CopiaCatalogo>(File.ReadAllText(_rutaCopia), _opcionesJson);
            if (copia is null || copia.Modelos.Count == 0 || copia.Modelos.Any(m => m.IdHamlib <= 0 || string.IsNullOrWhiteSpace(m.Fabricante)))
            {
                return null;
            }

            return new CatalogoRadios(copia.Modelos, OrigenCatalogo.CopiaLocal, copia.VersionMotor, copia.Fecha);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "La copia del catalogo no es valida y se ignora.");
            return null;
        }
    }

    private sealed record CopiaCatalogo(string? VersionMotor, DateTimeOffset Fecha, List<ModeloCatalogo> Modelos);
}
