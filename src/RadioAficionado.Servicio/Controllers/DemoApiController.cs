using System.IO.Compression;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Infraestructura.Demo;
using RadioAficionado.Servicio.Demo;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo para iniciar la demo.</summary>
/// <param name="EscenarioId">Escenario predefinido (si es nulo y hay <see cref="Escenario"/>, se usa el propio).</param>
/// <param name="Escenario">Escenario propio completo (con semilla).</param>
/// <param name="Semilla">Semilla que sustituye a la del escenario elegido (para repetir una banda).</param>
/// <param name="Indicativo">Indicativo propio.</param>
/// <param name="Cuadricula">Cuadricula propia.</param>
public sealed record IniciarDemoDto(string? EscenarioId, EscenarioDemo? Escenario, long? Semilla, string? Indicativo, string? Cuadricula);

/// <summary>Cuerpo para fijar un fallo.</summary>
/// <param name="Fallo">Nombre del fallo (<c>Ninguno</c>, <c>Desconexion</c>, <c>RetardoControl</c>, <c>TransmisionAtascada</c>, <c>AudioConPerdidas</c>).</param>
public sealed record FalloDemoDto(string? Fallo);

/// <summary>Cuerpo con un booleano.</summary>
/// <param name="Activa">Valor.</param>
public sealed record InterruptorDemoDto(bool Activa);

/// <summary>Cuerpo con un mensaje de texto.</summary>
/// <param name="Mensaje">Texto del mensaje.</param>
public sealed record MensajeDemoDto(string? Mensaje);

/// <summary>Cuerpo para grabar.</summary>
/// <param name="Nombre">Nombre de la sesion.</param>
/// <param name="Etiquetas">Etiquetas.</param>
/// <param name="Notas">Notas.</param>
/// <param name="Indicativo">Indicativo propio (permite anonimizar despues).</param>
/// <param name="Cuadricula">Cuadricula propia.</param>
public sealed record GrabarSesionDto(string? Nombre, string[]? Etiquetas, string? Notas, string? Indicativo, string? Cuadricula);

/// <summary>Cuerpo de las acciones del reproductor.</summary>
/// <param name="Accion"><c>reproducir</c>, <c>pausar</c>, <c>reanudar</c>, <c>detener</c>, <c>saltar</c>, <c>velocidad</c>, <c>bucle</c>, <c>marcador</c>, <c>periodo</c>, <c>cerrar</c>.</param>
/// <param name="Valor">Segundos de destino o velocidad.</param>
/// <param name="Hasta">Fin del bucle en segundos.</param>
public sealed record AccionReproductorDto(string? Accion, double? Valor, double? Hasta);

/// <summary>Cuerpo de la clave del kiosco.</summary>
/// <param name="Clave">Clave en claro (nunca se guarda ni se registra).</param>
public sealed record ClaveKioscoDto(string? Clave);

/// <summary>
/// API local del modo demo, de las sesiones y del kiosco.
/// </summary>
/// <remarks>
/// <para>Contrato de errores: 400 parametros invalidos, 403 no autorizado (sin cabecera del panel o fuera del equipo), 404 sesion o escenario
/// no encontrado, 409 radio real activa o transmitiendo, demo o grabacion ya en curso, 413 archivo demasiado grande, 422 sesion de version no
/// soportada o con huellas que no coinciden o archivo sospechoso, 507 disco insuficiente, 500 error interno generico (detalle en el registro).</para>
/// <para>Cada error lleva <c>codigoMensaje</c> (<c>Demo_Err_*</c>) que la interfaz traduce a es o en.</para>
/// </remarks>
[Route("api/demo")]
[ApiController]
[RequierePanelRig]
public sealed class DemoApiController : ControllerBase
{
    private const long MaximoImportacionBytes = 512L * 1024 * 1024;

    private readonly ServicioModoDemo _demo;
    private readonly ServicioSesiones _sesiones;
    private readonly ServicioKiosco _kiosco;
    private readonly ILogger<DemoApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="demo">Orquestador de la demo.</param>
    /// <param name="sesiones">Sesiones.</param>
    /// <param name="kiosco">Kiosco.</param>
    /// <param name="logger">Registro.</param>
    public DemoApiController(ServicioModoDemo demo, ServicioSesiones sesiones, ServicioKiosco kiosco, ILogger<DemoApiController> logger)
    {
        _demo = demo ?? throw new ArgumentNullException(nameof(demo));
        _sesiones = sesiones ?? throw new ArgumentNullException(nameof(sesiones));
        _kiosco = kiosco ?? throw new ArgumentNullException(nameof(kiosco));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private ObjectResult Error(int estado, string codigo, string mensaje) => new(new { mensaje, codigoMensaje = codigo }) { StatusCode = estado };

    private async Task<IActionResult> EjecutarAsync(Func<Task<IActionResult>> accion)
    {
        try
        {
            return await accion().ConfigureAwait(false);
        }
        catch (ModoDemoException ex)
        {
            return Error(ex.EstadoHttp, ex.Codigo, ex.Message);
        }
        catch (OperationCanceledException)
        {
            return Error(StatusCodes.Status499ClientClosedRequest, "cancelado", "Operacion cancelada.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error interno en la API de demo (CorrelationId {Id}).", HttpContext.TraceIdentifier);
            return Error(StatusCodes.Status500InternalServerError, "error_interno", "Error interno.");
        }
    }

    // ------------------------------------------------------------------ Demo

    /// <summary>Escenarios predefinidos.</summary>
    /// <returns>Lista de escenarios.</returns>
    [HttpGet("escenarios")]
    public IActionResult Escenarios() => Ok(CatalogoEscenariosDemo.Todos);

    /// <summary>Estado de la demo, de las sesiones y del kiosco.</summary>
    /// <returns>Estado.</returns>
    [HttpGet("estado")]
    public IActionResult Estado() => Ok(new { demo = _demo.Estado(), sesiones = _sesiones.Estado(), kiosco = _kiosco.Estado() });

    /// <summary>Entra en modo demo con un escenario.</summary>
    /// <param name="cuerpo">Escenario y datos propios.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado de la demo.</returns>
    [HttpPost("iniciar")]
    public Task<IActionResult> Iniciar([FromBody] IniciarDemoDto cuerpo, CancellationToken ct) => EjecutarAsync(async () =>
    {
        EscenarioDemo? escenario = cuerpo.Escenario;
        if (escenario is null)
        {
            escenario = CatalogoEscenariosDemo.Buscar(cuerpo.EscenarioId ?? CatalogoEscenariosDemo.IdPorDefecto);
        }

        if (escenario is null)
        {
            return Error(StatusCodes.Status404NotFound, "Demo_Err_EscenarioNoEncontrado", "Escenario no encontrado.");
        }

        if (cuerpo.Semilla is long semilla)
        {
            escenario = escenario with { Semilla = semilla };
        }

        if (escenario.FrecuenciaHz <= 0 || escenario.FrecuenciaHz > 10_000_000_000L || escenario.PotenciaVatios < 0 || escenario.PotenciaVatios > 1000)
        {
            return Error(StatusCodes.Status400BadRequest, "Demo_Err_ParametrosInvalidos", "Frecuencia o potencia fuera de rango.");
        }

        await _demo.IniciarAsync(escenario, cuerpo.Indicativo, cuerpo.Cuadricula, ct).ConfigureAwait(false);
        return Ok(_demo.Estado());
    });

    /// <summary>Sale de la demo o de la reproduccion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado.</returns>
    [HttpPost("salir")]
    public Task<IActionResult> Salir(CancellationToken ct) => EjecutarAsync(async () =>
    {
        await _sesiones.CerrarReproduccionAsync(ct).ConfigureAwait(false);
        await _demo.SalirAsync(true, ct).ConfigureAwait(false);
        return Ok(_demo.Estado());
    });

    /// <summary>Cambia la dificultad en caliente.</summary>
    /// <param name="dificultad">Nueva dificultad.</param>
    /// <returns>Dificultad vigente.</returns>
    [HttpPost("dificultad")]
    public Task<IActionResult> Dificultad([FromBody] ConfiguracionDificultad dificultad) => EjecutarAsync(() =>
    {
        _demo.CambiarDificultad(dificultad);
        return Task.FromResult<IActionResult>(Ok(_demo.Estado()));
    });

    /// <summary>Inyecta o retira un fallo del radio simulado.</summary>
    /// <param name="cuerpo">Fallo.</param>
    /// <returns>Estado.</returns>
    [HttpPost("fallo")]
    public Task<IActionResult> Fallo([FromBody] FalloDemoDto cuerpo) => EjecutarAsync(() =>
    {
        if (!Enum.TryParse(cuerpo.Fallo, true, out FalloRadioDemo fallo))
        {
            return Task.FromResult<IActionResult>(Error(StatusCodes.Status400BadRequest, "Demo_Err_ParametrosInvalidos", "Fallo desconocido."));
        }

        _demo.FijarFallo(fallo);
        return Task.FromResult<IActionResult>(Ok(_demo.Estado()));
    });

    /// <summary>Activa o desactiva la demostracion a distancia (estado hacia la Web marcado como simulado).</summary>
    /// <param name="cuerpo">Valor.</param>
    /// <returns>Estado.</returns>
    [HttpPost("remota")]
    public IActionResult Remota([FromBody] InterruptorDemoDto cuerpo)
    {
        _demo.FijarDemostracionRemota(cuerpo.Activa);
        return Ok(_demo.Estado());
    }

    /// <summary>El usuario transmite un mensaje de practica (las estaciones virtuales contestan en el periodo siguiente).</summary>
    /// <param name="cuerpo">Mensaje.</param>
    /// <returns>Respuesta prevista de la estacion virtual.</returns>
    [HttpPost("transmitir")]
    public Task<IActionResult> Transmitir([FromBody] MensajeDemoDto cuerpo) => EjecutarAsync(() =>
    {
        if (string.IsNullOrWhiteSpace(cuerpo.Mensaje) || cuerpo.Mensaje.Length > 100)
        {
            return Task.FromResult<IActionResult>(Error(StatusCodes.Status400BadRequest, "Demo_Err_ParametrosInvalidos", "Mensaje vacio o demasiado largo."));
        }

        RespuestaVirtual? respuesta = _demo.Transmitir(cuerpo.Mensaje);
        return Task.FromResult<IActionResult>(Ok(new { respondera = respuesta is not null, estacion = respuesta?.Indicativo, mensaje = respuesta?.Texto, contactoCompletado = respuesta?.ContactoCompletado ?? false }));
    });

    /// <summary>Contactos del libro de practica.</summary>
    /// <returns>Lista de contactos.</returns>
    [HttpGet("contactos")]
    public IActionResult Contactos() => Ok(_demo.Contactos);

    /// <summary>Libro de practica en ADIF.</summary>
    /// <returns>Fichero ADIF.</returns>
    [HttpGet("contactos/adif")]
    public IActionResult ContactosAdif()
    {
        ManifiestoSesion manifiesto = new() { InicioUtc = DateTimeOffset.UtcNow };
        List<EventoSesion> eventos = _demo.Contactos.Select(c => EventoSesion.Crear(UtilidadesSesion.TipoContacto, 0, c.Inicio, new { indicativo = c.Indicativo, localizador = c.Localizador, inicio = c.Inicio.ToString("O", System.Globalization.CultureInfo.InvariantCulture), snrEnviado = c.SnrEnviado, snrRecibido = c.SnrRecibido, frecuenciaHz = c.FrecuenciaHz, modo = c.Modo })).ToList();
        SesionLeida sesion = new(manifiesto, eventos, new ResultadoValidacionSesion(true, manifiesto, Array.Empty<string>(), Array.Empty<string>(), null));
        string adif = ExportadorSesion.ExportarAdif(sesion, new OpcionesExportacion(false));
        return File(Encoding.UTF8.GetBytes(adif), "text/plain; charset=utf-8", "practica.adi");
    }

    // ------------------------------------------------------------------ Sesiones

    /// <summary>Lista las sesiones de la biblioteca.</summary>
    /// <param name="q">Texto a buscar (nombre, etiqueta, fecha o indicativo).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sesiones y estado de la cuota.</returns>
    [HttpGet("sesiones")]
    public Task<IActionResult> Sesiones([FromQuery] string? q, CancellationToken ct) => EjecutarAsync(async () =>
    {
        IReadOnlyList<ResumenSesion> lista = await _sesiones.Biblioteca.ListarAsync(q, ct).ConfigureAwait(false);
        bool superada = _sesiones.Biblioteca.CuotaSuperada;
        IReadOnlyList<Guid> propuesta = superada ? await _sesiones.Biblioteca.ProponerBorradoAsync().ConfigureAwait(false) : Array.Empty<Guid>();
        return Ok(new { sesiones = lista, usadoBytes = _sesiones.Biblioteca.EspacioUsado(), cuotaBytes = _sesiones.Biblioteca.CuotaBytes, cuotaSuperada = superada, propuestaBorrado = propuesta });
    });

    /// <summary>Inicia una grabacion.</summary>
    /// <param name="cuerpo">Nombre, etiquetas y notas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Identificador de la sesion.</returns>
    [HttpPost("sesiones/grabar")]
    public Task<IActionResult> Grabar([FromBody] GrabarSesionDto cuerpo, CancellationToken ct) => EjecutarAsync(async () =>
    {
        Guid id = await _sesiones.IniciarGrabacionAsync(cuerpo.Nombre, cuerpo.Etiquetas, cuerpo.Notas, cuerpo.Indicativo, cuerpo.Cuadricula, ct).ConfigureAwait(false);
        return Ok(new { id });
    });

    /// <summary>Para la grabacion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Nombre del archivo de la sesion.</returns>
    [HttpPost("sesiones/parar")]
    public Task<IActionResult> Parar(CancellationToken ct) => EjecutarAsync(async () =>
    {
        string ruta = await _sesiones.DetenerGrabacionAsync(ct).ConfigureAwait(false);
        return Ok(new { archivo = Path.GetFileName(ruta) });
    });

    /// <summary>Anade un marcador a la grabacion.</summary>
    /// <param name="cuerpo">Texto.</param>
    /// <returns>Sin contenido.</returns>
    [HttpPost("sesiones/marcador")]
    public IActionResult Marcador([FromBody] MensajeDemoDto cuerpo)
    {
        _sesiones.Marcador(cuerpo.Mensaje ?? string.Empty);
        return NoContent();
    }

    /// <summary>Anade una nota a la grabacion.</summary>
    /// <param name="cuerpo">Texto.</param>
    /// <returns>Sin contenido.</returns>
    [HttpPost("sesiones/nota")]
    public IActionResult Nota([FromBody] MensajeDemoDto cuerpo)
    {
        _sesiones.Nota(cuerpo.Mensaje ?? string.Empty);
        return NoContent();
    }

    /// <summary>Guarda el ultimo minuto con un clic.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Nombre del archivo.</returns>
    [HttpPost("sesiones/ultimo-minuto")]
    public Task<IActionResult> UltimoMinuto(CancellationToken ct) => EjecutarAsync(async () =>
    {
        string ruta = await _sesiones.GuardarUltimoMinutoAsync(ct).ConfigureAwait(false);
        return Ok(new { archivo = Path.GetFileName(ruta) });
    });

    /// <summary>Activa o desactiva la grabacion automatica de cada contacto.</summary>
    /// <param name="cuerpo">Valor.</param>
    /// <returns>Estado.</returns>
    [HttpPost("sesiones/auto-contactos")]
    public IActionResult AutoContactos([FromBody] InterruptorDemoDto cuerpo)
    {
        _sesiones.AutoGrabarContactos = cuerpo.Activa;
        return Ok(_sesiones.Estado());
    }

    /// <summary>Abre una sesion para reproducirla (la valida y entra en modo reproduccion).</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Avisos de validacion.</returns>
    [HttpPost("sesiones/{id:guid}/abrir")]
    public Task<IActionResult> Abrir(Guid id, CancellationToken ct) => EjecutarAsync(async () =>
    {
        ResultadoValidacionSesion resultado = await _sesiones.AbrirParaReproducirAsync(id, ct).ConfigureAwait(false);
        return Ok(new { avisos = resultado.Avisos, duracion = resultado.Manifiesto?.DuracionSegundos, nombre = resultado.Manifiesto?.Nombre });
    });

    /// <summary>Controla el reproductor.</summary>
    /// <param name="cuerpo">Accion y valores.</param>
    /// <returns>Estado.</returns>
    [HttpPost("reproduccion")]
    public Task<IActionResult> Reproduccion([FromBody] AccionReproductorDto cuerpo) => EjecutarAsync(async () =>
    {
        ReproductorSesion? r = _sesiones.Reproductor;
        if (r is null)
        {
            return Error(StatusCodes.Status409Conflict, "Demo_Err_SinSesionAbierta", "No hay ninguna sesion abierta.");
        }

        switch ((cuerpo.Accion ?? string.Empty).ToLowerInvariant())
        {
            case "reproducir":
                _ = r.IniciarAsync();
                break;
            case "pausar":
                r.Pausar();
                break;
            case "reanudar":
                r.Reanudar();
                break;
            case "detener":
                await r.DetenerAsync().ConfigureAwait(false);
                break;
            case "saltar":
                r.SaltarA(cuerpo.Valor ?? 0);
                break;
            case "velocidad":
                r.FijarVelocidad(cuerpo.Valor ?? 1.0);
                break;
            case "bucle":
                r.FijarBucle(cuerpo.Valor ?? 0, cuerpo.Hasta ?? 0);
                break;
            case "marcador":
                r.SaltarAlSiguienteMarcador();
                break;
            case "periodo":
                r.AvanzarPeriodo();
                break;
            case "cerrar":
                await _sesiones.CerrarReproduccionAsync().ConfigureAwait(false);
                return Ok(_sesiones.Estado());
            default:
                return Error(StatusCodes.Status400BadRequest, "Demo_Err_ParametrosInvalidos", "Accion desconocida.");
        }

        return Ok(new { estado = _sesiones.Estado(), marcadores = r.Marcadores.Select(m => new { segundos = m.Segundos, texto = m.Texto }) });
    });

    /// <summary>Exporta una sesion.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="formato"><c>sesion</c>, <c>adif</c>, <c>wsjtx</c> o <c>soporte</c>.</param>
    /// <param name="anonimizar">True para eliminar el indicativo y la cuadricula propios.</param>
    /// <param name="audio">True para incluir el audio.</param>
    /// <param name="aceptoAvisoAudio">Necesario si se anonimiza e incluye audio: la senal puede contener el indicativo.</param>
    /// <param name="indicativo">Indicativo propio si el manifiesto no lo trae.</param>
    /// <param name="cuadricula">Cuadricula propia si el manifiesto no la trae.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>El archivo exportado.</returns>
    [HttpGet("sesiones/{id:guid}/exportar")]
    public Task<IActionResult> Exportar(Guid id, [FromQuery] string formato = "sesion", [FromQuery] bool anonimizar = false, [FromQuery] bool audio = true, [FromQuery] bool aceptoAvisoAudio = false, [FromQuery] string? indicativo = null, [FromQuery] string? cuadricula = null, CancellationToken ct = default) => EjecutarAsync(async () =>
    {
        string? ruta = _sesiones.Biblioteca.BuscarRuta(id);
        if (ruta is null)
        {
            return Error(StatusCodes.Status404NotFound, "Demo_Err_SesionNoEncontrada", "Sesion no encontrada.");
        }

        bool soporte = string.Equals(formato, "soporte", StringComparison.OrdinalIgnoreCase);
        if (soporte)
        {
            anonimizar = true;
            audio = false;
        }

        using ContenidoZipSesion contenido = new(ruta);
        (SesionLeida? sesion, ResultadoValidacionSesion resultado) = ValidadorSesion.Leer(contenido);
        if (sesion is null)
        {
            return Error(StatusCodes.Status422UnprocessableEntity, resultado.Errores.FirstOrDefault() ?? "Demo_Err_ArchivoCorrupto", "Sesion no valida.");
        }

        string? propio = string.IsNullOrWhiteSpace(indicativo) ? sesion.Manifiesto.Indicativo : indicativo;
        string? grid = string.IsNullOrWhiteSpace(cuadricula) ? sesion.Manifiesto.Cuadricula : cuadricula;
        if (anonimizar && string.IsNullOrWhiteSpace(propio))
        {
            return Error(StatusCodes.Status400BadRequest, "Demo_Err_IndicativoNecesario", "Hace falta el indicativo propio para anonimizar.");
        }

        if (anonimizar && audio && !aceptoAvisoAudio)
        {
            return Error(StatusCodes.Status400BadRequest, "Demo_Err_AvisoAudio", "El audio puede contener el indicativo codificado: acepte el aviso o excluya el audio.");
        }

        OpcionesExportacion opciones = new(anonimizar, propio, grid, audio);
        string nombreBase = "sesion-" + sesion.Manifiesto.InicioUtc.UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        switch (formato.ToLowerInvariant())
        {
            case "adif":
                return File(Encoding.UTF8.GetBytes(ExportadorSesion.ExportarAdif(sesion, opciones)), "text/plain; charset=utf-8", nombreBase + ".adi");
            case "wsjtx":
                string temporal = Path.Combine(Path.GetTempPath(), "ra-export-" + Guid.NewGuid().ToString("N"));
                try
                {
                    IReadOnlyList<string> escritos = ExportadorSesion.ExportarEstiloWsjtx(sesion, contenido, temporal, opciones);
                    using MemoryStream memoria = new();
                    using (ZipArchive zip = new(memoria, ZipArchiveMode.Create, true))
                    {
                        foreach (string fichero in escritos)
                        {
                            zip.CreateEntryFromFile(fichero, Path.GetRelativePath(temporal, fichero).Replace('\\', '/'));
                        }
                    }

                    return File(memoria.ToArray(), "application/zip", nombreBase + "-wsjtx.zip");
                }
                finally
                {
                    if (Directory.Exists(temporal))
                    {
                        Directory.Delete(temporal, true);
                    }
                }

            case "sesion":
            case "soporte":
                string salida = Path.Combine(Path.GetTempPath(), "ra-export-" + Guid.NewGuid().ToString("N") + EmpaquetadorRasesion.Extension);
                try
                {
                    await ExportadorSesion.ExportarArchivoUnicoAsync(sesion, contenido, salida, opciones, ct).ConfigureAwait(false);
                    byte[] bytes = await System.IO.File.ReadAllBytesAsync(salida, ct).ConfigureAwait(false);
                    return File(bytes, "application/octet-stream", nombreBase + (anonimizar ? "-anonima" : string.Empty) + EmpaquetadorRasesion.Extension);
                }
                finally
                {
                    if (System.IO.File.Exists(salida))
                    {
                        System.IO.File.Delete(salida);
                    }
                }

            default:
                return Error(StatusCodes.Status400BadRequest, "Demo_Err_ParametrosInvalidos", "Formato desconocido.");
        }
    });

    /// <summary>Importa una sesion recibida (dato no confiable: se valida antes de copiarla).</summary>
    /// <param name="archivo">Archivo <c>.rasesion</c>.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la validacion.</returns>
    [HttpPost("sesiones/importar")]
    [RequestSizeLimit(MaximoImportacionBytes)]
    public Task<IActionResult> Importar(IFormFile archivo, CancellationToken ct) => EjecutarAsync(async () =>
    {
        if (archivo is null || archivo.Length == 0)
        {
            return Error(StatusCodes.Status400BadRequest, "Demo_Err_ParametrosInvalidos", "Falta el archivo.");
        }

        if (archivo.Length > MaximoImportacionBytes)
        {
            return Error(StatusCodes.Status413PayloadTooLarge, "Demo_Err_TamanoDesproporcionado", "Archivo demasiado grande.");
        }

        string temporal = Path.Combine(Path.GetTempPath(), "ra-import-" + Guid.NewGuid().ToString("N") + EmpaquetadorRasesion.Extension);
        try
        {
            await using (FileStream destino = new(temporal, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await archivo.CopyToAsync(destino, ct).ConfigureAwait(false);
            }

            ResultadoValidacionSesion resultado = await _sesiones.Biblioteca.ImportarAsync(temporal, ct).ConfigureAwait(false);
            if (!resultado.Valida)
            {
                int estado = resultado.Errores.Contains("Demo_Err_TamanoDesproporcionado") ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status422UnprocessableEntity;
                return new ObjectResult(new { mensaje = "Sesion rechazada.", codigoMensaje = resultado.Errores.FirstOrDefault() ?? "Demo_Err_ArchivoCorrupto", errores = resultado.Errores, versionNecesaria = resultado.VersionAplicacionNecesaria }) { StatusCode = estado };
            }

            return Ok(new { avisos = resultado.Avisos });
        }
        finally
        {
            if (System.IO.File.Exists(temporal))
            {
                System.IO.File.Delete(temporal);
            }
        }
    });

    /// <summary>Recupera una grabacion interrumpida hasta el ultimo evento valido.</summary>
    /// <param name="id">Identificador de la sesion sin cerrar.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Nombre del archivo recuperado.</returns>
    [HttpPost("sesiones/{id:guid}/recuperar")]
    public Task<IActionResult> Recuperar(Guid id, CancellationToken ct) => EjecutarAsync(async () =>
    {
        string? ruta = await _sesiones.Biblioteca.RecuperarAsync(id, ct).ConfigureAwait(false);
        return ruta is null ? Error(StatusCodes.Status404NotFound, "Demo_Err_SesionNoEncontrada", "No hay nada que recuperar.") : Ok(new { archivo = Path.GetFileName(ruta) });
    });

    /// <summary>Borra una sesion. Exige confirmacion explicita.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="confirmar">Debe ser <c>true</c>: nada se borra sin confirmar.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Sin contenido.</returns>
    [HttpDelete("sesiones/{id:guid}")]
    public Task<IActionResult> Borrar(Guid id, [FromQuery] bool confirmar, CancellationToken ct) => EjecutarAsync(async () =>
    {
        if (!confirmar)
        {
            return Error(StatusCodes.Status409Conflict, "Demo_Err_FaltaConfirmacion", "Confirme el borrado de la sesion.");
        }

        bool existia = await _sesiones.Biblioteca.BorrarAsync(id, ct).ConfigureAwait(false);
        return existia ? NoContent() : Error(StatusCodes.Status404NotFound, "Demo_Err_SesionNoEncontrada", "Sesion no encontrada.");
    });

    // ------------------------------------------------------------------ Kiosco

    /// <summary>Inicia el modo kiosco.</summary>
    /// <param name="cuerpo">Clave de salida opcional.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado del kiosco.</returns>
    [HttpPost("kiosco/iniciar")]
    public Task<IActionResult> KioscoIniciar([FromBody] ClaveKioscoDto cuerpo, CancellationToken ct) => EjecutarAsync(async () =>
    {
        await _kiosco.IniciarAsync(cuerpo.Clave, ct).ConfigureAwait(false);
        return Ok(_kiosco.Estado());
    });

    /// <summary>Muestra la pausa del kiosco (alguien toco la pantalla).</summary>
    /// <returns>Estado del kiosco.</returns>
    [HttpPost("kiosco/pausa")]
    public IActionResult KioscoPausa()
    {
        _kiosco.Pausar();
        return Ok(_kiosco.Estado());
    }

    /// <summary>Continua tras la pausa.</summary>
    /// <returns>Estado del kiosco.</returns>
    [HttpPost("kiosco/continuar")]
    public IActionResult KioscoContinuar()
    {
        _kiosco.Continuar();
        return Ok(_kiosco.Estado());
    }

    /// <summary>Sale del kiosco con la clave (si la hay).</summary>
    /// <param name="cuerpo">Clave escrita.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado del kiosco, o 403 si la clave no coincide.</returns>
    [HttpPost("kiosco/salir")]
    public Task<IActionResult> KioscoSalir([FromBody] ClaveKioscoDto cuerpo, CancellationToken ct) => EjecutarAsync(async () =>
    {
        bool salio = await _kiosco.SalirAsync(cuerpo.Clave, ct).ConfigureAwait(false);
        return salio ? Ok(_kiosco.Estado()) : Error(StatusCodes.Status403Forbidden, "Demo_Err_ClaveIncorrecta", "Clave incorrecta.");
    });
}
