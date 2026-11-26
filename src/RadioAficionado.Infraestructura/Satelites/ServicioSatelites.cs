using System.Text;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Infraestructura.Satelites;

/// <summary>
/// Implementación del servicio de tracking de satélites amateur.
/// Combina el catálogo estático de satélites con el propagador SGP4 (<see cref="PropagadorSgp4"/>).
/// Los elementos orbitales (TLE) se guardan en disco con fecha (copia validada con suma de verificación), se descargan de la
/// fuente configurada con tamaño y tiempo máximos, se reintentan con espera creciente y, sin conexión, se usa la última copia.
/// </summary>
public sealed class ServicioSatelites : IServicioSatelites, IFuenteElementosOrbitales
{
    private static readonly TimeSpan _esperaMinimaReintento = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _esperaMaximaReintento = TimeSpan.FromHours(6);

    private readonly ILogger<ServicioSatelites> _logger;
    private readonly HttpClient _clienteHttp;
    private readonly ConfiguracionSatelites _configuracion;
    private readonly IAlmacenTle? _almacen;
    private readonly TimeProvider _reloj;

    /// <summary>Cache de TLEs indexados por número NORAD.</summary>
    private Dictionary<int, Tle> _cacheTle = new();

    /// <summary>Bloques de texto originales por NORAD (para guardar y combinar).</summary>
    private Dictionary<int, string> _bloques = new();

    private DateTime _fechaCopia = DateTime.MinValue;
    private string _origenCopia = "ninguno";
    private DateTime _proximoIntentoRed = DateTime.MinValue;
    private int _fallosConsecutivos;
    private bool _almacenCargado;

    /// <summary>Semáforo para proteger la carga y descarga concurrente de TLEs.</summary>
    private readonly SemaphoreSlim _semaforoTle = new(1, 1);

    /// <summary>
    /// Crea una nueva instancia del servicio de satélites.
    /// </summary>
    /// <param name="logger">Logger de Microsoft.Extensions.Logging.</param>
    /// <param name="clienteHttp">Cliente HTTP para descargar TLEs.</param>
    /// <param name="configuracion">Configuración del servicio.</param>
    /// <param name="almacen">Almacén persistente de elementos orbitales (opcional; sin él solo hay caché en memoria).</param>
    /// <param name="reloj">Reloj (opcional; por defecto el del sistema).</param>
    public ServicioSatelites(
        ILogger<ServicioSatelites> logger,
        HttpClient clienteHttp,
        ConfiguracionSatelites configuracion,
        IAlmacenTle? almacen = null,
        TimeProvider? reloj = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _clienteHttp = clienteHttp ?? throw new ArgumentNullException(nameof(clienteHttp));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _almacen = almacen;
        _reloj = reloj ?? TimeProvider.System;
    }

    private DateTime Ahora => _reloj.GetUtcNow().UtcDateTime;

    /// <inheritdoc />
    public Task<IReadOnlyList<SateliteAmateur>> ObtenerSatelitesAsync(CancellationToken ct = default)
    {
        IReadOnlyList<SateliteAmateur> satelites = CatalogoSatelites.ObtenerTodos();
        return Task.FromResult(satelites);
    }

    /// <inheritdoc />
    public async Task<PosicionSatelite> CalcularPosicionAsync(
        int noradId,
        Coordenadas observador,
        DateTime momento,
        CancellationToken ct = default)
    {
        Tle tle = await ObtenerTleAsync(noradId, ct).ConfigureAwait(false);
        PosicionSatelite posicion = CalculadorOrbital.CalcularPosicion(tle, observador, momento);
        return posicion;
    }

    /// <inheritdoc />
    public async Task<EstadoDopplerSatelite> CalcularEstadoAsync(int norad, Coordenadas observador, DateTime momento, CancellationToken ct = default)
    {
        Tle tle = await ObtenerTleAsync(norad, ct).ConfigureAwait(false);
        return CalculadorOrbital.CalcularEstado(tle, observador, momento);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<PasoSatelite>> PredecirPasosAsync(
        int noradId,
        Coordenadas observador,
        DateTime desde,
        DateTime hasta,
        CancellationToken ct = default)
    {
        return PredecirPasosAsync(noradId, observador, desde, hasta, _configuracion.ElevacionMinimaPaso, ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PasoSatelite>> PredecirPasosAsync(
        int noradId,
        Coordenadas observador,
        DateTime desde,
        DateTime hasta,
        double elevacionMinima,
        CancellationToken ct = default)
    {
        Tle tle = await ObtenerTleAsync(noradId, ct).ConfigureAwait(false);
        SateliteAmateur? satelite = CatalogoSatelites.BuscarPorNorad(noradId);

        if (satelite is null)
        {
            satelite = new SateliteAmateur(noradId, $"NORAD-{noradId}", $"N-{noradId}", Array.Empty<TransponderSatelite>(), true);
        }

        IReadOnlyList<PasoSatelite> pasos = CalculadorOrbital.PredecirPasos(
            tle, satelite, observador, desde, hasta, elevacionMinima);

        _logger.LogInformation(
            "Predichos {CantidadPasos} pasos para {Satelite} entre {Desde} y {Hasta}",
            pasos.Count, satelite.Nombre, desde, hasta);

        return pasos;
    }

    /// <inheritdoc />
    public async Task<PasoSatelite?> ObtenerProximoPasoAsync(
        int noradId,
        Coordenadas observador,
        CancellationToken ct = default)
    {
        DateTime ahora = Ahora;
        DateTime hasta = ahora.AddHours(24);

        IReadOnlyList<PasoSatelite> pasos = await PredecirPasosAsync(
            noradId, observador, ahora, hasta, ct).ConfigureAwait(false);

        if (pasos.Count == 0)
        {
            return null;
        }

        return pasos[0];
    }

    /// <inheritdoc />
    public async Task<InfoElementosOrbitales> ObtenerInfoAsync(int norad, CancellationToken ct = default)
    {
        await CargarDeAlmacenAsync(ct).ConfigureAwait(false);
        if (!_cacheTle.TryGetValue(norad, out Tle? tle))
        {
            return new InfoElementosOrbitales(norad, null, _fechaCopia == DateTime.MinValue ? null : _fechaCopia, null, NivelAntiguedadTle.Desconocido);
        }

        double dias = (Ahora - tle.Epoca).TotalDays;
        return new InfoElementosOrbitales(norad, tle.Epoca, _fechaCopia == DateTime.MinValue ? null : _fechaCopia, dias, InfoElementosOrbitales.Clasificar(dias));
    }

    /// <inheritdoc />
    public async Task<ResultadoActualizacionTle> ActualizarAsync(bool forzar, CancellationToken ct = default)
    {
        await _semaforoTle.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await CargarDeAlmacenInternoAsync(ct).ConfigureAwait(false);
            return await DescargarInternoAsync(forzar, ct).ConfigureAwait(false);
        }
        finally
        {
            _semaforoTle.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ResultadoActualizacionTle> ImportarAsync(string texto, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(texto) || texto.Length > _configuracion.TamanoMaximoDescargaBytes)
        {
            return new ResultadoActualizacionTle(false, 0, 0, "archivo", "archivo_invalido", null);
        }

        ResultadoAnalisisTle analisis = CalculadorOrbital.AnalizarTle(texto, true);
        if (analisis.Elementos.Count == 0)
        {
            return new ResultadoActualizacionTle(false, 0, analisis.Descartados, "archivo", "sin_elementos_validos", null);
        }

        await _semaforoTle.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await CargarDeAlmacenInternoAsync(ct).ConfigureAwait(false);
            Combinar(analisis, true);
            await GuardarCopiaAsync("archivo", ct).ConfigureAwait(false);
            return new ResultadoActualizacionTle(true, analisis.Elementos.Count, analisis.Descartados, "archivo", null, _fechaCopia);
        }
        finally
        {
            _semaforoTle.Release();
        }
    }

    /// <summary>
    /// Obtiene el TLE de un satélite, cargando la copia guardada y descargando si procede.
    /// </summary>
    /// <param name="noradId">Número NORAD del satélite.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>TLE del satélite.</returns>
    /// <exception cref="InvalidOperationException">Si no se encuentra el TLE del satélite.</exception>
    private async Task<Tle> ObtenerTleAsync(int noradId, CancellationToken ct)
    {
        await ActualizarCacheTleAsync(ct).ConfigureAwait(false);

        if (_cacheTle.TryGetValue(noradId, out Tle? tle))
        {
            return tle;
        }

        throw new InvalidOperationException(
            $"No se encontró TLE para el satélite NORAD {noradId}. " +
            "Verifique que el satélite existe y que hay una copia de elementos orbitales (descarga o importación).");
    }

    private async Task CargarDeAlmacenAsync(CancellationToken ct)
    {
        await _semaforoTle.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await CargarDeAlmacenInternoAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _semaforoTle.Release();
        }
    }

    private async Task CargarDeAlmacenInternoAsync(CancellationToken ct)
    {
        if (_almacenCargado)
        {
            return;
        }

        _almacenCargado = true;
        if (_almacen is null)
        {
            return;
        }

        TleGuardado? copia = await _almacen.LeerAsync(ct).ConfigureAwait(false);
        if (copia is null)
        {
            return;
        }

        ResultadoAnalisisTle analisis = CalculadorOrbital.AnalizarTle(copia.Texto, true);
        Combinar(analisis, false);
        _fechaCopia = copia.FechaUtc;
        _origenCopia = copia.Origen;
        _logger.LogInformation("Elementos orbitales cargados de la copia local: {Cantidad} satélites (copia del {Fecha:u})", analisis.Elementos.Count, copia.FechaUtc);
    }

    /// <summary>
    /// Actualiza la cache de TLEs si hace falta: carga la copia local y, si la descarga automática está activa y el
    /// intervalo y la espera de reintento lo permiten, descarga una copia nueva.
    /// </summary>
    /// <param name="ct">Token de cancelación.</param>
    private async Task ActualizarCacheTleAsync(CancellationToken ct)
    {
        TimeSpan intervalo = TimeSpan.FromMinutes(_configuracion.IntervaloActualizacionTleMinutos);
        if (_cacheTle.Count > 0 && Ahora - _fechaCopia < intervalo)
        {
            return;
        }

        await _semaforoTle.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await CargarDeAlmacenInternoAsync(ct).ConfigureAwait(false);

            // Doble verificación después de obtener el semáforo
            if (_cacheTle.Count > 0 && Ahora - _fechaCopia < intervalo)
            {
                return;
            }

            if (!_configuracion.DescargaAutomatica)
            {
                if (_cacheTle.Count == 0)
                {
                    throw new InvalidOperationException("No hay copia de elementos orbitales y la descarga automática está desactivada.");
                }

                return;
            }

            if (Ahora < _proximoIntentoRed)
            {
                if (_cacheTle.Count == 0)
                {
                    throw new InvalidOperationException("No hay copia de elementos orbitales y la fuente no responde; se reintentará más tarde.");
                }

                return;
            }

            ResultadoActualizacionTle resultado = await DescargarInternoAsync(false, ct).ConfigureAwait(false);
            if (!resultado.Exito && _cacheTle.Count == 0)
            {
                throw new InvalidOperationException("No se pudieron descargar los TLEs y no hay cache disponible.");
            }
        }
        finally
        {
            _semaforoTle.Release();
        }
    }

    private async Task<ResultadoActualizacionTle> DescargarInternoAsync(bool forzar, CancellationToken ct)
    {
        DateTime ahora = Ahora;
        if (!forzar && ahora < _proximoIntentoRed)
        {
            return new ResultadoActualizacionTle(false, _cacheTle.Count, 0, "cache", "espera_reintento", _fechaCopia == DateTime.MinValue ? null : _fechaCopia);
        }

        if (!Uri.TryCreate(_configuracion.UrlTle, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return new ResultadoActualizacionTle(false, _cacheTle.Count, 0, "cache", "url_no_https", _fechaCopia == DateTime.MinValue ? null : _fechaCopia);
        }

        try
        {
            _logger.LogInformation("Descargando TLEs desde {Url}", _configuracion.UrlTle);
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(_configuracion.TiempoMaximoDescargaSegundos));
            string texto = await LeerLimitadoAsync(uri, limite.Token).ConfigureAwait(false);

            ResultadoAnalisisTle analisis = CalculadorOrbital.AnalizarTle(texto, true);
            if (analisis.Elementos.Count == 0)
            {
                throw new InvalidDataException("La descarga no contiene elementos orbitales válidos.");
            }

            Combinar(analisis, true);
            _fallosConsecutivos = 0;
            _proximoIntentoRed = DateTime.MinValue;
            await GuardarCopiaAsync("red", ct).ConfigureAwait(false);
            _logger.LogInformation("TLEs actualizados: {Cantidad} satélites cargados, {Descartados} descartados", analisis.Elementos.Count, analisis.Descartados);
            return new ResultadoActualizacionTle(true, analisis.Elementos.Count, analisis.Descartados, "red", null, _fechaCopia);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or TaskCanceledException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            _fallosConsecutivos++;
            double minutos = Math.Min(_esperaMaximaReintento.TotalMinutes, _esperaMinimaReintento.TotalMinutes * Math.Pow(2.0, _fallosConsecutivos - 1));
            _proximoIntentoRed = ahora.AddMinutes(minutos);
            _logger.LogWarning(ex, "Error descargando TLEs (intento {Intento}). Se usará la copia anterior si existe; próximo intento en {Minutos:F0} min.", _fallosConsecutivos, minutos);
            return new ResultadoActualizacionTle(false, _cacheTle.Count, 0, "cache", ex is InvalidDataException ? "contenido_invalido" : "sin_conexion", _fechaCopia == DateTime.MinValue ? null : _fechaCopia);
        }
    }

    private async Task<string> LeerLimitadoAsync(Uri uri, CancellationToken ct)
    {
        using HttpResponseMessage respuesta = await _clienteHttp.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        respuesta.EnsureSuccessStatusCode();
        long? longitud = respuesta.Content.Headers.ContentLength;
        if (longitud.HasValue && longitud.Value > _configuracion.TamanoMaximoDescargaBytes)
        {
            throw new InvalidDataException("La descarga supera el tamaño máximo.");
        }

        await using Stream flujo = await respuesta.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using MemoryStream memoria = new();
        byte[] buffer = new byte[16 * 1024];
        int leidos;
        while ((leidos = await flujo.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            memoria.Write(buffer, 0, leidos);
            if (memoria.Length > _configuracion.TamanoMaximoDescargaBytes)
            {
                throw new InvalidDataException("La descarga supera el tamaño máximo.");
            }
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    private void Combinar(ResultadoAnalisisTle analisis, bool actualizarFecha)
    {
        Dictionary<int, Tle> nuevos = new(_cacheTle);
        Dictionary<int, string> bloques = new(_bloques);
        IReadOnlyList<string> textos = analisis.Bloques ?? Array.Empty<string>();
        for (int i = 0; i < analisis.Elementos.Count; i++)
        {
            Tle tle = analisis.Elementos[i];
            if (nuevos.TryGetValue(tle.NumeroNorad, out Tle? existente) && existente.Epoca > tle.Epoca)
            {
                continue;
            }

            nuevos[tle.NumeroNorad] = tle;
            if (i < textos.Count)
            {
                bloques[tle.NumeroNorad] = textos[i];
            }
        }

        _cacheTle = nuevos;
        _bloques = bloques;
        if (actualizarFecha)
        {
            _fechaCopia = Ahora;
        }
    }

    private async Task GuardarCopiaAsync(string origen, CancellationToken ct)
    {
        _origenCopia = origen;
        if (_almacen is null || _bloques.Count == 0)
        {
            return;
        }

        try
        {
            string texto = string.Join('\n', _bloques.Values);
            await _almacen.GuardarAsync(new TleGuardado(texto, _fechaCopia, origen), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.LogWarning(ex, "No se pudo guardar la copia de elementos orbitales; se mantiene solo en memoria.");
        }
    }
}
