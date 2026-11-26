using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace RadioAficionado.Escritorio.Rig;

/// <summary>
/// Opciones para localizar o iniciar el Servicio local.
/// </summary>
/// <param name="UrlBase">URL base del Servicio (por defecto <c>http://localhost:5200</c>).</param>
/// <param name="RutaEjecutable">Ruta del ejecutable o de la DLL del Servicio (null: se busca junto a la aplicacion).</param>
/// <param name="TiempoEspera">Tiempo maximo que se espera a que responda tras iniciarlo (30 s por defecto).</param>
/// <param name="IntervaloSondeo">Cada cuanto se pregunta si ya responde (500 ms por defecto).</param>
public sealed record OpcionesServicioLocal(string UrlBase, string? RutaEjecutable, TimeSpan TiempoEspera, TimeSpan IntervaloSondeo)
{
    /// <summary>Opciones por defecto, con las variables de entorno <c>RADIOAFICIONADO_SERVICIO_URL</c> y <c>RADIOAFICIONADO_SERVICIO_RUTA</c> si existen.</summary>
    /// <returns>Opciones.</returns>
    public static OpcionesServicioLocal Predeterminadas()
    {
        string? url = Environment.GetEnvironmentVariable("RADIOAFICIONADO_SERVICIO_URL");
        string? ruta = Environment.GetEnvironmentVariable("RADIOAFICIONADO_SERVICIO_RUTA");
        return new OpcionesServicioLocal(
            string.IsNullOrWhiteSpace(url) ? "http://localhost:5200" : url.TrimEnd('/'),
            string.IsNullOrWhiteSpace(ruta) ? null : ruta,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMilliseconds(500));
    }

    /// <summary>URL del hub de radio.</summary>
    public string UrlHub => UrlBase.TrimEnd('/') + "/hubs/rig";

    /// <summary>URL del health check.</summary>
    public string UrlSalud => UrlBase.TrimEnd('/') + "/health";
}

/// <summary>Comprueba si el Servicio responde.</summary>
public interface IComprobadorSaludServicio
{
    /// <summary>Pregunta al health check del Servicio.</summary>
    /// <param name="urlSalud">URL completa del health check.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si responde correctamente. Nunca lanza.</returns>
    Task<bool> EstaArribaAsync(string urlSalud, CancellationToken ct = default);
}

/// <summary>Lanza procesos (permite sustituirlo por un doble en las pruebas).</summary>
public interface ILanzadorProcesos
{
    /// <summary>True si el archivo existe.</summary>
    /// <param name="ruta">Ruta del archivo.</param>
    /// <returns>True si existe.</returns>
    bool Existe(string ruta);

    /// <summary>Lanza un proceso sin shell, sin ventana y con los argumentos como lista (nunca como una linea de texto).</summary>
    /// <param name="archivo">Ejecutable.</param>
    /// <param name="argumentos">Argumentos.</param>
    /// <param name="carpetaTrabajo">Carpeta de trabajo.</param>
    void Lanzar(string archivo, IReadOnlyList<string> argumentos, string? carpetaTrabajo);
}

/// <summary>Resultado de asegurar que el Servicio local esta disponible.</summary>
/// <param name="Disponible">True si el Servicio responde.</param>
/// <param name="LoIniciamos">True si lo ha iniciado este intento.</param>
/// <param name="Codigo">Codigo estable del mensaje (<c>servicio_ok</c>, <c>servicio_iniciado</c>, <c>servicio_no_encontrado</c>, <c>servicio_no_arranca</c>, <c>servicio_error_lanzar</c>).</param>
/// <param name="Mensaje">Texto para el usuario en su idioma, que explica que hacer si no esta disponible.</param>
public sealed record ResultadoLocalizacionServicio(bool Disponible, bool LoIniciamos, string Codigo, string Mensaje);

/// <summary>Localiza o inicia el Servicio local.</summary>
public interface ILocalizadorServicioLocal
{
    /// <summary>Opciones en uso.</summary>
    OpcionesServicioLocal Opciones { get; }

    /// <summary>Comprueba el Servicio; si no responde intenta iniciarlo y esperar. Nunca lanza ni bloquea la interfaz.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado con mensaje explicativo.</returns>
    Task<ResultadoLocalizacionServicio> AsegurarAsync(CancellationToken ct = default);
}

/// <summary>
/// Localiza el Servicio (<c>RadioAficionado.Servicio</c>) y, si no esta en marcha, lo inicia (patron del Lanzador): ejecutable junto a
/// Escritorio, ruta configurada o <c>dotnet RadioAficionado.Servicio.dll</c>. Si no lo consigue, explica como iniciarlo (Art. 12).
/// </summary>
public sealed class LocalizadorServicioLocal : ILocalizadorServicioLocal
{
    private readonly IComprobadorSaludServicio _comprobador;
    private readonly ILanzadorProcesos _lanzador;
    private readonly ILogger<LocalizadorServicioLocal>? _logger;
    private readonly string _carpetaBase;
    private readonly SemaphoreSlim _candado = new(1, 1);

    /// <inheritdoc />
    public OpcionesServicioLocal Opciones { get; }

    /// <summary>Crea el localizador.</summary>
    /// <param name="comprobador">Comprobador de salud.</param>
    /// <param name="lanzador">Lanzador de procesos.</param>
    /// <param name="opciones">Opciones (por defecto las predeterminadas).</param>
    /// <param name="carpetaBase">Carpeta donde buscar el Servicio (por defecto la de la aplicacion).</param>
    /// <param name="logger">Registro (opcional).</param>
    public LocalizadorServicioLocal(
        IComprobadorSaludServicio comprobador,
        ILanzadorProcesos lanzador,
        OpcionesServicioLocal? opciones = null,
        string? carpetaBase = null,
        ILogger<LocalizadorServicioLocal>? logger = null)
    {
        _comprobador = comprobador ?? throw new ArgumentNullException(nameof(comprobador));
        _lanzador = lanzador ?? throw new ArgumentNullException(nameof(lanzador));
        Opciones = opciones ?? OpcionesServicioLocal.Predeterminadas();
        _carpetaBase = carpetaBase ?? AppContext.BaseDirectory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<ResultadoLocalizacionServicio> AsegurarAsync(CancellationToken ct = default)
    {
        try
        {
            // Un solo intento a la vez: dos paneles no deben lanzar dos Servicios.
            await _candado.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                return await AsegurarInternoAsync(ct).ConfigureAwait(false);
            }
            finally
            {
                _candado.Release();
            }
        }
        catch (OperationCanceledException)
        {
            return Resultado(false, false, "servicio_no_arranca", "Rig_Servicio_NoArranca",
                ((int)Opciones.TiempoEspera.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture), Opciones.UrlBase);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Error inesperado al localizar el Servicio local.");
            return Resultado(false, false, "servicio_error_lanzar", "Rig_Servicio_ErrorLanzar", ex.Message, Opciones.UrlBase);
        }
    }

    private async Task<ResultadoLocalizacionServicio> AsegurarInternoAsync(CancellationToken ct)
    {
        if (await _comprobador.EstaArribaAsync(Opciones.UrlSalud, ct).ConfigureAwait(false))
        {
            return Resultado(true, false, "servicio_ok", "Rig_Servicio_Ok");
        }

        (string Archivo, IReadOnlyList<string> Argumentos, string? Carpeta)? orden = BuscarOrdenDeInicio();
        if (orden is null)
        {
            return Resultado(false, false, "servicio_no_encontrado", "Rig_Servicio_NoEncontrado", Opciones.UrlBase);
        }

        try
        {
            _lanzador.Lanzar(orden.Value.Archivo, orden.Value.Argumentos, orden.Value.Carpeta);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo lanzar el Servicio local.");
            return Resultado(false, false, "servicio_error_lanzar", "Rig_Servicio_ErrorLanzar", ex.Message, Opciones.UrlBase);
        }

        TimeSpan transcurrido = TimeSpan.Zero;
        while (transcurrido < Opciones.TiempoEspera)
        {
            await Task.Delay(Opciones.IntervaloSondeo, ct).ConfigureAwait(false);
            transcurrido += Opciones.IntervaloSondeo;
            if (await _comprobador.EstaArribaAsync(Opciones.UrlSalud, ct).ConfigureAwait(false))
            {
                return Resultado(true, true, "servicio_iniciado", "Rig_Servicio_Iniciado");
            }
        }

        return Resultado(false, true, "servicio_no_arranca", "Rig_Servicio_NoArranca",
            ((int)Opciones.TiempoEspera.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture), Opciones.UrlBase);
    }

    private (string Archivo, IReadOnlyList<string> Argumentos, string? Carpeta)? BuscarOrdenDeInicio()
    {
        List<string> candidatos = new();
        if (!string.IsNullOrWhiteSpace(Opciones.RutaEjecutable))
        {
            candidatos.Add(Opciones.RutaEjecutable);
        }

        candidatos.Add(Path.Combine(_carpetaBase, OperatingSystem.IsWindows() ? "RadioAficionado.Servicio.exe" : "RadioAficionado.Servicio"));
        candidatos.Add(Path.Combine(_carpetaBase, "RadioAficionado.Servicio.dll"));

        foreach (string candidato in candidatos)
        {
            if (!_lanzador.Existe(candidato))
            {
                continue;
            }

            string? carpeta = Path.GetDirectoryName(candidato);
            return candidato.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? ("dotnet", new[] { candidato }, carpeta)
                : (candidato, Array.Empty<string>(), carpeta);
        }

        return null;
    }

    private static ResultadoLocalizacionServicio Resultado(bool disponible, bool iniciado, string codigo, string clave, params object[] argumentos)
    {
        return new ResultadoLocalizacionServicio(disponible, iniciado, codigo, TextosRig.Instancia.Formatear(clave, argumentos));
    }
}

/// <summary>Comprobador real: peticion GET al health check con tiempo limite corto.</summary>
public sealed class ComprobadorSaludServicioHttp : IComprobadorSaludServicio
{
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };

    /// <inheritdoc />
    public async Task<bool> EstaArribaAsync(string urlSalud, CancellationToken ct = default)
    {
        try
        {
            using HttpResponseMessage respuesta = await _http.GetAsync(urlSalud, ct).ConfigureAwait(false);
            return respuesta.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>Lanzador real: <c>Process.Start</c> sin shell, sin ventana y con lista de argumentos.</summary>
public sealed class LanzadorProcesosSistema : ILanzadorProcesos
{
    /// <inheritdoc />
    public bool Existe(string ruta) => File.Exists(ruta);

    /// <inheritdoc />
    public void Lanzar(string archivo, IReadOnlyList<string> argumentos, string? carpetaTrabajo)
    {
        ProcessStartInfo info = new()
        {
            FileName = archivo,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        if (!string.IsNullOrWhiteSpace(carpetaTrabajo))
        {
            info.WorkingDirectory = carpetaTrabajo;
        }

        foreach (string argumento in argumentos)
        {
            info.ArgumentList.Add(argumento);
        }

        // El Servicio no se vincula al ciclo de vida de Escritorio: otros clientes (web local, Lanzador) tambien lo usan.
        Process.Start(info)?.Dispose();
    }
}
