using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Salud;

/// <summary>
/// Comprobacion de salud de la base de datos: comprueba de verdad que se puede conectar, con un tiempo maximo (3 s por defecto).
/// Nunca devuelve la cadena de conexion, rutas ni mensajes de excepcion (la descripcion es fija).
/// </summary>
/// <remarks>
/// Cómo se usa: <c>AddCheck("base-de-datos", ComprobacionBaseDeDatos.Crear(proveedor))</c> o, en pruebas, con un delegado propio.
/// </remarks>
public sealed class ComprobacionBaseDeDatos : IHealthCheck
{
    /// <summary>Tiempo maximo por defecto de la comprobacion.</summary>
    public static readonly TimeSpan LimitePorDefecto = TimeSpan.FromSeconds(3);

    private readonly Func<CancellationToken, Task<bool>> _puedeConectar;
    private readonly TimeSpan _limite;

    /// <summary>
    /// Crea la comprobacion con un delegado de conexion (permite probarla sin base de datos real).
    /// </summary>
    /// <param name="puedeConectar">Devuelve true si la base de datos responde.</param>
    /// <param name="limite">Tiempo maximo; por defecto 3 s.</param>
    public ComprobacionBaseDeDatos(Func<CancellationToken, Task<bool>> puedeConectar, TimeSpan? limite = null)
    {
        _puedeConectar = puedeConectar ?? throw new ArgumentNullException(nameof(puedeConectar));
        _limite = limite ?? LimitePorDefecto;
    }

    /// <summary>
    /// Crea la comprobacion sobre <see cref="ContextoRadioAficionado"/> usando un ambito nuevo por ejecucion.
    /// </summary>
    /// <param name="proveedor">Proveedor de servicios (para crear ambitos).</param>
    /// <returns>La comprobacion lista para registrar.</returns>
    public static ComprobacionBaseDeDatos Crear(IServiceProvider proveedor)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        IServiceScopeFactory fabrica = proveedor.GetRequiredService<IServiceScopeFactory>();

        return new ComprobacionBaseDeDatos(async ct =>
        {
            using IServiceScope ambito = fabrica.CreateScope();
            ContextoRadioAficionado contexto = ambito.ServiceProvider.GetRequiredService<ContextoRadioAficionado>();
            return await contexto.Database.CanConnectAsync(ct).ConfigureAwait(false);
        });
    }

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(_limite);

        try
        {
            Task<bool> consulta = _puedeConectar(limite.Token);
            Task espera = await Task.WhenAny(consulta, Task.Delay(_limite, cancellationToken)).ConfigureAwait(false);
            if (espera != consulta)
            {
                limite.Cancel();
                return HealthCheckResult.Unhealthy("Base de datos no disponible (tiempo agotado).");
            }

            return await consulta.ConfigureAwait(false)
                ? HealthCheckResult.Healthy("Base de datos disponible.")
                : HealthCheckResult.Unhealthy("Base de datos no disponible.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Sin excepcion en el resultado: el mensaje podria contener la cadena de conexion o rutas internas.
            return HealthCheckResult.Unhealthy("Base de datos no disponible.");
        }
    }
}
