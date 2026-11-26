using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.PruebasHardware.Cli;

namespace RadioAficionado.PruebasHardware.Simulacion;

/// <summary>
/// Radio simulado (equivalente al modelo Dummy de Hamlib) con latencia configurable y fallos inyectables: cable desenchufado, radio
/// apagada, motor muerto que se reinicia solo y liberacion automatica del PTT. No toca ningun hardware.
/// </summary>
public sealed class SimuladorRig : IControlRig
{
    private readonly IReloj _reloj;
    private readonly int _latenciaMs;
    private Frecuencia _frecuencia = Frecuencia.DesdeHz(14_074_000);
    private ModoOperacion _modo = ModoOperacion.SSB;
    private SubModoOperacion? _subModo = SubModoOperacion.USB;
    private bool _ptt;
    private bool _split;
    private Frecuencia? _vfoB;
    private bool _conectado;

    /// <summary>Crea el radio simulado.</summary>
    /// <param name="reloj">Reloj de la herramienta.</param>
    /// <param name="latenciaMs">Latencia de cada orden en milisegundos reales (0 por defecto: un temporizador de 1 ms tarda unos 15 ms en Windows y falsearia el reloj virtual).</param>
    public SimuladorRig(IReloj reloj, int latenciaMs = 0)
    {
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _latenciaMs = Math.Max(0, latenciaMs);
    }

    /// <summary>True mientras el fallo "cable desenchufado" o "radio apagada" esta activo.</summary>
    public bool Fallando { get; set; }

    /// <summary>Si no es null, todas las ordenes fallan hasta ese instante virtual (motor que se reinicia).</summary>
    public TimeSpan? FalloHasta { get; set; }

    /// <summary>Si no es null, el PTT se libera solo al llegar a ese instante virtual (modela la liberacion por falta de latido).</summary>
    public TimeSpan? LiberarPttEn { get; set; }

    /// <summary>True si el PTT esta activo ahora.</summary>
    public bool PttActivo => _ptt;

    /// <summary>Veces que se ha activado el PTT.</summary>
    public int VecesPttActivado { get; private set; }

    /// <summary>Instante virtual en que se activo el PTT por ultima vez.</summary>
    public TimeSpan? UltimaActivacionPtt { get; private set; }

    /// <summary>Si es true, soltar el PTT falla (para probar que la herramienta lo reintenta y lo avisa).</summary>
    public bool FallarAlSoltar { get; set; }

    /// <inheritdoc />
    public bool EstaConectado => _conectado && !EstaFallando();

    /// <inheritdoc />
    public string? ModeloRadio => _conectado ? "Dummy (simulado)" : null;

    /// <inheritdoc />
    public event EventHandler<EstadoRig>? EstadoCambiado;

    /// <inheritdoc />
    public async Task ConectarAsync(string host = "localhost", int puerto = 4532, CancellationToken ct = default)
    {
        await Esperar(ct).ConfigureAwait(false);
        if (EstaFallando())
        {
            throw new IOException("Sin conexion con el radio (simulado).");
        }

        _conectado = true;
    }

    /// <inheritdoc />
    public Task DesconectarAsync(CancellationToken ct = default)
    {
        _conectado = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<EstadoRig> ObtenerEstadoAsync(CancellationToken ct = default)
    {
        await Esperar(ct).ConfigureAwait(false);
        ComprobarConexion();
        AplicarLiberacionProgramada();
        return new EstadoRig
        {
            Frecuencia = _frecuencia,
            Modo = _modo,
            SubModo = _subModo,
            NivelSenal = 5,
            PotenciaVatios = 5,
            Transmitiendo = _ptt,
            AnchoDeBandaHz = 2400,
            VfoActivo = 'A',
            SplitActivo = _split,
            FrecuenciaVfoB = _vfoB,
            Swr = _ptt ? 1.2 : 0,
            Alc = _ptt ? 30 : 0
        };
    }

    /// <inheritdoc />
    public async Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        await Esperar(ct).ConfigureAwait(false);
        ComprobarConexion();
        _frecuencia = frecuencia;
        EstadoCambiado?.Invoke(this, await ObtenerEstadoAsync(ct).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task CambiarModoAsync(ModoOperacion modo, SubModoOperacion? subModo = null, CancellationToken ct = default)
    {
        await Esperar(ct).ConfigureAwait(false);
        ComprobarConexion();
        _modo = modo;
        _subModo = subModo;
    }

    /// <inheritdoc />
    public async Task CambiarPotenciaAsync(double vatios, CancellationToken ct = default)
    {
        await Esperar(ct).ConfigureAwait(false);
        ComprobarConexion();
    }

    /// <inheritdoc />
    public Task CambiarPttAsync(bool activar, CancellationToken ct = default) => PonerPtt(activar, ct);

    /// <inheritdoc />
    public async Task CambiarVfoAsync(char vfo, CancellationToken ct = default)
    {
        await Esperar(ct).ConfigureAwait(false);
        ComprobarConexion();
    }

    /// <inheritdoc />
    public async Task ActivarSplitAsync(bool activar, CancellationToken ct = default)
    {
        await Esperar(ct).ConfigureAwait(false);
        ComprobarConexion();
        _split = activar;
        if (!activar)
        {
            _vfoB = null;
        }
    }

    /// <inheritdoc />
    public async Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        await Esperar(ct).ConfigureAwait(false);
        ComprobarConexion();
        _vfoB = frecuencia;
    }

    /// <inheritdoc />
    public Task CambiarPttDtrAsync(bool activar, CancellationToken ct = default) => PonerPtt(activar, ct);

    /// <inheritdoc />
    public Task CambiarPttRtsAsync(bool activar, CancellationToken ct = default) => PonerPtt(activar, ct);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task PonerPtt(bool activar, CancellationToken ct)
    {
        await Esperar(ct).ConfigureAwait(false);
        if (!activar && FallarAlSoltar)
        {
            throw new IOException("No se pudo soltar el PTT (simulado).");
        }

        ComprobarConexion();
        _ptt = activar;
        if (activar)
        {
            VecesPttActivado++;
            UltimaActivacionPtt = _reloj.Transcurrido;
        }
    }

    private bool EstaFallando() => Fallando || (FalloHasta is not null && _reloj.Transcurrido < FalloHasta.Value);

    private void ComprobarConexion()
    {
        if (EstaFallando())
        {
            throw new IOException("Sin conexion con el radio (simulado).");
        }

        if (!_conectado)
        {
            throw new InvalidOperationException("El radio simulado no esta conectado.");
        }
    }

    private void AplicarLiberacionProgramada()
    {
        if (_ptt && LiberarPttEn is not null && _reloj.Transcurrido >= LiberarPttEn.Value)
        {
            _ptt = false;
            LiberarPttEn = null;
        }
    }

    private Task Esperar(CancellationToken ct) => _latenciaMs == 0 ? Task.CompletedTask : Task.Delay(_latenciaMs, ct);
}

/// <summary>Controlador de PTT simulado (tarjeta CM108 o pin de placa) para recorrer el circuito sin hardware.</summary>
public sealed class SimuladorControladorPtt : IControladorPtt
{
    private volatile bool _activo;

    /// <summary>Crea el controlador simulado.</summary>
    /// <param name="metodo">Metodo que representa.</param>
    public SimuladorControladorPtt(MetodoPttPerfil metodo)
    {
        Capacidades = new CapacidadesControladorPtt(metodo, PuedeLeerEstado: true, EsLocal: true, "Simulado");
    }

    /// <inheritdoc />
    public CapacidadesControladorPtt Capacidades { get; }

    /// <inheritdoc />
    public bool EstaActivo => _activo;

    /// <inheritdoc />
    public event EventHandler<string>? DispositivoDesconectado;

    /// <summary>Simula que el dispositivo desaparece.</summary>
    public void Desenchufar() => DispositivoDesconectado?.Invoke(this, "simulado");

    /// <inheritdoc />
    public Task PonerEnReposoAsync(CancellationToken ct = default)
    {
        _activo = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ActivarAsync(CancellationToken ct = default)
    {
        _activo = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task LiberarAsync(CancellationToken ct = default)
    {
        _activo = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<bool?> LeerActivoAsync(CancellationToken ct = default) => Task.FromResult<bool?>(_activo);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
