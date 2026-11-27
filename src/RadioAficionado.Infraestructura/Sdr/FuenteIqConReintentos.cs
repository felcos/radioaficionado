using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>Error de una fuente que no mejora reintentando (protocolo equivocado, formato no admitido): pasa a estado de error.</summary>
public sealed class FuenteIqNoRecuperableException : Exception
{
    /// <summary>Crea la excepcion.</summary>
    /// <param name="mensaje">Causa y accion recomendada.</param>
    public FuenteIqNoRecuperableException(string mensaje) : base(mensaje)
    {
    }
}

/// <summary>
/// Base de las fuentes IQ por red o por proceso: ejecuta una sesion de lectura y, si se corta, reintenta con espera creciente (1, 2, 4...
/// hasta un tope) mostrando el motivo (Art. 19). Una sesion que llego a entregar datos reinicia la espera.
/// </summary>
public abstract class FuenteIqConReintentos : IFuenteIq
{
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly TimeSpan _esperaInicial;
    private readonly TimeSpan _esperaMaxima;
    private readonly TimeProvider _reloj;
    private readonly List<TimeSpan> _esperas = new();
    private readonly object _cerrojoCiclo = new();
    private CancellationTokenSource? _cancelacion;
    private Task? _tarea;
    private long _erroresDeSuscriptores;
    private long _secuencia;
    private volatile bool _sesionConDatos;
    private double _frecuenciaHz;
    private double _tasaHz;

    /// <inheritdoc />
    public string Nombre { get; }

    /// <inheritdoc />
    public EstadoFuenteIq Estado { get; private set; } = EstadoFuenteIq.Desconectada;

    /// <inheritdoc />
    public string? UltimoMotivo { get; private set; }

    /// <inheritdoc />
    public double TasaHz => _tasaHz;

    /// <inheritdoc />
    public double FrecuenciaCentralHz => _frecuenciaHz;

    /// <inheritdoc />
    public virtual bool AdmiteCambiarFrecuencia => true;

    /// <summary>Esperas aplicadas hasta ahora entre reintentos (diagnostico y pruebas).</summary>
    public IReadOnlyList<TimeSpan> EsperasAplicadas
    {
        get
        {
            lock (_esperas)
            {
                return _esperas.ToArray();
            }
        }
    }

    /// <summary>Veces que un suscriptor de <see cref="BloqueRecibido"/> lanzo una excepcion (se aisla: no corta la lectura ni a los demas suscriptores).</summary>
    public long ErroresDeSuscriptores => Interlocked.Read(ref _erroresDeSuscriptores);

    /// <inheritdoc />
    public event Action<BloqueIq>? BloqueRecibido;

    /// <inheritdoc />
    public event Action<CambioEstadoFuenteIq>? EstadoCambiado;

    /// <summary>Crea la fuente.</summary>
    /// <param name="nombre">Nombre legible.</param>
    /// <param name="tasaHz">Tasa de muestreo inicial.</param>
    /// <param name="frecuenciaHz">Frecuencia central inicial.</param>
    /// <param name="esperar">Funcion de espera (null = <see cref="Task.Delay(TimeSpan, CancellationToken)"/>; las pruebas la sustituyen).</param>
    /// <param name="esperaInicial">Primera espera (1 s por defecto).</param>
    /// <param name="esperaMaxima">Tope de la espera (30 s por defecto).</param>
    /// <param name="reloj">Reloj inyectable (por defecto el del sistema); permite tests con reloj fijo.</param>
    protected FuenteIqConReintentos(string nombre, double tasaHz, double frecuenciaHz, Func<TimeSpan, CancellationToken, Task>? esperar = null, TimeSpan? esperaInicial = null, TimeSpan? esperaMaxima = null, TimeProvider? reloj = null)
    {
        _reloj = reloj ?? TimeProvider.System;
        Nombre = nombre;
        _tasaHz = tasaHz;
        _frecuenciaHz = frecuenciaHz;
        _esperar = esperar ?? Task.Delay;
        _esperaInicial = esperaInicial ?? TimeSpan.FromSeconds(1);
        _esperaMaxima = esperaMaxima ?? TimeSpan.FromSeconds(30);
    }

    /// <summary>Una sesion: conecta y lee hasta que la conexion termina (retorna) o falla (lanza).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea de la sesion.</returns>
    protected abstract Task SesionAsync(CancellationToken ct);

    /// <summary>Aplica un cambio de frecuencia a la sesion activa (enviar el comando).</summary>
    /// <param name="frecuenciaHz">Frecuencia.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    protected virtual Task AplicarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct) => Task.CompletedTask;

    /// <summary>Aplica un cambio de ganancia a la sesion activa.</summary>
    /// <param name="gananciaDb">Ganancia.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    protected virtual Task AplicarGananciaAsync(double gananciaDb, CancellationToken ct) => Task.CompletedTask;

    /// <summary>Marca la sesion como activa (primer dato recibido) y reinicia la espera de reintento.</summary>
    protected void MarcarActiva()
    {
        if (!_sesionConDatos)
        {
            _sesionConDatos = true;
            Cambiar(EstadoFuenteIq.Activa, null);
        }
    }

    /// <summary>Actualiza la tasa de la fuente.</summary>
    /// <param name="tasaHz">Nueva tasa.</param>
    protected void EstablecerTasa(double tasaHz) => _tasaHz = tasaHz;

    /// <summary>Actualiza la frecuencia central conocida.</summary>
    /// <param name="frecuenciaHz">Frecuencia.</param>
    protected void EstablecerFrecuencia(double frecuenciaHz) => _frecuenciaHz = frecuenciaHz;

    /// <summary>Entrega un bloque a los suscriptores.</summary>
    /// <param name="datos">Muestras entrelazadas.</param>
    protected void EmitirBloque(ReadOnlyMemory<float> datos)
    {
        MarcarActiva();
        Action<BloqueIq>? manejadores = BloqueRecibido;
        if (manejadores is null)
        {
            _secuencia++;
            return;
        }

        BloqueIq bloque = new(datos, _frecuenciaHz, _tasaHz, _secuencia++, _reloj.GetUtcNow());
        foreach (Delegate manejador in manejadores.GetInvocationList())
        {
            try
            {
                ((Action<BloqueIq>)manejador)(bloque);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Un suscriptor roto no debe matar el bucle de lectura (la fuente quedaria en Activa sin entregar nada) ni privar a los demas.
                Interlocked.Increment(ref _erroresDeSuscriptores);
                UltimoMotivo = $"Un suscriptor de la fuente fallo ({ex.GetType().Name}).";
            }
        }
    }

    /// <inheritdoc />
    public Task IniciarAsync(CancellationToken ct = default)
    {
        CancellationToken token;
        lock (_cerrojoCiclo)
        {
            // Dos IniciarAsync seguidos no deben arrancar dos bucles.
            if (_tarea is not null)
            {
                return Task.CompletedTask;
            }

            _cancelacion = new CancellationTokenSource();
            token = _cancelacion.Token;
            _tarea = Task.Run(() => BucleAsync(token), token);
        }

        Cambiar(EstadoFuenteIq.Conectando, null);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task DetenerAsync(CancellationToken ct = default)
    {
        CancellationTokenSource? cancelacion;
        Task? tarea;
        lock (_cerrojoCiclo)
        {
            cancelacion = _cancelacion;
            tarea = _tarea;
            _cancelacion = null;
            _tarea = null;
        }

        if (cancelacion is not null)
        {
            await cancelacion.CancelAsync().ConfigureAwait(false);
        }

        if (tarea is not null)
        {
            try
            {
                await tarea.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Parada normal.
            }
        }

        cancelacion?.Dispose();
        Cambiar(EstadoFuenteIq.Desconectada, null);
    }

    /// <inheritdoc />
    public async Task CambiarFrecuenciaAsync(double frecuenciaHz, CancellationToken ct = default)
    {
        _frecuenciaHz = frecuenciaHz;
        await AplicarFrecuenciaAsync(frecuenciaHz, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task CambiarGananciaAsync(double gananciaDb, CancellationToken ct = default) => AplicarGananciaAsync(gananciaDb, ct);

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await DetenerAsync().ConfigureAwait(false);

    private async Task BucleAsync(CancellationToken ct)
    {
        TimeSpan espera = _esperaInicial;
        string? motivoPrevio = null;
        while (!ct.IsCancellationRequested)
        {
            // Mientras se reintenta se conserva el ultimo motivo para que la interfaz lo siga mostrando.
            Cambiar(EstadoFuenteIq.Conectando, motivoPrevio);
            _sesionConDatos = false;
            string motivo;
            try
            {
                await SesionAsync(ct).ConfigureAwait(false);
                motivo = "La conexion con la fuente se cerro";
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (FuenteIqNoRecuperableException ex)
            {
                Cambiar(EstadoFuenteIq.Error, ex.Message);
                return;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Cualquier otro fallo de la sesion (IO, socket, protocolo, formato, NullReference, argumento...) se reintenta: nunca mata el bucle
                // dejando la fuente en un estado que ya no cambia.
                motivo = ex.Message;
            }

            if (ct.IsCancellationRequested)
            {
                return;
            }

            if (_sesionConDatos)
            {
                espera = _esperaInicial;
            }

            motivoPrevio = $"{motivo}. Reintento en {espera.TotalSeconds:F0} s (se comprueba que la fuente este encendida y alcanzable).";
            Cambiar(EstadoFuenteIq.Reintentando, motivoPrevio);
            lock (_esperas)
            {
                _esperas.Add(espera);
            }

            try
            {
                await _esperar(espera, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            espera = TimeSpan.FromTicks(Math.Min(espera.Ticks * 2, _esperaMaxima.Ticks));
        }
    }

    private void Cambiar(EstadoFuenteIq estado, string? motivo)
    {
        Estado = estado;
        UltimoMotivo = motivo;
        EstadoCambiado?.Invoke(new CambioEstadoFuenteIq(estado, motivo));
    }
}
