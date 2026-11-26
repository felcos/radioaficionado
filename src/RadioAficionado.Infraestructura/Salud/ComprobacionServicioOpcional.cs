using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace RadioAficionado.Infraestructura.Salud;

/// <summary>
/// Comprobacion de un servicio asociado opcional (DX Cluster, relay con la Web, motor de radio): si esta caido el resultado es
/// "degradado", nunca "no disponible", porque la aplicacion sigue funcionando sin el. La descripcion es fija y no filtra datos internos.
/// </summary>
public sealed class ComprobacionServicioOpcional : IHealthCheck
{
    private readonly string _nombre;
    private readonly Func<bool> _estaDisponible;

    /// <summary>
    /// Crea la comprobacion.
    /// </summary>
    /// <param name="nombre">Nombre legible del servicio (sin datos sensibles).</param>
    /// <param name="estaDisponible">Devuelve true si el servicio esta disponible o no esta activado.</param>
    public ComprobacionServicioOpcional(string nombre, Func<bool> estaDisponible)
    {
        _nombre = string.IsNullOrWhiteSpace(nombre) ? throw new ArgumentException("El nombre es obligatorio.", nameof(nombre)) : nombre;
        _estaDisponible = estaDisponible ?? throw new ArgumentNullException(nameof(estaDisponible));
    }

    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return Task.FromResult(_estaDisponible()
                ? HealthCheckResult.Healthy($"{_nombre}: disponible.")
                : HealthCheckResult.Degraded($"{_nombre}: no disponible."));
        }
        catch (Exception)
        {
            return Task.FromResult(HealthCheckResult.Degraded($"{_nombre}: no disponible."));
        }
    }
}
