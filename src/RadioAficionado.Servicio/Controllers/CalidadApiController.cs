using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Calidad;
using RadioAficionado.Servicio.Calidad;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo del cambio de ajustes del motor.</summary>
/// <param name="MotorPorModo">Motor por modo (<c>Propio</c>, <c>ExternoWsjtx</c> o <c>Ambos</c>).</param>
/// <param name="Perfil">Perfil de rendimiento (<c>Ahorro</c>, <c>Normal</c> o <c>Maxima</c>).</param>
/// <param name="UmbralSugerenciaPuntos">Umbral de sugerencia en puntos porcentuales.</param>
/// <param name="CarpetaWsjtx">Carpeta de WSJT-X (opcional).</param>
/// <param name="CarpetaWav">Carpeta de grabaciones (opcional).</param>
public sealed record AjustesCalidadDto(Dictionary<string, string>? MotorPorModo, string? Perfil, double? UmbralSugerenciaPuntos, string? CarpetaWsjtx, string? CarpetaWav);

/// <summary>
/// API local de calidad de decodificadores: estado del motor externo, mediciones, informes (listar, ver, exportar, comparar), historial de
/// WSJT-X, WAV sueltos, ajustes, salud en vivo y casos dorados.
/// </summary>
/// <remarks>
/// Contrato de errores: 400 parametro invalido, 403 no autorizado (sin cabecera del panel o fuera del equipo), 404 no encontrado,
/// 409 medicion en curso, 422 fichero no valido, 503 motor externo o carpeta no disponible, 500 error interno generico.
/// </remarks>
[Route("api/calidad")]
[ApiController]
[RequierePanelRig]
public sealed class CalidadApiController : ControllerBase
{
    private const long MaximoWavBytes = 12L * 1024 * 1024;
    private const long MaximoHistorialBytes = 64L * 1024 * 1024;

    private readonly ServicioCalidad _calidad;
    private readonly ServicioSaludDecodificacion _salud;
    private readonly ILogger<CalidadApiController> _logger;

    /// <summary>Crea el controlador.</summary>
    /// <param name="calidad">Servicio de calidad.</param>
    /// <param name="salud">Vigilante de salud.</param>
    /// <param name="logger">Registro.</param>
    public CalidadApiController(ServicioCalidad calidad, ServicioSaludDecodificacion salud, ILogger<CalidadApiController> logger)
    {
        _calidad = calidad ?? throw new ArgumentNullException(nameof(calidad));
        _salud = salud ?? throw new ArgumentNullException(nameof(salud));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private ObjectResult Error(int codigo, string codigoMensaje) => StatusCode(codigo, new { mensaje = codigoMensaje, codigoMensaje });

    /// <summary>Estado general: motor externo, decodificadores propios, ajustes, medicion, reloj y sugerencias.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado.</returns>
    [HttpGet("estado")]
    public async Task<IActionResult> Estado(CancellationToken ct)
    {
        try
        {
            object motor = await _calidad.EstadoMotorAsync(ct).ConfigureAwait(false);
            IReadOnlyList<string> informes = _calidad.Informes.Listar();
            object[] sugerencias = Array.Empty<object>();
            if (informes.Count > 0)
            {
                string? json = await _calidad.Informes.LeerAsync(informes[0], ct).ConfigureAwait(false);
                InformeCalidad? ultimo = json is null ? null : InformeCalidad.DeJson(json);
                MotorExternoWsjtx m = await _calidad.ObtenerMotorAsync(ct).ConfigureAwait(false);
                if (ultimo is not null)
                {
                    sugerencias = SugeridorMotor.Sugerir(ultimo, m.Disponibilidad.Disponible, _calidad.Ajustes.UmbralSugerenciaPuntos)
                        .Select(s => (object)new { modo = s.Modo, motor = s.Sugerido.ToString(), puntos = s.DiferenciaPuntos, motivo = s.Motivo }).ToArray();
                }
            }

            return Ok(new
            {
                motor,
                propios = _calidad.CapacidadesPropias(),
                ajustes = new
                {
                    motorPorModo = _calidad.Ajustes.MotorPorModo.ToDictionary(p => p.Key, p => p.Value.ToString()),
                    perfil = _calidad.Ajustes.Perfil.ToString(),
                    umbralSugerenciaPuntos = _calidad.Ajustes.UmbralSugerenciaPuntos,
                    carpetaWsjtx = _calidad.Ajustes.CarpetaWsjtx,
                    carpetaWav = _calidad.Ajustes.CarpetaWav,
                    carpetaWavEfectiva = _calidad.CarpetaWavPorDefecto()
                },
                medicion = _calidad.Medicion,
                informes = informes.Count,
                sugerencias
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Fallo al obtener el estado de calidad.");
            return Error(500, "error_interno");
        }
    }

    /// <summary>Comprobacion del reloj del equipo contra el servidor de hora (umbral de 1 s).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado del reloj.</returns>
    [HttpGet("reloj")]
    public async Task<IActionResult> Reloj(CancellationToken ct) => Ok(await _calidad.EstadoRelojAsync(ct).ConfigureAwait(false));

    /// <summary>Salud de la decodificacion en vivo (medias por banda y hora y avisos).</summary>
    /// <returns>Estado de salud.</returns>
    [HttpGet("salud")]
    public IActionResult Salud() => Ok(new
    {
        estados = _salud.Monitor.Estados(),
        avisos = _salud.AvisosRecientes().Select(a => new { cuando = a.Cuando, banda = a.Aviso.Banda, horaUtc = a.Aviso.HoraUtc, actual = a.Aviso.Actual, media = a.Aviso.Media })
    });

    /// <summary>Lista los informes guardados con su resumen.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lista de informes.</returns>
    [HttpGet("informes")]
    public async Task<IActionResult> ListarInformes(CancellationToken ct)
    {
        List<object> lista = new();
        foreach (string id in _calidad.Informes.Listar())
        {
            string? json = await _calidad.Informes.LeerAsync(id, ct).ConfigureAwait(false);
            InformeCalidad? informe = json is null ? null : InformeCalidad.DeJson(json);
            if (informe is not null)
            {
                lista.Add(new { id, titulo = informe.Titulo, fecha = informe.Entorno.FechaUtc, material = informe.Material, modos = informe.Modos.Count });
            }
        }

        return Ok(lista);
    }

    /// <summary>Devuelve un informe completo.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Informe.</returns>
    [HttpGet("informes/{id}")]
    public async Task<IActionResult> ObtenerInforme(string id, CancellationToken ct)
    {
        if (!AlmacenInformes.IdValido(id))
        {
            return Error(400, "id_no_valido");
        }

        string? json = await _calidad.Informes.LeerAsync(id, ct).ConfigureAwait(false);
        InformeCalidad? informe = json is null ? null : InformeCalidad.DeJson(json);
        if (informe is null)
        {
            return Error(404, "no_encontrado");
        }

        return Ok(informe);
    }

    /// <summary>Exporta un informe a json, csv (hoja de calculo), md o html local.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="formato">Formato: json, csv, md o html.</param>
    /// <param name="idioma">Idioma (es o en).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Fichero.</returns>
    [HttpGet("informes/{id}/exportar")]
    public async Task<IActionResult> Exportar(string id, [FromQuery] string formato = "html", [FromQuery] string idioma = "es", CancellationToken ct = default)
    {
        if (!AlmacenInformes.IdValido(id))
        {
            return Error(400, "id_no_valido");
        }

        string? json = await _calidad.Informes.LeerAsync(id, ct).ConfigureAwait(false);
        InformeCalidad? informe = json is null ? null : InformeCalidad.DeJson(json);
        if (informe is null)
        {
            return Error(404, "no_encontrado");
        }

        return formato.ToLowerInvariant() switch
        {
            "json" => File(Encoding.UTF8.GetBytes(informe.ToJson()), "application/json", id + ".json"),
            "csv" => File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(ExportadorInforme.ACsv(informe))).ToArray(), "text/csv", id + ".csv"),
            "md" => File(Encoding.UTF8.GetBytes(ExportadorInforme.AMarkdown(informe, idioma)), "text/markdown", id + ".md"),
            "html" => File(Encoding.UTF8.GetBytes(ExportadorInforme.AHtml(informe, idioma)), "text/html", id + ".html"),
            _ => Error(400, "formato_no_valido")
        };
    }

    /// <summary>Compara dos informes (antes y despues de un cambio) por modo y por periodo.</summary>
    /// <param name="antes">Informe anterior.</param>
    /// <param name="despues">Informe nuevo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Diferencias.</returns>
    [HttpGet("comparar")]
    public async Task<IActionResult> Comparar([FromQuery] string antes, [FromQuery] string despues, CancellationToken ct)
    {
        if (!AlmacenInformes.IdValido(antes) || !AlmacenInformes.IdValido(despues))
        {
            return Error(400, "id_no_valido");
        }

        string? ja = await _calidad.Informes.LeerAsync(antes, ct).ConfigureAwait(false);
        string? jd = await _calidad.Informes.LeerAsync(despues, ct).ConfigureAwait(false);
        InformeCalidad? a = ja is null ? null : InformeCalidad.DeJson(ja);
        InformeCalidad? d = jd is null ? null : InformeCalidad.DeJson(jd);
        if (a is null || d is null)
        {
            return Error(404, "no_encontrado");
        }

        return Ok(ComparadorInformes.Comparar(a, d));
    }

    /// <summary>Verifica un informe contra los casos dorados y los umbrales del repositorio.</summary>
    /// <param name="id">Informe.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Incumplimientos.</returns>
    [HttpGet("informes/{id}/verificacion")]
    public async Task<IActionResult> Verificar(string id, CancellationToken ct)
    {
        if (!AlmacenInformes.IdValido(id))
        {
            return Error(400, "id_no_valido");
        }

        string? json = await _calidad.Informes.LeerAsync(id, ct).ConfigureAwait(false);
        InformeCalidad? informe = json is null ? null : InformeCalidad.DeJson(json);
        if (informe is null)
        {
            return Error(404, "no_encontrado");
        }

        string umbrales = Path.Combine(AppContext.BaseDirectory, "umbrales-calidad.json");
        IReadOnlyList<IncumplimientoUmbral> fallos = _calidad.Verificar(informe, umbrales);
        return Ok(new { correcto = fallos.Count == 0, incumplimientos = fallos });
    }

    /// <summary>Inicia una medicion en segundo plano.</summary>
    /// <param name="solicitud">Parametros.</param>
    /// <returns>202 si arranco; 409 si hay otra en curso.</returns>
    [HttpPost("medir")]
    public IActionResult Medir([FromBody] SolicitudMedicion solicitud)
    {
        if (solicitud is null)
        {
            return Error(400, "cuerpo_vacio");
        }

        if (_calidad.IniciarMedicion(solicitud, out string? error))
        {
            return Accepted(_calidad.Medicion);
        }

        return error == "medicion_en_curso" ? Error(409, error) : Error(400, error ?? "parametros_fuera_de_rango");
    }

    /// <summary>Estado de la medicion.</summary>
    /// <returns>Estado.</returns>
    [HttpGet("medicion")]
    public IActionResult Medicion() => Ok(_calidad.Medicion);

    /// <summary>Cancela la medicion en curso.</summary>
    /// <returns>Estado.</returns>
    [HttpPost("medicion/cancelar")]
    public IActionResult Cancelar()
    {
        _calidad.CancelarMedicion();
        return Ok(_calidad.Medicion);
    }

    /// <summary>Importa un fichero de historial de WSJT-X subido desde el navegador (idempotente).</summary>
    /// <param name="fichero">Contenido de <c>ALL.TXT</c> o <c>ALL_WSPR.TXT</c>.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resumen: validas, descartadas y duplicadas.</returns>
    [HttpPost("historial/importar")]
    [RequestSizeLimit(MaximoHistorialBytes)]
    public async Task<IActionResult> ImportarHistorial(IFormFile fichero, CancellationToken ct)
    {
        if (fichero is null || fichero.Length == 0)
        {
            return Error(400, "fichero_vacio");
        }

        if (fichero.Length > MaximoHistorialBytes)
        {
            return Error(400, "fichero_demasiado_grande");
        }

        try
        {
            await using Stream flujo = fichero.OpenReadStream();
            ResumenImportacion resumen = await new ImportadorHistorialWsjtx(_calidad.Historial).ImportarAsync(flujo, ct).ConfigureAwait(false);
            // Un fichero sin ninguna linea valida no es un historial de WSJT-X.
            if (resumen.Lineas > 0 && resumen.Validas + resumen.Duplicadas == 0)
            {
                return StatusCode(422, new { mensaje = "historial_no_valido", codigoMensaje = "historial_no_valido", resumen });
            }

            return Ok(resumen);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            _logger.LogWarning(ex, "No se pudo leer el historial subido.");
            return Error(422, "historial_no_valido");
        }
    }

    /// <summary>Importa los historiales de la carpeta de datos de WSJT-X del usuario (ruta fija; solo lectura).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resumen acumulado.</returns>
    [HttpPost("historial/importar-local")]
    public async Task<IActionResult> ImportarLocal(CancellationToken ct)
    {
        string datos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WSJT-X");
        if (!Directory.Exists(datos))
        {
            return Error(503, "carpeta_wsjtx_no_encontrada");
        }

        ImportadorHistorialWsjtx importador = new(_calidad.Historial);
        int lineas = 0;
        int validas = 0;
        int descartadas = 0;
        int duplicadas = 0;
        int ficheros = 0;
        foreach (string ruta in Directory.EnumerateFiles(datos, "*ALL*.TXT").OrderBy(r => r, StringComparer.Ordinal))
        {
            string nombre = Path.GetFileName(ruta);
            if (!nombre.EndsWith("ALL.TXT", StringComparison.OrdinalIgnoreCase) && !nombre.Equals("ALL_WSPR.TXT", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ResumenImportacion r = await importador.ImportarFicheroAsync(ruta, ct).ConfigureAwait(false);
            lineas += r.Lineas;
            validas += r.Validas;
            descartadas += r.Descartadas;
            duplicadas += r.Duplicadas;
            ficheros++;
        }

        return Ok(new { ficheros, lineas, validas, descartadas, duplicadas });
    }

    /// <summary>Lista los dias con historial importado.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Dias con lineas Rx y Tx.</returns>
    [HttpGet("historial/dias")]
    public async Task<IActionResult> Dias(CancellationToken ct)
    {
        IReadOnlyList<DiaHistorial> dias = await _calidad.Historial.ListarDiasAsync(ct).ConfigureAwait(false);
        return Ok(dias.Select(d => new { dia = d.Dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), rx = d.Rx, tx = d.Tx }));
    }

    /// <summary>Compara un dia del historial con lo que decodifica la aplicacion sobre la grabacion de ese periodo.</summary>
    /// <param name="dia">Dia con formato aaaa-mm-dd.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Informe del dia.</returns>
    [HttpPost("historial/dia/{dia}/comparar")]
    public async Task<IActionResult> CompararDia(string dia, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(dia, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly fecha))
        {
            return Error(400, "dia_no_valido");
        }

        try
        {
            InformeCalidad? informe = await _calidad.CompararDiaAsync(fecha, null, ct).ConfigureAwait(false);
            return informe is null ? Error(503, "carpeta_wav_no_disponible") : Ok(new { id = informe.Id, resumen = informe.Modos });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Fallo la comparacion del dia {Dia}.", dia);
            return Error(500, "error_interno");
        }
    }

    /// <summary>Decodifica un WAV suelto arrastrado a la pantalla con el motor elegido, sin necesidad de radio.</summary>
    /// <param name="fichero">WAV PCM de 16 bits mono.</param>
    /// <param name="modo">Modo digital (FT8 por defecto).</param>
    /// <param name="motor">Motor: Propio, ExternoWsjtx o Ambos.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Mensajes sin duplicados y avisos.</returns>
    [HttpPost("decodificar-wav")]
    [RequestSizeLimit(MaximoWavBytes + 4096)]
    public async Task<IActionResult> DecodificarWav(IFormFile fichero, [FromForm] string? modo, [FromForm] string? motor, CancellationToken ct)
    {
        if (fichero is null || fichero.Length == 0)
        {
            return Error(400, "fichero_vacio");
        }

        if (fichero.Length > MaximoWavBytes)
        {
            return Error(400, "fichero_demasiado_grande");
        }

        if (!Enum.TryParse(modo ?? "FT8", true, out ModoOperacion modoOperacion) || !Enum.IsDefined(modoOperacion))
        {
            return Error(400, "modo_no_valido");
        }

        if (!Enum.TryParse(motor ?? "Ambos", true, out MotorDecodificacion motorElegido) || !Enum.IsDefined(motorElegido))
        {
            return Error(400, "motor_no_valido");
        }

        try
        {
            using MemoryStream memoria = new();
            await fichero.CopyToAsync(memoria, ct).ConfigureAwait(false);
            ResultadoWavSuelto resultado = await _calidad.DecodificarWavSueltoAsync(memoria.ToArray(), modoOperacion, motorElegido, ct).ConfigureAwait(false);
            bool sinMotor = resultado.Mensajes.Count == 0 && resultado.Avisos.Any(a => a.StartsWith("motor_externo_no_disponible", StringComparison.Ordinal)) && motorElegido == MotorDecodificacion.ExternoWsjtx;
            return sinMotor ? StatusCode(503, new { mensaje = "motor_externo_no_disponible", codigoMensaje = "motor_externo_no_disponible", resultado.Avisos }) : Ok(resultado);
        }
        catch (InvalidDataException)
        {
            return Error(422, "wav_no_valido");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Fallo al decodificar un WAV suelto.");
            return Error(500, "error_interno");
        }
    }

    /// <summary>Lee los ajustes: motor por modo, perfil y umbral de sugerencia.</summary>
    /// <returns>Ajustes.</returns>
    [HttpGet("ajustes")]
    public IActionResult Ajustes() => Ok(new
    {
        motorPorModo = _calidad.Ajustes.MotorPorModo.ToDictionary(p => p.Key, p => p.Value.ToString()),
        perfil = _calidad.Ajustes.Perfil.ToString(),
        umbralSugerenciaPuntos = _calidad.Ajustes.UmbralSugerenciaPuntos,
        carpetaWsjtx = _calidad.Ajustes.CarpetaWsjtx,
        carpetaWav = _calidad.Ajustes.CarpetaWav
    });

    /// <summary>Guarda los ajustes tras validarlos.</summary>
    /// <param name="dto">Ajustes nuevos.</param>
    /// <returns>Ajustes guardados.</returns>
    [HttpPut("ajustes")]
    public IActionResult GuardarAjustes([FromBody] AjustesCalidadDto dto)
    {
        if (dto is null)
        {
            return Error(400, "cuerpo_vacio");
        }

        Dictionary<string, MotorDecodificacion> motores = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> p in dto.MotorPorModo ?? new Dictionary<string, string>())
        {
            if (!Enum.TryParse(p.Key, true, out ModoOperacion modo) || !Enum.IsDefined(modo) || !Enum.TryParse(p.Value, true, out MotorDecodificacion motor) || !Enum.IsDefined(motor))
            {
                return Error(400, "modo_o_motor_no_valido");
            }

            motores[modo.ToString()] = motor;
        }

        if (!Enum.TryParse(dto.Perfil ?? "Normal", true, out PerfilRendimiento perfil) || !Enum.IsDefined(perfil))
        {
            return Error(400, "perfil_no_valido");
        }

        AjustesCalidad nuevos = new(motores, perfil, dto.UmbralSugerenciaPuntos ?? SugeridorMotor.UmbralPorDefecto, dto.CarpetaWsjtx, dto.CarpetaWav);
        return _calidad.GuardarAjustes(nuevos, out string? error) ? Ajustes() : Error(400, error ?? "ajustes_fuera_de_rango");
    }

    /// <summary>Marca la version actual del motor externo como vista (descarta el aviso de cambio de version).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Estado del motor.</returns>
    [HttpPost("motor/version-vista")]
    public async Task<IActionResult> VersionVista(CancellationToken ct)
    {
        await _calidad.MarcarVersionVistaAsync(ct).ConfigureAwait(false);
        return Ok(await _calidad.EstadoMotorAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Lista los casos dorados.</summary>
    /// <returns>Casos.</returns>
    [HttpGet("casos-dorados")]
    public IActionResult CasosDorados() => Ok(_calidad.CasosDorados());

    /// <summary>Marca un periodo como caso dorado: si deja de decodificarse, la verificacion falla.</summary>
    /// <param name="caso">Caso.</param>
    /// <returns>Casos actuales.</returns>
    [HttpPost("casos-dorados")]
    public IActionResult AnadirCasoDorado([FromBody] CasoDorado caso)
    {
        if (caso is null)
        {
            return Error(400, "cuerpo_vacio");
        }

        return _calidad.AnadirCasoDorado(caso, out string? error) ? Ok(_calidad.CasosDorados()) : Error(400, error ?? "caso_dorado_no_valido");
    }

    /// <summary>Audio de un periodo de las grabaciones del usuario (para escucharlo desde el informe).</summary>
    /// <param name="idPeriodo">Periodo <c>YYMMDD_HHMMSS</c>.</param>
    /// <returns>WAV.</returns>
    [HttpGet("audio/{idPeriodo}")]
    public IActionResult Audio(string idPeriodo)
    {
        string? ruta = _calidad.RutaAudioDePeriodo(idPeriodo);
        return ruta is null ? Error(404, "no_encontrado") : PhysicalFile(ruta, "audio/wav");
    }

    /// <summary>Espectro medio de un periodo de las grabaciones del usuario.</summary>
    /// <param name="idPeriodo">Periodo <c>YYMMDD_HHMMSS</c>.</param>
    /// <returns>Magnitudes de 0 a 1 entre 0 y 3000 Hz.</returns>
    [HttpGet("espectro/{idPeriodo}")]
    public IActionResult Espectro(string idPeriodo)
    {
        string? ruta = _calidad.RutaAudioDePeriodo(idPeriodo);
        if (ruta is null)
        {
            return Error(404, "no_encontrado");
        }

        try
        {
            return Ok(new { desdeHz = 0, hastaHz = 3000, magnitudes = ServicioCalidad.Espectro(ruta) });
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return Error(422, "wav_no_valido");
        }
    }
}
