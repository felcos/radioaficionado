using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Infraestructura.Confirmaciones;

/// <summary>
/// Un ciclo de la automatización de confirmaciones: decide si toca enviar o descargar y lo hace, con avisos.
/// </summary>
/// <remarks>
/// <para><b>Para qué sirve:</b> envío automático (al guardar o periódico) y descarga periódica. Todo está desactivado por defecto;
/// con el modo desactivado el ciclo no hace nada (ni envía ni descarga).</para>
/// <para><b>Resiliencia:</b> el envío reutiliza el disyuntor y los reintentos con espera creciente de <see cref="IServicioEnvioConfirmaciones"/>
/// (5 fallos seguidos pausan los reintentos y se avisa). La descarga tiene su propio contador: 5 fallos seguidos pausan 60 minutos.</para>
/// <para><b>"Al guardar":</b> se detecta un contacto nuevo comparando el número de contactos cada 30 s (cubre cualquier origen:
/// registro, importación o sincronización), así el envío ocurre en menos de 60 s. Además se revisa cada 10 minutos por si hubo ediciones.</para>
/// <para><b>Registro DI:</b> Singleton; crea un ámbito por ciclo para resolver los servicios con ámbito.</para>
/// </remarks>
public sealed class EjecutorAutomatizacionConfirmaciones
{
    /// <summary>Pausa de la descarga automática tras fallos repetidos, en minutos.</summary>
    public const int PausaDescargaMinutos = 60;

    /// <summary>Fallos seguidos de descarga que abren la pausa.</summary>
    public const int FallosDescargaParaPausar = 5;

    /// <summary>Minutos entre revisiones completas de pendientes en modo "al guardar".</summary>
    public const int RevisionCompletaMinutos = 10;

    private static readonly ServicioExterno[] _serviciosEnLinea =
    {
        ServicioExterno.LoTW, ServicioExterno.EQsl, ServicioExterno.ClubLog
    };

    private static readonly ServicioExterno[] _serviciosConDescarga =
    {
        ServicioExterno.LoTW, ServicioExterno.EQsl
    };

    private readonly IServiceScopeFactory _ambitos;
    private readonly EstadoAutomatizacionConfirmaciones _estado;
    private readonly ControlEnviosConfirmaciones _control;
    private readonly TimeProvider _tiempo;
    private readonly ILogger<EjecutorAutomatizacionConfirmaciones> _logger;

    /// <summary>
    /// Crea el ejecutor.
    /// </summary>
    /// <param name="ambitos">Fábrica de ámbitos de DI.</param>
    /// <param name="estado">Estado en memoria de la automatización.</param>
    /// <param name="control">Control de envíos en curso y disyuntor.</param>
    /// <param name="tiempo">Proveedor de tiempo.</param>
    /// <param name="logger">Registro.</param>
    public EjecutorAutomatizacionConfirmaciones(
        IServiceScopeFactory ambitos,
        EstadoAutomatizacionConfirmaciones estado,
        ControlEnviosConfirmaciones control,
        TimeProvider tiempo,
        ILogger<EjecutorAutomatizacionConfirmaciones> logger)
    {
        ArgumentNullException.ThrowIfNull(ambitos);
        ArgumentNullException.ThrowIfNull(estado);
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(tiempo);
        ArgumentNullException.ThrowIfNull(logger);

        _ambitos = ambitos;
        _estado = estado;
        _control = control;
        _tiempo = tiempo;
        _logger = logger;
    }

    /// <summary>
    /// Ejecuta un ciclo. Nunca lanza por fallos de un servicio (los registra como aviso); solo propaga la cancelación.
    /// </summary>
    /// <param name="ct">Token de cancelación.</param>
    public async Task EjecutarCicloAsync(CancellationToken ct)
    {
        using IServiceScope ambito = _ambitos.CreateScope();
        IServiceProvider proveedor = ambito.ServiceProvider;

        IServicioConfiguracion configuracion = proveedor.GetRequiredService<IServicioConfiguracion>();
        ConfiguracionCompleta completa = await configuracion.CargarAsync(ct).ConfigureAwait(false);
        AutomatizacionConfirmaciones a = completa.Confirmaciones.Automatizacion;

        bool envio = a.ModoEnvio != ModoEnvioAutomatico.Desactivado && a.ServiciosEnvio.Count > 0;
        bool descarga = a.DescargaPeriodica && a.ServiciosDescarga.Count > 0;
        SincronizacionWebConfirmaciones sincronizacionWeb = completa.Confirmaciones.SincronizacionWeb;
        if (!envio && !descarga && !sincronizacionWeb.Activada)
        {
            return;
        }

        if (!envio && !descarga)
        {
            await SincronizarConLaWebAsync(proveedor, sincronizacionWeb, ct).ConfigureAwait(false);
            return;
        }

        IServicioPanelConfirmaciones panel = proveedor.GetRequiredService<IServicioPanelConfirmaciones>();
        IServicioConfirmaciones confirmaciones = proveedor.GetRequiredService<IServicioConfirmaciones>();
        IRepositorioQso repositorioQso = proveedor.GetRequiredService<IRepositorioQso>();

        await panel.AplicarConfiguracionAsync(ct).ConfigureAwait(false);

        if (envio)
        {
            foreach (ServicioExterno servicio in a.ServiciosEnvio.Where(s => _serviciosEnLinea.Contains(s)).Distinct())
            {
                await EjecutarProtegidoAsync(servicio, a, () => ProcesarEnvioAsync(servicio, a, panel, confirmaciones, repositorioQso, ct), ct)
                    .ConfigureAwait(false);
            }
        }

        if (descarga)
        {
            foreach (ServicioExterno servicio in a.ServiciosDescarga.Where(s => _serviciosConDescarga.Contains(s)).Distinct())
            {
                await EjecutarProtegidoAsync(servicio, a, () => ProcesarDescargaAsync(servicio, a, panel, confirmaciones, ct), ct)
                    .ConfigureAwait(false);
            }
        }

        await SincronizarConLaWebAsync(proveedor, sincronizacionWeb, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Paso opcional (Fase 7): refleja en la Web el estado de confirmaciones. Respeta el intervalo configurado y nunca propaga fallos.
    /// </summary>
    private async Task SincronizarConLaWebAsync(IServiceProvider proveedor, SincronizacionWebConfirmaciones ajustes, CancellationToken ct)
    {
        ISincronizadorConfirmaciones? sincronizador = proveedor.GetService<ISincronizadorConfirmaciones>();
        EstadoSincronizacionConfirmaciones? estadoWeb = proveedor.GetService<EstadoSincronizacionConfirmaciones>();
        if (sincronizador is null || !ajustes.Activada)
        {
            return;
        }

        DateTimeOffset ahora = _tiempo.GetUtcNow();
        TimeSpan intervalo = TimeSpan.FromMinutes(Math.Max(SincronizacionWebConfirmaciones.IntervaloMinimoMinutos, ajustes.IntervaloMinutos));
        if (estadoWeb?.UltimoIntento is DateTimeOffset ultimo && ahora - ultimo < intervalo)
        {
            return;
        }

        try
        {
            await sincronizador.SincronizarAsync(false, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Falló la sincronización automática del estado de confirmaciones con la Web.");
        }
    }

    private async Task EjecutarProtegidoAsync(ServicioExterno servicio, AutomatizacionConfirmaciones a, Func<Task> accion, CancellationToken ct)
    {
        try
        {
            await accion().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fallo en el ciclo automático de confirmaciones de {Servicio}.", servicio);
            _estado.AgregarAviso(new AvisoAutomatizacion(
                _tiempo.GetUtcNow(),
                NivelAviso.Error,
                servicio,
                $"El ciclo automático de {servicio} falló: {ex.Message}"));
        }
    }

    private async Task ProcesarEnvioAsync(
        ServicioExterno servicio,
        AutomatizacionConfirmaciones a,
        IServicioPanelConfirmaciones panel,
        IServicioConfirmaciones confirmaciones,
        IRepositorioQso repositorioQso,
        CancellationToken ct)
    {
        DateTimeOffset ahora = _tiempo.GetUtcNow();

        if (!await confirmaciones.ObtenerEstadoAsync(servicio, ct).ConfigureAwait(false))
        {
            Avisar(a, NivelAviso.Advertencia, servicio, $"{servicio}:sinconfig", $"Envío automático a {servicio} omitido: el servicio no está configurado (usuario y contraseña).");
            return;
        }

        if (_control.EstaPausado(servicio, out DateTimeOffset hasta))
        {
            Avisar(a, NivelAviso.Advertencia, servicio, $"{servicio}:pausa:{hasta:O}", $"Envíos automáticos a {servicio} en pausa por fallos repetidos hasta las {hasta.ToLocalTime():HH:mm}.");
            return;
        }

        bool toca;
        if (a.ModoEnvio == ModoEnvioAutomatico.Periodico)
        {
            DateTimeOffset? ultimo = _estado.ObtenerUltimoEnvio(servicio);
            toca = ultimo is null || ahora - ultimo.Value >= TimeSpan.FromMinutes(Math.Max(AutomatizacionConfirmaciones.IntervaloMinimoMinutos, a.IntervaloEnvioMinutos));
        }
        else
        {
            int conteo = await repositorioQso.ContarAsync(ct).ConfigureAwait(false);
            int? visto = _estado.ObtenerConteoVisto(servicio);
            DateTimeOffset? ultimaComprobacion = _estado.ObtenerUltimaComprobacion(servicio);
            toca = visto is null
                   || conteo != visto.Value
                   || ultimaComprobacion is null
                   || ahora - ultimaComprobacion.Value >= TimeSpan.FromMinutes(RevisionCompletaMinutos);
            _estado.RegistrarConteoVisto(servicio, conteo);
            if (toca)
            {
                _estado.RegistrarComprobacion(servicio, ahora);
            }
        }

        if (!toca)
        {
            return;
        }

        ResumenEnvio resumen = await panel.EnviarAsync(servicio, ct).ConfigureAwait(false);
        _estado.RegistrarEnvio(servicio, ahora);

        if (resumen.EnCurso)
        {
            return;
        }

        if (resumen.Pausado)
        {
            Avisar(a, NivelAviso.Advertencia, servicio, null, $"Envíos automáticos a {servicio} en pausa por fallos repetidos. {resumen.Mensaje}");
            return;
        }

        if (resumen.Enviados > 0)
        {
            Avisar(a, NivelAviso.Informacion, servicio, null, $"{resumen.Enviados} contacto(s) enviados automáticamente a {servicio}.");
        }

        if (resumen.Rechazados > 0)
        {
            Avisar(a, NivelAviso.Advertencia, servicio, null, $"{resumen.Rechazados} contacto(s) rechazados al enviar a {servicio}: revisa el panel.");
        }

        if (resumen.Pendientes > 0 && resumen.Enviados == 0)
        {
            Avisar(a, NivelAviso.Advertencia, servicio, null, $"{resumen.Pendientes} contacto(s) siguen sin enviar a {servicio}. {resumen.Mensaje}");
        }
    }

    private async Task ProcesarDescargaAsync(
        ServicioExterno servicio,
        AutomatizacionConfirmaciones a,
        IServicioPanelConfirmaciones panel,
        IServicioConfirmaciones confirmaciones,
        CancellationToken ct)
    {
        DateTimeOffset ahora = _tiempo.GetUtcNow();

        if (_estado.DescargaPausada(servicio, ahora))
        {
            return;
        }

        if (!await confirmaciones.ObtenerEstadoAsync(servicio, ct).ConfigureAwait(false))
        {
            Avisar(a, NivelAviso.Advertencia, servicio, $"{servicio}:sinconfig-descarga", $"Descarga automática de {servicio} omitida: el servicio no está configurado.");
            return;
        }

        DateTimeOffset? ultima = _estado.ObtenerUltimaDescarga(servicio);
        bool toca = ultima is null || ahora - ultima.Value >= TimeSpan.FromHours(Math.Max(1, a.IntervaloDescargaHoras));
        if (!toca)
        {
            return;
        }

        try
        {
            ResultadoDescarga resultado = await panel.DescargarAsync(servicio, ct).ConfigureAwait(false);
            _estado.RegistrarDescarga(servicio, ahora);
            _estado.RegistrarExitoDescarga(servicio);

            if (resultado.NuevasConfirmadas > 0)
            {
                Avisar(a, NivelAviso.Informacion, servicio, null, $"{resultado.NuevasConfirmadas} confirmación(es) nueva(s) en {servicio}.");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _estado.RegistrarDescarga(servicio, ahora);
            bool pausa = _estado.RegistrarFalloDescarga(servicio, ahora, FallosDescargaParaPausar, TimeSpan.FromMinutes(PausaDescargaMinutos));
            _logger.LogWarning(ex, "Falló la descarga automática de {Servicio}.", servicio);
            _estado.AgregarAviso(new AvisoAutomatizacion(
                ahora,
                pausa ? NivelAviso.Advertencia : NivelAviso.Error,
                servicio,
                pausa
                    ? $"La descarga automática de {servicio} se pausa {PausaDescargaMinutos} min tras {FallosDescargaParaPausar} fallos seguidos."
                    : $"Falló la descarga automática de {servicio}: {ex.Message}"));
        }
    }

    private void Avisar(AutomatizacionConfirmaciones a, NivelAviso nivel, ServicioExterno servicio, string? claveUnica, string mensaje)
    {
        if (!a.AvisarNovedades)
        {
            return;
        }

        AvisoAutomatizacion aviso = new(_tiempo.GetUtcNow(), nivel, servicio, mensaje);
        if (claveUnica is null)
        {
            _estado.AgregarAviso(aviso);
        }
        else
        {
            _estado.AgregarAvisoUnico(claveUnica, aviso);
        }
    }
}

/// <summary>
/// Bucle que ejecuta periódicamente el ciclo de automatización. Lo alojan el Servicio web local y el Escritorio.
/// </summary>
/// <remarks>
/// Si el Servicio local y el Escritorio están abiertos a la vez, solo uno ejecuta la automatización: se adquiere un
/// bloqueo de fichero exclusivo (<c>automatizacion-confirmaciones.lock</c> en la carpeta de datos del usuario) para no
/// enviar los mismos contactos dos veces. Quien no obtiene el bloqueo reintenta en cada ciclo.
/// </remarks>
public sealed class BucleAutomatizacionConfirmaciones
{
    /// <summary>Intervalo entre ciclos (garantiza el envío "al guardar" en menos de 60 s).</summary>
    public static readonly TimeSpan IntervaloCiclo = TimeSpan.FromSeconds(30);

    /// <summary>Espera inicial para no competir con el arranque de la aplicación.</summary>
    public static readonly TimeSpan EsperaInicial = TimeSpan.FromSeconds(15);

    private readonly EjecutorAutomatizacionConfirmaciones _ejecutor;
    private readonly ILogger<BucleAutomatizacionConfirmaciones> _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly string _rutaBloqueo;
    private readonly RadioAficionado.Dominio.Demo.IServicioModoDemo? _demo;
    private FileStream? _bloqueo;
    private bool _avisadoSinBloqueo;

    /// <summary>
    /// Crea el bucle.
    /// </summary>
    /// <param name="ejecutor">Ejecutor del ciclo.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="esperar">Función de espera (null usa <see cref="Task.Delay(TimeSpan, CancellationToken)"/>; para pruebas).</param>
    /// <param name="rutaBloqueo">Ruta del fichero de bloqueo; null usa la carpeta de datos del usuario; cadena vacía desactiva el bloqueo.</param>
    public BucleAutomatizacionConfirmaciones(
        EjecutorAutomatizacionConfirmaciones ejecutor,
        ILogger<BucleAutomatizacionConfirmaciones> logger,
        Func<TimeSpan, CancellationToken, Task>? esperar = null,
        string? rutaBloqueo = null,
        RadioAficionado.Dominio.Demo.IServicioModoDemo? demo = null)
    {
        ArgumentNullException.ThrowIfNull(ejecutor);
        ArgumentNullException.ThrowIfNull(logger);
        _demo = demo;

        _ejecutor = ejecutor;
        _logger = logger;
        _esperar = esperar ?? Task.Delay;
        _rutaBloqueo = rutaBloqueo ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RadioAficionado",
            "automatizacion-confirmaciones.lock");
    }

    /// <summary>
    /// Ejecuta ciclos hasta que se cancele el token. Un fallo en un ciclo se registra y el bucle continúa.
    /// </summary>
    /// <param name="ct">Token de cancelación.</param>
    public async Task EjecutarAsync(CancellationToken ct)
    {
        try
        {
            await _esperar(EsperaInicial, ct).ConfigureAwait(false);

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    // Modo demo o reproduccion: no se envia nada a LoTW, eQSL ni Club Log.
                    if (_demo?.EsSimulado != true && TryAdquirirBloqueo())
                    {
                        await _ejecutor.EjecutarCicloAsync(ct).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Fallo inesperado en el ciclo de automatización de confirmaciones.");
                }

                await _esperar(IntervaloCiclo, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal de la aplicación.
        }
        finally
        {
            _bloqueo?.Dispose();
            _bloqueo = null;
        }
    }

    private bool TryAdquirirBloqueo()
    {
        if (_rutaBloqueo.Length == 0 || _bloqueo is not null)
        {
            return true;
        }

        try
        {
            string? carpeta = Path.GetDirectoryName(_rutaBloqueo);
            if (!string.IsNullOrWhiteSpace(carpeta))
            {
                Directory.CreateDirectory(carpeta);
            }

            _bloqueo = new FileStream(_rutaBloqueo, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            _avisadoSinBloqueo = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_avisadoSinBloqueo)
            {
                _logger.LogInformation("Otra instancia ejecuta ya la automatización de confirmaciones; este proceso espera.");
                _avisadoSinBloqueo = true;
            }

            return false;
        }
    }
}
