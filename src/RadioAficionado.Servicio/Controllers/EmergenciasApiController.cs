using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias;
using RadioAficionado.Servicio.Emergencias;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Solo el propio equipo (nunca un dispositivo de la red local autorizado por PIN): administracion de dispositivos, ajustes, modos, formularios propios, purga y claves.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SoloLocalEmergenciasAttribute : ActionFilterAttribute
{
    /// <inheritdoc />
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!AccesoEmergenciasMiddleware.EsLocal(context.HttpContext))
        {
            context.Result = new ObjectResult(new { mensaje = "Solo acceso local.", codigoMensaje = "solo_local" }) { StatusCode = StatusCodes.Status403Forbidden };
        }
    }
}

/// <summary>Cuerpo de crear o actualizar un borrador.</summary>
/// <param name="Id">Identificador del borrador (nulo para crear).</param>
/// <param name="Formulario">Codigo del formulario (solo al crear).</param>
/// <param name="Campos">Valores por campo.</param>
/// <param name="SesionId">Sesion de red (opcional).</param>
public sealed record BorradorEmergenciaDto(Guid? Id, string? Formulario, Dictionary<string, string>? Campos, Guid? SesionId);

/// <summary>Cuerpo de confirmar por un canal.</summary>
/// <param name="Canal">Identificador del canal.</param>
public sealed record CanalEmergenciaDto(string? Canal);

/// <summary>Cuerpo de marcar leido.</summary>
/// <param name="Leido">Valor.</param>
public sealed record LeidoEmergenciaDto(bool Leido);

/// <summary>Cuerpo de activar un modo.</summary>
/// <param name="Activo">Valor.</param>
public sealed record ModoEmergenciaDto(bool Activo);

/// <summary>Cuerpo de cargar un formulario.</summary>
/// <param name="Definicion">Definicion en JSON.</param>
public sealed record CargarFormularioDto(string? Definicion);

/// <summary>Cuerpo de abrir una sesion.</summary>
/// <param name="Nombre">Nombre.</param>
/// <param name="Canal">Frecuencia o canal.</param>
/// <param name="Modo">Modo.</param>
/// <param name="EstacionControl">Estacion de control.</param>
/// <param name="Incidente">Incidente.</param>
public sealed record AbrirSesionDto(string? Nombre, string? Canal, string? Modo, string? EstacionControl, string? Incidente);

/// <summary>Cuerpo de registrar un check-in.</summary>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="Lugar">Lugar.</param>
/// <param name="Estado">Estado (<c>Ok</c>, <c>EnEspera</c>, <c>Prioridad</c>, <c>Otro</c>).</param>
/// <param name="TraeTrafico">Si trae trafico.</param>
/// <param name="Notas">Notas.</param>
public sealed record CheckInEmergenciaDto(string? Indicativo, string? Nombre, string? Lugar, string? Estado, bool TraeTrafico, string? Notas);

/// <summary>Cuerpo de anotar trafico.</summary>
/// <param name="Descripcion">Descripcion.</param>
/// <param name="MensajeId">Mensaje relacionado.</param>
public sealed record TraficoEmergenciaDto(string? Descripcion, Guid? MensajeId);

/// <summary>Cuerpo de confirmar un contacto del logbook.</summary>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Frecuencia">Frecuencia o canal.</param>
/// <param name="Modo">Modo.</param>
/// <param name="Hora">Hora.</param>
public sealed record ContactoLogbookDto(string? Indicativo, string? Frecuencia, string? Modo, DateTimeOffset? Hora);

/// <summary>Cuerpo de crear un dispositivo.</summary>
/// <param name="Nombre">Nombre.</param>
/// <param name="Digitos">Digitos del PIN (6 a 12).</param>
public sealed record CrearDispositivoDto(string? Nombre, int? Digitos);

/// <summary>Cuerpo de entrar con PIN.</summary>
/// <param name="Pin">PIN.</param>
public sealed record EntrarPinDto(string? Pin);

/// <summary>Cuerpo de purgar.</summary>
/// <param name="Ejercicio">Solo ejercicio (true), solo reales (false) o ambos (nulo).</param>
/// <param name="Antes">Solo lo anterior a esta fecha.</param>
/// <param name="TotalConfirmado">Total que el usuario vio y confirma.</param>
public sealed record PurgarDto(bool? Ejercicio, DateTimeOffset? Antes, int TotalConfirmado);

/// <summary>Frase de paso para exportar o importar la clave local.</summary>
/// <param name="Frase">Frase.</param>
/// <param name="CopiaBase64">Copia (solo al importar).</param>
public sealed record ClaveEmergenciaDto(string? Frase, string? CopiaBase64);

/// <summary>
/// API de emergencias: formularios, mensajes y cola, canales, redes (check-ins, trafico, ICS-309), exportacion e importacion, modos, dispositivos con PIN, retencion y
/// claves. Contrato de errores: 400 datos invalidos (campo o linea y motivo), 401 PIN no valido o caducado, 403 acceso desde la red desactivado o ruta no permitida,
/// 404 no encontrado, 409 conflicto (sesion abierta, estado, recuento distinto...), 413 paquete demasiado grande, 429 demasiados intentos de PIN, 503 canal o modulo
/// no disponible (causa y accion), 500 error interno generico (detalle en el registro con CorrelationId, sin contenidos ni PIN).
/// </summary>
[ApiController]
[Route("api/emergencias")]
public sealed class EmergenciasApiController : ControllerBase, IActionFilter
{
    private readonly InicializadorEmergencias _inicializador;
    private readonly ServicioFormularios _formularios;
    private readonly ServicioMensajesEmergencia _mensajes;
    private readonly ColaMensajes _cola;
    private readonly ServicioRedEmergencia _red;
    private readonly ServicioModoEmergencia _modo;
    private readonly ServicioRetencion _retencion;
    private readonly GestorPinDispositivos _pin;
    private readonly ImportadorPaquete _importador;
    private readonly IRepositorioEmergencias _repositorio;
    private readonly IConfiguracionEmergencias _configuracion;
    private readonly IProtectorDatosLocales _protector;
    private readonly ILogger<EmergenciasApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    public EmergenciasApiController(
        InicializadorEmergencias inicializador,
        ServicioFormularios formularios,
        ServicioMensajesEmergencia mensajes,
        ColaMensajes cola,
        ServicioRedEmergencia red,
        ServicioModoEmergencia modo,
        ServicioRetencion retencion,
        GestorPinDispositivos pin,
        ImportadorPaquete importador,
        IRepositorioEmergencias repositorio,
        IConfiguracionEmergencias configuracion,
        IProtectorDatosLocales protector,
        ILogger<EmergenciasApiController> logger)
    {
        _inicializador = inicializador;
        _formularios = formularios;
        _mensajes = mensajes;
        _cola = cola;
        _red = red;
        _modo = modo;
        _retencion = retencion;
        _pin = pin;
        _importador = importador;
        _repositorio = repositorio;
        _configuracion = configuracion;
        _protector = protector;
        _logger = logger;
    }

    /// <summary>Antes de cada accion: las que modifican exigen la cabecera del panel y el modulo debe estar listo (salvo el estado).</summary>
    /// <param name="context">Contexto.</param>
    [NonAction]
    public void OnActionExecuting(ActionExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        string metodo = context.HttpContext.Request.Method;
        bool modifica = !HttpMethods.IsGet(metodo) && !HttpMethods.IsHead(metodo);
        if (modifica && context.HttpContext.Request.Headers["X-Panel-Rig"] != "1")
        {
            context.Result = new ObjectResult(new { mensaje = "No autorizado.", codigoMensaje = "no_autorizado" }) { StatusCode = StatusCodes.Status403Forbidden };
            return;
        }

        string accion = context.ActionDescriptor.RouteValues.TryGetValue("action", out string? a) ? a ?? string.Empty : string.Empty;
        if (!_inicializador.Listo && accion != nameof(Estado) && accion != nameof(Entrar))
        {
            context.Result = Respuesta(StatusCodes.Status503ServiceUnavailable, "modulo_no_disponible", "El modulo de emergencias no esta disponible.");
        }
    }

    /// <summary>Despues de cada accion (sin uso).</summary>
    /// <param name="context">Contexto.</param>
    [NonAction]
    public void OnActionExecuted(ActionExecutedContext context)
    {
    }

    private static ObjectResult Respuesta(int codigo, string clave, string mensaje, string? detalle = null)
        => new(new { mensaje, codigoMensaje = clave, detalle }) { StatusCode = codigo };

    private static int Codigo(string clave) => clave switch
    {
        "no_encontrado" or "formulario_no_encontrado" or "sesion_no_encontrada" or "canal_desconocido" => 404,
        "campos_obligatorios" or "campos_invalidos" or "nombre_invalido" or "indicativo_invalido" or "descripcion_obligatoria" or "paquete_invalido"
            or "paquete_danado" or "definicion_invalida" or "identificador_invalido" => 400,
        "paquete_demasiado_grande" => 413,
        "canal_fallo" => 503,
        _ => 409
    };

    private ObjectResult Error(ErrorEmergenciasException ex) => Respuesta(Codigo(ex.Codigo), ex.Codigo, ex.Message, ex.Detalle);

    private static string Cadena(MensajeEmergencia m) => m.Estado.ToString();

    private static object Resumen(ResumenMensajeEmergencia r) => new
    {
        id = r.Id, incidente = r.Incidente, numero = r.Numero, formulario = r.FormularioCodigo, estado = r.Estado.ToString(), direccion = r.Direccion.ToString(),
        ejercicio = r.Ejercicio, leido = r.Leido, confirmadoPorOperador = r.ConfirmadoPorOperador, actualizado = r.Actualizado
    };

    private static object Detalle(MensajeEmergencia m) => new
    {
        id = m.Id, incidente = m.Incidente, numero = m.Numero, sesionId = m.SesionId, formulario = m.FormularioCodigo, campos = m.Campos, estado = Cadena(m),
        direccion = m.Direccion.ToString(), ejercicio = m.Ejercicio, cifrado = m.Cifrado, contenidoIlegible = m.ContenidoIlegible, confirmadoPorOperador = m.ConfirmadoPorOperador,
        canal = m.Canal, leido = m.Leido, creado = m.Creado, actualizado = m.Actualizado
    };

    private static object Sesion(SesionRed s) => new
    {
        id = s.Id, nombre = s.Nombre, canal = s.Canal, modo = s.Modo, estacionControl = s.EstacionControl, incidente = s.Incidente, inicio = s.Inicio, fin = s.Fin, ejercicio = s.Ejercicio
    };

    private static object CheckIn(CheckInRed c) => new
    {
        id = c.Id, sesionId = c.SesionId, indicativo = c.Indicativo, nombre = c.Nombre, lugar = c.Lugar, notas = c.Notas, estado = c.Estado.ToString(), traeTrafico = c.TraeTrafico,
        hora = c.Hora, historialHoras = c.HistorialHoras
    };

    private static object Modos(EstadoModos m) => new
    {
        emergencia = m.Emergencia, ejercicio = m.Ejercicio, avisoAceptado = m.AvisoAceptado, tareasSuspendidas = m.TareasSuspendidas,
        temaModoEmergencia = m.TemaModoEmergencia, mantenerPantallaEncendida = m.MantenerPantallaEncendida
    };

    private static object Configuracion(ConfiguracionEmergencias c) => new
    {
        cifrarContenido = c.CifrarContenido, retencionDias = c.RetencionDias, incidentePredeterminado = c.IncidentePredeterminado, canalesActivos = c.CanalesActivos,
        ordenCanalesAutomaticos = c.OrdenCanalesAutomaticos, destinosWinlink = c.DestinosWinlink, destinoAprs = c.DestinoAprs, autoguardadoSegundos = c.AutoguardadoSegundos,
        reintentoBaseSegundos = c.ReintentoBaseSegundos, reintentoMaximoSegundos = c.ReintentoMaximoSegundos, maximoReintentos = c.MaximoReintentos, fallosParaPausar = c.FallosParaPausar, tiempoMaximoEnviandoSegundos = c.TiempoMaximoEnviandoSegundos,
        accesoRedLocalActivo = c.AccesoRedLocalActivo, caducidadPinHoras = c.CaducidadPinHoras, intentosPinMaximos = c.IntentosPinMaximos, bloqueoPinMinutos = c.BloqueoPinMinutos, exigirHttpsParaPin = c.ExigirHttpsParaPin, ligarTokenAIp = c.LigarTokenAIp,
        checkInsEnLogbook = c.CheckInsEnLogbook, incluirEnBackup = c.IncluirEnBackup, mantenerPantallaEncendida = c.MantenerPantallaEncendida,
        suspenderTareasSecundarias = c.SuspenderTareasSecundarias, temaModoEmergencia = c.TemaModoEmergencia
    };

    // ------------------------------------------------------------------ estado y modos

    /// <summary>Estado general: modos, canales, recuento por estado, avisos de retencion y ajustes visibles.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    [HttpGet("estado")]
    public async Task<IActionResult> Estado(CancellationToken ct)
    {
        if (!_inicializador.Listo)
        {
            return Ok(new { listo = false, error = _inicializador.Error, modos = Modos(_modo.Estado) });
        }

        IReadOnlyList<EstadoCanalCola> canales = await _cola.EstadoCanalesAsync(ct).ConfigureAwait(false);
        IReadOnlyDictionary<EstadoMensajeEmergencia, int> cuentas = await _repositorio.ContarPorEstadoAsync(ct).ConfigureAwait(false);
        IReadOnlyList<AvisoRetencion> avisos = await _retencion.ObtenerAvisosAsync(ct).ConfigureAwait(false);
        SesionRed? abierta = await _red.ObtenerAbiertaAsync(_configuracion.Actual.ModoEjercicioActivo, ct).ConfigureAwait(false);
        return Ok(new
        {
            listo = true,
            modos = Modos(_modo.Estado),
            canales = canales.Select(c => new { id = c.Id, tipo = c.Tipo.ToString(), esReal = c.EsReal, activo = c.Activo, disponible = c.Disponible, pausado = c.Pausado, causa = c.Causa, accion = c.Accion, fallosSeguidos = c.FallosSeguidos }),
            cola = cuentas.ToDictionary(p => p.Key.ToString(), p => p.Value),
            retencion = avisos.Select(a => new { incidente = a.Incidente, cierre = a.Cierre, dias = a.Dias, ejercicio = a.Ejercicio }),
            sesionAbierta = abierta is null ? null : Sesion(abierta),
            autoguardadoSegundos = _configuracion.Actual.AutoguardadoSegundos,
            local = AccesoEmergenciasMiddleware.EsLocal(HttpContext)
        });
    }

    /// <summary>Acepta el aviso de uso y legal.</summary>
    /// <returns>Estado de los modos.</returns>
    [HttpPost("aviso/aceptar")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> AceptarAviso()
    {
        await _modo.AceptarAvisoAsync().ConfigureAwait(false);
        return Ok(Modos(_modo.Estado));
    }

    /// <summary>Activa o desactiva el modo emergencia.</summary>
    /// <param name="dto">Valor.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado de los modos.</returns>
    [HttpPost("modo/emergencia")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> ModoEmergencia([FromBody] ModoEmergenciaDto dto, CancellationToken ct)
    {
        try
        {
            EstadoModos estado = dto.Activo ? await _modo.ActivarEmergenciaAsync(ct).ConfigureAwait(false) : await _modo.DesactivarEmergenciaAsync(ct).ConfigureAwait(false);
            return Ok(Modos(estado));
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    /// <summary>Activa o desactiva el modo ejercicio.</summary>
    /// <param name="dto">Valor.</param>
    /// <returns>Estado de los modos.</returns>
    [HttpPost("modo/ejercicio")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> ModoEjercicio([FromBody] ModoEmergenciaDto dto) => Ok(Modos(await _modo.EstablecerEjercicioAsync(dto.Activo).ConfigureAwait(false)));

    /// <summary>Ajustes vigentes (sin PIN ni claves: no los guarda).</summary>
    /// <returns>Ajustes.</returns>
    [HttpGet("configuracion")]
    [SoloLocalEmergencias]
    public IActionResult LeerConfiguracion() => Ok(Configuracion(_configuracion.Actual));

    /// <summary>Guarda ajustes (se normalizan los limites).</summary>
    /// <param name="dto">Ajustes.</param>
    /// <returns>Ajustes guardados y avisos.</returns>
    [HttpPut("configuracion")]
    [SoloLocalEmergencias]
    public IActionResult GuardarConfiguracion([FromBody] ConfiguracionEmergencias dto)
    {
        ConfiguracionEmergencias actual = _configuracion.Actual;
        dto.AvisoAceptado = actual.AvisoAceptado;
        dto.ModoEmergenciaActivo = actual.ModoEmergenciaActivo;
        dto.ModoEjercicioActivo = actual.ModoEjercicioActivo;
        IReadOnlyList<string> avisos = _configuracion.Guardar(dto);
        return Ok(new { configuracion = Configuracion(_configuracion.Actual), avisos });
    }

    // ------------------------------------------------------------------ formularios

    /// <summary>Lista los formularios con su titulo y descripcion en el idioma pedido.</summary>
    /// <param name="idioma">Idioma.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Formularios.</returns>
    [HttpGet("formularios")]
    public async Task<IActionResult> ListarFormularios([FromQuery] string? idioma, CancellationToken ct)
    {
        string i = string.IsNullOrWhiteSpace(idioma) ? "es" : idioma;
        IReadOnlyList<FormularioGuardado> lista = await _formularios.ListarAsync(ct).ConfigureAwait(false);
        return Ok(lista.Select(f => new
        {
            codigo = f.Codigo,
            titulo = ServicioFormularios.Etiqueta(f.Definicion.Titulo, i, f.Codigo),
            descripcion = ServicioFormularios.Etiqueta(f.Definicion.Descripcion, i, string.Empty),
            fuente = f.Fuente,
            deFabrica = f.DeFabrica,
            version = f.Definicion.Version,
            campos = f.Definicion.Campos.Count
        }));
    }

    /// <summary>Definicion completa de un formulario (JSON canonico).</summary>
    /// <param name="codigo">Codigo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Definicion.</returns>
    [HttpGet("formularios/{codigo}")]
    public async Task<IActionResult> ObtenerFormulario(string codigo, CancellationToken ct)
    {
        FormularioGuardado? f = await _formularios.ObtenerAsync(codigo, ct).ConfigureAwait(false);
        return f is null ? Respuesta(404, "no_encontrado", "No encontrado") : Content(ValidadorDefinicionesFormulario.Serializar(f.Definicion), "application/json");
    }

    /// <summary>Carga una definicion de formulario propia (se valida; si es invalida, 400 con la linea y el motivo y no se altera nada).</summary>
    /// <param name="dto">Definicion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("formularios")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> CargarFormulario([FromBody] CargarFormularioDto dto, CancellationToken ct)
    {
        ResultadoCargaFormulario r = await _formularios.CargarAsync(dto.Definicion ?? string.Empty, ct).ConfigureAwait(false);
        if (!r.Cargado)
        {
            return BadRequest(new { mensaje = "Definicion invalida.", codigoMensaje = "definicion_invalida", errores = r.Errores.Select(e => new { linea = e.Linea, campo = e.Campo, codigo = e.Codigo, motivo = e.Motivo }) });
        }

        return Ok(new { codigo = r.CodigoGuardado, renombradoDeFabrica = r.RenombradoDeFabrica });
    }

    /// <summary>Crea una copia propia de un formulario para adaptarla.</summary>
    /// <param name="codigo">Codigo original.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Copia.</returns>
    [HttpPost("formularios/{codigo}/adaptar")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> AdaptarFormulario(string codigo, CancellationToken ct)
    {
        try
        {
            FormularioGuardado copia = await _formularios.AdaptarAsync(codigo, ct).ConfigureAwait(false);
            return Ok(new { codigo = copia.Codigo });
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    /// <summary>Borra un formulario propio.</summary>
    /// <param name="codigo">Codigo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpDelete("formularios/{codigo}")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> EliminarFormulario(string codigo, CancellationToken ct)
        => await _formularios.EliminarPropioAsync(codigo, ct).ConfigureAwait(false) ? NoContent() : Respuesta(404, "no_encontrado", "No encontrado");

    // ------------------------------------------------------------------ mensajes

    /// <summary>Lista mensajes con filtros.</summary>
    /// <param name="estado">Estado.</param>
    /// <param name="direccion">Sentido.</param>
    /// <param name="incidente">Incidente.</param>
    /// <param name="sesionId">Sesion.</param>
    /// <param name="formulario">Formulario.</param>
    /// <param name="ejercicio">Ejercicio.</param>
    /// <param name="saltar">Saltar.</param>
    /// <param name="tomar">Tomar.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumenes.</returns>
    [HttpGet("mensajes")]
    public async Task<IActionResult> ListarMensajes([FromQuery] string? estado, [FromQuery] string? direccion, [FromQuery] string? incidente, [FromQuery] Guid? sesionId, [FromQuery] string? formulario, [FromQuery] bool? ejercicio, [FromQuery] int saltar, [FromQuery] int tomar, CancellationToken ct)
    {
        FiltroMensajesEmergencia filtro = new() { Incidente = incidente, SesionId = sesionId, FormularioCodigo = formulario, Ejercicio = ejercicio, Saltar = saltar, Tomar = tomar <= 0 ? 100 : tomar };
        if (!string.IsNullOrWhiteSpace(estado))
        {
            if (!Enum.TryParse(estado, ignoreCase: true, out EstadoMensajeEmergencia e))
            {
                return Respuesta(400, "campos_invalidos", "Estado desconocido.", "estado");
            }

            filtro.Estado = e;
        }

        if (!string.IsNullOrWhiteSpace(direccion))
        {
            if (!Enum.TryParse(direccion, ignoreCase: true, out DireccionMensaje d))
            {
                return Respuesta(400, "campos_invalidos", "Sentido desconocido.", "direccion");
            }

            filtro.Direccion = d;
        }

        return Ok((await _mensajes.ListarAsync(filtro, ct).ConfigureAwait(false)).Select(Resumen));
    }

    /// <summary>Crea o actualiza un borrador (autoguardado).</summary>
    /// <param name="dto">Borrador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje guardado.</returns>
    [HttpPost("mensajes")]
    public async Task<IActionResult> GuardarBorrador([FromBody] BorradorEmergenciaDto dto, CancellationToken ct)
    {
        try
        {
            MensajeEmergencia m = await _mensajes.GuardarBorradorAsync(dto.Id, dto.Formulario ?? string.Empty, dto.Campos ?? new Dictionary<string, string>(), dto.SesionId, ct).ConfigureAwait(false);
            return Ok(Detalle(m));
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    /// <summary>Un mensaje con su historial de entregas.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje.</returns>
    [HttpGet("mensajes/{id:guid}")]
    public async Task<IActionResult> ObtenerMensaje(Guid id, CancellationToken ct)
    {
        MensajeEmergencia? m = await _mensajes.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Respuesta(404, "no_encontrado", "No encontrado");
        }

        IReadOnlyList<EntregaMensaje> entregas = await _repositorio.ListarEntregasAsync(id, ct).ConfigureAwait(false);
        return Ok(new
        {
            mensaje = Detalle(m),
            entregas = entregas.Select(e => new { canal = e.Canal, estado = e.Estado, intentos = e.Intentos, fecha = e.Fecha, motivo = e.Motivo })
        });
    }

    /// <summary>Texto plano de un mensaje en el idioma pedido.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="idioma">Idioma.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Texto.</returns>
    [HttpGet("mensajes/{id:guid}/texto")]
    public async Task<IActionResult> TextoMensaje(Guid id, [FromQuery] string? idioma, CancellationToken ct)
    {
        MensajeEmergencia? m = await _mensajes.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Respuesta(404, "no_encontrado", "No encontrado");
        }

        FormularioGuardado? f = await _formularios.ObtenerAsync(m.FormularioCodigo, ct).ConfigureAwait(false);
        return Ok(new { texto = f is null ? string.Empty : ServicioFormularios.Formatear(f.Definicion, m, string.IsNullOrWhiteSpace(idioma) ? "es" : idioma) });
    }

    /// <summary>Pasa un borrador a la cola si esta completo.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje pendiente.</returns>
    [HttpPost("mensajes/{id:guid}/listo")]
    public Task<IActionResult> PonerListo(Guid id, CancellationToken ct) => Ejecutar(async () => Detalle(await _mensajes.PonerListoAsync(id, ct).ConfigureAwait(false)));

    /// <summary>Devuelve un mensaje a borrador.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje.</returns>
    [HttpPost("mensajes/{id:guid}/reabrir")]
    public Task<IActionResult> Reabrir(Guid id, CancellationToken ct) => Ejecutar(async () => Detalle(await _mensajes.ReabrirAsync(id, ct).ConfigureAwait(false)));

    /// <summary>Cancela un mensaje no enviado.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje.</returns>
    [HttpPost("mensajes/{id:guid}/cancelar")]
    public Task<IActionResult> Cancelar(Guid id, CancellationToken ct) => Ejecutar(async () => Detalle(await _mensajes.CancelarAsync(id, ct).ConfigureAwait(false)));

    /// <summary>Marca como leido o no leido.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="dto">Valor.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204.</returns>
    [HttpPost("mensajes/{id:guid}/leido")]
    public async Task<IActionResult> MarcarLeido(Guid id, [FromBody] LeidoEmergenciaDto dto, CancellationToken ct)
    {
        try
        {
            await _mensajes.MarcarLeidoAsync(id, dto.Leido, ct).ConfigureAwait(false);
            return NoContent();
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    /// <summary>Devuelve a la cola un mensaje fallido.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204.</returns>
    [HttpPost("mensajes/{id:guid}/reintentar")]
    public async Task<IActionResult> Reintentar(Guid id, CancellationToken ct)
    {
        try
        {
            await _cola.ReintentarAsync(id, ct).ConfigureAwait(false);
            return NoContent();
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    /// <summary>Prepara la salida de un canal manual (descarga el fichero, la hoja o el texto de voz). El mensaje sigue pendiente hasta que el operador lo confirme.</summary>
    /// <param name="id">Mensaje.</param>
    /// <param name="canal">Canal manual.</param>
    /// <param name="idioma">Idioma.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Fichero.</returns>
    [HttpPost("mensajes/{id:guid}/salida/{canal}")]
    public async Task<IActionResult> Salida(Guid id, string canal, [FromQuery] string? idioma, CancellationToken ct)
    {
        try
        {
            SalidaManual salida = await _cola.PrepararSalidaManualAsync(id, canal, string.IsNullOrWhiteSpace(idioma) ? "es" : idioma, ct).ConfigureAwait(false);
            return File(salida.Contenido, salida.TipoContenido, salida.NombreFichero);
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    /// <summary>El operador confirma la entrega por un canal manual.</summary>
    /// <param name="id">Mensaje.</param>
    /// <param name="dto">Canal.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204.</returns>
    [HttpPost("mensajes/{id:guid}/confirmar")]
    public async Task<IActionResult> ConfirmarManual(Guid id, [FromBody] CanalEmergenciaDto dto, CancellationToken ct)
    {
        try
        {
            await _cola.ConfirmarManualAsync(id, dto.Canal ?? string.Empty, ct).ConfigureAwait(false);
            return NoContent();
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    /// <summary>El operador confirma que un mensaje de ejercicio puede salir por un canal real.</summary>
    /// <param name="id">Mensaje.</param>
    /// <param name="dto">Canal.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204.</returns>
    [SoloLocalEmergencias]
    [HttpPost("mensajes/{id:guid}/confirmar-envio-real")]
    public async Task<IActionResult> ConfirmarEnvioReal(Guid id, [FromBody] CanalEmergenciaDto dto, CancellationToken ct)
    {
        try
        {
            await _cola.ConfirmarEnvioRealDeEjercicioAsync(id, dto.Canal ?? string.Empty, ct).ConfigureAwait(false);
            return NoContent();
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    /// <summary>Hace una pasada de la cola ahora.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumen.</returns>
    [SoloLocalEmergencias]
    [HttpPost("cola/procesar")]
    public async Task<IActionResult> ProcesarCola(CancellationToken ct)
    {
        ResultadoPasadaCola r = await _cola.ProcesarAsync(ct).ConfigureAwait(false);
        return Ok(new { enviados = r.Enviados, entregados = r.Entregados, fallos = r.Fallos, canalesPausados = r.CanalesPausados });
    }

    /// <summary>Reanuda un canal pausado.</summary>
    /// <param name="canal">Canal.</param>
    /// <returns>204.</returns>
    [SoloLocalEmergencias]
    [HttpPost("canales/{canal}/reanudar")]
    public IActionResult ReanudarCanal(string canal)
    {
        _cola.ReanudarCanal(canal);
        return NoContent();
    }

    // ------------------------------------------------------------------ red

    /// <summary>Lista las sesiones de red.</summary>
    /// <param name="ejercicio">Filtro de ejercicio.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesiones.</returns>
    [HttpGet("sesiones")]
    public async Task<IActionResult> ListarSesiones([FromQuery] bool? ejercicio, CancellationToken ct)
        => Ok((await _red.ListarAsync(ejercicio, ct).ConfigureAwait(false)).Select(Sesion));

    /// <summary>Abre una sesion de red.</summary>
    /// <param name="dto">Datos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesion.</returns>
    [HttpPost("sesiones")]
    public Task<IActionResult> AbrirSesion([FromBody] AbrirSesionDto dto, CancellationToken ct)
        => Ejecutar(async () => Sesion(await _red.AbrirAsync(new DatosSesionRed(dto.Nombre ?? string.Empty, dto.Canal ?? string.Empty, dto.Modo ?? string.Empty, dto.EstacionControl ?? string.Empty, dto.Incidente), ct).ConfigureAwait(false)));

    /// <summary>Una sesion con sus estadisticas.</summary>
    /// <param name="id">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesion y estadisticas.</returns>
    [HttpGet("sesiones/{id:guid}")]
    public Task<IActionResult> ObtenerSesion(Guid id, CancellationToken ct) => Ejecutar(async () =>
    {
        SesionRed s = await _red.ObtenerAsync(id, ct).ConfigureAwait(false) ?? throw new ErrorEmergenciasException("no_encontrado", "Sesion no encontrada.");
        EstadisticasSesionRed e = await _red.EstadisticasAsync(id, ct).ConfigureAwait(false);
        return new { sesion = Sesion(s), estadisticas = new { estaciones = e.Estaciones, conTrafico = e.ConTrafico, mensajesSalientes = e.MensajesSalientes, mensajesEntrantes = e.MensajesEntrantes, entregados = e.Entregados, anotaciones = e.Anotaciones, duracionSegundos = (long)e.Duracion.TotalSeconds } };
    });

    /// <summary>Cierra una sesion.</summary>
    /// <param name="id">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumen.</returns>
    [HttpPost("sesiones/{id:guid}/cerrar")]
    public Task<IActionResult> CerrarSesion(Guid id, CancellationToken ct) => Ejecutar(async () =>
    {
        ResumenSesionCerrada r = await _red.CerrarAsync(id, ct).ConfigureAwait(false);
        return new { sesion = Sesion(r.Sesion), estadisticas = new { estaciones = r.Estadisticas.Estaciones, mensajesSalientes = r.Estadisticas.MensajesSalientes, mensajesEntrantes = r.Estadisticas.MensajesEntrantes, entregados = r.Estadisticas.Entregados } };
    });

    /// <summary>Check-ins de una sesion.</summary>
    /// <param name="id">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Check-ins.</returns>
    [HttpGet("sesiones/{id:guid}/checkins")]
    public async Task<IActionResult> ListarCheckIns(Guid id, CancellationToken ct) => Ok((await _red.ListarCheckInsAsync(id, ct).ConfigureAwait(false)).Select(CheckIn));

    /// <summary>Registra un check-in.</summary>
    /// <param name="id">Sesion.</param>
    /// <param name="dto">Datos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Check-in y propuesta de logbook.</returns>
    [HttpPost("sesiones/{id:guid}/checkins")]
    public Task<IActionResult> RegistrarCheckIn(Guid id, [FromBody] CheckInEmergenciaDto dto, CancellationToken ct) => Ejecutar(async () =>
    {
        EstadoCheckInRed estado = Enum.TryParse(dto.Estado, ignoreCase: true, out EstadoCheckInRed e) ? e : EstadoCheckInRed.Ok;
        ResultadoCheckIn r = await _red.RegistrarCheckInAsync(id, new DatosCheckIn(dto.Indicativo ?? string.Empty, dto.Nombre, dto.Lugar, estado, dto.TraeTrafico, dto.Notas), ct).ConfigureAwait(false);
        return new
        {
            checkIn = CheckIn(r.CheckIn),
            esNuevo = r.EsNuevo,
            propuestaLogbook = r.PropuestaLogbook is null ? null : new { indicativo = r.PropuestaLogbook.Indicativo, frecuencia = r.PropuestaLogbook.Frecuencia, modo = r.PropuestaLogbook.Modo, hora = r.PropuestaLogbook.Hora }
        };
    });

    /// <summary>Confirma un contacto propuesto para el logbook.</summary>
    /// <param name="dto">Propuesta confirmada.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o el motivo.</returns>
    [HttpPost("logbook/confirmar")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> ConfirmarContactoLogbook([FromBody] ContactoLogbookDto dto, CancellationToken ct)
    {
        string motivo = await _red.ConfirmarContactoLogbookAsync(new PropuestaContactoLogbook(dto.Indicativo ?? string.Empty, dto.Frecuencia ?? string.Empty, dto.Modo ?? string.Empty, dto.Hora ?? DateTimeOffset.UtcNow), ct).ConfigureAwait(false);
        return motivo.Length == 0 ? NoContent() : Respuesta(409, motivo, "No se pudo registrar el contacto en el logbook.");
    }

    /// <summary>Anotaciones de trafico de una sesion.</summary>
    /// <param name="id">Sesion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Anotaciones.</returns>
    [HttpGet("sesiones/{id:guid}/trafico")]
    public async Task<IActionResult> ListarTrafico(Guid id, CancellationToken ct)
        => Ok((await _red.ListarTraficoAsync(id, ct).ConfigureAwait(false)).Select(t => new { id = t.Id, hora = t.Hora, descripcion = t.Descripcion, mensajeId = t.MensajeId }));

    /// <summary>Anota trafico.</summary>
    /// <param name="id">Sesion.</param>
    /// <param name="dto">Datos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Anotacion.</returns>
    [HttpPost("sesiones/{id:guid}/trafico")]
    public Task<IActionResult> AnotarTrafico(Guid id, [FromBody] TraficoEmergenciaDto dto, CancellationToken ct) => Ejecutar(async () =>
    {
        EntradaTrafico t = await _red.AnotarTraficoAsync(id, dto.Descripcion ?? string.Empty, dto.MensajeId, ct).ConfigureAwait(false);
        return new { id = t.Id, hora = t.Hora, descripcion = t.Descripcion, mensajeId = t.MensajeId };
    });

    /// <summary>Registro de comunicaciones (ICS-309) derivado de la sesion.</summary>
    /// <param name="id">Sesion.</param>
    /// <param name="idioma">Idioma.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Lineas.</returns>
    [HttpGet("sesiones/{id:guid}/registro-comunicaciones")]
    public Task<IActionResult> RegistroComunicaciones(Guid id, [FromQuery] string? idioma, CancellationToken ct) => Ejecutar(async () =>
        (await _red.GenerarRegistroComunicacionesAsync(id, string.IsNullOrWhiteSpace(idioma) ? "es" : idioma, ct).ConfigureAwait(false)).Select(l => new { hora = l.Hora, tipo = l.Tipo, descripcion = l.Descripcion, referencia = l.Referencia }).ToList());

    // ------------------------------------------------------------------ exportar e importar

    /// <summary>Exporta una sesion (mensajes y registro) en CSV, JSON o HTML imprimible.</summary>
    /// <param name="id">Sesion.</param>
    /// <param name="formato"><c>json</c>, <c>csv</c> (mensajes), <c>csv-red</c> (registro de la red) o <c>html</c>.</param>
    /// <param name="idioma">Idioma.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Fichero.</returns>
    [HttpGet("sesiones/{id:guid}/exportar")]
    public async Task<IActionResult> Exportar(Guid id, [FromQuery] string? formato, [FromQuery] string? idioma, CancellationToken ct)
    {
        SesionRed? sesion = await _red.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (sesion is null)
        {
            return Respuesta(404, "no_encontrado", "No encontrado");
        }

        PaqueteEmergencias paquete = new() { Sesion = sesion, Ejercicio = sesion.Ejercicio };
        paquete.CheckIns.AddRange(await _red.ListarCheckInsAsync(id, ct).ConfigureAwait(false));
        paquete.Trafico.AddRange(await _red.ListarTraficoAsync(id, ct).ConfigureAwait(false));
        IReadOnlyList<ResumenMensajeEmergencia> resumenes = await _mensajes.ListarAsync(new FiltroMensajesEmergencia { SesionId = id, Tomar = 500 }, ct).ConfigureAwait(false);
        Dictionary<string, DefinicionFormulario> definiciones = new();
        foreach (ResumenMensajeEmergencia r in resumenes)
        {
            MensajeEmergencia? m = await _mensajes.ObtenerAsync(r.Id, ct).ConfigureAwait(false);
            if (m is null || m.ContenidoIlegible)
            {
                continue;
            }

            paquete.Mensajes.Add(m);
            if (!definiciones.ContainsKey(m.FormularioCodigo) && await _formularios.ObtenerAsync(m.FormularioCodigo, ct).ConfigureAwait(false) is FormularioGuardado f)
            {
                definiciones[m.FormularioCodigo] = f.Definicion;
            }
        }

        string baseNombre = (sesion.Ejercicio ? "ejercicio-" : string.Empty) + Limpiar(sesion.Nombre) + "-" + sesion.Inicio.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        string i = string.IsNullOrWhiteSpace(idioma) ? "es" : idioma;
        return (formato ?? "json").ToLowerInvariant() switch
        {
            "csv" => File(ExportadorEmergencias.CsvMensajes(paquete), "text/csv", baseNombre + "-mensajes.csv"),
            "csv-red" => File(ExportadorEmergencias.CsvRegistroRed(paquete), "text/csv", baseNombre + "-red.csv"),
            "html" => File(ExportadorEmergencias.HtmlImprimible(paquete, definiciones, i), "text/html", baseNombre + ".html"),
            "json" => File(ExportadorEmergencias.Json(paquete), "application/json", baseNombre + ".json"),
            _ => Respuesta(400, "campos_invalidos", "Formato desconocido.", "formato")
        };
    }

    /// <summary>Importa un paquete JSON exportado por este sistema (maximo 5 MB; no duplica; si es invalido o esta danado no altera nada).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    [HttpPost("importar")]
    [SoloLocalEmergencias]
    [RequestSizeLimit(ImportadorPaquete.TamanoMaximoBytes + 1024)]
    public async Task<IActionResult> Importar(CancellationToken ct)
    {
        if (Request.ContentLength is long largo && largo > ImportadorPaquete.TamanoMaximoBytes)
        {
            return Respuesta(413, "paquete_demasiado_grande", "El paquete supera el tamano maximo.", ImportadorPaquete.TamanoMaximoBytes.ToString(CultureInfo.InvariantCulture));
        }

        using MemoryStream memoria = new();
        byte[] buffer = new byte[16 * 1024];
        int leidos;
        while ((leidos = await Request.Body.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await memoria.WriteAsync(buffer.AsMemory(0, leidos), ct).ConfigureAwait(false);
            if (memoria.Length > ImportadorPaquete.TamanoMaximoBytes)
            {
                return Respuesta(413, "paquete_demasiado_grande", "El paquete supera el tamano maximo.", ImportadorPaquete.TamanoMaximoBytes.ToString(CultureInfo.InvariantCulture));
            }
        }

        try
        {
            ResultadoImportacion r = await _importador.ImportarAsync(memoria.ToArray(), ct).ConfigureAwait(false);
            return Ok(new { mensajesNuevos = r.MensajesNuevos, mensajesDuplicados = r.MensajesDuplicados, sesiones = r.Sesiones, checkIns = r.CheckIns, trafico = r.Trafico });
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    // ------------------------------------------------------------------ dispositivos y acceso

    /// <summary>Lista los dispositivos autorizados (nunca devuelve PIN ni huellas).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivos.</returns>
    [HttpGet("dispositivos")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> ListarDispositivos(CancellationToken ct)
        => Ok((await _pin.ListarAsync(ct).ConfigureAwait(false)).Select(d => new { id = d.Id, nombre = d.Nombre, caduca = d.Caduca, revocado = d.Revocado, creado = d.Creado }));

    /// <summary>Crea un dispositivo y devuelve su PIN UNA sola vez (despues solo existe su huella con sal).</summary>
    /// <param name="dto">Datos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivo y PIN.</returns>
    [HttpPost("dispositivos")]
    [SoloLocalEmergencias]
    public Task<IActionResult> CrearDispositivo([FromBody] CrearDispositivoDto dto, CancellationToken ct) => Ejecutar(async () =>
    {
        (DispositivoAutorizado d, string pin) = await _pin.CrearAsync(dto.Nombre ?? string.Empty, dto.Digitos ?? 6, ct).ConfigureAwait(false);
        return new { id = d.Id, nombre = d.Nombre, caduca = d.Caduca, pin };
    });

    /// <summary>Revoca un dispositivo.</summary>
    /// <param name="id">Dispositivo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpPost("dispositivos/{id:guid}/revocar")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> RevocarDispositivo(Guid id, CancellationToken ct)
        => await _pin.RevocarAsync(id, ct).ConfigureAwait(false) ? NoContent() : Respuesta(404, "no_encontrado", "No encontrado");

    /// <summary>Entra con un PIN desde otro dispositivo de la red local: si es correcto, entrega la sesion en una cookie HttpOnly.</summary>
    /// <param name="dto">PIN.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204, 401 o 429.</returns>
    [HttpPost("acceso/entrar")]
    public async Task<IActionResult> Entrar([FromBody] EntrarPinDto dto, CancellationToken ct)
    {
        if (!_configuracion.Actual.AccesoRedLocalActivo)
        {
            return Respuesta(403, "acceso_red_desactivado", "Acceso desde la red desactivado");
        }

        string origen = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "local";
        bool sinCifrar = !Request.IsHttps && !AccesoEmergenciasMiddleware.EsLocal(HttpContext);
        if (sinCifrar)
        {
            // M11: el PIN y la cookie viajan en claro por la red local.
            Response.Headers["X-Aviso-Sin-Cifrar"] = "El PIN viaja sin cifrar por la red local; usa HTTPS si es posible.";
            if (_configuracion.Actual.ExigirHttpsParaPin)
            {
                return Respuesta(403, "https_requerido", "El acceso por PIN exige HTTPS");
            }

            _logger.LogWarning("Acceso por PIN desde la red sin cifrar (HTTP).");
        }

        ResultadoAccesoPin r = await _pin.ValidarAsync(dto.Pin ?? string.Empty, origen, ct).ConfigureAwait(false);
        if (r.Estado == EstadoAccesoPin.Bloqueado)
        {
            Response.Headers.RetryAfter = r.EsperarSegundos.ToString(CultureInfo.InvariantCulture);
            _logger.LogWarning("Origen bloqueado por intentos de PIN fallidos.");
            return Respuesta(429, "demasiados_intentos", "Espere antes de volver a intentarlo", r.EsperarSegundos.ToString(CultureInfo.InvariantCulture));
        }

        if (r.Estado != EstadoAccesoPin.Correcto || r.DispositivoId is null)
        {
            return Respuesta(401, "pin_invalido", "PIN no valido o caducado");
        }

        string token = await _pin.EmitirTokenAsync(r.DispositivoId.Value, ct, origen).ConfigureAwait(false);
        Response.Cookies.Append(AccesoEmergenciasMiddleware.NombreCookie, token, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = Request.IsHttps, Path = "/", IsEssential = true });
        return NoContent();
    }

    // ------------------------------------------------------------------ retencion y claves

    /// <summary>Recuento de lo que se borraria con un criterio.</summary>
    /// <param name="ejercicio">Ejercicio.</param>
    /// <param name="antes">Antes de esta fecha.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Recuento.</returns>
    [HttpGet("retencion/recuento")]
    [SoloLocalEmergencias]
    public async Task<IActionResult> RecuentoPurga([FromQuery] bool? ejercicio, [FromQuery] DateTimeOffset? antes, CancellationToken ct)
    {
        RecuentoPurga r = await _retencion.ContarAsync(new CriterioPurga { Ejercicio = ejercicio, Antes = antes }, ct).ConfigureAwait(false);
        return Ok(new { mensajes = r.Mensajes, sesiones = r.Sesiones, checkIns = r.CheckIns, trafico = r.Trafico, total = r.Total });
    }

    /// <summary>Purga con confirmacion del recuento (nunca borra pendientes ni sesiones abiertas).</summary>
    /// <param name="dto">Criterio y total confirmado.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Recuento borrado.</returns>
    [HttpPost("retencion/purgar")]
    [SoloLocalEmergencias]
    public Task<IActionResult> Purgar([FromBody] PurgarDto dto, CancellationToken ct) => Ejecutar(async () =>
    {
        RecuentoPurga r = await _retencion.PurgarAsync(new CriterioPurga { Ejercicio = dto.Ejercicio, Antes = dto.Antes }, dto.TotalConfirmado, ct).ConfigureAwait(false);
        return new { mensajes = r.Mensajes, sesiones = r.Sesiones, checkIns = r.CheckIns, trafico = r.Trafico, total = r.Total };
    });

    /// <summary>Exporta la clave de cifrado local con una frase de paso (se guarda fuera del equipo).</summary>
    /// <param name="dto">Frase.</param>
    /// <returns>Fichero de la clave.</returns>
    [HttpPost("clave/exportar")]
    [SoloLocalEmergencias]
    public IActionResult ExportarClave([FromBody] ClaveEmergenciaDto dto)
    {
        try
        {
            return File(_protector.ExportarClave(dto.Frase ?? string.Empty), "application/octet-stream", "clave-radioaficionado.clave");
        }
        catch (ArgumentException)
        {
            return Respuesta(400, "frase_invalida", "La frase de paso necesita al menos 8 caracteres.");
        }
    }

    /// <summary>Importa una copia de la clave de cifrado local.</summary>
    /// <param name="dto">Frase y copia en base64.</param>
    /// <returns>204 o 400.</returns>
    [HttpPost("clave/importar")]
    [SoloLocalEmergencias]
    public IActionResult ImportarClave([FromBody] ClaveEmergenciaDto dto)
    {
        byte[] copia;
        try
        {
            copia = Convert.FromBase64String(dto.CopiaBase64 ?? string.Empty);
        }
        catch (FormatException)
        {
            return Respuesta(400, "copia_invalida", "La copia no es valida.");
        }

        return _protector.ImportarClave(copia, dto.Frase ?? string.Empty) ? NoContent() : Respuesta(400, "frase_incorrecta", "La frase es incorrecta o la copia esta danada.");
    }

    private async Task<IActionResult> Ejecutar(Func<Task<object>> accion)
    {
        try
        {
            return Ok(await accion().ConfigureAwait(false));
        }
        catch (ErrorEmergenciasException ex)
        {
            return Error(ex);
        }
    }

    private static string Limpiar(string texto)
    {
        char[] c = texto.Select(x => char.IsAsciiLetterOrDigit(x) ? x : '_').Take(40).ToArray();
        return c.Length == 0 ? "red" : new string(c);
    }
}
