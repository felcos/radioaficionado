using System.Globalization;
using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Aplicacion.Satelites;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Nativo.Rotador;

namespace RadioAficionado.Servicio.Satelites;

/// <summary>Cliente del hub de seguimiento (lo que el servidor envia a los paneles).</summary>
public interface IClienteHubSeguimiento
{
    /// <summary>Nueva foto del estado del seguimiento.</summary>
    /// <param name="estado">Estado serializado.</param>
    Task EstadoSeguimiento(InstantaneaDto estado);

    /// <summary>Alerta de un paso proximo.</summary>
    /// <param name="alerta">Alerta serializada.</param>
    Task AlertaPaso(AlertaPasoDto alerta);
}

/// <summary>Hub local de solo lectura del seguimiento (las ordenes viajan por la API local protegida, no por el hub).</summary>
public sealed class HubSeguimiento : Hub<IClienteHubSeguimiento>
{
    private readonly IServicioSeguimientoSatelite _seguimiento;

    /// <summary>Crea el hub.</summary>
    /// <param name="seguimiento">Servicio de seguimiento.</param>
    public HubSeguimiento(IServicioSeguimientoSatelite seguimiento)
    {
        _seguimiento = seguimiento ?? throw new ArgumentNullException(nameof(seguimiento));
    }

    /// <inheritdoc />
    public override async Task OnConnectedAsync()
    {
        await Clients.Caller.EstadoSeguimiento(InstantaneaDto.Desde(_seguimiento.Instantanea)).ConfigureAwait(false);
        await base.OnConnectedAsync().ConfigureAwait(false);
    }
}

/// <summary>Estado del seguimiento para la API y el hub (textos como codigos en minuscula, para i18n en el cliente).</summary>
public sealed record InstantaneaDto(
    string Estado,
    string Motivo,
    int Norad,
    string Satelite,
    string Transpondedor,
    double Azimut,
    double Elevacion,
    double DistanciaKm,
    double VelocidadRadialKmS,
    long DopplerBajadaHz,
    long DopplerSubidaHz,
    long BajadaHz,
    long SubidaHz,
    long BajadaNominalHz,
    long SubidaNominalHz,
    double? RotorAzimutObjetivo,
    double? RotorElevacionObjetivo,
    string Radio,
    string Rotor,
    double SegundosRestantes,
    double SegundosParaInicio,
    DateTime? AosUtc,
    DateTime? LosUtc,
    bool SoloMostrar,
    bool Simulacion,
    double? TonoAccesoHz,
    IReadOnlyList<string> Avisos,
    DateTime MomentoUtc)
{
    /// <summary>
    /// Convierte la foto del dominio en el DTO.
    /// </summary>
    /// <param name="s">Foto del dominio.</param>
    /// <returns>DTO con enumeraciones como texto.</returns>
    public static InstantaneaDto Desde(InstantaneaSeguimiento s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return new InstantaneaDto(
            s.Estado.ToString().ToLowerInvariant(),
            s.Motivo.ToString().ToLowerInvariant(),
            s.Norad,
            s.Satelite,
            s.Transpondedor,
            Math.Round(s.Azimut, 1),
            Math.Round(s.Elevacion, 1),
            Math.Round(s.DistanciaKm, 1),
            Math.Round(s.VelocidadRadialKmS, 3),
            s.DopplerBajadaHz,
            s.DopplerSubidaHz,
            s.BajadaHz,
            s.SubidaHz,
            s.BajadaNominalHz,
            s.SubidaNominalHz,
            s.RotorAzimutObjetivo.HasValue ? Math.Round(s.RotorAzimutObjetivo.Value, 1) : null,
            s.RotorElevacionObjetivo.HasValue ? Math.Round(s.RotorElevacionObjetivo.Value, 1) : null,
            s.Radio.ToString().ToLowerInvariant(),
            s.Rotor.ToString().ToLowerInvariant(),
            Math.Round(s.SegundosRestantes, 0),
            Math.Round(s.SegundosParaInicio, 0),
            s.AosUtc,
            s.LosUtc,
            s.SoloMostrar,
            s.Simulacion,
            s.TonoAccesoHz,
            s.Avisos,
            s.MomentoUtc);
    }
}

/// <summary>Alerta de un paso para la API y el hub.</summary>
public sealed record AlertaPasoDto(
    int Norad,
    string Satelite,
    string Indicativo,
    DateTime AosUtc,
    DateTime LosUtc,
    double ElevacionMaxima,
    double AzimutAos,
    double AzimutLos,
    string Direccion,
    double MinutosRestantes,
    string? SeguimientoAutomatico)
{
    /// <summary>
    /// Crea el DTO a partir de una alerta.
    /// </summary>
    /// <param name="alerta">Alerta del evaluador.</param>
    /// <param name="resultadoAutomatico">Resultado de intentar el seguimiento automatico (codigo), si estaba activo.</param>
    /// <returns>DTO.</returns>
    public static AlertaPasoDto Desde(AlertaPaso alerta, string? resultadoAutomatico)
    {
        ArgumentNullException.ThrowIfNull(alerta);
        PasoSatelite p = alerta.Paso;
        return new AlertaPasoDto(
            p.Satelite.NumeroNorad,
            p.Satelite.Nombre,
            p.Satelite.Indicativo,
            p.Aos,
            p.Los,
            Math.Round(p.ElevacionMaxima, 0),
            Math.Round(p.AzimutAos, 0),
            Math.Round(p.AzimutLos, 0),
            RosaDeVientos.Texto(p.AzimutAos) + ">" + RosaDeVientos.Texto(p.AzimutLos),
            Math.Round(alerta.MinutosRestantes, 1),
            resultadoAutomatico);
    }
}

/// <summary>Pasa las fotos del seguimiento al hub local (como mucho cinco por segundo, salvo cambios de estado).</summary>
public sealed class PuenteSeguimientoSignalR : IHostedService
{
    private readonly IServicioSeguimientoSatelite _seguimiento;
    private readonly IHubContext<HubSeguimiento, IClienteHubSeguimiento> _hub;
    private readonly ILogger<PuenteSeguimientoSignalR>? _logger;
    private EstadoSeguimiento _ultimoEstado = EstadoSeguimiento.Inactivo;
    private long _ultimoEnvio;

    /// <summary>Crea el puente.</summary>
    /// <param name="seguimiento">Servicio de seguimiento.</param>
    /// <param name="hub">Contexto del hub.</param>
    /// <param name="logger">Registro opcional.</param>
    public PuenteSeguimientoSignalR(IServicioSeguimientoSatelite seguimiento, IHubContext<HubSeguimiento, IClienteHubSeguimiento> hub, ILogger<PuenteSeguimientoSignalR>? logger = null)
    {
        _seguimiento = seguimiento ?? throw new ArgumentNullException(nameof(seguimiento));
        _hub = hub ?? throw new ArgumentNullException(nameof(hub));
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _seguimiento.Cambiado += AlCambiar;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _seguimiento.Cambiado -= AlCambiar;
        return Task.CompletedTask;
    }

    private void AlCambiar(object? remitente, InstantaneaSeguimiento foto)
    {
        long ahora = Environment.TickCount64;
        bool cambioDeEstado = foto.Estado != _ultimoEstado;
        if (!cambioDeEstado && ahora - _ultimoEnvio < 200)
        {
            return;
        }

        _ultimoEstado = foto.Estado;
        _ultimoEnvio = ahora;
        _ = EnviarAsync(foto);
    }

    private async Task EnviarAsync(InstantaneaSeguimiento foto)
    {
        try
        {
            await _hub.Clients.All.EstadoSeguimiento(InstantaneaDto.Desde(foto)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            _logger?.LogDebug(ex, "No se pudo enviar el estado del seguimiento al hub.");
        }
    }
}

/// <summary>
/// Alertas de pasos de los satelites favoritos y, si esta activado, inicio automatico del seguimiento. Filtra con los ajustes de cada
/// favorito y avisa con la antelacion configurada; el seguimiento automatico respeta las mismas garantias que el manual y exige la
/// confirmacion de zona de giro despejada vigente si hay rotor.
/// </summary>
public sealed class ServicioAlertasPasos : BackgroundService
{
    private static readonly TimeSpan _refrescoPasos = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _refrescoUbicacion = TimeSpan.FromMinutes(1);

    private readonly IRepositorioAjustesSeguimiento _ajustes;
    private readonly IFuenteElementosOrbitales _fuente;
    private readonly IServicioConfiguracion _configuracion;
    private readonly IServicioSeguimientoSatelite _seguimiento;
    private readonly IHubContext<HubSeguimiento, IClienteHubSeguimiento>? _hub;
    private readonly TimeProvider _tiempo;
    private readonly ILogger<ServicioAlertasPasos>? _logger;
    private readonly HashSet<(int Norad, DateTime Aos)> _avisados = new();
    private readonly List<AlertaPasoDto> _recientes = new();
    private readonly object _bloqueo = new();
    private List<PasoSatelite> _pasos = new();
    private DateTime _pasosCalculadosEn = DateTime.MinValue;
    private Coordenadas? _observador;
    private DateTime _observadorLeidoEn = DateTime.MinValue;
    private int _versionAjustes;
    private int _versionPasos = -1;

    /// <summary>Crea el servicio.</summary>
    /// <param name="ajustes">Ajustes de seguimiento.</param>
    /// <param name="fuente">Fuente de elementos orbitales.</param>
    /// <param name="configuracion">Configuracion de la aplicacion (ubicacion).</param>
    /// <param name="seguimiento">Servicio de seguimiento (para el inicio automatico).</param>
    /// <param name="hub">Hub local (opcional).</param>
    /// <param name="tiempo">Reloj (opcional).</param>
    /// <param name="logger">Registro (opcional).</param>
    public ServicioAlertasPasos(
        IRepositorioAjustesSeguimiento ajustes,
        IFuenteElementosOrbitales fuente,
        IServicioConfiguracion configuracion,
        IServicioSeguimientoSatelite seguimiento,
        IHubContext<HubSeguimiento, IClienteHubSeguimiento>? hub = null,
        TimeProvider? tiempo = null,
        ILogger<ServicioAlertasPasos>? logger = null)
    {
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _fuente = fuente ?? throw new ArgumentNullException(nameof(fuente));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _seguimiento = seguimiento ?? throw new ArgumentNullException(nameof(seguimiento));
        _hub = hub;
        _tiempo = tiempo ?? TimeProvider.System;
        _logger = logger;
        _ajustes.Cambiado += (_, _) => Interlocked.Increment(ref _versionAjustes);
    }

    /// <summary>Se produce al generar una alerta.</summary>
    public event EventHandler<AlertaPasoDto>? AlertaGenerada;

    /// <summary>Ultimas alertas generadas (mas reciente primero).</summary>
    public IReadOnlyList<AlertaPasoDto> Recientes
    {
        get
        {
            lock (_bloqueo)
            {
                return _recientes.ToList();
            }
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer temporizador = new(TimeSpan.FromSeconds(2));
        try
        {
            while (await temporizador.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await EvaluarAsync(_tiempo.GetUtcNow().UtcDateTime, stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger?.LogWarning(ex, "Error evaluando las alertas de pasos.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Servicio detenido.
        }
    }

    /// <summary>
    /// Evalua las alertas para un instante (lo invoca el temporizador; las pruebas lo invocan a mano).
    /// </summary>
    /// <param name="ahoraUtc">Instante UTC.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task EvaluarAsync(DateTime ahoraUtc, CancellationToken ct = default)
    {
        ConfiguracionSeguimiento cfg = _ajustes.Actual;
        if ((!cfg.AlertasActivadas && !cfg.SeguimientoAutomatico) || cfg.Favoritos.Count == 0)
        {
            return;
        }

        if (!_observador.HasValue || ahoraUtc - _observadorLeidoEn > _refrescoUbicacion)
        {
            ConfiguracionCompleta? completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
            _observador = UbicacionEstacion.Resolver(completa?.Estacion);
            _observadorLeidoEn = ahoraUtc;
        }

        if (!_observador.HasValue)
        {
            return;
        }

        if (_versionPasos != _versionAjustes || ahoraUtc - _pasosCalculadosEn > _refrescoPasos)
        {
            await RefrescarPasosAsync(cfg, _observador.Value, ahoraUtc, ct).ConfigureAwait(false);
        }

        IReadOnlyList<AlertaPaso> alertas = EvaluadorAlertasPasos.Evaluar(_pasos, ahoraUtc, cfg, _observador.Value, _avisados);
        foreach (AlertaPaso alerta in alertas)
        {
            string? resultado = null;
            if (cfg.SeguimientoAutomatico)
            {
                FavoritoSatelite? favorito = cfg.Favoritos.FirstOrDefault(f => f.NumeroNorad == alerta.Paso.Satelite.NumeroNorad);
                ResultadoOrdenSeguimiento r = await _seguimiento
                    .IniciarAsync(new SolicitudSeguimiento(alerta.Paso.Satelite.NumeroNorad, favorito?.Transpondedor ?? string.Empty, alerta.Paso.Aos, Automatico: true), ct)
                    .ConfigureAwait(false);
                resultado = r.Exito ? "iniciado" : r.Codigo;
            }

            AlertaPasoDto dto = AlertaPasoDto.Desde(alerta, resultado);
            lock (_bloqueo)
            {
                _recientes.Insert(0, dto);
                if (_recientes.Count > 30)
                {
                    _recientes.RemoveRange(30, _recientes.Count - 30);
                }
            }

            AlertaGenerada?.Invoke(this, dto);
            if (_hub is not null)
            {
                try
                {
                    await _hub.Clients.All.AlertaPaso(dto).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
                {
                    _logger?.LogDebug(ex, "No se pudo enviar la alerta al hub.");
                }
            }
        }
    }

    private async Task RefrescarPasosAsync(ConfiguracionSeguimiento cfg, Coordenadas observador, DateTime ahoraUtc, CancellationToken ct)
    {
        List<PasoSatelite> pasos = new();
        foreach (FavoritoSatelite favorito in cfg.Favoritos)
        {
            try
            {
                IReadOnlyList<PasoSatelite> lista = await _fuente
                    .PredecirPasosAsync(favorito.NumeroNorad, observador, ahoraUtc, ahoraUtc.AddHours(12), favorito.ElevacionMinima, ct)
                    .ConfigureAwait(false);
                pasos.AddRange(lista);
            }
            catch (InvalidOperationException ex)
            {
                _logger?.LogDebug(ex, "Sin elementos orbitales para el favorito {Norad}; se omite.", favorito.NumeroNorad);
            }
        }

        _pasos = pasos;
        _pasosCalculadosEn = ahoraUtc;
        _versionPasos = _versionAjustes;
    }
}

/// <summary>Resultado de una comprobacion del autodiagnostico previo a un paso.</summary>
/// <param name="Id">Que se comprueba: ubicacion, radio, rotor, elementos, hora o confirmacion.</param>
/// <param name="Estado">ok, aviso, error u omitido.</param>
/// <param name="Accion">Codigo de la accion recomendada (para i18n), vacio si todo esta bien.</param>
/// <param name="Detalle">Detalle no localizado (por ejemplo los dias de antiguedad).</param>
public sealed record ResultadoDiagnostico(string Id, string Estado, string Accion, string? Detalle = null);

/// <summary>
/// Autodiagnostico previo al paso: comprueba ubicacion, radio, rotor, antiguedad de los elementos orbitales, hora del equipo y la
/// confirmacion de zona despejada, y dice que hacer con cada fallo.
/// </summary>
public sealed class AutodiagnosticoSeguimiento
{
    private readonly IRepositorioAjustesSeguimiento _ajustes;
    private readonly IServicioConfiguracion _configuracion;
    private readonly IContextoRadio _contexto;
    private readonly IFuenteElementosOrbitales _fuente;
    private readonly IComprobadorRelojSistema? _reloj;
    private readonly IConexionRotor _rotor;
    private readonly Func<IEnumerable<string>> _rutasRotctld;
    private readonly TimeProvider _tiempo;

    /// <summary>Crea el autodiagnostico.</summary>
    /// <param name="ajustes">Ajustes de seguimiento.</param>
    /// <param name="configuracion">Configuracion de la aplicacion.</param>
    /// <param name="contexto">Contexto del radio.</param>
    /// <param name="fuente">Fuente de elementos orbitales.</param>
    /// <param name="rotor">Conexion del rotor.</param>
    /// <param name="reloj">Comprobador de hora (opcional).</param>
    /// <param name="rutasRotctld">Rutas candidatas de rotctld (null para las habituales).</param>
    /// <param name="tiempo">Reloj (opcional).</param>
    public AutodiagnosticoSeguimiento(
        IRepositorioAjustesSeguimiento ajustes,
        IServicioConfiguracion configuracion,
        IContextoRadio contexto,
        IFuenteElementosOrbitales fuente,
        IConexionRotor rotor,
        IComprobadorRelojSistema? reloj = null,
        Func<IEnumerable<string>>? rutasRotctld = null,
        TimeProvider? tiempo = null)
    {
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
        _fuente = fuente ?? throw new ArgumentNullException(nameof(fuente));
        _rotor = rotor ?? throw new ArgumentNullException(nameof(rotor));
        _reloj = reloj;
        _rutasRotctld = rutasRotctld ?? GestorProcesoRotctld.RutasHabituales;
        _tiempo = tiempo ?? TimeProvider.System;
    }

    /// <summary>
    /// Ejecuta todas las comprobaciones.
    /// </summary>
    /// <param name="norad">Satelite del paso (null para comprobar el primero de los favoritos).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultados con la accion recomendada de cada fallo.</returns>
    public async Task<IReadOnlyList<ResultadoDiagnostico>> EjecutarAsync(int? norad, CancellationToken ct = default)
    {
        ConfiguracionSeguimiento cfg = _ajustes.Actual;
        List<ResultadoDiagnostico> resultados = new();

        ConfiguracionCompleta? completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
        resultados.Add(UbicacionEstacion.Resolver(completa?.Estacion) is null
            ? new ResultadoDiagnostico("ubicacion", "error", "configurar_ubicacion")
            : new ResultadoDiagnostico("ubicacion", "ok", string.Empty));

        resultados.Add(_contexto.Conectado
            ? new ResultadoDiagnostico("radio", "ok", string.Empty)
            : new ResultadoDiagnostico("radio", "aviso", "conectar_radio"));

        resultados.Add(DiagnosticoRotor(cfg));

        int? satelite = norad ?? cfg.Favoritos.FirstOrDefault()?.NumeroNorad;
        if (satelite.HasValue)
        {
            InfoElementosOrbitales info = await _fuente.ObtenerInfoAsync(satelite.Value, ct).ConfigureAwait(false);
            string dias = info.AntiguedadDias?.ToString("F0", CultureInfo.InvariantCulture) ?? string.Empty;
            resultados.Add(info.Nivel switch
            {
                NivelAntiguedadTle.Desconocido => new ResultadoDiagnostico("elementos", "error", "actualizar_elementos"),
                NivelAntiguedadTle.Caducado => new ResultadoDiagnostico("elementos", "error", "actualizar_elementos", dias),
                NivelAntiguedadTle.Antiguo => new ResultadoDiagnostico("elementos", "aviso", "actualizar_elementos", dias),
                _ => new ResultadoDiagnostico("elementos", "ok", string.Empty, dias)
            });
        }
        else
        {
            resultados.Add(new ResultadoDiagnostico("elementos", "omitido", "elegir_satelite"));
        }

        if (_reloj is null || string.IsNullOrWhiteSpace(cfg.ServidorHora))
        {
            resultados.Add(new ResultadoDiagnostico("hora", "omitido", "configurar_servidor_hora"));
        }
        else
        {
            ResultadoReloj reloj = await _reloj.ComprobarAsync(ct).ConfigureAwait(false);
            if (!reloj.Disponible)
            {
                resultados.Add(new ResultadoDiagnostico("hora", "aviso", "hora_sin_verificar"));
            }
            else if (reloj.Desfase.HasValue && Math.Abs(reloj.Desfase.Value.TotalSeconds) > cfg.DesfaseRelojMaximoSegundos)
            {
                resultados.Add(new ResultadoDiagnostico("hora", "error", "sincronizar_reloj", reloj.Desfase.Value.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)));
            }
            else
            {
                resultados.Add(new ResultadoDiagnostico("hora", "ok", string.Empty));
            }
        }

        if (cfg.SeguimientoAutomatico && cfg.Rotor.Activado)
        {
            resultados.Add(cfg.ConfirmacionVigente(_tiempo.GetUtcNow().UtcDateTime)
                ? new ResultadoDiagnostico("confirmacion", "ok", string.Empty)
                : new ResultadoDiagnostico("confirmacion", "error", "confirmar_zona_despejada"));
        }

        return resultados;
    }

    private ResultadoDiagnostico DiagnosticoRotor(ConfiguracionSeguimiento cfg)
    {
        if (!cfg.Rotor.Activado)
        {
            return new ResultadoDiagnostico("rotor", "omitido", "activar_rotor");
        }

        if (!cfg.Rotor.Limites.Configurado)
        {
            return new ResultadoDiagnostico("rotor", "error", "configurar_limites_rotor");
        }

        if (cfg.Rotor.ModeloHamlib > 0
            && !(!string.IsNullOrWhiteSpace(cfg.Rotor.RutaEjecutable) && File.Exists(cfg.Rotor.RutaEjecutable))
            && !_rutasRotctld().Any(File.Exists))
        {
            return new ResultadoDiagnostico("rotor", "error", "instalar_rotctld");
        }

        return _rotor.Estado == EstadoEquipoSeguimiento.Fallo
            ? new ResultadoDiagnostico("rotor", "aviso", "revisar_conexion_rotor")
            : new ResultadoDiagnostico("rotor", "ok", string.Empty);
    }
}
