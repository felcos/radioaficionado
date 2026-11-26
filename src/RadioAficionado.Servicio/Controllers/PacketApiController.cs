using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Servicio.Packet;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo de activar la transmision: el usuario confirma el aviso legal de su region.</summary>
/// <param name="Region">Region cuyo aviso confirma (<c>Region1</c>, <c>Region2</c> o <c>Region3</c>).</param>
/// <param name="AceptoAviso">Debe ser true: la confirmacion expresa.</param>
public sealed record ActivarTransmisionDto(string? Region, bool AceptoAviso);

/// <summary>Cuerpo de enviar un mensaje APRS.</summary>
/// <param name="Destinatario">Destinatario (indicativo con variante o nombre libre).</param>
/// <param name="Texto">Texto del mensaje.</param>
public sealed record EnviarMensajeDto(string? Destinatario, string? Texto);

/// <summary>Cuerpo del codigo de acceso de APRS-IS (solo escritura: nunca se devuelve).</summary>
/// <param name="Passcode">Codigo numerico.</param>
public sealed record CredencialesAprsDto(string? Passcode);

/// <summary>Cuerpo de transmitir un objeto APRS (refugio, punto de reunion, incidencia).</summary>
/// <param name="Nombre">Nombre de 1 a 9 caracteres.</param>
/// <param name="Vivo">True para crear o actualizar; false para eliminar.</param>
/// <param name="Latitud">Latitud.</param>
/// <param name="Longitud">Longitud.</param>
/// <param name="Simbolo">Simbolo.</param>
/// <param name="Tabla">Tabla.</param>
/// <param name="Comentario">Comentario.</param>
public sealed record TransmitirObjetoDto(string? Nombre, bool Vivo, double Latitud, double Longitud, string? Simbolo, string? Tabla, string? Comentario);

/// <summary>Cuerpo de reproducir una captura.</summary>
/// <param name="Texto">Contenido de la captura (una trama por linea).</param>
/// <param name="Velocidad">Factor de velocidad (1 = tiempo real).</param>
public sealed record ReproducirCapturaDto(string? Texto, double? Velocidad);

/// <summary>Cuerpo de transmitir un estado.</summary>
/// <param name="Texto">Texto de estado.</param>
public sealed record TransmitirEstadoDto(string? Texto);

/// <summary>
/// API local de Packet y APRS por radio: conexion con el TNC, estaciones por radio y por Internet, monitor, mensajes con confirmacion, baliza,
/// transmision con aviso legal, digipeater, iGate y Direwolf. La transmision y el resto de acciones sensibles NO se pueden activar con la
/// configuracion: tienen su propio paso expreso.
/// </summary>
/// <remarks>
/// Contrato de errores: 400 configuracion invalida (campo y motivo), 403 no autorizado o transmision no permitida (motivo y como habilitarla),
/// 404 no encontrado, 409 reserva u operacion en curso, 429 limite por minuto, 502 el servidor APRS-IS rechazo las credenciales,
/// 503 TNC sin conexion o Direwolf caido (causa y accion recomendada), 500 error interno generico.
/// </remarks>
[Route("api/packet")]
[ApiController]
[RequierePanelRig]
public sealed class PacketApiController : ControllerBase
{
    private const int MaximoCuerpoCaptura = 1_048_576;

    private readonly ServicioPacket _servicio;
    private readonly ConcentradorAprs _concentrador;
    private readonly GestorMensajesAprs _mensajes;
    private readonly ServicioBaliza _baliza;
    private readonly IControladorTransmision _controlador;
    private readonly IEmisorAprs _emisor;
    private readonly IRegistroTramas _registro;
    private readonly ILogger<PacketApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="servicio">Orquestador.</param>
    /// <param name="concentrador">Concentrador de estaciones.</param>
    /// <param name="mensajes">Gestor de mensajes.</param>
    /// <param name="baliza">Baliza.</param>
    /// <param name="controlador">Controlador de transmision.</param>
    /// <param name="emisor">Emisor por radio.</param>
    /// <param name="registro">Registro de tramas.</param>
    /// <param name="logger">Registro.</param>
    public PacketApiController(
        ServicioPacket servicio,
        ConcentradorAprs concentrador,
        GestorMensajesAprs mensajes,
        ServicioBaliza baliza,
        IControladorTransmision controlador,
        IEmisorAprs emisor,
        IRegistroTramas registro,
        ILogger<PacketApiController> logger)
    {
        _servicio = servicio;
        _concentrador = concentrador;
        _mensajes = mensajes;
        _baliza = baliza;
        _controlador = controlador;
        _emisor = emisor;
        _registro = registro;
        _logger = logger;
    }

    private ObjectResult Error(int codigo, string codigoMensaje, string? detalle = null)
    {
        return StatusCode(codigo, new { mensaje = detalle ?? codigoMensaje, codigoMensaje });
    }

    private ObjectResult DesdeResultado(ResultadoTransmision r)
    {
        return r.Transmitida
            ? StatusCode(200, new { transmitida = true })
            : StatusCode(r.CodigoHttp, new { mensaje = r.Detalle ?? r.Motivo.ToString(), codigoMensaje = r.Motivo.ToString(), propietario = r.Propietario });
    }

    /// <summary>Estado completo: enlace, transmision, baliza, digipeater, iGate, Direwolf, frecuencia y mensajes.</summary>
    /// <returns>Estado.</returns>
    [HttpGet("estado")]
    public async Task<IActionResult> Estado()
    {
        return Ok(await _servicio.EstadoAsync().ConfigureAwait(false));
    }

    /// <summary>Configuracion vigente (sin secretos: el codigo de APRS-IS vive en el almacen cifrado).</summary>
    /// <returns>Configuracion.</returns>
    [HttpGet("configuracion")]
    public IActionResult Configuracion()
    {
        return Ok(_servicio.Configuracion);
    }

    /// <summary>Guarda la configuracion. No activa la transmision, el iGate ni acepta el aviso legal: eso lo hacen sus propios pasos.</summary>
    /// <param name="nueva">Configuracion nueva.</param>
    /// <returns>200 con la configuracion guardada o 400 con el campo y el motivo.</returns>
    [HttpPut("configuracion")]
    public IActionResult GuardarConfiguracion([FromBody] ConfiguracionPacket nueva)
    {
        if (nueva is null)
        {
            return Error(400, "cuerpo_invalido");
        }

        IReadOnlyList<ProblemaConfiguracion> problemas = _servicio.GuardarConfiguracion(nueva);
        if (problemas.Count > 0)
        {
            return StatusCode(400, new { mensaje = "configuracion_invalida", codigoMensaje = "configuracion_invalida", problemas = problemas.Select(p => new { campo = p.Campo, motivo = p.Motivo }) });
        }

        return Ok(_servicio.Configuracion);
    }

    /// <summary>Conecta con el TNC.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado del enlace tras el primer intento.</returns>
    [HttpPost("tnc/conectar")]
    public async Task<IActionResult> ConectarTnc(CancellationToken ct)
    {
        bool conectado = await _servicio.ConectarTncAsync(ct).ConfigureAwait(false);
        object estado = await _servicio.EstadoAsync().ConfigureAwait(false);
        return Ok(new { conectado, estado });
    }

    /// <summary>Desconecta del TNC y detiene los reintentos.</summary>
    /// <returns>200.</returns>
    [HttpPost("tnc/desconectar")]
    public async Task<IActionResult> DesconectarTnc()
    {
        await _servicio.DesconectarTncAsync().ConfigureAwait(false);
        return Ok(new { desconectado = true });
    }

    /// <summary>Prueba la conexion con el TNC: hay conexion, llegan tramas y, si no, que corregir.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200 con el diagnostico (conectado o no), o 503 si no hay conexion.</returns>
    [HttpPost("tnc/probar")]
    public async Task<IActionResult> ProbarTnc(CancellationToken ct)
    {
        ResultadoProbarTnc r = await _servicio.ProbarTncAsync(ct).ConfigureAwait(false);
        object cuerpo = new
        {
            conectado = r.Conectado,
            estado = r.Estado.ToString(),
            causa = r.Causa.ToString(),
            accion = r.Accion,
            detalle = r.Detalle,
            tramasUltimoMinuto = r.TramasUltimosSesentaSegundos,
            puertosAgw = r.PuertosAgw
        };
        return r.Conectado ? Ok(cuerpo) : StatusCode(503, cuerpo);
    }

    /// <summary>Frecuencias de APRS por region.</summary>
    /// <returns>Presets.</returns>
    [HttpGet("presets")]
    public IActionResult Presets()
    {
        return Ok(PresetsFrecuenciaAprs.Todos.Select(p => new { nombre = p.Nombre, region = p.Region.ToString(), frecuenciaHz = p.FrecuenciaHz, nota = p.Nota }));
    }

    /// <summary>Estaciones oidas por radio y por Internet, unificadas.</summary>
    /// <param name="fuente"><c>todas</c> (por defecto), <c>radio</c> o <c>internet</c>.</param>
    /// <returns>Estaciones.</returns>
    [HttpGet("estaciones")]
    public IActionResult Estaciones([FromQuery] string? fuente)
    {
        FiltroFuenteAprs filtro = (fuente ?? "todas").ToLowerInvariant() switch
        {
            "radio" => FiltroFuenteAprs.SoloRadio,
            "internet" => FiltroFuenteAprs.SoloInternet,
            _ => FiltroFuenteAprs.Todas
        };
        return Ok(_concentrador.Estaciones(filtro).Take(2000).Select(ProyeccionesPacket.Estacion));
    }

    /// <summary>Objetos y elementos vistos en el aire.</summary>
    /// <returns>Objetos.</returns>
    [HttpGet("objetos")]
    public IActionResult Objetos()
    {
        return Ok(_concentrador.Objetos().Select(o => new
        {
            nombre = o.Nombre,
            emisor = o.Emisor,
            latitud = o.Coordenadas.Latitud,
            longitud = o.Coordenadas.Longitud,
            vivo = o.Vivo,
            comentario = o.Comentario,
            ultimaUtc = o.UltimaVezUtc,
            porRadio = o.PorRadio
        }));
    }

    /// <summary>Vacia la lista de estaciones.</summary>
    /// <returns>200.</returns>
    [HttpDelete("estaciones")]
    public IActionResult LimpiarEstaciones()
    {
        _concentrador.Limpiar();
        return Ok(new { limpiado = true });
    }

    /// <summary>Ultimas tramas del monitor (recibidas y transmitidas).</summary>
    /// <param name="max">Maximo de tramas (1 a 1000).</param>
    /// <param name="sentido"><c>RX</c>, <c>TX</c> o vacio para todas.</param>
    /// <param name="texto">Texto que debe contener la trama (filtro).</param>
    /// <returns>Tramas, de la mas reciente a la mas antigua.</returns>
    [HttpGet("monitor")]
    public IActionResult Monitor([FromQuery] int max = 200, [FromQuery] string? sentido = null, [FromQuery] string? texto = null)
    {
        IEnumerable<RegistroTrama> tramas = _registro.Recientes(Math.Clamp(max, 1, 1000));
        if (string.Equals(sentido, "RX", StringComparison.OrdinalIgnoreCase))
        {
            tramas = tramas.Where(t => t.Sentido == SentidoTrama.Recibida);
        }
        else if (string.Equals(sentido, "TX", StringComparison.OrdinalIgnoreCase))
        {
            tramas = tramas.Where(t => t.Sentido == SentidoTrama.Transmitida);
        }

        if (!string.IsNullOrWhiteSpace(texto))
        {
            string buscado = texto.Trim();
            tramas = tramas.Where(t => t.Texto.Contains(buscado, StringComparison.OrdinalIgnoreCase));
        }

        return Ok(tramas.Select(ProyeccionesPacket.Trama));
    }

    /// <summary>Exporta el registro rotativo de tramas (todos los ficheros, del mas antiguo al mas reciente) como texto.</summary>
    /// <returns>Fichero de texto.</returns>
    [HttpGet("registro/exportar")]
    public IActionResult ExportarRegistro()
    {
        StringBuilder sb = new();
        foreach (string ruta in _registro.Ficheros().Reverse())
        {
            try
            {
                sb.Append(System.IO.File.ReadAllText(ruta, Encoding.UTF8));
            }
            catch (IOException)
            {
                // Un fichero en rotacion puede estar ocupado un instante: se omite.
            }
        }

        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/plain; charset=utf-8", "tramas-aprs.log");
    }

    /// <summary>Bandeja de mensajes: salientes y entrantes.</summary>
    /// <returns>Mensajes.</returns>
    [HttpGet("mensajes")]
    public IActionResult Mensajes()
    {
        return Ok(new
        {
            salientes = _mensajes.Salientes().Select(ProyeccionesPacket.Saliente),
            entrantes = _mensajes.Entrantes().Select(ProyeccionesPacket.Entrante),
            sinLeer = _mensajes.SinLeer()
        });
    }

    /// <summary>Envia un mensaje APRS con numero de seguimiento, confirmacion y reintentos.</summary>
    /// <param name="cuerpo">Destinatario y texto.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200 con el mensaje; 400 si no es valido; 403 si la transmision no esta permitida (el mensaje queda "no transmitido" con el motivo).</returns>
    [HttpPost("mensajes")]
    public async Task<IActionResult> EnviarMensaje([FromBody] EnviarMensajeDto cuerpo, CancellationToken ct)
    {
        if (cuerpo is null)
        {
            return Error(400, "cuerpo_invalido");
        }

        ResultadoEnvioMensaje r = await _mensajes.EnviarAsync(cuerpo.Destinatario ?? string.Empty, cuerpo.Texto ?? string.Empty, ct).ConfigureAwait(false);
        if (r.Error is not null)
        {
            return Error(400, r.Error);
        }

        if (r.Transmision is { Transmitida: false } denegada)
        {
            return StatusCode(denegada.CodigoHttp, new { mensaje = denegada.Detalle ?? denegada.Motivo.ToString(), codigoMensaje = denegada.Motivo.ToString(), propietario = denegada.Propietario, enviado = ProyeccionesPacket.Saliente(r.Mensaje!) });
        }

        return Ok(ProyeccionesPacket.Saliente(r.Mensaje!));
    }

    /// <summary>Reintenta a mano un mensaje sin confirmar o sin transmitir.</summary>
    /// <param name="id">Identificador del mensaje.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El mensaje o 404.</returns>
    [HttpPost("mensajes/{id}/reintentar")]
    public async Task<IActionResult> ReintentarMensaje(string id, CancellationToken ct)
    {
        ResultadoEnvioMensaje? r = await _mensajes.ReintentarAsync(id, ct).ConfigureAwait(false);
        if (r?.Mensaje is null)
        {
            return Error(404, "no_encontrado");
        }

        if (r.Transmision is { Transmitida: false } denegada)
        {
            return StatusCode(denegada.CodigoHttp, new { mensaje = denegada.Detalle ?? denegada.Motivo.ToString(), codigoMensaje = denegada.Motivo.ToString(), enviado = ProyeccionesPacket.Saliente(r.Mensaje) });
        }

        return Ok(ProyeccionesPacket.Saliente(r.Mensaje));
    }

    /// <summary>Cancela un mensaje que se esta enviando.</summary>
    /// <param name="id">Identificador del mensaje.</param>
    /// <returns>200 o 404.</returns>
    [HttpPost("mensajes/{id}/cancelar")]
    public IActionResult CancelarMensaje(string id)
    {
        return _mensajes.Cancelar(id) ? Ok(new { cancelado = true }) : Error(404, "no_encontrado");
    }

    /// <summary>Marca como leidos los mensajes entrantes.</summary>
    /// <returns>200.</returns>
    [HttpPost("mensajes/leidos")]
    public IActionResult MarcarLeidos()
    {
        _mensajes.MarcarLeidos();
        return Ok(new { leidos = true });
    }

    /// <summary>Texto del aviso legal de la region efectiva (la pantalla muestra el texto traducido; esto da la region que se confirma).</summary>
    /// <returns>Region y fecha de la ultima aceptacion.</returns>
    [HttpGet("transmision/aviso")]
    public IActionResult Aviso()
    {
        return Ok(new { region = _servicio.RegionEfectiva().ToString(), aceptadoRegion = _servicio.Configuracion.Transmision.AvisoLegalRegion, aceptadoFecha = _servicio.Configuracion.Transmision.AvisoLegalFecha });
    }

    /// <summary>Activa la transmision tras confirmar el aviso legal de la region. Sin la confirmacion expresa no se activa.</summary>
    /// <param name="cuerpo">Region y confirmacion.</param>
    /// <returns>200, 400 si falta la confirmacion o la region no coincide, 403 si falta el indicativo.</returns>
    [HttpPost("transmision/activar")]
    public IActionResult ActivarTransmision([FromBody] ActivarTransmisionDto cuerpo)
    {
        if (cuerpo is null || !cuerpo.AceptoAviso)
        {
            return Error(400, "falta_aviso_legal", "Hay que confirmar el aviso legal para activar la transmision.");
        }

        (string codigo, int http) = _servicio.ActivarTransmision(cuerpo.Region ?? string.Empty);
        return http == 200 ? Ok(new { activada = true }) : Error(http, codigo);
    }

    /// <summary>Desactiva la transmision: la app solo escucha.</summary>
    /// <returns>200.</returns>
    [HttpPost("transmision/desactivar")]
    public IActionResult DesactivarTransmision()
    {
        _servicio.DesactivarTransmision();
        return Ok(new { activada = false });
    }

    /// <summary>Activa o desactiva la baliza. Exige la transmision activada para emitir.</summary>
    /// <param name="activa">True para activar.</param>
    /// <returns>200 con el estado de la baliza.</returns>
    [HttpPost("baliza/{activa:bool}")]
    public IActionResult EstablecerBaliza(bool activa)
    {
        ConfiguracionPacket copia = _servicio.Configuracion;
        ConfiguracionPacket nueva = System.Text.Json.JsonSerializer.Deserialize<ConfiguracionPacket>(System.Text.Json.JsonSerializer.Serialize(copia)) ?? new ConfiguracionPacket();
        nueva.Baliza.Activa = activa;
        IReadOnlyList<ProblemaConfiguracion> problemas = _servicio.GuardarConfiguracion(nueva);
        if (problemas.Count > 0)
        {
            return StatusCode(400, new { mensaje = "configuracion_invalida", codigoMensaje = "configuracion_invalida", problemas = problemas.Select(p => new { campo = p.Campo, motivo = p.Motivo }) });
        }

        TimeSpan intervalo = ServicioBaliza.IntervaloEfectivo(_servicio.Configuracion.Baliza, out bool minimo);
        return Ok(new { activa, intervaloEfectivoMinutos = intervalo.TotalMinutes, seAplicoMinimo = minimo });
    }

    /// <summary>Emite una baliza ahora. Respeta el intervalo minimo y la transmision activada.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200 si se emitio; 403 o 409 si no.</returns>
    [HttpPost("baliza/emitir")]
    public async Task<IActionResult> EmitirBaliza(CancellationToken ct)
    {
        ResultadoBaliza r = await _baliza.EmitirAhoraAsync(ct).ConfigureAwait(false);
        return r switch
        {
            ResultadoBaliza.Emitida => Ok(new { emitida = true }),
            ResultadoBaliza.AunNoToca => Error(409, "espera_intervalo_minimo", "Aun no ha pasado el intervalo minimo desde la ultima baliza."),
            ResultadoBaliza.SinPosicion => Error(400, "sin_posicion", "No hay posicion: configura el localizador o la ubicacion de la estacion, o una posicion fija en la baliza."),
            ResultadoBaliza.NoActiva => Error(409, "baliza_no_activa"),
            ResultadoBaliza.Pausada or ResultadoBaliza.Denegada => DesdeResultado(DenegacionDeBaliza()),
            _ => Error(500, "error_interno")
        };
    }

    private ResultadoTransmision DenegacionDeBaliza()
    {
        ResultadoTransmision permiso = _controlador.Comprobar(OrigenTransmision.Baliza);
        if (!permiso.Transmitida)
        {
            return permiso;
        }

        return _baliza.UltimaDenegacion ?? new ResultadoTransmision(false, MotivoDenegacionTransmision.Error, "No se pudo emitir la baliza.");
    }

    /// <summary>Transmite un objeto (refugio, punto de reunion, incidencia).</summary>
    /// <param name="cuerpo">Datos del objeto.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la transmision.</returns>
    [HttpPost("objetos")]
    public async Task<IActionResult> TransmitirObjeto([FromBody] TransmitirObjetoDto cuerpo, CancellationToken ct)
    {
        if (cuerpo is null || string.IsNullOrWhiteSpace(cuerpo.Nombre) || cuerpo.Nombre.Trim().Length > 9 || Math.Abs(cuerpo.Latitud) > 90 || Math.Abs(cuerpo.Longitud) > 180)
        {
            return Error(400, "objeto_invalido");
        }

        char simbolo = string.IsNullOrEmpty(cuerpo.Simbolo) ? 'n' : cuerpo.Simbolo[0];
        char tabla = cuerpo.Tabla is "\\" ? '\\' : '/';
        string info = ConstructorPaquetesAprs.Objeto(cuerpo.Nombre.Trim(), cuerpo.Vivo, DateTime.UtcNow, new Coordenadas(cuerpo.Latitud, cuerpo.Longitud), simbolo, tabla, cuerpo.Comentario);
        return DesdeResultado(await _emisor.EnviarAsync(info, OrigenTransmision.Manual, "objeto " + cuerpo.Nombre.Trim(), ct: ct).ConfigureAwait(false));
    }

    /// <summary>Transmite un informe de estado.</summary>
    /// <param name="cuerpo">Texto.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la transmision.</returns>
    [HttpPost("estado-texto")]
    public async Task<IActionResult> TransmitirEstado([FromBody] TransmitirEstadoDto cuerpo, CancellationToken ct)
    {
        if (cuerpo is null || string.IsNullOrWhiteSpace(cuerpo.Texto))
        {
            return Error(400, "texto_vacio");
        }

        return DesdeResultado(await _emisor.EnviarAsync(ConstructorPaquetesAprs.Estado(cuerpo.Texto), OrigenTransmision.Manual, "estado manual", ct: ct).ConfigureAwait(false));
    }

    /// <summary>Guarda cifrado el codigo de acceso de APRS-IS. El codigo nunca se devuelve ni se registra.</summary>
    /// <param name="cuerpo">Codigo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200 o 400.</returns>
    [HttpPut("igate/credenciales")]
    public async Task<IActionResult> GuardarCredenciales([FromBody] CredencialesAprsDto cuerpo, CancellationToken ct)
    {
        bool guardado = cuerpo is not null && await _servicio.GuardarCredencialesAsync(cuerpo.Passcode ?? string.Empty, ct).ConfigureAwait(false);
        return guardado ? Ok(new { guardado = true }) : Error(400, "credenciales_invalidas", "Falta el indicativo o el codigo no es un numero valido.");
    }

    /// <summary>Borra el codigo de acceso guardado.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200.</returns>
    [HttpDelete("igate/credenciales")]
    public async Task<IActionResult> EliminarCredenciales(CancellationToken ct)
    {
        bool borrado = await _servicio.EliminarCredencialesAsync(ct).ConfigureAwait(false);
        return Ok(new { borrado });
    }

    /// <summary>Activa el iGate: solo queda activo si hay Internet y el servidor acepta las credenciales.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200, 400 sin credenciales, 403 sin indicativo, 502 credenciales rechazadas, 503 sin Internet.</returns>
    [HttpPost("igate/activar")]
    public async Task<IActionResult> ActivarIgate(CancellationToken ct)
    {
        ResultadoActivarIgate r = await _servicio.ActivarIgateAsync(ct).ConfigureAwait(false);
        return r.Activado ? Ok(new { activo = true }) : Error(r.CodigoHttp, r.Codigo);
    }

    /// <summary>Desactiva el iGate.</summary>
    /// <returns>200.</returns>
    [HttpPost("igate/desactivar")]
    public async Task<IActionResult> DesactivarIgate()
    {
        await _servicio.DesactivarIgateAsync().ConfigureAwait(false);
        return Ok(new { activo = false });
    }

    /// <summary>Activa o desactiva el digipeater. Solo emite con la transmision activada.</summary>
    /// <param name="activo">True para activar.</param>
    /// <returns>200 o 400.</returns>
    [HttpPost("digipeater/{activo:bool}")]
    public IActionResult EstablecerDigipeater(bool activo)
    {
        ConfiguracionPacket nueva = System.Text.Json.JsonSerializer.Deserialize<ConfiguracionPacket>(System.Text.Json.JsonSerializer.Serialize(_servicio.Configuracion)) ?? new ConfiguracionPacket();
        nueva.Digipeater.Activo = activo;
        IReadOnlyList<ProblemaConfiguracion> problemas = _servicio.GuardarConfiguracion(nueva);
        if (problemas.Count > 0)
        {
            return StatusCode(400, new { mensaje = "configuracion_invalida", codigoMensaje = "configuracion_invalida", problemas = problemas.Select(p => new { campo = p.Campo, motivo = p.Motivo }) });
        }

        return Ok(new { activo });
    }

    /// <summary>Inicia Direwolf como proceso externo.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200, 400 si la ruta no es valida o 503 si no arranca.</returns>
    [HttpPost("direwolf/iniciar")]
    public async Task<IActionResult> IniciarDirewolf(CancellationToken ct)
    {
        ResultadoProcesoTnc r = await _servicio.IniciarDirewolfAsync(ct).ConfigureAwait(false);
        return r.Estado switch
        {
            EstadoProcesoTnc.EnMarcha => Ok(new { estado = r.Estado.ToString(), codigo = r.Codigo }),
            EstadoProcesoTnc.RutaInvalida => Error(400, r.Codigo),
            _ => Error(503, r.Codigo, r.Detalle)
        };
    }

    /// <summary>Detiene Direwolf.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>200.</returns>
    [HttpPost("direwolf/detener")]
    public async Task<IActionResult> DetenerDirewolf(CancellationToken ct)
    {
        await _servicio.DetenerDirewolfAsync(ct).ConfigureAwait(false);
        return Ok(new { detenido = true });
    }

    /// <summary>Reproduce una captura de tramas como si llegaran por radio (sin radio ni TNC; no transmite nada).</summary>
    /// <param name="cuerpo">Contenido de la captura y velocidad.</param>
    /// <returns>200 con el recuento, 400 si esta vacia o es demasiado grande, 409 si ya hay una reproduccion.</returns>
    [HttpPost("captura/reproducir")]
    public async Task<IActionResult> ReproducirCaptura([FromBody] ReproducirCapturaDto cuerpo)
    {
        if (cuerpo is null || string.IsNullOrWhiteSpace(cuerpo.Texto))
        {
            return Error(400, "captura_vacia");
        }

        if (cuerpo.Texto.Length > MaximoCuerpoCaptura)
        {
            return Error(400, "captura_demasiado_grande");
        }

        (bool iniciada, CapturaTramas captura) = await _servicio.ReproducirCapturaAsync(cuerpo.Texto.Split('\n'), cuerpo.Velocidad ?? 1.0).ConfigureAwait(false);
        if (!iniciada)
        {
            return Error(409, "reproduccion_en_curso");
        }

        if (captura.Lineas.Count == 0)
        {
            return Error(400, "captura_sin_tramas_validas", $"{captura.Invalidas} lineas invalidas.");
        }

        return Ok(new { total = captura.Lineas.Count, invalidas = captura.Invalidas });
    }

    /// <summary>Estado de la reproduccion de la captura.</summary>
    /// <returns>Estado.</returns>
    [HttpGet("captura")]
    public IActionResult EstadoCaptura()
    {
        return Ok(_servicio.Captura);
    }

    /// <summary>Detiene la reproduccion de la captura.</summary>
    /// <returns>200.</returns>
    [HttpPost("captura/detener")]
    public IActionResult DetenerCaptura()
    {
        _servicio.DetenerCaptura();
        return Ok(new { detenida = true });
    }
}
