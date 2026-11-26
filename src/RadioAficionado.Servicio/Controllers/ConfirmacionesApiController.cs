using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Exige la cabecera <c>X-Panel-Confirmaciones: 1</c> en las operaciones que cambian estado o gastan credenciales.
/// Una cabecera propia fuerza la comprobación previa del navegador (CORS), por lo que otra página abierta en el mismo
/// equipo no puede lanzar un envío contra <c>localhost</c> (Art. 6).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiereCabeceraPanelAttribute : ActionFilterAttribute
{
    /// <summary>Nombre de la cabecera exigida.</summary>
    public const string NombreCabecera = "X-Panel-Confirmaciones";

    /// <inheritdoc />
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.HttpContext.Request.Headers[NombreCabecera] != "1")
        {
            context.Result = new ObjectResult(new { mensaje = "No autorizado: falta la cabecera del panel." })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }
    }
}

/// <summary>
/// Cuerpo para guardar una credencial cifrada.
/// </summary>
/// <param name="Nombre">"password" o "apikey" (esta última solo en Club Log).</param>
/// <param name="Secreto">Valor a cifrar. No se registra ni se devuelve nunca.</param>
public sealed record GuardarCredencialDto(string? Nombre, string? Secreto);

/// <summary>
/// API REST local del panel de confirmaciones (LoTW, eQSL, Club Log y QSL en papel).
/// </summary>
/// <remarks>
/// Las credenciales no aparecen en ninguna respuesta; solo se informa de si existen. Contrato de errores:
/// 400 parámetros inválidos, 403 sin cabecera del panel, 404 no encontrado, 409 envío en curso,
/// 503 pausa o fallo del servicio o de la herramienta de firma, 500 error interno genérico.
/// </remarks>
[Route("api/confirmaciones")]
[ApiController]
public sealed class ConfirmacionesApiController : ControllerBase
{
    private readonly IServicioPanelConfirmaciones _panel;
    private readonly IServicioQslPapel _papel;
    private readonly ILogger<ConfirmacionesApiController> _logger;

    /// <summary>
    /// Crea el controlador API de confirmaciones.
    /// </summary>
    /// <param name="panel">Fachada del panel.</param>
    /// <param name="papel">Servicio de QSL en papel.</param>
    /// <param name="logger">Registro.</param>
    public ConfirmacionesApiController(
        IServicioPanelConfirmaciones panel,
        IServicioQslPapel papel,
        ILogger<ConfirmacionesApiController> logger)
    {
        _panel = panel ?? throw new ArgumentNullException(nameof(panel));
        _papel = papel ?? throw new ArgumentNullException(nameof(papel));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Resumen del panel: estado por servicio, TQSL, papel y automatización.</summary>
    [HttpGet("resumen")]
    public Task<IActionResult> ObtenerResumen(CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            ResumenPanelConfirmaciones r = await _panel.ObtenerResumenAsync(ct).ConfigureAwait(false);
            return Ok(new
            {
                servicios = r.Servicios.Select(s => new
                {
                    servicio = s.Servicio.ToString(),
                    configurado = s.Configurado,
                    cuenta = s.Cuenta,
                    sinEnviar = s.SinEnviar,
                    enviados = s.Enviados,
                    confirmados = s.Confirmados,
                    rechazados = s.Rechazados,
                    pendientesDeEnviar = s.PendientesDeEnviar,
                    pausado = s.Pausado,
                    pausadoHasta = s.PausadoHasta?.ToString("O", CultureInfo.InvariantCulture),
                    enCurso = s.EnCurso
                }),
                tqsl = new { detectada = r.Tqsl.Detectada, ruta = r.Tqsl.Ruta, mensaje = r.Tqsl.Mensaje },
                totalContactos = r.TotalContactos,
                papelPendientesEnvio = r.PapelPendientesEnvio,
                papelPendientesRecepcion = r.PapelPendientesRecepcion,
                modoAutomatico = r.ModoAutomatico.ToString(),
                descargaAutomatica = r.DescargaAutomatica,
                avisosSinLeer = r.AvisosSinLeer
            });
        });
    }

    /// <summary>Ajustes guardados (sin secretos) y estado de las credenciales.</summary>
    [HttpGet("ajustes")]
    public Task<IActionResult> ObtenerAjustes(CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            AjustesPanelConfirmaciones a = await _panel.ObtenerAjustesAsync(ct).ConfigureAwait(false);
            ConfiguracionConfirmacionesGuardada g = a.Ajustes;
            return Ok(new
            {
                ajustes = new
                {
                    loTWUsuario = g.LoTWUsuario,
                    loTWRutaTqsl = g.LoTWRutaTqsl,
                    loTWIndicativoPropio = g.LoTWIndicativoPropio,
                    loTWNombreUbicacion = g.LoTWNombreUbicacion,
                    loTWPlantillaArgumentos = g.LoTWPlantillaArgumentos,
                    loTWTiempoEsperaSegundos = g.LoTWTiempoEsperaSegundos,
                    loTWUbicaciones = g.LoTWUbicaciones.Select(u => new { indicativo = u.Indicativo, nombreUbicacion = u.NombreUbicacion }),
                    eQslUsuario = g.EQslUsuario,
                    clubLogEmail = g.ClubLogEmail,
                    clubLogIndicativo = g.ClubLogIndicativo,
                    automatizacion = new
                    {
                        modoEnvio = g.Automatizacion.ModoEnvio.ToString(),
                        intervaloEnvioMinutos = g.Automatizacion.IntervaloEnvioMinutos,
                        descargaPeriodica = g.Automatizacion.DescargaPeriodica,
                        intervaloDescargaHoras = g.Automatizacion.IntervaloDescargaHoras,
                        serviciosEnvio = g.Automatizacion.ServiciosEnvio.Select(s => s.ToString()),
                        serviciosDescarga = g.Automatizacion.ServiciosDescarga.Select(s => s.ToString()),
                        avisarNovedades = g.Automatizacion.AvisarNovedades
                    }
                },
                tqsl = new { detectada = a.Tqsl.Detectada, ruta = a.Tqsl.Ruta, mensaje = a.Tqsl.Mensaje },
                tieneContrasena = a.TieneContrasena.ToDictionary(p => p.Key.ToString(), p => p.Value),
                tieneClaveApi = a.TieneClaveApi
            });
        });
    }

    /// <summary>Guarda los ajustes (sin secretos).</summary>
    [HttpPut("ajustes")]
    [RequiereCabeceraPanel]
    public Task<IActionResult> GuardarAjustes([FromBody] ConfiguracionConfirmacionesGuardada? ajustes, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            if (ajustes is null)
            {
                return BadRequest(new { mensaje = "El cuerpo de la petición no puede ser nulo." });
            }

            await _panel.GuardarAjustesAsync(ajustes, ct).ConfigureAwait(false);
            return Ok(new { mensaje = "Ajustes guardados." });
        });
    }

    /// <summary>Guarda una credencial cifrada. El valor nunca se devuelve ni se registra.</summary>
    [HttpPut("credenciales/{servicio}")]
    [RequiereCabeceraPanel]
    public Task<IActionResult> GuardarCredencial(string servicio, [FromBody] GuardarCredencialDto? cuerpo, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            if (!TryParsearServicio(servicio, out ServicioExterno s))
            {
                return NotFound(new { mensaje = "No encontrado" });
            }

            if (cuerpo is null)
            {
                return BadRequest(new { mensaje = "El cuerpo de la petición no puede ser nulo." });
            }

            await _panel.GuardarSecretoAsync(s, cuerpo.Nombre ?? string.Empty, cuerpo.Secreto ?? string.Empty, ct).ConfigureAwait(false);
            return Ok(new { mensaje = "Credencial guardada (cifrada en este equipo)." });
        });
    }

    /// <summary>Elimina las credenciales guardadas de un servicio.</summary>
    [HttpDelete("credenciales/{servicio}")]
    [RequiereCabeceraPanel]
    public Task<IActionResult> EliminarCredenciales(string servicio, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            if (!TryParsearServicio(servicio, out ServicioExterno s))
            {
                return NotFound(new { mensaje = "No encontrado" });
            }

            bool borrado = await _panel.EliminarCredencialesAsync(s, ct).ConfigureAwait(false);
            return Ok(new { borrado, mensaje = borrado ? "Credenciales eliminadas." : "No había credenciales guardadas." });
        });
    }

    /// <summary>Comprueba que la configuración del servicio está completa (sin contactar con el servicio).</summary>
    [HttpPost("probar/{servicio}")]
    [RequiereCabeceraPanel]
    public Task<IActionResult> Probar(string servicio, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            if (!TryParsearServicio(servicio, out ServicioExterno s))
            {
                return NotFound(new { mensaje = "No encontrado" });
            }

            ResultadoPruebaConfirmaciones r = await _panel.ProbarAsync(s, ct).ConfigureAwait(false);
            return Ok(new { servicio = r.Servicio.ToString(), correcto = r.Correcto, problemas = r.Problemas, mensaje = r.Mensaje });
        });
    }

    /// <summary>Vista previa de un envío: qué se enviaría y qué contactos tienen errores.</summary>
    [HttpGet("vista-previa/{servicio}")]
    public Task<IActionResult> VistaPrevia(string servicio, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            if (!TryParsearServicioEnLinea(servicio, out ServicioExterno s))
            {
                return NotFound(new { mensaje = "No encontrado" });
            }

            VistaPreviaEnvio v = await _panel.VistaPreviaAsync(s, ct).ConfigureAwait(false);
            return Ok(new
            {
                servicio = v.Servicio.ToString(),
                totalContactos = v.TotalContactos,
                yaEnviados = v.YaEnviados,
                paraEnviar = v.ParaEnviar.Count,
                paraEnviarPorIndicativo = v.ParaEnviarPorIndicativo,
                incidencias = v.Incidencias.Take(200).Select(i => new { qsoId = i.QsoId, tipo = i.Tipo.ToString(), mensaje = i.Mensaje }),
                totalIncidencias = v.Incidencias.Count
            });
        });
    }

    /// <summary>Envía los contactos pendientes a un servicio.</summary>
    [HttpPost("enviar/{servicio}")]
    [RequiereCabeceraPanel]
    public Task<IActionResult> Enviar(string servicio, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            if (!TryParsearServicioEnLinea(servicio, out ServicioExterno s))
            {
                return NotFound(new { mensaje = "No encontrado" });
            }

            ResumenEnvio r = await _panel.EnviarAsync(s, ct).ConfigureAwait(false);
            object cuerpo = new
            {
                servicio = r.Servicio.ToString(),
                enviados = r.Enviados,
                rechazados = r.Rechazados,
                pendientes = r.Pendientes,
                pausado = r.Pausado,
                enCurso = r.EnCurso,
                mensaje = r.Mensaje,
                incidencias = r.Incidencias.Take(200).Select(i => new { qsoId = i.QsoId, tipo = i.Tipo.ToString(), mensaje = i.Mensaje })
            };

            if (r.EnCurso)
            {
                return Conflict(cuerpo);
            }

            bool sinProgreso = r.Pausado || (r.Enviados == 0 && r.Pendientes > 0 && r.Rechazados == 0);
            return sinProgreso ? StatusCode(StatusCodes.Status503ServiceUnavailable, cuerpo) : Ok(cuerpo);
        });
    }

    /// <summary>Descarga las confirmaciones de un servicio y las cruza con el log.</summary>
    [HttpPost("descargar/{servicio}")]
    [RequiereCabeceraPanel]
    public Task<IActionResult> Descargar(string servicio, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            if (!TryParsearServicio(servicio, out ServicioExterno s) || s is not (ServicioExterno.LoTW or ServicioExterno.EQsl))
            {
                return NotFound(new { mensaje = "No encontrado" });
            }

            ResultadoDescarga r = await _panel.DescargarAsync(s, ct).ConfigureAwait(false);
            return Ok(new
            {
                servicio = r.Servicio.ToString(),
                descargadas = r.Descargadas,
                nuevasConfirmadas = r.NuevasConfirmadas,
                yaConfirmadas = r.YaConfirmadas,
                ignoradas = r.Ignoradas,
                duplicadas = r.Duplicadas,
                ambiguas = r.Ambiguas,
                mensaje = r.Mensaje
            });
        });
    }

    /// <summary>Lista contactos con su estado por servicio, con filtros y paginación.</summary>
    [HttpGet("contactos")]
    public Task<IActionResult> ListarContactos(
        [FromQuery] int pagina = 1,
        [FromQuery] int porPagina = 50,
        [FromQuery] string? busqueda = null,
        [FromQuery] string? servicio = null,
        [FromQuery] string? estado = null,
        [FromQuery] string? envioDesde = null,
        [FromQuery] string? envioHasta = null,
        CancellationToken ct = default)
    {
        return EjecutarAsync(async () =>
        {
            if (!TryConstruirFiltro(busqueda, servicio, estado, envioDesde, envioHasta, out FiltroConfirmacionesContactos? filtro, out string? error))
            {
                return BadRequest(new { mensaje = error });
            }

            PaginaContactosConfirmaciones p = await _panel
                .ListarContactosAsync(filtro!, Math.Max(1, pagina), Math.Clamp(porPagina, 1, 200), ct)
                .ConfigureAwait(false);

            return Ok(new
            {
                total = p.Total,
                contactos = p.Contactos.Select(c => new
                {
                    id = c.Qso.Id,
                    fechaHora = c.Qso.FechaHoraInicio.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                    indicativo = c.Qso.IndicativoContacto.Valor,
                    banda = c.Qso.Frecuencia.ObtenerBanda().ObtenerEtiqueta(),
                    modo = c.Qso.Modo.ToString(),
                    confirmado = c.Confirmado,
                    estados = c.Estados.Select(DescribirEstado)
                })
            });
        });
    }

    /// <summary>Descarga el informe CSV de pendientes por servicio.</summary>
    [HttpGet("exportar-pendientes")]
    public Task<IActionResult> ExportarPendientes(CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            string csv = await _panel.ExportarPendientesCsvAsync(ct).ConfigureAwait(false);
            byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble()
                .Concat(Encoding.UTF8.GetBytes(csv))
                .ToArray();
            string nombre = $"confirmaciones-pendientes-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv";
            return File(bytes, "text/csv; charset=utf-8", nombre);
        });
    }

    /// <summary>Registra que se envió la QSL de papel de un contacto.</summary>
    [HttpPost("qsl-papel/{qsoId:guid}/enviada")]
    [RequiereCabeceraPanel]
    public Task<IActionResult> PapelEnviada(Guid qsoId, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            bool cambiado = await _papel.RegistrarEnviadaAsync(qsoId, ct).ConfigureAwait(false);
            return cambiado
                ? Ok(new { mensaje = "QSL de papel marcada como enviada." })
                : NotFound(new { mensaje = "No encontrado, o la QSL ya constaba como enviada o recibida." });
        });
    }

    /// <summary>Registra que se recibió la QSL de papel de un contacto.</summary>
    [HttpPost("qsl-papel/{qsoId:guid}/recibida")]
    [RequiereCabeceraPanel]
    public Task<IActionResult> PapelRecibida(Guid qsoId, [FromQuery] string? fecha = null, CancellationToken ct = default)
    {
        return EjecutarAsync(async () =>
        {
            DateTimeOffset? fechaRecepcion = null;
            if (!string.IsNullOrWhiteSpace(fecha))
            {
                if (!DateTimeOffset.TryParse(fecha, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset f))
                {
                    return BadRequest(new { mensaje = "fecha: formato no válido (usa AAAA-MM-DD)." });
                }

                if (f > DateTimeOffset.UtcNow.AddDays(1))
                {
                    return BadRequest(new { mensaje = "fecha: no puede ser futura." });
                }

                fechaRecepcion = f;
            }

            bool cambiado = await _papel.RegistrarRecibidaAsync(qsoId, fechaRecepcion, ct).ConfigureAwait(false);
            return cambiado
                ? Ok(new { mensaje = "QSL de papel marcada como recibida." })
                : NotFound(new { mensaje = "No encontrado, o la QSL ya constaba como recibida." });
        });
    }

    /// <summary>Lista los contactos con QSL de papel pendiente de enviar y de recibir (máximo 500 de cada).</summary>
    [HttpGet("qsl-papel/pendientes")]
    public Task<IActionResult> PapelPendientes(CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            IReadOnlyList<Qso> porEnviar = await _papel.ObtenerPendientesDeEnvioAsync(ct).ConfigureAwait(false);
            IReadOnlyList<Qso> porRecibir = await _papel.ObtenerPendientesDeRecepcionAsync(ct).ConfigureAwait(false);
            return Ok(new
            {
                totalPorEnviar = porEnviar.Count,
                totalPorRecibir = porRecibir.Count,
                porEnviar = porEnviar.Take(500).Select(DescribirContacto),
                porRecibir = porRecibir.Take(500).Select(DescribirContacto)
            });
        });
    }

    /// <summary>Avisos recientes de la automatización.</summary>
    [HttpGet("avisos")]
    public IActionResult ObtenerAvisos()
    {
        IReadOnlyList<AvisoAutomatizacion> avisos = _panel.ObtenerAvisos();
        return Ok(avisos.Select(a => new
        {
            fecha = a.Fecha.ToString("O", CultureInfo.InvariantCulture),
            nivel = a.Nivel.ToString(),
            servicio = a.Servicio?.ToString(),
            mensaje = a.Mensaje
        }));
    }

    /// <summary>Marca los avisos como leídos.</summary>
    [HttpPost("avisos/leidos")]
    [RequiereCabeceraPanel]
    public IActionResult MarcarAvisosLeidos()
    {
        _panel.MarcarAvisosLeidos();
        return Ok(new { mensaje = "Avisos marcados como leídos." });
    }

    /// <summary>
    /// Construye el filtro combinado a partir de parámetros de texto; compartido con el logbook.
    /// </summary>
    /// <param name="busqueda">Indicativo (búsqueda parcial).</param>
    /// <param name="servicio">Servicio o medio.</param>
    /// <param name="estado">Estado buscado.</param>
    /// <param name="envioDesde">Fecha de último envío desde (AAAA-MM-DD).</param>
    /// <param name="envioHasta">Fecha de último envío hasta (AAAA-MM-DD).</param>
    /// <param name="filtro">Filtro construido.</param>
    /// <param name="error">Motivo si algún parámetro no es válido.</param>
    /// <returns>True si todos los parámetros son válidos.</returns>
    internal static bool TryConstruirFiltro(
        string? busqueda,
        string? servicio,
        string? estado,
        string? envioDesde,
        string? envioHasta,
        out FiltroConfirmacionesContactos? filtro,
        out string? error)
    {
        filtro = null;
        error = null;

        ServicioExterno? servicioFiltro = null;
        if (!string.IsNullOrWhiteSpace(servicio))
        {
            if (!TryParsearServicio(servicio, out ServicioExterno s))
            {
                error = "servicio: valor no válido (LoTW, EQsl, ClubLog o QslPapel).";
                return false;
            }

            servicioFiltro = s;
        }

        EstadoConfirmacion? estadoFiltro = null;
        if (!string.IsNullOrWhiteSpace(estado))
        {
            if (!Enum.TryParse(estado, true, out EstadoConfirmacion e) || !Enum.IsDefined(e))
            {
                error = "estado: valor no válido (SinEnviar, Enviado, Confirmado o Rechazado).";
                return false;
            }

            estadoFiltro = e;
        }

        if (!TryParsearFecha(envioDesde, out DateTimeOffset? desde))
        {
            error = "envioDesde: formato no válido (usa AAAA-MM-DD).";
            return false;
        }

        if (!TryParsearFecha(envioHasta, out DateTimeOffset? hasta))
        {
            error = "envioHasta: formato no válido (usa AAAA-MM-DD).";
            return false;
        }

        FiltroQso? basico = string.IsNullOrWhiteSpace(busqueda)
            ? null
            : new FiltroQso(Indicativo: busqueda.Trim().ToUpperInvariant());

        filtro = new FiltroConfirmacionesContactos(basico, servicioFiltro, estadoFiltro, desde, hasta);
        return true;
    }

    /// <summary>
    /// Convierte el estado de un contacto en un objeto serializable para la interfaz.
    /// </summary>
    /// <param name="e">Estado del contacto en un servicio.</param>
    /// <returns>Objeto anónimo con servicio, estado, fechas y motivo.</returns>
    internal static object DescribirEstado(EstadoContactoServicio e)
    {
        return new
        {
            servicio = e.Servicio.ToString(),
            estado = e.Estado.ToString(),
            fechaEnvio = e.FechaEnvio?.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            fechaConfirmacion = e.FechaConfirmacion?.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            motivo = e.Motivo
        };
    }

    private static object DescribirContacto(Qso q)
    {
        return new
        {
            id = q.Id,
            fechaHora = q.FechaHoraInicio.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            indicativo = q.IndicativoContacto.Valor,
            banda = q.Frecuencia.ObtenerBanda().ObtenerEtiqueta(),
            modo = q.Modo.ToString()
        };
    }

    private static bool TryParsearFecha(string? texto, out DateTimeOffset? fecha)
    {
        fecha = null;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return true;
        }

        if (DateTimeOffset.TryParseExact(
                texto.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out DateTimeOffset f))
        {
            fecha = f;
            return true;
        }

        return false;
    }

    private static bool TryParsearServicio(string? texto, out ServicioExterno servicio)
    {
        servicio = default;
        return !string.IsNullOrWhiteSpace(texto)
               && !char.IsDigit(texto.Trim()[0])
               && Enum.TryParse(texto.Trim(), true, out servicio)
               && Enum.IsDefined(servicio);
    }

    private static bool TryParsearServicioEnLinea(string? texto, out ServicioExterno servicio)
    {
        return TryParsearServicio(texto, out servicio) && servicio is ServicioExterno.LoTW or ServicioExterno.EQsl or ServicioExterno.ClubLog;
    }

    private async Task<IActionResult> EjecutarAsync(Func<Task<IActionResult>> accion)
    {
        try
        {
            return await accion().ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { mensaje = ex.Message });
        }
        catch (OperationCanceledException)
        {
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (Exception ex)
        {
            // El detalle va al registro (con CorrelationId); la respuesta es genérica y nunca incluye credenciales.
            _logger.LogError(ex, "Error interno en la API de confirmaciones.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = "Error interno. Revisa el registro de la aplicación." });
        }
    }
}
