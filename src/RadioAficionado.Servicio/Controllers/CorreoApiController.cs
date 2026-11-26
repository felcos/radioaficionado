using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using RadioAficionado.Aplicacion.Correo;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Infraestructura.Correo;
using RadioAficionado.Infraestructura.Seguridad;
using RadioAficionado.Servicio.Correo;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Exige que la peticion venga del propio equipo (conexion de loopback, sin cabeceras de reenvio) y de la pagina del panel (cabecera <c>X-Panel-Rig</c>).
/// El buzon y las credenciales de Winlink no se ofrecen a la red local, ni siquiera con el acceso por PIN del modo emergencia activo: ese acceso usa una lista
/// cerrada de rutas que no incluye el correo.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class SoloLocalCorreoAttribute : ActionFilterAttribute
{
    /// <summary>True (por defecto) para exigir tambien la cabecera del panel; las paginas HTML la desactivan porque el navegador no la envia al navegar.</summary>
    public bool ExigirCabeceraPanel { get; set; } = true;

    /// <inheritdoc />
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        HttpRequest peticion = context.HttpContext.Request;
        System.Net.IPAddress? origen = context.HttpContext.Connection.RemoteIpAddress;
        bool esLocal = origen is null || System.Net.IPAddress.IsLoopback(origen);
        bool reenviada = peticion.Headers.ContainsKey("X-Forwarded-For") || peticion.Headers.ContainsKey("Forwarded") || peticion.Headers.ContainsKey("X-Real-IP");
        if (!esLocal || reenviada)
        {
            context.Result = new ObjectResult(new { mensaje = "Solo acceso local.", codigoMensaje = "solo_local" }) { StatusCode = StatusCodes.Status403Forbidden };
            return;
        }

        if (ExigirCabeceraPanel && peticion.Headers[RequierePanelRigAttribute.NombreCabecera] != "1")
        {
            context.Result = new ObjectResult(new { mensaje = "No autorizado.", codigoMensaje = "no_autorizado" }) { StatusCode = StatusCodes.Status403Forbidden };
        }
    }
}

/// <summary>Adjunto en una peticion (contenido en base64).</summary>
/// <param name="Nombre">Nombre del fichero.</param>
/// <param name="ContenidoBase64">Contenido en base64.</param>
public sealed record AdjuntoCorreoDto(string? Nombre, string? ContenidoBase64);

/// <summary>Mensaje en una peticion.</summary>
/// <param name="Id">Identificador (nulo si es nuevo).</param>
/// <param name="Destinos">Destinatarios.</param>
/// <param name="Copia">En copia.</param>
/// <param name="Asunto">Asunto.</param>
/// <param name="Cuerpo">Cuerpo.</param>
/// <param name="Adjuntos">Adjuntos.</param>
public sealed record MensajeCorreoDto(Guid? Id, List<string>? Destinos, List<string>? Copia, string? Asunto, string? Cuerpo, List<AdjuntoCorreoDto>? Adjuntos);

/// <summary>Cuerpo de encolar.</summary>
/// <param name="ConfirmarAviso">True si el usuario confirmo el aviso de tamano.</param>
public sealed record EncolarCorreoDto(bool ConfirmarAviso);

/// <summary>Cuerpo de responder.</summary>
/// <param name="ATodos">Responder a todos.</param>
public sealed record ResponderCorreoDto(bool ATodos);

/// <summary>Cuerpo de marcar leido.</summary>
/// <param name="Leido">Valor.</param>
public sealed record LeidoCorreoDto(bool Leido);

/// <summary>Cuerpo de estimar.</summary>
/// <param name="Cuerpo">Cuerpo.</param>
/// <param name="Adjuntos">Adjuntos.</param>
public sealed record EstimarCorreoDto(string? Cuerpo, List<AdjuntoCorreoDto>? Adjuntos);

/// <summary>Cuerpo de la contrasena (solo escritura: nunca se devuelve).</summary>
/// <param name="Contrasena">Contrasena.</param>
public sealed record ContrasenaCorreoDto(string? Contrasena);

/// <summary>Cuerpo de confirmar el ejecutable.</summary>
/// <param name="Huella">Huella que el usuario vio y confirma.</param>
public sealed record ConfirmarHuellaDto(string? Huella);

/// <summary>Cuerpo de iniciar sesion.</summary>
/// <param name="Contrasena">Contrasena de esta sesion si no se guarda (no se persiste).</param>
public sealed record IniciarSesionCorreoDto(string? Contrasena);

/// <summary>Plantilla en una peticion.</summary>
/// <param name="Nombre">Nombre.</param>
/// <param name="Categoria">Categoria.</param>
/// <param name="Asunto">Asunto.</param>
/// <param name="Cuerpo">Cuerpo.</param>
public sealed record PlantillaCorreoDto(string? Nombre, string? Categoria, string? Asunto, string? Cuerpo);

/// <summary>Valores para rellenar una plantilla.</summary>
/// <param name="Valores">Valores por campo.</param>
public sealed record AplicarPlantillaDto(Dictionary<string, string>? Valores);

/// <summary>Contacto en una peticion.</summary>
/// <param name="Nombre">Nombre.</param>
/// <param name="Direccion">Direccion.</param>
public sealed record ContactoCorreoDto(string? Nombre, string? Direccion);

/// <summary>Importar un fichero de mensaje.</summary>
/// <param name="ContenidoBase64">Contenido en base64.</param>
/// <param name="Carpeta">Carpeta de destino.</param>
public sealed record ImportarCorreoDto(string? ContenidoBase64, string? Carpeta);

/// <summary>Frase de paso para exportar o importar la clave.</summary>
/// <param name="Frase">Frase de paso.</param>
/// <param name="CopiaBase64">Copia de la clave (solo al importar).</param>
public sealed record ClaveCorreoDto(string? Frase, string? CopiaBase64);

/// <summary>
/// API local del correo de radio (Winlink): buzon, redaccion, cola, sesiones, plantillas, libreta, pasarela, credenciales y diagnostico. Solo desde el propio equipo.
/// </summary>
/// <remarks>
/// Contrato de errores: 400 datos invalidos (campo y motivo), 401/403 no autorizado o solo acceso local, 404 no encontrado, 409 sesion en curso o radio ocupada,
/// 413 adjunto o mensaje demasiado grande (maximo y recibido), 502 Winlink rechazo las credenciales, 503 pasarela ausente, huella cambiada, TNC o modem sin
/// respuesta o sin Internet (causa y accion recomendada), 500 error interno generico (detalle en el registro, sin credenciales ni cuerpos).
/// </remarks>
[Route("api/correo")]
[ApiController]
[SoloLocalCorreo]
public sealed class CorreoApiController : ControllerBase
{
    private const int MaximoAdjuntoBytes = 1_048_576;

    private readonly ServicioBuzon _buzon;
    private readonly IRepositorioCorreo _repositorio;
    private readonly ServicioSesionCorreo _sesiones;
    private readonly RepositorioConfiguracionCorreo _configuracion;
    private readonly IAlmacenCredenciales _credenciales;
    private readonly IVerificadorPasarela _verificador;
    private readonly IProveedorPasarela _proveedor;
    private readonly IControlTransporteRadio _radio;
    private readonly IEstimadorEnvio _estimador;
    private readonly IProtectorDatosLocales _protector;
    private readonly InicializadorCorreo _inicializador;
    private readonly ServicioSesionesProgramadas _programadas;
    private readonly ILogger<CorreoApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="buzon">Servicio del buzon.</param>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="sesiones">Sesiones.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="credenciales">Almacen cifrado.</param>
    /// <param name="verificador">Verificador del ejecutable.</param>
    /// <param name="proveedor">Proveedor de pasarela.</param>
    /// <param name="radio">Control de transportes de radio.</param>
    /// <param name="estimador">Estimador.</param>
    /// <param name="protector">Protector local.</param>
    /// <param name="inicializador">Inicializador (estado del modulo).</param>
    /// <param name="programadas">Sesiones programadas.</param>
    /// <param name="logger">Registro.</param>
    public CorreoApiController(
        ServicioBuzon buzon,
        IRepositorioCorreo repositorio,
        ServicioSesionCorreo sesiones,
        RepositorioConfiguracionCorreo configuracion,
        IAlmacenCredenciales credenciales,
        IVerificadorPasarela verificador,
        IProveedorPasarela proveedor,
        IControlTransporteRadio radio,
        IEstimadorEnvio estimador,
        IProtectorDatosLocales protector,
        InicializadorCorreo inicializador,
        ServicioSesionesProgramadas programadas,
        ILogger<CorreoApiController> logger)
    {
        _buzon = buzon;
        _repositorio = repositorio;
        _sesiones = sesiones;
        _configuracion = configuracion;
        _credenciales = credenciales;
        _verificador = verificador;
        _proveedor = proveedor;
        _radio = radio;
        _estimador = estimador;
        _protector = protector;
        _inicializador = inicializador;
        _programadas = programadas;
        _logger = logger;
    }

    // ------------------------------------------------------------------ Estado y ajustes

    /// <summary>Estado general: cuentas por carpeta, configuracion basica, disponibilidad de la pasarela y de los transportes.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    [HttpGet("estado")]
    public async Task<IActionResult> Estado(CancellationToken ct)
    {
        if (!_inicializador.Listo)
        {
            return Error(503, "modulo_no_disponible", "El buzon de correo de radio no esta disponible.", _inicializador.Error);
        }

        ConfiguracionCorreo config = _configuracion.Actual;
        IReadOnlyDictionary<CarpetaCorreo, (int Total, int NoLeidos)> cuentas = await _repositorio.ContarAsync(ct).ConfigureAwait(false);
        VerificacionPasarela pasarela = config.ModoDemostracion
            ? new VerificacionPasarela("Demostracion", string.Empty, null)
            : await _verificador.VerificarAsync(false, ct).ConfigureAwait(false);
        DisponibilidadTransporte packet = await _radio.ConsultarAsync(TransporteCorreo.Packet, ct).ConfigureAwait(false);
        DisponibilidadTransporte ardop = await _radio.ConsultarAsync(TransporteCorreo.Ardop, ct).ConfigureAwait(false);
        bool hayContrasena = !config.ModoDemostracion && config.GuardarContrasena && config.Indicativo.Length > 0
            && !string.IsNullOrEmpty(await _credenciales.ObtenerAsync(ServicioExterno.Winlink, config.Indicativo, "password", ct).ConfigureAwait(false));
        return Ok(new
        {
            indicativo = config.Indicativo,
            transporte = config.Transporte.ToString(),
            demostracion = config.ModoDemostracion,
            sesionEnCurso = _sesiones.EnCurso,
            carpetas = cuentas.ToDictionary(c => c.Key.ToString(), c => new { total = c.Value.Total, noLeidos = c.Value.NoLeidos }),
            pasarela = new { estado = pasarela.Estado, huella = pasarela.Huella },
            transportes = new
            {
                packet = new { disponible = packet.Disponible, causa = packet.Causa },
                ardop = new { disponible = ardop.Disponible, causa = ardop.Causa }
            },
            contrasenaGuardada = hayContrasena,
            avisoLegalAceptado = config.AvisoLegalAceptado,
            cifradoActivo = config.CifrarBuzon,
            proximaSesion = _programadas.Proxima
        });
    }

    /// <summary>Configuracion vigente (nunca incluye contrasenas ni la huella).</summary>
    /// <returns>Configuracion.</returns>
    [HttpGet("configuracion")]
    public IActionResult ObtenerConfiguracion()
    {
        return Ok(Proyectar(_configuracion.Actual));
    }

    /// <summary>Guarda la configuracion. Aplica los minimos y devuelve los avisos de lo que ajusto.</summary>
    /// <param name="entrada">Configuracion nueva.</param>
    /// <returns>Configuracion guardada y avisos.</returns>
    [HttpPut("configuracion")]
    public IActionResult GuardarConfiguracion([FromBody] ConfiguracionCorreoEntrada entrada)
    {
        if (entrada is null)
        {
            return Error(400, "campo_invalido", "Falta el cuerpo.", "configuracion");
        }

        ConfiguracionCorreo config = _configuracion.Copiar();
        if (entrada.Indicativo is not null)
        {
            string indicativo = entrada.Indicativo.Trim().ToUpperInvariant();
            if (indicativo.Length > 0 && !ServicioBuzon.EsDireccionValida(indicativo))
            {
                return Error(400, "campo_invalido", "Indicativo no valido.", "indicativo");
            }

            config.Indicativo = indicativo;
        }

        if (entrada.Transporte is not null)
        {
            if (!Enum.TryParse(entrada.Transporte, ignoreCase: true, out TransporteCorreo transporte))
            {
                return Error(400, "campo_invalido", "Transporte no valido.", "transporte");
            }

            config.Transporte = transporte;
        }

        if (entrada.RutaPasarela is not null)
        {
            if (!string.Equals(config.RutaPasarela, entrada.RutaPasarela.Trim(), StringComparison.Ordinal))
            {
                config.HuellaConfirmada = null; // Otro ejecutable: hay que volver a confirmarlo.
            }

            config.RutaPasarela = entrada.RutaPasarela;
        }

        config.Destino = entrada.Destino ?? config.Destino;
        config.GuardarContrasena = entrada.GuardarContrasena ?? config.GuardarContrasena;
        config.ModoDemostracion = entrada.ModoDemostracion ?? config.ModoDemostracion;
        config.CifrarBuzon = entrada.CifrarBuzon ?? config.CifrarBuzon;
        config.UmbralAvisoBytes = entrada.UmbralAvisoBytes ?? config.UmbralAvisoBytes;
        config.TamanoMaximoBytes = entrada.TamanoMaximoBytes ?? config.TamanoMaximoBytes;
        config.TiempoMaximoSesionMinutos = entrada.TiempoMaximoSesionMinutos ?? config.TiempoMaximoSesionMinutos;
        config.SesionesProgramadas = entrada.SesionesProgramadas ?? config.SesionesProgramadas;
        config.IntervaloProgramadoMinutos = entrada.IntervaloProgramadoMinutos ?? config.IntervaloProgramadoMinutos;
        config.Notificaciones = entrada.Notificaciones ?? config.Notificaciones;
        config.NotificacionSonido = entrada.NotificacionSonido ?? config.NotificacionSonido;
        config.AutoguardadoSegundos = entrada.AutoguardadoSegundos ?? config.AutoguardadoSegundos;
        config.IncluirBuzonEnBackup = entrada.IncluirBuzonEnBackup ?? config.IncluirBuzonEnBackup;
        config.PuertoModemArdop = entrada.PuertoModemArdop ?? config.PuertoModemArdop;

        IReadOnlyList<string> avisos = RepositorioConfiguracionCorreo.Normalizar(config);
        _configuracion.Guardar(config);
        return Ok(new { configuracion = Proyectar(config), avisos });
    }

    /// <summary>Guarda la contrasena de Winlink cifrada (solo escritura).</summary>
    /// <param name="entrada">Contrasena.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 si se guardo.</returns>
    [HttpPost("contrasena")]
    public async Task<IActionResult> GuardarContrasena([FromBody] ContrasenaCorreoDto entrada, CancellationToken ct)
    {
        string indicativo = _configuracion.Actual.Indicativo;
        if (indicativo.Length == 0)
        {
            return Error(400, "sin_indicativo", "Configure primero el indicativo.", "indicativo");
        }

        if (string.IsNullOrEmpty(entrada?.Contrasena) || entrada.Contrasena.Length > 128)
        {
            return Error(400, "campo_invalido", "Contrasena no valida.", "contrasena");
        }

        await _credenciales.GuardarAsync(ServicioExterno.Winlink, indicativo, "password", entrada.Contrasena, ct).ConfigureAwait(false);
        return NoContent();
    }

    /// <summary>Borra la contrasena guardada.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204.</returns>
    [HttpDelete("contrasena")]
    public async Task<IActionResult> BorrarContrasena(CancellationToken ct)
    {
        string indicativo = _configuracion.Actual.Indicativo;
        if (indicativo.Length > 0)
        {
            await _credenciales.EliminarAsync(ServicioExterno.Winlink, indicativo, "password", ct).ConfigureAwait(false);
        }

        return NoContent();
    }

    /// <summary>Acepta el aviso legal de la radio (trafico de terceros y contenido permitido).</summary>
    /// <returns>204.</returns>
    [HttpPost("aviso-legal")]
    public IActionResult AceptarAvisoLegal()
    {
        ConfiguracionCorreo config = _configuracion.Copiar();
        config.AvisoLegalAceptado = true;
        _configuracion.Guardar(config);
        return NoContent();
    }

    // ------------------------------------------------------------------ Pasarela

    /// <summary>Prueba la pasarela, la ruta y el transporte elegidos.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la prueba con la huella y la version para confirmar.</returns>
    [HttpPost("pasarela/probar")]
    public async Task<IActionResult> ProbarPasarela(CancellationToken ct)
    {
        ConfiguracionCorreo config = _configuracion.Actual;
        IPasarelaCorreo pasarela = _proveedor.Obtener(config.ModoDemostracion);
        (string causa, string detalle) = await pasarela.ProbarAsync(ct).ConfigureAwait(false);
        VerificacionPasarela verificacion = config.ModoDemostracion
            ? new VerificacionPasarela("Demostracion", string.Empty, null)
            : await _verificador.VerificarAsync(true, ct).ConfigureAwait(false);
        DisponibilidadTransporte transporte = await _radio.ConsultarAsync(config.Transporte, ct).ConfigureAwait(false);
        return Ok(new
        {
            causa,
            detalle,
            ejecutable = new { estado = verificacion.Estado, huella = verificacion.Huella, version = verificacion.Version },
            transporte = new { disponible = transporte.Disponible, causa = transporte.Causa },
            contrasena = config.GuardarContrasena
        });
    }

    /// <summary>Confirma el ejecutable de la pasarela: guarda su huella para detectar cambios.</summary>
    /// <param name="entrada">Huella que el usuario vio.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 si coincide con la huella actual del fichero.</returns>
    [HttpPost("pasarela/confirmar")]
    public async Task<IActionResult> ConfirmarPasarela([FromBody] ConfirmarHuellaDto entrada, CancellationToken ct)
    {
        VerificacionPasarela actual = await _verificador.VerificarAsync(false, ct).ConfigureAwait(false);
        if (actual.Estado is "NoExiste" or "NoEsperado")
        {
            return Error(503, actual.Estado == "NoExiste" ? CausasCorreo.PasarelaAusente : CausasCorreo.PasarelaNoEsperada, "La pasarela no es utilizable.", null);
        }

        if (string.IsNullOrWhiteSpace(entrada?.Huella) || !string.Equals(entrada.Huella, actual.Huella, StringComparison.OrdinalIgnoreCase))
        {
            return Error(409, CausasCorreo.HuellaCambiada, "El ejecutable cambio mientras se confirmaba: vuelva a probar.", null);
        }

        ConfiguracionCorreo config = _configuracion.Copiar();
        config.HuellaConfirmada = actual.Huella;
        _configuracion.Guardar(config);
        return NoContent();
    }

    // ------------------------------------------------------------------ Mensajes

    /// <summary>Lista los mensajes de una carpeta.</summary>
    /// <param name="carpeta">Carpeta.</param>
    /// <param name="saltar">Filas a saltar.</param>
    /// <param name="tomar">Filas a devolver (maximo 500).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumenes.</returns>
    [HttpGet("mensajes")]
    public Task<IActionResult> Listar([FromQuery] string? carpeta, [FromQuery] int saltar = 0, [FromQuery] int tomar = 100, CancellationToken ct = default)
    {
        return Proteger(async () =>
        {
            if (!Enum.TryParse(carpeta ?? "Entrada", ignoreCase: true, out CarpetaCorreo c))
            {
                return Error(400, "campo_invalido", "Carpeta no valida.", "carpeta");
            }

            IReadOnlyList<ResumenMensajeCorreo> lista = await _repositorio.ListarAsync(c, saltar, Math.Clamp(tomar, 1, 500), ct).ConfigureAwait(false);
            return Ok(lista);
        });
    }

    /// <summary>Busca por remitente, destinatario, asunto, fecha y (solo sin cifrado) cuerpo.</summary>
    /// <param name="q">Texto.</param>
    /// <param name="carpeta">Carpeta (todas salvo la papelera si se omite).</param>
    /// <param name="desde">Fecha minima.</param>
    /// <param name="hasta">Fecha maxima.</param>
    /// <param name="cuerpo">Buscar tambien en el cuerpo (solo mensajes sin cifrar).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resumenes y si la busqueda de cuerpo esta disponible.</returns>
    [HttpGet("mensajes/buscar")]
    public Task<IActionResult> Buscar([FromQuery] string? q, [FromQuery] string? carpeta, [FromQuery] DateTimeOffset? desde, [FromQuery] DateTimeOffset? hasta, [FromQuery] bool cuerpo = false, CancellationToken ct = default)
    {
        return Proteger(async () =>
        {
            CarpetaCorreo? c = null;
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                if (!Enum.TryParse(carpeta, ignoreCase: true, out CarpetaCorreo parsed))
                {
                    return Error(400, "campo_invalido", "Carpeta no valida.", "carpeta");
                }

                c = parsed;
            }

            bool cuerpoDisponible = !_configuracion.Actual.CifrarBuzon;
            IReadOnlyList<ResumenMensajeCorreo> lista = await _repositorio.BuscarAsync(new CriterioBusquedaCorreo(q, c, desde, hasta, cuerpo && cuerpoDisponible), ct).ConfigureAwait(false);
            return Ok(new { resultados = lista, busquedaEnCuerpoDisponible = cuerpoDisponible });
        });
    }

    /// <summary>Obtiene un mensaje completo y lo marca como leido.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensaje.</returns>
    [HttpGet("mensajes/{id:guid}")]
    public Task<IActionResult> Obtener(Guid id, CancellationToken ct)
    {
        return Proteger(async () =>
        {
            MensajeCorreo? mensaje = await _buzon.LeerAsync(id, ct).ConfigureAwait(false);
            return mensaje is null ? Error(404, "no_encontrado", "No encontrado.", null) : Ok(ProyectarMensaje(mensaje));
        });
    }

    /// <summary>Guarda un borrador (nuevo o existente). Sirve para el autoguardado.</summary>
    /// <param name="entrada">Mensaje.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Borrador guardado.</returns>
    [HttpPost("mensajes")]
    public Task<IActionResult> GuardarBorrador([FromBody] MensajeCorreoDto entrada, CancellationToken ct)
    {
        return Proteger(async () =>
        {
            MensajeCorreo mensaje = ConvertirMensaje(entrada, out IActionResult? fallo);
            if (fallo is not null)
            {
                return fallo;
            }

            await _buzon.GuardarBorradorAsync(mensaje, ct).ConfigureAwait(false);
            return Ok(new { id = mensaje.Id, tamano = mensaje.Tamano });
        });
    }

    /// <summary>Estima el tamano y el tiempo por modo de un mensaje sin guardarlo.</summary>
    /// <param name="entrada">Cuerpo y adjuntos.</param>
    /// <returns>Informe.</returns>
    [HttpPost("estimar")]
    public IActionResult Estimar([FromBody] EstimarCorreoDto entrada)
    {
        MensajeCorreo mensaje = ConvertirMensaje(new MensajeCorreoDto(null, null, null, null, entrada?.Cuerpo, entrada?.Adjuntos), out IActionResult? fallo);
        if (fallo is not null)
        {
            return fallo;
        }

        ConfiguracionCorreo config = _configuracion.Actual;
        InformeEnvio informe = _estimador.Estimar(mensaje.Tamano, config.UmbralAvisoBytes, config.TamanoMaximoBytes);
        return Ok(new
        {
            tamano = informe.TamanoTotal,
            superaUmbralAviso = informe.SuperaUmbralAviso,
            superaMaximo = informe.SuperaMaximo,
            umbralAviso = config.UmbralAvisoBytes,
            tamanoMaximo = config.TamanoMaximoBytes,
            estimaciones = informe.Estimaciones.Select(e => new { modo = e.Modo, segundos = (int)e.Duracion.TotalSeconds })
        });
    }

    /// <summary>Pone un mensaje en la cola de salida (guardandolo si hace falta).</summary>
    /// <param name="entrada">Mensaje.</param>
    /// <param name="confirmarAviso">True si el usuario confirmo el aviso de tamano.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado; <c>requiereConfirmacion</c> si supera el umbral de aviso.</returns>
    [HttpPost("mensajes/encolar")]
    public Task<IActionResult> Encolar([FromBody] MensajeCorreoDto entrada, [FromQuery] bool confirmarAviso = false, CancellationToken ct = default)
    {
        return Proteger(async () =>
        {
            MensajeCorreo mensaje = ConvertirMensaje(entrada, out IActionResult? fallo);
            if (fallo is not null)
            {
                return fallo;
            }

            ResultadoEncolado resultado = await _buzon.EncolarAsync(mensaje, confirmarAviso, null, ct).ConfigureAwait(false);
            return Ok(new
            {
                id = mensaje.Id,
                encolado = resultado.Encolado,
                requiereConfirmacion = resultado.RequiereConfirmacion,
                tamano = resultado.Informe.TamanoTotal,
                estimaciones = resultado.Informe.Estimaciones.Select(e => new { modo = e.Modo, segundos = (int)e.Duracion.TotalSeconds })
            });
        });
    }

    /// <summary>Prepara una respuesta con cita.</summary>
    /// <param name="id">Mensaje original.</param>
    /// <param name="entrada">Opciones.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Borrador.</returns>
    [HttpPost("mensajes/{id:guid}/responder")]
    public Task<IActionResult> Responder(Guid id, [FromBody] ResponderCorreoDto entrada, CancellationToken ct)
    {
        return Proteger(async () => Ok(ProyectarMensaje(await _buzon.ResponderAsync(id, entrada?.ATodos ?? false, ct).ConfigureAwait(false))));
    }

    /// <summary>Prepara un reenvio con cita.</summary>
    /// <param name="id">Mensaje original.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Borrador.</returns>
    [HttpPost("mensajes/{id:guid}/reenviar")]
    public Task<IActionResult> Reenviar(Guid id, CancellationToken ct)
    {
        return Proteger(async () => Ok(ProyectarMensaje(await _buzon.ReenviarAsync(id, ct).ConfigureAwait(false))));
    }

    /// <summary>Archiva un mensaje.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpPost("mensajes/{id:guid}/archivar")]
    public Task<IActionResult> Archivar(Guid id, CancellationToken ct) => Proteger(async () => await _buzon.ArchivarAsync(id, ct).ConfigureAwait(false) ? NoContent() : Error(404, "no_encontrado", "No encontrado.", null));

    /// <summary>Manda un mensaje a la papelera.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpPost("mensajes/{id:guid}/borrar")]
    public Task<IActionResult> Borrar(Guid id, CancellationToken ct) => Proteger(async () => await _buzon.BorrarAsync(id, ct).ConfigureAwait(false) ? NoContent() : Error(404, "no_encontrado", "No encontrado.", null));

    /// <summary>Recupera un mensaje de la papelera.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpPost("mensajes/{id:guid}/recuperar")]
    public Task<IActionResult> Recuperar(Guid id, CancellationToken ct) => Proteger(async () => await _buzon.RecuperarAsync(id, ct).ConfigureAwait(false) ? NoContent() : Error(404, "no_encontrado", "No encontrado.", null));

    /// <summary>Marca un mensaje como leido o no leido.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="entrada">Valor.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpPost("mensajes/{id:guid}/leido")]
    public Task<IActionResult> MarcarLeido(Guid id, [FromBody] LeidoCorreoDto entrada, CancellationToken ct) =>
        Proteger(async () => await _repositorio.MarcarLeidoAsync(id, entrada?.Leido ?? true, ct).ConfigureAwait(false) ? NoContent() : Error(404, "no_encontrado", "No encontrado.", null));

    /// <summary>Vacia la papelera de forma definitiva.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Mensajes eliminados.</returns>
    [HttpDelete("papelera")]
    public Task<IActionResult> VaciarPapelera(CancellationToken ct) => Proteger(async () => Ok(new { eliminados = await _buzon.VaciarPapeleraAsync(ct).ConfigureAwait(false) }));

    /// <summary>Descarga un adjunto (siempre como descarga, nunca se interpreta en el navegador).</summary>
    /// <param name="id">Mensaje.</param>
    /// <param name="adjuntoId">Adjunto.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Fichero.</returns>
    [HttpGet("mensajes/{id:guid}/adjuntos/{adjuntoId:guid}")]
    public Task<IActionResult> DescargarAdjunto(Guid id, Guid adjuntoId, CancellationToken ct)
    {
        return Proteger(async () =>
        {
            MensajeCorreo? mensaje = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
            AdjuntoCorreo? adjunto = mensaje?.Adjuntos.FirstOrDefault(a => a.Id == adjuntoId);
            if (adjunto is null)
            {
                return Error(404, "no_encontrado", "No encontrado.", null);
            }

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(adjunto.Contenido, "application/octet-stream", Path.GetFileName(adjunto.Nombre));
        });
    }

    /// <summary>Exporta un mensaje en el formato de Winlink (<c>b2f</c>) o en texto (<c>txt</c>).</summary>
    /// <param name="id">Mensaje.</param>
    /// <param name="formato">Formato.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Fichero.</returns>
    [HttpGet("mensajes/{id:guid}/exportar")]
    public Task<IActionResult> Exportar(Guid id, [FromQuery] string formato = "b2f", CancellationToken ct = default)
    {
        return Proteger(async () =>
        {
            (string nombre, byte[] contenido) = string.Equals(formato, "txt", StringComparison.OrdinalIgnoreCase)
                ? await _buzon.ExportarTextoAsync(id, ct).ConfigureAwait(false)
                : await _buzon.ExportarB2fAsync(id, ct).ConfigureAwait(false);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(contenido, "application/octet-stream", nombre);
        });
    }

    /// <summary>Importa un fichero de mensaje de Winlink a una carpeta, sin duplicar.</summary>
    /// <param name="entrada">Contenido y carpeta.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Si se importo o ya existia.</returns>
    [HttpPost("importar")]
    public Task<IActionResult> Importar([FromBody] ImportarCorreoDto entrada, CancellationToken ct)
    {
        return Proteger(async () =>
        {
            if (!Enum.TryParse(entrada?.Carpeta ?? "Entrada", ignoreCase: true, out CarpetaCorreo carpeta) || carpeta == CarpetaCorreo.Papelera)
            {
                return Error(400, "campo_invalido", "Carpeta no valida.", "carpeta");
            }

            byte[]? contenido = DecodificarBase64(entrada?.ContenidoBase64);
            if (contenido is null || contenido.Length == 0 || contenido.Length > 4 * MaximoAdjuntoBytes)
            {
                return Error(400, "fichero_invalido", "El fichero esta vacio, es demasiado grande o no es valido.", null);
            }

            bool importado = await _buzon.ImportarB2fAsync(contenido, carpeta, ct).ConfigureAwait(false);
            return Ok(new { importado, duplicado = !importado });
        });
    }

    // ------------------------------------------------------------------ Plantillas y libreta

    /// <summary>Plantillas visibles con los nombres de sus campos.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Plantillas.</returns>
    [HttpGet("plantillas")]
    public Task<IActionResult> ListarPlantillas(CancellationToken ct)
    {
        return Proteger(async () =>
        {
            IReadOnlyList<PlantillaCorreo> lista = await _repositorio.ListarPlantillasAsync(false, ct).ConfigureAwait(false);
            return Ok(lista.Select(p => new { id = p.Id, nombre = p.Nombre, categoria = p.Categoria, asunto = p.Asunto, cuerpo = p.Cuerpo, deFabrica = p.DeFabrica, campos = ServicioBuzon.CamposDe(p) }));
        });
    }

    /// <summary>Crea una plantilla propia.</summary>
    /// <param name="entrada">Plantilla.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Identificador.</returns>
    [HttpPost("plantillas")]
    public Task<IActionResult> CrearPlantilla([FromBody] PlantillaCorreoDto entrada, CancellationToken ct)
    {
        return Proteger(async () =>
        {
            if (string.IsNullOrWhiteSpace(entrada?.Nombre) || entrada.Nombre.Length > 80)
            {
                return Error(400, "campo_invalido", "Nombre no valido.", "nombre");
            }

            PlantillaCorreo plantilla = new() { Nombre = entrada.Nombre.Trim(), Categoria = entrada.Categoria?.Trim() ?? string.Empty, Asunto = entrada.Asunto ?? string.Empty, Cuerpo = entrada.Cuerpo ?? string.Empty };
            await _repositorio.GuardarPlantillaAsync(plantilla, ct).ConfigureAwait(false);
            return Ok(new { id = plantilla.Id });
        });
    }

    /// <summary>Edita una plantilla propia (las de fabrica no se editan: se copian).</summary>
    /// <param name="id">Plantilla.</param>
    /// <param name="entrada">Datos nuevos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204.</returns>
    [HttpPut("plantillas/{id:guid}")]
    public Task<IActionResult> EditarPlantilla(Guid id, [FromBody] PlantillaCorreoDto entrada, CancellationToken ct)
    {
        return Proteger(async () =>
        {
            PlantillaCorreo? actual = (await _repositorio.ListarPlantillasAsync(true, ct).ConfigureAwait(false)).FirstOrDefault(p => p.Id == id);
            if (actual is null)
            {
                return Error(404, "no_encontrado", "No encontrado.", null);
            }

            if (actual.DeFabrica)
            {
                return Error(400, "campo_invalido", "Las plantillas de fabrica no se editan: cree una copia.", "plantilla");
            }

            if (string.IsNullOrWhiteSpace(entrada?.Nombre))
            {
                return Error(400, "campo_invalido", "Nombre no valido.", "nombre");
            }

            actual.Nombre = entrada.Nombre.Trim();
            actual.Categoria = entrada.Categoria?.Trim() ?? string.Empty;
            actual.Asunto = entrada.Asunto ?? string.Empty;
            actual.Cuerpo = entrada.Cuerpo ?? string.Empty;
            await _repositorio.GuardarPlantillaAsync(actual, ct).ConfigureAwait(false);
            return NoContent();
        });
    }

    /// <summary>Borra una plantilla propia u oculta una de fabrica.</summary>
    /// <param name="id">Plantilla.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Lo que se hizo (<c>Borrada</c> u <c>Ocultada</c>).</returns>
    [HttpDelete("plantillas/{id:guid}")]
    public Task<IActionResult> BorrarPlantilla(Guid id, CancellationToken ct)
    {
        return Proteger(async () =>
        {
            string resultado = await _buzon.BorrarOcultarPlantillaAsync(id, ct).ConfigureAwait(false);
            return resultado == "NoExiste" ? Error(404, "no_encontrado", "No encontrado.", null) : Ok(new { resultado });
        });
    }

    /// <summary>Crea un borrador a partir de una plantilla rellenando los campos con valor.</summary>
    /// <param name="id">Plantilla.</param>
    /// <param name="entrada">Valores.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Borrador guardado.</returns>
    [HttpPost("plantillas/{id:guid}/aplicar")]
    public Task<IActionResult> AplicarPlantilla(Guid id, [FromBody] AplicarPlantillaDto entrada, CancellationToken ct)
    {
        return Proteger(async () =>
        {
            PlantillaCorreo? plantilla = (await _repositorio.ListarPlantillasAsync(false, ct).ConfigureAwait(false)).FirstOrDefault(p => p.Id == id);
            if (plantilla is null)
            {
                return Error(404, "no_encontrado", "No encontrado.", null);
            }

            MensajeCorreo borrador = _buzon.AplicarPlantilla(plantilla, entrada?.Valores);
            await _buzon.GuardarBorradorAsync(borrador, ct).ConfigureAwait(false);
            return Ok(ProyectarMensaje(borrador));
        });
    }

    /// <summary>Contactos que coinciden con el texto (propuesta al escribir destinatarios).</summary>
    /// <param name="q">Texto.</param>
    /// <param name="todos">True para listar toda la libreta.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Contactos.</returns>
    [HttpGet("contactos")]
    public Task<IActionResult> Contactos([FromQuery] string? q, [FromQuery] bool todos = false, CancellationToken ct = default)
    {
        return Proteger(async () =>
        {
            IReadOnlyList<ContactoCorreo> lista = todos
                ? await _repositorio.ListarContactosAsync(ct).ConfigureAwait(false)
                : await _buzon.ProponerContactosAsync(q, ct).ConfigureAwait(false);
            return Ok(lista.Select(c => new { id = c.Id, nombre = c.Nombre, direccion = c.Direccion }));
        });
    }

    /// <summary>Guarda un contacto.</summary>
    /// <param name="entrada">Contacto.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204.</returns>
    [HttpPost("contactos")]
    public Task<IActionResult> GuardarContacto([FromBody] ContactoCorreoDto entrada, CancellationToken ct)
    {
        return Proteger(async () =>
        {
            await _buzon.GuardarContactoAsync(new ContactoCorreo { Nombre = entrada?.Nombre ?? string.Empty, Direccion = entrada?.Direccion ?? string.Empty }, ct).ConfigureAwait(false);
            return NoContent();
        });
    }

    /// <summary>Borra un contacto.</summary>
    /// <param name="id">Contacto.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 o 404.</returns>
    [HttpDelete("contactos/{id:guid}")]
    public Task<IActionResult> BorrarContacto(Guid id, CancellationToken ct) =>
        Proteger(async () => await _repositorio.EliminarContactoAsync(id, ct).ConfigureAwait(false) ? NoContent() : Error(404, "no_encontrado", "No encontrado.", null));

    // ------------------------------------------------------------------ Sesiones y diagnostico

    /// <summary>Inicia una sesion: envia la cola y recibe lo pendiente.</summary>
    /// <param name="entrada">Contrasena temporal si no se guarda.</param>
    /// <param name="ct">Cancelacion de la peticion (no cancela la sesion si el navegador se cierra: la sesion termina con la app o con su tiempo maximo).</param>
    /// <returns>Sesion registrada.</returns>
    [HttpPost("sesion/iniciar")]
    public async Task<IActionResult> IniciarSesion([FromBody] IniciarSesionCorreoDto? entrada, CancellationToken ct)
    {
        try
        {
            SesionCorreo sesion = await _sesiones.IniciarAsync(entrada?.Contrasena, ct).ConfigureAwait(false);
            object cuerpo = ProyectarSesion(sesion);
            if (sesion.Causa == CausasCorreo.CredencialesRechazadas)
            {
                return StatusCode(502, new { mensaje = "Winlink rechazo las credenciales.", codigoMensaje = sesion.Causa, sesion = cuerpo });
            }

            if (sesion.Causa is not (null or ResultadoPasarela.SinFallo or CausasCorreo.Cancelada))
            {
                return StatusCode(503, new { mensaje = "La sesion no se completo.", codigoMensaje = sesion.Causa, sesion = cuerpo });
            }

            return Ok(cuerpo);
        }
        catch (ErrorCorreoException ex)
        {
            return Traducir(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error interno al iniciar la sesion de correo.");
            return Error(500, "error_interno", "Error interno.", null);
        }
    }

    /// <summary>Cancela la sesion en curso.</summary>
    /// <returns>204.</returns>
    [HttpPost("sesion/cancelar")]
    public IActionResult CancelarSesion()
    {
        _sesiones.Cancelar();
        return NoContent();
    }

    /// <summary>Bitacora de sesiones recientes.</summary>
    /// <param name="tomar">Maximo (200).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesiones.</returns>
    [HttpGet("sesiones")]
    public Task<IActionResult> Sesiones([FromQuery] int tomar = 50, CancellationToken ct = default)
    {
        return Proteger(async () => Ok((await _repositorio.ListarSesionesAsync(Math.Clamp(tomar, 1, 200), ct).ConfigureAwait(false)).Select(ProyectarSesion)));
    }

    /// <summary>Informe de diagnostico exportable: sin contrasenas, sin huellas y sin cuerpos de mensajes.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Fichero de texto.</returns>
    [HttpGet("diagnostico")]
    public Task<IActionResult> Diagnostico(CancellationToken ct)
    {
        return Proteger(async () =>
        {
            IReadOnlyList<SesionCorreo> sesiones = await _repositorio.ListarSesionesAsync(100, ct).ConfigureAwait(false);
            string version = typeof(CorreoApiController).Assembly.GetName().Version?.ToString() ?? "0";
            string texto = InformeDiagnosticoCorreo.Crear(_configuracion.Actual, sesiones, version, DateTimeOffset.UtcNow);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(System.Text.Encoding.UTF8.GetBytes(texto), "text/plain; charset=utf-8", "winlink-diagnostico.txt");
        });
    }

    // ------------------------------------------------------------------ Clave del buzon

    /// <summary>Exporta una copia de la clave de cifrado protegida con una frase de paso.</summary>
    /// <param name="entrada">Frase.</param>
    /// <returns>Fichero de copia.</returns>
    [HttpPost("clave/exportar")]
    public IActionResult ExportarClave([FromBody] ClaveCorreoDto entrada)
    {
        try
        {
            byte[] copia = _protector.ExportarClave(entrada?.Frase ?? string.Empty);
            return File(copia, "application/octet-stream", "winlink-clave-buzon.clave");
        }
        catch (ArgumentException)
        {
            return Error(400, "campo_invalido", "La frase de paso necesita al menos 8 caracteres.", "frase");
        }
        catch (InvalidOperationException)
        {
            return Error(503, "clave_no_disponible", "La clave local no esta disponible.", null);
        }
    }

    /// <summary>Importa una copia de la clave (la sustituye).</summary>
    /// <param name="entrada">Copia y frase.</param>
    /// <returns>204 si la frase era correcta.</returns>
    [HttpPost("clave/importar")]
    public IActionResult ImportarClave([FromBody] ClaveCorreoDto entrada)
    {
        byte[]? copia = DecodificarBase64(entrada?.CopiaBase64);
        if (copia is null || !_protector.ImportarClave(copia, entrada?.Frase ?? string.Empty))
        {
            return Error(400, "campo_invalido", "La copia o la frase no son validas.", "frase");
        }

        return NoContent();
    }

    // ------------------------------------------------------------------ Utilidades

    /// <summary>Configuracion expuesta a la pagina (sin huella ni secretos).</summary>
    /// <param name="c">Configuracion.</param>
    /// <returns>Objeto de respuesta.</returns>
    private static object Proyectar(ConfiguracionCorreo c) => new
    {
        indicativo = c.Indicativo,
        transporte = c.Transporte.ToString(),
        rutaPasarela = c.RutaPasarela,
        destino = c.Destino,
        guardarContrasena = c.GuardarContrasena,
        modoDemostracion = c.ModoDemostracion,
        cifrarBuzon = c.CifrarBuzon,
        avisoLegalAceptado = c.AvisoLegalAceptado,
        umbralAvisoBytes = c.UmbralAvisoBytes,
        tamanoMaximoBytes = c.TamanoMaximoBytes,
        tiempoMaximoSesionMinutos = c.TiempoMaximoSesionMinutos,
        sesionesProgramadas = c.SesionesProgramadas,
        intervaloProgramadoMinutos = c.IntervaloProgramadoMinutos,
        intervaloMinimoMinutos = ConfiguracionCorreo.IntervaloMinimoMinutos,
        notificaciones = c.Notificaciones,
        notificacionSonido = c.NotificacionSonido,
        autoguardadoSegundos = c.AutoguardadoSegundos,
        incluirBuzonEnBackup = c.IncluirBuzonEnBackup,
        puertoModemArdop = c.PuertoModemArdop
    };

    private static object ProyectarMensaje(MensajeCorreo m) => new
    {
        id = m.Id,
        mid = m.Mid,
        carpeta = m.Carpeta.ToString(),
        estado = m.Estado.ToString(),
        origen = m.Origen,
        destinos = m.Destinos,
        copia = m.Copia,
        asunto = m.Asunto,
        cuerpo = m.Cuerpo,
        adjuntos = m.Adjuntos.Select(a => new { id = a.Id, nombre = a.Nombre, tamano = a.Tamano }),
        leido = m.Leido,
        fecha = m.Fecha,
        motivo = m.Motivo,
        origenModulo = m.OrigenModulo,
        cifrado = m.Cifrado,
        contenidoIlegible = m.ContenidoIlegible,
        tamano = m.Tamano
    };

    private static object ProyectarSesion(SesionCorreo s) => new
    {
        id = s.Id,
        inicio = s.Inicio,
        fin = s.Fin,
        transporte = s.Transporte.ToString(),
        destino = s.Destino,
        resultado = s.Resultado.ToString(),
        enviados = s.Enviados,
        recibidos = s.Recibidos,
        bytesEnviados = s.BytesEnviados,
        bytesRecibidos = s.BytesRecibidos,
        causa = s.Causa,
        resumen = s.Resumen
    };

    private MensajeCorreo ConvertirMensaje(MensajeCorreoDto? entrada, out IActionResult? fallo)
    {
        fallo = null;
        MensajeCorreo mensaje = new() { Id = entrada?.Id ?? Guid.NewGuid() };
        if (entrada is null)
        {
            fallo = Error(400, "campo_invalido", "Falta el cuerpo de la peticion.", "mensaje");
            return mensaje;
        }

        mensaje.Destinos = (entrada.Destinos ?? []).Select(d => d.Trim()).Where(d => d.Length > 0).Take(50).ToList();
        mensaje.Copia = (entrada.Copia ?? []).Select(d => d.Trim()).Where(d => d.Length > 0).Take(50).ToList();
        mensaje.Asunto = (entrada.Asunto ?? string.Empty).Trim();
        mensaje.Cuerpo = entrada.Cuerpo ?? string.Empty;
        int maximo = _configuracion.Actual.TamanoMaximoBytes;
        foreach (AdjuntoCorreoDto adjunto in entrada.Adjuntos ?? [])
        {
            string nombre = Path.GetFileName(adjunto.Nombre ?? string.Empty).Trim();
            byte[]? contenido = adjunto.ContenidoBase64 is null ? null : DecodificarBase64(adjunto.ContenidoBase64);
            if (nombre.Length == 0 || nombre.Length > 120 || contenido is null)
            {
                fallo = Error(400, "campo_invalido", "Adjunto no valido.", "adjuntos");
                return mensaje;
            }

            if (contenido.Length > maximo)
            {
                fallo = Error(413, "mensaje_demasiado_grande", "El adjunto supera el tamano maximo.", maximo + "|" + contenido.Length);
                return mensaje;
            }

            mensaje.Adjuntos.Add(new AdjuntoCorreo { Nombre = nombre, Contenido = contenido });
        }

        return mensaje;
    }

    private static byte[]? DecodificarBase64(string? texto)
    {
        if (string.IsNullOrEmpty(texto) || texto.Length > 6 * MaximoAdjuntoBytes)
        {
            return string.IsNullOrEmpty(texto) ? [] : null;
        }

        try
        {
            return Convert.FromBase64String(texto);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private async Task<IActionResult> Proteger(Func<Task<IActionResult>> accion)
    {
        if (!_inicializador.Listo)
        {
            return Error(503, "modulo_no_disponible", "El buzon de correo de radio no esta disponible.", _inicializador.Error);
        }

        try
        {
            return await accion().ConfigureAwait(false);
        }
        catch (ErrorCorreoException ex)
        {
            return Traducir(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error interno en la API del correo de radio.");
            return Error(500, "error_interno", "Error interno.", null);
        }
    }

    private IActionResult Traducir(ErrorCorreoException ex)
    {
        int estado = ex.Codigo switch
        {
            "campo_invalido" or "falta_contrasena" or "sin_indicativo" or "fichero_invalido" => 400,
            "aviso_legal_pendiente" => 403,
            "no_encontrado" => 404,
            "sesion_en_curso" or "radio_ocupada" or "mensaje_enviando" => 409,
            "mensaje_demasiado_grande" => 413,
            "credenciales_rechazadas" => 502,
            _ => 503
        };
        return Error(estado, ex.Codigo, ex.Message, ex.Detalle);
    }

    private ObjectResult Error(int estado, string codigo, string mensaje, string? detalle)
    {
        return StatusCode(estado, new { mensaje, codigoMensaje = codigo, detalle });
    }
}

/// <summary>Configuracion enviada desde la pagina: todos los campos son opcionales (solo cambia lo que llega).</summary>
public sealed record ConfiguracionCorreoEntrada(
    string? Indicativo,
    string? Transporte,
    string? RutaPasarela,
    string? Destino,
    bool? GuardarContrasena,
    bool? ModoDemostracion,
    bool? CifrarBuzon,
    int? UmbralAvisoBytes,
    int? TamanoMaximoBytes,
    int? TiempoMaximoSesionMinutos,
    bool? SesionesProgramadas,
    int? IntervaloProgramadoMinutos,
    bool? Notificaciones,
    bool? NotificacionSonido,
    int? AutoguardadoSegundos,
    bool? IncluirBuzonEnBackup,
    int? PuertoModemArdop);
