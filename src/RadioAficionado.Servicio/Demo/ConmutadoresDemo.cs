using System.Collections.Concurrent;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Demo;

namespace RadioAficionado.Servicio.Demo;

/// <summary>
/// <see cref="IAudioPipeline"/> unico que ve el resto del Servicio: en modo real delega en el pipeline de la tarjeta de sonido y en demo o
/// reproduccion en el simulado. Con la simulacion activa ninguna orden (captura, transmision) llega al dispositivo real.
/// </summary>
public sealed class PipelineAudioConmutable : IAudioPipeline
{
    private readonly IAudioPipeline _real;
    private readonly PipelineAudioSimulado _simulado;
    private readonly IServicioModoDemo _modo;
    private readonly ConcurrentDictionary<Guid, (Guid Real, Guid Simulado)> _suscripciones = new();

    /// <summary>Crea el conmutador.</summary>
    /// <param name="real">Pipeline real.</param>
    /// <param name="simulado">Pipeline simulado.</param>
    /// <param name="modo">Conmutador del modo demo.</param>
    public PipelineAudioConmutable(IAudioPipeline real, PipelineAudioSimulado simulado, IServicioModoDemo modo)
    {
        _real = real ?? throw new ArgumentNullException(nameof(real));
        _simulado = simulado ?? throw new ArgumentNullException(nameof(simulado));
        _modo = modo ?? throw new ArgumentNullException(nameof(modo));
    }

    private IAudioPipeline Activo => _modo.EsSimulado ? _simulado : _real;

    /// <inheritdoc />
    public bool EstaActivo => Activo.EstaActivo;

    /// <inheritdoc />
    public int TasaDeMuestreoHz => Activo.TasaDeMuestreoHz;

    /// <inheritdoc />
    public Task IniciarCapturaAsync(string dispositivoId, int tasaDeMuestreoHz = 12000, CancellationToken ct = default) =>
        Activo.IniciarCapturaAsync(dispositivoId, tasaDeMuestreoHz, ct);

    /// <inheritdoc />
    public Task DetenerCapturaAsync(CancellationToken ct = default) => Activo.DetenerCapturaAsync(ct);

    /// <summary>Detiene la captura del pipeline real aunque la aplicacion este en demo (al entrar en simulacion).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public Task DetenerCapturaRealAsync(CancellationToken ct = default) => _real.DetenerCapturaAsync(ct);

    /// <inheritdoc />
    public Guid Suscribir(Action<MuestraAudio> consumidor)
    {
        ArgumentNullException.ThrowIfNull(consumidor);
        Guid id = Guid.NewGuid();

        // El consumidor recibe solo el audio de la fuente que esta activa en ese momento.
        Guid real = _real.Suscribir(muestra =>
        {
            if (!_modo.EsSimulado)
            {
                consumidor(muestra);
            }
        });
        Guid simulado = _simulado.Suscribir(muestra =>
        {
            if (_modo.EsSimulado)
            {
                consumidor(muestra);
            }
        });
        _suscripciones[id] = (real, simulado);
        return id;
    }

    /// <inheritdoc />
    public void Desuscribir(Guid suscripcionId)
    {
        if (_suscripciones.TryRemove(suscripcionId, out (Guid Real, Guid Simulado) par))
        {
            _real.Desuscribir(par.Real);
            _simulado.Desuscribir(par.Simulado);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DispositivoAudio>> ObtenerDispositivosAsync(CancellationToken ct = default) => Activo.ObtenerDispositivosAsync(ct);

    /// <inheritdoc />
    public Task TransmitirAudioAsync(ReadOnlyMemory<short> datos, CancellationToken ct = default) => Activo.TransmitirAudioAsync(datos, ct);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _simulado.DisposeAsync().ConfigureAwait(false);
        await _real.DisposeAsync().ConfigureAwait(false);
    }
}

/// <summary>
/// <see cref="IRepositorioQso"/> que ve el resto del Servicio: en modo real delega en el libro real; en demo o reproduccion, en el libro de
/// practica en memoria. Es la garantia de que ningun contacto simulado llega al libro real.
/// </summary>
public sealed class RepositorioQsoConmutable : IRepositorioQso
{
    private readonly IRepositorioQso _real;
    private readonly RepositorioQsoDemo _demo;
    private readonly IServicioModoDemo _modo;

    /// <summary>Crea el conmutador.</summary>
    /// <param name="real">Libro real.</param>
    /// <param name="demo">Libro de practica.</param>
    /// <param name="modo">Conmutador del modo demo.</param>
    public RepositorioQsoConmutable(IRepositorioQso real, RepositorioQsoDemo demo, IServicioModoDemo modo)
    {
        _real = real ?? throw new ArgumentNullException(nameof(real));
        _demo = demo ?? throw new ArgumentNullException(nameof(demo));
        _modo = modo ?? throw new ArgumentNullException(nameof(modo));
    }

    private IRepositorioQso Activo => _modo.EsSimulado ? _demo : _real;

    /// <inheritdoc />
    public Task<Qso?> ObtenerPorIdAsync(Guid id, CancellationToken ct) => Activo.ObtenerPorIdAsync(id, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<Qso>> ObtenerTodosAsync(CancellationToken ct) => Activo.ObtenerTodosAsync(ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<Qso>> BuscarPorIndicativoAsync(Indicativo indicativo, CancellationToken ct) => Activo.BuscarPorIndicativoAsync(indicativo, ct);

    /// <inheritdoc />
    public Task AgregarAsync(Qso qso, CancellationToken ct) => Activo.AgregarAsync(qso, ct);

    /// <inheritdoc />
    public Task ActualizarAsync(Qso qso, CancellationToken ct) => Activo.ActualizarAsync(qso, ct);

    /// <inheritdoc />
    public Task<int> ContarAsync(CancellationToken ct) => Activo.ContarAsync(ct);

    /// <inheritdoc />
    public Task<ResultadoPaginado<Qso>> ObtenerPaginadoAsync(int pagina, int tamano, FiltroQso? filtro, CancellationToken ct) => Activo.ObtenerPaginadoAsync(pagina, tamano, filtro, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<Qso>> ObtenerRecientesAsync(int cantidad, CancellationToken ct) => Activo.ObtenerRecientesAsync(cantidad, ct);

    /// <inheritdoc />
    public Task<int> ContarConFiltroAsync(FiltroQso? filtro, CancellationToken ct) => Activo.ContarConFiltroAsync(filtro, ct);

    /// <inheritdoc />
    public Task EliminarAsync(Qso qso, CancellationToken ct) => Activo.EliminarAsync(qso, ct);

    /// <inheritdoc />
    public Task<bool> ExisteDuplicadoAsync(Indicativo indicativoContacto, DateTimeOffset fechaHoraInicio, Frecuencia frecuencia, ModoOperacion modo, CancellationToken ct) =>
        Activo.ExisteDuplicadoAsync(indicativoContacto, fechaHoraInicio, frecuencia, modo, ct);
}
