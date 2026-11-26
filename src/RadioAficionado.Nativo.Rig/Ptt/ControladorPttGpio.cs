using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Ptt;

/// <summary>
/// PTT por un pin de la placa (Raspberry Pi y similares, solo Linux), con el chip y la linea del perfil.
/// </summary>
/// <remarks>
/// <para>La linea se abre como salida ya en su nivel de reposo (con la polaridad aplicada), de modo que abrirla nunca dispara el PTT.
/// Mientras el perfil esta activo la linea permanece abierta como salida; al cerrar se deja en reposo antes de soltarla.</para>
/// <para>La amplitud (3,3 V, corriente maxima de pocos mA) exige transistor u optoacoplador entre el pin y la radio: ver la guia de montaje.</para>
/// </remarks>
public sealed class ControladorPttGpio : IControladorPtt
{
    private readonly IProveedorGpio _proveedor;
    private readonly string _chip;
    private readonly int _linea;
    private readonly bool _invertida;
    private readonly ILogger? _logger;
    private readonly SemaphoreSlim _candado = new(1, 1);

    private IPuertoGpio? _puerto;
    private bool _activo;
    private bool _liberado;

    /// <inheritdoc />
    public event EventHandler<string>? DispositivoDesconectado
    {
        add { }
        remove { }
    }

    /// <summary>
    /// Crea el controlador (sin abrir todavia la linea).
    /// </summary>
    /// <param name="proveedor">Acceso a los pines.</param>
    /// <param name="configuracion">Ajustes del perfil (chip, linea y polaridad).</param>
    /// <param name="logger">Registro (opcional).</param>
    public ControladorPttGpio(IProveedorGpio proveedor, ConfiguracionPtt configuracion, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        _proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
        _chip = string.IsNullOrWhiteSpace(configuracion.ChipGpio) ? "gpiochip0" : configuracion.ChipGpio;
        _linea = configuracion.LineaGpio;
        _invertida = configuracion.PolaridadInvertida;
        _logger = logger;
    }

    /// <inheritdoc />
    public CapacidadesControladorPtt Capacidades => new(MetodoPttPerfil.PinGpio, PuedeLeerEstado: true, EsLocal: true, $"{_chip}:{_linea}");

    /// <inheritdoc />
    public bool EstaActivo => Volatile.Read(ref _activo);

    /// <inheritdoc />
    public async Task PonerEnReposoAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            IPuertoGpio puerto = Asegurar();
            puerto.Nivel = _invertida;
            Volatile.Write(ref _activo, false);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task ActivarAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            IPuertoGpio puerto = Asegurar();
            puerto.Nivel = !_invertida;
            Volatile.Write(ref _activo, true);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task LiberarAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            IPuertoGpio puerto = Asegurar();
            puerto.Nivel = _invertida;
            Volatile.Write(ref _activo, false);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool?> LeerActivoAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return Asegurar().Nivel == !_invertida;
        }
        finally
        {
            _candado.Release();
        }
    }

    private IPuertoGpio Asegurar()
    {
        if (_puerto is not null)
        {
            return _puerto;
        }

        string? motivo = _proveedor.MotivoNoDisponible;
        if (motivo is not null)
        {
            throw new PlatformNotSupportedException($"PTT por pin no disponible: {motivo}.");
        }

        _puerto = _proveedor.Abrir(_chip, _linea, nivelInicial: _invertida);
        return _puerto;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (_liberado)
        {
            return ValueTask.CompletedTask;
        }

        _liberado = true;
        try
        {
            if (_puerto is not null)
            {
                _puerto.Nivel = _invertida;
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo dejar el pin de PTT en reposo al cerrar.");
        }

        _puerto?.Dispose();
        _puerto = null;
        Volatile.Write(ref _activo, false);
        return ValueTask.CompletedTask;
    }
}
