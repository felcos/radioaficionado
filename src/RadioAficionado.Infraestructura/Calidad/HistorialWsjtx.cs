using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Calidad;

namespace RadioAficionado.Infraestructura.Calidad;

/// <summary>Resultado de interpretar lineas del historial de WSJT-X.</summary>
/// <param name="Lineas">Lineas no vacias leidas.</param>
/// <param name="Validas">Lineas validas.</param>
/// <param name="MotivosDescarte">Descartes por motivo.</param>
public sealed record ResultadoParseoHistorial(int Lineas, IReadOnlyList<LineaHistorial> Validas, IReadOnlyDictionary<string, int> MotivosDescarte)
{
    /// <summary>Numero de lineas descartadas.</summary>
    public int Descartadas => MotivosDescarte.Values.Sum();
}

/// <summary>
/// Interpreta <c>ALL.TXT</c> y <c>ALL_WSPR.TXT</c> de WSJT-X: <c>YYMMDD_HHMMSS frecuenciaMHz Rx|Tx MODO snr dt frecuenciaAudio mensaje</c>.
/// </summary>
public static class ParserHistorialWsjtx
{
    private static readonly Regex _linea = new(
        @"^(?<fecha>\d{6}|\d{8})_(?<hora>\d{6})\s+(?<mhz>\d+(?:\.\d+)?)\s+(?<dir>Rx|Tx)\s+(?<modo>\S+)\s+(?<snr>-?\d+)\s+(?<dt>-?\d+(?:\.\d+)?)\s+(?<hz>\d+)\s*(?<msg>.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _marca = new(@"\s{2,}(a\d|\?)\s*$", RegexOptions.Compiled);

    private static readonly HashSet<string> _modos = new(StringComparer.Ordinal)
    {
        "FT8", "FT4", "FT2", "MSK144", "WSPR", "JT65", "JT9", "JT4", "Q65", "FST4", "FST4W", "ISCAT", "JS8", "QRA64", "FSK441", "JT6M", "JT44"
    };

    /// <summary>Interpreta las lineas, descartando con motivo las no validas.</summary>
    /// <param name="lineas">Lineas del fichero.</param>
    /// <returns>Lineas validas y recuento de descartes por motivo.</returns>
    public static ResultadoParseoHistorial Parsear(IEnumerable<string> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);

        List<LineaHistorial> validas = new();
        SortedDictionary<string, int> motivos = new(StringComparer.Ordinal);
        int total = 0;
        foreach (string cruda in lineas)
        {
            if (string.IsNullOrWhiteSpace(cruda))
            {
                continue;
            }

            total++;
            LineaHistorial? resultado = ParsearLinea(cruda, out string? motivo);
            if (resultado is null)
            {
                motivos[motivo ?? "formato_no_reconocido"] = motivos.GetValueOrDefault(motivo ?? "formato_no_reconocido") + 1;
            }
            else
            {
                validas.Add(resultado);
            }
        }

        return new ResultadoParseoHistorial(total, validas, motivos);
    }

    /// <summary>Interpreta una linea.</summary>
    /// <param name="linea">Linea del historial.</param>
    /// <param name="motivo">Motivo del descarte si no es valida.</param>
    /// <returns>La linea interpretada, o nulo si no es valida.</returns>
    public static LineaHistorial? ParsearLinea(string linea, out string? motivo)
    {
        motivo = null;
        Match m = _linea.Match(linea.Trim());
        if (!m.Success)
        {
            motivo = linea.TrimStart().StartsWith('<') ? "marca_interna_de_wsjtx" : "formato_no_reconocido";
            return null;
        }

        string fecha = m.Groups["fecha"].Value;
        string fecha6 = fecha.Length == 8 ? fecha[2..] : fecha;
        string hora = m.Groups["hora"].Value;
        string id = fecha6 + "_" + hora;
        if (!DateTime.TryParseExact(id, "yyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            motivo = "fecha_invalida";
            return null;
        }

        string modo = m.Groups["modo"].Value;
        if (!_modos.Contains(modo))
        {
            motivo = "modo_desconocido";
            return null;
        }

        if (!int.TryParse(m.Groups["snr"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int snr) || snr is < -60 or > 60)
        {
            motivo = "snr_fuera_de_rango";
            return null;
        }

        double dt = double.Parse(m.Groups["dt"].Value, CultureInfo.InvariantCulture);
        int hz = int.Parse(m.Groups["hz"].Value, CultureInfo.InvariantCulture);
        if (hz > 6000)
        {
            motivo = "frecuencia_de_audio_fuera_de_rango";
            return null;
        }

        string texto = _marca.Replace(m.Groups["msg"].Value, string.Empty).Trim();
        if (texto.Length == 0)
        {
            motivo = "mensaje_vacio";
            return null;
        }

        DireccionHistorial direccion = m.Groups["dir"].Value == "Rx" ? DireccionHistorial.Rx : DireccionHistorial.Tx;
        string? origen = direccion == DireccionHistorial.Tx ? IndicativoTransmisor(texto) : null;
        return new LineaHistorial(id, double.Parse(m.Groups["mhz"].Value, CultureInfo.InvariantCulture), direccion, modo, snr, dt, hz, texto, origen);
    }

    private static string? IndicativoTransmisor(string texto)
    {
        string[] palabras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (palabras.Length >= 3 && palabras[0] == "CQ")
        {
            // "CQ INDICATIVO LOCALIZADOR" o "CQ DX INDICATIVO LOCALIZADOR".
            return palabras.Length >= 4 && palabras[1].Length <= 4 && palabras[1].All(char.IsLetter) ? palabras[2] : palabras[1];
        }

        return palabras.Length >= 2 ? palabras[1] : null;
    }
}

/// <summary>Importa ficheros de historial de WSJT-X al almacen, con resumen de validas, descartadas y duplicadas.</summary>
public sealed class ImportadorHistorialWsjtx
{
    private readonly IAlmacenHistorialWsjtx _almacen;

    /// <summary>Crea el importador.</summary>
    /// <param name="almacen">Almacen de destino.</param>
    public ImportadorHistorialWsjtx(IAlmacenHistorialWsjtx almacen)
    {
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
    }

    /// <summary>Importa un flujo de texto (el contenido de un historial).</summary>
    /// <param name="contenido">Flujo de texto.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resumen de la importacion.</returns>
    public async Task<ResumenImportacion> ImportarAsync(Stream contenido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contenido);

        using StreamReader lector = new(contenido, Encoding.UTF8, true, 65536, leaveOpen: true);
        List<string> lineas = new();
        string? linea;
        while ((linea = await lector.ReadLineAsync(ct).ConfigureAwait(false)) is not null)
        {
            lineas.Add(linea);
        }

        return await ImportarLineasAsync(lineas, ct).ConfigureAwait(false);
    }

    /// <summary>Importa un fichero del disco (solo lectura).</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resumen de la importacion.</returns>
    public async Task<ResumenImportacion> ImportarFicheroAsync(string ruta, CancellationToken ct = default)
    {
        using FileStream flujo = new(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return await ImportarAsync(flujo, ct).ConfigureAwait(false);
    }

    /// <summary>Importa lineas ya leidas.</summary>
    /// <param name="lineas">Lineas.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resumen.</returns>
    public async Task<ResumenImportacion> ImportarLineasAsync(IReadOnlyList<string> lineas, CancellationToken ct = default)
    {
        ResultadoParseoHistorial parseo = ParserHistorialWsjtx.Parsear(lineas);
        (int nuevas, int duplicadas) = await _almacen.AgregarAsync(parseo.Validas, ct).ConfigureAwait(false);
        return new ResumenImportacion(parseo.Lineas, nuevas, parseo.Descartadas, duplicadas, parseo.MotivosDescarte);
    }
}

/// <summary>
/// Almacen del historial importado: un fichero JSON por lineas comprimido por mes (<c>AAAA-MM.jsonl.gz</c>) en la carpeta de datos.
/// Idempotente: importar dos veces el mismo fichero no duplica registros.
/// </summary>
public sealed class AlmacenHistorialWsjtxJson : IAlmacenHistorialWsjtx
{
    private readonly string _carpeta;
    private readonly SemaphoreSlim _bloqueo = new(1, 1);
    private readonly Dictionary<string, List<LineaHistorial>> _cache = new(StringComparer.Ordinal);

    /// <summary>Crea el almacen.</summary>
    /// <param name="carpeta">Carpeta de datos del historial.</param>
    public AlmacenHistorialWsjtxJson(string carpeta)
    {
        _carpeta = carpeta ?? throw new ArgumentNullException(nameof(carpeta));
    }

    private static string Mes(string idPeriodo) => "20" + idPeriodo[..4];

    private static string Clave(LineaHistorial l) =>
        string.Create(CultureInfo.InvariantCulture, $"{l.IdPeriodo}|{l.Direccion}|{l.Modo}|{l.FrecuenciaAudioHz}|{l.Snr}|{l.Texto}");

    private string Ruta(string mes) => Path.Combine(_carpeta, $"{mes[..4]}-{mes[4..]}.jsonl.gz");

    private async Task<List<LineaHistorial>> CargarMesAsync(string mes, CancellationToken ct)
    {
        if (_cache.TryGetValue(mes, out List<LineaHistorial>? cacheada))
        {
            return cacheada;
        }

        List<LineaHistorial> lista = new();
        string ruta = Ruta(mes);
        if (File.Exists(ruta))
        {
            await using FileStream archivo = File.OpenRead(ruta);
            await using GZipStream gz = new(archivo, CompressionMode.Decompress);
            using StreamReader lector = new(gz, Encoding.UTF8);
            string? linea;
            while ((linea = await lector.ReadLineAsync(ct).ConfigureAwait(false)) is not null)
            {
                if (linea.Length == 0)
                {
                    continue;
                }

                try
                {
                    LineaHistorial? l = JsonSerializer.Deserialize<LineaHistorial>(linea, InformeJson);
                    if (l is not null)
                    {
                        lista.Add(l);
                    }
                }
                catch (JsonException)
                {
                    // Linea corrupta del almacen: se ignora; el resto sigue siendo valido.
                }
            }
        }

        _cache[mes] = lista;
        return lista;
    }

    private static JsonSerializerOptions InformeJson { get; } = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private async Task GuardarMesAsync(string mes, List<LineaHistorial> lineas, CancellationToken ct)
    {
        Directory.CreateDirectory(_carpeta);
        string ruta = Ruta(mes);
        string temporal = ruta + ".tmp";
        await using (FileStream archivo = new(temporal, FileMode.Create, FileAccess.Write, FileShare.None))
        await using (GZipStream gz = new(archivo, CompressionLevel.Fastest))
        await using (StreamWriter escritor = new(gz, new UTF8Encoding(false)))
        {
            foreach (LineaHistorial l in lineas)
            {
                await escritor.WriteLineAsync(JsonSerializer.Serialize(l, InformeJson).AsMemory(), ct).ConfigureAwait(false);
            }
        }

        File.Move(temporal, ruta, true);
    }

    /// <inheritdoc />
    public async Task<(int Nuevas, int Duplicadas)> AgregarAsync(IReadOnlyList<LineaHistorial> lineas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            int nuevas = 0;
            int duplicadas = 0;
            foreach (IGrouping<string, LineaHistorial> grupo in lineas.GroupBy(l => Mes(l.IdPeriodo)).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                List<LineaHistorial> existentes = await CargarMesAsync(grupo.Key, ct).ConfigureAwait(false);
                HashSet<string> claves = new(existentes.Select(Clave), StringComparer.Ordinal);
                int antes = existentes.Count;
                foreach (LineaHistorial l in grupo)
                {
                    if (claves.Add(Clave(l)))
                    {
                        existentes.Add(l);
                        nuevas++;
                    }
                    else
                    {
                        duplicadas++;
                    }
                }

                if (existentes.Count != antes)
                {
                    existentes.Sort((a, b) => string.CompareOrdinal(a.IdPeriodo, b.IdPeriodo));
                    await GuardarMesAsync(grupo.Key, existentes, ct).ConfigureAwait(false);
                }
            }

            return (nuevas, duplicadas);
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    private IEnumerable<string> MesesEnDisco() =>
        Directory.Exists(_carpeta)
            ? Directory.EnumerateFiles(_carpeta, "????-??.jsonl.gz").Select(f => Path.GetFileName(f)[..7].Replace("-", string.Empty, StringComparison.Ordinal)).OrderBy(m => m, StringComparer.Ordinal)
            : Enumerable.Empty<string>();

    private static DateOnly? Dia(string idPeriodo) =>
        DateOnly.TryParseExact("20" + idPeriodo[..6], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly dia) ? dia : null;

    /// <inheritdoc />
    public async Task<IReadOnlyList<DiaHistorial>> ListarDiasAsync(CancellationToken ct = default)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<DiaHistorial> dias = new();
            foreach (string mes in MesesEnDisco().ToList())
            {
                List<LineaHistorial> lista = await CargarMesAsync(mes, ct).ConfigureAwait(false);
                foreach (IGrouping<string, LineaHistorial> g in lista.GroupBy(l => l.IdPeriodo[..6]).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    DateOnly? dia = Dia(g.Key + "_000000");
                    if (dia is not null)
                    {
                        dias.Add(new DiaHistorial(dia.Value, g.Count(l => l.Direccion == DireccionHistorial.Rx), g.Count(l => l.Direccion == DireccionHistorial.Tx)));
                    }
                }
            }

            return dias;
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LineaHistorial>> ConsultarDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string prefijo = dia.ToString("yyMMdd", CultureInfo.InvariantCulture);
            List<LineaHistorial> lista = await CargarMesAsync("20" + prefijo[..4], ct).ConfigureAwait(false);
            return lista.Where(l => l.IdPeriodo.StartsWith(prefijo, StringComparison.Ordinal)).ToList();
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LineaHistorial>> ConsultarRxPorModoAsync(string modo, CancellationToken ct = default)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<LineaHistorial> todas = new();
            foreach (string mes in MesesEnDisco().ToList())
            {
                List<LineaHistorial> lista = await CargarMesAsync(mes, ct).ConfigureAwait(false);
                todas.AddRange(lista.Where(l => l.Direccion == DireccionHistorial.Rx && string.Equals(l.Modo, modo, StringComparison.OrdinalIgnoreCase)));
            }

            return todas;
        }
        finally
        {
            _bloqueo.Release();
        }
    }
}

/// <summary>Almacen de informes de calidad: un JSON por informe en la carpeta de datos.</summary>
public sealed class AlmacenInformes
{
    private static readonly Regex _idValido = new(@"^[a-z0-9][a-z0-9\-_.]{0,80}$", RegexOptions.Compiled);

    private readonly string _carpeta;

    /// <summary>Crea el almacen.</summary>
    /// <param name="carpeta">Carpeta de informes.</param>
    public AlmacenInformes(string carpeta)
    {
        _carpeta = carpeta ?? throw new ArgumentNullException(nameof(carpeta));
    }

    /// <summary>Indica si un identificador es valido (sin separadores ni caracteres raros).</summary>
    /// <param name="id">Identificador.</param>
    /// <returns>True si es valido.</returns>
    public static bool IdValido(string? id) => !string.IsNullOrWhiteSpace(id) && _idValido.IsMatch(id) && !id.Contains("..", StringComparison.Ordinal);

    /// <summary>Guarda un informe.</summary>
    /// <param name="id">Identificador del informe.</param>
    /// <param name="json">JSON del informe.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task GuardarAsync(string id, string json, CancellationToken ct = default)
    {
        if (!IdValido(id))
        {
            throw new ArgumentException("Identificador de informe no valido.", nameof(id));
        }

        Directory.CreateDirectory(_carpeta);
        await File.WriteAllTextAsync(Path.Combine(_carpeta, id + ".json"), json, new UTF8Encoding(false), ct).ConfigureAwait(false);
    }

    /// <summary>Lista los identificadores de informes, del mas reciente al mas antiguo.</summary>
    /// <returns>Identificadores.</returns>
    public IReadOnlyList<string> Listar() =>
        Directory.Exists(_carpeta)
            ? Directory.EnumerateFiles(_carpeta, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Where(IdValido).OrderByDescending(x => x, StringComparer.Ordinal).ToList()
            : Array.Empty<string>();

    /// <summary>Lee el JSON de un informe.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>JSON, o nulo si no existe o el identificador no es valido.</returns>
    public async Task<string?> LeerAsync(string id, CancellationToken ct = default)
    {
        if (!IdValido(id))
        {
            return null;
        }

        string ruta = Path.Combine(_carpeta, id + ".json");
        return File.Exists(ruta) ? await File.ReadAllTextAsync(ruta, ct).ConfigureAwait(false) : null;
    }
}
