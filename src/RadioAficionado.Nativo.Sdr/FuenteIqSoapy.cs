using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Nativo.Sdr;

/// <summary>
/// Adaptador de <see cref="IReceptorSdr"/> (SoapySDR) a <see cref="IFuenteIq"/>: convierte los bloques de <c>double[]</c> a
/// <c>float</c> entrelazado con un buffer reciclado. Es la fuente principal con hardware (RTL-SDR, Airspy, HackRF, SDRplay...).
/// </summary>
/// <remarks>
/// Si la biblioteca nativa de SoapySDR no esta, <see cref="IniciarAsync"/> deja la fuente en error con la causa y la accion recomendada
/// (no se lanza nada fuera de control).
/// </remarks>
public sealed class FuenteIqSoapy : IFuenteIq
{
    private readonly IReceptorSdr _receptor;
    private readonly string _dispositivo;
    private float[] _buffer = new float[16384];
    private long _secuencia;

    /// <inheritdoc />
    public string Nombre => $"SoapySDR ({_dispositivo})";

    /// <inheritdoc />
    public EstadoFuenteIq Estado { get; private set; } = EstadoFuenteIq.Desconectada;

    /// <inheritdoc />
    public string? UltimoMotivo { get; private set; }

    /// <inheritdoc />
    public double TasaHz => _receptor.TasaDeMuestreoHz;

    /// <inheritdoc />
    public double FrecuenciaCentralHz => _receptor.FrecuenciaCentralHz;

    /// <inheritdoc />
    public bool AdmiteCambiarFrecuencia => true;

    /// <inheritdoc />
    public event Action<BloqueIq>? BloqueRecibido;

    /// <inheritdoc />
    public event Action<CambioEstadoFuenteIq>? EstadoCambiado;

    /// <summary>Crea el adaptador.</summary>
    /// <param name="receptor">Receptor SoapySDR.</param>
    /// <param name="dispositivo">Argumentos del dispositivo (por ejemplo <c>driver=rtlsdr</c>).</param>
    public FuenteIqSoapy(IReceptorSdr receptor, string dispositivo = "driver=rtlsdr")
    {
        _receptor = receptor ?? throw new ArgumentNullException(nameof(receptor));
        _dispositivo = string.IsNullOrWhiteSpace(dispositivo) ? "driver=rtlsdr" : dispositivo;
    }

    /// <inheritdoc />
    public async Task IniciarAsync(CancellationToken ct = default)
    {
        Cambiar(EstadoFuenteIq.Conectando, null);
        try
        {
            _receptor.MuestrasRecibidas -= AlRecibir;
            _receptor.MuestrasRecibidas += AlRecibir;
            await _receptor.ConectarAsync(_dispositivo, ct).ConfigureAwait(false);
            Cambiar(EstadoFuenteIq.Activa, null);
        }
        catch (Exception ex) when (ex is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Cambiar(EstadoFuenteIq.Error, $"No se pudo abrir el receptor ({ex.Message}). Instale SoapySDR y el modulo de su dispositivo, y compruebe que ningun otro programa lo usa.");
        }
    }

    /// <inheritdoc />
    public async Task DetenerAsync(CancellationToken ct = default)
    {
        _receptor.MuestrasRecibidas -= AlRecibir;
        if (_receptor.EstaConectado)
        {
            await _receptor.DesconectarAsync(ct).ConfigureAwait(false);
        }

        Cambiar(EstadoFuenteIq.Desconectada, null);
    }

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct = default)
        => _receptor.EstaConectado ? _receptor.ConfigurarFrecuenciaAsync(frecuenciaHz, ct) : Task.CompletedTask;

    /// <inheritdoc />
    public Task CambiarGananciaAsync(double gananciaDb, CancellationToken ct = default)
        => _receptor.EstaConectado ? _receptor.ConfigurarGananciaAsync(gananciaDb, ct) : Task.CompletedTask;

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await DetenerAsync().ConfigureAwait(false);

    private void AlRecibir(object? emisor, MuestrasSdrEventArgs e)
    {
        int n = Math.Min(e.MuestrasI.Length, e.MuestrasQ.Length);
        if (_buffer.Length < 2 * n)
        {
            _buffer = new float[2 * n];
        }

        for (int k = 0; k < n; k++)
        {
            _buffer[2 * k] = (float)e.MuestrasI[k];
            _buffer[(2 * k) + 1] = (float)e.MuestrasQ[k];
        }

        BloqueRecibido?.Invoke(new BloqueIq(_buffer.AsMemory(0, 2 * n), e.FrecuenciaCentralHz > 0 ? e.FrecuenciaCentralHz : _receptor.FrecuenciaCentralHz, _receptor.TasaDeMuestreoHz, _secuencia++, e.Marca));
    }

    private void Cambiar(EstadoFuenteIq estado, string? motivo)
    {
        Estado = estado;
        UltimoMotivo = motivo;
        EstadoCambiado?.Invoke(new CambioEstadoFuenteIq(estado, motivo));
    }
}
