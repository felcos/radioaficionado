using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Nativo.Rig.Ptt;

/// <summary>
/// PTT por orden a la radio (<c>T 1</c> de Hamlib u orden CAT del respaldo). No tiene hardware propio.
/// </summary>
public sealed class ControladorPttOrdenRadio : IControladorPtt
{
    private readonly IControlRig _control;
    private bool _activo;

    /// <summary>Crea el controlador.</summary>
    /// <param name="control">Control del radio por debajo.</param>
    public ControladorPttOrdenRadio(IControlRig control)
    {
        _control = control ?? throw new ArgumentNullException(nameof(control));
    }

    /// <inheritdoc />
    public event EventHandler<string>? DispositivoDesconectado
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public CapacidadesControladorPtt Capacidades => new(MetodoPttPerfil.Cat, PuedeLeerEstado: true, EsLocal: false, "CAT");

    /// <inheritdoc />
    public bool EstaActivo => Volatile.Read(ref _activo);

    /// <inheritdoc />
    public Task PonerEnReposoAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public async Task ActivarAsync(CancellationToken ct = default)
    {
        await _control.CambiarPttAsync(true, ct).ConfigureAwait(false);
        Volatile.Write(ref _activo, true);
    }

    /// <inheritdoc />
    public async Task LiberarAsync(CancellationToken ct = default)
    {
        await _control.CambiarPttAsync(false, ct).ConfigureAwait(false);
        Volatile.Write(ref _activo, false);
    }

    /// <inheritdoc />
    public async Task<bool?> LeerActivoAsync(CancellationToken ct = default)
    {
        EstadoRig estado = await _control.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        return estado.Transmitiendo;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// PTT por una linea del puerto serie (DTR o RTS).
/// </summary>
/// <remarks>
/// <para>Un unico responsable por perfil: con el motor Hamlib la linea la maneja <c>rigctld</c> (se lanza con <c>-P DTR|RTS</c> y el
/// puerto de PTT) y basta la orden <c>T</c>; con el respaldo nativo la maneja el propio cliente (<c>DtrEnable</c>/<c>RtsEnable</c>).
/// Nunca se abre el mismo puerto por las dos vias.</para>
/// <para>La polaridad invertida solo es posible con el respaldo nativo: Hamlib no la admite y el validador del perfil lo rechaza.</para>
/// </remarks>
public sealed class ControladorPttLineaSerie : IControladorPtt
{
    private readonly IControlRig _control;
    private readonly bool _esDtr;
    private readonly bool _lineaPorMotor;
    private readonly bool _invertida;
    private bool _activo;

    /// <summary>Crea el controlador.</summary>
    /// <param name="control">Control del radio por debajo.</param>
    /// <param name="esDtr">True para DTR, false para RTS.</param>
    /// <param name="lineaPorMotor">True si la linea la maneja el motor Hamlib (basta la orden de PTT).</param>
    /// <param name="invertida">True para polaridad invertida (solo respaldo nativo).</param>
    public ControladorPttLineaSerie(IControlRig control, bool esDtr, bool lineaPorMotor, bool invertida = false)
    {
        _control = control ?? throw new ArgumentNullException(nameof(control));
        if (lineaPorMotor && invertida)
        {
            throw new NotSupportedException("El motor Hamlib no admite la polaridad invertida en las lineas DTR y RTS.");
        }

        _esDtr = esDtr;
        _lineaPorMotor = lineaPorMotor;
        _invertida = invertida;
    }

    /// <inheritdoc />
    public event EventHandler<string>? DispositivoDesconectado
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public CapacidadesControladorPtt Capacidades =>
        new(_esDtr ? MetodoPttPerfil.Dtr : MetodoPttPerfil.Rts, PuedeLeerEstado: _lineaPorMotor, EsLocal: false, _esDtr ? "DTR" : "RTS");

    /// <inheritdoc />
    public bool EstaActivo => Volatile.Read(ref _activo);

    /// <inheritdoc />
    public async Task PonerEnReposoAsync(CancellationToken ct = default)
    {
        if (!_lineaPorMotor)
        {
            await FijarLineaAsync(nivelAlto: _invertida, ct).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task ActivarAsync(CancellationToken ct = default)
    {
        if (_lineaPorMotor)
        {
            await _control.CambiarPttAsync(true, ct).ConfigureAwait(false);
        }
        else
        {
            await FijarLineaAsync(nivelAlto: !_invertida, ct).ConfigureAwait(false);
        }

        Volatile.Write(ref _activo, true);
    }

    /// <inheritdoc />
    public async Task LiberarAsync(CancellationToken ct = default)
    {
        if (_lineaPorMotor)
        {
            await _control.CambiarPttAsync(false, ct).ConfigureAwait(false);
        }
        else
        {
            await FijarLineaAsync(nivelAlto: _invertida, ct).ConfigureAwait(false);
        }

        Volatile.Write(ref _activo, false);
    }

    /// <inheritdoc />
    public async Task<bool?> LeerActivoAsync(CancellationToken ct = default)
    {
        if (!_lineaPorMotor)
        {
            return null;
        }

        EstadoRig estado = await _control.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        return estado.Transmitiendo;
    }

    private Task FijarLineaAsync(bool nivelAlto, CancellationToken ct)
        => _esDtr ? _control.CambiarPttDtrAsync(nivelAlto, ct) : _control.CambiarPttRtsAsync(nivelAlto, ct);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// VOX: la aplicacion no activa ninguna linea; el radio transmite al recibir audio. Depende del ajuste de VOX de la radio.
/// </summary>
public sealed class ControladorPttVox : IControladorPtt
{
    /// <inheritdoc />
    public event EventHandler<string>? DispositivoDesconectado
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public CapacidadesControladorPtt Capacidades => new(MetodoPttPerfil.Vox, PuedeLeerEstado: false, EsLocal: false, "VOX");

    /// <inheritdoc />
    public bool EstaActivo => false;

    /// <inheritdoc />
    public Task PonerEnReposoAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ActivarAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task LiberarAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<bool?> LeerActivoAsync(CancellationToken ct = default) => Task.FromResult<bool?>(null);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
