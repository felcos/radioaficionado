using System.Collections.Concurrent;

namespace RadioAficionado.Web.Servicios.Mensajeria;

/// <summary>
/// Ejecuta trabajos fuera de la peticion (por ejemplo, enviar un correo) en su propio ambito de inyeccion, sin que la duracion del trabajo
/// se note en el tiempo de respuesta. Evita revelar por tiempo si una cuenta existe.
/// </summary>
public interface IEjecutorSegundoPlano
{
    /// <summary>Encola un trabajo. Los fallos se registran y nunca llegan a quien lo encola.</summary>
    /// <param name="trabajo">Trabajo, con el proveedor de servicios de un ambito propio.</param>
    void Encolar(Func<IServiceProvider, CancellationToken, Task> trabajo);
}

/// <summary>Ejecutor real: un <see cref="Task"/> por trabajo con ambito propio, limitado en concurrencia y cancelado al parar la aplicacion.</summary>
public sealed class EjecutorSegundoPlano : IEjecutorSegundoPlano
{
    /// <summary>Trabajos simultaneos maximos; el resto se descarta con un aviso (un atacante no puede acumular envios).</summary>
    public const int MaximoSimultaneos = 32;

    private readonly IServiceScopeFactory _ambitos;
    private readonly IHostApplicationLifetime _vida;
    private readonly ILogger<EjecutorSegundoPlano> _logger;
    private readonly ConcurrentDictionary<Guid, Task> _activos = new();

    /// <summary>Crea el ejecutor.</summary>
    /// <param name="ambitos">Fabrica de ambitos.</param>
    /// <param name="vida">Ciclo de vida de la aplicacion.</param>
    /// <param name="logger">Registro tecnico.</param>
    public EjecutorSegundoPlano(IServiceScopeFactory ambitos, IHostApplicationLifetime vida, ILogger<EjecutorSegundoPlano> logger)
    {
        _ambitos = ambitos ?? throw new ArgumentNullException(nameof(ambitos));
        _vida = vida ?? throw new ArgumentNullException(nameof(vida));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public void Encolar(Func<IServiceProvider, CancellationToken, Task> trabajo)
    {
        ArgumentNullException.ThrowIfNull(trabajo);
        if (_activos.Count >= MaximoSimultaneos)
        {
            _logger.LogWarning("Trabajo en segundo plano descartado: hay {Activos} en curso.", _activos.Count);
            return;
        }

        Guid id = Guid.NewGuid();
        Task tarea = Task.Run(async () =>
        {
            try
            {
                using IServiceScope ambito = _ambitos.CreateScope();
                await trabajo(ambito.ServiceProvider, _vida.ApplicationStopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // La aplicacion se esta parando.
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Fallo un trabajo en segundo plano.");
            }
            finally
            {
                _activos.TryRemove(id, out _);
            }
        });
        _activos[id] = tarea;
    }
}
