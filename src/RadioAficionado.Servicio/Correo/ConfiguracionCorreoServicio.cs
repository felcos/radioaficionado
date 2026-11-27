using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Aplicacion.Correo;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Infraestructura.Correo;
using RadioAficionado.Infraestructura.Correo.Persistencia;
using RadioAficionado.Infraestructura.Seguridad;
using RadioAficionado.Infraestructura.Sqlite;

namespace RadioAficionado.Servicio.Correo;

/// <summary>
/// Configuracion del correo de radio en <c>correo.json</c> (local, sin contrasenas: la contrasena va al almacen cifrado; escritura atomica). Si el fichero esta
/// danado se conserva una copia y se vuelve a los valores por defecto (todo desactivado).
/// </summary>
public sealed class RepositorioConfiguracionCorreo
{
    private static readonly JsonSerializerOptions _opciones = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private readonly string _ruta;
    private readonly object _cerrojo = new();
    private ConfiguracionCorreo _actual;

    /// <summary>Crea el repositorio y carga el fichero.</summary>
    /// <param name="ruta">Ruta de <c>correo.json</c>.</param>
    public RepositorioConfiguracionCorreo(string ruta)
    {
        _ruta = string.IsNullOrWhiteSpace(ruta) ? throw new ArgumentException("Falta la ruta.", nameof(ruta)) : ruta;
        _actual = Cargar();
    }

    /// <summary>Configuracion vigente (no modificar: usar <see cref="Copiar"/> y <see cref="Guardar"/>).</summary>
    public ConfiguracionCorreo Actual
    {
        get
        {
            lock (_cerrojo)
            {
                return _actual;
            }
        }
    }

    /// <summary>Copia profunda de la configuracion vigente.</summary>
    /// <returns>Copia editable.</returns>
    public ConfiguracionCorreo Copiar()
    {
        return JsonSerializer.Deserialize<ConfiguracionCorreo>(JsonSerializer.Serialize(Actual, _opciones), _opciones) ?? new ConfiguracionCorreo();
    }

    /// <summary>Normaliza una configuracion (limites, intervalo minimo) y devuelve los avisos de lo que se ajusto.</summary>
    /// <param name="configuracion">Configuracion a normalizar (se modifica).</param>
    /// <returns>Codigos de aviso (<c>intervalo_minimo</c>, <c>tamano_ajustado</c>...).</returns>
    public static IReadOnlyList<string> Normalizar(ConfiguracionCorreo configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        List<string> avisos = [];
        configuracion.Indicativo = (configuracion.Indicativo ?? string.Empty).Trim().ToUpperInvariant();
        configuracion.RutaPasarela = (configuracion.RutaPasarela ?? string.Empty).Trim();
        configuracion.Destino = (configuracion.Destino ?? string.Empty).Trim();
        int intervalo = PlanificadorSesiones.AplicarMinimo(configuracion.IntervaloProgramadoMinutos, out bool ajustado);
        if (ajustado)
        {
            avisos.Add("intervalo_minimo");
        }

        configuracion.IntervaloProgramadoMinutos = Math.Min(intervalo, 24 * 60);
        configuracion.TiempoMaximoSesionMinutos = Math.Clamp(configuracion.TiempoMaximoSesionMinutos, 1, 120);
        configuracion.AutoguardadoSegundos = Math.Clamp(configuracion.AutoguardadoSegundos, 1, 120);
        configuracion.PuertoModemArdop = Math.Clamp(configuracion.PuertoModemArdop, 1, 65535);
        configuracion.UmbralAvisoBytes = Math.Clamp(configuracion.UmbralAvisoBytes, 1024, 1_048_576);
        int tamanoMaximo = Math.Clamp(configuracion.TamanoMaximoBytes, 1024, 1_048_576);
        if (tamanoMaximo != configuracion.TamanoMaximoBytes)
        {
            avisos.Add("tamano_ajustado");
        }

        configuracion.TamanoMaximoBytes = tamanoMaximo;
        if (configuracion.UmbralAvisoBytes > configuracion.TamanoMaximoBytes)
        {
            configuracion.UmbralAvisoBytes = configuracion.TamanoMaximoBytes;
        }

        return avisos;
    }

    /// <summary>Guarda una configuracion ya normalizada y la hace vigente.</summary>
    /// <param name="configuracion">Configuracion nueva.</param>
    public void Guardar(ConfiguracionCorreo configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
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
    }

    private ConfiguracionCorreo Cargar()
    {
        try
        {
            if (!File.Exists(_ruta))
            {
                return new ConfiguracionCorreo();
            }

            ConfiguracionCorreo? leida = JsonSerializer.Deserialize<ConfiguracionCorreo>(File.ReadAllText(_ruta), _opciones);
            if (leida is null)
            {
                return new ConfiguracionCorreo();
            }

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

            return new ConfiguracionCorreo();
        }
    }
}

/// <summary>Verifica el ejecutable de la pasarela contra la configuracion vigente.</summary>
public sealed class VerificadorPasarelaServicio : IVerificadorPasarela
{
    private readonly RepositorioConfiguracionCorreo _configuracion;
    private readonly VerificadorEjecutable _verificador;

    /// <summary>Crea el adaptador.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="verificador">Verificador de infraestructura.</param>
    public VerificadorPasarelaServicio(RepositorioConfiguracionCorreo configuracion, VerificadorEjecutable verificador)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _verificador = verificador ?? throw new ArgumentNullException(nameof(verificador));
    }

    /// <inheritdoc />
    public async Task<VerificacionPasarela> VerificarAsync(bool obtenerVersion, CancellationToken ct)
    {
        ConfiguracionCorreo config = _configuracion.Actual;
        ResultadoVerificacionEjecutable r = await _verificador.VerificarAsync(config.RutaPasarela, config.HuellaConfirmada, obtenerVersion, ct).ConfigureAwait(false);
        return new VerificacionPasarela(r.Estado.ToString(), r.Huella, r.Version);
    }
}

/// <summary>Elige Pat o el simulador segun el modo de demostracion.</summary>
public sealed class ProveedorPasarelaServicio : IProveedorPasarela
{
    private readonly PasarelaPat _pat;
    private readonly PasarelaSimulada _simulada;

    /// <summary>Crea el proveedor.</summary>
    /// <param name="pat">Pasarela real.</param>
    /// <param name="simulada">Pasarela simulada.</param>
    public ProveedorPasarelaServicio(PasarelaPat pat, PasarelaSimulada simulada)
    {
        _pat = pat ?? throw new ArgumentNullException(nameof(pat));
        _simulada = simulada ?? throw new ArgumentNullException(nameof(simulada));
    }

    /// <inheritdoc />
    public IPasarelaCorreo Obtener(bool demostracion) => demostracion ? _simulada : _pat;
}

/// <summary>
/// Disponibilidad y reserva de la radio para packet y ARDOP. Packet exige el enlace con el TNC conectado; ARDOP exige el modem externo accesible en este equipo;
/// los dos exigen que la transmision este activada y con el aviso legal aceptado en el modulo de Packet (interruptor general de transmision), y reservan la
/// transmision (pausa baliza y digipeater) mientras dura la sesion.
/// </summary>
public sealed class ControlTransporteRadioServicio : IControlTransporteRadio
{
    private readonly IEnlaceTnc _enlace;
    private readonly IControladorTransmision _controlador;
    private readonly RepositorioConfiguracionCorreo _configuracion;

    /// <summary>Crea el adaptador.</summary>
    /// <param name="enlace">Enlace con el TNC.</param>
    /// <param name="controlador">Controlador de transmision.</param>
    /// <param name="configuracion">Configuracion del correo.</param>
    public ControlTransporteRadioServicio(IEnlaceTnc enlace, IControladorTransmision controlador, RepositorioConfiguracionCorreo configuracion)
    {
        _enlace = enlace ?? throw new ArgumentNullException(nameof(enlace));
        _controlador = controlador ?? throw new ArgumentNullException(nameof(controlador));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <inheritdoc />
    public async Task<DisponibilidadTransporte> ConsultarAsync(TransporteCorreo transporte, CancellationToken ct)
    {
        if (transporte == TransporteCorreo.Internet)
        {
            return new DisponibilidadTransporte(true, null);
        }

        EstadoTransmision estado = _controlador.Estado;
        if (!estado.Activada || !estado.AvisoLegalAceptado)
        {
            return new DisponibilidadTransporte(false, "transmision_desactivada");
        }

        if (transporte == TransporteCorreo.Packet)
        {
            return _enlace.Estado == EstadoEnlaceTnc.Conectado
                ? new DisponibilidadTransporte(true, null)
                : new DisponibilidadTransporte(false, CausasCorreo.TncSinRespuesta);
        }

        bool modem = await ModemAccesibleAsync(_configuracion.Actual.PuertoModemArdop, ct).ConfigureAwait(false);
        return modem ? new DisponibilidadTransporte(true, null) : new DisponibilidadTransporte(false, CausasCorreo.ModemNoDisponible);
    }

    /// <inheritdoc />
    public IDisposable? Reservar(TransporteCorreo transporte, TimeSpan duracion, out string? ocupadoPor)
    {
        return _controlador.Reservar("winlink", duracion, out ocupadoPor);
    }

    private static async Task<bool> ModemAccesibleAsync(int puerto, CancellationToken ct)
    {
        try
        {
            using System.Net.Sockets.TcpClient cliente = new();
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromMilliseconds(1500));
            await cliente.ConnectAsync(System.Net.IPAddress.Loopback, puerto, limite.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or OperationCanceledException or IOException)
        {
            return false;
        }
    }
}

/// <summary>
/// Al arrancar: aplica las migraciones del buzon, siembra las plantillas de fabrica, devuelve a la cola lo que quedo "enviando" por un cierre brusco y limpia
/// las carpetas de sesion y los procesos de la pasarela que quedaron de la ejecucion anterior. Si algo falla, el modulo queda no disponible (degradacion
/// elegante) y el resto de la aplicacion sigue funcionando.
/// </summary>
public sealed class InicializadorCorreo : IHostedService
{
    private readonly Microsoft.EntityFrameworkCore.IDbContextFactory<ContextoCorreoRadio> _fabrica;
    private readonly ServicioBuzon _buzon;
    private readonly IRepositorioCorreo _repositorio;
    private readonly string _carpetaSesiones;
    private readonly ILogger<InicializadorCorreo> _logger;

    /// <summary>Crea el inicializador.</summary>
    /// <param name="fabrica">Fabrica de contextos.</param>
    /// <param name="buzon">Servicio del buzon.</param>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="carpetaSesiones">Carpeta raiz de sesiones de la pasarela.</param>
    /// <param name="logger">Registro.</param>
    public InicializadorCorreo(
        Microsoft.EntityFrameworkCore.IDbContextFactory<ContextoCorreoRadio> fabrica,
        ServicioBuzon buzon,
        IRepositorioCorreo repositorio,
        string carpetaSesiones,
        ILogger<InicializadorCorreo> logger)
    {
        _fabrica = fabrica;
        _buzon = buzon;
        _repositorio = repositorio;
        _carpetaSesiones = carpetaSesiones;
        _logger = logger;
    }

    /// <summary>True cuando el buzon esta listo para usarse.</summary>
    public bool Listo { get; private set; }

    /// <summary>Motivo tecnico si el buzon no se pudo iniciar.</summary>
    public string? Error { get; private set; }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            string? carpetaCorreo = Path.GetDirectoryName(_carpetaSesiones);
            if (!string.IsNullOrWhiteSpace(carpetaCorreo))
            {
                CarpetaPrivada.Crear(carpetaCorreo);
            }

            int limpiadas = PasarelaPat.LimpiarSesionesAnteriores(_carpetaSesiones, _logger);
            if (limpiadas > 0)
            {
                _logger.LogWarning("Se limpiaron {Carpetas} carpeta(s) de sesion de Winlink de una ejecucion anterior.", limpiadas);
            }

            await using (ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(cancellationToken).ConfigureAwait(false))
            {
                await contexto.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            }

            await _buzon.SembrarPlantillasDeFabricaAsync(cancellationToken).ConfigureAwait(false);
            int restablecidos = await _repositorio.RestablecerEnviandoAsync(cancellationToken).ConfigureAwait(false);
            if (restablecidos > 0)
            {
                _logger.LogWarning("{Mensajes} mensaje(s) que quedaron enviando vuelven a la cola de salida.", restablecidos);
            }

            Listo = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Error = ex.GetType().Name;
            _logger.LogError(ex, "El correo de radio no se pudo iniciar; el modulo queda no disponible.");
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Inicia las sesiones programadas por Internet con las mismas comprobaciones que una manual. Nunca programa sesiones de radio (no se transmite sin que
/// el usuario lo ordene) ni lo hace con las programadas desactivadas.
/// </summary>
public sealed class ServicioSesionesProgramadas : BackgroundService
{
    private readonly RepositorioConfiguracionCorreo _configuracion;
    private readonly ServicioSesionCorreo _sesiones;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioSesionesProgramadas> _logger;
    private DateTimeOffset _ultima;

    /// <summary>Crea el servicio.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="sesiones">Servicio de sesiones.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro.</param>
    public ServicioSesionesProgramadas(RepositorioConfiguracionCorreo configuracion, ServicioSesionCorreo sesiones, TimeProvider reloj, ILogger<ServicioSesionesProgramadas> logger)
    {
        _configuracion = configuracion;
        _sesiones = sesiones;
        _reloj = reloj;
        _logger = logger;
        _ultima = reloj.GetUtcNow();
    }

    /// <summary>Instante de la proxima sesion programada, o nulo.</summary>
    public DateTimeOffset? Proxima => PlanificadorSesiones.Proxima(_configuracion.Actual, _ultima);

    /// <summary>Evalua si toca iniciar una sesion y la inicia. Lo llama el temporizador; es publico para poder probarlo.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>True si se intento una sesion.</returns>
    public async Task<bool> EvaluarAsync(CancellationToken ct)
    {
        ConfiguracionCorreo config = _configuracion.Actual;
        DateTimeOffset ahora = _reloj.GetUtcNow();
        if (config.Transporte != TransporteCorreo.Internet && !config.ModoDemostracion)
        {
            return false;
        }

        if (!PlanificadorSesiones.Toca(config, _ultima, ahora) || _sesiones.EnCurso)
        {
            return false;
        }

        _ultima = ahora;
        try
        {
            await _sesiones.IniciarAsync(null, ct).ConfigureAwait(false);
        }
        catch (ErrorCorreoException ex)
        {
            _logger.LogInformation("La sesion programada de Winlink no empezo: {Codigo}.", ex.Codigo);
        }

        return true;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer temporizador = new(TimeSpan.FromSeconds(30));
        try
        {
            while (await temporizador.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await EvaluarAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Fallo inesperado al evaluar las sesiones programadas de Winlink.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Cierre de la aplicacion.
        }
    }
}

/// <summary>
/// Arranca y para el modulo de correo de radio (inicializacion del buzon, puente de progreso y sesiones programadas) con degradacion elegante: si algo del modulo no se
/// puede construir o iniciar, se registra y el resto de la aplicacion sigue funcionando.
/// </summary>
public sealed class ArranqueCorreo : IHostedService
{
    private readonly IServiceProvider _servicios;
    private readonly ILogger<ArranqueCorreo> _logger;
    private readonly List<IHostedService> _iniciados = [];

    /// <summary>Crea el arranque.</summary>
    /// <param name="servicios">Proveedor de servicios.</param>
    /// <param name="logger">Registro.</param>
    public ArranqueCorreo(IServiceProvider servicios, ILogger<ArranqueCorreo> logger)
    {
        _servicios = servicios;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            InicializadorCorreo inicializador = _servicios.GetRequiredService<InicializadorCorreo>();
            await inicializador.StartAsync(cancellationToken).ConfigureAwait(false);
            if (!inicializador.Listo)
            {
                return;
            }

            IHostedService[] tareas =
            [
                _servicios.GetRequiredService<PuenteProgresoCorreo>(),
                _servicios.GetRequiredService<ServicioSesionesProgramadas>()
            ];
            foreach (IHostedService tarea in tareas)
            {
                await tarea.StartAsync(cancellationToken).ConfigureAwait(false);
                _iniciados.Add(tarea);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "El modulo de correo de radio no se pudo iniciar; el resto de la aplicacion sigue funcionando.");
        }
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (IHostedService tarea in _iniciados.AsEnumerable().Reverse())
        {
            await tarea.StopAsync(cancellationToken).ConfigureAwait(false);
        }

        _iniciados.Clear();
    }
}

/// <summary>Registro en DI del correo de radio (Winlink). Todo arranca desactivado: no se transmite nada sin que el usuario inicie una sesion.</summary>
public static class ConfiguracionCorreoServicioExtensiones
{
    /// <summary>Registra el buzon, la pasarela, las sesiones y las tareas de fondo del correo de radio.</summary>
    /// <param name="servicios">Coleccion de servicios.</param>
    /// <param name="configuracion">Configuracion (<c>ControlRig:CarpetaDatos</c> para la carpeta de datos).</param>
    /// <returns>La misma coleccion.</returns>
    public static IServiceCollection AgregarCorreoServicio(this IServiceCollection servicios, IConfiguration? configuracion = null)
    {
        string carpeta = configuracion?["ControlRig:CarpetaDatos"] is { Length: > 0 } configurada
            ? configurada
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadioAficionado");
        string carpetaCorreo = Path.Combine(carpeta, "correo");
        string carpetaSesiones = Path.Combine(carpetaCorreo, "sesiones");

        servicios.AgregarCorreoSqlite(Path.Combine(carpetaCorreo, "correo.db"));
        servicios.AddSingleton(_ => new RepositorioConfiguracionCorreo(Path.Combine(carpeta, "correo.json")));
        servicios.AddSingleton<Func<ConfiguracionCorreo>>(sp => () => sp.GetRequiredService<RepositorioConfiguracionCorreo>().Actual);

        servicios.AddSingleton(_ => new ProtectorDatosLocales(Path.Combine(carpetaCorreo, "seguridad")));
        servicios.AddSingleton<IProtectorDatosLocales>(sp => sp.GetRequiredService<ProtectorDatosLocales>());
        servicios.AddSingleton<CifradorBuzon>();
        servicios.AddSingleton<IRepositorioCorreo, RepositorioCorreo>();
        servicios.AddSingleton<ICodecMensajeB2f, CodecMensajeB2f>();
        servicios.AddSingleton<IEstimadorEnvio, EstimadorEnvio>();
        servicios.AddSingleton<ServicioBuzon>();
        servicios.AddSingleton<IEncoladorCorreo, EncoladorCorreo>();

        servicios.AddSingleton<EjecutorProcesoExterno>();
        servicios.AddSingleton<IEjecutorProceso>(sp => sp.GetRequiredService<EjecutorProcesoExterno>());
        servicios.AddSingleton<VerificadorEjecutable>(sp => new VerificadorEjecutable(sp.GetRequiredService<IEjecutorProceso>()));
        servicios.AddSingleton<ServidorB2fSimulado>();
        servicios.AddSingleton<PasarelaSimulada>();
        servicios.AddSingleton(sp => new PasarelaPat(
            () => sp.GetRequiredService<RepositorioConfiguracionCorreo>().Actual.RutaPasarela,
            sp.GetRequiredService<IEjecutorProceso>(),
            sp.GetRequiredService<ICodecMensajeB2f>(),
            carpetaSesiones,
            sp.GetRequiredService<VerificadorEjecutable>(),
            sp.GetService<ILogger<PasarelaPat>>(),
            huellaConfirmada: () => sp.GetRequiredService<RepositorioConfiguracionCorreo>().Actual.HuellaConfirmada));
        servicios.AddSingleton<IProveedorPasarela, ProveedorPasarelaServicio>();
        servicios.AddSingleton<IVerificadorPasarela, VerificadorPasarelaServicio>();
        servicios.AddSingleton<IControlTransporteRadio, ControlTransporteRadioServicio>();

        servicios.AddSingleton(sp => new ServicioSesionCorreo(
            sp.GetRequiredService<Func<ConfiguracionCorreo>>(),
            sp.GetRequiredService<IRepositorioCorreo>(),
            sp.GetRequiredService<ServicioBuzon>(),
            sp.GetRequiredService<IAlmacenCredenciales>(),
            sp.GetRequiredService<IProveedorPasarela>(),
            sp.GetRequiredService<IVerificadorPasarela>(),
            sp.GetRequiredService<IControlTransporteRadio>(),
            System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable,
            sp.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping,
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<ServicioSesionCorreo>>()));
        // Resolucion perezosa: si el contexto del buzon no esta registrado (por ejemplo en pruebas que lo sustituyen), la copia de seguridad sigue
        // funcionando sin esta fuente.
        servicios.AddSingleton<IFuenteBackup>(sp => new FuenteBackupCorreo(
            () => sp.GetService<Microsoft.EntityFrameworkCore.IDbContextFactory<ContextoCorreoRadio>>(),
            () => sp.GetService<RepositorioConfiguracionCorreo>()?.Actual ?? new ConfiguracionCorreo()));

        servicios.AddSingleton(sp => new InicializadorCorreo(
            sp.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<ContextoCorreoRadio>>(),
            sp.GetRequiredService<ServicioBuzon>(),
            sp.GetRequiredService<IRepositorioCorreo>(),
            carpetaSesiones,
            sp.GetRequiredService<ILogger<InicializadorCorreo>>()));
        servicios.AddSingleton<ServicioSesionesProgramadas>(sp => new ServicioSesionesProgramadas(
            sp.GetRequiredService<RepositorioConfiguracionCorreo>(),
            sp.GetRequiredService<ServicioSesionCorreo>(),
            sp.GetService<TimeProvider>() ?? TimeProvider.System,
            sp.GetRequiredService<ILogger<ServicioSesionesProgramadas>>()));
        servicios.AddSingleton<PuenteProgresoCorreo>();
        servicios.AddHostedService<ArranqueCorreo>();
        return servicios;
    }
}
