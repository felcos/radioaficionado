using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Compartido.Movil;
using RadioAficionado.Mobile.Remoto;

namespace RadioAficionado.Mobile.Tests.Remoto;

/// <summary>Reloj manual con temporizadores: nada ocurre hasta que se avanza el tiempo.</summary>
public sealed class RelojManual : TimeProvider
{
    private readonly List<TemporizadorManual> _temporizadores = new();
    private DateTimeOffset _ahora = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _ahora;

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        TemporizadorManual t = new(callback, state, _ahora + dueTime, period);
        _temporizadores.Add(t);
        return t;
    }

    /// <summary>Numero de temporizadores activos.</summary>
    public int Activos => _temporizadores.Count(t => !t.Eliminado);

    /// <summary>Avanza el tiempo disparando los temporizadores que vencen por el camino.</summary>
    /// <param name="tiempo">Tiempo a avanzar.</param>
    public void Avanzar(TimeSpan tiempo)
    {
        DateTimeOffset objetivo = _ahora + tiempo;
        while (true)
        {
            TemporizadorManual? siguiente = _temporizadores.Where(t => !t.Eliminado && t.Vence <= objetivo).OrderBy(t => t.Vence).FirstOrDefault();
            if (siguiente is null)
            {
                break;
            }

            _ahora = siguiente.Vence;
            siguiente.Disparar();
        }

        _ahora = objetivo;
        _temporizadores.RemoveAll(t => t.Eliminado);
    }

    private sealed class TemporizadorManual(TimerCallback callback, object? estado, DateTimeOffset vence, TimeSpan periodo) : ITimer
    {
        public DateTimeOffset Vence { get; private set; } = vence;

        public bool Eliminado { get; private set; }

        public void Disparar()
        {
            if (periodo > TimeSpan.Zero && periodo != Timeout.InfiniteTimeSpan)
            {
                Vence += periodo;
            }
            else
            {
                Eliminado = true;
            }

            callback(estado);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose() => Eliminado = true;

        public ValueTask DisposeAsync()
        {
            Eliminado = true;
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Cliente del relay de prueba: guarda los comandos y responde con un guion.</summary>
public sealed class RelayFalso : IClienteRelay
{
    private readonly List<(TipoComandoRig Tipo, IReadOnlyDictionary<string, string>? Payload)> _comandos = new();

    /// <summary>Respuesta a cada comando (por defecto exito).</summary>
    public Func<TipoComandoRig, IReadOnlyDictionary<string, string>?, RespuestaRemotoRig> Responder { get; set; }
        = (_, _) => RespuestaRemotoRig.Exito(Guid.NewGuid());

    /// <summary>Comandos enviados.</summary>
    public IReadOnlyList<(TipoComandoRig Tipo, IReadOnlyDictionary<string, string>? Payload)> Comandos => _comandos;

    /// <summary>Latidos de PTT enviados.</summary>
    public int Latidos { get; private set; }

    /// <summary>Historial de suscripciones de espectro (activa, tasa).</summary>
    public List<(bool Activa, int Tasa)> SuscripcionesEspectro { get; } = new();

    /// <summary>Historial de suscripciones de decodificaciones.</summary>
    public List<bool> SuscripcionesDecodificaciones { get; } = new();

    /// <summary>Funciones que ofrece el servidor.</summary>
    public HashSet<string> Funciones { get; } = new(StringComparer.OrdinalIgnoreCase) { "espectro", "decodificaciones", "latido-ptt", "satelites", "perfiles" };

    /// <inheritdoc />
    public EstadoConexionRelay Estado { get; set; } = EstadoConexionRelay.Conectado;

    /// <inheritdoc />
    public bool ServicioDisponible { get; set; } = true;

    /// <inheritdoc />
    public bool EsDemo { get; set; }

    /// <inheritdoc />
    public EstadoRigRemotoDto? UltimoEstadoRig { get; set; } = EstadoRig(14_074_000);

    /// <inheritdoc />
    public DateTime? UltimaActualizacionUtc { get; set; } = new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public VersionProtocoloRelay? VersionServidor => new(VersionProtocoloRelay.Actual, "1.0.0", Funciones.ToList(), string.Empty);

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

    /// <summary>Estado de radio de ejemplo.</summary>
    /// <param name="hz">Frecuencia.</param>
    /// <param name="transmitiendo">true si transmite.</param>
    /// <param name="swr">SWR.</param>
    /// <returns>Estado.</returns>
    public static EstadoRigRemotoDto EstadoRig(long hz, bool transmitiendo = false, double swr = 1.2)
        => new(hz, hz.ToString(), "USB", "20 m", 5, transmitiendo, 'A', 50, false, true, swr, 0.2);

    /// <summary>Publica un estado de radio.</summary>
    /// <param name="estado">Estado.</param>
    public void EmitirEstado(EstadoRigRemotoDto estado)
    {
        UltimoEstadoRig = estado;
        EstadoRigRecibido?.Invoke(estado);
    }

    /// <summary>Simula un corte de la conexion.</summary>
    public void PerderConexion()
    {
        Estado = EstadoConexionRelay.Reconectando;
        EstadoCambiado?.Invoke(Estado);
        ConexionPerdida?.Invoke();
    }

    /// <summary>Cambia el estado de la conexion.</summary>
    /// <param name="estado">Nuevo estado.</param>
    public void CambiarEstado(EstadoConexionRelay estado)
    {
        Estado = estado;
        EstadoCambiado?.Invoke(estado);
    }

    /// <summary>Publica una linea de espectro.</summary>
    /// <param name="linea">Linea.</param>
    public void EmitirLinea(LineaEspectroRemotaDto linea) => LineaEspectroRecibida?.Invoke(linea);

    /// <summary>Publica una decodificacion.</summary>
    /// <param name="mensaje">Mensaje.</param>
    public void EmitirMensaje(MensajeDecodificadoRemotoDto mensaje) => MensajeRecibido?.Invoke(mensaje);

    /// <summary>Publica el estado de seguimiento de un satelite.</summary>
    /// <param name="estado">Estado.</param>
    public void EmitirSeguimiento(EstadoSeguimientoRemotoDto estado) => SeguimientoRecibido?.Invoke(estado);

    /// <summary>Publica un cambio de conexion de la app de casa.</summary>
    /// <param name="conectado">Estado.</param>
    public void EmitirServicio(bool conectado)
    {
        ServicioDisponible = conectado;
        ServicioConectadoCambiado?.Invoke(conectado);
    }

    /// <inheritdoc />
    public bool Soporta(string funcion) => Funciones.Contains(funcion);

    /// <inheritdoc />
    public Task ConectarAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ReintentarAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task DesconectarAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public Task<RespuestaRemotoRig> EnviarComandoAsync(TipoComandoRig tipo, IReadOnlyDictionary<string, string>? payload = null, CancellationToken ct = default)
    {
        _comandos.Add((tipo, payload));
        return Task.FromResult(Responder(tipo, payload));
    }

    /// <inheritdoc />
    public void EnviarLatidoPtt() => Latidos++;

    /// <inheritdoc />
    public Task SuscribirEspectroAsync(bool activa, int lineasPorSegundo)
    {
        SuscripcionesEspectro.Add((activa, lineasPorSegundo));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task SuscribirDecodificacionesAsync(bool activa)
    {
        SuscripcionesDecodificaciones.Add(activa);
        return Task.CompletedTask;
    }
}

/// <summary>Sesion de prueba.</summary>
public sealed class SesionFalsa : IServicioSesion
{
    /// <inheritdoc />
    public EstadoSesion Estado { get; set; } = EstadoSesion.Activa;

    /// <inheritdoc />
    public Uri? Servidor { get; set; } = new("https://ham.ejemplo.test");

    /// <inheritdoc />
    public string? UsuarioId { get; set; } = "u1";

    /// <inheritdoc />
    public string? Indicativo { get; set; } = "EA4ABC";

    /// <inheritdoc />
    public Guid? DispositivoId { get; set; } = Guid.NewGuid();

    /// <inheritdoc />
    public event Action? SesionTerminada;

    /// <summary>Cola de tickets (null = no se puede emitir).</summary>
    public Func<TicketHubMovil?> Ticket { get; set; } = () => new TicketHubMovil("ticket-" + Guid.NewGuid().ToString("N"), DateTime.UtcNow.AddSeconds(30));

    /// <summary>Resultado de iniciar sesion.</summary>
    public ResultadoSesion ResultadoLogin { get; set; } = new(true);

    /// <summary>Dispositivos devueltos al listar.</summary>
    public IReadOnlyList<DispositivoMovilDto>? Dispositivos { get; set; } = new List<DispositivoMovilDto>();

    /// <summary>Dispositivos revocados.</summary>
    public List<Guid> Revocados { get; } = new();

    /// <summary>Numero de veces que se cerro la sesion.</summary>
    public int Cierres { get; private set; }

    /// <summary>Numero de veces que se revoco todo.</summary>
    public int RevocacionesTotales { get; private set; }

    /// <summary>Ultimo identificador push registrado.</summary>
    public string? PushRegistrado { get; private set; } = "sin-registrar";

    /// <summary>Datos con los que se inicio sesion por ultima vez.</summary>
    public (string Servidor, string Usuario, string Contrasena, string Nombre)? UltimoLogin { get; private set; }

    /// <summary>Dispara el evento de sesion terminada.</summary>
    public void Terminar()
    {
        Estado = EstadoSesion.Caducada;
        SesionTerminada?.Invoke();
    }

    /// <inheritdoc />
    public Task<ResultadoSesion> IniciarSesionAsync(string servidor, string usuario, string contrasena, string nombreDispositivo, CancellationToken ct = default)
    {
        UltimoLogin = (servidor, usuario, contrasena, nombreDispositivo);
        return Task.FromResult(ResultadoLogin);
    }

    /// <inheritdoc />
    public Task<bool> RestaurarAsync(CancellationToken ct = default) => Task.FromResult(Estado == EstadoSesion.Activa);

    /// <inheritdoc />
    public Task<string?> ObtenerTokenAsync(CancellationToken ct = default) => Task.FromResult<string?>("token");

    /// <inheritdoc />
    public Task<TicketHubMovil?> ObtenerTicketHubAsync(CancellationToken ct = default) => Task.FromResult(Ticket());

    /// <inheritdoc />
    public Task CerrarSesionAsync(CancellationToken ct = default)
    {
        Cierres++;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DispositivoMovilDto>?> ListarDispositivosAsync(CancellationToken ct = default) => Task.FromResult(Dispositivos);

    /// <inheritdoc />
    public Task<bool> RevocarDispositivoAsync(Guid id, CancellationToken ct = default)
    {
        Revocados.Add(id);
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task<bool> RevocarTodosAsync(CancellationToken ct = default)
    {
        RevocacionesTotales++;
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task<bool> RegistrarPushAsync(string? tokenPush, CancellationToken ct = default)
    {
        PushRegistrado = tokenPush;
        return Task.FromResult(true);
    }
}

/// <summary>Conexion con el hub de prueba.</summary>
public sealed class ConexionFalsa : IConexionHub
{
    private readonly Dictionary<string, List<Delegate>> _manejadores = new();

    /// <summary>Metodos invocados (nombre y argumentos).</summary>
    public List<(string Metodo, object?[] Argumentos)> Invocaciones { get; } = new();

    /// <summary>true si se debe fallar al iniciar.</summary>
    public bool FallarAlIniciar { get; set; }

    /// <summary>Respuesta a ObtenerVersion.</summary>
    public VersionProtocoloRelay Version { get; set; } = new(VersionProtocoloRelay.Actual, "1.0.0", new[] { "espectro", "decodificaciones", "latido-ptt" }, string.Empty);

    /// <summary>Accion que responde a un comando (por defecto no responde).</summary>
    public Action<ComandoRemotoRig>? AlRecibirComando { get; set; }

    /// <inheritdoc />
    public event Action<Exception?>? Cerrada;

    /// <summary>Numero de veces que se detuvo.</summary>
    public int Detenciones { get; private set; }

    /// <inheritdoc />
    public Task IniciarAsync(CancellationToken ct)
        => FallarAlIniciar ? Task.FromException(new InvalidOperationException("sin red")) : Task.CompletedTask;

    /// <inheritdoc />
    public Task DetenerAsync()
    {
        Detenciones++;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task InvocarAsync(string metodo, object?[] argumentos, CancellationToken ct)
    {
        Invocaciones.Add((metodo, argumentos));
        if (metodo == "EnviarComando" && argumentos[0] is ComandoRemotoRig comando)
        {
            AlRecibirComando?.Invoke(comando);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<T> InvocarAsync<T>(string metodo, object?[] argumentos, CancellationToken ct)
    {
        Invocaciones.Add((metodo, argumentos));
        if (metodo == "ObtenerVersion" && Version is T version)
        {
            return Task.FromResult(version);
        }

        throw new InvalidOperationException("Metodo no previsto: " + metodo);
    }

    /// <inheritdoc />
    public IDisposable Escuchar<T>(string metodo, Action<T> manejador)
    {
        if (!_manejadores.TryGetValue(metodo, out List<Delegate>? lista))
        {
            lista = new List<Delegate>();
            _manejadores[metodo] = lista;
        }

        lista.Add(manejador);
        return new Baja(() => lista.Remove(manejador));
    }

    /// <summary>Simula un mensaje del servidor.</summary>
    /// <typeparam name="T">Tipo del mensaje.</typeparam>
    /// <param name="metodo">Metodo del cliente.</param>
    /// <param name="valor">Valor.</param>
    public void Recibir<T>(string metodo, T valor)
    {
        if (_manejadores.TryGetValue(metodo, out List<Delegate>? lista))
        {
            foreach (Delegate d in lista.ToList())
            {
                ((Action<T>)d)(valor);
            }
        }
    }

    /// <summary>Simula el cierre de la conexion.</summary>
    /// <param name="error">Error opcional.</param>
    public void Cerrar(Exception? error = null) => Cerrada?.Invoke(error);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class Baja(Action accion) : IDisposable
    {
        public void Dispose() => accion();
    }
}

/// <summary>Fabrica de conexiones de prueba.</summary>
public sealed class FabricaFalsa : IFabricaConexionHub
{
    /// <summary>Conexiones creadas.</summary>
    public List<ConexionFalsa> Conexiones { get; } = new();

    /// <summary>Tickets con los que se creo cada conexion.</summary>
    public List<string> Tickets { get; } = new();

    /// <summary>Configuracion que se aplica a cada conexion nueva.</summary>
    public Action<ConexionFalsa>? Configurar { get; set; }

    /// <inheritdoc />
    public IConexionHub Crear(Uri servidor, string ticket)
    {
        ConexionFalsa conexion = new();
        Configurar?.Invoke(conexion);
        Conexiones.Add(conexion);
        Tickets.Add(ticket);
        return conexion;
    }
}
