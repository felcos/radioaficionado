using RadioAficionado.Aplicacion.Estaciones;
using RadioAficionado.Dominio.Estaciones;

namespace RadioAficionado.Web.Servicios;

/// <summary>
/// Tarea periodica de la estacion compartida: caducidades (licencias declaradas, accesos, avisos de menos de 24 h), retencion del registro y
/// anonimizacion de la actividad pasada de las cuentas que ya no existen. Se ejecuta cada hora y no frena el arranque si las tablas aun no existen.
/// </summary>
public sealed class ServicioMantenimientoEstacion : BackgroundService
{
    /// <summary>Intervalo entre ejecuciones.</summary>
    public static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _ambitos;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioMantenimientoEstacion> _logger;

    /// <summary>Crea el servicio.</summary>
    /// <param name="ambitos">Fabrica de ambitos.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro tecnico.</param>
    public ServicioMantenimientoEstacion(IServiceScopeFactory ambitos, TimeProvider reloj, ILogger<ServicioMantenimientoEstacion> logger)
    {
        _ambitos = ambitos;
        _reloj = reloj;
        _logger = logger;
    }

    /// <summary>Una pasada de mantenimiento sobre todas las estaciones.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Numero de miembros cuyo estado cambio por caducidad.</returns>
    public async Task<int> EjecutarAsync(CancellationToken ct = default)
    {
        int cambios = 0;
        using IServiceScope ambito = _ambitos.CreateScope();
        IRepositorioEstacionCompartida repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioEstacionCompartida>();
        ServicioEstacionCompartida servicio = ambito.ServiceProvider.GetRequiredService<ServicioEstacionCompartida>();
        ServicioRegistroActividad registro = ambito.ServiceProvider.GetRequiredService<ServicioRegistroActividad>();
        foreach (EstacionCompartida estacion in await repositorio.ListarEstacionesAsync(ct).ConfigureAwait(false))
        {
            try
            {
                cambios += await servicio.ProcesarCaducidadesAsync(estacion.PropietarioId, ct).ConfigureAwait(false);
                await registro.AplicarRetencionAsync(estacion.Id, Math.Max(30, estacion.RetencionDias), _reloj.GetUtcNow(), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Fallo el mantenimiento de la estacion compartida {Estacion}", estacion.Id);
            }
        }

        return cambios;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer t = new(Intervalo);
        try
        {
            do
            {
                try
                {
                    await EjecutarAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Si las tablas aun no existen (migracion pendiente) no se rompe nada.
                    _logger.LogDebug(ex, "Mantenimiento de la estacion compartida no ejecutado");
                }
            }
            while (await t.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // Parada ordenada.
        }
    }
}
