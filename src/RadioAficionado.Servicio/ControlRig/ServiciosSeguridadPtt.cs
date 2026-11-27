using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Servicio.ControlRig;

/// <summary>
/// Estado seguro al arrancar y al parar: deja liberado el PTT de todos los perfiles con hardware propio (tarjeta o pin) ANTES de que el
/// Servicio acepte ordenes, y suelta cualquier PTT activo al cerrar.
/// </summary>
/// <remarks>
/// <para>Tras un cierre brusco una salida digital de tarjeta o de placa queda en el ultimo nivel (el proceso ya no esta para soltarla);
/// por eso se libera por cada perfil configurado. Las lineas DTR y RTS del puerto serie vuelven solas a reposo cuando el sistema cierra
/// el puerto al morir el proceso: no hace falta (ni se puede) soltarlas aqui.</para>
/// <para>Si no se consigue (permisos, fallo de escritura), el coordinador no permite transmitir hasta que el usuario lo confirme.
/// Una tarjeta desenchufada o un metodo no disponible en el sistema no se cuentan como fallo: sin el dispositivo no puede haber emision.</para>
/// <para>El Servicio arranca los servicios alojados en orden y solo despues empieza a escuchar, de modo que esto termina antes de la primera orden.</para>
/// </remarks>
public sealed class ServicioEstadoSeguroPtt : IHostedService
{
    private readonly IRepositorioPerfilesRadio _repositorio;
    private readonly IFabricaControladoresPtt? _fabrica;
    private readonly ICoordinadorPtt _coordinador;
    private readonly ILogger<ServicioEstadoSeguroPtt>? _logger;
    private readonly TimeSpan _limite;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Perfiles guardados.</param>
    /// <param name="fabrica">Fabrica de controladores de hardware propio (null: nada que liberar).</param>
    /// <param name="coordinador">Coordinador de PTT.</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="limite">Tiempo maximo para todo el proceso (3 s por defecto).</param>
    public ServicioEstadoSeguroPtt(
        IRepositorioPerfilesRadio repositorio,
        IFabricaControladoresPtt? fabrica,
        ICoordinadorPtt coordinador,
        ILogger<ServicioEstadoSeguroPtt>? logger = null,
        TimeSpan? limite = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _fabrica = fabrica;
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _logger = logger;
        _limite = limite ?? TimeSpan.FromSeconds(3);
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await LiberarAlArrancarAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Libera el PTT por cada perfil con hardware propio y anota el resultado en el coordinador. Nunca lanza.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si todo quedo liberado.</returns>
    public async Task<bool> LiberarAlArrancarAsync(CancellationToken ct = default)
    {
        List<string> fallos = new();
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(_limite);

            IReadOnlyList<PerfilRadio> perfiles = await _repositorio.ListarAsync(limite.Token).ConfigureAwait(false);
            HashSet<string> vistos = new(StringComparer.Ordinal);
            foreach (PerfilRadio perfil in perfiles.Where(p => p.MetodoPtt is MetodoPttPerfil.TarjetaCm108 or MetodoPttPerfil.PinGpio))
            {
                ConfiguracionPtt ptt = perfil.Ptt ?? ConfiguracionPtt.PorDefecto;
                string clave = perfil.MetodoPtt == MetodoPttPerfil.TarjetaCm108
                    ? $"cm108|{ptt.Dispositivo}|{ptt.PinTarjeta}|{ptt.PolaridadInvertida}"
                    : $"gpio|{ptt.ChipGpio}|{ptt.LineaGpio}|{ptt.PolaridadInvertida}";
                if (!vistos.Add(clave))
                {
                    continue;
                }

                string? fallo = await LiberarPerfilAsync(perfil, limite.Token).ConfigureAwait(false);
                if (fallo is not null)
                {
                    fallos.Add($"{perfil.Nombre}: {fallo}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            fallos.Add("timeout");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error al liberar el PTT al arrancar.");
            fallos.Add(ex.Message);
        }

        bool correcto = fallos.Count == 0;
        _coordinador.RegistrarArranque(correcto, string.Join("; ", fallos));
        return correcto;
    }

    private async Task<string?> LiberarPerfilAsync(PerfilRadio perfil, CancellationToken ct)
    {
        IControladorPtt? controlador = _fabrica?.CrearHardwarePropio(perfil);
        if (controlador is null)
        {
            return null;
        }

        try
        {
            await controlador.LiberarAsync(ct).ConfigureAwait(false);
            return null;
        }
        catch (PlatformNotSupportedException)
        {
            // Metodo no disponible en este sistema: no puede haber nada transmitiendo por el.
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogError(ex, "No se pudo liberar el PTT del perfil {Perfil} al arrancar.", perfil.Nombre);
            return ex.Message;
        }
        finally
        {
            try
            {
                await controlador.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "No se pudo cerrar el controlador de PTT tras liberar al arrancar.");
            }
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limite.CancelAfter(TimeSpan.FromSeconds(3));
            await _coordinador.LiberarTodoAsync(MotivoLiberacionPtt.CierreAplicacion, limite.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo liberar el PTT al parar el Servicio.");
        }
    }
}

/// <summary>
/// Fuente de eventos de energia del sistema (abstraccion para probar la suspension sin suspender el equipo).
/// </summary>
public interface IFuenteEventosEnergia
{
    /// <summary>Se dispara justo antes de que el sistema entre en suspension o hibernacion.</summary>
    event Action? Suspendiendo;
}

/// <summary>
/// Fuente real: en Windows usa <c>SystemEvents.PowerModeChanged</c>; en otros sistemas no hay evento previo y solo actua la red de seguridad
/// de <see cref="VigilanteEnergiaPtt"/> (deteccion de salto de reloj al reanudar).
/// </summary>
public sealed class FuenteEventosEnergiaSistema : IFuenteEventosEnergia, IDisposable
{
    private bool _suscrito;

    /// <inheritdoc />
    public event Action? Suspendiendo;

    /// <summary>Se suscribe al evento del sistema si existe.</summary>
    public void Iniciar()
    {
        if (OperatingSystem.IsWindows() && !_suscrito)
        {
            Microsoft.Win32.SystemEvents.PowerModeChanged += AlCambiarElModoDeEnergia;
            _suscrito = true;
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void AlCambiarElModoDeEnergia(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Suspend)
        {
            Suspendiendo?.Invoke();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_suscrito && OperatingSystem.IsWindows())
        {
            Microsoft.Win32.SystemEvents.PowerModeChanged -= AlCambiarElModoDeEnergia;
            _suscrito = false;
        }
    }
}

/// <summary>
/// Libera el PTT cuando el sistema se suspende: por el evento previo (Windows) y, como red de seguridad para todos los sistemas, al
/// detectar un salto de reloj mayor que el normal al reanudar (el equipo estuvo dormido).
/// </summary>
public sealed class VigilanteEnergiaPtt : IHostedService, IDisposable
{
    private static readonly TimeSpan _intervalo = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _saltoSospechoso = TimeSpan.FromSeconds(8);

    private readonly ICoordinadorPtt _coordinador;
    private readonly IFuenteEventosEnergia? _fuente;
    private readonly TimeProvider _reloj;
    private readonly ILogger<VigilanteEnergiaPtt>? _logger;
    private DateTimeOffset _ultimaComprobacion;
    private ITimer? _temporizador;

    /// <summary>Crea el vigilante.</summary>
    /// <param name="coordinador">Coordinador de PTT.</param>
    /// <param name="fuente">Fuente de eventos de energia (opcional).</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    /// <param name="logger">Registro (opcional).</param>
    public VigilanteEnergiaPtt(ICoordinadorPtt coordinador, IFuenteEventosEnergia? fuente = null, TimeProvider? reloj = null, ILogger<VigilanteEnergiaPtt>? logger = null)
    {
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _fuente = fuente;
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
        _ultimaComprobacion = _reloj.GetUtcNow();
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_fuente is FuenteEventosEnergiaSistema real)
        {
            real.Iniciar();
        }

        if (_fuente is not null)
        {
            _fuente.Suspendiendo += AlSuspender;
        }

        _ultimaComprobacion = _reloj.GetUtcNow();
        _temporizador = _reloj.CreateTimer(_ => _ = ComprobarSaltoDeRelojAsync(), null, _intervalo, _intervalo);
        return Task.CompletedTask;
    }

    private void AlSuspender()
    {
        try
        {
            // El sistema espera un instante a los manejadores: se suelta de forma sincrona.
            // Wait inevitable: el evento del sistema es sincrono y el SO solo espera a sus manejadores un instante. Se lanza en el
            // pool (sin contexto de sincronizacion) y el tope de 2 s acota el bloqueo. Ver DEUDA.md.
            Task.Run(AlSuspenderAsync).Wait(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo liberar el PTT antes de suspender.");
        }
    }

    /// <summary>Libera el PTT por suspension del sistema.</summary>
    /// <returns>Tarea.</returns>
    public Task AlSuspenderAsync() => _coordinador.LiberarTodoAsync(MotivoLiberacionPtt.Suspension);

    /// <summary>
    /// Compara la hora con la de la comprobacion anterior: si paso mucho mas que el intervalo, el equipo estuvo dormido y se libera el PTT.
    /// </summary>
    /// <returns>True si se libero por suspension.</returns>
    public async Task<bool> ComprobarSaltoDeRelojAsync()
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        TimeSpan transcurrido = ahora - _ultimaComprobacion;
        _ultimaComprobacion = ahora;
        if (transcurrido < _saltoSospechoso)
        {
            return false;
        }

        _logger?.LogWarning("Salto de reloj de {Segundos:F0} s: el equipo estuvo suspendido; se libera el PTT.", transcurrido.TotalSeconds);
        try
        {
            await AlSuspenderAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "No se pudo liberar el PTT tras la suspension.");
        }

        return true;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _temporizador?.Dispose();
        _temporizador = null;
        if (_fuente is not null)
        {
            _fuente.Suspendiendo -= AlSuspender;
        }

        (_fuente as IDisposable)?.Dispose();
    }
}

/// <summary>
/// Un aviso del coordinador con numero de orden, para que la pantalla lo consulte por sondeo sin perder ninguno.
/// </summary>
/// <param name="Numero">Numero correlativo.</param>
/// <param name="Hora">Hora (UTC).</param>
/// <param name="Aviso">Aviso.</param>
public sealed record AvisoPttNumerado(long Numero, DateTimeOffset Hora, AvisoPtt Aviso);

/// <summary>
/// Guarda en memoria los ultimos avisos del coordinador (limite proximo, dispositivo desconectado, PTT pegado, arranque, bloqueo).
/// </summary>
public sealed class BufferAvisosPtt : IDisposable
{
    private const int Capacidad = 50;

    private readonly ICoordinadorPtt _coordinador;
    private readonly TimeProvider _reloj;
    private readonly ConcurrentQueue<AvisoPttNumerado> _avisos = new();
    private long _contador;

    /// <summary>Crea el buffer y se suscribe al coordinador.</summary>
    /// <param name="coordinador">Coordinador.</param>
    /// <param name="reloj">Reloj (por defecto el del sistema).</param>
    public BufferAvisosPtt(ICoordinadorPtt coordinador, TimeProvider? reloj = null)
    {
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _reloj = reloj ?? TimeProvider.System;
        _coordinador.AvisoEmitido += AlRecibirAviso;
    }

    /// <summary>Numero del ultimo aviso (0 si no hay).</summary>
    public long Ultimo => Interlocked.Read(ref _contador);

    /// <summary>Devuelve los avisos posteriores a un numero.</summary>
    /// <param name="desde">Ultimo numero que la pantalla ya conoce.</param>
    /// <returns>Avisos nuevos, del mas antiguo al mas reciente.</returns>
    public IReadOnlyList<AvisoPttNumerado> Desde(long desde) => _avisos.Where(a => a.Numero > desde).OrderBy(a => a.Numero).ToList();

    private void AlRecibirAviso(object? remitente, AvisoPtt aviso)
    {
        long numero = Interlocked.Increment(ref _contador);
        _avisos.Enqueue(new AvisoPttNumerado(numero, _reloj.GetUtcNow(), aviso));
        while (_avisos.Count > Capacidad && _avisos.TryDequeue(out _))
        {
        }
    }

    /// <inheritdoc />
    public void Dispose() => _coordinador.AvisoEmitido -= AlRecibirAviso;
}

/// <summary>
/// Fuerza la creacion temprana de <see cref="BufferAvisosPtt"/> para que recoja los avisos desde el arranque (por ejemplo, el fallo de la
/// liberacion de seguridad).
/// </summary>
public sealed class ActivadorBufferAvisosPtt : IHostedService
{
    /// <summary>Crea el activador.</summary>
    /// <param name="buffer">Buffer de avisos (su construccion ya lo suscribe al coordinador).</param>
    public ActivadorBufferAvisosPtt(BufferAvisosPtt buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Corta el audio de transmision cuando el coordinador libera el PTT por su cuenta (limite de tiempo, bloqueo, suspension, desconexion del
/// dispositivo...) en lugar de a peticion del titular: sin PTT no debe seguir saliendo audio por la radio.
/// </summary>
public sealed class CorteDeAudioPorPtt : IDisposable
{
    private readonly ICoordinadorPtt? _coordinador;
    private readonly string _cliente;
    private readonly CancellationTokenSource _corte;

    /// <summary>Crea el vinculo y se suscribe al coordinador.</summary>
    /// <param name="coordinador">Coordinador (null: no hay nada que vigilar).</param>
    /// <param name="cliente">Cliente cuyo PTT se vigila (por ejemplo <c>interno</c>).</param>
    /// <param name="corte">Fuente de cancelacion del audio que se cancela al perderse el PTT.</param>
    public CorteDeAudioPorPtt(ICoordinadorPtt? coordinador, string cliente, CancellationTokenSource corte)
    {
        _coordinador = coordinador;
        _cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));
        _corte = corte ?? throw new ArgumentNullException(nameof(corte));
        if (_coordinador is not null)
        {
            _coordinador.PttLiberado += AlLiberarse;
        }
    }

    private void AlLiberarse(object? remitente, LiberacionPtt liberacion)
    {
        if (string.Equals(liberacion.Cliente, _cliente, StringComparison.Ordinal) && liberacion.Motivo != MotivoLiberacionPtt.Solicitada)
        {
            try
            {
                _corte.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // El audio ya termino.
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_coordinador is not null)
        {
            _coordinador.PttLiberado -= AlLiberarse;
        }
    }
}
