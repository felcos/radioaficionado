using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Plataforma;

namespace RadioAficionado.Infraestructura.Plataforma;

/// <summary>
/// Informes de fallo anonimos, DESACTIVADOS por defecto. Solo llevan tipo de excepcion, traza sin rutas ni argumentos ni mensajes, version, sistema operativo
/// e identificador de instalacion aleatorio y regenerable. Con la telemetria apagada o sin destino configurado no se escribe ni se envia nada; con ella
/// activada el usuario ve el contenido exacto de cada informe y solo se envian los que aprueba.
/// </summary>
public sealed partial class ServicioTelemetria : IServicioTelemetria
{
    private const int MaximoPendientes = 50;
    private const int MaximoBytesInforme = 64 * 1024;

    private readonly string _carpeta;
    private readonly IDestinoTelemetria _destino;
    private readonly Func<string> _versionApp;
    private readonly Func<DateTimeOffset> _reloj;
    private readonly IServicioModoDemo? _demo;
    private readonly SemaphoreSlim _cerrojo = new(1, 1);

    /// <summary>Crea el servicio.</summary>
    /// <param name="carpetaDatos">Carpeta de datos (los informes van en <c>telemetria/</c>).</param>
    /// <param name="destino">Destino de envio (nulo: ninguno, nunca se envia).</param>
    /// <param name="versionApp">Version de la aplicacion.</param>
    /// <param name="reloj">Reloj (nulo: hora UTC).</param>
    /// <param name="demo">Modo demo (opcional): en demo o reproduccion no se envia nada.</param>
    public ServicioTelemetria(string carpetaDatos, IDestinoTelemetria? destino = null, Func<string>? versionApp = null, Func<DateTimeOffset>? reloj = null, IServicioModoDemo? demo = null)
    {
        _demo = demo;
        ArgumentException.ThrowIfNullOrWhiteSpace(carpetaDatos);
        _carpeta = Path.Combine(carpetaDatos, "telemetria");
        _destino = destino ?? new DestinoTelemetriaNulo();
        _versionApp = versionApp ?? (() => typeof(ServicioTelemetria).Assembly.GetName().Version?.ToString() ?? "0.0.0");
        _reloj = reloj ?? (() => DateTimeOffset.UtcNow);
    }

    private string RutaEstado => Path.Combine(_carpeta, "estado.json");

    private string CarpetaPendientes => Path.Combine(_carpeta, "pendientes");

    /// <inheritdoc />
    public async Task<ResumenTelemetria> ObtenerResumenAsync(CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Estado e = LeerEstado();
            return new ResumenTelemetria(e.Activada, e.Destino ?? string.Empty, e.IdInstalacion ?? string.Empty, LeerPendientes());
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public async Task ActivarAsync(string? destino, CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Estado e = LeerEstado();
            e.Activada = true;
            e.Destino = string.IsNullOrWhiteSpace(destino) ? null : destino.Trim();
            e.IdInstalacion ??= Guid.NewGuid().ToString("N");
            FicheroJson.Escribir(RutaEstado, e);
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public async Task DesactivarAsync(CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            BorrarPendientes();
            FicheroJson.Escribir(RutaEstado, new Estado { Activada = false, Destino = LeerEstado().Destino, IdInstalacion = null });
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public async Task<InformeFallo?> RegistrarFalloAsync(Exception excepcion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(excepcion);
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Estado e = LeerEstado();
            if (!e.Activada)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(e.IdInstalacion))
            {
                e.IdInstalacion = Guid.NewGuid().ToString("N");
                FicheroJson.Escribir(RutaEstado, e);
            }

            string traza = Anonimizar(excepcion);
            InformeFallo informe = new(Guid.NewGuid().ToString("N")[..12], _reloj(), excepcion.GetType().FullName ?? excepcion.GetType().Name, traza, _versionApp(), RuntimeInformation.OSDescription, e.IdInstalacion!);
            Directory.CreateDirectory(CarpetaPendientes);
            if (Directory.GetFiles(CarpetaPendientes, "*.json").Length >= MaximoPendientes)
            {
                string masAntiguo = Directory.GetFiles(CarpetaPendientes, "*.json").OrderBy(File.GetCreationTimeUtc).First();
                File.Delete(masAntiguo);
            }

            FicheroJson.Escribir(Path.Combine(CarpetaPendientes, informe.Id + ".json"), informe);
            return informe;
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public string VistaPrevia(InformeFallo informe)
    {
        ArgumentNullException.ThrowIfNull(informe);
        string json = JsonSerializer.Serialize(informe, FicheroJson.Opciones);
        return json.Length <= MaximoBytesInforme ? json : json[..MaximoBytesInforme];
    }

    /// <inheritdoc />
    public async Task<int> EnviarAprobadosAsync(IReadOnlyCollection<string> idsAprobados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(idsAprobados);
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Estado e = LeerEstado();
            if (!e.Activada || string.IsNullOrWhiteSpace(e.Destino) || idsAprobados.Count == 0 || _demo?.EsSimulado == true)
            {
                return 0;
            }

            int enviados = 0;
            foreach (InformeFallo informe in LeerPendientes().Where(i => idsAprobados.Contains(i.Id)))
            {
                if (await _destino.EnviarAsync(e.Destino, VistaPrevia(informe), ct).ConfigureAwait(false))
                {
                    File.Delete(Path.Combine(CarpetaPendientes, informe.Id + ".json"));
                    enviados++;
                }
            }

            return enviados;
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <inheritdoc />
    public async Task BorrarTodoAsync(CancellationToken ct = default)
    {
        await _cerrojo.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            BorrarPendientes();
            Estado e = LeerEstado();
            e.IdInstalacion = null;
            FicheroJson.Escribir(RutaEstado, e);
        }
        finally
        {
            _cerrojo.Release();
        }
    }

    /// <summary>Convierte una excepcion en una traza anonima: tipos y metodos, sin rutas, argumentos ni mensajes.</summary>
    /// <param name="excepcion">Excepcion.</param>
    /// <returns>Traza anonima (como maximo 16 KB).</returns>
    public static string Anonimizar(Exception excepcion)
    {
        ArgumentNullException.ThrowIfNull(excepcion);
        List<string> lineas = [];
        for (Exception? actual = excepcion; actual is not null && lineas.Count < 200; actual = actual.InnerException)
        {
            lineas.Add("[" + (actual.GetType().FullName ?? actual.GetType().Name) + "]");
            foreach (string linea in (actual.StackTrace ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                Match m = FrameTraza().Match(linea.TrimEnd('\r'));
                if (m.Success)
                {
                    lineas.Add("  at " + m.Groups[1].Value);
                }
            }
        }

        string texto = string.Join('\n', lineas);
        return texto.Length <= 16 * 1024 ? texto : texto[..(16 * 1024)];
    }

    private Estado LeerEstado() => FicheroJson.Leer(RutaEstado, () => new Estado());

    private List<InformeFallo> LeerPendientes()
    {
        if (!Directory.Exists(CarpetaPendientes))
        {
            return [];
        }

        return Directory.GetFiles(CarpetaPendientes, "*.json")
            .Select(f => FicheroJson.Leer<InformeFallo?>(f, () => null))
            .Where(i => i is not null)
            .Select(i => i!)
            .OrderBy(i => i.Fecha)
            .ToList();
    }

    private void BorrarPendientes()
    {
        if (Directory.Exists(CarpetaPendientes))
        {
            Directory.Delete(CarpetaPendientes, recursive: true);
        }
    }

    [GeneratedRegex("^\\s*at\\s+([^\\(\\s]+)")]
    private static partial Regex FrameTraza();

    private sealed class Estado
    {
        /// <summary>Indica si el usuario ha activado la telemetria (desactivada por defecto).</summary>
        public bool Activada { get; set; }

        /// <summary>Destino al que se envia la telemetria, o nulo si no hay.</summary>
        public string? Destino { get; set; }

        /// <summary>Identificador anonimo de la instalacion, o nulo si aun no se ha generado.</summary>
        public string? IdInstalacion { get; set; }
    }

    private sealed class DestinoTelemetriaNulo : IDestinoTelemetria
    {
        /// <summary>Emisor nulo: descarta el envio y devuelve falso sin salir a la red.</summary>
        public Task<bool> EnviarAsync(string destino, string cuerpoJson, CancellationToken ct = default) => Task.FromResult(false);
    }
}

/// <summary>
/// Destino HTTP de telemetria: solo HTTPS (o HTTP a localhost), sin redirecciones y con tiempo limite. No se registra por defecto: sin destino
/// propio configurado por el usuario nunca se envia nada.
/// </summary>
public sealed class DestinoTelemetriaHttp : IDestinoTelemetria
{
    private readonly HttpClient _http;

    /// <summary>Crea el destino.</summary>
    /// <param name="http">Cliente HTTP (nulo: uno sin redirecciones y con 10 s de limite).</param>
    public DestinoTelemetriaHttp(HttpClient? http = null)
    {
        _http = http ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };
    }

    /// <inheritdoc />
    public async Task<bool> EnviarAsync(string destino, string cuerpoJson, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(destino, UriKind.Absolute, out Uri? uri) || !(uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            return false;
        }

        try
        {
            using StringContent contenido = new(cuerpoJson, System.Text.Encoding.UTF8, "application/json");
            using HttpResponseMessage r = await _http.PostAsync(uri, contenido, ct).ConfigureAwait(false);
            return r.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }
}
