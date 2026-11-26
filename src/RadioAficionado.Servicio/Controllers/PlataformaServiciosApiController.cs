using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo de las peticiones de examinar o instalar una extension.</summary>
/// <param name="Carpeta">Carpeta local con <c>extension.json</c>.</param>
/// <param name="Permisos">Permisos que el usuario concede (subconjunto de los que pide la extension).</param>
public sealed record SolicitudExtensionDto(string? Carpeta, IReadOnlyCollection<string>? Permisos);

/// <summary>Cuerpo de la peticion de cambiar los permisos de una extension.</summary>
/// <param name="Permisos">Permisos que quedan concedidos.</param>
public sealed record SolicitudPermisosDto(IReadOnlyCollection<string>? Permisos);

/// <summary>Cuerpo de las peticiones del actualizador.</summary>
/// <param name="Plataforma">Plataforma de los componentes (por ejemplo win-x64).</param>
/// <param name="Consentimiento">True si el usuario acepta instalar.</param>
/// <param name="Version">Version preparada que se quiere aplicar.</param>
public sealed record SolicitudActualizacionDto(string? Plataforma, bool Consentimiento, string? Version);

/// <summary>Cuerpo de la peticion de activar o desactivar la telemetria.</summary>
/// <param name="Activada">True para activar.</param>
/// <param name="Destino">Direccion propia a la que enviar (sin destino no se envia nada).</param>
public sealed record SolicitudTelemetriaDto(bool Activada, string? Destino);

/// <summary>Cuerpo de la peticion de enviar informes aprobados.</summary>
/// <param name="Ids">Identificadores de los informes que el usuario aprobo tras ver su contenido.</param>
public sealed record SolicitudEnvioTelemetriaDto(IReadOnlyCollection<string>? Ids);

/// <summary>Cuerpo de la peticion de anadir un destino de webhook.</summary>
/// <param name="Url">Direccion local o de la red del usuario.</param>
/// <param name="Eventos">Eventos (contacto.guardado, alerta); vacio: todos.</param>
public sealed record SolicitudWebhookDto(string? Url, IReadOnlyCollection<string>? Eventos);

/// <summary>
/// Interfaz local de extensiones con permisos, actualizador firmado, telemetria opcional y webhooks (PRP plataforma-accesibilidad). Todo lo que sale a la
/// red esta desactivado por defecto. Contrato de errores: 400 parametros invalidos, 404 no encontrado, 422 paquete no autentico y 503 sin servidor.
/// </summary>
[Route("api/plataforma")]
[ApiController]
public sealed class PlataformaServiciosApiController : ControllerBase
{
    private readonly IGestorExtensiones _extensiones;
    private readonly IServicioActualizaciones _actualizaciones;
    private readonly IServicioTelemetria _telemetria;
    private readonly IEmisorWebhooks _webhooks;

    /// <summary>Crea el controlador.</summary>
    /// <param name="extensiones">Gestor de extensiones.</param>
    /// <param name="actualizaciones">Actualizador.</param>
    /// <param name="telemetria">Telemetria.</param>
    /// <param name="webhooks">Emisor de webhooks.</param>
    public PlataformaServiciosApiController(IGestorExtensiones extensiones, IServicioActualizaciones actualizaciones, IServicioTelemetria telemetria, IEmisorWebhooks webhooks)
    {
        _extensiones = extensiones ?? throw new ArgumentNullException(nameof(extensiones));
        _actualizaciones = actualizaciones ?? throw new ArgumentNullException(nameof(actualizaciones));
        _telemetria = telemetria ?? throw new ArgumentNullException(nameof(telemetria));
        _webhooks = webhooks ?? throw new ArgumentNullException(nameof(webhooks));
    }

    /// <summary>Lista las extensiones instaladas con los permisos que pidieron y los que el usuario concedio.</summary>
    /// <returns>Extensiones.</returns>
    [HttpGet("extensiones")]
    public ActionResult<IReadOnlyList<ExtensionInstalada>> ListarExtensiones() => Ok(_extensiones.Listar());

    /// <summary>Examina una carpeta de extension sin instalar: valida el manifiesto y muestra los permisos que pide.</summary>
    /// <param name="solicitud">Carpeta a examinar.</param>
    /// <returns>Resultado con los errores del manifiesto, si los hay.</returns>
    [HttpPost("extensiones/examinar")]
    public IActionResult ExaminarExtension([FromBody] SolicitudExtensionDto? solicitud)
    {
        if (string.IsNullOrWhiteSpace(solicitud?.Carpeta))
        {
            return BadRequest(new { error = "carpeta", campo = "carpeta" });
        }

        ResultadoExtension r = _extensiones.Examinar(solicitud.Carpeta);
        return r.Exito ? Ok(r) : BadRequest(r);
    }

    /// <summary>Instala una extension desde una carpeta local con los permisos que el usuario concede. Si es de proceso externo devuelve su credencial (solo una vez).</summary>
    /// <param name="solicitud">Carpeta y permisos concedidos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la instalacion.</returns>
    [HttpPost("extensiones/instalar")]
    public async Task<IActionResult> InstalarExtension([FromBody] SolicitudExtensionDto? solicitud, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(solicitud?.Carpeta))
        {
            return BadRequest(new { error = "carpeta", campo = "carpeta" });
        }

        ResultadoExtension r = await _extensiones.InstalarAsync(solicitud.Carpeta, solicitud.Permisos ?? [], ct).ConfigureAwait(false);
        return r.Exito ? Ok(r) : BadRequest(r);
    }

    /// <summary>Cambia los permisos concedidos a una extension (el cambio anula su credencial anterior).</summary>
    /// <param name="id">Identificador de la extension.</param>
    /// <param name="solicitud">Permisos que quedan concedidos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado, con credencial nueva si es de proceso externo.</returns>
    [HttpPut("extensiones/{id}/permisos")]
    public async Task<IActionResult> CambiarPermisosExtension(string id, [FromBody] SolicitudPermisosDto? solicitud, CancellationToken ct)
    {
        ResultadoExtension? r = await _extensiones.ActualizarPermisosAsync(id, solicitud?.Permisos ?? [], ct).ConfigureAwait(false);
        return r is null ? NotFound(new { error = "no_encontrado" }) : (r.Exito ? Ok(r) : BadRequest(r));
    }

    /// <summary>Desinstala una extension: quita sus ficheros y datos y revoca sus credenciales.</summary>
    /// <param name="id">Identificador de la extension.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 si existia, 404 si no.</returns>
    [HttpDelete("extensiones/{id}")]
    public async Task<IActionResult> DesinstalarExtension(string id, CancellationToken ct) =>
        await _extensiones.DesinstalarAsync(id, ct).ConfigureAwait(false) ? NoContent() : NotFound(new { error = "no_encontrado" });

    /// <summary>Comprueba si hay una version nueva y autentica (firma verificada). Nunca instala. Desactivada por defecto y sin servidor configurado.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado de la comprobacion y novedades si hay version nueva.</returns>
    [HttpGet("actualizaciones/comprobar")]
    public async Task<IActionResult> ComprobarActualizaciones(CancellationToken ct)
    {
        ResultadoComprobacionActualizacion r = await _actualizaciones.ComprobarAsync(ct).ConfigureAwait(false);
        return r.Estado == EstadoComprobacionActualizacion.Rechazada ? UnprocessableEntity(new { error = "paquete_no_autentico", motivo = r.Motivo }) : Ok(r);
    }

    /// <summary>Estado del puntero de version activa (version, anterior, si arranco bien).</summary>
    /// <returns>Puntero, o 404 si no hay versiones gestionadas.</returns>
    [HttpGet("actualizaciones/estado")]
    public IActionResult ObtenerEstadoActualizaciones()
    {
        PunteroVersion? p = _actualizaciones.ObtenerPuntero();
        return p is null ? NotFound(new { error = "no_encontrado" }) : Ok(p);
    }

    /// <summary>Descarga y verifica la version nueva y la deja en una carpeta paralela. Exige consentimiento expreso y vuelve a verificar la firma en el servidor.</summary>
    /// <param name="solicitud">Plataforma y consentimiento.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado (422 si la firma o la suma no coinciden).</returns>
    [HttpPost("actualizaciones/preparar")]
    public async Task<IActionResult> PrepararActualizacion([FromBody] SolicitudActualizacionDto? solicitud, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(solicitud?.Plataforma))
        {
            return BadRequest(new { error = "plataforma", campo = "plataforma" });
        }

        ResultadoComprobacionActualizacion comprobacion = await _actualizaciones.ComprobarAsync(ct).ConfigureAwait(false);
        if (comprobacion.Estado == EstadoComprobacionActualizacion.Rechazada)
        {
            return UnprocessableEntity(new { error = "paquete_no_autentico", motivo = comprobacion.Motivo });
        }

        if (comprobacion.Estado != EstadoComprobacionActualizacion.Disponible || comprobacion.Manifiesto is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "sin_servidor", estado = comprobacion.Estado.ToString() });
        }

        ResultadoActualizacion r = await _actualizaciones.PrepararAsync(comprobacion.Manifiesto, solicitud.Plataforma, solicitud.Consentimiento, ct).ConfigureAwait(false);
        return r.Exito ? Ok(r) : (r.Codigo == "suma_invalida" ? UnprocessableEntity(new { error = "paquete_no_autentico", motivo = r.Codigo }) : BadRequest(r));
    }

    /// <summary>Cambia a la version preparada (cambio atomico del puntero); la anterior se conserva hasta que la nueva confirma el arranque.</summary>
    /// <param name="solicitud">Version preparada.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("actualizaciones/aplicar")]
    public async Task<IActionResult> AplicarActualizacion([FromBody] SolicitudActualizacionDto? solicitud, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(solicitud?.Version) || !solicitud.Consentimiento)
        {
            return BadRequest(new { error = "consentimiento", campo = "consentimiento" });
        }

        ResultadoActualizacion r = await _actualizaciones.AplicarAsync(solicitud.Version, ct).ConfigureAwait(false);
        return r.Exito ? Ok(r) : NotFound(new { error = "no_encontrado" });
    }

    /// <summary>Vuelve a la version anterior.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("actualizaciones/revertir")]
    public async Task<IActionResult> RevertirActualizacion(CancellationToken ct)
    {
        ResultadoActualizacion r = await _actualizaciones.RevertirAsync(ct).ConfigureAwait(false);
        return r.Exito ? Ok(r) : NotFound(new { error = "no_encontrado" });
    }

    /// <summary>Estado de la telemetria de fallos (desactivada por defecto), destino, identificador de instalacion e informes pendientes.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumen de lo guardado.</returns>
    [HttpGet("telemetria")]
    public async Task<ActionResult<ResumenTelemetria>> ObtenerTelemetria(CancellationToken ct) => Ok(await _telemetria.ObtenerResumenAsync(ct).ConfigureAwait(false));

    /// <summary>Activa o desactiva la telemetria. Al desactivar se borran los informes pendientes y el identificador de instalacion.</summary>
    /// <param name="solicitud">Estado deseado y destino propio.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumen resultante.</returns>
    [HttpPut("telemetria")]
    public async Task<ActionResult<ResumenTelemetria>> CambiarTelemetria([FromBody] SolicitudTelemetriaDto? solicitud, CancellationToken ct)
    {
        if (solicitud is null)
        {
            return BadRequest(new { error = "cuerpo" });
        }

        if (solicitud.Activada)
        {
            await _telemetria.ActivarAsync(solicitud.Destino, ct).ConfigureAwait(false);
        }
        else
        {
            await _telemetria.DesactivarAsync(ct).ConfigureAwait(false);
        }

        return Ok(await _telemetria.ObtenerResumenAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Contenido exacto (JSON) que se enviaria de un informe pendiente.</summary>
    /// <param name="id">Identificador del informe.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>El JSON del informe.</returns>
    [HttpGet("telemetria/informes/{id}")]
    public async Task<IActionResult> VerInformeTelemetria(string id, CancellationToken ct)
    {
        InformeFallo? informe = (await _telemetria.ObtenerResumenAsync(ct).ConfigureAwait(false)).Pendientes.FirstOrDefault(i => i.Id == id);
        return informe is null ? NotFound(new { error = "no_encontrado" }) : Content(_telemetria.VistaPrevia(informe), "application/json");
    }

    /// <summary>Envia solo los informes que el usuario aprobo tras ver su contenido (nada si esta desactivada o sin destino).</summary>
    /// <param name="solicitud">Identificadores aprobados.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Numero de informes enviados.</returns>
    [HttpPost("telemetria/enviar")]
    public async Task<IActionResult> EnviarInformesTelemetria([FromBody] SolicitudEnvioTelemetriaDto? solicitud, CancellationToken ct) =>
        Ok(new { enviados = await _telemetria.EnviarAprobadosAsync(solicitud?.Ids ?? [], ct).ConfigureAwait(false) });

    /// <summary>Borra todo lo que la telemetria guarda (informes pendientes e identificador de instalacion).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204.</returns>
    [HttpDelete("telemetria")]
    public async Task<IActionResult> BorrarTelemetria(CancellationToken ct)
    {
        await _telemetria.BorrarTodoAsync(ct).ConfigureAwait(false);
        return NoContent();
    }

    /// <summary>Lista los destinos de webhooks (sin sus secretos de firma).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Destinos.</returns>
    [HttpGet("webhooks")]
    public async Task<ActionResult<IReadOnlyList<DestinoWebhook>>> ListarWebhooks(CancellationToken ct) => Ok(await _webhooks.ListarAsync(ct).ConfigureAwait(false));

    /// <summary>Anade un destino de webhook (solo direcciones locales o de la red del usuario). El secreto de firma se devuelve una sola vez.</summary>
    /// <param name="solicitud">Direccion y eventos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>El destino y su secreto, o 400 con el motivo.</returns>
    [HttpPost("webhooks")]
    public async Task<IActionResult> AnadirWebhook([FromBody] SolicitudWebhookDto? solicitud, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(solicitud?.Url))
        {
            return BadRequest(new { error = "url", campo = "url" });
        }

        (DestinoWebhook? destino, MotivoDestinoWebhook motivo, string? secreto) = await _webhooks.AnadirAsync(solicitud.Url, solicitud.Eventos ?? [], ct).ConfigureAwait(false);
        return destino is null ? BadRequest(new { error = "destino_invalido", campo = "url", motivo = motivo.ToString() }) : Ok(new { destino, secreto });
    }

    /// <summary>Quita un destino de webhook y su secreto.</summary>
    /// <param name="id">Identificador del destino.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 si existia, 404 si no.</returns>
    [HttpDelete("webhooks/{id}")]
    public async Task<IActionResult> QuitarWebhook(string id, CancellationToken ct) =>
        await _webhooks.QuitarAsync(id, ct).ConfigureAwait(false) ? NoContent() : NotFound(new { error = "no_encontrado" });
}
