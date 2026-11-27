using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Infraestructura.ServiciosLinea;

/// <summary>Ubicacion y opciones JSON comunes del bloque de servicios en linea (datos desechables, fuera del repositorio).</summary>
public static class AlmacenamientoServiciosLinea
{
    /// <summary>Opciones JSON (enumeraciones como texto, tolerante a mayusculas).</summary>
    public static readonly JsonSerializerOptions Opciones = Crear();

    /// <summary>Carpeta por defecto (LocalApplicationData/RadioAficionado/servicios-linea).</summary>
    /// <returns>Ruta absoluta.</returns>
    public static string CarpetaPorDefecto()
    {
        string baseLocal = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseLocal))
        {
            baseLocal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }

        return Path.Combine(baseLocal, "RadioAficionado", "servicios-linea");
    }

    internal static async Task EscribirAtomicoAsync(string ruta, string contenido, CancellationToken ct)
    {
        string? dir = Path.GetDirectoryName(ruta);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string temporal = ruta + ".tmp";
        await File.WriteAllTextAsync(temporal, contenido, ct).ConfigureAwait(false);
        File.Move(temporal, ruta, true);
    }

    private static JsonSerializerOptions Crear()
    {
        JsonSerializerOptions o = new() { PropertyNameCaseInsensitive = true, WriteIndented = false };
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }
}

/// <summary>Ultima copia de un conjunto de datos en un fichero JSON (escritura atomica, uso sin conexion).</summary>
/// <typeparam name="T">Tipo almacenado.</typeparam>
public sealed class CopiaLocalJson<T> : ICopiaLocal<T>
    where T : class
{
    private sealed class Sobre
    {
        /// <summary>Instante en que se guardo el dato.</summary>
        public DateTimeOffset GuardadoEn { get; set; }

        /// <summary>Datos guardados, o nulo si no hay.</summary>
        public T? Datos { get; set; }
    }

    private readonly string _ruta;
    private readonly SemaphoreSlim _bloqueo = new(1, 1);

    /// <summary>Crea la copia.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    public CopiaLocalJson(string ruta)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("ruta_vacia", nameof(ruta)) : ruta;
    }

    /// <inheritdoc />
    public async Task<(T Datos, DateTimeOffset GuardadoEn)?> CargarAsync(CancellationToken ct = default)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_ruta))
            {
                return null;
            }

            string json = await File.ReadAllTextAsync(_ruta, ct).ConfigureAwait(false);
            Sobre? s = JsonSerializer.Deserialize<Sobre>(json, AlmacenamientoServiciosLinea.Opciones);
            return s?.Datos is null ? null : (s.Datos, s.GuardadoEn);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task GuardarAsync(T datos, DateTimeOffset ahora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string json = JsonSerializer.Serialize(new Sobre { GuardadoEn = ahora, Datos = datos }, AlmacenamientoServiciosLinea.Opciones);
            await AlmacenamientoServiciosLinea.EscribirAtomicoAsync(_ruta, json, ct).ConfigureAwait(false);
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task BorrarAsync(CancellationToken ct = default)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (File.Exists(_ruta))
            {
                File.Delete(_ruta);
            }
        }
        finally
        {
            _bloqueo.Release();
        }
    }
}

/// <summary>Configuracion de servicios en linea en JSON (sin secretos).</summary>
public sealed class RepositorioConfiguracionServiciosLinea : IConfiguracionServiciosLinea
{
    private readonly string _ruta;
    private readonly SemaphoreSlim _bloqueo = new(1, 1);
    private AjustesServiciosLinea _actual;

    /// <summary>Crea el repositorio y carga el fichero si existe.</summary>
    /// <param name="ruta">Ruta del fichero JSON.</param>
    public RepositorioConfiguracionServiciosLinea(string ruta)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("ruta_vacia", nameof(ruta)) : ruta;
        _actual = Leer(ruta);
    }

    /// <inheritdoc />
    public AjustesServiciosLinea Actual => _actual;

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GuardarAsync(AjustesServiciosLinea nueva, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(nueva);
        AjustesServiciosLinea copia = nueva.Clonar();
        IReadOnlyList<string> avisos = copia.Normalizar();
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await AlmacenamientoServiciosLinea.EscribirAtomicoAsync(_ruta, JsonSerializer.Serialize(copia, AlmacenamientoServiciosLinea.Opciones), ct).ConfigureAwait(false);
            _actual = copia;
        }
        finally
        {
            _bloqueo.Release();
        }

        return avisos;
    }

    private static AjustesServiciosLinea Leer(string ruta)
    {
        try
        {
            if (File.Exists(ruta))
            {
                AjustesServiciosLinea? a = JsonSerializer.Deserialize<AjustesServiciosLinea>(File.ReadAllText(ruta), AlmacenamientoServiciosLinea.Opciones);
                if (a is not null)
                {
                    a.Normalizar();
                    return a;
                }
            }
        }
        catch (JsonException)
        {
            // fichero ilegible: se vuelve a los valores por defecto (todo desactivado)
        }
        catch (IOException)
        {
            // idem
        }

        return new AjustesServiciosLinea();
    }
}

/// <summary>Cache de indicativos en un fichero JSON propio y desechable (nunca viaja a la Web). Sin direccion ni correo salvo activacion expresa.</summary>
public sealed class CacheIndicativosJson : ICacheIndicativos
{
    private readonly string _ruta;
    private readonly SemaphoreSlim _bloqueo = new(1, 1);
    private Dictionary<string, EntradaCacheIndicativo>? _entradas;

    /// <summary>Crea la cache.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    public CacheIndicativosJson(string ruta)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("ruta_vacia", nameof(ruta)) : ruta;
    }

    private static string Clave(string indicativo, FuenteServicioLinea fuente) => indicativo.ToUpperInvariant() + "|" + fuente;

    /// <inheritdoc />
    public async Task<EntradaCacheIndicativo?> ObtenerAsync(string indicativo, FuenteServicioLinea fuente, CancellationToken ct = default)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Dictionary<string, EntradaCacheIndicativo> e = await CargarAsync(ct).ConfigureAwait(false);
            return e.TryGetValue(Clave(indicativo, fuente), out EntradaCacheIndicativo? v) ? v : null;
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task GuardarAsync(EntradaCacheIndicativo entrada, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Dictionary<string, EntradaCacheIndicativo> e = await CargarAsync(ct).ConfigureAwait(false);
            e[Clave(entrada.Indicativo, entrada.Fuente)] = entrada;
            await PersistirAsync(e, ct).ConfigureAwait(false);
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public Task<int> BorrarPorFuenteAsync(FuenteServicioLinea fuente, CancellationToken ct = default) => BorrarDondeAsync(x => x.Fuente == fuente, ct);

    /// <inheritdoc />
    public Task<int> BorrarIndicativoAsync(string indicativo, CancellationToken ct = default) => BorrarDondeAsync(x => string.Equals(x.Indicativo, indicativo, StringComparison.OrdinalIgnoreCase), ct);

    /// <inheritdoc />
    public Task<int> VaciarAsync(CancellationToken ct = default) => BorrarDondeAsync(_ => true, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<EntradaCacheIndicativo>> ListarVigentesAsync(DateTimeOffset ahora, int maximo, CancellationToken ct = default)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Dictionary<string, EntradaCacheIndicativo> e = await CargarAsync(ct).ConfigureAwait(false);
            return e.Values.Where(x => !x.EsNegativo && x.CaducaEn > ahora).OrderByDescending(x => x.ObtenidoEn).Take(Math.Max(0, maximo)).ToList();
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    private async Task<int> BorrarDondeAsync(Func<EntradaCacheIndicativo, bool> condicion, CancellationToken ct)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Dictionary<string, EntradaCacheIndicativo> e = await CargarAsync(ct).ConfigureAwait(false);
            List<string> claves = e.Where(p => condicion(p.Value)).Select(p => p.Key).ToList();
            foreach (string k in claves)
            {
                e.Remove(k);
            }

            if (claves.Count > 0)
            {
                await PersistirAsync(e, ct).ConfigureAwait(false);
            }

            return claves.Count;
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    private async Task<Dictionary<string, EntradaCacheIndicativo>> CargarAsync(CancellationToken ct)
    {
        if (_entradas is not null)
        {
            return _entradas;
        }

        Dictionary<string, EntradaCacheIndicativo> r = new(StringComparer.Ordinal);
        try
        {
            if (File.Exists(_ruta))
            {
                string json = await File.ReadAllTextAsync(_ruta, ct).ConfigureAwait(false);
                List<EntradaCacheIndicativo>? lista = JsonSerializer.Deserialize<List<EntradaCacheIndicativo>>(json, AlmacenamientoServiciosLinea.Opciones);
                foreach (EntradaCacheIndicativo x in lista ?? [])
                {
                    r[Clave(x.Indicativo, x.Fuente)] = x;
                }
            }
        }
        catch (JsonException)
        {
            // cache ilegible: es desechable, se empieza de cero
        }

        _entradas = r;
        return r;
    }

    private async Task PersistirAsync(Dictionary<string, EntradaCacheIndicativo> e, CancellationToken ct)
    {
        await AlmacenamientoServiciosLinea.EscribirAtomicoAsync(_ruta, JsonSerializer.Serialize(e.Values.ToList(), AlmacenamientoServiciosLinea.Opciones), ct).ConfigureAwait(false);
    }
}

/// <summary>Referencias de premio por contacto en un fichero JSON (una por tipo y contacto; lo manual no se sobrescribe).</summary>
public sealed class RepositorioReferenciasPremioJson : IRepositorioReferenciasPremio
{
    private sealed record Fila(Guid Id, Guid QsoId, TipoReferenciaPremio Tipo, string Valor, OrigenReferenciaPremio Origen);

    private readonly string _ruta;
    private readonly SemaphoreSlim _bloqueo = new(1, 1);
    private List<ReferenciaPremioQso>? _lista;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    public RepositorioReferenciasPremioJson(string ruta)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("ruta_vacia", nameof(ruta)) : ruta;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReferenciaPremioQso>> ListarAsync(CancellationToken ct = default)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return (await CargarAsync(ct).ConfigureAwait(false)).ToList();
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReferenciaPremioQso>> ListarPorQsoAsync(Guid qsoId, CancellationToken ct = default)
    {
        IReadOnlyList<ReferenciaPremioQso> todas = await ListarAsync(ct).ConfigureAwait(false);
        return todas.Where(r => r.QsoId == qsoId).ToList();
    }

    /// <inheritdoc />
    public async Task<bool> GuardarAsync(ReferenciaPremioQso referencia, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<ReferenciaPremioQso> l = await CargarAsync(ct).ConfigureAwait(false);
            ReferenciaPremioQso? existente = l.Find(r => r.QsoId == referencia.QsoId && r.Tipo == referencia.Tipo);
            if (existente is not null)
            {
                if (!existente.Actualizar(referencia.Valor, referencia.Origen))
                {
                    return false;
                }
            }
            else
            {
                l.Add(referencia);
            }

            await PersistirAsync(l, ct).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> EliminarAsync(Guid qsoId, TipoReferenciaPremio tipo, CancellationToken ct = default)
    {
        await _bloqueo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            List<ReferenciaPremioQso> l = await CargarAsync(ct).ConfigureAwait(false);
            bool existia = l.RemoveAll(r => r.QsoId == qsoId && r.Tipo == tipo) > 0;
            if (existia)
            {
                await PersistirAsync(l, ct).ConfigureAwait(false);
            }

            return existia;
        }
        finally
        {
            _bloqueo.Release();
        }
    }

    private async Task<List<ReferenciaPremioQso>> CargarAsync(CancellationToken ct)
    {
        if (_lista is not null)
        {
            return _lista;
        }

        List<ReferenciaPremioQso> r = [];
        try
        {
            if (File.Exists(_ruta))
            {
                string json = await File.ReadAllTextAsync(_ruta, ct).ConfigureAwait(false);
                foreach (Fila f in JsonSerializer.Deserialize<List<Fila>>(json, AlmacenamientoServiciosLinea.Opciones) ?? [])
                {
                    ReferenciaPremioQso x = ReferenciaPremioQso.Crear(f.QsoId, f.Tipo, f.Valor, f.Origen);
                    r.Add(x);
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            // fichero danado: se parte de la lista vacia sin tocar el logbook
        }

        _lista = r;
        return r;
    }

    private async Task PersistirAsync(List<ReferenciaPremioQso> l, CancellationToken ct)
    {
        List<Fila> filas = l.Select(r => new Fila(r.Id, r.QsoId, r.Tipo, r.Valor, r.Origen)).ToList();
        await AlmacenamientoServiciosLinea.EscribirAtomicoAsync(_ruta, JsonSerializer.Serialize(filas, AlmacenamientoServiciosLinea.Opciones), ct).ConfigureAwait(false);
    }
}
