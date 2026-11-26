using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.Satelites;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Servicio.Satelites;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// API REST para consultar pasos de satelites amateur con la ubicacion real de la estacion, el catalogo con transpondedores, la
/// antiguedad de los elementos orbitales y su actualizacion o importacion.
/// </summary>
[Route("api/satelites")]
[ApiController]
public sealed class SatelitesApiController : ControllerBase
{
    private readonly IServicioSatelites _servicioSatelites;
    private readonly IFuenteElementosOrbitales? _fuente;
    private readonly IServicioConfiguracion? _configuracion;
    private readonly IRepositorioAjustesSeguimiento? _ajustes;
    private readonly ILogger<SatelitesApiController> _logger;

    /// <summary>
    /// Crea el controlador API de satelites.
    /// </summary>
    public SatelitesApiController(
        IServicioSatelites servicioSatelites,
        ILogger<SatelitesApiController> logger,
        IFuenteElementosOrbitales? fuente = null,
        IServicioConfiguracion? configuracion = null,
        IRepositorioAjustesSeguimiento? ajustes = null)
    {
        _servicioSatelites = servicioSatelites ?? throw new ArgumentNullException(nameof(servicioSatelites));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _fuente = fuente;
        _configuracion = configuracion;
        _ajustes = ajustes;
    }

    private async Task<Coordenadas?> ObtenerObservadorAsync(CancellationToken ct)
    {
        if (_configuracion is null)
        {
            return null;
        }

        ConfiguracionCompleta? completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        return UbicacionEstacion.Resolver(completa?.Estacion);
    }

    /// <summary>
    /// Obtiene los proximos pases de satelites amateur. Si se proporciona un satelite
    /// especifico, devuelve los pases de ese satelite; si no, devuelve datos generales.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ObtenerPases(
        [FromQuery] string? satelite = null,
        CancellationToken ct = default)
    {
        // La ubicacion es la de la estacion del usuario (cuadricula o coordenadas de la configuracion). Sin ubicacion no se inventa una:
        // se pide configurarla.
        Coordenadas? observadorConfigurado = await ObtenerObservadorAsync(ct).ConfigureAwait(false);
        if (!observadorConfigurado.HasValue)
        {
            return Ok(new { pases = Array.Empty<object>(), requiereUbicacion = true });
        }

        Coordenadas observador = observadorConfigurado.Value;
        double elevacionMinima = _ajustes?.Actual.ElevacionMinimaPredicciones ?? 5.0;

        IReadOnlyList<SateliteAmateur> catalogoSatelites;
        try
        {
            catalogoSatelites = await _servicioSatelites
                .ObtenerSatelitesAsync(ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Sin catalogo no hay pasos: se devuelve la lista vacia con el motivo (nunca datos inventados).
            _logger.LogWarning(ex, "Fallo al obtener el catalogo de satelites (TLE).");
            return Ok(new { pases = Array.Empty<object>(), error = "sin_elementos" });
        }

        if (catalogoSatelites.Count == 0)
        {
            return Ok(new { pases = Array.Empty<object>(), error = "sin_catalogo" });
        }

        List<object> pasesDto = new();
        DateTime ahora = DateTime.UtcNow;
        DateTime hasta = ahora.AddHours(24);

        // Si se solicita un satelite especifico, buscar por nombre
        IEnumerable<SateliteAmateur> satelitesFiltrados = catalogoSatelites;
        if (!string.IsNullOrWhiteSpace(satelite))
        {
            satelitesFiltrados = catalogoSatelites.Where(s =>
                s.Nombre.Contains(satelite, StringComparison.OrdinalIgnoreCase)
                || s.Indicativo.Contains(satelite, StringComparison.OrdinalIgnoreCase));
        }

        foreach (SateliteAmateur sat in satelitesFiltrados.Take(10))
        {
            try
            {
                IReadOnlyList<PasoSatelite> pasos = _fuente is not null
                    ? await _fuente.PredecirPasosAsync(sat.NumeroNorad, observador, ahora, hasta, elevacionMinima, ct).ConfigureAwait(false)
                    : await _servicioSatelites.PredecirPasosAsync(sat.NumeroNorad, observador, ahora, hasta, ct).ConfigureAwait(false);

                foreach (PasoSatelite paso in pasos.Take(3))
                {
                    pasesDto.Add(new
                    {
                        satelite = sat.Nombre,
                        indicativo = sat.Indicativo,
                        norad = sat.NumeroNorad,
                        aos = paso.Aos.ToString("yyyy-MM-dd HH:mm:ss"),
                        los = paso.Los.ToString("yyyy-MM-dd HH:mm:ss"),
                        elevacionMaxima = Math.Round(paso.ElevacionMaxima, 1),
                        azimutAos = Math.Round(paso.AzimutAos, 0),
                        azimutLos = Math.Round(paso.AzimutLos, 0),
                        duracionSegundos = (int)paso.DuracionSegundos,
                        altaElevacion = paso.EsAltaElevacion
                    });
                }
            }
            catch (Exception ex)
            {
                // Ignorar satelites que fallan en la prediccion, pero dejar traza
                _logger.LogDebug(
                    ex,
                    "Fallo la prediccion de pasos para el satelite {Satelite} (NORAD {Norad}).",
                    sat.Nombre,
                    sat.NumeroNorad);
            }
        }

        return Ok(new { pases = pasesDto });
    }

    /// <summary>
    /// Pasos de los satelites favoritos (o del indicado) para la estacion del usuario con filtros de elevacion minima, solo de dia,
    /// solo de alta elevacion y franja horaria UTC. Ordenados por hora de inicio.
    /// </summary>
    [HttpGet("pasos")]
    public async Task<IActionResult> ObtenerPasos(
        [FromQuery] int? norad = null,
        [FromQuery] int horas = 24,
        [FromQuery] double? elevacionMinima = null,
        [FromQuery] bool soloDia = false,
        [FromQuery] bool soloAlta = false,
        [FromQuery] int horaDesde = 0,
        [FromQuery] int horaHasta = 0,
        CancellationToken ct = default)
    {
        (IReadOnlyList<PasoSatelite>? pasos, IActionResult? error) = await CalcularPasosAsync(norad, horas, elevacionMinima, soloDia, soloAlta, horaDesde, horaHasta, ct).ConfigureAwait(false);
        if (error is not null || pasos is null)
        {
            return error!;
        }

        return Ok(new
        {
            pases = pasos.Select(p => new
            {
                satelite = p.Satelite.Nombre,
                indicativo = p.Satelite.Indicativo,
                norad = p.Satelite.NumeroNorad,
                aos = p.Aos.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                los = p.Los.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                elevacionMaxima = Math.Round(p.ElevacionMaxima, 1),
                azimutAos = Math.Round(p.AzimutAos, 0),
                azimutLos = Math.Round(p.AzimutLos, 0),
                direccion = RosaDeVientos.Texto(p.AzimutAos) + ">" + RosaDeVientos.Texto(p.AzimutLos),
                duracionSegundos = (int)p.DuracionSegundos,
                altaElevacion = p.EsAltaElevacion
            })
        });
    }

    /// <summary>Los mismos pasos como calendario iCalendar (.ics).</summary>
    [HttpGet("pasos.ics")]
    public async Task<IActionResult> ObtenerPasosIcs(
        [FromQuery] int? norad = null,
        [FromQuery] int horas = 72,
        [FromQuery] double? elevacionMinima = null,
        [FromQuery] bool soloDia = false,
        [FromQuery] bool soloAlta = false,
        [FromQuery] int horaDesde = 0,
        [FromQuery] int horaHasta = 0,
        CancellationToken ct = default)
    {
        (IReadOnlyList<PasoSatelite>? pasos, IActionResult? error) = await CalcularPasosAsync(norad, horas, elevacionMinima, soloDia, soloAlta, horaDesde, horaHasta, ct).ConfigureAwait(false);
        if (error is not null || pasos is null)
        {
            return error!;
        }

        return File(Encoding.UTF8.GetBytes(GeneradorCalendarioIcs.Generar(pasos, DateTime.UtcNow)), "text/calendar", "pasos-satelites.ics");
    }

    /// <summary>Catalogo de satelites con transpondedores (rangos lineales, tonos, notas) y la antiguedad de sus elementos orbitales.</summary>
    [HttpGet("catalogo")]
    public async Task<IActionResult> ObtenerCatalogo(CancellationToken ct = default)
    {
        IReadOnlyList<SateliteAmateur> catalogo = await _servicioSatelites.ObtenerSatelitesAsync(ct).ConfigureAwait(false);
        List<object> lista = new();
        foreach (SateliteAmateur sat in catalogo)
        {
            InfoElementosOrbitales? info = _fuente is null ? null : await _fuente.ObtenerInfoAsync(sat.NumeroNorad, ct).ConfigureAwait(false);
            lista.Add(new
            {
                norad = sat.NumeroNorad,
                nombre = sat.Nombre,
                indicativo = sat.Indicativo,
                activo = sat.Activo,
                elementos = info is null ? null : new { nivel = info.Nivel.ToString().ToLowerInvariant(), dias = info.AntiguedadDias is null ? (double?)null : Math.Round(info.AntiguedadDias.Value, 1) },
                transpondedores = sat.Transponders.Select(t => new
                {
                    nombre = t.Nombre,
                    subidaHz = t.EnlaceSubida.Hz,
                    bajadaHz = t.EnlaceBajada.Hz,
                    modo = t.Modo.ToString(),
                    invertido = t.Invertido,
                    anchoBandaHz = t.AnchoBandaHz,
                    lineal = t.EsLineal,
                    tonoHz = t.TonoAccesoHz,
                    verificado = t.Verificado,
                    notas = t.Notas
                })
            });
        }

        return Ok(new { satelites = lista });
    }

    /// <summary>Antiguedad de los elementos orbitales de un satelite.</summary>
    [HttpGet("elementos")]
    public async Task<IActionResult> ObtenerElementos([FromQuery] int norad, CancellationToken ct = default)
    {
        if (_fuente is null || norad <= 0)
        {
            return BadRequest(new { exito = false, codigo = "parametros_invalidos" });
        }

        InfoElementosOrbitales info = await _fuente.ObtenerInfoAsync(norad, ct).ConfigureAwait(false);
        return Ok(new { norad, nivel = info.Nivel.ToString().ToLowerInvariant(), dias = info.AntiguedadDias, epocaUtc = info.EpocaUtc, copiaUtc = info.DescargaUtc });
    }

    /// <summary>
    /// Traza de un paso (cada 15 s): punto subsatelite, azimut, elevacion y altitud, para la vista de cielo y el mapa. Incluye la
    /// ubicacion de la estacion (solo para la pantalla local; la web publica no la recibe).
    /// </summary>
    [HttpGet("traza")]
    public async Task<IActionResult> ObtenerTraza([FromQuery] int norad, [FromQuery] DateTime aosUtc, [FromQuery] DateTime losUtc, CancellationToken ct = default)
    {
        if (_fuente is null || norad <= 0 || losUtc <= aosUtc || (losUtc - aosUtc) > TimeSpan.FromMinutes(40))
        {
            return BadRequest(new { exito = false, codigo = "parametros_invalidos" });
        }

        Coordenadas? observador = await ObtenerObservadorAsync(ct).ConfigureAwait(false);
        if (!observador.HasValue)
        {
            return Ok(new { puntos = Array.Empty<object>(), requiereUbicacion = true });
        }

        List<object> puntos = new();
        try
        {
            for (DateTime t = aosUtc.ToUniversalTime(); t <= losUtc.ToUniversalTime().AddSeconds(15); t = t.AddSeconds(15))
            {
                EstadoDopplerSatelite e = await _fuente.CalcularEstadoAsync(norad, observador.Value, t, ct).ConfigureAwait(false);
                puntos.Add(new
                {
                    t = t.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                    lat = Math.Round(e.Posicion.Latitud, 3),
                    lon = Math.Round(e.Posicion.Longitud, 3),
                    alt = Math.Round(e.Posicion.Altitud, 0),
                    az = Math.Round(e.Posicion.Azimut, 1),
                    el = Math.Round(e.Posicion.Elevacion, 1)
                });
            }
        }
        catch (InvalidOperationException)
        {
            return StatusCode(503, new { exito = false, codigo = "sin_elementos_orbitales" });
        }

        return Ok(new { puntos, estacion = new { lat = observador.Value.Latitud, lon = observador.Value.Longitud } });
    }

    /// <summary>Descarga y valida elementos orbitales de la fuente configurada; sin conexion conserva la ultima copia.</summary>
    [HttpPost("elementos/actualizar")]
    [RequierePanelRig]
    public async Task<IActionResult> ActualizarElementos(CancellationToken ct = default)
    {
        if (_fuente is null)
        {
            return StatusCode(503, new { exito = false, codigo = "no_disponible" });
        }

        ResultadoActualizacionTle r = await _fuente.ActualizarAsync(true, ct).ConfigureAwait(false);
        return Ok(new { exito = r.Exito, cargados = r.Cargados, descartados = r.Descartados, origen = r.Origen, error = r.Error, fechaUtc = r.FechaUtc });
    }

    /// <summary>Importa un archivo de elementos orbitales (se validan y se anaden a la copia local).</summary>
    [HttpPost("elementos/importar")]
    [RequierePanelRig]
    [RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> ImportarElementos([FromBody] ImportarAjustesDto cuerpo, CancellationToken ct = default)
    {
        if (_fuente is null)
        {
            return StatusCode(503, new { exito = false, codigo = "no_disponible" });
        }

        ResultadoActualizacionTle r = await _fuente.ImportarAsync(cuerpo?.Json ?? string.Empty, ct).ConfigureAwait(false);
        return r.Exito
            ? Ok(new { exito = true, cargados = r.Cargados, descartados = r.Descartados })
            : BadRequest(new { exito = false, codigo = r.Error ?? "archivo_invalido", descartados = r.Descartados });
    }

    private async Task<(IReadOnlyList<PasoSatelite>? Pasos, IActionResult? Error)> CalcularPasosAsync(
        int? norad, int horas, double? elevacionMinima, bool soloDia, bool soloAlta, int horaDesde, int horaHasta, CancellationToken ct)
    {
        if (_fuente is null)
        {
            return (null, StatusCode(503, new { exito = false, codigo = "no_disponible" }));
        }

        if (horas < 1 || horas > 168 || (elevacionMinima.HasValue && (elevacionMinima < 0.0 || elevacionMinima > 90.0))
            || horaDesde < 0 || horaDesde > 23 || horaHasta < 0 || horaHasta > 24)
        {
            return (null, BadRequest(new { exito = false, codigo = "parametros_invalidos" }));
        }

        Coordenadas? observador = await ObtenerObservadorAsync(ct).ConfigureAwait(false);
        if (!observador.HasValue)
        {
            return (null, Ok(new { pases = Array.Empty<object>(), requiereUbicacion = true }));
        }

        IReadOnlyList<SateliteAmateur> catalogo = await _servicioSatelites.ObtenerSatelitesAsync(ct).ConfigureAwait(false);
        ConfiguracionSeguimiento cfg = _ajustes?.Actual ?? new ConfiguracionSeguimiento();
        List<SateliteAmateur> objetivo = norad.HasValue
            ? catalogo.Where(s => s.NumeroNorad == norad.Value).ToList()
            : cfg.Favoritos.Count > 0
                ? catalogo.Where(s => cfg.Favoritos.Any(f => f.NumeroNorad == s.NumeroNorad)).ToList()
                : catalogo.Where(s => s.Activo).Take(12).ToList();
        if (norad.HasValue && objetivo.Count == 0)
        {
            return (null, NotFound(new { exito = false, codigo = "satelite_no_encontrado" }));
        }

        DateTime ahora = DateTime.UtcNow;
        List<PasoSatelite> pasos = new();
        foreach (SateliteAmateur sat in objetivo)
        {
            FavoritoSatelite? favorito = cfg.Favoritos.FirstOrDefault(f => f.NumeroNorad == sat.NumeroNorad);
            double minima = elevacionMinima ?? favorito?.ElevacionMinima ?? cfg.ElevacionMinimaPredicciones;
            try
            {
                IReadOnlyList<PasoSatelite> lista = await _fuente.PredecirPasosAsync(sat.NumeroNorad, observador.Value, ahora, ahora.AddHours(horas), minima, ct).ConfigureAwait(false);
                foreach (PasoSatelite paso in lista)
                {
                    FavoritoSatelite efectivo = new()
                    {
                        NumeroNorad = sat.NumeroNorad,
                        ElevacionMinima = minima,
                        SoloDia = soloDia || (favorito?.SoloDia ?? false),
                        SoloAltaElevacion = soloAlta || (favorito?.SoloAltaElevacion ?? false)
                    };
                    if (FiltroPasos.Cumple(paso, efectivo, observador.Value) && FiltroFranjaHoraria.Cumple(paso, horaDesde, horaHasta))
                    {
                        pasos.Add(paso);
                    }
                }
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogDebug(ex, "Sin elementos orbitales para {Satelite}; se omite en la lista de pasos.", sat.Nombre);
            }
        }

        return (pasos.OrderBy(p => p.Aos).ToList(), null);
    }

    /// <summary>
    /// Genera datos de ejemplo realistas de pases de satelites amateur.
    /// </summary>
    private static List<object> GenerarPasesEjemplo()
    {
        // TODO: Reemplazar con datos reales cuando el servicio de satelites
        // descargue TLEs correctamente. Tiempos calculados para Madrid ~40N.
        DateTime ahora = DateTime.UtcNow;

        return new List<object>
        {
            new
            {
                satelite = "ISS (ZARYA)",
                indicativo = "RS0ISS",
                norad = 25544,
                aos = ahora.AddMinutes(47).ToString("yyyy-MM-dd HH:mm:ss"),
                los = ahora.AddMinutes(57).ToString("yyyy-MM-dd HH:mm:ss"),
                elevacionMaxima = 62.3,
                azimutAos = 215,
                azimutLos = 42,
                duracionSegundos = 600,
                altaElevacion = true
            },
            new
            {
                satelite = "SO-50",
                indicativo = "NO-50",
                norad = 27607,
                aos = ahora.AddMinutes(82).ToString("yyyy-MM-dd HH:mm:ss"),
                los = ahora.AddMinutes(94).ToString("yyyy-MM-dd HH:mm:ss"),
                elevacionMaxima = 34.7,
                azimutAos = 310,
                azimutLos = 130,
                duracionSegundos = 720,
                altaElevacion = false
            },
            new
            {
                satelite = "AO-91 (Fox-1B)",
                indicativo = "NO-91",
                norad = 43017,
                aos = ahora.AddMinutes(120).ToString("yyyy-MM-dd HH:mm:ss"),
                los = ahora.AddMinutes(131).ToString("yyyy-MM-dd HH:mm:ss"),
                elevacionMaxima = 48.2,
                azimutAos = 190,
                azimutLos = 15,
                duracionSegundos = 660,
                altaElevacion = true
            },
            new
            {
                satelite = "RS-44",
                indicativo = "RS-44",
                norad = 44909,
                aos = ahora.AddMinutes(155).ToString("yyyy-MM-dd HH:mm:ss"),
                los = ahora.AddMinutes(170).ToString("yyyy-MM-dd HH:mm:ss"),
                elevacionMaxima = 72.5,
                azimutAos = 260,
                azimutLos = 80,
                duracionSegundos = 900,
                altaElevacion = true
            },
            new
            {
                satelite = "CAS-4A",
                indicativo = "LO-102",
                norad = 44881,
                aos = ahora.AddMinutes(200).ToString("yyyy-MM-dd HH:mm:ss"),
                los = ahora.AddMinutes(212).ToString("yyyy-MM-dd HH:mm:ss"),
                elevacionMaxima = 21.8,
                azimutAos = 140,
                azimutLos = 340,
                duracionSegundos = 720,
                altaElevacion = false
            }
        };
    }
}
