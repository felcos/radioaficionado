using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Aplicacion.Correo;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Infraestructura.Correo.Persistencia;
using RadioAficionado.Infraestructura.Emergencias;
using RadioAficionado.Infraestructura.Emergencias.Persistencia;
using RadioAficionado.Infraestructura.Seguridad;
using RadioAficionado.Infraestructura.Sqlite;
using RadioAficionado.Servicio.Hubs;

namespace RadioAficionado.Servicio.Emergencias;

/// <summary>
/// Configuracion de emergencias en <c>emergencias.json</c> (local; nunca contiene PIN ni claves; escritura atomica). Si el fichero esta danado se conserva una copia
/// y se vuelve a los valores por defecto (todo lo que transmite, desactivado).
/// </summary>
public sealed class RepositorioConfiguracionEmergencias : IConfiguracionEmergencias
{
    private static readonly JsonSerializerOptions _opciones = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private readonly string _ruta;
    private readonly object _cerrojo = new();
    private ConfiguracionEmergencias _actual;

    /// <summary>Crea el repositorio y carga el fichero.</summary>
    /// <param name="ruta">Ruta de <c>emergencias.json</c>.</param>
    public RepositorioConfiguracionEmergencias(string ruta)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("Falta la ruta.", nameof(ruta)) : ruta;
        _actual = Cargar();
    }

    /// <inheritdoc />
    public ConfiguracionEmergencias Actual
    {
        get
        {
            lock (_cerrojo)
            {
                return _actual;
            }
        }
    }

    /// <inheritdoc />
    public ConfiguracionEmergencias Copiar()
    {
        return JsonSerializer.Deserialize<ConfiguracionEmergencias>(JsonSerializer.Serialize(Actual, _opciones), _opciones) ?? new ConfiguracionEmergencias();
    }

    /// <summary>Normaliza una configuracion (limites) y devuelve los codigos de aviso de lo que se ajusto.</summary>
    /// <param name="c">Configuracion (se modifica).</param>
    /// <returns>Codigos de aviso.</returns>
    public static IReadOnlyList<string> Normalizar(ConfiguracionEmergencias c)
    {
        ArgumentNullException.ThrowIfNull(c);
        List<string> avisos = [];
        c.IncidentePredeterminado = string.IsNullOrWhiteSpace(c.IncidentePredeterminado) ? "General" : c.IncidentePredeterminado.Trim();
        if (c.IncidentePredeterminado.Length > 120)
        {
            c.IncidentePredeterminado = c.IncidentePredeterminado[..120];
        }

        c.RetencionDias = Math.Clamp(c.RetencionDias, 1, 3650);
        c.AutoguardadoSegundos = Math.Clamp(c.AutoguardadoSegundos, 1, 60);
        c.ReintentoBaseSegundos = Math.Clamp(c.ReintentoBaseSegundos, 1, 3600);
        c.ReintentoMaximoSegundos = Math.Clamp(c.ReintentoMaximoSegundos, c.ReintentoBaseSegundos, 86_400);
        c.MaximoReintentos = Math.Clamp(c.MaximoReintentos, 1, 100);
        c.FallosParaPausar = Math.Clamp(c.FallosParaPausar, 1, 50);
        c.TiempoMaximoEnviandoSegundos = Math.Clamp(c.TiempoMaximoEnviandoSegundos, 60, 86_400);
        c.CaducidadPinHoras = Math.Clamp(c.CaducidadPinHoras, 1, 24 * 30);
        c.IntentosPinMaximos = Math.Clamp(c.IntentosPinMaximos, 1, 20);
        c.BloqueoPinMinutos = Math.Clamp(c.BloqueoPinMinutos, 1, 24 * 60);
        c.DestinoAprs = (c.DestinoAprs ?? string.Empty).Trim().ToUpperInvariant();
        c.DestinosWinlink = (c.DestinosWinlink ?? []).Select(d => d.Trim()).Where(d => d.Length > 0 && d.Length <= 120).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
        c.TemaModoEmergencia = string.IsNullOrWhiteSpace(c.TemaModoEmergencia) ? "contraste-oscuro" : c.TemaModoEmergencia.Trim().ToLowerInvariant();
        if (c.TemaModoEmergencia is not ("contraste-oscuro" or "contraste-claro"))
        {
            c.TemaModoEmergencia = "contraste-oscuro";
            avisos.Add("tema_ajustado");
        }

        Dictionary<string, bool> canales = new(StringComparer.Ordinal);
        foreach (string id in new[] { "fichero", "impresion", "voz", "winlink", "aprs" })
        {
            canales[id] = c.CanalesActivos is not null && c.CanalesActivos.TryGetValue(id, out bool v) ? v : id is "fichero" or "impresion" or "voz";
        }

        c.CanalesActivos = canales;
        c.OrdenCanalesAutomaticos = (c.OrdenCanalesAutomaticos ?? []).Where(id => id is "winlink" or "aprs").Distinct(StringComparer.Ordinal).ToList();
        foreach (string id in new[] { "winlink", "aprs" })
        {
            if (!c.OrdenCanalesAutomaticos.Contains(id))
            {
                c.OrdenCanalesAutomaticos.Add(id);
            }
        }

        return avisos;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Guardar(ConfiguracionEmergencias configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        IReadOnlyList<string> avisos = Normalizar(configuracion);
        lock (_cerrojo)
        {
            string? carpeta = Path.GetDirectoryName(_ruta);
            if (!string.IsNullOrEmpty(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            string temporal = _ruta + ".tmp";
            File.WriteAllText(temporal, JsonSerializer.Serialize(configuracion, _opciones), new UTF8Encoding(false));
            File.Move(temporal, _ruta, overwrite: true);
            _actual = configuracion;
        }

        return avisos;
    }

    private ConfiguracionEmergencias Cargar()
    {
        try
        {
            if (!File.Exists(_ruta))
            {
                ConfiguracionEmergencias nueva = new();
                Normalizar(nueva);
                return nueva;
            }

            ConfiguracionEmergencias? leida = JsonSerializer.Deserialize<ConfiguracionEmergencias>(File.ReadAllText(_ruta), _opciones);
            leida ??= new ConfiguracionEmergencias();
            Normalizar(leida);
            return leida;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Copy(_ruta, _ruta + ".danado", overwrite: true);
            }
            catch (IOException)
            {
                // Sin copia: se sigue con los valores por defecto.
            }

            ConfiguracionEmergencias por = new();
            Normalizar(por);
            return por;
        }
    }
}

/// <summary>
/// Suspende y restaura las tareas secundarias en segundo plano del Servicio durante el modo emergencia: cliente de DX cluster, relay con la web (sincronizacion) y
/// automatizacion de confirmaciones en linea. PSK Reporter, el analisis de IA y la propagacion no tienen bucle propio (se consultan bajo demanda), asi que no hay nada
/// que parar. Nunca toca la cola de emergencias, el autoguardado ni los canales.
/// </summary>
public sealed class ControlTareasSecundarias : IControlTareasSecundarias
{
    /// <summary>Nombres de tipo de las tareas que se suspenden.</summary>
    public static readonly IReadOnlyList<string> TiposSuspendibles = new[] { "ClienteDxClusterTelnet", "ClienteRelaySignalR", "ServicioAutomatizacionConfirmaciones" };

    private readonly IEnumerable<IHostedService> _tareas;
    private readonly ILogger<ControlTareasSecundarias>? _logger;
    private readonly List<IHostedService> _suspendidas = new();
    private readonly object _cerrojo = new();

    /// <summary>Crea el control.</summary>
    /// <param name="tareas">Todos los servicios en segundo plano registrados.</param>
    /// <param name="logger">Registro.</param>
    public ControlTareasSecundarias(IEnumerable<IHostedService> tareas, ILogger<ControlTareasSecundarias>? logger = null)
    {
        _tareas = tareas ?? throw new ArgumentNullException(nameof(tareas));
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> SuspenderAsync(CancellationToken ct = default)
    {
        List<string> nombres = [];
        foreach (IHostedService tarea in _tareas.Where(t => TiposSuspendibles.Contains(t.GetType().Name, StringComparer.Ordinal)).ToList())
        {
            lock (_cerrojo)
            {
                if (_suspendidas.Contains(tarea))
                {
                    continue;
                }
            }

            try
            {
                await tarea.StopAsync(ct).ConfigureAwait(false);
                lock (_cerrojo)
                {
                    _suspendidas.Add(tarea);
                }

                nombres.Add(tarea.GetType().Name);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.LogWarning("No se pudo suspender la tarea {Tarea} ({Tipo}).", tarea.GetType().Name, ex.GetType().Name);
            }
        }

        return nombres;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> RestaurarAsync(CancellationToken ct = default)
    {
        List<IHostedService> pendientes;
        lock (_cerrojo)
        {
            pendientes = _suspendidas.ToList();
            _suspendidas.Clear();
        }

        List<string> nombres = [];
        foreach (IHostedService tarea in pendientes)
        {
            try
            {
                // Se arranca con un token que no depende de la peticion: la tarea debe seguir viva despues.
                await tarea.StartAsync(CancellationToken.None).ConfigureAwait(false);
                nombres.Add(tarea.GetType().Name);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.LogWarning("No se pudo restaurar la tarea {Tarea} ({Tipo}).", tarea.GetType().Name, ex.GetType().Name);
            }
        }

        return nombres;
    }
}

/// <summary>Puente de los mensajes de emergencia con los mensajes APRS por radio: toda transmision pasa por el controlador de transmision de packet (activacion expresa, aviso legal, plan de bandas, coordinador de PTT).</summary>
public sealed class PuenteAprsEmergencias : IPuenteAprsEmergencias
{
    private readonly GestorMensajesAprs _gestor;
    private readonly IControladorTransmision _controlador;
    private readonly IEnlaceTnc _enlace;

    /// <summary>Crea el puente.</summary>
    /// <param name="gestor">Gestor de mensajes APRS.</param>
    /// <param name="controlador">Controlador de transmision.</param>
    /// <param name="enlace">Enlace con el TNC.</param>
    public PuenteAprsEmergencias(GestorMensajesAprs gestor, IControladorTransmision controlador, IEnlaceTnc enlace)
    {
        _gestor = gestor ?? throw new ArgumentNullException(nameof(gestor));
        _controlador = controlador ?? throw new ArgumentNullException(nameof(controlador));
        _enlace = enlace ?? throw new ArgumentNullException(nameof(enlace));
    }

    /// <inheritdoc />
    public DisponibilidadCanal Disponibilidad()
    {
        if (_enlace.Estado != EstadoEnlaceTnc.Conectado)
        {
            return new DisponibilidadCanal(false, "tnc_sin_enlace", "conectar_tnc");
        }

        ResultadoTransmision r = _controlador.Comprobar(OrigenTransmision.Mensaje);
        if (r.Transmitida)
        {
            return new DisponibilidadCanal(true);
        }

        return r.Motivo switch
        {
            MotivoDenegacionTransmision.Reservada or MotivoDenegacionTransmision.PttOcupado => new DisponibilidadCanal(false, "radio_ocupada", "esperar_o_reintentar"),
            MotivoDenegacionTransmision.SinEnlace => new DisponibilidadCanal(false, "tnc_sin_enlace", "conectar_tnc"),
            MotivoDenegacionTransmision.LimiteDeTasa => new DisponibilidadCanal(false, "limite_de_tasa", "esperar_o_reintentar"),
            _ => new DisponibilidadCanal(false, "transmision_desactivada", "activar_transmision_packet")
        };
    }

    /// <inheritdoc />
    public async Task<(string? Id, string? Error)> EnviarAsync(string destinatario, string texto, CancellationToken ct = default)
    {
        ResultadoEnvioMensaje r = await _gestor.EnviarAsync(destinatario, texto, ct).ConfigureAwait(false);
        if (r.Mensaje is null)
        {
            return (null, r.Error ?? "fallo_aprs");
        }

        if (r.Mensaje.Estado == EstadoMensajeAprs.NoTransmitido)
        {
            return (null, "no_transmitido");
        }

        return (r.Mensaje.Id, null);
    }

    /// <inheritdoc />
    public EstadoEntregaCanal Estado(string id)
    {
        MensajeAprsSaliente? m = _gestor.Salientes().FirstOrDefault(x => x.Id == id);
        if (m is null)
        {
            return EstadoEntregaCanal.Desconocido;
        }

        return m.Estado switch
        {
            EstadoMensajeAprs.Confirmado => EstadoEntregaCanal.Entregado,
            EstadoMensajeAprs.Enviando => EstadoEntregaCanal.EnCurso,
            _ => EstadoEntregaCanal.Fallido
        };
    }
}

/// <summary>Registra en el logbook los contactos propuestos desde los check-ins (solo tras la confirmacion del usuario).</summary>
public sealed class RegistradorContactoEmergencia : IRegistradorContactoEmergencia
{
    private readonly IServiceScopeFactory _ambitos;
    private readonly IServicioConfiguracion _configuracion;
    private readonly TimeProvider _reloj;

    /// <summary>Crea el registrador.</summary>
    /// <param name="ambitos">Fabrica de ambitos (el repositorio de QSOs es por ambito).</param>
    /// <param name="configuracion">Configuracion de la estacion.</param>
    /// <param name="reloj">Reloj.</param>
    public RegistradorContactoEmergencia(IServiceScopeFactory ambitos, IServicioConfiguracion configuracion, TimeProvider? reloj = null)
    {
        _ambitos = ambitos ?? throw new ArgumentNullException(nameof(ambitos));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<string> RegistrarAsync(PropuestaContactoLogbook propuesta, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(propuesta);
        ConfiguracionCompleta completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        string propio = completa.Estacion.IndicativoPropio;
        if (string.IsNullOrWhiteSpace(propio))
        {
            return "sin_indicativo_propio";
        }

        if (!TryFrecuencia(propuesta.Frecuencia, out Frecuencia frecuencia))
        {
            return "frecuencia_invalida";
        }

        if (!Enum.TryParse(propuesta.Modo.Trim(), ignoreCase: true, out ModoOperacion modo))
        {
            return "modo_invalido";
        }

        try
        {
            DateTimeOffset hora = propuesta.Hora > _reloj.GetUtcNow() ? _reloj.GetUtcNow() : propuesta.Hora;
            Qso qso = Qso.Crear(new Indicativo(propio), new Indicativo(propuesta.Indicativo), hora, frecuencia, modo, "59", notas: "Check-in de red de emergencia");
            using IServiceScope ambito = _ambitos.CreateScope();
            IRepositorioQso repositorio = ambito.ServiceProvider.GetRequiredService<IRepositorioQso>();
            await repositorio.AgregarAsync(qso, ct).ConfigureAwait(false);
            return string.Empty;
        }
        catch (ArgumentException)
        {
            return "datos_invalidos";
        }
    }

    private static bool TryFrecuencia(string texto, out Frecuencia frecuencia)
    {
        frecuencia = default;
        StringBuilder numero = new();
        foreach (char c in (texto ?? string.Empty).Trim())
        {
            if (char.IsAsciiDigit(c) || c is '.' or ',')
            {
                numero.Append(c == ',' ? '.' : c);
            }
            else if (numero.Length > 0)
            {
                break;
            }
        }

        if (!double.TryParse(numero.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double valor) || valor <= 0)
        {
            return false;
        }

        frecuencia = valor >= 1000 ? Frecuencia.DesdeKHz(valor) : Frecuencia.DesdeMHz(valor);
        return true;
    }
}

/// <summary>
/// Al arrancar: aplica las migraciones, siembra los formularios de fabrica y devuelve a pendiente lo que quedo "enviando" sin referencia de canal por un cierre brusco.
/// Si algo falla, el modulo queda no disponible (degradacion elegante) y el resto de la aplicacion sigue funcionando.
/// </summary>
public sealed class InicializadorEmergencias
{
    private readonly IDbContextFactory<ContextoEmergencias> _fabrica;
    private readonly ServicioFormularios _formularios;
    private readonly IRepositorioEmergencias _repositorio;
    private readonly string _carpetaDatos;
    private readonly ILogger<InicializadorEmergencias> _logger;

    /// <summary>Crea el inicializador.</summary>
    /// <param name="fabrica">Fabrica de contextos.</param>
    /// <param name="formularios">Servicio de formularios.</param>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="carpetaDatos">Carpeta de los datos de emergencias (se crea privada si no existe).</param>
    /// <param name="logger">Registro.</param>
    public InicializadorEmergencias(IDbContextFactory<ContextoEmergencias> fabrica, ServicioFormularios formularios, IRepositorioEmergencias repositorio, string carpetaDatos, ILogger<InicializadorEmergencias> logger)
    {
        _fabrica = fabrica;
        _formularios = formularios;
        _repositorio = repositorio;
        _carpetaDatos = carpetaDatos;
        _logger = logger;
    }

    /// <summary>True cuando el modulo esta listo.</summary>
    public bool Listo { get; private set; }

    /// <summary>Motivo tecnico si no se pudo iniciar.</summary>
    public string? Error { get; private set; }

    /// <summary>Inicia el modulo.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task IniciarAsync(CancellationToken ct)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(_carpetaDatos))
            {
                RadioAficionado.Infraestructura.Correo.CarpetaPrivada.Crear(_carpetaDatos);
            }

            await using (ContextoEmergencias contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false))
            {
                await contexto.Database.MigrateAsync(ct).ConfigureAwait(false);
            }

            await _formularios.SembrarFabricaAsync(ct).ConfigureAwait(false);
            int restablecidos = await _repositorio.RestablecerEnviandoSinReferenciaAsync(ct).ConfigureAwait(false);
            if (restablecidos > 0)
            {
                _logger.LogWarning("{Mensajes} mensaje(s) de emergencia que quedaron enviando vuelven a la cola.", restablecidos);
            }

            Listo = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Error = ex.GetType().Name;
            _logger.LogError(ex, "El modulo de emergencias no se pudo iniciar; queda no disponible.");
        }
    }
}

/// <summary>
/// Tarea en segundo plano de la cola: cada pocos segundos hace una pasada (confirma lo enviado y envia lo pendiente por el primer canal automatico disponible) y, si el
/// canal de Winlink esta activo, recoge los mensajes de emergencia recibidos por correo. Avisa a la interfaz por el hub. Corre aunque el modo emergencia este activo
/// (la cola, el autoguardado y los canales nunca se suspenden).
/// </summary>
public sealed class ServicioReenvioEmergencias : BackgroundService
{
    private readonly InicializadorEmergencias _inicializador;
    private readonly ColaMensajes _cola;
    private readonly RecepcionDesdeCorreo _recepcion;
    private readonly IConfiguracionEmergencias _configuracion;
    private readonly IHubContext<HubEmergencias, IClienteHubEmergencias> _hub;
    private readonly ILogger<ServicioReenvioEmergencias> _logger;
    private int _vueltas;

    /// <summary>Crea la tarea.</summary>
    /// <param name="inicializador">Inicializador del modulo.</param>
    /// <param name="cola">Cola.</param>
    /// <param name="recepcion">Recepcion desde Winlink.</param>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="hub">Hub de avisos.</param>
    /// <param name="logger">Registro.</param>
    public ServicioReenvioEmergencias(
        InicializadorEmergencias inicializador,
        ColaMensajes cola,
        RecepcionDesdeCorreo recepcion,
        IConfiguracionEmergencias configuracion,
        IHubContext<HubEmergencias, IClienteHubEmergencias> hub,
        ILogger<ServicioReenvioEmergencias> logger)
    {
        _inicializador = inicializador;
        _cola = cola;
        _recepcion = recepcion;
        _configuracion = configuracion;
        _hub = hub;
        _logger = logger;
        _cola.Aviso += AlAviso;
    }

    /// <summary>Intervalo entre pasadas.</summary>
    public static TimeSpan Intervalo { get; } = TimeSpan.FromSeconds(5);

    /// <summary>Hace una pasada (publica para poder probarla).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado de la pasada de la cola.</returns>
    public async Task<ResultadoPasadaCola> PasadaAsync(CancellationToken ct)
    {
        ResultadoPasadaCola resultado = await _cola.ProcesarAsync(ct).ConfigureAwait(false);
        _vueltas++;
        if (_vueltas % 6 == 0 && _configuracion.Actual.CanalesActivos.TryGetValue("winlink", out bool activo) && activo)
        {
            int nuevos = await _recepcion.ProcesarEntradaAsync(ct).ConfigureAwait(false);
            if (nuevos > 0)
            {
                await _hub.Clients.All.Aviso(new AvisoCola("cola", null, CanalWinlink.IdCanal, "mensajes_recibidos")).ConfigureAwait(false);
            }
        }

        return resultado;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _inicializador.IniciarAsync(stoppingToken).ConfigureAwait(false);
        if (!_inicializador.Listo)
        {
            return;
        }

        using PeriodicTimer temporizador = new(Intervalo);
        try
        {
            while (await temporizador.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await PasadaAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Fallo inesperado en la pasada de la cola de emergencias.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cierre de la aplicacion.
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _cola.Aviso -= AlAviso;
        base.Dispose();
    }

    private void AlAviso(AvisoCola aviso)
    {
        _ = _hub.Clients.All.Aviso(aviso);
    }
}

/// <summary>
/// Arranca y para la tarea de la cola de emergencias con degradacion elegante: si algo del modulo no se puede construir o iniciar (por ejemplo, no hay contexto de
/// base de datos registrado), se registra y el resto de la aplicacion sigue funcionando.
/// </summary>
public sealed class ArranqueEmergencias : IHostedService
{
    private readonly IServiceProvider _servicios;
    private readonly ILogger<ArranqueEmergencias> _logger;
    private ServicioReenvioEmergencias? _tarea;

    /// <summary>Crea el arranque.</summary>
    /// <param name="servicios">Proveedor de servicios.</param>
    /// <param name="logger">Registro.</param>
    public ArranqueEmergencias(IServiceProvider servicios, ILogger<ArranqueEmergencias> logger)
    {
        _servicios = servicios;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            ServicioReenvioEmergencias tarea = _servicios.GetRequiredService<ServicioReenvioEmergencias>();
            await tarea.StartAsync(cancellationToken).ConfigureAwait(false);
            _tarea = tarea;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "El modulo de emergencias no se pudo iniciar; el resto de la aplicacion sigue funcionando.");
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_tarea is not null)
        {
            await _tarea.StopAsync(cancellationToken).ConfigureAwait(false);
            _tarea = null;
        }
    }
}
