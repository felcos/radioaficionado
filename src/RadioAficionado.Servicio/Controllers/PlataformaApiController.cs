using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>Cuerpo de la peticion de exportar un paquete de configuracion.</summary>
/// <param name="Areas">Areas a incluir (nulo: las de por defecto).</param>
/// <param name="IncluirSecretos">Incluir secretos cifrados con la frase de paso.</param>
/// <param name="FrasePaso">Frase de paso (al menos 8 caracteres) si se incluyen secretos.</param>
public sealed record SolicitudExportarDto(IReadOnlyCollection<string>? Areas, bool IncluirSecretos, string? FrasePaso);

/// <summary>Cuerpo de las peticiones sobre una copia de seguridad.</summary>
/// <param name="Ruta">Carpeta de la copia (debe estar entre las copias propias).</param>
/// <param name="Ficheros">Ficheros a restaurar (nulo: todos los de configuracion).</param>
/// <param name="IncluirBaseDatos">Restaurar tambien las bases de datos (con la aplicacion cerrada).</param>
public sealed record SolicitudCopiaDto(string? Ruta, IReadOnlyCollection<string>? Ficheros, bool IncluirBaseDatos);

/// <summary>Cuerpo de la peticion de crear una credencial local.</summary>
/// <param name="Nombre">Nombre para reconocerla.</param>
/// <param name="Permisos">Permisos (lectura, escritura-log, control, config).</param>
public sealed record SolicitudCredencialDto(string? Nombre, IReadOnlyCollection<string>? Permisos);

/// <summary>Cuerpo de la peticion de cambiar la carpeta de datos.</summary>
/// <param name="Carpeta">Carpeta elegida (unidad externa, carpeta sincronizada...).</param>
public sealed record SolicitudCarpetaDatosDto(string? Carpeta);

/// <summary>Cuerpo de la peticion de activar o desactivar el modo portable.</summary>
/// <param name="Activar">True para activar (crea <c>portable.flag</c> junto al ejecutable); false para desactivar.</param>
/// <param name="CopiarDatos">Al activar, copiar (no mover) los datos actuales a <c>datos/</c>. Puede incluir claves: usar con unidades de confianza.</param>
public sealed record SolicitudModoPortableDto(bool Activar, bool CopiarDatos);

/// <summary>
/// Interfaz local de la plataforma (PRP plataforma-accesibilidad): paquetes de configuracion, copias de seguridad con restaurar, registro de cambios,
/// diagnostico y salud, credenciales locales y ajustes. Los errores usan el contrato del PRP: 400 parametros invalidos, 401 no autorizado, 403 permiso
/// insuficiente, 404 no encontrado, 409 operacion en curso, 413 fichero demasiado grande y 503 sin espacio o sin servidor.
/// </summary>
[Route("api/plataforma")]
[ApiController]
public sealed class PlataformaApiController : ControllerBase
{
    private readonly IServicioPaquetes _paquetes;
    private readonly IRestauradorBackup _copias;
    private readonly IRegistroAuditoriaConfig _auditoria;
    private readonly IServicioDiagnostico _diagnostico;
    private readonly IAlmacenCredencialesLocales _credenciales;
    private readonly ServicioAjustesPlataforma _ajustes;
    private readonly IConfiguration _configuracion;

    /// <summary>Crea el controlador.</summary>
    /// <param name="paquetes">Paquetes de configuracion.</param>
    /// <param name="copias">Creacion, verificacion y restauracion de copias.</param>
    /// <param name="auditoria">Registro de cambios.</param>
    /// <param name="diagnostico">Diagnostico y salud.</param>
    /// <param name="credenciales">Credenciales locales.</param>
    /// <param name="ajustes">Ajustes de la plataforma.</param>
    /// <param name="configuracion">Configuracion de la aplicacion.</param>
    public PlataformaApiController(
        IServicioPaquetes paquetes,
        IRestauradorBackup copias,
        IRegistroAuditoriaConfig auditoria,
        IServicioDiagnostico diagnostico,
        IAlmacenCredencialesLocales credenciales,
        ServicioAjustesPlataforma ajustes,
        IConfiguration configuracion)
    {
        _paquetes = paquetes ?? throw new ArgumentNullException(nameof(paquetes));
        _copias = copias ?? throw new ArgumentNullException(nameof(copias));
        _auditoria = auditoria ?? throw new ArgumentNullException(nameof(auditoria));
        _diagnostico = diagnostico ?? throw new ArgumentNullException(nameof(diagnostico));
        _credenciales = credenciales ?? throw new ArgumentNullException(nameof(credenciales));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <summary>Lista las areas que se pueden exportar e importar y si existen en este equipo.</summary>
    /// <returns>Areas disponibles.</returns>
    [HttpGet("areas")]
    public ActionResult<IReadOnlyList<AreaDisponible>> ObtenerAreas() => Ok(_paquetes.ObtenerAreas());

    /// <summary>Crea y descarga un paquete de configuracion portable (sin secretos salvo peticion expresa con frase de paso).</summary>
    /// <param name="solicitud">Areas, secretos y frase de paso.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>El paquete (zip con extension .rapaquete).</returns>
    [HttpPost("exportar")]
    public async Task<IActionResult> Exportar([FromBody] SolicitudExportarDto? solicitud, CancellationToken ct)
    {
        SolicitudExportarDto s = solicitud ?? new SolicitudExportarDto(null, false, null);
        if (s.IncluirSecretos && (string.IsNullOrWhiteSpace(s.FrasePaso) || s.FrasePaso.Length < 8))
        {
            return BadRequest(new { error = "frase_paso", campo = "frasePaso" });
        }

        byte[] paquete = await _paquetes.ExportarAsync(new OpcionesExportacion(s.Areas, s.IncluirSecretos, s.FrasePaso), ct).ConfigureAwait(false);
        string nombre = "radioaficionado-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ManifiestoPaquete.Extension;
        return File(paquete, "application/zip", nombre);
    }

    /// <summary>Examina un paquete (cuerpo binario de la peticion) sin cambiar nada: ficheros nuevos, modificados e iguales, avisos y si trae secretos.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Vista previa de la importacion.</returns>
    [HttpPost("importar/previsualizar")]
    [RequestSizeLimit(ManifiestoPaquete.TamanoMaximo + 1)]
    public async Task<IActionResult> PrevisualizarImportacion(CancellationToken ct)
    {
        byte[]? cuerpo = await LeerCuerpoAsync(ct).ConfigureAwait(false);
        if (cuerpo is null)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "demasiado_grande" });
        }

        VistaPreviaImportacion vista = await _paquetes.PrevisualizarAsync(cuerpo, ct).ConfigureAwait(false);
        return vista.Valido ? Ok(vista) : (vista.Motivo == "demasiado_grande" ? StatusCode(StatusCodes.Status413PayloadTooLarge, vista) : BadRequest(vista));
    }

    /// <summary>
    /// Importa un paquete (cuerpo binario): copia previa del estado, aplicacion y reversion si algo falla. La frase de paso de los secretos va en la cabecera
    /// <c>X-Frase-Paso</c> (nunca en la direccion, para que no quede en registros).
    /// </summary>
    /// <param name="areas">Areas a importar separadas por comas (vacio: todas las reconocidas).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la importacion.</returns>
    [HttpPost("importar")]
    [RequestSizeLimit(ManifiestoPaquete.TamanoMaximo + 1)]
    public async Task<IActionResult> Importar([FromQuery] string? areas, CancellationToken ct)
    {
        byte[]? cuerpo = await LeerCuerpoAsync(ct).ConfigureAwait(false);
        if (cuerpo is null)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "demasiado_grande" });
        }

        string[]? lista = string.IsNullOrWhiteSpace(areas) ? null : areas.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string frase = Request.Headers["X-Frase-Paso"].ToString();
        ResultadoImportacion r = await _paquetes.ImportarAsync(cuerpo, new OpcionesImportacion(lista, string.IsNullOrWhiteSpace(frase) ? null : frase), ct).ConfigureAwait(false);
        if (r.Exito)
        {
            _ajustes.Recargar();
            return Ok(r);
        }

        return r.Mensaje switch
        {
            "en_curso" => Conflict(new { error = "operacion_en_curso" }),
            "demasiado_grande" => StatusCode(StatusCodes.Status413PayloadTooLarge, r),
            "revertido" => StatusCode(StatusCodes.Status500InternalServerError, r),
            _ => BadRequest(r)
        };
    }

    /// <summary>Lista las copias de seguridad, de la mas reciente a la mas antigua, e indica cuales se pueden verificar.</summary>
    /// <returns>Copias.</returns>
    [HttpGet("copias")]
    public ActionResult<IReadOnlyList<InfoCopia>> ListarCopias() => Ok(_copias.ListarCopias());

    /// <summary>Crea una copia de seguridad ahora y la verifica.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la copia y su verificacion.</returns>
    [HttpPost("copias")]
    public async Task<IActionResult> CrearCopia(CancellationToken ct)
    {
        ResultadoBackup r = await _copias.CrearCopiaAsync(ct).ConfigureAwait(false);
        if (!r.Exitoso)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "copia_fallida", detalle = r.Mensaje });
        }

        ResultadoVerificacionCopia v = await _copias.VerificarAsync(r.RutaArchivo, ct).ConfigureAwait(false);
        await _auditoria.RegistrarAsync("copia", "Copia manual creada", "interfaz", ct).ConfigureAwait(false);
        return Ok(new { ruta = r.RutaArchivo, verificacion = v });
    }

    /// <summary>Comprueba la integridad de una copia contra su manifiesto de sumas.</summary>
    /// <param name="solicitud">Copia a comprobar.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la verificacion.</returns>
    [HttpPost("copias/verificar")]
    public async Task<IActionResult> VerificarCopia([FromBody] SolicitudCopiaDto? solicitud, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(solicitud?.Ruta))
        {
            return BadRequest(new { error = "ruta", campo = "ruta" });
        }

        ResultadoVerificacionCopia v = await _copias.VerificarAsync(solicitud.Ruta, ct).ConfigureAwait(false);
        return v.Problemas.Contains("copia_no_encontrada") ? NotFound(new { error = "no_encontrado" }) : Ok(v);
    }

    /// <summary>Restaura total o parcialmente una copia, creando antes una copia del estado actual. Las bases de datos exigen confirmacion expresa.</summary>
    /// <param name="solicitud">Copia, ficheros y confirmacion de bases de datos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la restauracion.</returns>
    [HttpPost("copias/restaurar")]
    public async Task<IActionResult> RestaurarCopia([FromBody] SolicitudCopiaDto? solicitud, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(solicitud?.Ruta))
        {
            return BadRequest(new { error = "ruta", campo = "ruta" });
        }

        ResultadoRestauracion r = await _copias.RestaurarAsync(solicitud.Ruta, solicitud.Ficheros, solicitud.IncluirBaseDatos, ct).ConfigureAwait(false);
        if (r.Exito)
        {
            _ajustes.Recargar();
            return Ok(r);
        }

        return r.Mensaje == "copia_no_encontrada" ? NotFound(new { error = "no_encontrado" }) : BadRequest(r);
    }

    /// <summary>Registro de cambios de configuracion (importaciones, restauraciones, permisos, credenciales), del mas reciente al mas antiguo.</summary>
    /// <param name="maximo">Maximo de entradas (1 a 500).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Entradas del registro.</returns>
    [HttpGet("auditoria")]
    public async Task<ActionResult<IReadOnlyList<EntradaAuditoriaConfig>>> ObtenerAuditoria([FromQuery] int maximo = 100, CancellationToken ct = default) =>
        Ok(await _auditoria.UltimasAsync(Math.Clamp(maximo, 1, 500), ct).ConfigureAwait(false));

    /// <summary>Pagina de salud del sistema: herramientas externas detectadas, escritura en la carpeta de datos, espacio en disco y version.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Comprobaciones.</returns>
    [HttpGet("salud")]
    public async Task<ActionResult<IReadOnlyList<ComprobacionSalud>>> ObtenerSalud(CancellationToken ct) =>
        Ok(await _diagnostico.ComprobarSaludAsync(ct).ConfigureAwait(false));

    /// <summary>Vista previa del paquete de diagnostico: lista de contenidos, lo ocultado por cada fichero y lo excluido.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Vista previa.</returns>
    [HttpGet("diagnostico/previsualizar")]
    public async Task<ActionResult<VistaPreviaDiagnostico>> PrevisualizarDiagnostico(CancellationToken ct) =>
        Ok(await _diagnostico.PrevisualizarAsync(ct).ConfigureAwait(false));

    /// <summary>Crea y descarga el paquete de diagnostico (sin secretos ni datos privados).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>El paquete (zip).</returns>
    [HttpPost("diagnostico")]
    public async Task<IActionResult> CrearDiagnostico(CancellationToken ct)
    {
        byte[] zip = await _diagnostico.CrearAsync(ct).ConfigureAwait(false);
        return File(zip, "application/zip", "diagnostico-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");
    }

    /// <summary>Lista las credenciales locales (nunca sus valores).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Credenciales.</returns>
    [HttpGet("credenciales")]
    public async Task<ActionResult<IReadOnlyList<CredencialLocal>>> ListarCredenciales(CancellationToken ct) =>
        Ok(await _credenciales.ListarAsync(ct).ConfigureAwait(false));

    /// <summary>Crea una credencial local con permisos acotados. El valor completo solo se devuelve en esta respuesta.</summary>
    /// <param name="solicitud">Nombre y permisos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>La credencial y su valor.</returns>
    [HttpPost("credenciales")]
    public async Task<IActionResult> CrearCredencial([FromBody] SolicitudCredencialDto? solicitud, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(solicitud?.Nombre))
        {
            return BadRequest(new { error = "nombre", campo = "nombre" });
        }

        IReadOnlyCollection<string> permisos = solicitud.Permisos ?? [];
        string? desconocido = permisos.FirstOrDefault(p => !PermisosLocales.Existe(p));
        if (desconocido is not null)
        {
            return BadRequest(new { error = "permiso_desconocido", campo = "permisos", valor = desconocido });
        }

        CredencialCreada creada = await _credenciales.CrearAsync(solicitud.Nombre, permisos, null, ct).ConfigureAwait(false);
        return Ok(creada);
    }

    /// <summary>Revoca una credencial local: deja de funcionar al instante (menos de 5 segundos entre procesos).</summary>
    /// <param name="id">Identificador de la credencial.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 si se revoco, 404 si no existe o ya estaba revocada.</returns>
    [HttpDelete("credenciales/{id}")]
    public async Task<IActionResult> RevocarCredencial(string id, CancellationToken ct) =>
        await _credenciales.RevocarAsync(id, ct).ConfigureAwait(false) ? NoContent() : NotFound(new { error = "no_encontrado" });

    /// <summary>Ajustes de la plataforma: copias automaticas, actualizador y proteccion de la interfaz local.</summary>
    /// <returns>Ajustes.</returns>
    [HttpGet("ajustes")]
    public ActionResult<AjustesPlataforma> ObtenerAjustes() => Ok(_ajustes.Obtener());

    /// <summary>Guarda los ajustes de la plataforma (los valores fuera de rango se corrigen).</summary>
    /// <param name="ajustes">Ajustes nuevos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Los ajustes guardados.</returns>
    [HttpPut("ajustes")]
    public async Task<ActionResult<AjustesPlataforma>> GuardarAjustes([FromBody] AjustesPlataforma? ajustes, CancellationToken ct)
    {
        if (ajustes is null)
        {
            return BadRequest(new { error = "cuerpo" });
        }

        // H2 (auditoria 2026-11-26): la clave publica del actualizador es un ancla de confianza. No se cambia por la API:
        // se conserva la que ya hay (la adicional solo se edita con acceso presencial a plataforma.json).
        AjustesActualizaciones recibidas = ajustes.Actualizaciones ?? new AjustesActualizaciones();
        AjustesPlataforma conClaveLocal = ajustes with { Actualizaciones = recibidas with { ClavePublica = _ajustes.Obtener().Actualizaciones.ClavePublica } };
        AjustesPlataforma guardados = _ajustes.Guardar(conClaveLocal);
        await _auditoria.RegistrarAsync("ajustes", "Ajustes de plataforma guardados (seguridad: " + guardados.Seguridad.CredencialExterna + ", actualizaciones: " + guardados.Actualizaciones.Modo + ")", "interfaz", ct).ConfigureAwait(false);
        return Ok(guardados);
    }

    /// <summary>Carpeta de datos en uso (predeterminada, portable, elegida o forzada por entorno) y si esta disponible.</summary>
    /// <returns>Ubicacion de los datos.</returns>
    [HttpGet("carpeta-datos")]
    public ActionResult<UbicacionDatos> ObtenerCarpetaDatos() => Ok(ResolutorCarpetaDatos.Resolver(CarpetaPredeterminada(), AppContext.BaseDirectory));

    /// <summary>Elige otra carpeta de datos (unidad externa o carpeta sincronizada). Surte efecto al reiniciar la aplicacion.</summary>
    /// <param name="solicitud">Carpeta elegida (debe existir).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>La ubicacion que quedara tras reiniciar.</returns>
    [HttpPut("carpeta-datos")]
    public async Task<IActionResult> CambiarCarpetaDatos([FromBody] SolicitudCarpetaDatosDto? solicitud, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(solicitud?.Carpeta) || !Directory.Exists(solicitud.Carpeta))
        {
            return BadRequest(new { error = "carpeta", campo = "carpeta" });
        }

        ResolutorCarpetaDatos.GuardarPuntero(CarpetaPredeterminada(), solicitud.Carpeta);
        await _auditoria.RegistrarAsync("carpeta-datos", "Carpeta de datos cambiada (efecto al reiniciar)", "interfaz", ct).ConfigureAwait(false);
        return Ok(ResolutorCarpetaDatos.Resolver(CarpetaPredeterminada(), AppContext.BaseDirectory));
    }

    /// <summary>Vuelve a la carpeta de datos predeterminada (o portable). Surte efecto al reiniciar la aplicacion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>204 si habia una carpeta elegida, 404 si no.</returns>
    [HttpDelete("carpeta-datos")]
    public async Task<IActionResult> RestablecerCarpetaDatos(CancellationToken ct)
    {
        if (!ResolutorCarpetaDatos.QuitarPuntero(CarpetaPredeterminada()))
        {
            return NotFound(new { error = "no_encontrado" });
        }

        await _auditoria.RegistrarAsync("carpeta-datos", "Carpeta de datos restablecida (efecto al reiniciar)", "interfaz", ct).ConfigureAwait(false);
        return NoContent();
    }

    /// <summary>Estado del modo portable: marca, si esta en uso, carpeta y aviso (datos junto al ejecutable).</summary>
    /// <returns>Estado.</returns>
    [HttpGet("carpeta-datos/portable")]
    public IActionResult ObtenerModoPortable() => Ok(EstadoModoPortable());

    /// <summary>Activa o desactiva el modo portable (marca <c>portable.flag</c> junto al ejecutable). Surte efecto al reiniciar el Servicio.</summary>
    /// <param name="solicitud">Activar o desactivar y si se copian los datos actuales.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado resultante.</returns>
    [HttpPut("carpeta-datos/portable")]
    public async Task<IActionResult> CambiarModoPortable([FromBody] SolicitudModoPortableDto? solicitud, CancellationToken ct)
    {
        if (solicitud is null)
        {
            return BadRequest(new { error = "solicitud", campo = "solicitud" });
        }

        string exe = AppContext.BaseDirectory;
        int copiados = 0;
        if (solicitud.Activar)
        {
            try
            {
                copiados = ModoPortable.Activar(exe, CarpetaDatosActual(), solicitud.CopiarDatos);
            }
            catch (InvalidOperationException)
            {
                return BadRequest(new { error = ModoPortable.AvisoSinEscritura });
            }
        }
        else
        {
            ModoPortable.Desactivar(exe);
        }

        await _auditoria.RegistrarAsync("modo-portable", solicitud.Activar ? "Modo portable activado (efecto al reiniciar)" : "Modo portable desactivado (efecto al reiniciar)", "interfaz", ct).ConfigureAwait(false);
        return Ok(EstadoModoPortable(copiados));
    }

    private object EstadoModoPortable(int ficherosCopiados = 0)
    {
        string exe = AppContext.BaseDirectory;
        string datosPortables = Path.GetFullPath(Path.Combine(exe, "datos"));
        DecisionCarpetaDatos decision = ModoPortable.Decidir([], null, exe, CarpetaPredeterminada());
        bool enUso = _configuracion[ModoPortable.ClaveCarpetaDatos] is { Length: > 0 } actual
            && string.Equals(Path.GetFullPath(actual), datosPortables, StringComparison.OrdinalIgnoreCase);
        return new
        {
            activo = ModoPortable.HayMarca(exe),
            enUso,
            carpetaEjecutable = exe,
            carpetaDatos = datosPortables,
            aviso = ModoPortable.HayMarca(exe) ? decision.Aviso : null,
            ficherosCopiados,
            efectoAlReiniciar = true
        };
    }

    /// <summary>Carpeta predeterminada real de la plataforma (donde vive el puntero), aunque los datos esten redirigidos.</summary>
    private string CarpetaPredeterminada() =>
        _configuracion[ModoPortable.ClaveCarpetaPredeterminada] is { Length: > 0 } real
            ? real
            : _configuracion[ModoPortable.ClaveCarpetaDatos] is { Length: > 0 } c
                ? c
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

    /// <summary>Carpeta de datos en uso ahora mismo.</summary>
    private string CarpetaDatosActual() =>
        _configuracion[ModoPortable.ClaveCarpetaDatos] is { Length: > 0 } c ? c : CarpetaPredeterminada();

    private async Task<byte[]?> LeerCuerpoAsync(CancellationToken ct)
    {
        if (Request.ContentLength is > ManifiestoPaquete.TamanoMaximo)
        {
            return null;
        }

        using MemoryStream salida = new();
        byte[] buffer = new byte[81920];
        int leidos;
        while ((leidos = await Request.Body.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (salida.Length + leidos > ManifiestoPaquete.TamanoMaximo)
            {
                return null;
            }

            salida.Write(buffer, 0, leidos);
        }

        return salida.ToArray();
    }
}
