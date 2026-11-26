using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Nativo.Rig.Ptt;

/// <summary>
/// PTT por la salida digital (GPIO) de una tarjeta de sonido USB con chip de la familia CM108, mediante informes HID.
/// </summary>
/// <remarks>
/// <para>El dispositivo se abre al poner la salida en reposo y se mantiene abierto mientras el perfil esta activo (asi otra aplicacion
/// que lo quiera recibe "ocupado" y no se pelean). Con la polaridad invertida el reposo es el nivel alto.</para>
/// <para>Mientras el PTT esta activo se vigila cada 500 ms que el dispositivo siga conectado; si desaparece, se da el PTT por liberado
/// y se dispara <see cref="DispositivoDesconectado"/>. Liberar con el dispositivo ausente no lanza (no puede transmitir sin la tarjeta).</para>
/// </remarks>
public sealed class ControladorPttCm108 : IControladorPtt
{
    private static readonly TimeSpan _intervaloPresencia = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan _tiempoEscritura = TimeSpan.FromSeconds(1);

    private readonly IProveedorHid _proveedor;
    private readonly string? _ruta;
    private readonly int _pin;
    private readonly bool _invertida;
    private readonly TimeProvider _reloj;
    private readonly ILogger? _logger;
    private readonly SemaphoreSlim _candado = new(1, 1);

    private IDispositivoHid? _dispositivo;
    private string _descripcion;
    private ITimer? _vigilante;
    private bool _activo;
    private bool _desconexionAvisada;
    private bool _liberado;

    /// <inheritdoc />
    public event EventHandler<string>? DispositivoDesconectado;

    /// <summary>
    /// Crea el controlador (sin abrir todavia el dispositivo).
    /// </summary>
    /// <param name="proveedor">Acceso a los dispositivos HID.</param>
    /// <param name="configuracion">Ajustes del perfil (dispositivo, pin y polaridad).</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    /// <param name="logger">Registro (opcional).</param>
    public ControladorPttCm108(IProveedorHid proveedor, ConfiguracionPtt configuracion, TimeProvider? reloj = null, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        _proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
        if (configuracion.PinTarjeta is < 1 or > ConfiguracionPtt.PinTarjetaMaximo)
        {
            throw new ArgumentOutOfRangeException(nameof(configuracion), "El pin de la tarjeta debe estar entre 1 y 8.");
        }

        _ruta = string.IsNullOrWhiteSpace(configuracion.Dispositivo) ? null : configuracion.Dispositivo;
        _pin = configuracion.PinTarjeta;
        _invertida = configuracion.PolaridadInvertida;
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
        _descripcion = _ruta ?? "CM108";
    }

    /// <inheritdoc />
    public CapacidadesControladorPtt Capacidades => new(MetodoPttPerfil.TarjetaCm108, PuedeLeerEstado: false, EsLocal: true, _descripcion);

    /// <inheritdoc />
    public bool EstaActivo => Volatile.Read(ref _activo);

    /// <inheritdoc />
    public async Task PonerEnReposoAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            IDispositivoHid dispositivo = Asegurar();
            await EscribirAsync(dispositivo, nivelAlto: _invertida, ct).ConfigureAwait(false);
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
            IDispositivoHid dispositivo = Asegurar();
            await EscribirAsync(dispositivo, nivelAlto: !_invertida, ct).ConfigureAwait(false);
            Volatile.Write(ref _activo, true);
            _desconexionAvisada = false;
            IniciarVigilancia();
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
            DetenerVigilancia();
            IDispositivoHid? dispositivo = _dispositivo;
            if (dispositivo is null)
            {
                // Nunca se abrio: se intenta abrir para dejarlo en reposo (puede haber quedado activo tras un cierre brusco).
                try
                {
                    dispositivo = Asegurar();
                }
                catch (IOException) when (!HayDispositivoCompatible())
                {
                    // Sin la tarjeta conectada no puede estar transmitiendo.
                    Volatile.Write(ref _activo, false);
                    return;
                }
            }

            if (!dispositivo.EstaPresente)
            {
                Volatile.Write(ref _activo, false);
                return;
            }

            try
            {
                await EscribirAsync(dispositivo, nivelAlto: _invertida, ct).ConfigureAwait(false);
            }
            catch (IOException) when (!dispositivo.EstaPresente)
            {
                // Desenchufada justo ahora: sin la tarjeta no hay PTT.
            }

            Volatile.Write(ref _activo, false);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <inheritdoc />
    public Task<bool?> LeerActivoAsync(CancellationToken ct = default) => Task.FromResult<bool?>(null);

    private IDispositivoHid Asegurar()
    {
        IDispositivoHid? actual = _dispositivo;
        if (actual is not null && actual.EstaPresente)
        {
            return actual;
        }

        actual?.Dispose();
        _dispositivo = null;

        string? ruta = _ruta ?? BuscarPrimeroCompatible();
        if (ruta is null)
        {
            throw new IOException("No se encontro ninguna tarjeta compatible conectada.");
        }

        IDispositivoHid abierto = _proveedor.Abrir(ruta);
        _dispositivo = abierto;
        _descripcion = ruta;
        return abierto;
    }

    private string? BuscarPrimeroCompatible()
    {
        foreach (InformacionHid hid in _proveedor.Listar())
        {
            if (InformeCm108.Reconocer(hid.IdFabricante, hid.IdProducto) is not null)
            {
                return hid.Ruta;
            }
        }

        return null;
    }

    private bool HayDispositivoCompatible()
    {
        if (_ruta is not null)
        {
            return _proveedor.Listar().Any(h => string.Equals(h.Ruta, _ruta, StringComparison.Ordinal));
        }

        return BuscarPrimeroCompatible() is not null;
    }

    private async Task EscribirAsync(IDispositivoHid dispositivo, bool nivelAlto, CancellationToken ct)
    {
        byte[] informe = InformeCm108.Construir(_pin, nivelAlto);
        if (dispositivo.LongitudInformeSalida > informe.Length)
        {
            Array.Resize(ref informe, dispositivo.LongitudInformeSalida);
        }

        try
        {
            await Task.Run(() => dispositivo.Escribir(informe), CancellationToken.None).WaitAsync(_tiempoEscritura, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new IOException("La tarjeta no respondio al escribir el PTT (1 s).");
        }
    }

    private void IniciarVigilancia()
    {
        DetenerVigilancia();
        _vigilante = _reloj.CreateTimer(_ => ComprobarPresencia(), null, _intervaloPresencia, _intervaloPresencia);
    }

    private void DetenerVigilancia()
    {
        ITimer? vigilante = _vigilante;
        _vigilante = null;
        vigilante?.Dispose();
    }

    /// <summary>Comprueba que el dispositivo sigue conectado y, si no, da el PTT por liberado y lo avisa. La llama el temporizador; las pruebas la llaman a mano.</summary>
    public void ComprobarPresencia()
    {
        IDispositivoHid? dispositivo = _dispositivo;
        if (dispositivo is null || !EstaActivo || dispositivo.EstaPresente || _desconexionAvisada)
        {
            return;
        }

        _desconexionAvisada = true;
        Volatile.Write(ref _activo, false);
        DetenerVigilancia();
        _logger?.LogWarning("La tarjeta de PTT {Dispositivo} se desconecto con el PTT activo.", _descripcion);
        try
        {
            DispositivoDesconectado?.Invoke(this, _descripcion);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Un suscriptor de DispositivoDesconectado fallo.");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_liberado)
        {
            return;
        }

        _liberado = true;
        try
        {
            if (_dispositivo is { EstaPresente: true } dispositivo)
            {
                using CancellationTokenSource corto = new(TimeSpan.FromSeconds(1));
                await _candado.WaitAsync(corto.Token).ConfigureAwait(false);
                try
                {
                    await EscribirAsync(dispositivo, nivelAlto: _invertida, corto.Token).ConfigureAwait(false);
                }
                finally
                {
                    _candado.Release();
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo dejar la tarjeta de PTT en reposo al cerrar.");
        }

        DetenerVigilancia();
        _dispositivo?.Dispose();
        _dispositivo = null;
        Volatile.Write(ref _activo, false);
    }
}
