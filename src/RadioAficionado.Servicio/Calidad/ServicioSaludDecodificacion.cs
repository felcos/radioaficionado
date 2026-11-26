using RadioAficionado.Aplicacion.Calidad;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Servicio.Servicios;

namespace RadioAficionado.Servicio.Calidad;

/// <summary>
/// Vigila la salud de la decodificacion en vivo: cuenta los mensajes de cada periodo de 15 s y los compara con la media del propio usuario
/// en esa banda y hora. Si cae por debajo de la mitad durante tres periodos seguidos, guarda un aviso con las causas habituales.
/// </summary>
public sealed class ServicioSaludDecodificacion : BackgroundService
{
    private const int MaximoAvisos = 20;

    private readonly IRegistroDecodificadores _registro;
    private readonly Func<bool> _capturando;
    private readonly Func<string> _banda;
    private readonly ILogger<ServicioSaludDecodificacion> _logger;
    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();
    private readonly List<(DateTimeOffset Cuando, AvisoSalud Aviso)> _avisos = new();
    private int _mensajesPeriodo;
    private long _periodoActual = -1;

    /// <summary>Crea el vigilante.</summary>
    /// <param name="registro">Registro de decodificadores.</param>
    /// <param name="estado">Estado de operacion (banda y captura de audio); puede ser nulo si se indican las dos funciones.</param>
    /// <param name="monitor">Monitor de salud compartido.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="reloj">Reloj (opcional).</param>
    /// <param name="capturando">Funcion que dice si hay audio capturandose (por defecto, la del estado de operacion).</param>
    /// <param name="banda">Funcion con la banda actual (por defecto, la del estado de operacion).</param>
    public ServicioSaludDecodificacion(
        IRegistroDecodificadores registro,
        ServicioEstadoOperacion? estado,
        MonitorSaludDecodificacion monitor,
        ILogger<ServicioSaludDecodificacion> logger,
        TimeProvider? reloj = null,
        Func<bool>? capturando = null,
        Func<string>? banda = null)
    {
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        if (estado is null && (capturando is null || banda is null))
        {
            throw new ArgumentNullException(nameof(estado));
        }

        _capturando = capturando ?? (() => estado!.AudioCapturando);
        _banda = banda ?? (() => estado!.BandaActual);
        Monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Monitor de salud con las medias por banda y hora.</summary>
    public MonitorSaludDecodificacion Monitor { get; }

    /// <summary>Avisos recientes, del mas nuevo al mas antiguo.</summary>
    /// <returns>Avisos con su fecha.</returns>
    public IReadOnlyList<(DateTimeOffset Cuando, AvisoSalud Aviso)> AvisosRecientes()
    {
        lock (_bloqueo)
        {
            return _avisos.OrderByDescending(a => a.Cuando).ToList();
        }
    }

    /// <summary>Cierra el periodo en curso si ya paso a otro (se llama cada segundo; publico para pruebas).</summary>
    /// <param name="ahora">Instante actual.</param>
    public void Tic(DateTimeOffset ahora)
    {
        long periodo = ahora.ToUnixTimeSeconds() / 15;
        int mensajes;
        lock (_bloqueo)
        {
            if (_periodoActual < 0)
            {
                _periodoActual = periodo;
                return;
            }

            if (periodo == _periodoActual)
            {
                return;
            }

            mensajes = _mensajesPeriodo;
            _mensajesPeriodo = 0;
            _periodoActual = periodo;
        }

        if (!_capturando())
        {
            return;
        }

        DateTimeOffset cerrado = ahora.AddSeconds(-1);
        AvisoSalud? aviso = Monitor.RegistrarPeriodo(_banda(), cerrado.UtcDateTime.Hour, mensajes);
        if (aviso is not null)
        {
            lock (_bloqueo)
            {
                _avisos.Add((ahora, aviso));
                if (_avisos.Count > MaximoAvisos)
                {
                    _avisos.RemoveAt(0);
                }
            }

            _logger.LogWarning("Salud de la decodificacion baja en {Banda} a las {Hora} UTC: {Actual} mensajes frente a una media de {Media}.", aviso.Banda, aviso.HoraUtc, aviso.Actual, aviso.Media);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        List<(IDecodificadorDigital Decodificador, EventHandler<MensajeDecodificado> Manejador)> suscripciones = new();
        foreach (IDecodificadorDigital decodificador in _registro.ObtenerTodos())
        {
            EventHandler<MensajeDecodificado> manejador = (_, _) =>
            {
                lock (_bloqueo)
                {
                    _mensajesPeriodo++;
                }
            };
            decodificador.MensajeDecodificadoRecibido += manejador;
            suscripciones.Add((decodificador, manejador));
        }

        try
        {
            using PeriodicTimer temporizador = new(TimeSpan.FromSeconds(1), _reloj);
            while (await temporizador.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                Tic(_reloj.GetUtcNow());
            }
        }
        catch (OperationCanceledException)
        {
            // Parada ordenada.
        }
        finally
        {
            foreach ((IDecodificadorDigital d, EventHandler<MensajeDecodificado> m) in suscripciones)
            {
                d.MensajeDecodificadoRecibido -= m;
            }
        }
    }
}

/// <summary>Registro en DI de la calidad de decodificadores.</summary>
public static class ConfiguracionCalidadServicio
{
    /// <summary>Registra el servicio de calidad, el monitor de salud y el vigilante.</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c> para la carpeta de datos).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarCalidadDecodificadores(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");

        servicios.AddSingleton<MonitorSaludDecodificacion>();
        servicios.AddSingleton(sp => new ServicioCalidad(
            sp.GetRequiredService<IRegistroDecodificadores>(),
            carpeta,
            sp.GetRequiredService<ILogger<ServicioCalidad>>(),
            sp.GetService<RadioAficionado.Dominio.Satelites.IComprobadorRelojSistema>()));
        servicios.AddSingleton<ServicioSaludDecodificacion>();
        servicios.AddHostedService(sp => sp.GetRequiredService<ServicioSaludDecodificacion>());
        return servicios;
    }
}
