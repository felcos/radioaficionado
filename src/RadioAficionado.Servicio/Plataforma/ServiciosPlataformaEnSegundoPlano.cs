using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Servicio.Plataforma;

/// <summary>
/// Tarea en segundo plano que crea las copias periodicas (comprueba cada 15 minutos si toca). Respeta <c>BackupAutomatico</c> de la configuracion general
/// y los ajustes de copias de la plataforma; un fallo se anota y no tumba el Servicio.
/// </summary>
public sealed class ServicioPlanificadorBackups : BackgroundService
{
    private readonly PlanificadorBackups _planificador;
    private readonly IServicioConfiguracion _configuracion;
    private readonly ILogger<ServicioPlanificadorBackups> _logger;
    private readonly bool _habilitado;

    /// <summary>Crea el servicio.</summary>
    /// <param name="planificador">Planificador.</param>
    /// <param name="configuracion">Configuracion de la aplicacion.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="habilitado">False para no hacer nada (pruebas).</param>
    public ServicioPlanificadorBackups(PlanificadorBackups planificador, IServicioConfiguracion configuracion, ILogger<ServicioPlanificadorBackups> logger, bool habilitado = true)
    {
        _habilitado = habilitado;
        _planificador = planificador ?? throw new ArgumentNullException(nameof(planificador));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_habilitado)
        {
            return;
        }

        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if ((await _configuracion.CargarAsync(stoppingToken).ConfigureAwait(false)).General.BackupAutomatico)
                    {
                        ResultadoPlanificador r = await _planificador.EjecutarSiProcedeAsync(stoppingToken).ConfigureAwait(false);
                        if (r.Codigo is "creada" or "fallo")
                        {
                            _logger.LogInformation("Copia automatica: {Codigo} ({Borradas} antiguas borradas).", r.Codigo, r.Borradas);
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "La pasada de copias automaticas fallo.");
                }

                await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal del Servicio.
        }
    }
}

/// <summary>
/// Emite al emisor de webhooks el evento <c>contacto.guardado</c> cada vez que se guarda un contacto (solo datos minimos: indicativo, banda, modo y hora).
/// Sin destinos configurados no hace nada.
/// </summary>
public sealed class ServicioWebhooksEventos : IHostedService
{
    private readonly IPublicadorQsoGuardado _publicador;
    private readonly IEmisorWebhooks _emisor;
    private readonly ILogger<ServicioWebhooksEventos> _logger;
    private EventHandler<QsoGuardadoArgs>? _manejador;

    /// <summary>Crea el servicio.</summary>
    /// <param name="publicador">Publicador de contactos guardados.</param>
    /// <param name="emisor">Emisor de webhooks.</param>
    /// <param name="logger">Registro.</param>
    public ServicioWebhooksEventos(IPublicadorQsoGuardado publicador, IEmisorWebhooks emisor, ILogger<ServicioWebhooksEventos> logger)
    {
        _publicador = publicador ?? throw new ArgumentNullException(nameof(publicador));
        _emisor = emisor ?? throw new ArgumentNullException(nameof(emisor));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _manejador = (_, argumentos) => _ = EmitirAsync(argumentos);
        _publicador.QsoGuardado += _manejador;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_manejador is not null)
        {
            _publicador.QsoGuardado -= _manejador;
        }

        return Task.CompletedTask;
    }

    private async Task EmitirAsync(QsoGuardadoArgs argumentos)
    {
        try
        {
            object datos = new
            {
                indicativo = argumentos.Qso.IndicativoContacto.ToString(),
                frecuenciaHz = argumentos.Qso.Frecuencia.Hz,
                modo = argumentos.Qso.Modo.ToString(),
                fechaUtc = argumentos.Qso.FechaHoraInicio.UtcDateTime,
                origen = argumentos.Origen
            };
            await _emisor.EmitirAsync("contacto.guardado", datos).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo emitir el webhook de contacto guardado.");
        }
    }
}

/// <summary>
/// Credencial de sesion local automatica: al arrancar el Servicio crea una credencial con todos los permisos (propietario <c>sesion-local</c>), revoca la
/// anterior y deja su valor en <c>sesion-local.token</c> (solo el propietario puede leerlo en Linux y macOS). Es lo que usan el Escritorio y el Lanzador, que no
/// piden credencial manual. Es la misma idea que el "token de sesion local" del control de radio: un solo mecanismo de credenciales.
/// </summary>
public sealed class ServicioSesionLocal : IHostedService
{
    /// <summary>Propietario de las credenciales de sesion.</summary>
    public const string Propietario = "sesion-local";

    /// <summary>Nombre del fichero que contiene la credencial de sesion.</summary>
    public const string NombreFichero = "sesion-local.token";

    private readonly IAlmacenCredencialesLocales _almacen;
    private readonly string _carpetaDatos;
    private readonly ILogger<ServicioSesionLocal> _logger;
    private readonly bool _habilitado;

    /// <summary>Crea el servicio.</summary>
    /// <param name="almacen">Almacen de credenciales.</param>
    /// <param name="carpetaDatos">Carpeta de datos.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="habilitado">False para no hacer nada (pruebas).</param>
    public ServicioSesionLocal(IAlmacenCredencialesLocales almacen, string carpetaDatos, ILogger<ServicioSesionLocal> logger, bool habilitado = true)
    {
        _habilitado = habilitado;
        _almacen = almacen ?? throw new ArgumentNullException(nameof(almacen));
        _carpetaDatos = carpetaDatos;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_habilitado)
        {
            return;
        }

        try
        {
            await _almacen.RevocarDePropietarioAsync(Propietario, cancellationToken).ConfigureAwait(false);
            CredencialCreada creada = await _almacen.CrearAsync("Sesion local", PermisosLocales.Todos, Propietario, cancellationToken).ConfigureAwait(false);
            Directory.CreateDirectory(_carpetaDatos);
            string ruta = Path.Combine(_carpetaDatos, NombreFichero);
            // Escritura atomica (temporal y movimiento) con reintentos: un antivirus o un cliente que lee el fichero justo ahora puede bloquearlo un instante.
            for (int intento = 1; ; intento++)
            {
                try
                {
                    string temporal = ruta + "." + Guid.NewGuid().ToString("N")[..6] + ".tmp";
                    await File.WriteAllTextAsync(temporal, creada.Valor, cancellationToken).ConfigureAwait(false);
                    File.Move(temporal, ruta, overwrite: true);
                    break;
                }
                catch (IOException) when (intento < 5)
                {
                    await Task.Delay(100 * intento, cancellationToken).ConfigureAwait(false);
                }
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(ruta, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo crear la credencial de sesion local; los clientes locales sin navegador necesitaran una credencial manual.");
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
