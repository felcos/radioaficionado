using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Compartido.Temas;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// API REST para configuracion general y backup desde la UI web.
/// </summary>
[Route("api/configuracion")]
[ApiController]
public sealed class ConfiguracionApiController : ControllerBase
{
    private readonly IServicioConfiguracion _configuracion;
    private readonly IServicioBackup _backup;
    private readonly ILogger<ConfiguracionApiController> _logger;

    /// <summary>
    /// Crea el controlador API de configuracion.
    /// </summary>
    public ConfiguracionApiController(
        IServicioConfiguracion configuracion,
        IServicioBackup backup,
        ILogger<ConfiguracionApiController> logger)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _backup = backup ?? throw new ArgumentNullException(nameof(backup));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Obtiene las preferencias generales actuales.
    /// </summary>
    [HttpGet("preferencias")]
    public async Task<IActionResult> ObtenerPreferencias(CancellationToken ct)
    {
        Dominio.Configuracion.ConfiguracionCompleta config = await _configuracion.CargarAsync(ct);

        return Ok(new
        {
            formatoFecha = config.General.FormatoFecha,
            notasEstacion = config.Estacion.NotasEstacion,
            backupAutomatico = config.General.BackupAutomatico,
            maxBackups = config.General.MaxBackups,
            tema = config.General.Tema,
            temaElegido = config.General.TemaElegidoPorUsuario,
            tamanoTexto = config.General.TamanoTexto,
            densidad = config.General.Densidad,
            movimiento = config.General.ReducirMovimiento,
            onboardingCompletado = config.General.OnboardingCompletado
        });
    }

    /// <summary>
    /// Guarda las preferencias generales.
    /// </summary>
    [HttpPost("preferencias")]
    public async Task<IActionResult> GuardarPreferencias(
        [FromBody] PreferenciasDto dto,
        CancellationToken ct)
    {
        if (dto is null)
        {
            return BadRequest("El cuerpo de la solicitud no puede ser nulo.");
        }

        // Apariencia (PRP de temas): se valida todo antes de tocar nada; 400 con "campo: motivo".
        List<string> erroresApariencia = ValidarApariencia(dto);
        if (erroresApariencia.Count > 0)
        {
            return BadRequest(string.Join("; ", erroresApariencia));
        }

        Dominio.Configuracion.ConfiguracionCompleta config = await _configuracion.CargarAsync(ct);

        if (!string.IsNullOrWhiteSpace(dto.FormatoFecha))
        {
            string[] formatosValidos = ["dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-dd"];
            if (!formatosValidos.Contains(dto.FormatoFecha))
            {
                return BadRequest($"Formato de fecha no valido: {dto.FormatoFecha}");
            }

            config.General.FormatoFecha = dto.FormatoFecha;
        }

        if (dto.NotasEstacion is not null)
        {
            config.Estacion.NotasEstacion = dto.NotasEstacion.Trim();
        }

        if (dto.BackupAutomatico.HasValue)
        {
            config.General.BackupAutomatico = dto.BackupAutomatico.Value;
        }

        AplicarApariencia(config.General, dto);

        await _configuracion.GuardarAsync(config, ct);

        _logger.LogInformation("Preferencias guardadas exitosamente.");
        return Ok(new { mensaje = "Preferencias guardadas." });
    }

    private static List<string> ValidarApariencia(PreferenciasDto dto)
    {
        List<string> errores = new();
        (string Campo, string? Valor)[] campos =
        [
            ("tema", dto.Tema),
            ("tamanoTexto", dto.TamanoTexto?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("densidad", dto.Densidad),
            ("movimiento", dto.Movimiento)
        ];

        foreach ((string campo, string? valor) in campos)
        {
            bool presente = campo == "tamanoTexto" ? dto.TamanoTexto.HasValue : valor is not null;
            if (!presente)
            {
                continue;
            }

            string? error = PreferenciasApariencia.ValidarCampo(campo, valor);
            if (error is not null)
            {
                errores.Add(error);
            }
        }

        return errores;
    }

    private static void AplicarApariencia(Dominio.Configuracion.ConfiguracionGeneral general, PreferenciasDto dto)
    {
        if (dto.Tema is not null)
        {
            // Vacio = "sin elegir": vuelve al tema de partida y deja al sistema aplicar contraste si lo pide.
            general.TemaElegidoPorUsuario = dto.Tema.Length > 0;
            general.Tema = dto.Tema.Length > 0 ? dto.Tema.Trim().ToLowerInvariant() : CatalogoTemas.IdPorDefecto;
        }

        if (dto.TamanoTexto.HasValue)
        {
            general.TamanoTexto = dto.TamanoTexto.Value;
        }

        if (dto.Densidad is not null)
        {
            general.Densidad = dto.Densidad;
        }

        if (dto.Movimiento is not null)
        {
            general.ReducirMovimiento = dto.Movimiento;
        }

        if (dto.OnboardingCompletado.HasValue)
        {
            general.OnboardingCompletado = dto.OnboardingCompletado.Value;
        }
    }

    /// <summary>
    /// Crea un backup manual.
    /// </summary>
    [HttpPost("backup")]
    public async Task<IActionResult> CrearBackup(CancellationToken ct)
    {
        ResultadoBackup resultado = await _backup.CrearBackupAsync(ct);

        if (resultado.Exitoso)
        {
            // Limpiar backups antiguos
            Dominio.Configuracion.ConfiguracionCompleta config = await _configuracion.CargarAsync(ct);
            int eliminados = await _backup.LimpiarBackupsAntiguosAsync(config.General.MaxBackups, ct);

            if (eliminados > 0)
            {
                _logger.LogInformation("Limpieza post-backup: {Eliminados} backup(s) antiguos eliminados.", eliminados);
            }
        }

        return Ok(new { exitoso = resultado.Exitoso, mensaje = resultado.Mensaje });
    }

    /// <summary>
    /// Obtiene la lista de backups disponibles.
    /// </summary>
    [HttpGet("backups")]
    public IActionResult ObtenerBackups()
    {
        IReadOnlyList<string> backups = _backup.ObtenerBackupsDisponibles();
        return Ok(backups.Select(b => Path.GetFileName(b)));
    }
}

/// <summary>
/// DTO para guardar preferencias generales.
/// </summary>
/// <param name="FormatoFecha">Formato de fecha (dd/MM/yyyy, MM/dd/yyyy, yyyy-MM-dd).</param>
/// <param name="NotasEstacion">Notas libres sobre la estacion.</param>
/// <param name="BackupAutomatico">Si se activan los backups automaticos.</param>
/// <param name="Tema">Tema elegido (id del catalogo, "automatico" o vacio para "sin elegir").</param>
/// <param name="TamanoTexto">Tamano del texto en porcentaje (100 a 200).</param>
/// <param name="Densidad">Densidad: "comoda" o "compacta".</param>
/// <param name="Movimiento">Movimiento: "sistema", "reducir" o "normal".</param>
/// <param name="OnboardingCompletado">Si el recorrido inicial se completo o se salto.</param>
public sealed record PreferenciasDto(
    string? FormatoFecha,
    string? NotasEstacion,
    bool? BackupAutomatico,
    string? Tema = null,
    int? TamanoTexto = null,
    string? Densidad = null,
    string? Movimiento = null,
    bool? OnboardingCompletado = null);
