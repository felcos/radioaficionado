using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>
/// Extensiones de datos (temas, idiomas, plantillas, tablas) y de proceso externo con permisos declarados, concedidos por el usuario y revocables.
/// NUNCA carga codigo de una extension en la aplicacion: las de proceso externo usan una credencial local de permisos acotados y las lanza el usuario.
/// </summary>
/// <remarks>
/// Las extensiones viven en <c>extensiones/&lt;id&gt;/</c> (manifiesto y datos). Los permisos concedidos se guardan fuera de esa carpeta
/// (<c>extensiones-estado.json</c>) para que una extension, o un paquete importado, no pueda concederse permisos a si misma. Solo se instala desde
/// una carpeta local; no hay tienda en linea.
/// </remarks>
public sealed class GestorExtensiones : IGestorExtensiones
{
    /// <summary>Nombre del fichero de estado (permisos concedidos).</summary>
    public const string NombreEstado = "extensiones-estado.json";

    private const int MaximoFicheros = 500;
    private const long MaximoTamano = 50L * 1024 * 1024;

    private readonly string _carpetaDatos;
    private readonly string _carpetaExtensiones;
    private readonly IAlmacenCredencialesLocales _credenciales;
    private readonly IRegistroAuditoriaConfig? _auditoria;
    private readonly Func<DateTimeOffset> _reloj;
    private readonly object _cerrojo = new();

    /// <summary>Crea el gestor.</summary>
    /// <param name="carpetaDatos">Carpeta de datos.</param>
    /// <param name="credenciales">Almacen de credenciales locales.</param>
    /// <param name="auditoria">Registro de cambios (opcional).</param>
    /// <param name="reloj">Reloj (nulo: hora UTC).</param>
    public GestorExtensiones(string carpetaDatos, IAlmacenCredencialesLocales credenciales, IRegistroAuditoriaConfig? auditoria = null, Func<DateTimeOffset>? reloj = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _carpetaDatos = carpetaDatos;
        _carpetaExtensiones = Path.Combine(carpetaDatos, "extensiones");
        _credenciales = credenciales ?? throw new ArgumentNullException(nameof(credenciales));
        _auditoria = auditoria;
        _reloj = reloj ?? (() => DateTimeOffset.UtcNow);
    }

    /// <inheritdoc />
    public ResultadoExtension Examinar(string carpetaOrigen)
    {
        (ManifiestoExtension? manifiesto, List<ErrorManifiesto> errores) = Leer(carpetaOrigen);
        return new ResultadoExtension(errores.Count == 0, errores, manifiesto, null);
    }

    /// <inheritdoc />
    public async Task<ResultadoExtension> InstalarAsync(string carpetaOrigen, IReadOnlyCollection<string> permisosConcedidos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(permisosConcedidos);
        (ManifiestoExtension? manifiesto, List<ErrorManifiesto> errores) = Leer(carpetaOrigen);
        if (manifiesto is null || errores.Count > 0)
        {
            return new ResultadoExtension(false, errores, manifiesto, null);
        }

        foreach (string p in permisosConcedidos.Where(p => !manifiesto.Permisos.Contains(p, StringComparer.Ordinal)))
        {
            errores.Add(new ErrorManifiesto("permisos", "permiso_no_pedido:" + p));
        }

        if (errores.Count > 0)
        {
            return new ResultadoExtension(false, errores, manifiesto, null);
        }

        string destino = Path.Combine(_carpetaExtensiones, manifiesto.Id);
        string origen = Path.GetFullPath(carpetaOrigen);
        if (string.Equals(origen.TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(destino).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            return new ResultadoExtension(false, [new ErrorManifiesto("origen", "origen_es_destino")], manifiesto, null);
        }

        // Una reinstalacion (actualizacion) deja sin efecto la credencial anterior: se crea otra con los permisos que se concedan ahora.
        await _credenciales.RevocarDePropietarioAsync("extension:" + manifiesto.Id, ct).ConfigureAwait(false);
        string temporal = destino + ".instalando";
        if (Directory.Exists(temporal))
        {
            Directory.Delete(temporal, recursive: true);
        }

        CopiarCarpeta(origen, temporal);
        if (Directory.Exists(destino))
        {
            Directory.Delete(destino, recursive: true);
        }

        Directory.Move(temporal, destino);
        string? credencial = await CrearCredencialSiProcedeAsync(manifiesto, permisosConcedidos, ct).ConfigureAwait(false);
        GuardarPermisos(manifiesto.Id, permisosConcedidos.Distinct(StringComparer.Ordinal).ToList());
        await Anotar("extension", "Instalada " + manifiesto.Id + " v" + manifiesto.Version + " (" + string.Join(",", permisosConcedidos) + ")", ct).ConfigureAwait(false);
        return new ResultadoExtension(true, [], manifiesto, credencial);
    }

    /// <inheritdoc />
    public IReadOnlyList<ExtensionInstalada> Listar()
    {
        if (!Directory.Exists(_carpetaExtensiones))
        {
            return [];
        }

        Dictionary<string, EstadoExtension> estado = LeerEstado();
        List<ExtensionInstalada> lista = [];
        foreach (string carpeta in Directory.EnumerateDirectories(_carpetaExtensiones).OrderBy(x => x, StringComparer.Ordinal))
        {
            string fichero = Path.Combine(carpeta, ManifiestoExtension.NombreFichero);
            ManifiestoExtension? m = File.Exists(fichero) ? ManifiestoExtension.Leer(File.ReadAllText(fichero)) : null;
            if (m is null || m.Validar().Count > 0 || !string.Equals(m.Id, Path.GetFileName(carpeta), StringComparison.Ordinal))
            {
                continue;
            }

            estado.TryGetValue(m.Id, out EstadoExtension? e);
            // Los permisos efectivos son los concedidos Y pedidos por el manifiesto actual (si un paquete amplia lo pedido, no se concede solo).
            IReadOnlyList<string> efectivos = (e?.Permisos ?? []).Where(p => m.Permisos.Contains(p, StringComparer.Ordinal)).ToList();
            lista.Add(new ExtensionInstalada(m, efectivos, e?.InstaladaEn ?? Directory.GetCreationTimeUtc(carpeta)));
        }

        return lista;
    }

    /// <inheritdoc />
    public async Task<ResultadoExtension?> ActualizarPermisosAsync(string id, IReadOnlyCollection<string> permisos, CancellationToken ct = default)
    {
        ExtensionInstalada? ext = Listar().FirstOrDefault(e => e.Manifiesto.Id == id);
        if (ext is null)
        {
            return null;
        }

        List<ErrorManifiesto> errores = permisos
            .Where(p => !ext.Manifiesto.Permisos.Contains(p, StringComparer.Ordinal))
            .Select(p => new ErrorManifiesto("permisos", "permiso_no_pedido:" + p))
            .ToList();
        if (errores.Count > 0)
        {
            return new ResultadoExtension(false, errores, ext.Manifiesto, null);
        }

        await _credenciales.RevocarDePropietarioAsync("extension:" + id, ct).ConfigureAwait(false);
        string? credencial = await CrearCredencialSiProcedeAsync(ext.Manifiesto, permisos, ct).ConfigureAwait(false);
        GuardarPermisos(id, permisos.Distinct(StringComparer.Ordinal).ToList());
        await Anotar("permiso", id + ": " + (permisos.Count == 0 ? "sin permisos" : string.Join(",", permisos)), ct).ConfigureAwait(false);
        return new ResultadoExtension(true, [], ext.Manifiesto, credencial);
    }

    /// <inheritdoc />
    public async Task<bool> DesinstalarAsync(string id, CancellationToken ct = default)
    {
        if (!ManifiestoExtensionIdValido(id))
        {
            return false;
        }

        string carpeta = Path.Combine(_carpetaExtensiones, id);
        bool existia = Directory.Exists(carpeta);
        if (existia)
        {
            Directory.Delete(carpeta, recursive: true);
        }

        await _credenciales.RevocarDePropietarioAsync("extension:" + id, ct).ConfigureAwait(false);
        lock (_cerrojo)
        {
            Dictionary<string, EstadoExtension> estado = LeerEstado();
            if (estado.Remove(id))
            {
                FicheroJson.Escribir(Path.Combine(_carpetaDatos, NombreEstado), estado);
            }
        }

        if (existia)
        {
            await Anotar("extension", "Desinstalada " + id, ct).ConfigureAwait(false);
        }

        return existia;
    }

    /// <inheritdoc />
    public bool Comprobar(string id, string permiso, string operacion)
    {
        ExtensionInstalada? ext = Listar().FirstOrDefault(e => e.Manifiesto.Id == id);
        bool permitido = ext is not null && ext.PermisosConcedidos.Contains(permiso, StringComparer.Ordinal);
        if (!permitido && _auditoria is not null)
        {
            _ = _auditoria.RegistrarAsync("permiso", "Rechazado a " + id + ": " + operacion + " (" + permiso + ")", "extension:" + id);
        }

        return permitido;
    }

    private static bool ManifiestoExtensionIdValido(string id) =>
        !string.IsNullOrWhiteSpace(id) && id == Path.GetFileName(id) && !id.Contains("..", StringComparison.Ordinal);

    private async Task<string?> CrearCredencialSiProcedeAsync(ManifiestoExtension manifiesto, IReadOnlyCollection<string> permisos, CancellationToken ct)
    {
        if (!string.Equals(manifiesto.Tipo, "proceso", StringComparison.Ordinal) || permisos.Count == 0)
        {
            return null;
        }

        CredencialCreada creada = await _credenciales.CrearAsync("Extension " + manifiesto.Id, permisos, "extension:" + manifiesto.Id, ct).ConfigureAwait(false);
        return creada.Valor;
    }

    private static (ManifiestoExtension? Manifiesto, List<ErrorManifiesto> Errores) Leer(string carpeta)
    {
        string fichero = Path.Combine(carpeta ?? string.Empty, ManifiestoExtension.NombreFichero);
        if (string.IsNullOrWhiteSpace(carpeta) || !File.Exists(fichero))
        {
            return (null, [new ErrorManifiesto("manifiesto", "manifiesto_no_encontrado")]);
        }

        ManifiestoExtension? m = ManifiestoExtension.Leer(File.ReadAllText(fichero));
        if (m is null)
        {
            return (null, [new ErrorManifiesto("manifiesto", "manifiesto_ilegible")]);
        }

        List<ErrorManifiesto> errores = [.. m.Validar()];
        if (errores.Count == 0)
        {
            foreach (string referencia in (m.Contribuciones ?? []).Select(c => c.Fichero).Concat(string.IsNullOrWhiteSpace(m.Comando) ? [] : [m.Comando]))
            {
                if (!File.Exists(Path.Combine(carpeta, referencia.Replace('/', Path.DirectorySeparatorChar))))
                {
                    errores.Add(new ErrorManifiesto("contribuciones", "fichero_no_existe:" + referencia));
                }
            }
        }

        return (m, errores);
    }

    private static void CopiarCarpeta(string origen, string destino)
    {
        Directory.CreateDirectory(destino);
        int ficheros = 0;
        long total = 0;
        foreach (string f in Directory.EnumerateFiles(origen, "*", SearchOption.AllDirectories))
        {
            FileInfo info = new(f);
            if (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue; // Nunca se siguen enlaces: podrian apuntar fuera de la carpeta.
            }

            if (++ficheros > MaximoFicheros || (total += info.Length) > MaximoTamano)
            {
                throw new InvalidOperationException("La extension es demasiado grande.");
            }

            string relativa = Path.GetRelativePath(origen, f);
            string salida = Path.Combine(destino, relativa);
            Directory.CreateDirectory(Path.GetDirectoryName(salida)!);
            File.Copy(f, salida, overwrite: true);
        }
    }

    private Dictionary<string, EstadoExtension> LeerEstado() =>
        FicheroJson.Leer<Dictionary<string, EstadoExtension>>(Path.Combine(_carpetaDatos, NombreEstado), () => []);

    private void GuardarPermisos(string id, List<string> permisos)
    {
        lock (_cerrojo)
        {
            Dictionary<string, EstadoExtension> estado = LeerEstado();
            estado[id] = new EstadoExtension { Permisos = permisos, InstaladaEn = estado.TryGetValue(id, out EstadoExtension? previo) ? previo.InstaladaEn : _reloj() };
            FicheroJson.Escribir(Path.Combine(_carpetaDatos, NombreEstado), estado);
        }
    }

    private Task Anotar(string tipo, string detalle, CancellationToken ct) => _auditoria is null ? Task.CompletedTask : _auditoria.RegistrarAsync(tipo, detalle, "interfaz", ct);

    private sealed class EstadoExtension
    {
        /// <summary>Permisos que la extension ha declarado y el usuario ha concedido.</summary>
        public List<string> Permisos { get; set; } = [];

        /// <summary>Fecha de instalacion de la extension.</summary>
        public DateTimeOffset InstaladaEn { get; set; }
    }
}
