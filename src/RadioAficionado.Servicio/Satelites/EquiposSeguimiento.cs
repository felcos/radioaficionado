using System.Net.Sockets;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Nativo.Rotador;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Satelites;

/// <summary>
/// Conexion del rotor para el seguimiento: gestiona el proceso <c>rotctld</c> (solo en loopback) y el cliente TCP, y degrada de forma
/// elegante si falta el ejecutable (el rotor es opcional).
/// </summary>
public interface IConexionRotor
{
    /// <summary>Estado del rotor para el panel.</summary>
    EstadoEquipoSeguimiento Estado { get; }

    /// <summary>Control del rotor conectado, o null.</summary>
    IControlRotadorExtendido? Control { get; }

    /// <summary>Arranca el motor si hace falta y se conecta.</summary>
    /// <param name="perfil">Perfil del rotor.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado con codigo de mensaje.</returns>
    Task<ResultadoMotorRotor> ConectarAsync(PerfilRotor perfil, CancellationToken ct = default);

    /// <summary>Cierra la conexion y el motor gestionado.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    Task DesconectarAsync(CancellationToken ct = default);
}

/// <summary>Perfil del radio activo y aviso de cambio (para pausar el seguimiento si el usuario cambia de perfil).</summary>
public interface IContextoRadio
{
    /// <summary>Identificador del perfil activo, o null.</summary>
    Guid? PerfilActivo { get; }

    /// <summary>El radio esta conectado.</summary>
    bool Conectado { get; }

    /// <summary>Se produce cuando cambia el perfil activo o la conexion.</summary>
    event EventHandler? Cambiado;
}

/// <summary>Adaptador de <see cref="ServicioConexionRig"/> a <see cref="IContextoRadio"/>.</summary>
public sealed class ContextoRadioServicio : IContextoRadio
{
    private readonly ServicioConexionRig _conexion;
    private Guid? _ultimo;

    /// <summary>Crea el adaptador.</summary>
    /// <param name="conexion">Duena del hardware del radio.</param>
    public ContextoRadioServicio(ServicioConexionRig conexion)
    {
        _conexion = conexion ?? throw new ArgumentNullException(nameof(conexion));
        _ultimo = conexion.PerfilActivo?.Id;
        _conexion.ConexionCambiada += AlCambiar;
    }

    /// <inheritdoc />
    public Guid? PerfilActivo => _conexion.PerfilActivo?.Id;

    /// <inheritdoc />
    public bool Conectado => _conexion.Conectado;

    /// <inheritdoc />
    public event EventHandler? Cambiado;

    private void AlCambiar(object? remitente, CambioConexionRig cambio)
    {
        Guid? actual = _conexion.PerfilActivo?.Id;
        if (actual != _ultimo)
        {
            _ultimo = actual;
            Cambiado?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>Conexion real del rotor mediante <c>rotctld</c>.</summary>
public sealed class ConexionRotorRotctld : IConexionRotor, IAsyncDisposable
{
    private readonly GestorProcesoRotctld _gestor;
    private readonly ILogger<ConexionRotorRotctld>? _logger;
    private ClienteRotctld? _cliente;

    /// <summary>Crea la conexion.</summary>
    /// <param name="gestor">Gestor del proceso <c>rotctld</c>.</param>
    /// <param name="logger">Registro opcional.</param>
    public ConexionRotorRotctld(GestorProcesoRotctld gestor, ILogger<ConexionRotorRotctld>? logger = null)
    {
        _gestor = gestor ?? throw new ArgumentNullException(nameof(gestor));
        _logger = logger;
    }

    /// <inheritdoc />
    public EstadoEquipoSeguimiento Estado { get; private set; } = EstadoEquipoSeguimiento.NoUsado;

    /// <inheritdoc />
    public IControlRotadorExtendido? Control => _cliente is { EstaConectado: true } ? _cliente : null;

    /// <inheritdoc />
    public async Task<ResultadoMotorRotor> ConectarAsync(PerfilRotor perfil, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        if (_cliente is { EstaConectado: true })
        {
            return new ResultadoMotorRotor(EstadoMotorRotor.Activo, "ya_conectado");
        }

        if (perfil.ModeloHamlib > 0)
        {
            ResultadoMotorRotor motor = await _gestor.IniciarAsync(perfil, ct).ConfigureAwait(false);
            if (!motor.Activo)
            {
                Estado = motor.Estado == EstadoMotorRotor.NoDisponible ? EstadoEquipoSeguimiento.NoDisponible : EstadoEquipoSeguimiento.Fallo;
                return motor;
            }
        }

        try
        {
            ClienteRotctld cliente = new();
            await cliente.ConectarAsync(ConstructorArgumentosRotctld.DireccionEscucha, perfil.PuertoTcp, ct).ConfigureAwait(false);
            _cliente = cliente;
            Estado = EstadoEquipoSeguimiento.Correcto;
            return new ResultadoMotorRotor(EstadoMotorRotor.Activo, "ok");
        }
        catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException or TimeoutException)
        {
            _logger?.LogWarning(ex, "No se pudo conectar con rotctld en 127.0.0.1:{Puerto}.", perfil.PuertoTcp);
            Estado = EstadoEquipoSeguimiento.Fallo;
            return new ResultadoMotorRotor(EstadoMotorRotor.Fallo, "sin_conexion_rotctld", perfil.PuertoTcp.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <inheritdoc />
    public async Task DesconectarAsync(CancellationToken ct = default)
    {
        if (_cliente is not null)
        {
            try
            {
                await _cliente.DesconectarAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException)
            {
                _logger?.LogDebug(ex, "Error al desconectar el rotor.");
            }

            _cliente = null;
        }

        await _gestor.DetenerAsync(ct).ConfigureAwait(false);
        Estado = EstadoEquipoSeguimiento.NoUsado;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await DesconectarAsync().ConfigureAwait(false);
    }
}

/// <summary>Rotor simulado en memoria (modo simulacion): se mueve al instante y no toca ningun equipo real.</summary>
public sealed class RotorSimulado : IControlRotadorExtendido
{
    private ObjetivoRotor _posicion = new(0.0, 0.0);

    /// <summary>Numero de ordenes de movimiento recibidas.</summary>
    public int Movimientos { get; private set; }

    /// <summary>Numero de paradas recibidas.</summary>
    public int Paradas { get; private set; }

    /// <inheritdoc />
    public bool EstaConectado => true;

    /// <inheritdoc />
    public bool SoportaElevacion => true;

    /// <inheritdoc />
    public event EventHandler<PosicionRotador>? PosicionCambiada
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public Task ConectarAsync(string host = "localhost", int puerto = 4533, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task DesconectarAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<PosicionRotador> ObtenerPosicionAsync(CancellationToken ct = default)
    {
        return Task.FromResult(new PosicionRotador(((_posicion.Azimut % 360.0) + 360.0) % 360.0, Math.Clamp(_posicion.Elevacion, 0.0, 90.0)));
    }

    /// <inheritdoc />
    public Task MoverAsync(PosicionRotador posicion, CancellationToken ct = default)
    {
        _posicion = new ObjetivoRotor(posicion.Azimut, posicion.Elevacion);
        Movimientos++;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DetenerAsync(CancellationToken ct = default)
    {
        Paradas++;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task EstacionarAsync(CancellationToken ct = default)
    {
        _posicion = new ObjetivoRotor(0.0, 0.0);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task MoverAObjetivoAsync(ObjetivoRotor objetivo, CancellationToken ct = default)
    {
        _posicion = objetivo;
        Movimientos++;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<ObjetivoRotor> ObtenerObjetivoActualAsync(CancellationToken ct = default) => Task.FromResult(_posicion);

    /// <inheritdoc />
    public Task<bool> DetenerConfirmadoAsync(CancellationToken ct = default)
    {
        Paradas++;
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Radio simulado en memoria (modo simulacion): guarda frecuencias y modos sin tocar ningun equipo real.</summary>
public sealed class RadioSimulado : IControlRig
{
    private Frecuencia _a = Frecuencia.DesdeMHz(145.800);
    private Frecuencia? _b;
    private ModoOperacion _modo = ModoOperacion.FM;
    private SubModoOperacion? _subModo;
    private char _vfo = 'A';
    private bool _split;

    /// <summary>Numero de cambios de frecuencia recibidos.</summary>
    public int OrdenesFrecuencia { get; private set; }

    /// <inheritdoc />
    public bool EstaConectado => true;

    /// <inheritdoc />
    public string? ModeloRadio => "Simulado";

    /// <inheritdoc />
    public event EventHandler<EstadoRig>? EstadoCambiado
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public Task ConectarAsync(string host = "localhost", int puerto = 4532, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task DesconectarAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<EstadoRig> ObtenerEstadoAsync(CancellationToken ct = default)
    {
        return Task.FromResult(new EstadoRig
        {
            Frecuencia = _a,
            Modo = _modo,
            SubModo = _subModo,
            VfoActivo = _vfo,
            SplitActivo = _split,
            FrecuenciaVfoB = _b
        });
    }

    /// <inheritdoc />
    public Task CambiarFrecuenciaAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        _a = frecuencia;
        OrdenesFrecuencia++;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarModoAsync(ModoOperacion modo, SubModoOperacion? subModo = null, CancellationToken ct = default)
    {
        _modo = modo;
        _subModo = subModo;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarPotenciaAsync(double vatios, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CambiarPttAsync(bool activar, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CambiarVfoAsync(char vfo, CancellationToken ct = default)
    {
        _vfo = vfo;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ActivarSplitAsync(bool activar, CancellationToken ct = default)
    {
        _split = activar;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarFrecuenciaVfoBAsync(Frecuencia frecuencia, CancellationToken ct = default)
    {
        _b = frecuencia;
        OrdenesFrecuencia++;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CambiarPttDtrAsync(bool activar, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CambiarPttRtsAsync(bool activar, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
