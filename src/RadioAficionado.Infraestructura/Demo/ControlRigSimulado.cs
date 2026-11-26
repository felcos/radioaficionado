using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Demo;

/// <summary>
/// Radio simulada dentro del proceso: frecuencia, modo, potencia, VFO, split y PTT sin ningun hardware, con inyeccion de fallos.
/// Nunca abre puertos, sockets ni dispositivos: <see cref="ConectarAsync"/> ignora host y puerto.
/// </summary>
/// <remarks>
/// <para>Es la unica radio simulada del proyecto (el movil la reutiliza en vez de tener otra). Los medidores los anade
/// <see cref="DecoradorMedidoresDemo"/>.</para>
/// <para>Fallos: <see cref="FalloRadioDemo.Desconexion"/> lanza <see cref="InvalidOperationException"/> en toda orden;
/// <see cref="FalloRadioDemo.RetardoControl"/> retrasa cada orden; <see cref="FalloRadioDemo.TransmisionAtascada"/> hace que la orden de soltar
/// el PTT no surta efecto mientras el fallo siga activo (el coordinador de PTT lo detecta y avisa). Al retirar el fallo o al liberar el
/// objeto, el PTT se suelta: la simulacion no deja la transmision activa.</para>
/// </remarks>
public sealed class ControlRigSimulado : IControlRig
{
    private readonly object _bloqueo = new();
    private readonly TimeProvider _reloj;
    private Frecuencia _frecuencia;
    private ModoOperacion _modo = ModoOperacion.SSB;
    private SubModoOperacion? _subModo = SubModoOperacion.USB;
    private double _potencia;
    private bool _transmitiendo;
    private char _vfo = 'A';
    private bool _split;
    private Frecuencia? _frecuenciaVfoB;
    private bool _conectado;
    private FalloRadioDemo _fallo;

    /// <summary>Retardo aplicado a cada orden con el fallo <see cref="FalloRadioDemo.RetardoControl"/>.</summary>
    public static readonly TimeSpan RetardoDeFallo = TimeSpan.FromMilliseconds(1500);

    /// <summary>Crea la radio simulada.</summary>
    /// <param name="frecuenciaInicialHz">Frecuencia inicial.</param>
    /// <param name="potenciaInicialVatios">Potencia inicial.</param>
    /// <param name="reloj">Reloj (para los retardos de fallo).</param>
    public ControlRigSimulado(long frecuenciaInicialHz = 14_074_000, double potenciaInicialVatios = 25, TimeProvider? reloj = null)
    {
        _frecuencia = Frecuencia.DesdeHz(frecuenciaInicialHz);
        _potencia = potenciaInicialVatios;
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public event EventHandler<EstadoRig>? EstadoCambiado;

    /// <inheritdoc />
    public bool EstaConectado
    {
        get
        {
            lock (_bloqueo)
            {
                return _conectado && _fallo != FalloRadioDemo.Desconexion;
            }
        }
    }

    /// <inheritdoc />
    public string? ModeloRadio => "Radio simulada (demo)";

    /// <summary>Fallo inyectado actualmente.</summary>
    public FalloRadioDemo Fallo
    {
        get
        {
            lock (_bloqueo)
            {
                return _fallo;
            }
        }
    }

    /// <summary>Inyecta o retira un fallo. Al retirar <see cref="FalloRadioDemo.TransmisionAtascada"/> el PTT se suelta.</summary>
    /// <param name="fallo">Fallo a aplicar.</param>
    public void FijarFallo(FalloRadioDemo fallo)
    {
        EstadoRig? aviso = null;
        lock (_bloqueo)
        {
            FalloRadioDemo previo = _fallo;
            _fallo = fallo;
            if (previo == FalloRadioDemo.TransmisionAtascada && fallo != FalloRadioDemo.TransmisionAtascada && _transmitiendo)
            {
                _transmitiendo = false;
                aviso = Instantanea();
            }
        }

        if (aviso is not null)
        {
            EstadoCambiado?.Invoke(this, aviso);
        }
    }

    /// <inheritdoc />
    public Task ConectarAsync(string host = "localhost", int puerto = 4532, CancellationToken ct = default)
    {
        // Simulado: no se abre ninguna conexion (host y puerto se ignoran a proposito).
        lock (_bloqueo)
        {
            _conectado = true;
        }

        Notificar();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DesconectarAsync(CancellationToken ct = default)
    {
        lock (_bloqueo)
        {
            _conectado = false;
            _transmitiendo = false;
        }

        Notificar();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<EstadoRig> ObtenerEstadoAsync(CancellationToken ct = default)
    {
        await PrepararOrdenAsync(ct).ConfigureAwait(false);
        lock (_bloqueo)
        {
            return Instantanea();
        }
    }

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default) => AplicarAsync(() => _frecuencia = frecuencia, ct);

    /// <inheritdoc />
    public Task CambiarModoAsync(ModoOperacion modo, SubModoOperacion? subModo = null, CancellationToken ct = default) => AplicarAsync(() =>
    {
        _modo = modo;
        _subModo = subModo;
    }, ct);

    /// <inheritdoc />
    public Task CambiarPotenciaAsync(double vatios, CancellationToken ct = default) => AplicarAsync(() => _potencia = Math.Clamp(vatios, 0, 100), ct);

    /// <inheritdoc />
    public Task CambiarPttAsync(bool activar, CancellationToken ct = default) => AplicarAsync(() =>
    {
        if (activar)
        {
            _transmitiendo = true;
        }
        else if (_fallo != FalloRadioDemo.TransmisionAtascada)
        {
            _transmitiendo = false;
        }
    }, ct);

    /// <inheritdoc />
    public Task CambiarVfoAsync(char vfo, CancellationToken ct = default) => AplicarAsync(() => _vfo = char.ToUpperInvariant(vfo) == 'B' ? 'B' : 'A', ct);

    /// <inheritdoc />
    public Task ActivarSplitAsync(bool activar, CancellationToken ct = default) => AplicarAsync(() => _split = activar, ct);

    /// <inheritdoc />
    public Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default) => AplicarAsync(() => _frecuenciaVfoB = frecuencia, ct);

    /// <inheritdoc />
    public Task CambiarPttDtrAsync(bool activar, CancellationToken ct = default) => CambiarPttAsync(activar, ct);

    /// <inheritdoc />
    public Task CambiarPttRtsAsync(bool activar, CancellationToken ct = default) => CambiarPttAsync(activar, ct);

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        lock (_bloqueo)
        {
            _transmitiendo = false;
            _conectado = false;
            _fallo = FalloRadioDemo.Ninguno;
        }

        return ValueTask.CompletedTask;
    }

    private async Task AplicarAsync(Action cambio, CancellationToken ct)
    {
        await PrepararOrdenAsync(ct).ConfigureAwait(false);
        EstadoRig estado;
        lock (_bloqueo)
        {
            cambio();
            estado = Instantanea();
        }

        EstadoCambiado?.Invoke(this, estado);
    }

    private async Task PrepararOrdenAsync(CancellationToken ct)
    {
        FalloRadioDemo fallo;
        lock (_bloqueo)
        {
            if (!_conectado)
            {
                throw new InvalidOperationException("La radio simulada no esta conectada.");
            }

            fallo = _fallo;
        }

        if (fallo == FalloRadioDemo.Desconexion)
        {
            throw new InvalidOperationException("Fallo simulado: la radio se ha desconectado.");
        }

        if (fallo == FalloRadioDemo.RetardoControl)
        {
            await Task.Delay(RetardoDeFallo, _reloj, ct).ConfigureAwait(false);
        }
    }

    private void Notificar()
    {
        EstadoRig estado;
        lock (_bloqueo)
        {
            estado = Instantanea();
        }

        EstadoCambiado?.Invoke(this, estado);
    }

    private EstadoRig Instantanea() => new()
    {
        Frecuencia = _frecuencia,
        Modo = _modo,
        SubModo = _subModo,
        PotenciaVatios = _potencia,
        Transmitiendo = _transmitiendo,
        AnchoDeBandaHz = 2400,
        VfoActivo = _vfo,
        SplitActivo = _split,
        FrecuenciaVfoB = _frecuenciaVfoB
    };
}

/// <summary>
/// Decorador que anade a la radio simulada (o al modelo Dummy de Hamlib, que no simula medidores) S-metro, ROE, ALC y potencia plausibles
/// segun el escenario. El S-metro sigue a la senal mas fuerte de la banda; la ROE, ALC y potencia solo aparecen al transmitir.
/// </summary>
public sealed class DecoradorMedidoresDemo : IControlRig
{
    private readonly IControlRig _interno;
    private readonly Func<int> _snrMaximoDb;
    private volatile PerfilMedidoresDemo _perfil;
    private volatile bool _roeElevada;

    /// <summary>Crea el decorador.</summary>
    /// <param name="interno">Radio a decorar.</param>
    /// <param name="perfil">Perfil de medidores del escenario.</param>
    /// <param name="snrMaximoDb">Funcion que da la SNR de la senal mas fuerte actual (para el S-metro).</param>
    public DecoradorMedidoresDemo(IControlRig interno, PerfilMedidoresDemo perfil, Func<int> snrMaximoDb)
    {
        _interno = interno ?? throw new ArgumentNullException(nameof(interno));
        _perfil = perfil ?? throw new ArgumentNullException(nameof(perfil));
        _snrMaximoDb = snrMaximoDb ?? throw new ArgumentNullException(nameof(snrMaximoDb));
        _interno.EstadoCambiado += (_, estado) => EstadoCambiado?.Invoke(this, Decorar(estado));
    }

    /// <summary>True para que el escenario muestre la ROE de fallo (prueba de la proteccion).</summary>
    public bool RoeElevada
    {
        get => _roeElevada;
        set => _roeElevada = value;
    }

    /// <inheritdoc />
    public event EventHandler<EstadoRig>? EstadoCambiado;

    /// <inheritdoc />
    public bool EstaConectado => _interno.EstaConectado;

    /// <inheritdoc />
    public string? ModeloRadio => _interno.ModeloRadio;

    /// <summary>Calcula el nivel de S (0 a 9) a partir de la SNR de la senal mas fuerte.</summary>
    /// <param name="snrDb">SNR en dB (WSJT-X, referida a 2500 Hz).</param>
    /// <returns>Nivel de S entre 0 y 9.</returns>
    public static int NivelS(int snrDb) => Math.Clamp((snrDb + 30) / 4, 0, 9);

    /// <summary>Aplica los medidores plausibles a un estado.</summary>
    /// <param name="estado">Estado de la radio sin medidores.</param>
    /// <returns>Estado con S-metro, ROE, ALC y potencia.</returns>
    public EstadoRig Decorar(EstadoRig estado)
    {
        PerfilMedidoresDemo perfil = _perfil;
        double potenciaSalida = estado.Transmitiendo ? Math.Round(estado.PotenciaVatios * perfil.EficienciaPotencia, 1) : 0;
        double roe = estado.Transmitiendo ? (_roeElevada ? perfil.RoeFallo : perfil.RoeBase) : 0;
        double alc = estado.Transmitiendo ? Math.Round(Math.Clamp(estado.PotenciaVatios / 100.0 * 60.0, 5, 70), 1) : 0;
        return new EstadoRig
        {
            Frecuencia = estado.Frecuencia,
            Modo = estado.Modo,
            SubModo = estado.SubModo,
            NivelSenal = estado.Transmitiendo ? 0 : NivelS(_snrMaximoDb()),
            PotenciaVatios = estado.Transmitiendo ? potenciaSalida : estado.PotenciaVatios,
            Transmitiendo = estado.Transmitiendo,
            AnchoDeBandaHz = estado.AnchoDeBandaHz,
            VfoActivo = estado.VfoActivo,
            SplitActivo = estado.SplitActivo,
            FrecuenciaVfoB = estado.FrecuenciaVfoB,
            Swr = roe,
            Alc = alc
        };
    }

    /// <inheritdoc />
    public Task ConectarAsync(string host = "localhost", int puerto = 4532, CancellationToken ct = default) => _interno.ConectarAsync(host, puerto, ct);

    /// <inheritdoc />
    public Task DesconectarAsync(CancellationToken ct = default) => _interno.DesconectarAsync(ct);

    /// <inheritdoc />
    public async Task<EstadoRig> ObtenerEstadoAsync(CancellationToken ct = default) => Decorar(await _interno.ObtenerEstadoAsync(ct).ConfigureAwait(false));

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default) => _interno.CambiarFrecuenciaAsync(frecuencia, ct);

    /// <inheritdoc />
    public Task CambiarModoAsync(ModoOperacion modo, SubModoOperacion? subModo = null, CancellationToken ct = default) => _interno.CambiarModoAsync(modo, subModo, ct);

    /// <inheritdoc />
    public Task CambiarPotenciaAsync(double vatios, CancellationToken ct = default) => _interno.CambiarPotenciaAsync(vatios, ct);

    /// <inheritdoc />
    public Task CambiarPttAsync(bool activar, CancellationToken ct = default) => _interno.CambiarPttAsync(activar, ct);

    /// <inheritdoc />
    public Task CambiarVfoAsync(char vfo, CancellationToken ct = default) => _interno.CambiarVfoAsync(vfo, ct);

    /// <inheritdoc />
    public Task ActivarSplitAsync(bool activar, CancellationToken ct = default) => _interno.ActivarSplitAsync(activar, ct);

    /// <inheritdoc />
    public Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default) => _interno.CambiarFrecuenciaVfoBAsync(frecuencia, ct);

    /// <inheritdoc />
    public Task CambiarPttDtrAsync(bool activar, CancellationToken ct = default) => _interno.CambiarPttDtrAsync(activar, ct);

    /// <inheritdoc />
    public Task CambiarPttRtsAsync(bool activar, CancellationToken ct = default) => _interno.CambiarPttRtsAsync(activar, ct);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _interno.DisposeAsync();
}
