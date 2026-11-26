using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Aplicacion.Sdr;

/// <summary>Configuracion de una exploracion de rango.</summary>
/// <param name="CanalId">Receptor virtual que explora.</param>
/// <param name="DesdeHz">Inicio del rango.</param>
/// <param name="HastaHz">Fin del rango.</param>
/// <param name="PasoHz">Paso entre frecuencias.</param>
/// <param name="UmbralDbfs">Nivel a partir del cual hay senal.</param>
/// <param name="Permanencia">Tiempo que se mide en cada frecuencia.</param>
/// <param name="Retencion">Tiempo que se espera tras desaparecer la senal antes de continuar.</param>
public sealed record ConfiguracionExploracionSdr(int CanalId, double DesdeHz, double HastaHz, double PasoHz, double UmbralDbfs, TimeSpan Permanencia, TimeSpan Retencion);

/// <summary>
/// Exploracion de un rango de frecuencias con silenciador: recorre el rango con un receptor virtual, se detiene en las senales que
/// superan el umbral y continua cuando desaparecen. Si la frecuencia queda fuera del ancho capturado recentra la fuente (si puede).
/// </summary>
public sealed class ExploradorSdr
{
    private readonly IMotorReceptores _motor;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;

    /// <summary>Frecuencia que se esta midiendo.</summary>
    public double FrecuenciaActualHz { get; private set; }

    /// <summary>True si esta parado en una senal.</summary>
    public bool ParadoEnSenal { get; private set; }

    /// <summary>Se encontro una senal en esa frecuencia.</summary>
    public event Action<double>? SenalEncontrada;

    /// <summary>La senal de esa frecuencia desaparecio.</summary>
    public event Action<double>? SenalPerdida;

    /// <summary>Crea el explorador.</summary>
    /// <param name="motor">Motor de receptores.</param>
    /// <param name="esperar">Funcion de espera (null = Task.Delay; las pruebas la sustituyen).</param>
    public ExploradorSdr(IMotorReceptores motor, Func<TimeSpan, CancellationToken, Task>? esperar = null)
    {
        _motor = motor ?? throw new ArgumentNullException(nameof(motor));
        _esperar = esperar ?? Task.Delay;
    }

    /// <summary>Explora hasta que se cancele. Una pasada completa recorre todo el rango y vuelve al principio.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea que termina al cancelar.</returns>
    public async Task EjecutarAsync(ConfiguracionExploracionSdr configuracion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        if (configuracion.PasoHz <= 0 || configuracion.HastaHz <= configuracion.DesdeHz)
        {
            throw new ArgumentException("Rango o paso no validos.", nameof(configuracion));
        }

        ICanalReceptor canal = _motor.Canales.FirstOrDefault(c => c.Id == configuracion.CanalId)
            ?? throw new KeyNotFoundException($"Receptor {configuracion.CanalId} no encontrado.");
        double f = configuracion.DesdeHz;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                FrecuenciaActualHz = f;
                await SintonizarAsync(canal, f, ct).ConfigureAwait(false);
                await _esperar(configuracion.Permanencia, ct).ConfigureAwait(false);
                if (canal.NivelDbfs >= configuracion.UmbralDbfs)
                {
                    ParadoEnSenal = true;
                    SenalEncontrada?.Invoke(f);
                    while (canal.NivelDbfs >= configuracion.UmbralDbfs && !ct.IsCancellationRequested)
                    {
                        await _esperar(configuracion.Permanencia, ct).ConfigureAwait(false);
                    }

                    await _esperar(configuracion.Retencion, ct).ConfigureAwait(false);
                    ParadoEnSenal = false;
                    SenalPerdida?.Invoke(f);
                }

                f += configuracion.PasoHz;
                if (f > configuracion.HastaHz)
                {
                    f = configuracion.DesdeHz;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Exploracion detenida por el usuario.
        }
        finally
        {
            ParadoEnSenal = false;
        }
    }

    private async Task SintonizarAsync(ICanalReceptor canal, double f, CancellationToken ct)
    {
        ConfiguracionCanalReceptor nueva = canal.Configuracion with { FrecuenciaHz = f, SilenciadorActivo = true };
        try
        {
            _motor.ActualizarCanal(canal.Id, nueva);
        }
        catch (MotorSdrException) when (_motor.Fuente is { AdmiteCambiarFrecuencia: true } fuente)
        {
            // Fuera del ancho capturado: se recentra la fuente dejando la frecuencia a un cuarto de la tasa del centro.
            await fuente.CambiarFrecuenciaAsync(f - (fuente.TasaHz * 0.25), ct).ConfigureAwait(false);
            _motor.ActualizarCanal(canal.Id, nueva);
        }
    }
}
