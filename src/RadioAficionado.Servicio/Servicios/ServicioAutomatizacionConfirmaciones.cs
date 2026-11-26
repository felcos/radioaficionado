using RadioAficionado.Infraestructura.Confirmaciones;

namespace RadioAficionado.Servicio.Servicios;

/// <summary>
/// Aloja el bucle de automatización de confirmaciones (envío y descarga programados) dentro del Servicio local.
/// Desactivado por defecto: con los ajustes por defecto cada ciclo no hace nada.
/// </summary>
public sealed class ServicioAutomatizacionConfirmaciones : BackgroundService
{
    private readonly BucleAutomatizacionConfirmaciones _bucle;

    /// <summary>
    /// Crea el servicio hospedado.
    /// </summary>
    /// <param name="bucle">Bucle de automatización.</param>
    public ServicioAutomatizacionConfirmaciones(BucleAutomatizacionConfirmaciones bucle)
    {
        _bucle = bucle ?? throw new ArgumentNullException(nameof(bucle));
    }

    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return _bucle.EjecutarAsync(stoppingToken);
    }
}
