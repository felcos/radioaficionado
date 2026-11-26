using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Alertas;
using RadioAficionado.Dominio.Dxcc;
using ConfirmacionQso = RadioAficionado.Dominio.Dxcc.ConfirmacionQso;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Infraestructura.ServiciosLinea;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo para guardar credenciales de una fuente (el secreto no se registra ni se devuelve nunca).</summary>
/// <param name="Cuenta">Usuario (ignorado en el webhook).</param>
/// <param name="Secreto">Contrasena o direccion del webhook.</param>
public sealed record GuardarCredencialLineaDto(string? Cuenta, string? Secreto);

/// <summary>Cuerpo del autocompletado.</summary>
/// <param name="Indicativo">Indicativo consultado.</param>
/// <param name="Actuales">Valores actuales del contacto.</param>
/// <param name="Aceptados">Campos aceptados (nulo = solo proponer).</param>
public sealed record AutocompletarDto(string? Indicativo, CamposContacto? Actuales, string[]? Aceptados);

/// <summary>Cuerpo del aviso de terminos del enriquecimiento masivo.</summary>
/// <param name="AvisoAceptado">true si el usuario confirma el aviso.</param>
public sealed record IniciarEnriquecimientoDto(bool AvisoAceptado);

/// <summary>Cuerpo para marcar un favorito.</summary>
/// <param name="Favorito">Nuevo estado.</param>
public sealed record FavoritoDto(bool Favorito);

/// <summary>Cuerpo para editar una referencia de premio a mano.</summary>
/// <param name="Valor">Referencia.</param>
public sealed record ReferenciaDto(string? Valor);

/// <summary>Cuerpo con un fichero ADIF.</summary>
/// <param name="Contenido">Texto ADIF.</param>
public sealed record ContenidoAdifDto(string? Contenido);

/// <summary>Regla de alerta ampliada tal como viaja por la API.</summary>
/// <param name="Id">Identificador (nulo al crear).</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="Tipo">Tipo de regla (nombre de TipoAlerta).</param>
/// <param name="Banda">Banda.</param>
/// <param name="Modo">Modo.</param>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Referencia">Referencia.</param>
/// <param name="Prefijo">Prefijo.</param>
/// <param name="Canales">Canales (banderas: 1 pantalla, 2 sonido, 4 escritorio, 8 movil, 16 webhook).</param>
/// <param name="Activa">Activa.</param>
public sealed record ReglaNotificacionDto(Guid? Id, string? Nombre, string? Tipo, string? Banda, string? Modo, string? Indicativo, string? Referencia, string? Prefijo, int Canales, bool Activa);

/// <summary>Filtro guardado tal como viaja por la API.</summary>
/// <param name="Nombre">Nombre.</param>
/// <param name="Tipo">spots o alertas.</param>
/// <param name="ContenidoJson">Filtro serializado.</param>
public sealed record FiltroGuardadoDto(string? Nombre, string? Tipo, string? ContenidoJson);

/// <summary>
/// API local de servicios en linea: estado y transparencia, credenciales, indicativos, calendario, spots, premios, alertas y paquete sin conexion.
/// Contrato de errores: 400 parametros invalidos, 403 sin cabecera del panel, 404 no encontrado, 409 proceso en curso, 429 tope o ritmo,
/// 502 credenciales rechazadas, 503 servicio caido o formato no reconocido, 500 error interno generico. Ninguna respuesta contiene secretos.
/// </summary>
[Route("api/servicios-linea")]
[ApiController]
public sealed class ServiciosLineaApiController : ControllerBase
{
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly IEstadoFuentes _estado;
    private readonly InterruptorDeCircuito _circuito;
    private readonly GestorCredencialesServiciosLinea _credenciales;
    private readonly ServicioConsultaIndicativos _consulta;
    private readonly ICacheIndicativos _cache;
    private readonly HistorialConsultas _historial;
    private readonly ServicioEnriquecimientoLogbook _enriquecimiento;
    private readonly IOrigenEnriquecimiento _origenEnriquecimiento;
    private readonly ServicioCalendarioConcursos _calendario;
    private readonly ServicioSpotsUnificados _spots;
    private readonly IMotorPremios _premios;
    private readonly IRepositorioReferenciasPremio _referencias;
    private readonly ServicioNotificaciones _notificaciones;
    private readonly BufferEventosNotificacion _eventos;
    private readonly AlmacenFiltrosGuardados _filtros;
    private readonly ServicioPaqueteSinConexion _paquete;
    private readonly IEnumerable<IFuenteIndicativos> _fuentesIndicativos;
    private readonly IEnumerable<IFuenteSpotsActivaciones> _fuentesSpots;
    private readonly IEnumerable<IClienteCalendarioConcursos> _fuentesCalendario;
    private readonly EjecutorFuente _ejecutor;
    private readonly IRepositorioQso _qsos;
    private readonly IRepositorioConfirmaciones _confirmaciones;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServiciosLineaApiController> _logger;
    private readonly IServicioConfiguracion _configuracionGlobal;
    private static volatile bool _cuadriculaManual;

    /// <summary>Crea el controlador.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="estado">Estado de fuentes.</param>
    /// <param name="circuito">Circuitos.</param>
    /// <param name="credenciales">Gestor de credenciales.</param>
    /// <param name="consulta">Consulta de indicativos.</param>
    /// <param name="cache">Cache.</param>
    /// <param name="historial">Historial.</param>
    /// <param name="enriquecimiento">Enriquecimiento masivo.</param>
    /// <param name="origenEnriquecimiento">Origen del enriquecimiento.</param>
    /// <param name="calendario">Calendario.</param>
    /// <param name="spots">Spots.</param>
    /// <param name="premios">Motor de premios.</param>
    /// <param name="referencias">Referencias de premio.</param>
    /// <param name="notificaciones">Alertas.</param>
    /// <param name="eventos">Eventos para la interfaz.</param>
    /// <param name="filtros">Filtros guardados.</param>
    /// <param name="paquete">Paquete sin conexion.</param>
    /// <param name="fuentesIndicativos">Clientes de indicativos.</param>
    /// <param name="fuentesSpots">Clientes de spots.</param>
    /// <param name="fuentesCalendario">Clientes de calendario.</param>
    /// <param name="ejecutor">Ejecutor con guardas.</param>
    /// <param name="qsos">Contactos.</param>
    /// <param name="confirmaciones">Confirmaciones.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="configuracionGlobal">Configuracion general (cuadricula propia).</param>
    /// <param name="logger">Registro.</param>
    public ServiciosLineaApiController(
        IConfiguracionServiciosLinea configuracion,
        IEstadoFuentes estado,
        InterruptorDeCircuito circuito,
        GestorCredencialesServiciosLinea credenciales,
        ServicioConsultaIndicativos consulta,
        ICacheIndicativos cache,
        HistorialConsultas historial,
        ServicioEnriquecimientoLogbook enriquecimiento,
        IOrigenEnriquecimiento origenEnriquecimiento,
        ServicioCalendarioConcursos calendario,
        ServicioSpotsUnificados spots,
        IMotorPremios premios,
        IRepositorioReferenciasPremio referencias,
        ServicioNotificaciones notificaciones,
        BufferEventosNotificacion eventos,
        AlmacenFiltrosGuardados filtros,
        ServicioPaqueteSinConexion paquete,
        IEnumerable<IFuenteIndicativos> fuentesIndicativos,
        IEnumerable<IFuenteSpotsActivaciones> fuentesSpots,
        IEnumerable<IClienteCalendarioConcursos> fuentesCalendario,
        EjecutorFuente ejecutor,
        IRepositorioQso qsos,
        IRepositorioConfirmaciones confirmaciones,
        TimeProvider reloj,
        IServicioConfiguracion configuracionGlobal,
        ILogger<ServiciosLineaApiController> logger)
    {
        _configuracion = configuracion;
        _estado = estado;
        _circuito = circuito;
        _credenciales = credenciales;
        _consulta = consulta;
        _cache = cache;
        _historial = historial;
        _enriquecimiento = enriquecimiento;
        _origenEnriquecimiento = origenEnriquecimiento;
        _calendario = calendario;
        _spots = spots;
        _premios = premios;
        _referencias = referencias;
        _notificaciones = notificaciones;
        _eventos = eventos;
        _filtros = filtros;
        _paquete = paquete;
        _fuentesIndicativos = fuentesIndicativos;
        _fuentesSpots = fuentesSpots;
        _fuentesCalendario = fuentesCalendario;
        _ejecutor = ejecutor;
        _qsos = qsos;
        _confirmaciones = confirmaciones;
        _reloj = reloj;
        _logger = logger;
        _configuracionGlobal = configuracionGlobal;
    }

    private IActionResult Error(int codigo, string clave, object? extra = null) => StatusCode(codigo, new { codigo = clave, extra });

    private static bool TryFuente(string texto, out FuenteServicioLinea fuente) => Enum.TryParse(texto, true, out fuente) && Enum.IsDefined(fuente);

    // ---- Estado, transparencia y configuracion ----

    /// <summary>Estado de cada servicio, su uso del dia y lo que sale del equipo (panel de estado y de transparencia).</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("estado")]
    public async Task<IActionResult> Estado(CancellationToken ct)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        AjustesServiciosLinea cfg = _configuracion.Actual;
        List<object> lista = [];
        foreach (FuenteServicioLinea f in CatalogoFuentes.Todas)
        {
            InstantaneaFuente i = _estado.Instantanea(f, ahora);
            EstadoCircuito c = _circuito.Estado(f);
            lista.Add(new
            {
                fuente = f.ToString(),
                nombre = CatalogoFuentes.Nombre(f),
                requiereCuenta = CatalogoFuentes.RequiereCuenta(f),
                activa = cfg.EstaActiva(f),
                tieneCredenciales = CatalogoFuentes.RequiereCuenta(f) && await _credenciales.TieneAsync(f, ct),
                ultimoExito = i.UltimoExito,
                ultimoError = i.UltimoError,
                mensajeError = i.MensajeError,
                peticionesHoy = i.PeticionesHoy,
                topeDiario = cfg.TopeDe(f),
                pausada = c.Abierto,
                reintentoEn = c.ReintentoEn,
                formatoNoReconocido = i.FormatoNoReconocido || c.FormatoBloqueado,
                relojDesfasado = i.RelojDesfasado,
                desfaseSegundos = i.DesfaseSegundos,
                categoriasEnviadas = CatalogoFuentes.CategoriasEnviadas(f)
            });
        }

        return Ok(new { modoSinConexion = cfg.ModoSinConexion, modoEstricto = cfg.ModoEstrictoCache, ahora, fuentes = lista });
    }

    /// <summary>Configuracion (sin secretos).</summary>
    [HttpGet("configuracion")]
    public IActionResult ObtenerConfiguracion() => Ok(_configuracion.Actual);

    /// <summary>Guarda la configuracion (los valores fuera de rango se corrigen y se informa).</summary>
    /// <param name="nueva">Configuracion.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("configuracion")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> GuardarConfiguracion([FromBody] AjustesServiciosLinea nueva, CancellationToken ct)
    {
        if (nueva is null)
        {
            return Error(400, "cuerpo_vacio");
        }

        if (!string.IsNullOrWhiteSpace(nueva.UrlCalendarioAlternativo) && ClienteCalendarioIcs.Validar(nueva.UrlCalendarioAlternativo) is null)
        {
            return Error(400, "url_calendario_invalida");
        }

        IReadOnlyList<string> avisos = await _configuracion.GuardarAsync(nueva, ct);
        return Ok(new { correcciones = avisos, configuracion = _configuracion.Actual });
    }

    // ---- Credenciales ----

    /// <summary>Guarda credenciales cifradas de una fuente.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="cuerpo">Credenciales.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("credenciales/{fuente}")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> GuardarCredenciales(string fuente, [FromBody] GuardarCredencialLineaDto cuerpo, CancellationToken ct)
    {
        if (!TryFuente(fuente, out FuenteServicioLinea f) || !CatalogoFuentes.RequiereCuenta(f) || cuerpo is null)
        {
            return Error(400, "fuente_invalida");
        }

        if (f == FuenteServicioLinea.Webhook && NotificadorWebhook.Validar(cuerpo.Secreto) is null)
        {
            return Error(400, "url_webhook_invalida");
        }

        bool ok = await _credenciales.GuardarAsync(f, cuerpo.Cuenta, cuerpo.Secreto, ct);
        return ok ? Ok(new { guardadas = true }) : Error(400, "credenciales_incompletas");
    }

    /// <summary>Borra las credenciales de una fuente y los datos en cache de esa fuente.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpDelete("credenciales/{fuente}")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> BorrarCredenciales(string fuente, CancellationToken ct)
    {
        if (!TryFuente(fuente, out FuenteServicioLinea f) || !CatalogoFuentes.RequiereCuenta(f))
        {
            return Error(400, "fuente_invalida");
        }

        int borradas = await _credenciales.BorrarAsync(f, ct);
        return Ok(new { cacheBorrada = borradas });
    }

    /// <summary>Prueba la configuracion de una fuente y dice si es correcta o que corregir.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("probar/{fuente}")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> Probar(string fuente, CancellationToken ct)
    {
        if (!TryFuente(fuente, out FuenteServicioLinea f))
        {
            return Error(400, "fuente_invalida");
        }

        _circuito.Reiniciar(f);
        _estado.MarcarFormatoNoReconocido(f, false);
        _consulta.LimpiarBloqueoCredenciales(f);
        RespuestaFuente<string> r;
        switch (f)
        {
            case FuenteServicioLinea.Qrz or FuenteServicioLinea.HamQth:
                IFuenteIndicativos? cliente = _fuentesIndicativos.FirstOrDefault(x => x.Fuente == f);
                r = cliente is null ? RespuestaFuente<string>.Sin(ResultadoFuente.NoDisponible, "sin_cliente") : await _ejecutor.EjecutarAsync(f, cliente.ProbarAsync, ct);
                break;
            case FuenteServicioLinea.Pota or FuenteServicioLinea.Sota:
                IFuenteSpotsActivaciones? s = _fuentesSpots.FirstOrDefault(x => (x.Programa == OrigenSpot.Pota) == (f == FuenteServicioLinea.Pota));
                RespuestaFuente<IReadOnlyList<SpotActivacion>> rs = s is null ? RespuestaFuente<IReadOnlyList<SpotActivacion>>.Sin(ResultadoFuente.NoDisponible, "sin_cliente") : await _ejecutor.EjecutarAsync(f, s.ObtenerAsync, ct);
                r = new RespuestaFuente<string>(rs.Resultado, rs.Datos is null ? null : rs.Datos.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), rs.EsperaSugerida, rs.FechaServidor, rs.Mensaje);
                break;
            case FuenteServicioLinea.Calendario:
                RespuestaFuente<IReadOnlyList<EntradaCalendarioConcurso>> rc = await _ejecutor.EjecutarAsync(f, _fuentesCalendario.First().ObtenerAsync, ct);
                r = new RespuestaFuente<string>(rc.Resultado, rc.Datos is null ? null : rc.Datos.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), rc.EsperaSugerida, rc.FechaServidor, rc.Mensaje);
                break;
            default:
                r = RespuestaFuente<string>.Sin(ResultadoFuente.NoDisponible, "no_aplicable");
                break;
        }

        return Ok(new { resultado = r.Resultado.ToString(), mensaje = r.Mensaje, elementos = r.Datos });
    }

    // ---- Indicativos ----

    private IActionResult DeResultado(ResultadoConsultaIndicativo r)
    {
        object cuerpo = new { estado = r.Estado.ToString(), datos = r.Datos, fuente = r.FuenteUsada, deCache = r.DeCache, motivo = r.Motivo.ToString(), avisos = r.Avisos, reinicioEn = r.ReinicioEn, indicativo = r.IndicativoConsultado };
        if (r.Estado == EstadoConsultaIndicativo.Invalido)
        {
            return StatusCode(400, cuerpo);
        }

        if (r.Datos is not null)
        {
            return Ok(cuerpo);
        }

        int codigo = r.Motivo switch
        {
            MotivoDegradacion.LimiteAlcanzado => 429,
            MotivoDegradacion.CredencialesRechazadas => 502,
            MotivoDegradacion.SinConexion or MotivoDegradacion.FormatoNoReconocido => 503,
            _ => 404
        };
        return StatusCode(codigo, cuerpo);
    }

    /// <summary>Consulta un indicativo (cache, cadena de servicios y datos del prefijo).</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="ignorarCache">true para forzar la consulta externa.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("indicativo/{indicativo}")]
    public async Task<IActionResult> Indicativo(string indicativo, [FromQuery] bool ignorarCache, CancellationToken ct)
    {
        return DeResultado(await _consulta.ConsultarAsync(indicativo, ignorarCache, ct));
    }

    /// <summary>Calcula que campos del contacto se pueden rellenar (solo vacios) y que difiere; con campos aceptados devuelve el resultado.</summary>
    /// <param name="cuerpo">Cuerpo.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("indicativo/autocompletar")]
    public async Task<IActionResult> Autocompletar([FromBody] AutocompletarDto cuerpo, CancellationToken ct)
    {
        if (cuerpo is null || string.IsNullOrWhiteSpace(cuerpo.Indicativo))
        {
            return Error(400, "indicativo_vacio");
        }

        ResultadoConsultaIndicativo r = await _consulta.ConsultarAsync(cuerpo.Indicativo, false, ct);
        if (r.Datos is null)
        {
            return DeResultado(r);
        }

        CamposContacto actuales = cuerpo.Actuales ?? new CamposContacto(null, null, null, null, null, null, null, null, null);
        PropuestaAutocompletado p = AutocompletadoContacto.Proponer(actuales, r.Datos);
        CamposContacto? resultado = cuerpo.Aceptados is null ? null : AutocompletadoContacto.Aplicar(actuales, p, cuerpo.Aceptados);
        return Ok(new { propuesta = p, resultado, fuente = r.FuenteUsada, aproximado = r.Datos.Aproximado, avisos = r.Avisos });
    }

    /// <summary>Elimina los datos de un corresponsal de la cache y de los contactos enriquecidos.</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpDelete("indicativo/{indicativo}/datos")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> BorrarDatosCorresponsal(string indicativo, CancellationToken ct)
    {
        (bool valido, string baseCall, _) = ServicioConsultaIndicativos.Normalizar(indicativo);
        if (!valido)
        {
            return Error(400, "indicativo_invalido");
        }

        int n = await _cache.BorrarIndicativoAsync(baseCall, ct);
        await _origenEnriquecimiento.LimpiarAsync(baseCall, ct);
        return Ok(new { borradas = n });
    }

    /// <summary>Vacia la cache de indicativos.</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpDelete("cache")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> VaciarCache(CancellationToken ct) => Ok(new { borradas = await _cache.VaciarAsync(ct) });

    /// <summary>Ultimas 100 consultas.</summary>
    [HttpGet("historial")]
    public IActionResult Historial() => Ok(_historial.Listar());

    /// <summary>Borra el historial de consultas.</summary>
    [HttpDelete("historial")]
    [RequiereCabeceraPanel]
    public IActionResult BorrarHistorial()
    {
        _historial.Borrar();
        return NoContent();
    }

    // ---- Enriquecimiento masivo ----

    /// <summary>Progreso del enriquecimiento masivo.</summary>
    [HttpGet("enriquecimiento")]
    public IActionResult ProgresoEnriquecimiento() => Ok(ProyectarProgreso(_enriquecimiento.Progreso()));

    private static object ProyectarProgreso(ProgresoEnriquecimiento p) => new { estado = p.Estado.ToString(), p.Total, p.Procesados, p.Enriquecidos, p.SinDatos, p.ReinicioEn };

    /// <summary>Inicia el enriquecimiento (exige aceptar el aviso de terminos).</summary>
    /// <param name="cuerpo">Aviso.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("enriquecimiento/iniciar")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> IniciarEnriquecimiento([FromBody] IniciarEnriquecimientoDto cuerpo, CancellationToken ct)
    {
        ResultadoInicioEnriquecimiento r = await _enriquecimiento.IniciarAsync(cuerpo?.AvisoAceptado == true, ct);
        return r switch
        {
            ResultadoInicioEnriquecimiento.Iniciado => Ok(ProyectarProgreso(_enriquecimiento.Progreso())),
            ResultadoInicioEnriquecimiento.YaEnCurso => Error(409, "proceso_en_curso"),
            _ => Error(400, "falta_confirmacion_terminos")
        };
    }

    /// <summary>Pausa, reanuda o cancela el enriquecimiento.</summary>
    /// <param name="accion">pausar, reanudar o cancelar.</param>
    [HttpPost("enriquecimiento/{accion}")]
    [RequiereCabeceraPanel]
    public IActionResult ControlarEnriquecimiento(string accion)
    {
        switch (accion.ToLowerInvariant())
        {
            case "pausar":
                _enriquecimiento.Pausar();
                break;
            case "reanudar":
                _enriquecimiento.Reanudar();
                break;
            case "cancelar":
                _enriquecimiento.Cancelar();
                break;
            default:
                return Error(400, "accion_invalida");
        }

        return Ok(ProyectarProgreso(_enriquecimiento.Progreso()));
    }

    // ---- Calendario ----

    /// <summary>Lista los concursos de los proximos dias (en UTC; la interfaz muestra tambien la hora local).</summary>
    /// <param name="dias">Horizonte.</param>
    /// <param name="modo">Modo.</param>
    /// <param name="banda">Banda.</param>
    /// <param name="soloFavoritos">Solo favoritos.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("calendario")]
    public async Task<IActionResult> Calendario([FromQuery] int dias = 60, [FromQuery] string? modo = null, [FromQuery] string? banda = null, [FromQuery] bool soloFavoritos = false, CancellationToken ct = default)
    {
        await _calendario.CargarAsync(ct);
        return Ok(new { estado = _calendario.Estado(), favoritos = _calendario.Favoritos(), concursos = _calendario.Listar(new FiltroCalendario(dias, modo, banda, soloFavoritos)).Select(c => new { c.Id, c.Nombre, c.InicioUtc, c.FinUtc, c.Bandas, c.Modos, c.UrlReglas, c.Fuente, tipoModoConcurso = c.TipoModoConcurso?.ToString() }) });
    }

    /// <summary>Actualiza el calendario (como minimo cada 12 h salvo que se fuerce).</summary>
    /// <param name="forzar">true para ignorar el intervalo.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("calendario/actualizar")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> ActualizarCalendario([FromQuery] bool forzar, CancellationToken ct) => Ok(await _calendario.ActualizarAsync(forzar, ct));

    /// <summary>Marca o desmarca un concurso favorito.</summary>
    /// <param name="id">Concurso.</param>
    /// <param name="cuerpo">Estado.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("calendario/favoritos/{id}")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> Favorito(string id, [FromBody] FavoritoDto cuerpo, CancellationToken ct)
    {
        await _calendario.MarcarFavoritoAsync(id, cuerpo?.Favorito == true, ct);
        return NoContent();
    }

    /// <summary>Exporta los concursos a un fichero de calendario universal en UTC.</summary>
    /// <param name="ids">Concursos seleccionados (separados por comas); vacio = todos los visibles.</param>
    /// <param name="dias">Horizonte.</param>
    [HttpGet("calendario/exportar")]
    public IActionResult ExportarCalendario([FromQuery] string? ids = null, [FromQuery] int dias = 60)
    {
        string[] lista = string.IsNullOrWhiteSpace(ids) ? [] : ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return File(Encoding.UTF8.GetBytes(_calendario.Exportar(lista, new FiltroCalendario(dias))), "text/calendar; charset=utf-8", "concursos.ics");
    }

    // ---- Spots ----

    /// <summary>Lista los spots unificados con sus necesidades, distancia y rumbo.</summary>
    /// <param name="origenes">Origenes separados por comas (Cluster, Pota, Sota).</param>
    /// <param name="banda">Banda.</param>
    /// <param name="modo">Modo.</param>
    /// <param name="distanciaMaxKm">Distancia maxima.</param>
    /// <param name="soloNuevos">Solo con necesidades.</param>
    /// <param name="texto">Texto a buscar.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("spots")]
    public async Task<IActionResult> Spots([FromQuery] string? origenes = null, [FromQuery] string? banda = null, [FromQuery] string? modo = null, [FromQuery] double? distanciaMaxKm = null, [FromQuery] bool soloNuevos = false, [FromQuery] string? texto = null, CancellationToken ct = default)
    {
        await PrepararSpotsAsync(ct);
        return Ok(new { estado = _spots.Estado(), spots = _spots.Listar(Filtro(origenes, banda, modo, distanciaMaxKm, soloNuevos, texto)).Select(s => new { s.Indicativo, s.FrecuenciaHz, s.Modo, s.Hora, origenes = s.Origenes.Select(o => o.ToString()), s.Referencia, s.Nombre, s.Comentario, s.Localizador, s.DistanciaKm, s.RumboGrados, necesidades = s.Necesidades.Select(n => n.ToString()), s.Banda }) });
    }

    private static FiltroSpots Filtro(string? origenes, string? banda, string? modo, double? distancia, bool soloNuevos, string? texto)
    {
        List<OrigenSpot> lista = [];
        foreach (string o in (origenes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse(o, true, out OrigenSpot os))
            {
                lista.Add(os);
            }
        }

        return new FiltroSpots(lista.Count == 0 ? null : lista, banda, modo, distancia, soloNuevos, texto);
    }

    private async Task PrepararSpotsAsync(CancellationToken ct)
    {
        IReadOnlyList<Qso> todos = await _qsos.ObtenerTodosAsync(ct);
        IReadOnlyList<ReferenciaPremioQso> refs = await _referencias.ListarAsync(ct);
        _spots.EstablecerContexto(new ContextoNecesidadesDesdeContactos(todos.Select(q => ContactoPremio.Desde(q, refs))));
        if (!_cuadriculaManual)
        {
            _spots.EstablecerCuadriculaPropia((await _configuracionGlobal.CargarAsync(ct)).Estacion.Localizador);
        }

        await _spots.CargarCopiaAsync(ct);
    }

    /// <summary>Actualiza POTA y SOTA (respetando ritmo, tope y circuito).</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("spots/actualizar")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> ActualizarSpots(CancellationToken ct)
    {
        await PrepararSpotsAsync(ct);
        return Ok(await _spots.ActualizarAsync(ct));
    }

    /// <summary>Cuadricula propia para distancia y rumbo (no mueve ningun rotor).</summary>
    /// <param name="cuadricula">Cuadricula Maidenhead o vacio para quitarla.</param>
    [HttpPut("spots/cuadricula")]
    [RequiereCabeceraPanel]
    public IActionResult Cuadricula([FromQuery] string? cuadricula)
    {
        _spots.EstablecerCuadriculaPropia(cuadricula);
        _cuadriculaManual = !string.IsNullOrWhiteSpace(cuadricula);
        return NoContent();
    }

    /// <summary>Exporta los spots filtrados a CSV.</summary>
    /// <param name="origenes">Origenes.</param>
    /// <param name="banda">Banda.</param>
    /// <param name="modo">Modo.</param>
    /// <param name="distanciaMaxKm">Distancia maxima.</param>
    /// <param name="soloNuevos">Solo con necesidades.</param>
    /// <param name="texto">Texto.</param>
    [HttpGet("spots/exportar")]
    public IActionResult ExportarSpots([FromQuery] string? origenes = null, [FromQuery] string? banda = null, [FromQuery] string? modo = null, [FromQuery] double? distanciaMaxKm = null, [FromQuery] bool soloNuevos = false, [FromQuery] string? texto = null)
    {
        return File(Encoding.UTF8.GetBytes(ExportadorSpotsCsv.Generar(_spots.Listar(Filtro(origenes, banda, modo, distanciaMaxKm, soloNuevos, texto)))), "text/csv; charset=utf-8", "spots.csv");
    }

    // ---- Filtros guardados ----

    /// <summary>Lista los filtros guardados de un tipo.</summary>
    /// <param name="tipo">spots o alertas.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("filtros/{tipo}")]
    public async Task<IActionResult> Filtros(string tipo, CancellationToken ct) => Ok(await _filtros.ListarAsync(tipo, ct));

    /// <summary>Guarda un filtro con nombre.</summary>
    /// <param name="cuerpo">Filtro.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("filtros")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> GuardarFiltro([FromBody] FiltroGuardadoDto cuerpo, CancellationToken ct)
    {
        if (cuerpo is null || string.IsNullOrWhiteSpace(cuerpo.Nombre) || cuerpo.Nombre.Length > 60 || (cuerpo.Tipo != "spots" && cuerpo.Tipo != "alertas") || (cuerpo.ContenidoJson?.Length ?? 0) > 4000)
        {
            return Error(400, "filtro_invalido");
        }

        await _filtros.GuardarAsync(new FiltroGuardado(cuerpo.Nombre.Trim(), cuerpo.Tipo, cuerpo.ContenidoJson ?? "{}"), ct);
        return NoContent();
    }

    /// <summary>Elimina un filtro guardado.</summary>
    /// <param name="tipo">Tipo.</param>
    /// <param name="nombre">Nombre.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpDelete("filtros/{tipo}/{nombre}")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> EliminarFiltro(string tipo, string nombre, CancellationToken ct) => await _filtros.EliminarAsync(tipo, nombre, ct) ? NoContent() : Error(404, "no_encontrado");

    // ---- Premios y referencias ----

    /// <summary>Progreso de los premios (trabajado y confirmado por separado).</summary>
    /// <param name="anio">Ano natural de los premios anuales.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("premios")]
    public async Task<IActionResult> Premios([FromQuery] int? anio = null, CancellationToken ct = default)
    {
        IReadOnlyList<Qso> todos = await _qsos.ObtenerTodosAsync(ct);
        IReadOnlyList<ReferenciaPremioQso> refs = await _referencias.ListarAsync(ct);
        IReadOnlyList<ConfirmacionQso> conf = ConfirmacionesParaPremios.Desde(await _confirmaciones.ObtenerTodosAsync(ct));
        HashSet<Guid> confirmados = conf.Select(c => c.QsoId).ToHashSet();
        List<ContactoPremio> contactos = todos.Select(q => ContactoPremio.Desde(q, refs)).ToList();
        int? anioElegido = anio ?? (_configuracion.Actual.AnioPremios > 0 ? _configuracion.Actual.AnioPremios : null);
        return Ok(_premios.Calcular(contactos, confirmados, anioElegido));
    }

    /// <summary>Referencias de premio de un contacto.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("referencias/{qsoId:guid}")]
    public async Task<IActionResult> Referencias(Guid qsoId, CancellationToken ct) => Ok((await _referencias.ListarPorQsoAsync(qsoId, ct)).Select(r => new { tipo = r.Tipo.ToString(), valor = r.Valor, origen = r.Origen.ToString() }));

    /// <summary>Edita a mano una referencia (queda como manual y no se sobrescribe).</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="tipo">Tipo.</param>
    /// <param name="cuerpo">Valor.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("referencias/{qsoId:guid}/{tipo}")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> EditarReferencia(Guid qsoId, string tipo, [FromBody] ReferenciaDto cuerpo, CancellationToken ct)
    {
        if (!Enum.TryParse(tipo, true, out TipoReferenciaPremio t) || !Enum.IsDefined(t) || cuerpo is null)
        {
            return Error(400, "tipo_invalido");
        }

        ResultadoValidacionReferencia v = ValidadorReferenciasPremio.Validar(t, cuerpo.Valor);
        if (!v.Valida)
        {
            return Error(400, v.Motivo ?? "formato");
        }

        if (await _qsos.ObtenerPorIdAsync(qsoId, ct) is null)
        {
            return Error(404, "contacto_no_encontrado");
        }

        await _referencias.GuardarAsync(ReferenciaPremioQso.Crear(qsoId, t, v.Normalizado, OrigenReferenciaPremio.Manual), ct);
        return NoContent();
    }

    /// <summary>Elimina una referencia.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="tipo">Tipo.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpDelete("referencias/{qsoId:guid}/{tipo}")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> EliminarReferencia(Guid qsoId, string tipo, CancellationToken ct)
    {
        if (!Enum.TryParse(tipo, true, out TipoReferenciaPremio t) || !Enum.IsDefined(t))
        {
            return Error(400, "tipo_invalido");
        }

        return await _referencias.EliminarAsync(qsoId, t, ct) ? NoContent() : Error(404, "no_encontrado");
    }

    /// <summary>Importa las referencias (IOTA, CQZ, POTA_REF, SOTA_REF) de un ADIF y las asocia a los contactos coincidentes.</summary>
    /// <param name="cuerpo">Texto ADIF.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("referencias/importar-adif")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> ImportarReferencias([FromBody] ContenidoAdifDto cuerpo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cuerpo?.Contenido) || cuerpo.Contenido.Length > 20_000_000)
        {
            return Error(400, "adif_invalido");
        }

        IReadOnlyList<Qso> todos = await _qsos.ObtenerTodosAsync(ct);
        ResultadoImportacionReferencias r = await AdifReferenciasPremio.ImportarAsync(cuerpo.Contenido, todos, _referencias, ct);
        return Ok(new { guardadas = r.Guardadas, sinContacto = r.SinContacto, rechazadas = r.Rechazadas.Select(x => new { campo = x.Campo, valor = x.Valor, motivo = x.Motivo }) });
    }

    /// <summary>Exporta el logbook a ADIF con las referencias de premio.</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("referencias/exportar-adif")]
    public async Task<IActionResult> ExportarReferencias(CancellationToken ct)
    {
        IReadOnlyList<Qso> todos = await _qsos.ObtenerTodosAsync(ct);
        string adif = AdifReferenciasPremio.Exportar(todos, await _referencias.ListarAsync(ct));
        return File(Encoding.UTF8.GetBytes(adif), "text/plain; charset=utf-8", "logbook-referencias.adi");
    }

    // ---- Alertas ----

    /// <summary>Reglas de alerta ampliadas.</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("alertas/reglas")]
    public async Task<IActionResult> Reglas(CancellationToken ct)
    {
        await _notificaciones.CargarAsync(ct);
        return Ok(_notificaciones.Reglas().Select(A));
    }

    private static ReglaNotificacionDto A(ReglaNotificacion r) => new(r.Id, r.Nombre, r.Tipo.ToString(), r.Banda, r.Modo, r.Indicativo, r.Referencia, r.Prefijo, (int)r.Canales, r.Activa);

    /// <summary>Crea o actualiza una regla.</summary>
    /// <param name="d">Regla.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("alertas/reglas")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> GuardarRegla([FromBody] ReglaNotificacionDto d, CancellationToken ct)
    {
        if (d is null || string.IsNullOrWhiteSpace(d.Nombre) || d.Nombre.Length > 80 || !Enum.TryParse(d.Tipo, true, out TipoAlerta tipo) || !Enum.IsDefined(tipo) || d.Canales is < 0 or > 31)
        {
            return Error(400, "regla_invalida");
        }

        ReglaNotificacion r = new()
        {
            Id = d.Id ?? Guid.NewGuid(),
            Nombre = d.Nombre.Trim(),
            Tipo = tipo,
            Banda = d.Banda,
            Modo = d.Modo,
            Indicativo = d.Indicativo,
            Referencia = d.Referencia,
            Prefijo = d.Prefijo,
            Canales = (CanalAlerta)d.Canales,
            Activa = d.Activa
        };
        await _notificaciones.CargarAsync(ct);
        await _notificaciones.GuardarReglaAsync(r, ct);
        return Ok(A(r));
    }

    /// <summary>Elimina una regla.</summary>
    /// <param name="id">Regla.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpDelete("alertas/reglas/{id:guid}")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> EliminarRegla(Guid id, CancellationToken ct) => await _notificaciones.EliminarReglaAsync(id, ct) ? NoContent() : Error(404, "no_encontrado");

    /// <summary>Eventos para la interfaz (pantalla, sonido y escritorio).</summary>
    [HttpGet("alertas/eventos")]
    public IActionResult Eventos() => Ok(_eventos.Listar().Select(e => new { canal = e.Canal.ToString(), titulo = e.Evento.Titulo, mensaje = e.Evento.Mensaje, hora = e.Evento.Hora }));

    /// <summary>Resumen de alertas acumuladas por silencio o limite por hora (se vacia al leerlo).</summary>
    [HttpGet("alertas/resumen")]
    public IActionResult Resumen() => Ok(_notificaciones.ObtenerResumen().Elementos.Select(e => new { motivo = e.Motivo, titulo = e.Evento.Titulo, mensaje = e.Evento.Mensaje, hora = e.Evento.Hora }));

    // ---- Paquete sin conexion ----

    /// <summary>Prepara el paquete sin conexion con calendario, indicativos recientes, parques y cumbres.</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("paquete/preparar")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> PrepararPaquete(CancellationToken ct)
    {
        await PrepararSpotsAsync(ct);
        PaqueteSinConexion p = await _paquete.PrepararAsync(ct);
        return Ok(new { p.GeneradoEn, p.CaducaEn, concursos = p.Calendario.Count, indicativos = p.Indicativos.Count, lugares = p.Lugares.Count });
    }

    /// <summary>Estado del paquete sin conexion.</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("paquete")]
    public async Task<IActionResult> Paquete(CancellationToken ct)
    {
        EstadoPaqueteSinConexion e = await _paquete.ObtenerAsync(ct);
        return Ok(new { existe = e.Paquete is not null, caducado = e.Caducado, generadoEn = e.Paquete?.GeneradoEn, caducaEn = e.Paquete?.CaducaEn, concursos = e.Paquete?.Calendario.Count ?? 0, indicativos = e.Paquete?.Indicativos.Count ?? 0, lugares = e.Paquete?.Lugares.Count ?? 0 });
    }
}
