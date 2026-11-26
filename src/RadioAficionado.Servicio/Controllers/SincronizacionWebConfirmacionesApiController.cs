using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Cuerpo para guardar los ajustes de la sincronización del estado con la Web.
/// </summary>
/// <param name="Activada">Si es true, el estado se envía a la Web.</param>
/// <param name="UrlServidor">Dirección base de la Web (HTTPS salvo localhost).</param>
/// <param name="IntervaloMinutos">Minutos entre sincronizaciones automáticas (mínimo 5).</param>
public sealed record AjustesSincronizacionWebDto(bool Activada, string? UrlServidor, int IntervaloMinutos);

/// <summary>
/// API local de la sincronización opcional del estado de confirmaciones con la Web (Fase 7 del PRP).
/// </summary>
/// <remarks>
/// Desactivada por defecto. Las operaciones que cambian ajustes o envían datos exigen la cabecera del panel (Art. 6).
/// La clave de API del relay no se muestra ni se guarda aquí: vive cifrada en el almacén de credenciales.
/// Errores: 400 ajustes inválidos, 403 sin cabecera del panel, 500 genérico.
/// </remarks>
[Route("api/confirmaciones/web")]
[ApiController]
public sealed class SincronizacionWebConfirmacionesApiController : ControllerBase
{
    private readonly IServicioConfiguracion _configuracion;
    private readonly ISincronizadorConfirmaciones _sincronizador;
    private readonly EstadoSincronizacionConfirmaciones _estado;
    private readonly IPuertaConfirmacionesWeb _puerta;

    /// <summary>
    /// Crea el controlador.
    /// </summary>
    /// <param name="configuracion">Configuración guardada.</param>
    /// <param name="sincronizador">Sincronizador de estados.</param>
    /// <param name="estado">Memoria de lo ya enviado.</param>
    /// <param name="puerta">Salida hacia la Web (para saber si hay clave y dirección).</param>
    public SincronizacionWebConfirmacionesApiController(
        IServicioConfiguracion configuracion,
        ISincronizadorConfirmaciones sincronizador,
        EstadoSincronizacionConfirmaciones estado,
        IPuertaConfirmacionesWeb puerta)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _sincronizador = sincronizador ?? throw new ArgumentNullException(nameof(sincronizador));
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _puerta = puerta ?? throw new ArgumentNullException(nameof(puerta));
    }

    /// <summary>Ajustes guardados y estado del último ciclo.</summary>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Ajustes, si hay clave y dirección, y último resultado.</returns>
    [HttpGet("estado")]
    public async Task<IActionResult> ObtenerEstado(CancellationToken ct)
    {
        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct);
        SincronizacionWebConfirmaciones a = completa.Confirmaciones.SincronizacionWeb;
        ResultadoSincronizacionConfirmaciones? ultimo = _estado.UltimoResultado;
        return Ok(new
        {
            activada = a.Activada,
            urlServidor = a.UrlServidor,
            intervaloMinutos = a.IntervaloMinutos,
            configurada = await _puerta.EstaConfiguradaAsync(ct),
            recordados = _estado.Recordados,
            ultimaSincronizacion = _estado.UltimaSincronizacion,
            ultimoResultado = ultimo is null
                ? null
                : new { omitida = ultimo.Omitida, enviados = ultimo.Enviados, aplicados = ultimo.Aplicados, pendientes = ultimo.Pendientes, mensaje = ultimo.Mensaje }
        });
    }

    /// <summary>Guarda los ajustes de la sincronización con la Web.</summary>
    /// <param name="ajustes">Ajustes nuevos.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>200 si se guardó; 400 si la dirección no es HTTPS o el intervalo es menor de 5 minutos.</returns>
    [HttpPut("ajustes")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> GuardarAjustes([FromBody] AjustesSincronizacionWebDto? ajustes, CancellationToken ct)
    {
        if (ajustes is null)
        {
            return BadRequest(new { mensaje = "El cuerpo de la petición no puede ser nulo." });
        }

        string url = ajustes.UrlServidor?.Trim() ?? string.Empty;
        if (ajustes.Activada && !PuertaConfirmacionesWebHttp.TryNormalizarUrl(url, out _))
        {
            return BadRequest(new { mensaje = "La dirección de la Web debe ser válida y usar HTTPS." });
        }

        if (ajustes.IntervaloMinutos < SincronizacionWebConfirmaciones.IntervaloMinimoMinutos)
        {
            return BadRequest(new { mensaje = $"El intervalo mínimo es de {SincronizacionWebConfirmaciones.IntervaloMinimoMinutos} minutos." });
        }

        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct);
        completa.Confirmaciones.SincronizacionWeb = new SincronizacionWebConfirmaciones
        {
            Activada = ajustes.Activada,
            UrlServidor = url,
            IntervaloMinutos = ajustes.IntervaloMinutos
        };
        await _configuracion.GuardarAsync(completa, ct);
        return Ok(new { mensaje = "Ajustes guardados." });
    }

    /// <summary>Sincroniza ahora los estados nuevos o cambiados (o todos con <c>forzar=true</c>).</summary>
    /// <param name="forzar">True para reenviarlo todo.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Resultado del ciclo.</returns>
    [HttpPost("sincronizar")]
    [RequiereCabeceraPanel]
    public async Task<IActionResult> Sincronizar([FromQuery] bool forzar, CancellationToken ct)
    {
        ResultadoSincronizacionConfirmaciones r = await _sincronizador.SincronizarAsync(forzar, ct);
        return Ok(new { omitida = r.Omitida, enviados = r.Enviados, aplicados = r.Aplicados, pendientes = r.Pendientes, mensaje = r.Mensaje });
    }
}
