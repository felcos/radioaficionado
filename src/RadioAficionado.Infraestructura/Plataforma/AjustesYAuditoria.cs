using System.Text.Json;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>Lectura y escritura atomica de ficheros JSON de la carpeta de datos (fichero temporal y movimiento: nunca queda un JSON a medias).</summary>
internal static class FicheroJson
{
    internal static readonly JsonSerializerOptions Opciones = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    internal static readonly JsonSerializerOptions Compactas = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false };

    internal static T Leer<T>(string ruta, Func<T> porDefecto)
    {
        try
        {
            if (!File.Exists(ruta))
            {
                return porDefecto();
            }

            T? valor = JsonSerializer.Deserialize<T>(File.ReadAllText(ruta), Opciones);
            return valor is null ? porDefecto() : valor;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return porDefecto();
        }
    }

    internal static void Escribir<T>(string ruta, T valor)
    {
        string? carpeta = Path.GetDirectoryName(ruta);
        if (!string.IsNullOrWhiteSpace(carpeta))
        {
            Directory.CreateDirectory(carpeta);
        }

        string temporal = ruta + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(valor, Opciones));

        // Un antivirus o un lector puede bloquear un instante el fichero de destino (Windows): se reintenta unas veces antes de rendirse.
        for (int intento = 1; ; intento++)
        {
            try
            {
                File.Move(temporal, ruta, overwrite: true);
                return;
            }
            catch (IOException) when (intento < 6)
            {
                Thread.Sleep(30 * intento);
            }
        }
    }
}

/// <summary>Ajustes de las copias automaticas.</summary>
/// <param name="Automatica">Copias periodicas activadas.</param>
/// <param name="FrecuenciaHoras">Horas entre copias.</param>
/// <param name="Diarias">Dias con copia que se conservan.</param>
/// <param name="Semanales">Semanas que se conservan.</param>
/// <param name="Mensuales">Meses que se conservan.</param>
public sealed record AjustesCopias(bool Automatica = true, int FrecuenciaHoras = 24, int Diarias = 7, int Semanales = 4, int Mensuales = 6);

/// <summary>Ajustes del actualizador. Por defecto desactivado y sin servidor ni clave: no se contacta con nadie.</summary>
/// <param name="Modo"><c>desactivado</c>, <c>avisar</c> (solo avisa) o <c>descargar</c> (descarga y verifica, pero instala solo con consentimiento).</param>
/// <param name="Canal"><c>estable</c> o <c>beta</c>.</param>
/// <param name="Url">Direccion HTTPS del servidor, o carpeta local (espejo, memoria USB); vacia: ninguna.</param>
/// <param name="ClavePublica">Clave publica SPKI en base64 ADICIONAL (ademas de <c>ClavesPublicasActualizacion.Incrustadas</c>). No se cambia por la API ni por paquetes importados.</param>
public sealed record AjustesActualizaciones(string Modo = "desactivado", string Canal = "estable", string? Url = null, string? ClavePublica = null);

/// <summary>Ajustes de la proteccion de la interfaz local.</summary>
/// <param name="CredencialExterna"><c>exigir</c> (por defecto), <c>avisar</c> (deja pasar y registra) o <c>apagado</c>.</param>
public sealed record AjustesSeguridadLocal(string CredencialExterna = "exigir");

/// <summary>Conjunto de ajustes de la plataforma (<c>plataforma.json</c>).</summary>
/// <param name="Copias">Copias.</param>
/// <param name="Actualizaciones">Actualizador.</param>
/// <param name="Seguridad">Seguridad local.</param>
public sealed record AjustesPlataforma(AjustesCopias Copias, AjustesActualizaciones Actualizaciones, AjustesSeguridadLocal Seguridad)
{
    /// <summary>Ajustes por defecto.</summary>
    public static AjustesPlataforma PorDefecto => new(new AjustesCopias(), new AjustesActualizaciones(), new AjustesSeguridadLocal());
}

/// <summary>
/// Guarda y sirve los ajustes de la plataforma en <c>plataforma.json</c> (fichero propio: no toca <c>configuracion.json</c>, que comparten otros modulos).
/// Los valores fuera de rango se corrigen al leer.
/// </summary>
public sealed class ServicioAjustesPlataforma
{
    /// <summary>Nombre del fichero.</summary>
    public const string NombreFichero = "plataforma.json";

    private readonly string _ruta;
    private readonly object _cerrojo = new();
    private AjustesPlataforma? _cache;

    /// <summary>Crea el servicio.</summary>
    /// <param name="carpetaDatos">Carpeta de datos.</param>
    public ServicioAjustesPlataforma(string carpetaDatos)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _ruta = Path.Combine(carpetaDatos, NombreFichero);
    }

    /// <summary>Ajustes actuales.</summary>
    /// <returns>Ajustes (nunca nulos).</returns>
    public AjustesPlataforma Obtener()
    {
        lock (_cerrojo)
        {
            _cache ??= Normalizar(FicheroJson.Leer(_ruta, () => AjustesPlataforma.PorDefecto));
            return _cache;
        }
    }

    /// <summary>Guarda unos ajustes.</summary>
    /// <param name="ajustes">Ajustes nuevos.</param>
    /// <returns>Los ajustes realmente guardados (normalizados).</returns>
    public AjustesPlataforma Guardar(AjustesPlataforma ajustes)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        AjustesPlataforma normalizados = Normalizar(ajustes);
        lock (_cerrojo)
        {
            FicheroJson.Escribir(_ruta, normalizados);
            _cache = normalizados;
        }

        return normalizados;
    }

    /// <summary>Descarta la cache (por ejemplo tras importar un paquete).</summary>
    public void Recargar()
    {
        lock (_cerrojo)
        {
            _cache = null;
        }
    }

    internal static AjustesPlataforma Normalizar(AjustesPlataforma a)
    {
        AjustesCopias c = a.Copias ?? new AjustesCopias();
        AjustesActualizaciones u = a.Actualizaciones ?? new AjustesActualizaciones();
        AjustesSeguridadLocal s = a.Seguridad ?? new AjustesSeguridadLocal();
        string[] modos = ["desactivado", "avisar", "descargar"];
        string[] canales = ["estable", "beta"];
        string[] credenciales = ["exigir", "avisar", "apagado"];
        return new AjustesPlataforma(
            new AjustesCopias(c.Automatica, Math.Clamp(c.FrecuenciaHoras, 1, 24 * 30), Math.Clamp(c.Diarias, 0, 60), Math.Clamp(c.Semanales, 0, 52), Math.Clamp(c.Mensuales, 0, 60)),
            new AjustesActualizaciones(
                modos.Contains(u.Modo, StringComparer.OrdinalIgnoreCase) ? u.Modo.ToLowerInvariant() : "desactivado",
                canales.Contains(u.Canal, StringComparer.OrdinalIgnoreCase) ? u.Canal.ToLowerInvariant() : "estable",
                string.IsNullOrWhiteSpace(u.Url) ? null : u.Url.Trim(),
                string.IsNullOrWhiteSpace(u.ClavePublica) ? null : u.ClavePublica.Trim()),
            new AjustesSeguridadLocal(credenciales.Contains(s.CredencialExterna, StringComparer.OrdinalIgnoreCase) ? s.CredencialExterna.ToLowerInvariant() : "exigir"));
    }
}

/// <summary>
/// Registro de cambios de configuracion en <c>auditoria-config.jsonl</c> (una linea JSON por cambio). Los detalles se sanean antes de escribirse.
/// El fichero se recorta solo (ultimas 2000 entradas) para no crecer sin limite.
/// </summary>
public sealed class RegistroAuditoriaConfig : IRegistroAuditoriaConfig
{
    /// <summary>Nombre del fichero.</summary>
    public const string NombreFichero = "auditoria-config.jsonl";

    private const int MaximoEntradas = 2000;
    private static readonly SaneadorDiagnostico _saneador = new();
    private readonly string _ruta;
    private readonly Func<DateTimeOffset> _reloj;
    private readonly SemaphoreSlim _cerrojo = new(1, 1);

    /// <summary>Crea el registro.</summary>
    /// <param name="carpetaDatos">Carpeta de datos.</param>
    /// <param name="reloj">Reloj (nulo: hora UTC real).</param>
    public RegistroAuditoriaConfig(string carpetaDatos, Func<DateTimeOffset>? reloj = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _ruta = Path.Combine(carpetaDatos, NombreFichero);
        _reloj = reloj ?? (() => DateTimeOffset.UtcNow);
    }

    /// <inheritdoc />
    public async Task RegistrarAsync(string tipo, string detalle, string origen, CancellationToken ct = default)
    {
        EntradaAuditoriaConfig entrada = new(_reloj(), Limitar(tipo, 40), Limitar(_saneador.SanearTexto(detalle), 300), Limitar(origen, 60));
        string linea = JsonSerializer.Serialize(entrada, FicheroJson.Compactas);
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string? carpeta = Path.GetDirectoryName(_ruta);
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            await File.AppendAllTextAsync(_ruta, linea + Environment.NewLine, ct).ConfigureAwait(false);
            Recortar();
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EntradaAuditoriaConfig>> UltimasAsync(int maximo, CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_ruta))
            {
                return [];
            }

            List<EntradaAuditoriaConfig> lista = [];
            foreach (string linea in (await File.ReadAllLinesAsync(_ruta, ct).ConfigureAwait(false)).Reverse())
            {
                if (lista.Count >= Math.Clamp(maximo, 1, MaximoEntradas))
                {
                    break;
                }

                try
                {
                    EntradaAuditoriaConfig? e = JsonSerializer.Deserialize<EntradaAuditoriaConfig>(linea, FicheroJson.Opciones);
                    if (e is not null)
                    {
                        lista.Add(e);
                    }
                }
                catch (JsonException)
                {
                    // Linea danada: se omite.
                }
            }

            return lista;
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    private void Recortar()
    {
        string[] lineas = File.ReadAllLines(_ruta);
        if (lineas.Length > MaximoEntradas + 200)
        {
            File.WriteAllLines(_ruta, lineas.Skip(lineas.Length - MaximoEntradas));
        }
    }

    private static string Limitar(string? texto, int maximo)
    {
        string t = (texto ?? string.Empty).ReplaceLineEndings(" ");
        return t.Length <= maximo ? t : t[..maximo];
    }
}
