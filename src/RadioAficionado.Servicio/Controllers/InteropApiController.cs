using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Infraestructura.Adif;
using RadioAficionado.Infraestructura.Interoperabilidad;
using RadioAficionado.Servicio.Dtos;
using RadioAficionado.Servicio.Interoperabilidad;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo para guardar la direccion y la clave de Wavelog.</summary>
/// <param name="Url">Direccion de la instancia.</param>
/// <param name="Clave">Clave de la API (vacia para conservar la actual). No se devuelve nunca.</param>
public sealed record CredencialesWavelogDto(string? Url, string? Clave);

/// <summary>Cuerpo para pedir una subida a Wavelog.</summary>
/// <param name="Desde">Inicio del rango (AAAA-MM-DD) o null para subir solo los pendientes.</param>
/// <param name="Hasta">Fin del rango (AAAA-MM-DD).</param>
/// <param name="Forzar">Reenviar tambien los ya enviados.</param>
public sealed record SubirWavelogDto(string? Desde, string? Hasta, bool Forzar);

/// <summary>Cuerpo con un nombre de grabacion y una velocidad.</summary>
/// <param name="Nombre">Nombre del fichero de grabacion.</param>
/// <param name="Velocidad">Factor de velocidad de reproduccion.</param>
public sealed record GrabacionDto(string? Nombre, double? Velocidad);

/// <summary>Cuerpo con la ruta del fichero de prefijos.</summary>
/// <param name="Ruta">Ruta del fichero en este equipo.</param>
public sealed record RutaPrefijosDto(string? Ruta);

/// <summary>
/// API local de interoperabilidad: UDP de WSJT-X (estado, monitor, prueba, ajustes, grabar y reproducir), N1MM+, Wavelog, ADIF
/// (importar, exportar, carpeta vigilada) y fichero de prefijos. Errores: 400 parametros o configuracion invalidos, 403 sin
/// cabecera del panel, 404 no encontrado, 409 subida en curso, 422 fichero ADIF, de prefijos o de grabacion invalido,
/// 502 clave de Wavelog rechazada, 503 puerto ocupado o instancia sin respuesta, 500 error interno generico.
/// </summary>
[Route("api/interop")]
[ApiController]
public sealed class InteropApiController : ControllerBase
{
    private const long TamanoMaximoAdif = 20L * 1024 * 1024;

    private readonly ProveedorAjustesInterop _ajustes;
    private readonly MonitorUdp _monitor;
    private readonly EmisorUdpWsjtx _emisor;
    private readonly ReceptorUdpWsjtx _receptor;
    private readonly GrabadorUdp _grabador;
    private readonly ReproductorUdp _reproductor;
    private readonly ServicioTablaPrefijos _prefijos;
    private readonly ServicioAutomatizacionWavelog _automatizacionWavelog;
    private readonly IServicioEntregaWavelog _wavelog;
    private readonly IRepositorioQso _repositorioQso;
    private readonly IRepositorioCamposAdif _camposAdif;
    private readonly IServicioImportacionContactos _importador;
    private readonly VigilanteCarpetaAdif _vigilante;
    private readonly RegistroModoDemo _demo;
    private readonly ILogger<InteropApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    public InteropApiController(
        ProveedorAjustesInterop ajustes,
        MonitorUdp monitor,
        EmisorUdpWsjtx emisor,
        ReceptorUdpWsjtx receptor,
        GrabadorUdp grabador,
        ReproductorUdp reproductor,
        ServicioTablaPrefijos prefijos,
        ServicioAutomatizacionWavelog automatizacionWavelog,
        IServicioEntregaWavelog wavelog,
        IRepositorioQso repositorioQso,
        IRepositorioCamposAdif camposAdif,
        IServicioImportacionContactos importador,
        VigilanteCarpetaAdif vigilante,
        RegistroModoDemo demo,
        ILogger<InteropApiController> logger)
    {
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _emisor = emisor ?? throw new ArgumentNullException(nameof(emisor));
        _receptor = receptor ?? throw new ArgumentNullException(nameof(receptor));
        _grabador = grabador ?? throw new ArgumentNullException(nameof(grabador));
        _reproductor = reproductor ?? throw new ArgumentNullException(nameof(reproductor));
        _prefijos = prefijos ?? throw new ArgumentNullException(nameof(prefijos));
        _automatizacionWavelog = automatizacionWavelog ?? throw new ArgumentNullException(nameof(automatizacionWavelog));
        _wavelog = wavelog ?? throw new ArgumentNullException(nameof(wavelog));
        _repositorioQso = repositorioQso ?? throw new ArgumentNullException(nameof(repositorioQso));
        _camposAdif = camposAdif ?? throw new ArgumentNullException(nameof(camposAdif));
        _importador = importador ?? throw new ArgumentNullException(nameof(importador));
        _vigilante = vigilante ?? throw new ArgumentNullException(nameof(vigilante));
        _demo = demo ?? throw new ArgumentNullException(nameof(demo));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    // ------------------------------------------------------------------ UDP

    /// <summary>Estado del UDP: diagnosticos, aplicaciones conectadas, contadores y ajustes.</summary>
    [HttpGet("udp/estado")]
    public IActionResult EstadoUdp()
    {
        ConfiguracionUdpWsjtx udp = _ajustes.Interop.Udp;
        return Ok(new
        {
            diagnosticos = _monitor.ObtenerDiagnosticos(),
            clientes = _monitor.ObtenerClientes(),
            estadisticas = _monitor.Estadisticas(),
            ajustes = udp,
            puertoLocalEmisor = _emisor.PuertoLocal,
            puertoReceptor = _receptor.PuertoEscuchando,
            demoActivo = _demo.Activo,
            avisoRed = udp.EscucharEnRed || udp.Destinos.Any(d => DestinoUdp.IntentarAnalizar(d, out IPEndPoint p) && !IPAddress.IsLoopback(p.Address)),
            grabando = _grabador.Grabando,
            reproduciendo = _reproductor.Reproduciendo
        });
    }

    /// <summary>Ultimas lineas del monitor.</summary>
    /// <param name="max">Maximo de lineas (1 a 500).</param>
    [HttpGet("udp/monitor")]
    public IActionResult Monitor([FromQuery] int max = 200)
    {
        return Ok(_monitor.Obtener(Math.Clamp(max, 1, MonitorUdp.Capacidad)).Select(EntradaMonitorDto.Desde));
    }

    /// <summary>Monitor como texto copiable.</summary>
    [HttpGet("udp/monitor/texto")]
    public IActionResult MonitorTexto()
    {
        return Content(_monitor.ComoTexto(), "text/plain; charset=utf-8");
    }

    /// <summary>Vacia el monitor y los contadores.</summary>
    [HttpPost("udp/monitor/limpiar")]
    [RequiereCabeceraInterop]
    public IActionResult LimpiarMonitor()
    {
        _monitor.Limpiar();
        return Ok(new { mensaje = "Monitor vaciado." });
    }

    /// <summary>Guarda los ajustes del UDP de WSJT-X.</summary>
    /// <param name="cuerpo">Ajustes nuevos.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("udp/ajustes")]
    [RequiereCabeceraInterop]
    public Task<IActionResult> GuardarUdp([FromBody] ConfiguracionUdpWsjtx cuerpo, CancellationToken ct)
    {
        return GuardarSeccionAsync(cuerpo, (c, valor) => c.Udp = valor, ct);
    }

    /// <summary>Prueba de conexion: explica la causa y la accion recomendada para cada destino y para el receptor.</summary>
    [HttpPost("udp/probar")]
    [RequiereCabeceraInterop]
    public IActionResult ProbarUdp()
    {
        ConfiguracionUdpWsjtx udp = _ajustes.Interop.Udp;
        List<DiagnosticoUdp> resultados = new();

        if (!udp.EmisorActivo)
        {
            resultados.Add(new DiagnosticoUdp("emisor", "desactivado", "El emisor esta desactivado.", "Activalo para anunciar tus contactos y decodificaciones a otras aplicaciones."));
        }
        else
        {
            foreach (IPEndPoint destino in EmisorUdpWsjtx.ResolverDestinos(udp))
            {
                resultados.Add(ProbarDestino(destino));
            }

            if (resultados.Count == 0)
            {
                resultados.Add(new DiagnosticoUdp("emisor", "aviso", "No hay destinos configurados.", "Anade un destino, por ejemplo 127.0.0.1:2237."));
            }
        }

        if (udp.ReceptorActivo)
        {
            resultados.Add(_receptor.PuertoEscuchando > 0
                ? new DiagnosticoUdp("receptor", "correcto", $"Escuchando en el puerto {_receptor.PuertoEscuchando}.", "Configura WSJT-X para enviar su UDP a esa direccion y puerto.")
                : _monitor.ObtenerDiagnosticos().FirstOrDefault(d => d.Componente == "receptor") ?? new DiagnosticoUdp("receptor", "aviso", "El receptor aun no esta escuchando.", "Espera unos segundos y vuelve a probar."));
        }
        else
        {
            resultados.Add(new DiagnosticoUdp("receptor", "desactivado", "El receptor esta desactivado.", "Activalo para traer decodificaciones y contactos de WSJT-X, JTDX o MSHV."));
        }

        return Ok(resultados);
    }

    private DiagnosticoUdp ProbarDestino(IPEndPoint destino)
    {
        if (!IPAddress.IsLoopback(destino.Address))
        {
            return new DiagnosticoUdp("emisor", "aviso", $"El destino {destino} esta fuera de este equipo: UDP no confirma la entrega.", "Mira el monitor: si la aplicacion remota responde con mensajes, la conexion funciona. Revisa el cortafuegos.");
        }

        try
        {
            using UdpClient prueba = new(new IPEndPoint(IPAddress.Loopback, destino.Port));
            return new DiagnosticoUdp("emisor", "aviso", $"Ninguna aplicacion escucha en {destino}.", "Abre GridTracker, JTAlert u otra aplicacion y configurala para escuchar en esa direccion y puerto.");
        }
        catch (SocketException)
        {
            return new DiagnosticoUdp("emisor", "correcto", $"Hay una aplicacion escuchando en {destino}.", string.Empty);
        }
    }

    // ------------------------------------------------------------------ Grabar y reproducir

    /// <summary>Grabaciones disponibles y estado.</summary>
    [HttpGet("udp/grabaciones")]
    public IActionResult Grabaciones()
    {
        return Ok(new
        {
            grabando = _grabador.Grabando,
            actual = _grabador.NombreActual,
            registros = _grabador.Registros,
            reproduciendo = _reproductor.Reproduciendo,
            ficheros = _grabador.Listar().Select(f => new { nombre = f.Nombre, bytes = f.Bytes, fecha = f.Fecha })
        });
    }

    /// <summary>Empieza a grabar el trafico UDP.</summary>
    /// <param name="cuerpo">Nombre del fichero.</param>
    [HttpPost("udp/grabaciones/iniciar")]
    [RequiereCabeceraInterop]
    public IActionResult IniciarGrabacion([FromBody] GrabacionDto cuerpo)
    {
        try
        {
            string nombre = _grabador.Iniciar(cuerpo?.Nombre ?? $"grabacion-{DateTime.UtcNow:yyyyMMdd-HHmmss}");
            return Ok(new { nombre });
        }
        catch (InvalidOperationException)
        {
            return Conflict(new { mensaje = "Ya se esta grabando." });
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "No se pudo iniciar la grabacion UDP.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = "No se pudo crear el fichero de grabacion." });
        }
    }

    /// <summary>Detiene la grabacion.</summary>
    [HttpPost("udp/grabaciones/detener")]
    [RequiereCabeceraInterop]
    public IActionResult DetenerGrabacion()
    {
        _grabador.Detener();
        return Ok(new { mensaje = "Grabacion detenida." });
    }

    /// <summary>Reproduce una grabacion (los mensajes llegan al roster, al mapa y al logbook).</summary>
    /// <param name="cuerpo">Nombre y velocidad.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("udp/grabaciones/reproducir")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> Reproducir([FromBody] GrabacionDto cuerpo, CancellationToken ct)
    {
        if (cuerpo is null || string.IsNullOrWhiteSpace(cuerpo.Nombre))
        {
            return BadRequest(new { mensaje = "Falta el nombre de la grabacion." });
        }

        if (_reproductor.Reproduciendo)
        {
            return Conflict(new { mensaje = "Ya hay una reproduccion en curso." });
        }

        string ruta = _grabador.RutaDe(cuerpo.Nombre);
        ResultadoLecturaGrabacion lectura = await ReproductorUdp.LeerAsync(ruta, ct).ConfigureAwait(false);
        if (!lectura.Correcta)
        {
            return UnprocessableEntity(new { mensaje = lectura.Error });
        }

        double velocidad = cuerpo.Velocidad ?? 1.0;
        _ = Task.Run(() => _reproductor.ReproducirAsync(ruta, velocidad, CancellationToken.None), CancellationToken.None);
        return Accepted(new { mensajes = lectura.Datagramas.Count(d => d.Direccion == "in") });
    }

    /// <summary>Detiene la reproduccion en curso.</summary>
    [HttpPost("udp/grabaciones/detener-reproduccion")]
    [RequiereCabeceraInterop]
    public IActionResult DetenerReproduccion()
    {
        _reproductor.Detener();
        return Ok(new { mensaje = "Reproduccion detenida." });
    }

    // ------------------------------------------------------------------ N1MM+

    /// <summary>Ajustes de N1MM+.</summary>
    [HttpGet("n1mm/ajustes")]
    public IActionResult AjustesN1mm()
    {
        return Ok(_ajustes.Interop.N1mm);
    }

    /// <summary>Guarda los ajustes de N1MM+.</summary>
    /// <param name="cuerpo">Ajustes nuevos.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("n1mm/ajustes")]
    [RequiereCabeceraInterop]
    public Task<IActionResult> GuardarN1mm([FromBody] ConfiguracionN1mm cuerpo, CancellationToken ct)
    {
        return GuardarSeccionAsync(cuerpo, (c, valor) => c.N1mm = valor, ct);
    }

    // ------------------------------------------------------------------ Wavelog

    /// <summary>Estado de la integracion con Wavelog (nunca incluye la clave).</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("wavelog/estado")]
    public async Task<IActionResult> EstadoWavelog(CancellationToken ct)
    {
        EstadoWavelog estado = await _wavelog.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        return Ok(new { estado, ajustes = _ajustes.Interop.Wavelog, subiendo = _automatizacionWavelog.Ocupado });
    }

    /// <summary>Guarda los ajustes de Wavelog (sin credenciales).</summary>
    /// <param name="cuerpo">Ajustes nuevos.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("wavelog/ajustes")]
    [RequiereCabeceraInterop]
    public Task<IActionResult> GuardarWavelog([FromBody] ConfiguracionWavelog cuerpo, CancellationToken ct)
    {
        return GuardarSeccionAsync(cuerpo, (c, valor) => c.Wavelog = valor, ct);
    }

    /// <summary>Guarda la direccion y la clave cifradas en el almacen del equipo.</summary>
    /// <param name="cuerpo">Credenciales.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("wavelog/credenciales")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> GuardarCredencialesWavelog([FromBody] CredencialesWavelogDto cuerpo, CancellationToken ct)
    {
        if (cuerpo is null || string.IsNullOrWhiteSpace(cuerpo.Url))
        {
            return BadRequest(new { mensaje = "Falta la direccion de la instancia." });
        }

        try
        {
            await _wavelog.GuardarCredencialesAsync(cuerpo.Url, cuerpo.Clave, ct).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { mensaje = ex.Message });
        }

        return Ok(new { mensaje = "Credenciales guardadas (cifradas en este equipo)." });
    }

    /// <summary>Elimina las credenciales de Wavelog.</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpDelete("wavelog/credenciales")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> EliminarCredencialesWavelog(CancellationToken ct)
    {
        await _wavelog.EliminarCredencialesAsync(ct).ConfigureAwait(false);
        return Ok(new { mensaje = "Credenciales eliminadas." });
    }

    /// <summary>Prueba la conexion y la clave sin crear contactos.</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("wavelog/probar")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> ProbarWavelog(CancellationToken ct)
    {
        ResultadoWavelog resultado = await _wavelog.ProbarAsync(ct).ConfigureAwait(false);
        return resultado.Tipo switch
        {
            TipoResultadoWavelog.Creado => Ok(new { mensaje = "Conexion y clave correctas." }),
            TipoResultadoWavelog.ClaveInvalida => StatusCode(StatusCodes.Status502BadGateway, new { mensaje = "La instancia rechazo la clave." }),
            TipoResultadoWavelog.SinPermisos => StatusCode(StatusCodes.Status502BadGateway, new { mensaje = resultado.Mensaje }),
            TipoResultadoWavelog.SinRespuesta or TipoResultadoWavelog.LimiteExcedido => StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje = resultado.Mensaje }),
            _ => BadRequest(new { mensaje = resultado.Mensaje })
        };
    }

    /// <summary>Pide una subida a Wavelog (de los pendientes o de un rango de fechas). Se ejecuta en segundo plano.</summary>
    /// <param name="cuerpo">Rango opcional.</param>
    [HttpPost("wavelog/subir")]
    [RequiereCabeceraInterop]
    public IActionResult SubirWavelog([FromBody] SubirWavelogDto cuerpo)
    {
        DateOnly? desde = null;
        DateOnly? hasta = null;
        if (!string.IsNullOrWhiteSpace(cuerpo?.Desde) || !string.IsNullOrWhiteSpace(cuerpo?.Hasta))
        {
            if (!DateOnly.TryParseExact(cuerpo?.Desde, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateOnly d)
                || !DateOnly.TryParseExact(cuerpo?.Hasta, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateOnly h)
                || h < d)
            {
                return BadRequest(new { mensaje = "El rango de fechas no es valido (use AAAA-MM-DD y desde <= hasta)." });
            }

            desde = d;
            hasta = h;
        }

        if (!_ajustes.Interop.Wavelog.Activo)
        {
            return BadRequest(new { mensaje = "La subida a Wavelog esta desactivada." });
        }

        return _automatizacionWavelog.Solicitar(new SolicitudWavelog(desde, hasta, cuerpo?.Forzar ?? false))
            ? Accepted(new { mensaje = "Subida iniciada." })
            : Conflict(new { mensaje = "Subida en curso" });
    }

    // ------------------------------------------------------------------ ADIF

    /// <summary>Ajustes de ADIF y resumenes de la carpeta vigilada.</summary>
    [HttpGet("adif/ajustes")]
    public IActionResult AjustesAdif()
    {
        return Ok(new
        {
            ajustes = _ajustes.Interop.Adif,
            perfiles = PerfilesAdif.Todos.Select(p => p.Id),
            versionAdif = GeneradorAdif.VersionAdif,
            resumenes = _vigilante.Resumenes()
        });
    }

    /// <summary>Guarda los ajustes de ADIF y de la carpeta vigilada.</summary>
    /// <param name="cuerpo">Ajustes nuevos.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPut("adif/ajustes")]
    [RequiereCabeceraInterop]
    public Task<IActionResult> GuardarAdif([FromBody] ConfiguracionAdifInterop cuerpo, CancellationToken ct)
    {
        if (cuerpo is not null && !string.IsNullOrWhiteSpace(cuerpo.CarpetaVigilada) && cuerpo.CarpetaVigilada.Length > 260)
        {
            return Task.FromResult<IActionResult>(BadRequest(new { mensaje = "adif.carpetaVigilada: ruta demasiado larga" }));
        }

        return GuardarSeccionAsync(cuerpo, (c, valor) => c.Adif = valor, ct);
    }

    /// <summary>Importa un fichero ADIF con el perfil elegido y devuelve el resumen.</summary>
    /// <param name="archivo">Fichero .adi o .adif.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("adif/importar")]
    [RequiereCabeceraInterop]
    [RequestSizeLimit(TamanoMaximoAdif)]
    public async Task<IActionResult> ImportarAdif(IFormFile archivo, CancellationToken ct)
    {
        if (archivo is null || archivo.Length == 0)
        {
            return BadRequest(new { mensaje = "No se recibio ningun fichero o esta vacio." });
        }

        if (archivo.Length > TamanoMaximoAdif)
        {
            return BadRequest(new { mensaje = "El fichero supera el tamano maximo de 20 MB." });
        }

        string extension = Path.GetExtension(archivo.FileName).ToLowerInvariant();
        if (extension is not (".adi" or ".adif"))
        {
            return BadRequest(new { mensaje = "Solo se aceptan ficheros .adi o .adif." });
        }

        using StreamReader lector = new(archivo.OpenReadStream(), Encoding.UTF8);
        string texto = await lector.ReadToEndAsync(ct).ConfigureAwait(false);
        ConfiguracionAdifInterop adif = _ajustes.Interop.Adif;

        if (ParserAdif.Parsear(texto).TotalRegistros == 0)
        {
            return UnprocessableEntity(new { mensaje = "El fichero no contiene ningun contacto ADIF valido (se esperaba al menos un registro terminado en <EOR>)." });
        }

        ResumenImportacion resumen = await _importador.ImportarAdifAsync(texto, "adif", adif.Perfil, TimeSpan.FromMinutes(adif.ToleranciaDuplicadoMin), ct).ConfigureAwait(false);
        return Ok(new { nuevos = resumen.Nuevos, duplicados = resumen.Duplicados, rechazados = resumen.Rechazados, detalles = resumen.Detalles });
    }

    /// <summary>Exporta el logbook (o un rango de fechas) a ADIF con el perfil elegido.</summary>
    /// <param name="desde">Fecha inicial AAAA-MM-DD (opcional).</param>
    /// <param name="hasta">Fecha final AAAA-MM-DD (opcional).</param>
    /// <param name="perfil">Perfil por programa (opcional; por defecto el de los ajustes).</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpGet("adif/exportar")]
    public async Task<IActionResult> ExportarAdif([FromQuery] string? desde, [FromQuery] string? hasta, [FromQuery] string? perfil, CancellationToken ct)
    {
        DateTimeOffset? inicio = null;
        DateTimeOffset? fin = null;
        if (!string.IsNullOrWhiteSpace(desde))
        {
            if (!DateOnly.TryParseExact(desde, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateOnly d))
            {
                return BadRequest(new { mensaje = "La fecha 'desde' no es valida (AAAA-MM-DD)." });
            }

            inicio = new DateTimeOffset(d.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        }

        if (!string.IsNullOrWhiteSpace(hasta))
        {
            if (!DateOnly.TryParseExact(hasta, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateOnly h))
            {
                return BadRequest(new { mensaje = "La fecha 'hasta' no es valida (AAAA-MM-DD)." });
            }

            fin = new DateTimeOffset(h.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        }

        IReadOnlyList<Qso> todos = await _repositorioQso.ObtenerTodosAsync(ct).ConfigureAwait(false);
        List<Qso> seleccion = todos
            .Where(q => (inicio is null || q.FechaHoraInicio >= inicio) && (fin is null || q.FechaHoraInicio < fin))
            .OrderBy(q => q.FechaHoraInicio)
            .ToList();

        IReadOnlyDictionary<Guid, string> extras = await _camposAdif.ObtenerVariosAsync(seleccion.Select(q => q.Id).ToList(), ct).ConfigureAwait(false);
        PerfilAdif elegido = PerfilesAdif.Obtener(string.IsNullOrWhiteSpace(perfil) ? _ajustes.Interop.Adif.Perfil : perfil);
        string contenido = ExportadorAdif.Exportar(seleccion, extras, elegido, _ajustes.LocalizadorPropio);
        return File(Encoding.UTF8.GetBytes(contenido), "text/plain; charset=utf-8", $"radioaficionado-{DateTime.UtcNow:yyyyMMdd}.adi");
    }

    // ------------------------------------------------------------------ Prefijos

    /// <summary>Tabla de prefijos en uso.</summary>
    [HttpGet("prefijos")]
    public IActionResult Prefijos()
    {
        return Ok(new { personalizada = _prefijos.Version is not null, version = _prefijos.Version, entidades = _prefijos.Entidades, ruta = _prefijos.Ruta });
    }

    /// <summary>Carga un fichero de prefijos estandar. Si esta danado conserva la tabla anterior.</summary>
    /// <param name="cuerpo">Ruta del fichero.</param>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("prefijos/cargar")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> CargarPrefijos([FromBody] RutaPrefijosDto cuerpo, CancellationToken ct)
    {
        if (cuerpo is null || string.IsNullOrWhiteSpace(cuerpo.Ruta) || cuerpo.Ruta.Length > 260)
        {
            return BadRequest(new { mensaje = "Falta la ruta del fichero." });
        }

        ResultadoCargaPrefijos resultado = await _prefijos.CargarAsync(cuerpo.Ruta.Trim(), ct).ConfigureAwait(false);
        if (resultado.Tabla is null)
        {
            return UnprocessableEntity(new { mensaje = resultado.Error, conservada = _prefijos.Version ?? "catalogo interno" });
        }

        await _ajustes.GuardarAsync(c => c.RutaFicheroPrefijos = cuerpo.Ruta.Trim(), ct).ConfigureAwait(false);
        return Ok(new { version = resultado.Tabla.Version, entidades = resultado.Entidades });
    }

    /// <summary>Vuelve al catalogo interno de entidades.</summary>
    /// <param name="ct">Cancelacion.</param>
    [HttpPost("prefijos/restablecer")]
    [RequiereCabeceraInterop]
    public async Task<IActionResult> RestablecerPrefijos(CancellationToken ct)
    {
        _prefijos.Restablecer();
        await _ajustes.GuardarAsync(c => c.RutaFicheroPrefijos = string.Empty, ct).ConfigureAwait(false);
        return Ok(new { mensaje = "Se usa el catalogo interno." });
    }

    // ------------------------------------------------------------------ Comunes

    private async Task<IActionResult> GuardarSeccionAsync<T>(T? cuerpo, Action<ConfiguracionInteroperabilidad, T> aplicar, CancellationToken ct)
        where T : class
    {
        if (cuerpo is null)
        {
            return BadRequest(new { mensaje = "Falta el cuerpo de la peticion." });
        }

        try
        {
            await _ajustes.GuardarAsync(c =>
            {
                aplicar(c, cuerpo);
                string? error = ProveedorAjustesInterop.Validar(c);
                if (error is not null)
                {
                    throw new ArgumentException(error);
                }
            }, ct).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { mensaje = ex.Message });
        }

        return Ok(cuerpo);
    }
}
