using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Nativo.Packet;

/// <summary>
/// Base comun de los enlaces con un TNC: maquina de estados, reconexion con espera creciente y tope, disyuntor (Art. 19),
/// limite de tamano y de frecuencia en la entrada, contadores y eventos. Las clases hijas solo abren, leen, escriben y cierran el transporte.
/// </summary>
/// <remarks>
/// <para>Una trama valida es una trama AX.25 que <see cref="ConversorAx25.Decodificar"/> sabe leer. Lo demas (truncada, con campos invalidos)
/// se descarta y se cuenta. Nada se ejecuta a partir del contenido de las tramas.</para>
/// <para>La espera entre reintentos es 1, 2, 4, 8 s y se queda en el tope (15 s por defecto): de modo que la reconexion o el aviso
/// ocurren en menos de 30 s. Tras <see cref="ConfiguracionTnc.MaximoIntentosSeguidos"/> fallos seguidos el estado pasa a Fallido y no se reintenta mas.</para>
/// </remarks>
public abstract class EnlaceTncBase : IEnlaceTnc
{
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly TimeProvider _reloj;
    private readonly SemaphoreSlim _cerrojoEscritura = new(1, 1);
    private readonly SemaphoreSlim _cerrojoCiclo = new(1, 1);
    private readonly Queue<long> _marcasRecepcion = new();
    private readonly object _cerrojoEstado = new();
    private CancellationTokenSource? _cancelacion;
    private Task? _bucle;
    private TaskCompletionSource<bool>? _primerIntento;
    private EstadoEnlaceTnc _estado = EstadoEnlaceTnc.Desconectado;
    private long _recibidas;
    private long _enviadas;
    private long _descartadasTamano;
    private long _descartadasFrecuencia;
    private long _descartadasInvalidas;
    private long _reconexiones;
    private int _liberado;

    /// <summary>Registro.</summary>
    protected ILogger Logger { get; }

    /// <summary>Crea el enlace.</summary>
    /// <param name="logger">Registro (nunca recibe contenido de credenciales: en el enlace no las hay).</param>
    /// <param name="esperar">Espera entre reintentos (null: <see cref="Task.Delay(TimeSpan, CancellationToken)"/>); las pruebas la sustituyen.</param>
    /// <param name="reloj">Reloj (null: el del sistema); se usa para el limite por segundo.</param>
    protected EnlaceTncBase(ILogger logger, Func<TimeSpan, CancellationToken, Task>? esperar = null, TimeProvider? reloj = null)
    {
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _esperar = esperar ?? ((tiempo, ct) => Task.Delay(tiempo, ct));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public EstadoEnlaceTnc Estado
    {
        get
        {
            lock (_cerrojoEstado)
            {
                return _estado;
            }
        }
    }

    /// <inheritdoc />
    public CausaFalloTnc UltimaCausa { get; protected set; }

    /// <inheritdoc />
    public string? UltimoDetalle { get; protected set; }

    /// <inheritdoc />
    public ConfiguracionTnc? Configuracion { get; private set; }

    /// <inheritdoc />
    public EstadisticasEnlace Estadisticas => new(
        Interlocked.Read(ref _recibidas),
        Interlocked.Read(ref _enviadas),
        Interlocked.Read(ref _descartadasTamano),
        Interlocked.Read(ref _descartadasFrecuencia),
        Interlocked.Read(ref _descartadasInvalidas),
        Interlocked.Read(ref _reconexiones));

    /// <inheritdoc />
    public event Action<EstadoEnlaceTnc>? EstadoCambiado;

    /// <inheritdoc />
    public event Action<byte[]>? TramaRecibida;

    /// <summary>Abre el transporte. Debe lanzar una excepcion si no puede conectar (se clasifica con <see cref="Clasificar"/>).</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="ct">Cancelacion (incluye el tiempo maximo de conexion).</param>
    protected abstract Task AbrirAsync(ConfiguracionTnc configuracion, CancellationToken ct);

    /// <summary>Lee hasta que se cierre la conexion (devuelve) o falle (lanza), entregando las tramas con <see cref="EntregarTrama"/>.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="ct">Cancelacion.</param>
    protected abstract Task LeerAsync(ConfiguracionTnc configuracion, CancellationToken ct);

    /// <summary>Escribe una trama AX.25 en el transporte (ya con el control de acceso hecho).</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="ax25">Trama AX.25 cruda.</param>
    /// <param name="ct">Cancelacion.</param>
    protected abstract Task EscribirAsync(ConfiguracionTnc configuracion, byte[] ax25, CancellationToken ct);

    /// <summary>Cierra el transporte y libera sus recursos. Se llama en cada caida y al desconectar; debe ser idempotente.</summary>
    protected abstract void CerrarTransporte();

    /// <summary>Clasifica un fallo para explicarlo al usuario. Las hijas pueden ampliarla (puerto serie, etc.).</summary>
    /// <param name="excepcion">Fallo.</param>
    /// <returns>Causa y detalle tecnico.</returns>
    protected virtual (CausaFalloTnc Causa, string Detalle) Clasificar(Exception excepcion)
    {
        switch (excepcion)
        {
            case SocketException { SocketErrorCode: SocketError.ConnectionRefused } s:
                return (CausaFalloTnc.ConexionRechazada, s.Message);
            case SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain } s:
                return (CausaFalloTnc.DireccionInvalida, s.Message);
            case SocketException s:
                return (CausaFalloTnc.Otra, s.Message);
            case TimeoutException t:
                return (CausaFalloTnc.SinRespuesta, t.Message);
            case OperationCanceledException:
                return (CausaFalloTnc.SinRespuesta, "tiempo de espera agotado");
            case IOException io:
                return (CausaFalloTnc.ConexionPerdida, io.Message);
            case ObjectDisposedException od:
                return (CausaFalloTnc.ConexionPerdida, od.Message);
            default:
                return (CausaFalloTnc.Otra, excepcion.GetType().Name + ": " + excepcion.Message);
        }
    }

    /// <summary>Suma descartes detectados por el decodificador del transporte (tamano o secuencias invalidas).</summary>
    /// <param name="porTamano">Descartes por tamano.</param>
    /// <param name="invalidas">Descartes por tramas invalidas.</param>
    protected void SumarDescartes(long porTamano, long invalidas)
    {
        if (porTamano > 0)
        {
            Interlocked.Add(ref _descartadasTamano, porTamano);
        }

        if (invalidas > 0)
        {
            Interlocked.Add(ref _descartadasInvalidas, invalidas);
        }
    }

    /// <summary>
    /// Entrega una trama AX.25 oida: aplica el limite de tamano, el limite por segundo y la validacion, y avisa a los suscriptores.
    /// </summary>
    /// <param name="ax25">Trama AX.25 cruda.</param>
    protected void EntregarTrama(byte[] ax25)
    {
        ConfiguracionTnc? configuracion = Configuracion;
        if (configuracion is null)
        {
            return;
        }

        if (ax25.Length > configuracion.MaximoBytesTrama)
        {
            Interlocked.Increment(ref _descartadasTamano);
            return;
        }

        long ahoraMs = _reloj.GetTimestamp() * 1000L / _reloj.TimestampFrequency;
        lock (_marcasRecepcion)
        {
            while (_marcasRecepcion.Count > 0 && ahoraMs - _marcasRecepcion.Peek() >= 1000)
            {
                _marcasRecepcion.Dequeue();
            }

            if (_marcasRecepcion.Count >= configuracion.MaximoTramasPorSegundo)
            {
                Interlocked.Increment(ref _descartadasFrecuencia);
                return;
            }

            _marcasRecepcion.Enqueue(ahoraMs);
        }

        if (ConversorAx25.Decodificar(ax25) is null)
        {
            Interlocked.Increment(ref _descartadasInvalidas);
            return;
        }

        Interlocked.Increment(ref _recibidas);
        try
        {
            TramaRecibida?.Invoke(ax25);
        }
        catch (Exception excepcion)
        {
            Logger.LogError(excepcion, "Error en un suscriptor de TramaRecibida");
        }
    }

    /// <inheritdoc />
    public async Task<bool> ConectarAsync(ConfiguracionTnc configuracion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        IReadOnlyList<string> problemas = ValidadorConfiguracionTnc.Validar(configuracion).Select(p => p.Campo + ": " + p.Motivo).ToList();
        if (problemas.Count > 0)
        {
            throw new ArgumentException("Configuracion de TNC no valida: " + string.Join("; ", problemas), nameof(configuracion));
        }

        await DesconectarAsync().ConfigureAwait(false);
        await _cerrojoCiclo.WaitAsync(ct).ConfigureAwait(false);
        TaskCompletionSource<bool> primero = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Configuracion = configuracion;
            UltimaCausa = CausaFalloTnc.Ninguna;
            UltimoDetalle = null;
            _primerIntento = primero;
            _cancelacion = new CancellationTokenSource();
            CancellationToken token = _cancelacion.Token;
            _bucle = Task.Run(() => BucleAsync(configuracion, token), CancellationToken.None);
        }
        finally
        {
            _cerrojoCiclo.Release();
        }

        return await primero.Task.WaitAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DesconectarAsync()
    {
        CancellationTokenSource? cancelacion;
        Task? bucle;
        try
        {
            await _cerrojoCiclo.WaitAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // Ya liberado: nada que desconectar.
            return;
        }

        try
        {
            cancelacion = _cancelacion;
            bucle = _bucle;
            _cancelacion = null;
            _bucle = null;
        }
        finally
        {
            _cerrojoCiclo.Release();
        }

        if (cancelacion is not null)
        {
            await cancelacion.CancelAsync().ConfigureAwait(false);
        }

        try
        {
            CerrarTransporte();
        }
        catch (Exception excepcion)
        {
            Logger.LogDebug(excepcion, "Error al cerrar el transporte");
        }

        if (bucle is not null)
        {
            try
            {
                await bucle.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (Exception excepcion) when (excepcion is OperationCanceledException or TimeoutException)
            {
                Logger.LogDebug("El bucle del enlace tardo en terminar");
            }
        }

        cancelacion?.Dispose();
        _primerIntento?.TrySetResult(false);
        CambiarEstado(EstadoEnlaceTnc.Desconectado);
    }

    /// <inheritdoc />
    public async Task<bool> EnviarTramaAsync(byte[] trama, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(trama);
        ConfiguracionTnc? configuracion = Configuracion;
        if (configuracion is null || Estado != EstadoEnlaceTnc.Conectado || trama.Length == 0 || trama.Length > configuracion.MaximoBytesTrama)
        {
            return false;
        }

        await _cerrojoEscritura.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, configuracion.TiempoEsperaSegundos)));
            await EscribirAsync(configuracion, trama, limite.Token).ConfigureAwait(false);
            Interlocked.Increment(ref _enviadas);
            return true;
        }
        catch (Exception excepcion) when (excepcion is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            (CausaFalloTnc causa, string detalle) = Clasificar(excepcion);
            UltimaCausa = causa;
            UltimoDetalle = detalle;
            Logger.LogWarning("No se pudo enviar la trama al TNC: {Causa}", causa);
            return false;
        }
        finally
        {
            _cerrojoEscritura.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // Idempotente: el contenedor de dependencias libera cada servicio y el enlace conmutable tambien libera los suyos.
        if (Interlocked.Exchange(ref _liberado, 1) != 0)
        {
            return;
        }

        await DesconectarAsync().ConfigureAwait(false);
        _cerrojoEscritura.Dispose();
        _cerrojoCiclo.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Cambia el estado y avisa si cambio.</summary>
    /// <param name="nuevo">Nuevo estado.</param>
    protected void CambiarEstado(EstadoEnlaceTnc nuevo)
    {
        lock (_cerrojoEstado)
        {
            if (_estado == nuevo)
            {
                return;
            }

            _estado = nuevo;
        }

        try
        {
            EstadoCambiado?.Invoke(nuevo);
        }
        catch (Exception excepcion)
        {
            Logger.LogError(excepcion, "Error en un suscriptor de EstadoCambiado");
        }
    }

    private async Task BucleAsync(ConfiguracionTnc configuracion, CancellationToken ct)
    {
        int intentosSeguidos = 0;
        double espera = Math.Max(1, configuracion.EsperaInicialSegundos);
        bool primeraVez = true;

        while (!ct.IsCancellationRequested)
        {
            CambiarEstado(primeraVez ? EstadoEnlaceTnc.Conectando : EstadoEnlaceTnc.Reconectando);
            bool conectoAhora = false;
            try
            {
                using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limite.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, configuracion.TiempoEsperaSegundos)));
                await AbrirAsync(configuracion, limite.Token).ConfigureAwait(false);

                conectoAhora = true;
                if (!primeraVez)
                {
                    Interlocked.Increment(ref _reconexiones);
                }

                intentosSeguidos = 0;
                espera = Math.Max(1, configuracion.EsperaInicialSegundos);
                UltimaCausa = CausaFalloTnc.Ninguna;
                UltimoDetalle = null;
                CambiarEstado(EstadoEnlaceTnc.Conectado);
                _primerIntento?.TrySetResult(true);
                primeraVez = false;

                await LeerAsync(configuracion, ct).ConfigureAwait(false);
                if (!ct.IsCancellationRequested)
                {
                    UltimaCausa = CausaFalloTnc.ConexionPerdida;
                    UltimoDetalle = "el TNC cerro la conexion";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception excepcion)
            {
                (CausaFalloTnc causa, string detalle) = Clasificar(excepcion);
                UltimaCausa = causa;
                UltimoDetalle = detalle;
                Logger.LogWarning("Enlace con el TNC: {Causa} ({Detalle})", causa, detalle);
            }

            if (ct.IsCancellationRequested)
            {
                break;
            }

            try
            {
                CerrarTransporte();
            }
            catch (Exception excepcion)
            {
                Logger.LogDebug(excepcion, "Error al cerrar el transporte tras la caida");
            }

            primeraVez = false;
            _primerIntento?.TrySetResult(false);

            if (!configuracion.Reconectar)
            {
                CambiarEstado(EstadoEnlaceTnc.Fallido);
                break;
            }

            if (!conectoAhora)
            {
                intentosSeguidos++;
            }
            else
            {
                intentosSeguidos = 1;
            }

            if (UltimaCausa == CausaFalloTnc.DireccionInvalida || intentosSeguidos >= configuracion.MaximoIntentosSeguidos)
            {
                if (UltimaCausa != CausaFalloTnc.DireccionInvalida)
                {
                    UltimoDetalle = $"limite de {configuracion.MaximoIntentosSeguidos} reintentos seguidos; ultima causa: {UltimaCausa}";
                    UltimaCausa = CausaFalloTnc.LimiteDeReintentos;
                }

                CambiarEstado(EstadoEnlaceTnc.Fallido);
                break;
            }

            CambiarEstado(EstadoEnlaceTnc.Reconectando);
            try
            {
                await _esperar(TimeSpan.FromSeconds(espera), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            espera = Math.Min(espera * 2, Math.Max(1, configuracion.EsperaMaximaSegundos));
        }
    }
}
