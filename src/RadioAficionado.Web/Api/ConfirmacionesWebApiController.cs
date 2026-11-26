using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Web.Autenticacion;

namespace RadioAficionado.Web.Api;

/// <summary>
/// Recibe de la app de casa el estado de confirmación de los contactos (LoTW, eQSL, Club Log, papel) para mostrarlo en el logbook privado.
/// </summary>
/// <remarks>
/// <para><b>Seguridad (ADR-007 y ADR-029):</b> solo con clave de API (<c>X-Api-Key</c>); la Web nunca recibe credenciales de los servicios,
/// solo estados. Cada registro se acepta únicamente si el contacto existe y su indicativo propio es el del dueño de la clave.</para>
/// <para><b>Idempotencia:</b> aplica por pareja (contacto, servicio); repetir el mismo lote no cambia nada.</para>
/// <para><b>Contrato de errores:</b> 400 lote vacío, demasiado grande o servicio no sincronizable; 401 sin clave válida; 500 genérico.</para>
/// </remarks>
[ApiController]
[Route("api/confirmaciones")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationHandler.NombreEsquema)]
public sealed class ConfirmacionesWebApiController : ControllerBase
{
    private readonly IRepositorioConfirmaciones _repositorio;
    private readonly IRepositorioQso _repositorioQso;
    private readonly IUnidadDeTrabajo _unidadDeTrabajo;
    private readonly ILogger<ConfirmacionesWebApiController> _logger;

    /// <summary>
    /// Crea el controlador.
    /// </summary>
    /// <param name="repositorio">Repositorio de estados de confirmación.</param>
    /// <param name="repositorioQso">Repositorio de contactos.</param>
    /// <param name="unidadDeTrabajo">Unidad de trabajo.</param>
    /// <param name="logger">Registro.</param>
    public ConfirmacionesWebApiController(
        IRepositorioConfirmaciones repositorio,
        IRepositorioQso repositorioQso,
        IUnidadDeTrabajo unidadDeTrabajo,
        ILogger<ConfirmacionesWebApiController> logger)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _repositorioQso = repositorioQso ?? throw new ArgumentNullException(nameof(repositorioQso));
        _unidadDeTrabajo = unidadDeTrabajo ?? throw new ArgumentNullException(nameof(unidadDeTrabajo));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Aplica un lote de estados de confirmación enviado por la app de casa.
    /// </summary>
    /// <param name="solicitud">Lote (máximo <see cref="SincronizacionWebConfirmaciones.TamanoMaximoLote"/> registros).</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Recuento de aplicados, sin cambios, contactos desconocidos y errores de validación.</returns>
    [HttpPost("sincronizar")]
    [ProducesResponseType(typeof(RespuestaConfirmacionesWeb), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Sincronizar([FromBody] SolicitudConfirmacionesWeb? solicitud, CancellationToken ct)
    {
        if (solicitud?.Registros is null || solicitud.Registros.Count == 0)
        {
            return BadRequest(new { mensaje = "El lote de estados no puede estar vacío." });
        }

        if (solicitud.Registros.Count > SincronizacionWebConfirmaciones.TamanoMaximoLote)
        {
            return BadRequest(new { mensaje = $"El lote no puede superar {SincronizacionWebConfirmaciones.TamanoMaximoLote} registros." });
        }

        string indicativo = (User.FindFirst(ClaimTypes.Name)?.Value ?? string.Empty).Trim().ToUpperInvariant();
        if (indicativo.Length == 0)
        {
            return BadRequest(new { mensaje = "La clave de API no tiene un indicativo asociado." });
        }

        int aplicados = 0;
        int sinCambios = 0;
        List<Guid> sinContacto = new();
        List<string> errores = new();
        Dictionary<Guid, bool> contactosPropios = new();

        foreach (RegistroConfirmacionRemoto foto in solicitud.Registros)
        {
            if (foto.Servicio is not (ServicioExterno.LoTW or ServicioExterno.EQsl or ServicioExterno.ClubLog or ServicioExterno.QslPapel))
            {
                errores.Add($"Servicio no sincronizable: {foto.Servicio}.");
                continue;
            }

            if (!contactosPropios.TryGetValue(foto.QsoId, out bool esPropio))
            {
                Qso? qso = await _repositorioQso.ObtenerPorIdAsync(foto.QsoId, ct);
                esPropio = qso is not null
                    && string.Equals(qso.IndicativoPropio.Valor, indicativo, StringComparison.OrdinalIgnoreCase);
                contactosPropios[foto.QsoId] = esPropio;
            }

            if (!esPropio)
            {
                // Mismo resultado si no existe o es de otro usuario: no se revela cuál de las dos cosas es.
                sinContacto.Add(foto.QsoId);
                continue;
            }

            try
            {
                RegistroConfirmacion? existente = await _repositorio.ObtenerAsync(foto.QsoId, foto.Servicio, ct);
                if (existente is null)
                {
                    RegistroConfirmacion nuevo = RegistroConfirmacion.CrearDesdeFotoRemota(
                        foto.QsoId, foto.Servicio, foto.Estado, foto.FechaEnvio, foto.FechaConfirmacion, foto.Motivo);
                    await _repositorio.AgregarAsync(nuevo, ct);
                    aplicados++;
                }
                else if (existente.AplicarFotoRemota(foto.Estado, foto.FechaEnvio, foto.FechaConfirmacion, foto.Motivo))
                {
                    aplicados++;
                }
                else
                {
                    sinCambios++;
                }
            }
            catch (ArgumentException ex)
            {
                errores.Add($"{foto.Servicio}: {ex.Message}");
            }
        }

        if (aplicados > 0)
        {
            await _unidadDeTrabajo.GuardarCambiosAsync(ct);
        }

        _logger.LogInformation(
            "Estados de confirmación recibidos: {Recibidos}, aplicados {Aplicados}, sin cambios {SinCambios}, sin contacto {SinContacto}, errores {Errores}.",
            solicitud.Registros.Count, aplicados, sinCambios, sinContacto.Count, errores.Count);

        return Ok(new RespuestaConfirmacionesWeb(aplicados, sinCambios, sinContacto, errores));
    }
}
