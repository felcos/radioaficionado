using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ServiciosLinea;
using RadioAficionado.Infraestructura.ServiciosLinea;

namespace RadioAficionado.Servicio.ServiciosLinea;

/// <summary>
/// Segundo plano de los servicios en linea: consulta POTA y SOTA con el intervalo configurado (minimo 30 s), el calendario cada 12 h como minimo,
/// lanza los recordatorios de concursos y evalua las reglas de alerta con cada spot. Si el usuario no activo ninguna fuente no hace ninguna peticion.
/// </summary>
public sealed class ServicioSegundoPlanoServiciosLinea : BackgroundService
{
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly ServicioSpotsUnificados _spots;
    private readonly ServicioCalendarioConcursos _calendario;
    private readonly ServicioNotificaciones _notificaciones;
    private readonly IServiceScopeFactory _ambitos;
    private readonly ILogger<ServicioSegundoPlanoServiciosLinea> _logger;
    private DateTimeOffset _ultimoCalendario = DateTimeOffset.MinValue;

    /// <summary>Crea el servicio.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="spots">Spots.</param>
    /// <param name="calendario">Calendario.</param>
    /// <param name="notificaciones">Alertas.</param>
    /// <param name="ambitos">Fabrica de ambitos (contactos y referencias).</param>
    /// <param name="logger">Registro.</param>
    public ServicioSegundoPlanoServiciosLinea(IConfiguracionServiciosLinea configuracion, ServicioSpotsUnificados spots, ServicioCalendarioConcursos calendario, ServicioNotificaciones notificaciones, IServiceScopeFactory ambitos, ILogger<ServicioSegundoPlanoServiciosLinea> logger)
    {
        _configuracion = configuracion;
        _spots = spots;
        _calendario = calendario;
        _notificaciones = notificaciones;
        _ambitos = ambitos;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _spots.SpotRecibido += (_, s) => _ = EvaluarSpotAsync(s, stoppingToken);
        try
        {
            await _notificaciones.CargarAsync(stoppingToken).ConfigureAwait(false);
            await _spots.CargarCopiaAsync(stoppingToken).ConfigureAwait(false);
            await _calendario.CargarAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("No se pudieron cargar las copias de servicios en linea ({Tipo})", ex.GetType().Name);
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            AjustesServiciosLinea cfg = _configuracion.Actual;
            try
            {
                if (!cfg.ModoSinConexion)
                {
                    if (cfg.EstaActiva(FuenteServicioLinea.Pota) || cfg.EstaActiva(FuenteServicioLinea.Sota))
                    {
                        await ActualizarContextoAsync(stoppingToken).ConfigureAwait(false);
                        await _spots.ActualizarAsync(stoppingToken).ConfigureAwait(false);
                    }

                    if (cfg.EstaActiva(FuenteServicioLinea.Calendario) && DateTimeOffset.UtcNow - _ultimoCalendario >= TimeSpan.FromHours(cfg.IntervaloCalendarioHoras))
                    {
                        _ultimoCalendario = DateTimeOffset.UtcNow;
                        await _calendario.ActualizarAsync(false, stoppingToken).ConfigureAwait(false);
                    }
                }

                await _notificaciones.ProcesarRecordatoriosAsync(_calendario.ObtenerRecordatorios(), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
            {
                // Degradacion elegante: un fallo no detiene el servicio; la causa se registra sin datos sensibles.
                _logger.LogWarning("Ciclo de servicios en linea con error ({Tipo})", ex.GetType().Name);
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(cfg.IntervaloSpotsEfectivo()), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ActualizarContextoAsync(CancellationToken ct)
    {
        using IServiceScope ambito = _ambitos.CreateScope();
        IReadOnlyList<Qso> todos = await ambito.ServiceProvider.GetRequiredService<IRepositorioQso>().ObtenerTodosAsync(ct).ConfigureAwait(false);
        IReadOnlyList<ReferenciaPremioQso> refs = await ambito.ServiceProvider.GetRequiredService<IRepositorioReferenciasPremio>().ListarAsync(ct).ConfigureAwait(false);
        _spots.EstablecerContexto(new ContextoNecesidadesDesdeContactos(todos.Select(q => ContactoPremio.Desde(q, refs))));
        string localizador = (await ambito.ServiceProvider.GetRequiredService<IServicioConfiguracion>().CargarAsync(ct).ConfigureAwait(false)).Estacion.Localizador;
        _spots.EstablecerCuadriculaPropia(localizador);
    }

    private async Task EvaluarSpotAsync(SpotUnificado spot, CancellationToken ct)
    {
        try
        {
            await _notificaciones.ProcesarSpotAsync(spot, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or InvalidOperationException or IOException)
        {
            _logger.LogDebug("Evaluacion de alertas interrumpida ({Tipo})", ex.GetType().Name);
        }
    }
}

/// <summary>Registro del bloque de servicios en linea en el Servicio local.</summary>
public static class RegistroServiciosLineaServicio
{
    /// <summary>Registra la infraestructura del bloque y su segundo plano.</summary>
    /// <param name="servicios">Servicios.</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarServiciosEnLineaServicio(this IServiceCollection servicios)
    {
        servicios.AgregarServiciosEnLinea();
        servicios.AddHostedService<ServicioSegundoPlanoServiciosLinea>();
        return servicios;
    }
}
