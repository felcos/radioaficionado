using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using RadioAficionado.Aplicacion.ControlRig;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Dtos;
using RadioAficionado.Servicio.Remoto;
using RadioAficionado.Servicio.Seguridad;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Protege la API local del radio: exige la cabecera <c>X-Panel-Rig: 1</c> (una cabecera propia fuerza la comprobacion previa CORS del
/// navegador, de modo que otra pagina abierta en el mismo equipo no puede usar la API) y una conexion de loopback.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequierePanelRigAttribute : ActionFilterAttribute
{
    /// <summary>Nombre de la cabecera exigida.</summary>
    public const string NombreCabecera = "X-Panel-Rig";

    /// <inheritdoc />
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        System.Net.IPAddress? origen = context.HttpContext.Connection.RemoteIpAddress;
        bool esLocal = origen is null || System.Net.IPAddress.IsLoopback(origen);
        if (!esLocal || context.HttpContext.Request.Headers[NombreCabecera] != "1")
        {
            context.Result = new ObjectResult(new { mensaje = "No autorizado.", codigoMensaje = "no_autorizado" }) { StatusCode = StatusCodes.Status403Forbidden };
        }
    }
}

/// <summary>
/// Exige el token de sesion local con un permiso (la aprobacion de perfiles pide <c>control</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiereTokenLocalAttribute : ActionFilterAttribute
{
    private readonly string _permiso;

    /// <summary>Crea el filtro.</summary>
    /// <param name="permiso">Permiso necesario.</param>
    public RequiereTokenLocalAttribute(string permiso)
    {
        _permiso = permiso;
    }

    /// <inheritdoc />
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        IValidadorCredencialLocal? validador = context.HttpContext.RequestServices.GetService<IValidadorCredencialLocal>();
        string? token = context.HttpContext.Request.Headers[ServicioTokenSesionLocal.NombreCabecera];
        if (validador is null || !validador.Validar(token, _permiso))
        {
            context.Result = new ObjectResult(new { mensaje = "No autorizado: falta el token de sesion local.", codigoMensaje = "no_autorizado" })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }
    }
}

/// <summary>Ajustes del radio compartido que recibe y devuelve la API.</summary>
/// <param name="Habilitado">True para activarlo.</param>
/// <param name="Puerto">Puerto local.</param>
public sealed record AjustesCompartirDto(bool Habilitado, int Puerto, bool? PermitirPtt = null);

/// <summary>Cuerpo para proponer un perfil a partir de un modelo.</summary>
/// <param name="IdHamlib">Identificador del modelo.</param>
/// <param name="Nombre">Nombre del perfil.</param>
/// <param name="ModeloNativo">Modelo del control directo, si solo existe en el respaldo.</param>
public sealed record ProponerPerfilDto(int IdHamlib, string? Nombre, string? ModeloNativo);

/// <summary>Cuerpo para importar perfiles.</summary>
/// <param name="Json">Contenido del archivo.</param>
public sealed record ImportarPerfilesDto(string? Json);

/// <summary>
/// API local de la pantalla de radio del Servicio (catalogo, puertos, perfiles, activacion, pruebas, aprobacion, radio compartido,
/// diagnostico y auditoria).
/// </summary>
/// <remarks>
/// Contrato de errores: 400 parametro invalido, 403 no autorizado (sin cabecera del panel, fuera del equipo o sin token), 404 no encontrado,
/// 409 nombre repetido, pendiente o confirmacion necesaria, 503 radio no disponible, 500 error interno generico.
/// La aprobacion exige el token de sesion local con el permiso <c>control</c> y solo se acepta desde el propio equipo.
/// </remarks>
[Route("api/control-rig")]
[ApiController]
[RequierePanelRig]
public sealed class ControlRigApiController : ControllerBase
{
    private const int LongitudMaximaImportacion = 1024 * 1024;

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ServicioEstadoOperacion _estado;
    private readonly ServidorProxyRigctl _proxy;
    private readonly IAuditoriaRemota _auditoria;
    private readonly ILogger<ControlRigApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="estado">Estado de operacion (dueno de la conexion con el radio).</param>
    /// <param name="proxy">Proxy del radio compartido.</param>
    /// <param name="auditoria">Auditoria de comandos remotos.</param>
    /// <param name="logger">Registro.</param>
    public ControlRigApiController(
        ServicioEstadoOperacion estado,
        ServidorProxyRigctl proxy,
        IAuditoriaRemota auditoria,
        ILogger<ControlRigApiController> logger)
    {
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _proxy = proxy ?? throw new ArgumentNullException(nameof(proxy));
        _auditoria = auditoria ?? throw new ArgumentNullException(nameof(auditoria));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private ServicioConexionRig Conexion => _estado.Conexion
        ?? throw new InvalidOperationException("El control de radio por perfiles no esta disponible.");

    private ContentResult Json(object? contenido, int codigo = StatusCodes.Status200OK)
    {
        return new ContentResult { Content = JsonSerializer.Serialize(contenido, _json), ContentType = "application/json", StatusCode = codigo };
    }

    private ContentResult Error(int codigo, string mensaje, string codigoMensaje = "")
    {
        return Json(new { mensaje, codigoMensaje }, codigo);
    }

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
            _logger.LogError(ex, "Error en la API local del radio.");
            return Error(StatusCodes.Status500InternalServerError, "Error interno.", "error_interno");
        }
    }

    // ---------------------------------------------------------------- consultas

    /// <summary>Catalogo de radios (motor, ultima copia valida o los modelos del respaldo).</summary>
    [HttpGet("catalogo")]
    public Task<IActionResult> Catalogo([FromQuery] bool forzar, CancellationToken ct)
    {
        return EjecutarAsync(async () => Json(CatalogoRadiosDto.Desde(await Conexion.ObtenerCatalogoAsync(forzar, ct).ConfigureAwait(false))));
    }

    /// <summary>Puertos serie con el nombre del dispositivo cuando el sistema lo conoce.</summary>
    [HttpGet("puertos")]
    public Task<IActionResult> Puertos(CancellationToken ct)
    {
        return EjecutarAsync(async () => Json(await Conexion.ListarPuertosAsync(ct).ConfigureAwait(false)));
    }

    /// <summary>Perfiles guardados y perfil activo.</summary>
    [HttpGet("perfiles")]
    public Task<IActionResult> Perfiles(CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            IReadOnlyList<PerfilRadio> perfiles = await Conexion.Perfiles.ListarAsync(ct).ConfigureAwait(false);
            return Json(new { perfiles, activoId = Conexion.PerfilActivo?.Id });
        });
    }

    /// <summary>Estado del control de radio (conexion, motor, modo respaldo).</summary>
    [HttpGet("estado")]
    public Task<IActionResult> Estado()
    {
        return EjecutarAsync(() =>
        {
            ServicioConexionRig c = Conexion;
            return Task.FromResult<IActionResult>(Json(new EstadoControlRigDto(
                c.Estado.ToString(), c.Conectado, c.ModoRespaldo, c.EstadoMotor.ToString(), c.RespaldoDisponible,
                c.PerfilActivo?.Id, c.Detalle.Codigo, c.Detalle.Texto)));
        });
    }

    /// <summary>Propone un perfil con los valores derivados de las capacidades del modelo.</summary>
    [HttpPost("proponer")]
    public Task<IActionResult> Proponer([FromBody] JsonElement cuerpo, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            ProponerPerfilDto? datos = cuerpo.Deserialize<ProponerPerfilDto>(_json);
            if (datos is null || datos.IdHamlib < 0 || (datos.Nombre?.Length ?? 0) > 60)
            {
                return Error(StatusCodes.Status400BadRequest, "Datos de modelo no validos.", "peticion_invalida");
            }

            PerfilRadio? perfil = await Conexion.ProponerPerfilAsync(datos.IdHamlib, string.IsNullOrWhiteSpace(datos.Nombre) ? "Nuevo perfil" : datos.Nombre, datos.ModeloNativo, ct).ConfigureAwait(false);
            return perfil is null
                ? Error(StatusCodes.Status404NotFound, "Modelo no encontrado.", "modelo_no_encontrado")
                : Json(perfil);
        });
    }

    // ---------------------------------------------------------------- perfiles

    /// <summary>Valida y guarda un perfil creado o editado en el PC de casa.</summary>
    [HttpPut("perfiles")]
    public Task<IActionResult> Guardar([FromBody] JsonElement cuerpo, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            PerfilRadio? perfil = cuerpo.Deserialize<PerfilRadio>(_json);
            if (perfil is null)
            {
                return Error(StatusCodes.Status400BadRequest, "El perfil no es valido.", "peticion_invalida");
            }

            ResultadoGuardadoPerfil resultado = await Conexion.GuardarPerfilAsync(perfil, esLocal: true, ct).ConfigureAwait(false);
            if (resultado.NombreDuplicado)
            {
                return Error(StatusCodes.Status409Conflict, "Ya existe un perfil con ese nombre.", "nombre_duplicado");
            }

            if (!resultado.Exito)
            {
                string motivo = string.Join("; ", resultado.Errores.Select(e => $"{e.Campo}: {e.Motivo}"));
                return Json(new { mensaje = motivo, codigoMensaje = "perfil_invalido", errores = resultado.Errores }, StatusCodes.Status400BadRequest);
            }

            return Json(resultado.Perfil);
        });
    }

    /// <summary>Elimina un perfil (siempre exige confirmacion; si es el activo, desconecta antes).</summary>
    [HttpDelete("perfiles/{id:guid}")]
    public Task<IActionResult> Eliminar(Guid id, [FromQuery] bool confirmado, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            ResultadoOperacionPerfil resultado = await Conexion.EliminarPerfilAsync(id, confirmado, ct).ConfigureAwait(false);
            return resultado switch
            {
                ResultadoOperacionPerfil.Hecho => Json(new { mensaje = "Perfil eliminado." }),
                ResultadoOperacionPerfil.NoEncontrado => Error(StatusCodes.Status404NotFound, "Perfil no encontrado.", "perfil_no_encontrado"),
                _ => Error(StatusCodes.Status409Conflict, "Hay que confirmar antes de eliminar el perfil.", "confirmar_eliminar")
            };
        });
    }

    /// <summary>Aprueba un perfil pendiente. Solo con el token de sesion local (permiso control) y desde el propio equipo.</summary>
    [HttpPost("perfiles/{id:guid}/aprobar")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public Task<IActionResult> Aprobar(Guid id, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            ResultadoOperacionPerfil resultado = await Conexion.AprobarPerfilAsync(id, ct).ConfigureAwait(false);
            _auditoria.Registrar("local", "AprobarPerfil", resultado == ResultadoOperacionPerfil.Hecho ? "ok" : "rechazado",
                resultado == ResultadoOperacionPerfil.Hecho ? 200 : 409, "perfil " + id);
            return resultado switch
            {
                ResultadoOperacionPerfil.Hecho => Json(new { mensaje = "Perfil aprobado." }),
                ResultadoOperacionPerfil.NoEncontrado => Error(StatusCodes.Status404NotFound, "Perfil no encontrado.", "perfil_no_encontrado"),
                _ => Error(StatusCodes.Status400BadRequest, "El perfil no es valido y no se puede aprobar.", "perfil_invalido")
            };
        });
    }

    /// <summary>Activa un perfil: cierra la conexion anterior y abre la nueva.</summary>
    [HttpPost("perfiles/{id:guid}/activar")]
    public Task<IActionResult> Activar(Guid id, [FromQuery] bool confirmado, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            ResultadoActivacionRig resultado = await _estado.ActivarPerfilAsync(id, confirmado).ConfigureAwait(false);
            return ConvertirActivacion(resultado);
        });
    }

    /// <summary>Cambia al control directo (respaldo) con el perfil activo.</summary>
    [HttpPost("respaldo")]
    public Task<IActionResult> Respaldo()
    {
        return EjecutarAsync(async () => ConvertirActivacion(await _estado.ActivarRespaldoAsync().ConfigureAwait(false)));
    }

    /// <summary>Desconecta el radio y libera el puerto.</summary>
    [HttpPost("desconectar")]
    public Task<IActionResult> Desconectar()
    {
        return EjecutarAsync(async () =>
        {
            await _estado.DesconectarAsync().ConfigureAwait(false);
            return Json(new { mensaje = "Desconectado." });
        });
    }

    private IActionResult ConvertirActivacion(ResultadoActivacionRig resultado)
    {
        if (resultado.Exito)
        {
            return Json(new { mensaje = resultado.Mensaje.Texto, codigoMensaje = resultado.Mensaje.Codigo, modoRespaldo = resultado.ModoRespaldo });
        }

        int codigo = resultado.Resultado switch
        {
            ResultadoOperacionPerfil.NoEncontrado => StatusCodes.Status404NotFound,
            ResultadoOperacionPerfil.Pendiente or ResultadoOperacionPerfil.RequiereConfirmacion => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status503ServiceUnavailable
        };
        return Error(codigo, resultado.Mensaje.Texto, resultado.Mensaje.Codigo);
    }

    // ---------------------------------------------------------------- pruebas

    /// <summary>Prueba el CAT del perfil (guardado o borrador): lee la frecuencia y devuelve exito o el motivo en menos de 5 s.</summary>
    [HttpPost("probar-cat")]
    public Task<IActionResult> ProbarCat([FromBody] JsonElement cuerpo, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            PerfilRadio? perfil = cuerpo.Deserialize<PerfilRadio>(_json);
            if (perfil is null)
            {
                return Error(StatusCodes.Status400BadRequest, "El perfil no es valido.", "peticion_invalida");
            }

            ResultadoPruebaCat r = await Conexion.ProbarCatAsync(perfil, ct).ConfigureAwait(false);
            return Json(new { exito = r.Exito, frecuenciaHz = r.FrecuenciaHz, modo = r.Modo, duracionMs = r.DuracionMs, mensaje = r.Mensaje.Texto, codigoMensaje = r.Mensaje.Codigo });
        });
    }

    /// <summary>Prueba el PTT del perfil: transmite como maximo 2 s y libera siempre. Exige el token de sesion local porque transmite de verdad.</summary>
    [HttpPost("probar-ptt")]
    [RequiereTokenLocal(ServicioTokenSesionLocal.PermisoControl)]
    public Task<IActionResult> ProbarPtt([FromBody] JsonElement cuerpo, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            PerfilRadio? perfil = cuerpo.Deserialize<PerfilRadio>(_json);
            if (perfil is null)
            {
                return Error(StatusCodes.Status400BadRequest, "El perfil no es valido.", "peticion_invalida");
            }

            ResultadoPruebaPtt r = await Conexion.ProbarPttAsync(perfil, 500, ct).ConfigureAwait(false);
            return Json(new { exito = r.Exito, pttLiberado = r.PttLiberado, mensaje = r.Mensaje.Texto, codigoMensaje = r.Mensaje.Codigo });
        });
    }

    // ---------------------------------------------------------------- diagnostico, auditoria, archivo

    /// <summary>Ultimos intercambios con el radio como texto copiable.</summary>
    [HttpGet("diagnostico")]
    public Task<IActionResult> Diagnostico()
    {
        return EjecutarAsync(() => Task.FromResult<IActionResult>(Json(new { texto = Conexion.Diagnostico.ComoTexto(200) })));
    }

    /// <summary>Ultimas ordenes recibidas desde la web y el movil (sin claves ni credenciales).</summary>
    [HttpGet("auditoria")]
    public Task<IActionResult> Auditoria()
    {
        return EjecutarAsync(() => Task.FromResult<IActionResult>(Json(_auditoria.Ultimas(50))));
    }

    /// <summary>Exporta los perfiles como JSON, sin puertos ni credenciales.</summary>
    [HttpGet("exportar")]
    public Task<IActionResult> Exportar(CancellationToken ct)
    {
        return EjecutarAsync(async () => Json(new { json = await Conexion.ExportarPerfilesAsync(ct).ConfigureAwait(false) }));
    }

    /// <summary>Importa perfiles desde JSON: quedan pendientes de aprobacion y sin puerto.</summary>
    [HttpPost("importar")]
    public Task<IActionResult> Importar([FromBody] JsonElement cuerpo, CancellationToken ct)
    {
        return EjecutarAsync(async () =>
        {
            ImportarPerfilesDto? datos = cuerpo.Deserialize<ImportarPerfilesDto>(_json);
            if (datos is null || string.IsNullOrWhiteSpace(datos.Json) || datos.Json.Length > LongitudMaximaImportacion)
            {
                return Error(StatusCodes.Status400BadRequest, "El archivo no es valido o es demasiado grande.", "peticion_invalida");
            }

            (IReadOnlyList<PerfilRadio> guardados, IReadOnlyList<string> avisos, MensajeRig mensaje) = await Conexion.ImportarPerfilesAsync(datos.Json, ct).ConfigureAwait(false);
            if (mensaje.Codigo == TextosControlRig.Codigos.ImportacionInvalida)
            {
                return Error(StatusCodes.Status400BadRequest, mensaje.Texto, mensaje.Codigo);
            }

            return Json(new ResultadoImportacionDto(guardados.Count, avisos, mensaje.Codigo, mensaje.Texto));
        });
    }

    // ---------------------------------------------------------------- radio compartido

    /// <summary>Estado de «compartir radio» (proxy rigctl local).</summary>
    [HttpGet("compartir")]
    public Task<IActionResult> Compartir()
    {
        return EjecutarAsync(() => Task.FromResult<IActionResult>(Json(DescribirProxy())));
    }

    /// <summary>Activa o desactiva «compartir radio» y guarda el ajuste.</summary>
    [HttpPut("compartir")]
    public Task<IActionResult> EstablecerCompartir([FromBody] JsonElement cuerpo)
    {
        return EjecutarAsync(async () =>
        {
            AjustesCompartirDto? datos = cuerpo.Deserialize<AjustesCompartirDto>(_json);
            if (datos is null || !AjustesProxyRigctl.PuertoValido(datos.Puerto))
            {
                return Json(new { mensaje = "El puerto debe estar entre 1024 y 65535.", codigoMensaje = "peticion_invalida", error = "El puerto debe estar entre 1024 y 65535." }, StatusCodes.Status400BadRequest);
            }

            if (datos.PermitirPtt.HasValue)
            {
                _proxy.EstablecerPermitirPtt(datos.PermitirPtt.Value);
            }

            bool conseguido = await _proxy.EstablecerAsync(datos.Habilitado, datos.Puerto).ConfigureAwait(false);
            _auditoria.Registrar("local", "CompartirRadio", conseguido ? "ok" : "rechazado", conseguido ? 200 : 409,
                datos.Habilitado ? "activar" : "desactivar");
            return Json(DescribirProxy(), conseguido ? StatusCodes.Status200OK : StatusCodes.Status409Conflict);
        });
    }

    private object DescribirProxy()
    {
        return new { activo = _proxy.Activo, puerto = _proxy.Ajustes.Puerto, puertoEscucha = _proxy.PuertoEscucha, permitirPtt = _proxy.Ajustes.PermitirPtt, error = _proxy.UltimoError };
    }
}
