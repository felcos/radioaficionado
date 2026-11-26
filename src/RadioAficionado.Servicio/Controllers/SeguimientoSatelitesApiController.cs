using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.Satelites;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Servicio.Satelites;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo de la orden de iniciar un seguimiento (el seguimiento automatico solo lo inicia el propio servicio).</summary>
/// <param name="Norad">Numero NORAD.</param>
/// <param name="Transpondedor">Nombre del transpondedor o vacio para el recomendado.</param>
/// <param name="AosUtc">Inicio del paso elegido, o null para el proximo.</param>
/// <param name="SoloMostrar">Calcula sin enviar ordenes a radio ni rotor.</param>
/// <param name="Simulacion">Reproduce el paso con reloj acelerado sin equipos reales.</param>
/// <param name="FactorSimulacion">Aceleracion del reloj (1 a 600).</param>
/// <param name="ConfirmoElementosAntiguos">Confirma usar elementos de mas de 30 dias.</param>
/// <param name="ConfirmoZonaDespejada">Confirma que la zona de giro esta despejada (vale 24 h).</param>
public sealed record IniciarSeguimientoDto(
    int Norad,
    string? Transpondedor,
    DateTime? AosUtc,
    bool SoloMostrar,
    bool Simulacion,
    double? FactorSimulacion,
    bool ConfirmoElementosAntiguos,
    bool ConfirmoZonaDespejada);

/// <summary>Cuerpo de la orden de ajustar la bajada nominal.</summary>
/// <param name="Hz">Nueva bajada nominal en Hz.</param>
public sealed record AjustarBajadaDto(long Hz);

/// <summary>Cuerpo de la importacion de ajustes.</summary>
/// <param name="Json">Contenido del archivo exportado.</param>
public sealed record ImportarAjustesDto(string? Json);

/// <summary>
/// API local del seguimiento de satelites: estado, ordenes, ajustes, autodiagnostico y alertas. Todas las ordenes (iniciar, pausar,
/// reanudar, detener, emergencia, ajustar, rotor) exigen la cabecera del panel local y origen loopback: nada que mueva el rotor o
/// toque el radio se acepta desde la web publica ni desde un invitado. La unica orden que cruza el relay es DetenerSeguimiento (en
/// el servicio de comandos remotos), solo del propietario.
/// </summary>
[Route("api/seguimiento-satelites")]
[ApiController]
public sealed class SeguimientoSatelitesApiController : ControllerBase
{
    private static readonly object _bloqueoLimite = new();
    private static readonly Queue<long> _ordenesRecientes = new();

    private readonly IServicioSeguimientoSatelite _seguimiento;
    private readonly IRepositorioAjustesSeguimiento _ajustes;
    private readonly IRegistroPasosSeguidos _registro;
    private readonly AutodiagnosticoSeguimiento _autodiagnostico;
    private readonly ServicioAlertasPasos _alertas;
    private readonly IConexionRotor _rotor;
    private readonly IServicioConfiguracion _configuracion;
    private readonly ILogger<SeguimientoSatelitesApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="seguimiento">Servicio de seguimiento.</param>
    /// <param name="ajustes">Ajustes de seguimiento.</param>
    /// <param name="registro">Resumenes de pasos.</param>
    /// <param name="autodiagnostico">Autodiagnostico previo al paso.</param>
    /// <param name="alertas">Servicio de alertas.</param>
    /// <param name="rotor">Conexion del rotor.</param>
    /// <param name="configuracion">Configuracion de la aplicacion.</param>
    /// <param name="logger">Registro.</param>
    public SeguimientoSatelitesApiController(
        IServicioSeguimientoSatelite seguimiento,
        IRepositorioAjustesSeguimiento ajustes,
        IRegistroPasosSeguidos registro,
        AutodiagnosticoSeguimiento autodiagnostico,
        ServicioAlertasPasos alertas,
        IConexionRotor rotor,
        IServicioConfiguracion configuracion,
        ILogger<SeguimientoSatelitesApiController> logger)
    {
        _seguimiento = seguimiento ?? throw new ArgumentNullException(nameof(seguimiento));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _autodiagnostico = autodiagnostico ?? throw new ArgumentNullException(nameof(autodiagnostico));
        _alertas = alertas ?? throw new ArgumentNullException(nameof(alertas));
        _rotor = rotor ?? throw new ArgumentNullException(nameof(rotor));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Estado actual del seguimiento.</summary>
    [HttpGet("estado")]
    public IActionResult Estado()
    {
        return Ok(InstantaneaDto.Desde(_seguimiento.Instantanea));
    }

    /// <summary>Inicia un seguimiento.</summary>
    [HttpPost("iniciar")]
    [RequierePanelRig]
    public async Task<IActionResult> Iniciar([FromBody] IniciarSeguimientoDto cuerpo, CancellationToken ct)
    {
        IActionResult? limite = LimitarRitmo();
        if (limite is not null)
        {
            return limite;
        }

        if (cuerpo is null || cuerpo.Norad <= 0)
        {
            return Respuesta(ResultadoOrdenSeguimiento.Error("parametros_invalidos", 400, "norad"));
        }

        SolicitudSeguimiento solicitud = new(
            cuerpo.Norad,
            cuerpo.Transpondedor ?? string.Empty,
            cuerpo.AosUtc,
            cuerpo.SoloMostrar,
            cuerpo.Simulacion,
            cuerpo.FactorSimulacion ?? 60.0,
            cuerpo.ConfirmoElementosAntiguos,
            cuerpo.ConfirmoZonaDespejada);
        return Respuesta(await _seguimiento.IniciarAsync(solicitud, ct).ConfigureAwait(false));
    }

    /// <summary>Pausa el seguimiento.</summary>
    [HttpPost("pausar")]
    [RequierePanelRig]
    public async Task<IActionResult> Pausar(CancellationToken ct)
    {
        return LimitarRitmo() ?? Respuesta(await _seguimiento.PausarAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Reanuda el seguimiento.</summary>
    [HttpPost("reanudar")]
    [RequierePanelRig]
    public async Task<IActionResult> Reanudar(CancellationToken ct)
    {
        return LimitarRitmo() ?? Respuesta(await _seguimiento.ReanudarAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Termina el seguimiento (rotor a reposo y radio restaurado).</summary>
    [HttpPost("detener")]
    [RequierePanelRig]
    public async Task<IActionResult> Detener(CancellationToken ct)
    {
        return LimitarRitmo() ?? Respuesta(await _seguimiento.DetenerAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Parada de emergencia: rotor detenido, transmision liberada y seguimiento en pausa. No esta limitada por ritmo.</summary>
    [HttpPost("emergencia")]
    [RequierePanelRig]
    public async Task<IActionResult> Emergencia(CancellationToken ct)
    {
        return Respuesta(await _seguimiento.ParadaEmergenciaAsync("local", ct).ConfigureAwait(false));
    }

    /// <summary>Cambia la bajada nominal (equivale a girar el mando) y recalcula la subida.</summary>
    [HttpPost("bajada")]
    [RequierePanelRig]
    public async Task<IActionResult> AjustarBajada([FromBody] AjustarBajadaDto cuerpo, CancellationToken ct)
    {
        return LimitarRitmo() ?? Respuesta(await _seguimiento.AjustarBajadaAsync(cuerpo?.Hz ?? 0, ct).ConfigureAwait(false));
    }

    /// <summary>Ajustes de seguimiento y favoritos.</summary>
    [HttpGet("ajustes")]
    public IActionResult ObtenerAjustes()
    {
        return Ok(_ajustes.Actual);
    }

    /// <summary>Guarda los ajustes (400 con los campos invalidos).</summary>
    [HttpPut("ajustes")]
    [RequierePanelRig]
    public async Task<IActionResult> GuardarAjustes([FromBody] ConfiguracionSeguimiento ajustes, CancellationToken ct)
    {
        if (ajustes is null)
        {
            return Respuesta(ResultadoOrdenSeguimiento.Error("parametros_invalidos", 400));
        }

        // La confirmacion de zona despejada solo se concede con la orden propia, nunca desde el cuerpo de los ajustes.
        ajustes.ConfirmacionZonaDespejadaUtc = _ajustes.Actual.ConfirmacionZonaDespejadaUtc;
        IReadOnlyList<string> errores = await _ajustes.GuardarAsync(ajustes, ct).ConfigureAwait(false);
        return errores.Count > 0
            ? BadRequest(new { exito = false, codigo = "parametros_invalidos", campos = errores })
            : Ok(new { exito = true });
    }

    /// <summary>Exporta los ajustes y favoritos; la ubicacion exacta solo se incluye si se pide.</summary>
    [HttpGet("ajustes/exportar")]
    public async Task<IActionResult> ExportarAjustes([FromQuery] bool ubicacion, CancellationToken ct)
    {
        UbicacionExportada? ubicacionExportada = null;
        if (ubicacion)
        {
            ConfiguracionCompleta? completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
            Coordenadas? c = UbicacionEstacion.Resolver(completa?.Estacion);
            ubicacionExportada = c.HasValue ? new UbicacionExportada(c.Value.Latitud, c.Value.Longitud) : null;
        }

        string json = PortabilidadAjustesSeguimiento.Exportar(_ajustes.Actual, ubicacionExportada);
        return File(Encoding.UTF8.GetBytes(json), "application/json", "ajustes-seguimiento-satelites.json");
    }

    /// <summary>Importa ajustes y favoritos de un archivo (nunca importa la confirmacion de zona ni los limites confirmados).</summary>
    [HttpPost("ajustes/importar")]
    [RequierePanelRig]
    [RequestSizeLimit(300 * 1024)]
    public async Task<IActionResult> ImportarAjustes([FromBody] ImportarAjustesDto cuerpo, CancellationToken ct)
    {
        ResultadoImportacionAjustes r = PortabilidadAjustesSeguimiento.Importar(cuerpo?.Json ?? string.Empty);
        if (!r.Exito || r.Ajustes is null)
        {
            return BadRequest(new { exito = false, codigo = r.Error ?? "archivo_invalido" });
        }

        IReadOnlyList<string> errores = await _ajustes.GuardarAsync(r.Ajustes, ct).ConfigureAwait(false);
        return errores.Count > 0
            ? BadRequest(new { exito = false, codigo = "valores_invalidos", campos = errores })
            : Ok(new { exito = true, ubicacion = r.Ubicacion });
    }

    /// <summary>Confirma que la zona de giro de la antena esta despejada (vale 24 h; la exige el seguimiento automatico con rotor).</summary>
    [HttpPost("confirmacion-zona")]
    [RequierePanelRig]
    public async Task<IActionResult> ConfirmarZona(CancellationToken ct)
    {
        ConfiguracionSeguimiento cfg = _ajustes.Actual;
        cfg.ConfirmacionZonaDespejadaUtc = DateTime.UtcNow;
        await _ajustes.GuardarAsync(cfg, ct).ConfigureAwait(false);
        return Ok(new { exito = true, hastaUtc = cfg.ConfirmacionZonaDespejadaUtc.Value.AddHours(24) });
    }

    /// <summary>Autodiagnostico previo al paso con la accion recomendada de cada fallo.</summary>
    [HttpGet("autodiagnostico")]
    public async Task<IActionResult> Autodiagnostico([FromQuery] int? norad, CancellationToken ct)
    {
        return Ok(new { comprobaciones = await _autodiagnostico.EjecutarAsync(norad, ct).ConfigureAwait(false) });
    }

    /// <summary>Alertas recientes.</summary>
    [HttpGet("alertas")]
    public IActionResult Alertas()
    {
        return Ok(new { alertas = _alertas.Recientes });
    }

    /// <summary>Resumenes de los ultimos pasos seguidos.</summary>
    [HttpGet("resumenes")]
    public async Task<IActionResult> Resumenes([FromQuery] int maximo = 20, CancellationToken ct = default)
    {
        return Ok(new { resumenes = await _registro.ListarAsync(maximo, ct).ConfigureAwait(false) });
    }

    /// <summary>Prueba la conexion con el rotor sin moverlo (arranca rotctld, lee la posicion y lo cierra).</summary>
    [HttpPost("rotor/probar")]
    [RequierePanelRig]
    public async Task<IActionResult> ProbarRotor(CancellationToken ct)
    {
        IActionResult? limite = LimitarRitmo();
        if (limite is not null)
        {
            return limite;
        }

        PerfilRotor perfil = _ajustes.Actual.Rotor;
        if (_seguimiento.Estado is EstadoSeguimiento.Preparando or EstadoSeguimiento.Siguiendo or EstadoSeguimiento.Pausado or EstadoSeguimiento.Emergencia)
        {
            return Respuesta(ResultadoOrdenSeguimiento.Error("seguimiento_en_curso", 409));
        }

        Nativo.Rotador.ResultadoMotorRotor r = await _rotor.ConectarAsync(perfil, ct).ConfigureAwait(false);
        string? posicion = null;
        if (r.Activo && _rotor.Control is not null)
        {
            try
            {
                ObjetivoRotor p = await _rotor.Control.ObtenerObjetivoActualAsync(ct).ConfigureAwait(false);
                posicion = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{p.Azimut:F1}/{p.Elevacion:F1}");
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or FormatException)
            {
                _logger.LogWarning(ex, "No se pudo leer la posicion del rotor en la prueba.");
            }
        }

        await _rotor.DesconectarAsync(ct).ConfigureAwait(false);
        return r.Activo
            ? Ok(new { exito = true, codigo = "ok", detalle = posicion })
            : StatusCode(503, new { exito = false, codigo = r.Codigo, detalle = r.Detalle });
    }

    private IActionResult Respuesta(ResultadoOrdenSeguimiento r)
    {
        if (!r.Exito)
        {
            _logger.LogInformation("Orden de seguimiento rechazada: {Codigo} ({Http}).", r.Codigo, r.CodigoHttp);
        }

        return StatusCode(r.CodigoHttp, new { exito = r.Exito, codigo = r.Codigo, detalle = r.Detalle });
    }

    /// <summary>Como mucho 20 ordenes por segundo (excepto la parada de emergencia, que nunca se limita).</summary>
    private IActionResult? LimitarRitmo()
    {
        long ahora = Environment.TickCount64;
        lock (_bloqueoLimite)
        {
            while (_ordenesRecientes.Count > 0 && ahora - _ordenesRecientes.Peek() > 1000)
            {
                _ordenesRecientes.Dequeue();
            }

            if (_ordenesRecientes.Count >= 20)
            {
                return StatusCode(429, new { exito = false, codigo = "demasiados_comandos" });
            }

            _ordenesRecientes.Enqueue(ahora);
        }

        return null;
    }
}
