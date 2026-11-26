using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;

namespace RadioAficionado.Mobile.Remoto;

/// <summary>Estado de la conexion con el servidor.</summary>
public enum EstadoConexionRelay
{
    /// <summary>Sin conexion y sin intentarla.</summary>
    Desconectado,

    /// <summary>Estableciendo la primera conexion.</summary>
    Conectando,

    /// <summary>Conectado.</summary>
    Conectado,

    /// <summary>Se corto la conexion y se reintenta con espera creciente.</summary>
    Reconectando,

    /// <summary>Mas de 10 reintentos fallidos: reintentos automaticos en pausa hasta que el usuario pulse reintentar.</summary>
    Pausado,

    /// <summary>La app es demasiado antigua para el servidor: no se ejecutan comandos.</summary>
    VersionAntigua,

    /// <summary>La sesion termino: hay que iniciar sesion de nuevo.</summary>
    SesionCaducada
}

/// <summary>Cliente del relay (servidor web o radio simulada) que usan los paneles.</summary>
public interface IClienteRelay
{
    /// <summary>Estado de la conexion.</summary>
    EstadoConexionRelay Estado { get; }

    /// <summary>true si la app de casa esta conectada a la web.</summary>
    bool ServicioDisponible { get; }

    /// <summary>true si es la radio simulada del modo demostracion.</summary>
    bool EsDemo { get; }

    /// <summary>Ultimo estado de la radio conocido (puede estar obsoleto si no hay conexion).</summary>
    EstadoRigRemotoDto? UltimoEstadoRig { get; }

    /// <summary>Hora (UTC) de la ultima actualizacion del estado de la radio.</summary>
    DateTime? UltimaActualizacionUtc { get; }

    /// <summary>Version y funciones del servidor, si ya se conocen.</summary>
    VersionProtocoloRelay? VersionServidor { get; }

    /// <summary>Se produce al cambiar el estado de la conexion.</summary>
    event Action<EstadoConexionRelay>? EstadoCambiado;

    /// <summary>Estado nuevo de la radio.</summary>
    event Action<EstadoRigRemotoDto>? EstadoRigRecibido;

    /// <summary>Cambio de la conexion de la app de casa con la web.</summary>
    event Action<bool>? ServicioConectadoCambiado;

    /// <summary>Linea de espectro.</summary>
    event Action<LineaEspectroRemotaDto>? LineaEspectroRecibida;

    /// <summary>Mensaje decodificado.</summary>
    event Action<MensajeDecodificadoRemotoDto>? MensajeRecibido;

    /// <summary>Estado del seguimiento de un satelite (solo lectura).</summary>
    event Action<EstadoSeguimientoRemotoDto>? SeguimientoRecibido;

    /// <summary>Se perdio la conexion: el PTT local debe darse por liberado y no se reanuda solo.</summary>
    event Action? ConexionPerdida;

    /// <summary>true si el servidor ofrece una funcion (por ejemplo latido-ptt, espectro, satelites).</summary>
    /// <param name="funcion">Nombre de la funcion.</param>
    /// <returns>true si la ofrece.</returns>
    bool Soporta(string funcion);

    /// <summary>Conecta (y reconecta solo ante cortes).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task ConectarAsync(CancellationToken ct = default);

    /// <summary>Reanuda los reintentos tras una pausa.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task ReintentarAsync(CancellationToken ct = default);

    /// <summary>Cierra la conexion y detiene los reintentos.</summary>
    /// <returns>Tarea.</returns>
    Task DesconectarAsync();

    /// <summary>Envia un comando a la radio y espera la respuesta (5 s como maximo).</summary>
    /// <param name="tipo">Tipo de comando.</param>
    /// <param name="payload">Datos del comando.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Respuesta; nunca lanza por fallos de red (devuelve un error con codigo).</returns>
    Task<RespuestaRemotoRig> EnviarComandoAsync(TipoComandoRig tipo, IReadOnlyDictionary<string, string>? payload = null, CancellationToken ct = default);

    /// <summary>Envia el latido del PTT (sin esperar respuesta).</summary>
    void EnviarLatidoPtt();

    /// <summary>Activa o desactiva el espectro y elige su tasa.</summary>
    /// <param name="activa">true para recibirlo.</param>
    /// <param name="lineasPorSegundo">Tasa (1 a 10; 2 o menos usa la resolucion reducida).</param>
    /// <returns>Tarea.</returns>
    Task SuscribirEspectroAsync(bool activa, int lineasPorSegundo);

    /// <summary>Activa o desactiva las decodificaciones.</summary>
    /// <param name="activa">true para recibirlas.</param>
    /// <returns>Tarea.</returns>
    Task SuscribirDecodificacionesAsync(bool activa);
}

/// <summary>Conexion con el hub (abstraccion de SignalR para poder probar el cliente sin red).</summary>
public interface IConexionHub : IAsyncDisposable
{
    /// <summary>Se produce al cerrarse la conexion (con el error si lo hubo).</summary>
    event Action<Exception?>? Cerrada;

    /// <summary>Abre la conexion.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task IniciarAsync(CancellationToken ct);

    /// <summary>Cierra la conexion.</summary>
    /// <returns>Tarea.</returns>
    Task DetenerAsync();

    /// <summary>Invoca un metodo del hub sin resultado.</summary>
    /// <param name="metodo">Metodo.</param>
    /// <param name="argumentos">Argumentos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    Task InvocarAsync(string metodo, object?[] argumentos, CancellationToken ct);

    /// <summary>Invoca un metodo del hub con resultado.</summary>
    /// <typeparam name="T">Tipo del resultado.</typeparam>
    /// <param name="metodo">Metodo.</param>
    /// <param name="argumentos">Argumentos.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    Task<T> InvocarAsync<T>(string metodo, object?[] argumentos, CancellationToken ct);

    /// <summary>Escucha un mensaje del servidor.</summary>
    /// <typeparam name="T">Tipo del mensaje.</typeparam>
    /// <param name="metodo">Metodo del cliente.</param>
    /// <param name="manejador">Manejador.</param>
    /// <returns>Suscripcion.</returns>
    IDisposable Escuchar<T>(string metodo, Action<T> manejador);
}

/// <summary>Crea conexiones con el hub.</summary>
public interface IFabricaConexionHub
{
    /// <summary>Crea una conexion al hub del relay con un ticket de un solo uso.</summary>
    /// <param name="servidor">Servidor (https).</param>
    /// <param name="ticket">Ticket de un solo uso.</param>
    /// <returns>Conexion sin iniciar.</returns>
    IConexionHub Crear(Uri servidor, string ticket);
}

/// <summary>Fabrica real con SignalR: solo WebSockets y sin negociacion, porque el ticket vale una sola vez.</summary>
public sealed class FabricaConexionHubSignalR : IFabricaConexionHub
{
    /// <inheritdoc />
    public IConexionHub Crear(Uri servidor, string ticket)
    {
        Uri direccion = new(servidor, "hubs/relay-rig?ticket=" + Uri.EscapeDataString(ticket));
        HubConnection conexion = new HubConnectionBuilder()
            .WithUrl(direccion, opciones =>
            {
                opciones.SkipNegotiation = true;
                opciones.Transports = HttpTransportType.WebSockets;
            })
            .Build();
        conexion.ServerTimeout = TimeSpan.FromSeconds(30);
        conexion.KeepAliveInterval = TimeSpan.FromSeconds(10);
        return new ConexionHubSignalR(conexion);
    }

    private sealed class ConexionHubSignalR : IConexionHub
    {
        private readonly HubConnection _conexion;

        public ConexionHubSignalR(HubConnection conexion)
        {
            _conexion = conexion;
            _conexion.Closed += error =>
            {
                Cerrada?.Invoke(error);
                return Task.CompletedTask;
            };
        }

        public event Action<Exception?>? Cerrada;

        public Task IniciarAsync(CancellationToken ct) => _conexion.StartAsync(ct);

        public Task DetenerAsync() => _conexion.StopAsync();

        public Task InvocarAsync(string metodo, object?[] argumentos, CancellationToken ct)
            => _conexion.InvokeCoreAsync(metodo, typeof(object), argumentos, ct);

        public async Task<T> InvocarAsync<T>(string metodo, object?[] argumentos, CancellationToken ct)
            => await _conexion.InvokeCoreAsync<T>(metodo, argumentos, ct).ConfigureAwait(false);

        public IDisposable Escuchar<T>(string metodo, Action<T> manejador) => _conexion.On(metodo, manejador);

        public ValueTask DisposeAsync() => _conexion.DisposeAsync();
    }
}

/// <summary>
/// Cliente del hub del relay de la web (<c>/hubs/relay-rig</c>) para el movil: conexion por ticket, reconexion con espera creciente,
/// comandos con respuesta, latido de PTT, suscripciones y comprobacion de version. Nunca reanuda una transmision tras reconectar.
/// </summary>
public sealed class ClienteRelayMovil : IClienteRelay, IDisposable
{
    private readonly TimeSpan _esperaRespuesta;
    private static readonly int[] _esperasSegundos = { 1, 2, 4, 8, 16, 30 };
    private const int MaximoFallosSeguidos = 10;

    private readonly IServicioSesion _sesion;
    private readonly IFabricaConexionHub _fabrica;
    private readonly ServicioConsumoDatos _consumo;
    private readonly ServicioAlertasMovil _alertas;
    private readonly TextosMovil _textos;
    private readonly ILogger<ClienteRelayMovil> _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _espera;
    private readonly TimeProvider _reloj;
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<RespuestaRemotoRig>> _pendientes = new();
    private readonly List<IDisposable> _suscripciones = new();
    private readonly object _candado = new();
    private IConexionHub? _conexion;
    private CancellationTokenSource? _ciclo;
    private SuscripcionEspectro _deseoEspectro = new(false, 5);
    private bool _deseoDecodificaciones;
    private EstadoConexionRelay _estado = EstadoConexionRelay.Desconectado;
    private bool _servicioDisponible;
    private bool _habiaConectado;

    /// <summary>Crea el cliente.</summary>
    /// <param name="sesion">Sesion.</param>
    /// <param name="fabrica">Fabrica de conexiones.</param>
    /// <param name="consumo">Contador de datos.</param>
    /// <param name="alertas">Alertas.</param>
    /// <param name="textos">Textos.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="espera">Espera entre reintentos (inyectable para pruebas); por defecto <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</param>
    /// <param name="esperaRespuesta">Tiempo maximo de espera de la respuesta a un comando (5 s por defecto).</param>
    public ClienteRelayMovil(
        IServicioSesion sesion,
        IFabricaConexionHub fabrica,
        ServicioConsumoDatos consumo,
        ServicioAlertasMovil alertas,
        TextosMovil textos,
        ILogger<ClienteRelayMovil> logger,
        TimeProvider reloj,
        Func<TimeSpan, CancellationToken, Task>? espera = null,
        TimeSpan? esperaRespuesta = null)
    {
        _esperaRespuesta = esperaRespuesta ?? TimeSpan.FromSeconds(5);
        _sesion = sesion;
        _fabrica = fabrica;
        _consumo = consumo;
        _alertas = alertas;
        _textos = textos;
        _logger = logger;
        _reloj = reloj;
        _espera = espera ?? ((t, ct) => Task.Delay(t, ct));
        _sesion.SesionTerminada += AlTerminarSesion;
    }

    /// <inheritdoc />
    public EstadoConexionRelay Estado => _estado;

    /// <inheritdoc />
    public bool ServicioDisponible => _servicioDisponible;

    /// <inheritdoc />
    public bool EsDemo => false;

    /// <inheritdoc />
    public EstadoRigRemotoDto? UltimoEstadoRig { get; private set; }

    /// <inheritdoc />
    public DateTime? UltimaActualizacionUtc { get; private set; }

    /// <inheritdoc />
    public VersionProtocoloRelay? VersionServidor { get; private set; }

    /// <inheritdoc />
    public event Action<EstadoConexionRelay>? EstadoCambiado;

    /// <inheritdoc />
    public event Action<EstadoRigRemotoDto>? EstadoRigRecibido;

    /// <inheritdoc />
    public event Action<bool>? ServicioConectadoCambiado;

    /// <inheritdoc />
    public event Action<LineaEspectroRemotaDto>? LineaEspectroRecibida;

    /// <inheritdoc />
    public event Action<MensajeDecodificadoRemotoDto>? MensajeRecibido;

    /// <inheritdoc />
    public event Action<EstadoSeguimientoRemotoDto>? SeguimientoRecibido;

    /// <inheritdoc />
    public event Action? ConexionPerdida;

    /// <inheritdoc />
    public bool Soporta(string funcion)
        => VersionServidor is not null && VersionServidor.Funciones.Contains(funcion, StringComparer.OrdinalIgnoreCase);

    private void CambiarEstado(EstadoConexionRelay nuevo)
    {
        if (_estado == nuevo)
        {
            return;
        }

        _estado = nuevo;
        EstadoCambiado?.Invoke(nuevo);
    }

    /// <inheritdoc />
    public Task ConectarAsync(CancellationToken ct = default)
    {
        lock (_candado)
        {
            if (_ciclo is not null && !_ciclo.IsCancellationRequested)
            {
                return Task.CompletedTask;
            }

            _ciclo = new CancellationTokenSource();
        }

        CambiarEstado(EstadoConexionRelay.Conectando);
        CancellationToken token = _ciclo.Token;
        _ = Task.Run(() => BucleDeConexionAsync(token), CancellationToken.None);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task ReintentarAsync(CancellationToken ct = default)
    {
        if (_estado is EstadoConexionRelay.Pausado or EstadoConexionRelay.Desconectado)
        {
            await DesconectarSinCambiarEstadoAsync().ConfigureAwait(false);
            await ConectarAsync(ct).ConfigureAwait(false);
        }
    }

    private async Task BucleDeConexionAsync(CancellationToken ct)
    {
        int fallos = 0;
        while (!ct.IsCancellationRequested)
        {
            bool conectado = await IntentarConectarAsync(ct).ConfigureAwait(false);
            if (ct.IsCancellationRequested || _estado is EstadoConexionRelay.VersionAntigua or EstadoConexionRelay.SesionCaducada)
            {
                return;
            }

            if (conectado)
            {
                fallos = 0;
                // Espera a que la conexion se cierre; entonces se vuelve a intentar.
                await EsperarCierreAsync(ct).ConfigureAwait(false);
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                CambiarEstado(EstadoConexionRelay.Reconectando);
                continue;
            }

            fallos++;
            if (fallos > MaximoFallosSeguidos)
            {
                CambiarEstado(EstadoConexionRelay.Pausado);
                lock (_candado)
                {
                    _ciclo = null;
                }

                return;
            }

            CambiarEstado(_habiaConectado ? EstadoConexionRelay.Reconectando : EstadoConexionRelay.Conectando);
            int segundos = _esperasSegundos[Math.Min(fallos - 1, _esperasSegundos.Length - 1)];
            try
            {
                await _espera(TimeSpan.FromSeconds(segundos), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private TaskCompletionSource? _cierre;

    private async Task EsperarCierreAsync(CancellationToken ct)
    {
        TaskCompletionSource cierre = _cierre ?? new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registro = ct.Register(() => cierre.TrySetCanceled());
        try
        {
            await cierre.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<bool> IntentarConectarAsync(CancellationToken ct)
    {
        IConexionHub? creada = null;
        try
        {
            if (_sesion.Estado != EstadoSesion.Activa || _sesion.Servidor is null)
            {
                CambiarEstado(EstadoConexionRelay.SesionCaducada);
                return false;
            }

            TicketHubMovil? ticket = await _sesion.ObtenerTicketHubAsync(ct).ConfigureAwait(false);
            if (ticket is null)
            {
                if (_sesion.Estado == EstadoSesion.Caducada)
                {
                    CambiarEstado(EstadoConexionRelay.SesionCaducada);
                }

                return false;
            }

            IConexionHub conexion = _fabrica.Crear(_sesion.Servidor, ticket.Ticket);
            creada = conexion;
            TaskCompletionSource cierre = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _cierre = cierre;
            RegistrarManejadores(conexion);
            conexion.Cerrada += error =>
            {
                _logger.LogInformation("Conexion con el relay cerrada ({Error})", error?.GetType().Name ?? "sin error");
                AlCerrarConexion();
                cierre.TrySetResult();
            };
            await conexion.IniciarAsync(ct).ConfigureAwait(false);
            _conexion = conexion;

            VersionProtocoloRelay version = await conexion.InvocarAsync<VersionProtocoloRelay>("ObtenerVersion", Array.Empty<object?>(), ct).ConfigureAwait(false);
            VersionServidor = version;
            if (!VersionProtocoloRelay.CumpleMinima(InformacionApp.Version, version.VersionMinimaApp))
            {
                CambiarEstado(EstadoConexionRelay.VersionAntigua);
                await conexion.DetenerAsync().ConfigureAwait(false);
                return false;
            }

            bool reconexion = _habiaConectado;
            _habiaConectado = true;
            CambiarEstado(EstadoConexionRelay.Conectado);
            if (reconexion)
            {
                _alertas.Avisar(_textos["alerta.reconectado"], "info");
            }

            // Tras reconectar se piden de nuevo las suscripciones y el estado actual; nunca se reanuda una transmision.
            if (_deseoEspectro.Activa)
            {
                await conexion.InvocarAsync("SuscribirEspectro", new object?[] { _deseoEspectro }, ct).ConfigureAwait(false);
            }

            if (_deseoDecodificaciones)
            {
                await conexion.InvocarAsync("SuscribirDecodificaciones", new object?[] { true }, ct).ConfigureAwait(false);
            }

            _ = EnviarComandoAsync(TipoComandoRig.ObtenerEstado, null, ct);
            return true;
        }
        catch (OperationCanceledException)
        {
            await LiberarCreadaAsync(creada).ConfigureAwait(false);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning("No se pudo conectar con el relay ({Tipo})", ex.GetType().Name);
            await LiberarCreadaAsync(creada).ConfigureAwait(false);
            return false;
        }
    }

    private async Task LiberarCreadaAsync(IConexionHub? creada)
    {
        if (creada is null)
        {
            return;
        }

        if (ReferenceEquals(_conexion, creada))
        {
            _conexion = null;
        }

        try
        {
            await creada.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Error al liberar la conexion ({Tipo})", ex.GetType().Name);
        }
    }

    private void RegistrarManejadores(IConexionHub conexion)
    {
        foreach (IDisposable s in _suscripciones)
        {
            s.Dispose();
        }

        _suscripciones.Clear();
        _suscripciones.Add(conexion.Escuchar<EstadoRigRemotoDto>("RecibirEstadoRig", AlRecibirEstado));
        _suscripciones.Add(conexion.Escuchar<RespuestaRemotoRig>("RecibirRespuestaComando", AlRecibirRespuesta));
        _suscripciones.Add(conexion.Escuchar<bool>("RecibirConexionServicio", AlCambiarServicio));
        _suscripciones.Add(conexion.Escuchar<LineaEspectroRemotaDto>("RecibirLineaEspectro", linea =>
        {
            _consumo.SumarRecibidos((linea.MagnitudesComprimidas?.Length ?? 0) + 32);
            LineaEspectroRecibida?.Invoke(linea);
        }));
        _suscripciones.Add(conexion.Escuchar<MensajeDecodificadoRemotoDto>("RecibirMensajeDecodificado", mensaje =>
        {
            _consumo.SumarRecibidos((mensaje.Texto?.Length ?? 0) + 120);
            MensajeRecibido?.Invoke(mensaje);
        }));
        _suscripciones.Add(conexion.Escuchar<EstadoSeguimientoRemotoDto>("RecibirEstadoSeguimiento", estado =>
        {
            _consumo.SumarRecibidos(100);
            SeguimientoRecibido?.Invoke(estado);
        }));
    }

    private void AlRecibirEstado(EstadoRigRemotoDto estado)
    {
        _consumo.SumarRecibidos(120);
        UltimoEstadoRig = estado;
        UltimaActualizacionUtc = _reloj.GetUtcNow().UtcDateTime;
        EstadoRigRecibido?.Invoke(estado);
    }

    private void AlRecibirRespuesta(RespuestaRemotoRig respuesta)
    {
        _consumo.SumarRecibidos(150);
        if (_pendientes.TryRemove(respuesta.ComandoId, out TaskCompletionSource<RespuestaRemotoRig>? espera))
        {
            espera.TrySetResult(respuesta);
        }
    }

    private void AlCambiarServicio(bool conectado)
    {
        bool cambio = _servicioDisponible != conectado;
        _servicioDisponible = conectado;
        if (cambio)
        {
            _alertas.Avisar(_textos[conectado ? "alerta.radioConectada" : "alerta.radioDesconectada"], conectado ? "info" : "aviso", vibrar: !conectado);
        }

        ServicioConectadoCambiado?.Invoke(conectado);
    }

    private void AlCerrarConexion()
    {
        _servicioDisponible = false;
        FallarPendientes();
        ConexionPerdida?.Invoke();
        if (_estado == EstadoConexionRelay.Conectado)
        {
            _alertas.Avisar(_textos["alerta.sinConexion"], "aviso", vibrar: true);
        }
    }

    private void FallarPendientes()
    {
        foreach (KeyValuePair<Guid, TaskCompletionSource<RespuestaRemotoRig>> par in _pendientes.ToArray())
        {
            if (_pendientes.TryRemove(par.Key, out TaskCompletionSource<RespuestaRemotoRig>? espera))
            {
                espera.TrySetResult(RespuestaRemotoRig.ErrorConCodigo(par.Key, 503, "Sin conexion", "sin_conexion"));
            }
        }
    }

    private void AlTerminarSesion()
    {
        CambiarEstado(EstadoConexionRelay.SesionCaducada);
        _ = DesconectarSinCambiarEstadoAsync();
    }

    /// <inheritdoc />
    public async Task<RespuestaRemotoRig> EnviarComandoAsync(TipoComandoRig tipo, IReadOnlyDictionary<string, string>? payload = null, CancellationToken ct = default)
    {
        Guid id = Guid.NewGuid();
        IConexionHub? conexion = _conexion;
        string? usuario = _sesion.UsuarioId;
        if (_estado != EstadoConexionRelay.Conectado || conexion is null || usuario is null)
        {
            string codigo = _estado == EstadoConexionRelay.VersionAntigua ? "version_antigua" : "sin_conexion";
            return RespuestaRemotoRig.ErrorConCodigo(id, 503, "Sin conexion", codigo);
        }

        ComandoRemotoRig comando = new(id, tipo, usuario, payload ?? new Dictionary<string, string>(), _reloj.GetUtcNow().UtcDateTime);
        TaskCompletionSource<RespuestaRemotoRig> espera = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendientes[id] = espera;
        _consumo.SumarEnviados(200);
        try
        {
            await conexion.InvocarAsync("EnviarComando", new object?[] { comando }, ct).ConfigureAwait(false);
            Task completada = await Task.WhenAny(espera.Task, Task.Delay(_esperaRespuesta, ct)).ConfigureAwait(false);
            return completada == espera.Task
                ? await espera.Task.ConfigureAwait(false)
                : RespuestaRemotoRig.ErrorConCodigo(id, 504, "Sin respuesta", "sin_respuesta");
        }
        catch (OperationCanceledException)
        {
            return RespuestaRemotoRig.ErrorConCodigo(id, 499, "Cancelado", "cancelado");
        }
        catch (Exception ex)
        {
            // El servidor rechaza con HubException (radio no conectada, usuario distinto...); el texto no lleva datos secretos.
            _logger.LogWarning("El comando {Tipo} fallo ({Excepcion})", tipo, ex.GetType().Name);
            return RespuestaRemotoRig.ErrorConCodigo(id, 503, ex.Message, "radio_no_disponible");
        }
        finally
        {
            _pendientes.TryRemove(id, out _);
        }
    }

    /// <inheritdoc />
    public void EnviarLatidoPtt()
    {
        IConexionHub? conexion = _conexion;
        string? usuario = _sesion.UsuarioId;
        if (_estado != EstadoConexionRelay.Conectado || conexion is null || usuario is null)
        {
            return;
        }

        ComandoRemotoRig latido = ComandoRemotoRig.Crear(TipoComandoRig.LatidoPtt, usuario);
        _consumo.SumarEnviados(120);
        _ = conexion.InvocarAsync("EnviarComando", new object?[] { latido }, CancellationToken.None)
            .ContinueWith(t => _logger.LogDebug("Latido de PTT no enviado ({Tipo})", t.Exception?.GetBaseException().GetType().Name), TaskContinuationOptions.OnlyOnFaulted);
    }

    /// <inheritdoc />
    public async Task SuscribirEspectroAsync(bool activa, int lineasPorSegundo)
    {
        _deseoEspectro = new SuscripcionEspectro(activa, Math.Clamp(lineasPorSegundo, 1, 10));
        IConexionHub? conexion = _conexion;
        if (_estado == EstadoConexionRelay.Conectado && conexion is not null)
        {
            try
            {
                await conexion.InvocarAsync("SuscribirEspectro", new object?[] { _deseoEspectro }, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("No se pudo cambiar la suscripcion de espectro ({Tipo})", ex.GetType().Name);
            }
        }
    }

    /// <inheritdoc />
    public async Task SuscribirDecodificacionesAsync(bool activa)
    {
        _deseoDecodificaciones = activa;
        IConexionHub? conexion = _conexion;
        if (_estado == EstadoConexionRelay.Conectado && conexion is not null)
        {
            try
            {
                await conexion.InvocarAsync("SuscribirDecodificaciones", new object?[] { activa }, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("No se pudo cambiar la suscripcion de decodificaciones ({Tipo})", ex.GetType().Name);
            }
        }
    }

    /// <inheritdoc />
    public async Task DesconectarAsync()
    {
        await DesconectarSinCambiarEstadoAsync().ConfigureAwait(false);
        CambiarEstado(EstadoConexionRelay.Desconectado);
    }

    private async Task DesconectarSinCambiarEstadoAsync()
    {
        CancellationTokenSource? ciclo;
        lock (_candado)
        {
            ciclo = _ciclo;
            _ciclo = null;
        }

        ciclo?.Cancel();
        IConexionHub? conexion = _conexion;
        _conexion = null;
        _servicioDisponible = false;
        if (conexion is not null)
        {
            try
            {
                await conexion.DetenerAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogDebug("Error al cerrar la conexion ({Tipo})", ex.GetType().Name);
            }

            await conexion.DisposeAsync().ConfigureAwait(false);
        }

        FallarPendientes();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _sesion.SesionTerminada -= AlTerminarSesion;
        _ciclo?.Cancel();
        foreach (IDisposable s in _suscripciones)
        {
            s.Dispose();
        }
    }

    /// <summary>Convierte una cantidad en hercios a texto con puntos de millares (14.074.000).</summary>
    /// <param name="hz">Frecuencia en Hz.</param>
    /// <returns>Texto.</returns>
    public static string FormatearFrecuencia(long hz)
        => hz.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');
}
