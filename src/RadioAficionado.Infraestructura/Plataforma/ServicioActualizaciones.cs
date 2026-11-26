using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>
/// Actualizador seguro: comprueba un manifiesto firmado (ECDSA P-256), descarga los componentes verificando su SHA-256 y los deja en una carpeta
/// paralela (<c>versiones/&lt;version&gt;/</c>); aplicar es un cambio atomico del puntero <c>actual.json</c> que conserva la version anterior; si la nueva no
/// confirma el arranque tras varios intentos, se vuelve a la anterior. Por defecto desactivado y sin servidor: no se contacta con nadie.
/// </summary>
/// <remarks>
/// <para><b>Garantias:</b> nada se instala sin firma valida, sin suma correcta y sin consentimiento; un manifiesto valido de una version igual o anterior
/// nunca se ofrece (sin retrocesos por repeticion de manifiestos antiguos); el manifiesto debe ser del canal elegido; los nombres de version y de
/// componente se validan para que no puedan salir de la carpeta de versiones.</para>
/// <para><b>Fuera de alcance aqui:</b> el Lanzador debe leer el puntero (<see cref="ResolverVersionAArrancarAsync"/>) para arrancar la version elegida;
/// esa integracion queda anotada en PENDIENTES.md.</para>
/// </remarks>
public sealed class ServicioActualizaciones : IServicioActualizaciones
{
    /// <summary>Nombre del fichero puntero.</summary>
    public const string NombrePuntero = "actual.json";

    /// <summary>Arranques sin confirmar que se toleran antes de volver a la version anterior.</summary>
    public const int IntentosMaximos = 2;

    private readonly string _carpetaApp;
    private readonly ServicioAjustesPlataforma _ajustes;
    private readonly IFuenteActualizaciones _fuente;
    private readonly Func<string> _versionActual;
    private readonly Func<DateTimeOffset> _reloj;
    private readonly IRegistroAuditoriaConfig? _auditoria;
    private readonly ILogger<ServicioActualizaciones> _logger;
    private readonly IServicioModoDemo? _demo;
    private readonly SemaphoreSlim _cerrojo = new(1, 1);

    /// <summary>Crea el servicio.</summary>
    /// <param name="carpetaApp">Carpeta de la aplicacion instalada (alli viven <c>versiones/</c> y <c>actual.json</c>).</param>
    /// <param name="ajustes">Ajustes de la plataforma.</param>
    /// <param name="fuente">Fuente de manifiestos y paquetes.</param>
    /// <param name="versionActual">Version instalada.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="reloj">Reloj (nulo: hora UTC).</param>
    /// <param name="auditoria">Registro de cambios (opcional).</param>
    /// <param name="demo">Modo demo (opcional): en demo o reproduccion no se comprueba nada.</param>
    public ServicioActualizaciones(
        string carpetaApp,
        ServicioAjustesPlataforma ajustes,
        IFuenteActualizaciones fuente,
        Func<string> versionActual,
        ILogger<ServicioActualizaciones> logger,
        Func<DateTimeOffset>? reloj = null,
        IRegistroAuditoriaConfig? auditoria = null,
        IServicioModoDemo? demo = null)
    {
        _demo = demo;
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaApp);
        _carpetaApp = carpetaApp;
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _fuente = fuente ?? throw new ArgumentNullException(nameof(fuente));
        _versionActual = versionActual ?? throw new ArgumentNullException(nameof(versionActual));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? (() => DateTimeOffset.UtcNow);
        _auditoria = auditoria;
    }

    private string RutaPuntero => Path.Combine(_carpetaApp, NombrePuntero);

    private string CarpetaVersiones => Path.Combine(_carpetaApp, "versiones");

    /// <inheritdoc />
    public async Task<ResultadoComprobacionActualizacion> ComprobarAsync(CancellationToken ct = default)
    {
        AjustesActualizaciones a = _ajustes.Obtener().Actualizaciones;
        IReadOnlyList<string> claves = ClavesPublicasActualizacion.Efectivas(a.ClavePublica);
        if (a.Modo == "desactivado" || string.IsNullOrWhiteSpace(a.Url) || claves.Count == 0 || _demo?.EsSimulado == true)
        {
            return new ResultadoComprobacionActualizacion(EstadoComprobacionActualizacion.Desactivada, null, string.Empty);
        }

        string? json;
        try
        {
            json = await _fuente.ObtenerSobreAsync(a.Canal, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or TimeoutException)
        {
            _logger.LogDebug(ex, "Sin conexion con la fuente de actualizaciones.");
            json = null;
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            return new ResultadoComprobacionActualizacion(EstadoComprobacionActualizacion.SinConexion, null, string.Empty);
        }

        SobreManifiestoFirmado? sobre = ManifiestoActualizacionJson.LeerSobre(json);
        ResultadoVerificacionManifiesto verificado = new(false, null, "firma_invalida");
        foreach (string clave in claves)
        {
            verificado = new VerificadorFirmaActualizacion(clave).Verificar(sobre);
            if (verificado.Valido)
            {
                break;
            }
        }
        if (!verificado.Valido || verificado.Manifiesto is null)
        {
            return new ResultadoComprobacionActualizacion(EstadoComprobacionActualizacion.Rechazada, null, verificado.Motivo);
        }

        ManifiestoActualizacion m = verificado.Manifiesto;
        if (!string.Equals(m.Canal, a.Canal, StringComparison.OrdinalIgnoreCase))
        {
            return new ResultadoComprobacionActualizacion(EstadoComprobacionActualizacion.Rechazada, null, "canal_distinto");
        }

        if (!Version.TryParse(m.Version, out Version? nueva) || !Version.TryParse(_versionActual(), out Version? actual))
        {
            return new ResultadoComprobacionActualizacion(EstadoComprobacionActualizacion.Rechazada, null, "version_invalida");
        }

        return nueva > actual
            ? new ResultadoComprobacionActualizacion(EstadoComprobacionActualizacion.Disponible, m, string.Empty)
            : new ResultadoComprobacionActualizacion(EstadoComprobacionActualizacion.SinNovedades, null, string.Empty);
    }

    /// <inheritdoc />
    public async Task<ResultadoActualizacion> PrepararAsync(ManifiestoActualizacion manifiesto, string plataforma, bool consentimiento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(manifiesto);
        if (!consentimiento)
        {
            return new ResultadoActualizacion(false, "sin_consentimiento", manifiesto.Version);
        }

        if (!Version.TryParse(manifiesto.Version, out Version? version))
        {
            return new ResultadoActualizacion(false, "version_invalida", manifiesto.Version);
        }

        List<ComponenteActualizacion> componentes = manifiesto.Componentes.Where(c => string.Equals(c.Plataforma, plataforma, StringComparison.OrdinalIgnoreCase)).ToList();
        if (componentes.Count == 0)
        {
            return new ResultadoActualizacion(false, "sin_componente", manifiesto.Version);
        }

        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        string normalizada = version.ToString();
        string temporal = Path.Combine(CarpetaVersiones, normalizada + ".preparando");
        string destino = Path.Combine(CarpetaVersiones, normalizada);
        try
        {
            if (Directory.Exists(temporal))
            {
                Directory.Delete(temporal, recursive: true);
            }

            Directory.CreateDirectory(temporal);
            foreach (ComponenteActualizacion c in componentes)
            {
                string codigo = await DescargarAsync(c, temporal, ct).ConfigureAwait(false);
                if (codigo != "ok")
                {
                    Directory.Delete(temporal, recursive: true);
                    await Anotar("actualizacion", "Rechazado " + c.Nombre + " " + normalizada + ": " + codigo, ct).ConfigureAwait(false);
                    return new ResultadoActualizacion(false, codigo, normalizada);
                }
            }

            if (Directory.Exists(destino))
            {
                Directory.Delete(destino, recursive: true);
            }

            Directory.Move(temporal, destino);
            await Anotar("actualizacion", "Version " + normalizada + " preparada", ct).ConfigureAwait(false);
            return new ResultadoActualizacion(true, "ok", normalizada);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or UnauthorizedAccessException or InvalidDataException)
        {
            _logger.LogWarning(ex, "No se pudo preparar la actualizacion {Version}.", normalizada);
            TryBorrar(temporal);
            return new ResultadoActualizacion(false, "error_descarga", normalizada);
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ResultadoActualizacion> AplicarAsync(string version, CancellationToken ct = default)
    {
        if (!Version.TryParse(version, out Version? v) || !Directory.Exists(Path.Combine(CarpetaVersiones, v.ToString())))
        {
            return new ResultadoActualizacion(false, "version_no_preparada", version);
        }

        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            PunteroVersion? actual = ObtenerPuntero();
            string anterior = actual?.Version ?? _versionActual();
            Escribir(new PunteroVersion(v.ToString(), anterior, false, 0, _reloj()));
        }
        finally
        {
            _cerrojo.Release();
        }

        await Anotar("actualizacion", "Aplicada " + v + " (a la espera de confirmar el arranque)", ct).ConfigureAwait(false);
        return new ResultadoActualizacion(true, "ok", v.ToString());
    }

    /// <inheritdoc />
    public async Task<string?> ResolverVersionAArrancarAsync(CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            PunteroVersion? p = ObtenerPuntero();
            if (p is null)
            {
                return null;
            }

            if (p.Confirmada)
            {
                return p.Version;
            }

            if (p.Intentos >= IntentosMaximos && !string.IsNullOrWhiteSpace(p.Anterior))
            {
                Escribir(new PunteroVersion(p.Anterior, null, true, 0, _reloj()));
                await Anotar("actualizacion", "La version " + p.Version + " no arranco; se vuelve a " + p.Anterior, ct).ConfigureAwait(false);
                return p.Anterior;
            }

            Escribir(p with { Intentos = p.Intentos + 1 });
            return p.Version;
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public async Task ConfirmarArranqueAsync(string version, CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            PunteroVersion? p = ObtenerPuntero();
            if (p is null || !string.Equals(p.Version, version, StringComparison.Ordinal))
            {
                return;
            }

            Escribir(p with { Confirmada = true, Intentos = 0 });
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ResultadoActualizacion> RevertirAsync(CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            PunteroVersion? p = ObtenerPuntero();
            if (p is null || string.IsNullOrWhiteSpace(p.Anterior))
            {
                return new ResultadoActualizacion(false, "sin_version_anterior", p?.Version ?? string.Empty);
            }

            Escribir(new PunteroVersion(p.Anterior, p.Version, true, 0, _reloj()));
        }
        finally
        {
            _cerrojo.Release();
        }

        await Anotar("actualizacion", "Revertida a la version anterior", ct).ConfigureAwait(false);
        return new ResultadoActualizacion(true, "ok", string.Empty);
    }

    /// <inheritdoc />
    public PunteroVersion? ObtenerPuntero() => FicheroJson.Leer<PunteroVersion?>(RutaPuntero, () => null);

    private void Escribir(PunteroVersion p) => FicheroJson.Escribir(RutaPuntero, p);

    private async Task<string> DescargarAsync(ComponenteActualizacion c, string carpeta, CancellationToken ct)
    {
        string nombre = Path.GetFileName(new Uri("http://x/" + c.Nombre.Replace('\\', '/').TrimStart('/'), UriKind.Absolute).AbsolutePath);
        if (string.IsNullOrWhiteSpace(nombre) || nombre != c.Nombre || nombre.Contains("..", StringComparison.Ordinal))
        {
            return "componente_invalido";
        }

        await using Stream? origen = await _fuente.AbrirComponenteAsync(c.Url, ct).ConfigureAwait(false);
        if (origen is null)
        {
            return "sin_componente";
        }

        string temporal = Path.Combine(carpeta, nombre + ".descarga");
        long total = 0;
        string suma;
        await using (FileStream destino = new(temporal, FileMode.Create, FileAccess.Write, FileShare.None))
        using (IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            byte[] buffer = new byte[81920];
            int leidos;
            while ((leidos = await origen.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                total += leidos;
                if (total > c.Tamano)
                {
                    return "suma_invalida";
                }

                hash.AppendData(buffer, 0, leidos);
                await destino.WriteAsync(buffer.AsMemory(0, leidos), ct).ConfigureAwait(false);
            }

            suma = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        }

        if (!VerificadorFirmaActualizacion.CoincideSuma(c, suma, total))
        {
            File.Delete(temporal);
            return "suma_invalida";
        }

        string definitivo = Path.Combine(carpeta, nombre);
        File.Move(temporal, definitivo, overwrite: true);
        if (nombre.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            // ExtractToDirectory rechaza las entradas que intentan salir de la carpeta de destino.
            ZipFile.ExtractToDirectory(definitivo, Path.Combine(carpeta, Path.GetFileNameWithoutExtension(nombre)), overwriteFiles: true);
        }

        return "ok";
    }

    private void TryBorrar(string carpeta)
    {
        try
        {
            if (Directory.Exists(carpeta))
            {
                Directory.Delete(carpeta, recursive: true);
            }
        }
        catch (IOException ex)
        {
            _logger.LogDebug(ex, "No se pudo limpiar {Carpeta}.", carpeta);
        }
    }

    private Task Anotar(string tipo, string detalle, CancellationToken ct) => _auditoria is null ? Task.CompletedTask : _auditoria.RegistrarAsync(tipo, detalle, "sistema", ct);
}

/// <summary>
/// Fuente de actualizaciones por defecto: una carpeta local (espejo o memoria USB, y el doble de pruebas) o un servidor HTTPS. Sin direccion configurada
/// no hace nada. NUNCA sigue redirecciones y solo admite HTTPS (o HTTP a localhost para pruebas locales).
/// </summary>
public sealed class FuenteActualizacionesAjustes : IFuenteActualizaciones
{
    private readonly ServicioAjustesPlataforma _ajustes;
    private readonly HttpClient? _http;
    private readonly Lazy<HttpClient> _clientePropio = new(() => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) });

    /// <summary>Crea la fuente.</summary>
    /// <param name="ajustes">Ajustes (de ahi sale la direccion).</param>
    /// <param name="http">Cliente HTTP (nulo: se crea uno sin redirecciones y con tiempo limite de 15 s solo si hace falta).</param>
    public FuenteActualizacionesAjustes(ServicioAjustesPlataforma ajustes, HttpClient? http = null)
    {
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _http = http;
    }

    /// <inheritdoc />
    public async Task<string?> ObtenerSobreAsync(string canal, CancellationToken ct = default)
    {
        string? url = _ajustes.Obtener().Actualizaciones.Url;
        if (string.IsNullOrWhiteSpace(url) || canal != Path.GetFileName(canal))
        {
            return null;
        }

        if (Directory.Exists(url))
        {
            string ruta = Path.Combine(url, canal + ".json");
            return File.Exists(ruta) ? await File.ReadAllTextAsync(ruta, ct).ConfigureAwait(false) : null;
        }

        Uri? uri = Construir(url, canal + ".json");
        if (uri is null)
        {
            return null;
        }

        using HttpResponseMessage r = await Cliente().GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        return r.IsSuccessStatusCode && (r.Content.Headers.ContentLength ?? 0) < 256 * 1024 ? await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false) : null;
    }

    /// <inheritdoc />
    public async Task<Stream?> AbrirComponenteAsync(string url, CancellationToken ct = default)
    {
        string? baseUrl = _ajustes.Obtener().Actualizaciones.Url;
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        if (Directory.Exists(baseUrl))
        {
            string ruta = Path.GetFullPath(Path.Combine(baseUrl, url.Replace('/', Path.DirectorySeparatorChar)));
            string raiz = Path.GetFullPath(baseUrl).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return ruta.StartsWith(raiz, StringComparison.OrdinalIgnoreCase) && File.Exists(ruta) ? new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
        }

        Uri? uri = Uri.TryCreate(url, UriKind.Absolute, out Uri? absoluta) ? absoluta : Construir(baseUrl, url);
        if (uri is null || !EsDestinoPermitido(uri))
        {
            return null;
        }

        HttpResponseMessage r = await Cliente().GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        return r.IsSuccessStatusCode ? await r.Content.ReadAsStreamAsync(ct).ConfigureAwait(false) : null;
    }

    private static Uri? Construir(string baseUrl, string relativa)
    {
        if (!Uri.TryCreate(baseUrl.TrimEnd('/') + "/", UriKind.Absolute, out Uri? b) || !EsDestinoPermitido(b))
        {
            return null;
        }

        return Uri.TryCreate(b, relativa, out Uri? u) ? u : null;
    }

    private static bool EsDestinoPermitido(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);

    private HttpClient Cliente() => _http ?? _clientePropio.Value;
}
