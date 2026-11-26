using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Infraestructura.Ptt;

/// <summary>
/// Historial de transmisiones en un archivo JSON Lines local (<c>transmisiones.jsonl</c>): una linea por transmision, ultimas 500 visibles,
/// archivo limitado a 10 MB (al pasarse se reescribe con las ultimas 500).
/// </summary>
/// <remarks>
/// <para>No contiene datos de acceso ni identificadores de cliente (solo la etiqueta del origen: <c>local</c>, <c>web</c>, <c>movil</c>, <c>proxy</c>,
/// <c>interno</c>, <c>radio</c>). Registrar nunca lanza: un fallo de disco no puede dejar de liberar el PTT.</para>
/// </remarks>
public sealed class RegistroTransmisionesJsonl : IRegistroTransmisiones
{
    /// <summary>Numero maximo de transmisiones visibles.</summary>
    public const int MaximoVisibles = 500;

    private const long TamanoMaximoBytes = 10L * 1024 * 1024;

    private static readonly JsonSerializerOptions _opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _ruta;
    private readonly ILogger<RegistroTransmisionesJsonl>? _logger;
    private readonly object _candado = new();
    private List<RegistroTransmision>? _cache;

    /// <summary>Crea el registro.</summary>
    /// <param name="ruta">Ruta completa del archivo.</param>
    /// <param name="logger">Registro (opcional).</param>
    public RegistroTransmisionesJsonl(string ruta, ILogger<RegistroTransmisionesJsonl>? logger = null)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("La ruta es obligatoria.", nameof(ruta)) : ruta;
        _logger = logger;
    }

    /// <summary>Ruta del archivo.</summary>
    public string Ruta => _ruta;

    /// <inheritdoc />
    public void Registrar(RegistroTransmision registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        try
        {
            lock (_candado)
            {
                List<RegistroTransmision> cache = Cargar();
                cache.Add(registro);
                if (cache.Count > MaximoVisibles)
                {
                    cache.RemoveRange(0, cache.Count - MaximoVisibles);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_ruta))!);
                File.AppendAllText(_ruta, JsonSerializer.Serialize(registro, _opciones) + "\n", Encoding.UTF8);

                if (new FileInfo(_ruta).Length > TamanoMaximoBytes)
                {
                    Reescribir(cache);
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo anotar la transmision en el historial.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<RegistroTransmision> Ultimas(int maximo = MaximoVisibles)
    {
        int limite = Math.Clamp(maximo, 1, MaximoVisibles);
        lock (_candado)
        {
            return Cargar().OrderByDescending(r => r.Inicio).Take(limite).ToList();
        }
    }

    /// <inheritdoc />
    public string ExportarCsv()
    {
        StringBuilder sb = new();
        sb.AppendLine("inicio_utc,duracion_ms,metodo,origen,causa");
        foreach (RegistroTransmision r in Ultimas())
        {
            sb.Append(r.Inicio.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)).Append(',')
              .Append(r.DuracionMs.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(r.Metodo).Append(',')
              .Append(Limpiar(r.Origen)).Append(',')
              .Append(r.Causa).AppendLine();
        }

        return sb.ToString();
    }

    private static string Limpiar(string texto)
    {
        // El origen es una etiqueta propia, pero se neutraliza de todos modos (separadores y formulas de hoja de calculo).
        string limpio = new(texto.Where(c => !char.IsControl(c) && c != ',' && c != '"').ToArray());
        return limpio.Length > 0 && "=+-@".Contains(limpio[0], StringComparison.Ordinal) ? "'" + limpio : limpio;
    }

    // Debe llamarse con el candado tomado.
    private List<RegistroTransmision> Cargar()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        List<RegistroTransmision> lista = new();
        try
        {
            if (File.Exists(_ruta))
            {
                foreach (string linea in File.ReadLines(_ruta, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(linea))
                    {
                        continue;
                    }

                    try
                    {
                        RegistroTransmision? r = JsonSerializer.Deserialize<RegistroTransmision>(linea, _opciones);
                        if (r is not null)
                        {
                            lista.Add(r);
                        }
                    }
                    catch (JsonException)
                    {
                        // Una linea danada no invalida el resto del historial.
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "No se pudo leer el historial de transmisiones.");
        }

        if (lista.Count > MaximoVisibles)
        {
            lista.RemoveRange(0, lista.Count - MaximoVisibles);
        }

        _cache = lista;
        return lista;
    }

    private void Reescribir(List<RegistroTransmision> cache)
    {
        string temporal = _ruta + ".tmp";
        File.WriteAllLines(temporal, cache.Select(r => JsonSerializer.Serialize(r, _opciones)), Encoding.UTF8);
        File.Move(temporal, _ruta, overwrite: true);
    }
}

/// <summary>
/// Guarda el estado del modo bloqueo de PTT en un archivo JSON local (<c>bloqueo-ptt.json</c>), con escritura atomica.
/// </summary>
public sealed class AlmacenBloqueoPttJson : IAlmacenBloqueoPtt
{
    private readonly string _ruta;
    private readonly TimeProvider _reloj;
    private readonly ILogger<AlmacenBloqueoPttJson>? _logger;
    private readonly object _candado = new();

    /// <summary>Crea el almacen.</summary>
    /// <param name="ruta">Ruta completa del archivo.</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    /// <param name="logger">Registro (opcional).</param>
    public AlmacenBloqueoPttJson(string ruta, TimeProvider? reloj = null, ILogger<AlmacenBloqueoPttJson>? logger = null)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("La ruta es obligatoria.", nameof(ruta)) : ruta;
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    /// <inheritdoc />
    public bool Cargar()
    {
        lock (_candado)
        {
            try
            {
                if (!File.Exists(_ruta))
                {
                    return false;
                }

                using JsonDocument documento = JsonDocument.Parse(File.ReadAllText(_ruta, Encoding.UTF8));
                return documento.RootElement.TryGetProperty("bloqueado", out JsonElement valor) && valor.ValueKind == JsonValueKind.True;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // Archivo ilegible: se arranca desbloqueado pero se deja constancia.
                _logger?.LogWarning(ex, "No se pudo leer el estado del modo bloqueo de PTT; se asume desbloqueado.");
                return false;
            }
        }
    }

    /// <inheritdoc />
    public void Guardar(bool bloqueado, string origen)
    {
        lock (_candado)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_ruta))!);
                string json = JsonSerializer.Serialize(new { bloqueado, origen, fecha = _reloj.GetUtcNow() });
                string temporal = _ruta + ".tmp";
                File.WriteAllText(temporal, json, Encoding.UTF8);
                File.Move(temporal, _ruta, overwrite: true);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo guardar el estado del modo bloqueo de PTT.");
            }
        }
    }
}
