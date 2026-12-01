using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using RadioAficionado.Aplicacion.Sdr;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.Infraestructura.Sdr;
using RadioAficionado.Nativo.ModosDigitales.Multiflujo;
using RadioAficionado.Nativo.Sdr;
using RadioAficionado.Servicio.Hubs;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Sdr;

/// <summary>Peticion para elegir la fuente de senal del SDR.</summary>
/// <param name="Tipo">Tipo de fuente.</param>
/// <param name="Host">Servidor (rtl_tcp, TCI, HPSDR).</param>
/// <param name="Puerto">Puerto.</param>
/// <param name="Dispositivo">Argumentos del dispositivo SoapySDR (por ejemplo <c>driver=rtlsdr</c>).</param>
/// <param name="Ruta">Ruta del archivo de grabacion.</param>
/// <param name="Ejecutable">Programa externo (solo de la lista permitida).</param>
/// <param name="Argumentos">Argumentos con marcadores {frecuencia}, {tasa} y {ganancia}.</param>
/// <param name="TasaHz">Tasa de muestreo.</param>
/// <param name="FrecuenciaHz">Frecuencia central.</param>
/// <param name="GananciaDb">Ganancia.</param>
/// <param name="Ppm">Correccion de desvio en ppm.</param>
/// <param name="ConversorHz">Oscilador local del conversor externo.</param>
public sealed record SolicitudFuenteSdr(
    TipoFuenteSdr Tipo,
    string? Host = null,
    int? Puerto = null,
    string? Dispositivo = null,
    string? Ruta = null,
    string? Ejecutable = null,
    string? Argumentos = null,
    double? TasaHz = null,
    double? FrecuenciaHz = null,
    double? GananciaDb = null,
    double Ppm = 0,
    double ConversorHz = 0);

/// <summary>Resumen del estado del SDR para las pantallas.</summary>
/// <param name="Conectado">True si hay una fuente.</param>
/// <param name="Fuente">Nombre de la fuente.</param>
/// <param name="Tipo">Tipo.</param>
/// <param name="Estado">Estado de la fuente.</param>
/// <param name="Motivo">Causa y accion si hay error o reintento.</param>
/// <param name="FrecuenciaCentralHz">Centro real.</param>
/// <param name="TasaHz">Tasa.</param>
/// <param name="Canales">Receptores virtuales.</param>
/// <param name="Motor">Estadisticas del motor.</param>
/// <param name="Grabando">True si se graba la senal.</param>
/// <param name="RutaGrabacion">Archivo de la grabacion en curso o ultimo.</param>
/// <param name="CircularSegundos">Segundos del historial circular (0 si esta apagado).</param>
/// <param name="Invitados">Invitados conectados.</param>
/// <param name="EstacionDisponible">True si el reparto a invitados esta activo.</param>
/// <param name="Reproduccion">Estado de la reproduccion si la fuente es un archivo.</param>
public sealed record EstadoSdrDto(
    bool Conectado,
    string? Fuente,
    string? Tipo,
    string Estado,
    string? Motivo,
    double FrecuenciaCentralHz,
    double TasaHz,
    IReadOnlyList<CanalSdrDto> Canales,
    EstadisticasMotorSdr Motor,
    bool Grabando,
    string? RutaGrabacion,
    double CircularSegundos,
    int Invitados,
    bool EstacionDisponible,
    ReproduccionSdrDto? Reproduccion);

/// <summary>Un receptor virtual para las pantallas.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Configuracion">Configuracion.</param>
/// <param name="NivelDbfs">Nivel del canal.</param>
/// <param name="SilenciadorAbierto">Si el silenciador deja pasar el audio.</param>
public sealed record CanalSdrDto(int Id, ConfiguracionCanalReceptor Configuracion, double NivelDbfs, bool SilenciadorAbierto);

/// <summary>Estado de la reproduccion de un archivo.</summary>
/// <param name="DuracionS">Duracion.</param>
/// <param name="PosicionS">Posicion.</param>
/// <param name="Pausada">True si esta en pausa.</param>
/// <param name="Incompleto">True si el archivo estaba incompleto.</param>
public sealed record ReproduccionSdrDto(double DuracionS, double PosicionS, bool Pausada, bool Incompleto);

/// <summary>Linea de espectro para el navegador del propietario.</summary>
/// <param name="Magnitudes">Magnitudes en bytes (0 a 255 entre -120 y 0 dB).</param>
/// <param name="ResolucionHz">Resolucion por bin.</param>
/// <param name="FrecuenciaMinHz">Frecuencia del primer bin.</param>
/// <param name="CentroHz">Frecuencia central.</param>
public sealed record EspectroLocalSdrDto(byte[] Magnitudes, double ResolucionHz, double FrecuenciaMinHz, double CentroHz);

/// <summary>Audio demodulado para el navegador del propietario (PCM de 16 bits mono, little endian).</summary>
/// <param name="CanalId">Canal.</param>
/// <param name="Pcm16">Muestras.</param>
/// <param name="TasaHz">Tasa.</param>
public sealed record AudioLocalSdrDto(int CanalId, byte[] Pcm16, int TasaHz);

/// <summary>Excepcion de la API del SDR con el codigo HTTP que corresponde.</summary>
public sealed class SdrException : Exception
{
    /// <summary>Codigo HTTP equivalente.</summary>
    public int Codigo { get; }

    /// <summary>Codigo estable del mensaje (<c>sdr_*</c>), independiente del idioma del texto; el cliente lo traduce.</summary>
    public string CodigoMensaje { get; }

    /// <summary>Crea la excepcion.</summary>
    /// <param name="codigo">Codigo HTTP.</param>
    /// <param name="mensaje">Motivo (causa y accion recomendada).</param>
    /// <param name="codigoMensaje">Codigo estable del mensaje; si es nulo o vacio se infiere del texto y del codigo HTTP.</param>
    public SdrException(int codigo, string mensaje, string? codigoMensaje = null) : base(mensaje)
    {
        Codigo = codigo;
        CodigoMensaje = string.IsNullOrWhiteSpace(codigoMensaje) ? CodigosSdr.Inferir(codigo, mensaje) : codigoMensaje;
    }
}

/// <summary>
/// Tabla de codigos estables de mensaje del SDR. El texto libre del Servicio sigue en espanol; el cliente (Escritorio) traduce
/// <c>Err_{codigo}</c> en su idioma. Un mensaje dinamico sin entrada cae a un codigo generico por estado HTTP.
/// </summary>
public static class CodigosSdr
{
    private static readonly (string Prefijo, string Codigo)[] _porPrefijo =
    [
        ("No hay fuente de senal", "sdr_sin_fuente"),
        ("Esta fuente no permite cambiar la frecuencia", "sdr_frecuencia_fija"),
        ("FrecuenciaHz", "sdr_frecuencia_fuera_rango"),
        ("GananciaDb", "sdr_ganancia_fuera_rango"),
        ("Ppm", "sdr_ppm_fuera_rango"),
        ("No encontrado", "sdr_no_encontrado"),
        ("Ya se esta grabando el audio", "sdr_ya_grabando_audio"),
        ("Ya se esta grabando", "sdr_ya_grabando"),
        ("Segundos", "sdr_segundos_maximo"),
        ("El historial circular", "sdr_circular_inactivo"),
        ("La fuente actual no es un archivo", "sdr_fuente_no_archivo"),
        ("Accion", "sdr_accion_invalida"),
        ("Minutos", "sdr_minutos_fuera_rango"),
        ("Host: indique", "sdr_hpsdr_sin_host"),
        ("TasaHz", "sdr_hpsdr_tasa"),
        ("Ejecutable", "sdr_ejecutable_no_permitido"),
        ("Argumentos", "sdr_argumentos_invalidos"),
        ("Ruta", "sdr_ruta_inexistente"),
        ("Tipo de fuente", "sdr_tipo_fuente_invalido"),
        ("Host: nombre", "sdr_host_invalido"),
        ("Puerto", "sdr_puerto_invalido"),
        ("ModoDecodificador", "sdr_modo_decodificador"),
        ("Ya hay un receptor virtual", "sdr_decodificador_ocupado"),
        ("Rango o paso", "sdr_rango_paso_invalido"),
        ("Texto: vacio", "sdr_texto_invalido"),
        ("La memoria necesita", "sdr_memoria_invalida"),
        ("El perfil necesita", "sdr_perfil_invalido"),
    ];

    /// <summary>Codigos que el cliente debe saber traducir (los de la tabla mas los genericos por estado HTTP).</summary>
    public static IReadOnlyList<string> Todos { get; } =
        _porPrefijo.Select(e => e.Codigo)
            .Concat(["sdr_peticion_invalida", "sdr_conflicto", "sdr_error"])
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>Infiere el codigo estable de un mensaje.</summary>
    /// <param name="estadoHttp">Codigo HTTP.</param>
    /// <param name="mensaje">Texto libre.</param>
    /// <returns>Codigo <c>sdr_*</c>.</returns>
    public static string Inferir(int estadoHttp, string? mensaje)
    {
        if (!string.IsNullOrWhiteSpace(mensaje))
        {
            foreach ((string prefijo, string codigo) in _porPrefijo)
            {
                if (mensaje.StartsWith(prefijo, StringComparison.Ordinal))
                {
                    return codigo;
                }
            }
        }

        return estadoHttp switch
        {
            400 => "sdr_peticion_invalida",
            404 => "sdr_no_encontrado",
            409 => "sdr_conflicto",
            503 => "sdr_sin_fuente",
            _ => "sdr_error",
        };
    }
}

/// <summary>
/// Dueno del SDR en el Servicio de casa: elige la fuente, corrige la frecuencia, gestiona los receptores virtuales, graba y reproduce,
/// explora, reparte espectro y audio al navegador del propietario y a los invitados, y envia el audio a los decodificadores. Solo recepcion:
/// no usa el coordinador de PTT.
/// </summary>
public sealed class ServicioSdr : IHostedService, IAsyncDisposable
{
    private static readonly string[] _ejecutablesPermitidos = { "rtl_sdr", "rx_sdr", "hackrf_transfer", "airspy_rx", "sdrplay_rx" };

    private readonly MotorReceptores _motor;
    private readonly IReceptorSdr _receptorSoapy;
    private readonly IProveedorInvitacionesSdr _invitaciones;
    private readonly ServicioComparticionSdr _comparticion;
    private readonly PoliticaComparticionSdr _politica;
    private readonly AlmacenMemoriasSdr _memorias;
    private readonly RepositorioPerfilesSdr _perfiles;
    private readonly IHubContext<HubSdr, IClienteHubSdr> _hub;
    private readonly ClienteRelaySignalR? _relay;
    private readonly IRegistroDecodificadores? _decodificadores;
    private readonly ILogger<ServicioSdr> _logger;
    private readonly string _carpetaGrabaciones;
    private readonly object _bloqueo = new();
    private readonly ConcurrentDictionary<int, GrabadorAudioDemodulado> _grabadoresAudio = new();
    private readonly ConcurrentDictionary<int, CanalDecodificacion> _canalesDecodificacion = new();
    private readonly ConcurrentDictionary<string, long> _ultimoEspectroPorConexion = new();
    private readonly ConcurrentDictionary<int, Remuestreador8k> _remuestreadoresInvitado = new();
    private IFuenteIq? _fuente;
    private FuenteIqConCorreccion? _corregida;
    private TipoFuenteSdr? _tipo;
    private IGrabadorIq? _grabador;
    private string? _rutaGrabacion;
    private GrabadorCircular? _circular;
    private CancellationTokenSource? _exploracion;
    private Task? _tareaTick;
    private CancellationTokenSource? _paradaTick;
    private long _ultimoEspectroLocalTicks;
    private int _avisoParadaGrabacionEnviado;
    private bool _activo;

    /// <summary>Periodo del tick que expira sesiones de invitados y publica el estado (1 s; las pruebas lo acortan).</summary>
    public TimeSpan IntervaloTick { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Carpeta donde se guardan las grabaciones.</summary>
    public string CarpetaGrabaciones => _carpetaGrabaciones;

    /// <summary>Se decodifico un mensaje del audio de un receptor virtual.</summary>
    public event Action<int, MensajeDecodificado>? MensajeDecodificado;

    /// <summary>Crea el servicio.</summary>
    public ServicioSdr(
        MotorReceptores motor,
        IReceptorSdr receptorSoapy,
        IProveedorInvitacionesSdr invitaciones,
        ServicioComparticionSdr comparticion,
        PoliticaComparticionSdr politica,
        AlmacenMemoriasSdr memorias,
        RepositorioPerfilesSdr perfiles,
        IHubContext<HubSdr, IClienteHubSdr> hub,
        ILogger<ServicioSdr> logger,
        string carpetaGrabaciones,
        ClienteRelaySignalR? relay = null,
        IRegistroDecodificadores? decodificadores = null,
        IDxCluster? dxCluster = null)
    {
        _motor = motor;
        _receptorSoapy = receptorSoapy;
        _invitaciones = invitaciones;
        _comparticion = comparticion;
        _politica = politica;
        _memorias = memorias;
        _perfiles = perfiles;
        _hub = hub;
        _logger = logger;
        _carpetaGrabaciones = carpetaGrabaciones;
        _relay = relay;
        _decodificadores = decodificadores;
        _motor.AudioProducido += AlProducirAudio;
        _motor.EspectroGenerado += AlGenerarEspectro;
        _motor.Aviso += texto => _ = _hub.Clients.All.Aviso(texto);
        _comparticion.SesionCerrada += AlCerrarSesion;
        _relay?.AgregarRegistrador(RegistrarManejadoresRelay);
        if (dxCluster is not null)
        {
            // Un spot de DX dentro del ancho capturado guarda el historial circular (si esta activo) sin intervencion.
            dxCluster.SpotRecibido += async (_, spot) =>
            {
                try
                {
                    await AlSpotAsync(spot.Frecuencia.Hz, spot.Dx.ToString()).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or SdrException)
                {
                    _logger.LogWarning(ex, "No se pudo guardar el historial circular tras un spot.");
                }
            };
        }
    }

    /// <summary>Memorias de frecuencias.</summary>
    public AlmacenMemoriasSdr Memorias => _memorias;

    /// <summary>Perfiles.</summary>
    public RepositorioPerfilesSdr Perfiles => _perfiles;

    /// <summary>Politica de comparticion.</summary>
    public PoliticaComparticionSdr Politica => _politica;

    /// <summary>Servicio de invitados.</summary>
    public ServicioComparticionSdr Comparticion => _comparticion;

    /// <summary>Proveedor de invitaciones.</summary>
    public IProveedorInvitacionesSdr Invitaciones => _invitaciones;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _activo = true;
        _paradaTick = new CancellationTokenSource();
        CancellationToken ct = _paradaTick.Token;
        _tareaTick = Task.Run(async () =>
        {
            using PeriodicTimer reloj = new(IntervaloTick);
            try
            {
                while (await reloj.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    await EjecutarTickAsync().ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Parada normal.
            }
        }, ct);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Una pasada del tick. Cada paso se protege por separado: un fallo del hub no debe impedir que caduquen las sesiones y cuotas
    /// de los invitados, ni matar el bucle (si la tarea termina, nadie la observa y el tick desaparece en silencio).
    /// </summary>
    public async Task EjecutarTickAsync()
    {
        try
        {
            _comparticion.Tick();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fallo al caducar las sesiones de invitados del SDR; se reintenta en el siguiente tick.");
        }

        try
        {
            await _hub.Clients.All.Estado(Estado()).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo publicar el estado del SDR; se reintenta en el siguiente tick.");
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _activo = false;
        _comparticion.CerrarTodas("Estacion no disponible.");
        if (_paradaTick is not null)
        {
            await _paradaTick.CancelAsync().ConfigureAwait(false);
        }

        if (_tareaTick is not null)
        {
            try
            {
                await _tareaTick.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Parada normal.
            }
        }

        await DesconectarAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await StopAsync(CancellationToken.None).ConfigureAwait(false);

    /// <summary>Estado actual del SDR.</summary>
    /// <returns>Estado para las pantallas.</returns>
    public EstadoSdrDto Estado()
    {
        IFuenteIq? fuente = _fuente;
        IFuenteIqReproducible? reproduccion = fuente is FuenteIqConCorreccion c ? c.Interna as IFuenteIqReproducible : fuente as IFuenteIqReproducible;
        return new EstadoSdrDto(
            fuente is not null,
            fuente?.Nombre,
            _tipo?.ToString(),
            (fuente?.Estado ?? EstadoFuenteIq.Desconectada).ToString(),
            fuente?.UltimoMotivo,
            fuente?.FrecuenciaCentralHz ?? 0,
            fuente?.TasaHz ?? 0,
            _motor.Canales.Select(c2 => new CanalSdrDto(c2.Id, c2.Configuracion, c2.NivelDbfs, c2.SilenciadorAbierto)).ToList(),
            _motor.Estadisticas(),
            _grabador?.Grabando == true,
            _rutaGrabacion,
            _circular?.SegundosDisponibles ?? 0,
            _comparticion.Sesiones.Count,
            _comparticion.EstacionDisponible,
            reproduccion is null ? null : new ReproduccionSdrDto(reproduccion.Duracion.TotalSeconds, reproduccion.Posicion.TotalSeconds, reproduccion.Estado == EstadoFuenteIq.Pausada, reproduccion.ArchivoIncompleto));
    }

    /// <summary>Elige y arranca una fuente de senal (sustituye a la anterior; los receptores virtuales se conservan).</summary>
    /// <param name="solicitud">Fuente deseada.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Estado resultante.</returns>
    public async Task<EstadoSdrDto> ConectarAsync(SolicitudFuenteSdr solicitud, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        IFuenteIq nueva = Construir(solicitud);
        await DesconectarFuenteAsync().ConfigureAwait(false);
        CorreccionFrecuenciaSdr correccion = new(solicitud.Ppm, solicitud.ConversorHz);
        FuenteIqConCorreccion corregida = new(nueva, correccion);
        lock (_bloqueo)
        {
            _fuente = corregida;
            _corregida = corregida;
            _tipo = solicitud.Tipo;
            _remuestreadoresInvitado.Clear();
        }

        _motor.AsignarFuente(corregida);
        corregida.BloqueRecibido += AlRecibirBloque;
        corregida.EstadoCambiado += c => _ = _hub.Clients.All.Estado(Estado());
        await corregida.IniciarAsync(ct).ConfigureAwait(false);
        if (solicitud.GananciaDb is double ganancia)
        {
            await corregida.CambiarGananciaAsync(ganancia, ct).ConfigureAwait(false);
        }

        _comparticion.EstablecerDisponibilidad(true);
        return Estado();
    }

    /// <summary>Detiene la fuente actual y cierra grabaciones, exploracion y reparto.</summary>
    /// <returns>Tarea.</returns>
    public async Task DesconectarAsync()
    {
        DetenerExploracion();
        DetenerGrabacionInterna();
        foreach (GrabadorAudioDemodulado g in _grabadoresAudio.Values)
        {
            g.Detener();
        }

        _grabadoresAudio.Clear();
        await DesconectarFuenteAsync().ConfigureAwait(false);
        foreach (CanalDecodificacion cd in _canalesDecodificacion.Values)
        {
            await cd.DisposeAsync().ConfigureAwait(false);
        }

        _canalesDecodificacion.Clear();
        _comparticion.EstablecerDisponibilidad(false, "Estacion no disponible.");
    }

    /// <summary>Cambia la frecuencia central de la fuente.</summary>
    /// <param name="frecuenciaHz">Frecuencia real.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task CambiarFrecuenciaCentralAsync(double frecuenciaHz, CancellationToken ct = default)
    {
        IFuenteIq fuente = _fuente ?? throw new SdrException(503, "No hay fuente de senal: conecte un receptor o abra una grabacion.");
        if (!fuente.AdmiteCambiarFrecuencia)
        {
            throw new SdrException(409, "Esta fuente no permite cambiar la frecuencia central.");
        }

        if (frecuenciaHz < 1_000 || frecuenciaHz > 12_000_000_000)
        {
            throw new SdrException(400, "FrecuenciaHz: fuera de rango.");
        }

        await fuente.CambiarFrecuenciaAsync(frecuenciaHz, ct).ConfigureAwait(false);
    }

    /// <summary>Cambia la ganancia de la fuente.</summary>
    /// <param name="gananciaDb">Ganancia en dB.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task CambiarGananciaAsync(double gananciaDb, CancellationToken ct = default)
    {
        IFuenteIq fuente = _fuente ?? throw new SdrException(503, "No hay fuente de senal.");
        if (gananciaDb < 0 || gananciaDb > 100)
        {
            throw new SdrException(400, "GananciaDb: debe estar entre 0 y 100.");
        }

        await fuente.CambiarGananciaAsync(gananciaDb, ct).ConfigureAwait(false);
    }

    /// <summary>Cambia la correccion de desvio y de conversor.</summary>
    /// <param name="correccion">Correccion.</param>
    public void CambiarCorreccion(CorreccionFrecuenciaSdr correccion)
    {
        FuenteIqConCorreccion f = _corregida ?? throw new SdrException(503, "No hay fuente de senal.");
        if (Math.Abs(correccion.Ppm) > 500)
        {
            throw new SdrException(400, "Ppm: debe estar entre -500 y 500.");
        }

        f.Correccion = correccion;
    }

    /// <summary>Crea un receptor virtual.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <returns>Canal creado.</returns>
    public async Task<CanalSdrDto> CrearCanalAsync(ConfiguracionCanalReceptor configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        if ((configuracion.Destinos & DestinoAudioSdr.Decodificador) != 0)
        {
            ComprobarDecodificador(configuracion);
        }

        try
        {
            ICanalReceptor canal = _motor.CrearCanal(configuracion);
            if ((configuracion.Destinos & DestinoAudioSdr.Decodificador) != 0)
            {
                await PrepararDecodificadorAsync(canal.Id, configuracion).ConfigureAwait(false);
            }

            await _hub.Clients.All.Estado(Estado()).ConfigureAwait(false);
            return new CanalSdrDto(canal.Id, canal.Configuracion, canal.NivelDbfs, canal.SilenciadorAbierto);
        }
        catch (MotorSdrException ex)
        {
            throw new SdrException(ex.EsConflicto ? 409 : 400, ex.Message);
        }
    }

    /// <summary>Cambia la configuracion de un receptor virtual.</summary>
    /// <param name="id">Canal.</param>
    /// <param name="configuracion">Nueva configuracion.</param>
    public void ActualizarCanal(int id, ConfiguracionCanalReceptor configuracion)
    {
        try
        {
            _motor.ActualizarCanal(id, configuracion);
        }
        catch (MotorSdrException ex)
        {
            throw new SdrException(ex.EsConflicto ? 409 : 400, ex.Message);
        }
        catch (KeyNotFoundException)
        {
            throw new SdrException(404, "No encontrado.");
        }
    }

    /// <summary>Elimina un receptor virtual y libera sus recursos.</summary>
    /// <param name="id">Canal.</param>
    /// <returns>True si existia.</returns>
    public async Task<bool> EliminarCanalAsync(int id)
    {
        bool quitado = _motor.EliminarCanal(id);
        if (_grabadoresAudio.TryRemove(id, out GrabadorAudioDemodulado? g))
        {
            g.Detener();
        }

        if (_canalesDecodificacion.TryRemove(id, out CanalDecodificacion? cd))
        {
            await cd.DisposeAsync().ConfigureAwait(false);
        }

        _remuestreadoresInvitado.TryRemove(id, out _);
        return quitado;
    }

    /// <summary>Estima el espacio de una grabacion y si el disco alcanza para una hora.</summary>
    /// <param name="formato">Formato de archivo.</param>
    /// <returns>Estimacion.</returns>
    public EstimacionEspacioGrabacion EstimarGrabacion(FormatoArchivoIq formato)
    {
        IFuenteIq fuente = _fuente ?? throw new SdrException(503, "No hay fuente de senal.");
        Directory.CreateDirectory(_carpetaGrabaciones);
        int bytes = formato == FormatoArchivoIq.SigMf ? 8 : 4;
        return EstimadorEspacioGrabacion.Estimar(fuente.TasaHz, bytes, EstimadorEspacioGrabacion.LibresEn(_carpetaGrabaciones));
    }

    /// <summary>Empieza a grabar la senal completa.</summary>
    /// <param name="formato">Formato.</param>
    /// <param name="descripcion">Descripcion opcional.</param>
    /// <returns>Ruta del archivo de datos.</returns>
    public string IniciarGrabacion(FormatoArchivoIq formato, string? descripcion = null)
    {
        IFuenteIq fuente = _fuente ?? throw new SdrException(503, "No hay fuente de senal.");
        lock (_bloqueo)
        {
            if (_grabador?.Grabando == true)
            {
                throw new SdrException(409, "Ya se esta grabando.");
            }

            Directory.CreateDirectory(_carpetaGrabaciones);
            IGrabadorIq grabador = formato == FormatoArchivoIq.SigMf ? new GrabadorIqSigMf() : new GrabadorIqWav(false);
            string nombre = $"sdr-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{(long)fuente.FrecuenciaCentralHz}";
            try
            {
                grabador.Iniciar(Path.Combine(_carpetaGrabaciones, nombre), new MetadatosGrabacionIq(fuente.FrecuenciaCentralHz, fuente.TasaHz, DateTimeOffset.UtcNow, descripcion, fuente.Nombre));
            }
            catch (IOException ex)
            {
                throw new SdrException(409, ex.Message);
            }

            _grabador = grabador;
            Interlocked.Exchange(ref _avisoParadaGrabacionEnviado, 0);
            _rutaGrabacion = formato == FormatoArchivoIq.SigMf ? Path.Combine(_carpetaGrabaciones, nombre + ".sigmf-meta") : Path.Combine(_carpetaGrabaciones, nombre + ".wav");
            return _rutaGrabacion;
        }
    }

    /// <summary>Detiene la grabacion de senal.</summary>
    /// <returns>Resultado (con el motivo si se paro sola).</returns>
    public ResultadoGrabacionIq? DetenerGrabacion()
    {
        lock (_bloqueo)
        {
            return DetenerGrabacionInterna();
        }
    }

    /// <summary>Empieza a grabar el audio demodulado de un receptor virtual.</summary>
    /// <param name="canalId">Canal.</param>
    /// <returns>Ruta del WAV.</returns>
    public string IniciarGrabacionAudio(int canalId)
    {
        ICanalReceptor canal = _motor.Canales.FirstOrDefault(c => c.Id == canalId) ?? throw new SdrException(404, "No encontrado.");
        Directory.CreateDirectory(_carpetaGrabaciones);
        string ruta = Path.Combine(_carpetaGrabaciones, $"audio-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{canalId}.wav");
        GrabadorAudioDemodulado grabador = new();
        if (!_grabadoresAudio.TryAdd(canalId, grabador))
        {
            throw new SdrException(409, "Ya se esta grabando el audio de ese receptor.");
        }

        grabador.Iniciar(ruta, canal.Configuracion.TasaAudioHz);
        ActualizarCanal(canalId, canal.Configuracion with { Destinos = canal.Configuracion.Destinos | DestinoAudioSdr.Grabacion });
        return ruta;
    }

    /// <summary>Detiene la grabacion de audio de un receptor.</summary>
    /// <param name="canalId">Canal.</param>
    /// <returns>True si se estaba grabando.</returns>
    public bool DetenerGrabacionAudio(int canalId)
    {
        if (!_grabadoresAudio.TryRemove(canalId, out GrabadorAudioDemodulado? g))
        {
            return false;
        }

        g.Detener();
        ICanalReceptor? canal = _motor.Canales.FirstOrDefault(c => c.Id == canalId);
        if (canal is not null)
        {
            ActualizarCanal(canalId, canal.Configuracion with { Destinos = canal.Configuracion.Destinos & ~DestinoAudioSdr.Grabacion });
        }

        return true;
    }

    /// <summary>Activa el historial circular de la senal.</summary>
    /// <param name="segundos">Segundos a conservar (0 lo apaga).</param>
    /// <returns>True si se recorto por el tope de memoria.</returns>
    public bool ConfigurarCircular(double segundos)
    {
        IFuenteIq fuente = _fuente ?? throw new SdrException(503, "No hay fuente de senal.");
        if (segundos <= 0)
        {
            _circular = null;
            return false;
        }

        if (segundos > 600)
        {
            throw new SdrException(400, "Segundos: maximo 600.");
        }

        _circular = new GrabadorCircular(segundos, fuente.TasaHz);
        return _circular.LimitadoPorMemoria;
    }

    /// <summary>Guarda los ultimos segundos del historial circular.</summary>
    /// <param name="segundos">Segundos a guardar.</param>
    /// <param name="motivo">Motivo (por ejemplo un spot).</param>
    /// <returns>Resultado.</returns>
    public async Task<ResultadoGrabacionIq> GuardarUltimosAsync(double segundos, string? motivo = null)
    {
        GrabadorCircular circular = _circular ?? throw new SdrException(409, "El historial circular no esta activo.");
        Directory.CreateDirectory(_carpetaGrabaciones);
        string ruta = Path.Combine(_carpetaGrabaciones, $"ultimo-{DateTime.UtcNow:yyyyMMdd-HHmmss}");
        return await circular.GuardarAsync(ruta, segundos, motivo).ConfigureAwait(false);
    }

    /// <summary>Guarda el historial circular cuando salta un aviso (spot de DX en la banda capturada).</summary>
    /// <param name="frecuenciaHz">Frecuencia del spot.</param>
    /// <param name="descripcion">Descripcion.</param>
    /// <returns>Resultado o null si no procede.</returns>
    public async Task<ResultadoGrabacionIq?> AlSpotAsync(double frecuenciaHz, string descripcion)
    {
        IFuenteIq? fuente = _fuente;
        if (_circular is null || fuente is null || Math.Abs(frecuenciaHz - fuente.FrecuenciaCentralHz) > fuente.TasaHz * 0.47)
        {
            return null;
        }

        return await GuardarUltimosAsync(_circular.SegundosSolicitados, $"Spot DX {descripcion}").ConfigureAwait(false);
    }

    /// <summary>Control de reproduccion de un archivo.</summary>
    /// <param name="accion">pausa, reanudar o saltar.</param>
    /// <param name="posicionS">Posicion para saltar.</param>
    public void ControlarReproduccion(string accion, double posicionS = 0)
    {
        IFuenteIq? fuente = _fuente;
        IFuenteIqReproducible repro = (fuente is FuenteIqConCorreccion c ? c.Interna : fuente) as IFuenteIqReproducible
            ?? throw new SdrException(409, "La fuente actual no es un archivo de grabacion.");
        switch (accion)
        {
            case "pausa":
                repro.Pausar();
                break;
            case "reanudar":
                repro.Reanudar();
                break;
            case "saltar":
                repro.Saltar(TimeSpan.FromSeconds(Math.Max(0, posicionS)));
                break;
            default:
                throw new SdrException(400, "Accion: use pausa, reanudar o saltar.");
        }
    }

    /// <summary>Lanza una exploracion de rango con un receptor virtual.</summary>
    /// <param name="configuracion">Configuracion.</param>
    public void IniciarExploracion(ConfiguracionExploracionSdr configuracion)
    {
        DetenerExploracion();
        CancellationTokenSource cts = new();
        _exploracion = cts;
        ExploradorSdr explorador = new(_motor);
        explorador.SenalEncontrada += f => _ = _hub.Clients.All.Aviso($"Senal en {f / 1e6:F4} MHz");
        _ = Task.Run(async () =>
        {
            try
            {
                await explorador.EjecutarAsync(configuracion, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Parada normal de la exploracion.
            }
            catch (Exception ex)
            {
                // Cualquier fallo (motor, fuente, argumentos) se registra y se avisa: antes el explorador desaparecia sin rastro.
                _logger.LogWarning(ex, "La exploracion del SDR termino con error.");
                await EnviarAvisoSeguroAsync(ex.Message).ConfigureAwait(false);
            }
        }, cts.Token);
    }

    /// <summary>Detiene la exploracion.</summary>
    public void DetenerExploracion()
    {
        CancellationTokenSource? cts = Interlocked.Exchange(ref _exploracion, null);
        cts?.Cancel();
        cts?.Dispose();
    }

    /// <summary>Crea una invitacion con limites (por defecto, bandas de aficionado de la region y 3 oyentes).</summary>
    /// <param name="etiqueta">Nombre.</param>
    /// <param name="minutos">Validez en minutos.</param>
    /// <param name="limites">Limites; null usa los por defecto.</param>
    /// <param name="ampliacionConfirmada">True si el propietario confirmo el aviso legal de ampliar las bandas.</param>
    /// <returns>Invitacion con token (se entrega una sola vez).</returns>
    public InvitacionCreadaSdr CrearInvitacion(string etiqueta, int minutos, LimitesComparticionSdr? limites = null, bool ampliacionConfirmada = false)
    {
        if (minutos < 1 || minutos > 43_200)
        {
            throw new SdrException(400, "Minutos: debe estar entre 1 y 43200.");
        }

        LimitesComparticionSdr l = limites ?? _politica.LimitesPorDefecto();
        ResultadoComparticionSdr ampliacion = _politica.ValidarAmpliacion(l.BandasPermitidas, ampliacionConfirmada);
        if (!ampliacion.Correcto)
        {
            throw new SdrException(409, ampliacion.Mensaje);
        }

        return _invitaciones.Crear(etiqueta, TimeSpan.FromMinutes(minutos), l);
    }

    private void RegistrarManejadoresRelay(Microsoft.AspNetCore.SignalR.Client.HubConnection conexion)
    {
        conexion.On<UnirseSdrDto>("UnirseSdr", dto =>
        {
            (ResultadoComparticionSdr r, SesionInvitadoSdr? sesion) = _comparticion.Unirse(dto.Token, dto.IdConexion, dto.BajaTasa);
            _ = _relay!.InvocarAsync("ReportarResultadoSdr", new ResultadoSdrDto(dto.IdConexion, sesion?.Id, r.Codigo, r.Mensaje, r.Aviso));
        });
        conexion.On<ComandoSdrDto>("ComandoSdr", dto =>
        {
            SesionInvitadoSdr? sesion = _comparticion.Sesiones.FirstOrDefault(s => s.Id == dto.IdSesion && s.IdConexion == dto.IdConexion);
            ResultadoComparticionSdr r = sesion is null
                ? new ResultadoComparticionSdr(401, "No autorizado.")
                : _comparticion.EjecutarComando(sesion.Id, dto.Comando, new ValorComandoSdr(dto.Numero, dto.Texto, dto.Activo));
            _ = _relay!.InvocarAsync("ReportarResultadoSdr", new ResultadoSdrDto(dto.IdConexion, dto.IdSesion, r.Codigo, r.Mensaje, r.Aviso));
        });
        conexion.On<string>("SalirSdr", idConexion =>
        {
            foreach (SesionInvitadoSdr s in _comparticion.Sesiones.Where(x => x.IdConexion == idConexion))
            {
                _comparticion.Expulsar(s.Id);
            }
        });
    }

    private void AlCerrarSesion(SesionCerradaSdr cierre)
    {
        _ultimoEspectroPorConexion.TryRemove(cierre.IdConexion, out _);
        _ = _relay?.InvocarAsync("ReportarSesionCerradaSdr", new SesionCerradaSdrDto(cierre.IdConexion, cierre.Motivo));
    }

    private async Task EnviarAvisoSeguroAsync(string texto)
    {
        try
        {
            await _hub.Clients.All.Aviso(texto).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo enviar un aviso del SDR a los clientes.");
        }
    }

    /// <summary>Entrega un bloque IQ a la grabacion y al historial circular.</summary>
    /// <param name="bloque">Bloque.</param>
    public void AlRecibirBloque(BloqueIq bloque)
    {
        IGrabadorIq? g = _grabador;
        g?.Escribir(bloque);
        if (g is { Grabando: false } && g.MotivoParada is not null && Interlocked.Exchange(ref _avisoParadaGrabacionEnviado, 1) == 0)
        {
            // Una sola vez por grabacion: con el disco lleno llegan cientos de bloques por segundo hasta que el usuario pulse parar.
            _ = EnviarAvisoSeguroAsync(g.MotivoParada);
        }

        _circular?.Alimentar(bloque);
    }

    private void AlGenerarEspectro(object? emisor, LineaEspectroEventArgs e)
    {
        long ahora = System.Diagnostics.Stopwatch.GetTimestamp();
        if (ahora - Interlocked.Read(ref _ultimoEspectroLocalTicks) >= System.Diagnostics.Stopwatch.Frequency / 15)
        {
            Interlocked.Exchange(ref _ultimoEspectroLocalTicks, ahora);
            _ = _hub.Clients.All.Espectro(new EspectroLocalSdrDto(Comprimir(e.MagnitudesDb), e.ResolucionHz, e.FrecuenciaMinHz, (e.FrecuenciaMinHz + e.FrecuenciaMaxHz) / 2));
        }

        if (_relay is null)
        {
            return;
        }

        foreach (SesionInvitadoSdr s in _comparticion.Sesiones)
        {
            long minimo = System.Diagnostics.Stopwatch.Frequency / (s.BajaTasaDatos ? 3 : 10);
            long ultimo = _ultimoEspectroPorConexion.GetValueOrDefault(s.IdConexion);
            if (ahora - ultimo < minimo)
            {
                continue;
            }

            _ultimoEspectroPorConexion[s.IdConexion] = ahora;
            double[] filtrado = PoliticaComparticionSdr.FiltrarEspectro(e.MagnitudesDb, e.FrecuenciaMinHz, e.ResolucionHz, s.Limites);
            (double[] reducido, _) = PoliticaComparticionSdr.ReducirEspectro(filtrado, s.BajaTasaDatos);
            double resolucion = s.BajaTasaDatos ? e.ResolucionHz * 4 : e.ResolucionHz;
            byte[] bytes = Comprimir(reducido);
            if (_comparticion.RegistrarBytes(s.Id, bytes.Length))
            {
                _ = _relay.InvocarAsync("ReportarEspectroSdr", new EspectroSdrDto(s.IdConexion, bytes, resolucion, (long)e.FrecuenciaMinHz));
            }
        }
    }

    private void AlProducirAudio(AudioCanalSdr audio)
    {
        ReadOnlySpan<float> muestras = audio.Muestras.Span;
        if ((audio.Destino & DestinoAudioSdr.Altavoz) != 0)
        {
            byte[] pcm = APcm16(muestras);
            _ = _hub.Clients.All.Audio(new AudioLocalSdrDto(audio.CanalId, pcm, audio.TasaHz));
        }

        if ((audio.Destino & DestinoAudioSdr.Grabacion) != 0 && _grabadoresAudio.TryGetValue(audio.CanalId, out GrabadorAudioDemodulado? grabador))
        {
            grabador.Escribir(muestras);
        }

        if (audio.Destino == DestinoAudioSdr.Decodificador && _canalesDecodificacion.TryGetValue(audio.CanalId, out CanalDecodificacion? cd))
        {
            short[] pcm16 = new short[muestras.Length];
            for (int i = 0; i < pcm16.Length; i++)
            {
                pcm16[i] = (short)Math.Clamp((int)Math.Round(muestras[i] * 32767.0), short.MinValue, short.MaxValue);
            }

            cd.Encolar(new MuestraAudio(pcm16, audio.TasaHz, DateTimeOffset.UtcNow));
        }

        if ((audio.Destino & DestinoAudioSdr.Invitado) != 0 && _relay is not null)
        {
            SesionInvitadoSdr? sesion = _comparticion.Sesiones.FirstOrDefault(s => s.CanalId == audio.CanalId);
            if (sesion is not null)
            {
                Remuestreador8k r = _remuestreadoresInvitado.GetOrAdd(audio.CanalId, _ => new Remuestreador8k(audio.TasaHz));
                float[] ocho = r.Procesar(muestras);
                byte[] mu = new byte[ocho.Length];
                CodecPcmu.Codificar(ocho, mu);
                if (mu.Length > 0 && _comparticion.RegistrarBytes(sesion.Id, mu.Length))
                {
                    _ = _relay.InvocarAsync("ReportarAudioSdr", new AudioSdrDto(sesion.IdConexion, mu, 8000, "pcmu"));
                }
            }
        }
    }

    private IFuenteIq Construir(SolicitudFuenteSdr s)
    {
        double tasa = s.TasaHz ?? 2_048_000;
        double frecuencia = s.FrecuenciaHz ?? 145_000_000;
        switch (s.Tipo)
        {
            case TipoFuenteSdr.Sintetica:
            {
                double tasaDemo = s.TasaHz ?? 960_000;
                double centro = s.FrecuenciaHz ?? 7_100_000;
                FuenteIqSintetica f = new(tasaDemo, centro, 1, 8192, true) { SigmaRuido = 0.003 };
                f.Anadir(new AmSintetico(centro + 100_000, 0.3, 1000, 0.5));
                f.Anadir(new FmSintetico(centro - 150_000, 0.3, 700, 3000));
                f.Anadir(new BandaLateralSintetica(centro + 250_000, 0.3, 1200, true));
                f.Anadir(new TonoSintetico(centro - 300_000, 0.3, 200));
                return f;
            }

            case TipoFuenteSdr.Soapy:
                return new FuenteIqSoapy(_receptorSoapy, string.IsNullOrWhiteSpace(s.Dispositivo) ? "driver=rtlsdr" : s.Dispositivo);
            case TipoFuenteSdr.RtlTcp:
                return new FuenteIqRtlTcp(ValidarHost(s.Host), ValidarPuerto(s.Puerto ?? 1234), tasa, frecuencia);
            case TipoFuenteSdr.Tci:
                return new FuenteIqTci(new Uri($"ws://{ValidarHost(s.Host)}:{ValidarPuerto(s.Puerto ?? 50001)}/"), 0, s.TasaHz ?? 192_000, s.FrecuenciaHz ?? 7_100_000);
            case TipoFuenteSdr.Hpsdr:
                if (!IPAddress.TryParse(s.Host, out IPAddress? ip))
                {
                    throw new SdrException(400, "Host: indique la direccion IP del radio HPSDR.");
                }

                if (FuenteIqHpsdr.CodigoTasa(s.TasaHz ?? 192_000) < 0)
                {
                    throw new SdrException(400, "TasaHz: HPSDR admite 48000, 96000, 192000 y 384000.");
                }

                return new FuenteIqHpsdr(new IPEndPoint(ip, ValidarPuerto(s.Puerto ?? 1024)), s.TasaHz ?? 192_000, s.FrecuenciaHz ?? 7_100_000);
            case TipoFuenteSdr.ProcesoExterno:
            {
                string nombre = Path.GetFileNameWithoutExtension(s.Ejecutable ?? string.Empty).ToLowerInvariant();
                if (!_ejecutablesPermitidos.Contains(nombre) || !File.Exists(s.Ejecutable))
                {
                    throw new SdrException(400, $"Ejecutable: solo se admiten {string.Join(", ", _ejecutablesPermitidos)} y el archivo debe existir.");
                }

                string args = s.Argumentos ?? "-f {frecuencia} -s {tasa} -";
                if (args.IndexOfAny(new[] { ';', '|', '&', '>', '<', '`', '$', '\n', '\r' }) >= 0)
                {
                    throw new SdrException(400, "Argumentos: caracteres no permitidos.");
                }

                return new FuenteIqProcesoExterno(s.Ejecutable!, args, FormatoMuestraIq.Cu8, tasa, frecuencia);
            }

            case TipoFuenteSdr.Archivo:
            {
                if (string.IsNullOrWhiteSpace(s.Ruta) || !File.Exists(s.Ruta))
                {
                    throw new SdrException(404, "Ruta: el archivo de grabacion no existe.");
                }

                FuenteIqArchivo archivo = new(RitmoReproduccionIq.TiempoReal);
                try
                {
                    archivo.Abrir(s.Ruta);
                }
                catch (InvalidDataException ex)
                {
                    throw new SdrException(400, ex.Message);
                }

                return archivo;
            }

            default:
                throw new SdrException(400, "Tipo de fuente no valido.");
        }
    }

    private static string ValidarHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host) || host.Length > 253 || Uri.CheckHostName(host) == UriHostNameType.Unknown)
        {
            throw new SdrException(400, "Host: nombre o direccion no valida.");
        }

        return host;
    }

    private static int ValidarPuerto(int puerto)
        => puerto is >= 1 and <= 65535 ? puerto : throw new SdrException(400, "Puerto: debe estar entre 1 y 65535.");

    private async Task DesconectarFuenteAsync()
    {
        IFuenteIq? vieja;
        lock (_bloqueo)
        {
            vieja = _fuente;
            _fuente = null;
            _corregida = null;
            _tipo = null;
        }

        if (vieja is not null)
        {
            if (vieja is FuenteIqConCorreccion c)
            {
                c.BloqueRecibido -= AlRecibirBloque;
            }

            await vieja.DisposeAsync().ConfigureAwait(false);
        }

        _circular = null;
    }

    /// <summary>Asigna un grabador ya iniciado (solo pruebas).</summary>
    /// <param name="grabador">Grabador.</param>
    public void AsignarGrabadorParaPruebas(IGrabadorIq grabador)
    {
        _grabador = grabador;
        Interlocked.Exchange(ref _avisoParadaGrabacionEnviado, 0);
    }

    private ResultadoGrabacionIq? DetenerGrabacionInterna()
    {
        IGrabadorIq? g = _grabador;
        _grabador = null;
        return g?.Detener();
    }

    private string NombreCanalDecodificacion(ConfiguracionCanalReceptor c)
    {
        // Mantiene el nombre historico (sdr-Ft8) cuando el texto es un ModoOperacion, y usa el del sub-modo en el resto (sdr-PSK63).
        if (Enum.TryParse(c.ModoDecodificador, true, out ModoOperacion modo) && Enum.IsDefined(modo))
        {
            return $"sdr-{modo}";
        }

        IDecodificadorDigital? d = _decodificadores?.ObtenerPorNombre(c.ModoDecodificador ?? string.Empty);
        SubModoOperacion? sub = d?.SubModosSoportados.FirstOrDefault(s => string.Equals(s.ToString(), c.ModoDecodificador?.Trim(), StringComparison.OrdinalIgnoreCase));
        return $"sdr-{sub?.ToString() ?? c.ModoDecodificador}";
    }

    private void ComprobarDecodificador(ConfiguracionCanalReceptor c)
    {
        IDecodificadorDigital? existente = _decodificadores?.ObtenerPorNombre(c.ModoDecodificador ?? string.Empty);
        if (existente is null)
        {
            throw new SdrException(400, "ModoDecodificador: indique un modo digital disponible (por ejemplo Ft8, Psk63 o Qpsk31).");
        }

        string nombreCanal = NombreCanalDecodificacion(c);
        if (_canalesDecodificacion.Values.Any(cd => cd.Id == nombreCanal))
        {
            throw new SdrException(409, $"Ya hay un receptor virtual enviando audio al decodificador {c.ModoDecodificador}.");
        }
    }

    private async Task PrepararDecodificadorAsync(int canalId, ConfiguracionCanalReceptor c)
    {
        IDecodificadorDigital decodificador = _decodificadores!.ObtenerPorNombre(c.ModoDecodificador ?? string.Empty)!;
        CanalDecodificacion canal = new(NombreCanalDecodificacion(c), decodificador, 5);
        canal.MensajeRecibido += (_, m) =>
        {
            MensajeDecodificado?.Invoke(canalId, m);
            _ = _hub.Clients.All.Decodificacion(canalId, m.Texto, m.FrecuenciaAudioHz, m.Snr);
        };
        await canal.IniciarAsync().ConfigureAwait(false);
        _canalesDecodificacion[canalId] = canal;
    }

    private static byte[] Comprimir(double[] magnitudesDb)
    {
        byte[] r = new byte[magnitudesDb.Length];
        for (int i = 0; i < magnitudesDb.Length; i++)
        {
            r[i] = (byte)(Math.Clamp((magnitudesDb[i] + 120.0) / 120.0, 0.0, 1.0) * 255.0);
        }

        return r;
    }

    private static byte[] APcm16(ReadOnlySpan<float> audio)
    {
        byte[] r = new byte[audio.Length * 2];
        for (int i = 0; i < audio.Length; i++)
        {
            short v = (short)Math.Clamp((int)Math.Round(audio[i] * 32767.0), short.MinValue, short.MaxValue);
            r[2 * i] = (byte)(v & 0xFF);
            r[(2 * i) + 1] = (byte)((v >> 8) & 0xFF);
        }

        return r;
    }

    /// <summary>Remuestrea el audio de un invitado a 8 kHz para el codec de respaldo.</summary>
    private sealed class Remuestreador8k(int tasaEntrada)
    {
        private readonly Nativo.Dsp.Sdr.Remuestreador _r = new(tasaEntrada, 8000, 3400);

        public float[] Procesar(ReadOnlySpan<float> entrada)
        {
            float[] salida = new float[_r.MaximoSalida(entrada.Length)];
            int n = _r.Procesar(entrada, salida);
            return salida.AsSpan(0, n).ToArray();
        }
    }
}
