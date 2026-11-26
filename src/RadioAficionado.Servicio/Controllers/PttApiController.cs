using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Seguridad;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo de la prueba de PTT.</summary>
/// <param name="Perfil">Perfil a probar (guardado o borrador).</param>
/// <param name="EnSeco">True para la prueba en seco (sin audio, leyendo el estado de la salida).</param>
public sealed record ProbarPttDto(PerfilRadio? Perfil, bool EnSeco);

/// <summary>Cuerpo del modo bloqueo.</summary>
/// <param name="Bloqueado">True para bloquear.</param>
public sealed record BloqueoPttDto(bool Bloqueado);

/// <summary>
/// Disponibilidad de cada metodo de PTT en el sistema actual (para que la pantalla muestre solo lo que se puede usar, con el motivo).
/// </summary>
public static class DisponibilidadMetodosPtt
{
    /// <summary>Calcula la disponibilidad de los seis metodos.</summary>
    /// <param name="hid">Proveedor de HID.</param>
    /// <param name="gpio">Proveedor de GPIO.</param>
    /// <returns>Disponibilidad por metodo; el motivo es un codigo que la interfaz traduce.</returns>
    public static IReadOnlyList<DisponibilidadMetodoPtt> Obtener(IProveedorHid hid, IProveedorGpio gpio)
    {
        ArgumentNullException.ThrowIfNull(hid);
        ArgumentNullException.ThrowIfNull(gpio);

        string? motivoHid = hid.MotivoNoDisponible;
        string? motivoGpio = gpio.MotivoNoDisponible;
        return new[]
        {
            new DisponibilidadMetodoPtt(MetodoPttPerfil.Cat, true, string.Empty),
            new DisponibilidadMetodoPtt(MetodoPttPerfil.Dtr, true, string.Empty),
            new DisponibilidadMetodoPtt(MetodoPttPerfil.Rts, true, string.Empty),
            new DisponibilidadMetodoPtt(MetodoPttPerfil.Vox, true, string.Empty),
            new DisponibilidadMetodoPtt(MetodoPttPerfil.TarjetaCm108, motivoHid is null, motivoHid ?? string.Empty),
            new DisponibilidadMetodoPtt(MetodoPttPerfil.PinGpio, motivoGpio is null, motivoGpio ?? string.Empty)
        };
    }
}

/// <summary>
/// API local del PTT (dispositivos, metodos disponibles, prueba, bloqueo, estado de arranque, avisos e historial).
/// </summary>
/// <remarks>
/// <para>Contrato de errores: 400 parametro invalido, 403 no autorizado (sin cabecera del panel, fuera del equipo o sin token de sesion local),
/// 422 metodo no disponible o faltan permisos, 423 PTT bloqueado, 503 radio no disponible, 500 error interno generico.</para>
/// <para>Las operaciones que transmiten o cambian el estado de seguridad (probar, bloqueo, confirmar arranque) y la lista de dispositivos exigen
/// el token de sesion local, igual que la aprobacion de perfiles: otra pagina abierta en el equipo no puede hacer transmitir a la radio.</para>
/// </remarks>
[Route("api/control-rig/ptt")]
[ApiController]
[RequierePanelRig]
public sealed class PttApiController : ControllerBase
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ServicioEstadoOperacion _estado;
    private readonly ICoordinadorPtt _coordinador;
    private readonly ICatalogoDispositivosPtt _catalogo;
    private readonly IProveedorHid _hid;
    private readonly IProveedorGpio _gpio;
    private readonly IRegistroTransmisiones _registro;
    private readonly BufferAvisosPtt _avisos;
    private readonly IAuditoriaRemota _auditoria;
    private readonly ILogger<PttApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="estado">Estado de operacion (dueno de la conexion con el radio).</param>
    /// <param name="coordinador">Coordinador de PTT.</param>
    /// <param name="catalogo">Catalogo de dispositivos.</param>
    /// <param name="hid">Proveedor de HID.</param>
    /// <param name="gpio">Proveedor de GPIO.</param>
    /// <param name="registro">Historial de transmisiones.</param>
    /// <param name="avisos">Avisos recientes.</param>
    /// <param name="auditoria">Auditoria de operaciones sensibles.</param>
    /// <param name="logger">Registro.</param>
    public PttApiController(
        ServicioEstadoOperacion estado,
        ICoordinadorPtt coordinador,
        ICatalogoDispositivosPtt catalogo,
        IProveedorHid hid,
        IProveedorGpio gpio,
        IRegistroTransmisiones registro,
        BufferAvisosPtt avisos,
        IAuditoriaRemota auditoria,
        ILogger<PttApiController> logger)
    {
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _catalogo = catalogo ?? throw new ArgumentNullException(nameof(catalogo));
        _hid = hid ?? throw new ArgumentNullException(nameof(hid));
        _gpio = gpio ?? throw new ArgumentNullException(nameof(gpio));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _avisos = avisos ?? throw new ArgumentNullException(nameof(avisos));
        _auditoria = auditoria ?? throw new ArgumentNullException(nameof(auditoria));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private ContentResult Json(object? contenido, int codigo = StatusCodes.Status200OK)
    {
        return new ContentResult { Content = JsonSerializer.Serialize(contenido, _json), ContentType = "application/json", StatusCode = codigo };
    }

    private ContentResult Error(int codigo, string mensaje, string codigoMensaje) => Json(new { mensaje, codigoMensaje }, codigo);

    private async Task<IActionResult> EjecutarAsync(Func<Task<IActionResult>> accion)
    {
        try
        {
            return await accion().ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return Error(StatusCodes.Status400BadRequest, "El cuerpo de la peticion no es valido.", "peticion_invalida");
        }
        catch (InvalidOperationException ex)
        {
            return Error(StatusCodes.Status503ServiceUnavailable, ex.Message, "radio_no_disponible");
        }
        catch (OperationCanceledException)
        {
            return Error(StatusCodes.Status503ServiceUnavailable, "Operacion cancelada.", "cancelado");
        }
        catch (Exception ex)
        {
            // En caso de duda, el PTT se libera.
            _logger.LogError(ex, "Error en la API local de PTT.");
            try
            {
                await _coordinador.LiberarTodoAsync(MotivoLiberacionPtt.Error).ConfigureAwait(false);
            }
            catch (Exception liberacion)
            {
                _logger.LogError(liberacion, "No se pudo liberar el PTT tras un error de la API.");
            }

            return Error(StatusCodes.Status500InternalServerError, "Error interno.", "error_interno");
        }
    }

    /// <summary>Estado del PTT: transmision, limite, bloqueo y comprobacion de arranque.</summary>
    [HttpGet("estado")]
    public Task<IActionResult> Estado()
    {
        return EjecutarAsync(() => Task.FromResult<IActionResult>(Json(new
        {
            transmitiendo = _coordinador.Transmitiendo,
            titular = EtiquetaDe(_coordinador.Titular),
            limiteSegundos = (int)_coordinador.LimiteTransmision.TotalSeconds,
            bloqueado = _coordinador.Bloqueado,
            arranque = _coordinador.EstadoArranque.ToString(),
            ultimoAviso = _avisos.Ultimo
        })));
    }

    /// <summary>Avisos nuevos del coordinador desde un numero (sondeo de la pantalla).</summary>
    [HttpGet("avisos")]
    public Task<IActionResult> Avisos([FromQuery] long desde)
    {
        return EjecutarAsync(() => Task.FromResult<IActionResult>(Json(new
        {
            ultimo = _avisos.Ultimo,
            avisos = _avisos.Desde(Math.Max(0, desde)).Select(a => new
            {
                numero = a.Numero,
                hora = a.Hora,
                tipo = a.Aviso.Tipo.ToString(),
                cliente = EtiquetaDe(a.Aviso.Cliente),
                restanteSegundos = a.Aviso.Restante is { } r ? (int)Math.Ceiling(r.TotalSeconds) : (int?)null
            })
        })));
    }

    /// <summary>Metodos de PTT con su disponibilidad en este sistema y los chips GPIO detectados.</summary>
    [HttpGet("metodos")]
    public Task<IActionResult> Metodos()
    {
        return EjecutarAsync(() => Task.FromResult<IActionResult>(Json(new
        {
            metodos = DisponibilidadMetodosPtt.Obtener(_hid, _gpio),
            chipsGpio = _gpio.MotivoNoDisponible is null ? _gpio.ListarChips() : Array.Empty<string>()
        })));
    }

    /// <summary>Dispositivos de PTT detectados (compatibles, no verificados e inaccesibles con su motivo). Exige el token de sesion local.</summary>
    [HttpGet("dispositivos")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public Task<IActionResult> Dispositivos([FromQuery] bool todos)
    {
        return EjecutarAsync(() =>
        {
            ListaDispositivosPtt lista = _catalogo.Detectar(todos);
            return Task.FromResult<IActionResult>(Json(lista, lista.MotivoNoDisponible is null ? StatusCodes.Status200OK : StatusCodes.Status422UnprocessableEntity));
        });
    }

    /// <summary>
    /// Prueba el PTT (maximo 2 s, libera siempre) o la prueba en seco. Exige el token de sesion local: la prueba transmite de verdad.
    /// </summary>
    [HttpPost("probar")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public Task<IActionResult> Probar([FromBody] JsonElement cuerpo, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            ProbarPttDto? datos = cuerpo.Deserialize<ProbarPttDto>(_json);
            if (datos?.Perfil is null)
            {
                return Error(StatusCodes.Status400BadRequest, "El perfil no es valido.", "peticion_invalida");
            }

            ServicioConexionRig conexion = _estado.Conexion ?? throw new InvalidOperationException("El control de radio por perfiles no esta disponible.");
            ResultadoPruebaPtt r = await conexion.ProbarPttAsync(datos.Perfil, 500, ct, datos.EnSeco).ConfigureAwait(false);
            _auditoria.Registrar("local", datos.EnSeco ? "ProbarPttSeco" : "ProbarPtt", r.Exito ? "ok" : "rechazado", r.Exito ? 200 : 409, datos.Perfil.MetodoPtt.ToString());

            int codigo = r.Mensaje.Codigo == TextosControlRig.Codigos.PttBloqueado ? StatusCodes.Status423Locked : StatusCodes.Status200OK;
            return Json(new
            {
                exito = r.Exito,
                pttLiberado = r.PttLiberado,
                enSeco = r.EnSeco,
                estadoLeidoActivo = r.EstadoLeidoActivo,
                estadoLeidoLiberado = r.EstadoLeidoLiberado,
                mensaje = r.Mensaje.Texto,
                codigoMensaje = r.Mensaje.Codigo
            }, codigo);
        });
    }

    /// <summary>Activa o desactiva el modo bloqueo de PTT. Exige el token de sesion local.</summary>
    [HttpPut("bloqueo")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public Task<IActionResult> Bloqueo([FromBody] JsonElement cuerpo, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            BloqueoPttDto? datos = cuerpo.Deserialize<BloqueoPttDto>(_json);
            if (datos is null)
            {
                return Error(StatusCodes.Status400BadRequest, "El cuerpo de la peticion no es valido.", "peticion_invalida");
            }

            await _coordinador.EstablecerBloqueoAsync(datos.Bloqueado, "local", ct).ConfigureAwait(false);
            _auditoria.Registrar("local", "BloqueoPtt", "ok", 200, datos.Bloqueado ? "bloquear" : "desbloquear");
            return Json(new { bloqueado = _coordinador.Bloqueado });
        });
    }

    /// <summary>El usuario confirma que quiere transmitir aunque la liberacion de seguridad al arrancar fallara. Exige el token de sesion local.</summary>
    [HttpPost("confirmar-arranque")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public Task<IActionResult> ConfirmarArranque()
    {
        return EjecutarAsync(() =>
        {
            _coordinador.ConfirmarArranque();
            _auditoria.Registrar("local", "ConfirmarArranquePtt", "ok", 200, "confirmado");
            return Task.FromResult<IActionResult>(Json(new { arranque = _coordinador.EstadoArranque.ToString() }));
        });
    }

    /// <summary>Ultimas transmisiones (hasta 500), de la mas reciente a la mas antigua.</summary>
    [HttpGet("historial")]
    public Task<IActionResult> Historial([FromQuery] int maximo = 100)
    {
        return EjecutarAsync(() =>
        {
            int limite = Math.Clamp(maximo, 1, 500);
            return Task.FromResult<IActionResult>(Json(_registro.Ultimas(limite)));
        });
    }

    /// <summary>Historial completo como CSV, sin datos de acceso.</summary>
    [HttpGet("historial/exportar")]
    public Task<IActionResult> ExportarHistorial()
    {
        return EjecutarAsync(() => Task.FromResult<IActionResult>(Json(new { csv = _registro.ExportarCsv() })));
    }

    private static string EtiquetaDe(string? clienteId)
    {
        if (string.IsNullOrEmpty(clienteId))
        {
            return string.Empty;
        }

        int separador = clienteId.IndexOf(':', StringComparison.Ordinal);
        return separador > 0 ? clienteId[..separador] : clienteId;
    }
}
