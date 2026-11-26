using System.Diagnostics;
using System.Globalization;
using RadioAficionado.Aplicacion.Satelites;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Remoto;

namespace RadioAficionado.Servicio.Satelites;

/// <summary>
/// Une radio, rotor y calculo orbital en un seguimiento por pasos (PRP satelites-doppler-rotor). Vive en el Servicio local, unico dueno
/// del hardware. Seguridad: el rotor nunca se mueve sin limites confirmados; cualquier fallo (radio, rotor, calculo, ausencia de latido)
/// detiene el rotor; la parada de emergencia detiene el rotor y libera el PTT a traves del coordinador unico en menos de un segundo; las
/// ordenes de frecuencia de otros clientes se rechazan mientras el seguimiento controla el radio.
/// </summary>
public sealed class ServicioSeguimientoSatelite : IServicioSeguimientoSatelite, IControlSeguimientoRemoto, IHostedService, IAsyncDisposable
{
    private static readonly TimeSpan _tiempoOrden = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _tiempoParada = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan _tiempoCoordinador = TimeSpan.FromMilliseconds(550);
    private static readonly TimeSpan _tiempoPttDirecto = TimeSpan.FromMilliseconds(300);
    private const string ClientePtt = "seguimiento-satelites";

    private readonly IFuenteElementosOrbitales _fuente;
    private readonly IServicioSatelites _catalogo;
    private readonly IServicioConfiguracion _configuracion;
    private readonly IRepositorioAjustesSeguimiento _ajustes;
    private readonly IRegistroPasosSeguidos _registro;
    private readonly IControlRig _rig;
    private readonly ICoordinadorPtt _coordinador;
    private readonly IConexionRotor _rotor;
    private readonly IContextoRadio _contexto;
    private readonly RegistroModoDemo _demo;
    private readonly IComprobadorRelojSistema? _reloj;
    private readonly IAuditoriaRemota? _auditoria;
    private readonly TimeProvider _tiempo;
    private readonly ILogger<ServicioSeguimientoSatelite>? _logger;
    private readonly bool _bucleAutomatico;
    private readonly object _sync = new();

    private volatile int _estado = (int)EstadoSeguimiento.Inactivo;
    private volatile int _motivo = (int)MotivoPausaSeguimiento.Ninguno;
    private Sesion? _sesion;
    private InstantaneaSeguimiento _instantanea = new();

    /// <summary>Crea el servicio.</summary>
    /// <param name="fuente">Fuente de elementos orbitales y calculo de estado.</param>
    /// <param name="catalogo">Catalogo de satelites.</param>
    /// <param name="configuracion">Configuracion de la aplicacion (ubicacion de la estacion).</param>
    /// <param name="ajustes">Ajustes de seguimiento.</param>
    /// <param name="registro">Registro de resumenes de pasos.</param>
    /// <param name="rig">Control del radio activo.</param>
    /// <param name="coordinador">Arbitro unico de PTT.</param>
    /// <param name="rotor">Conexion del rotor.</param>
    /// <param name="contexto">Contexto del radio (perfil activo).</param>
    /// <param name="demo">Registro del modo demo.</param>
    /// <param name="reloj">Comprobador de hora (opcional).</param>
    /// <param name="auditoria">Auditoria (opcional).</param>
    /// <param name="tiempo">Reloj del sistema (opcional).</param>
    /// <param name="logger">Registro (opcional).</param>
    /// <param name="bucleAutomatico">Si es false no se lanza el bucle en segundo plano y los ciclos se invocan a mano (pruebas).</param>
    public ServicioSeguimientoSatelite(
        IFuenteElementosOrbitales fuente,
        IServicioSatelites catalogo,
        IServicioConfiguracion configuracion,
        IRepositorioAjustesSeguimiento ajustes,
        IRegistroPasosSeguidos registro,
        IControlRig rig,
        ICoordinadorPtt coordinador,
        IConexionRotor rotor,
        IContextoRadio contexto,
        RegistroModoDemo demo,
        IComprobadorRelojSistema? reloj = null,
        IAuditoriaRemota? auditoria = null,
        TimeProvider? tiempo = null,
        ILogger<ServicioSeguimientoSatelite>? logger = null,
        bool bucleAutomatico = true)
    {
        _fuente = fuente ?? throw new ArgumentNullException(nameof(fuente));
        _catalogo = catalogo ?? throw new ArgumentNullException(nameof(catalogo));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _ajustes = ajustes ?? throw new ArgumentNullException(nameof(ajustes));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _rig = rig ?? throw new ArgumentNullException(nameof(rig));
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _rotor = rotor ?? throw new ArgumentNullException(nameof(rotor));
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
        _demo = demo ?? throw new ArgumentNullException(nameof(demo));
        _reloj = reloj;
        _auditoria = auditoria;
        _tiempo = tiempo ?? TimeProvider.System;
        _logger = logger;
        _bucleAutomatico = bucleAutomatico;
        _contexto.Cambiado += AlCambiarElContextoDelRadio;
    }

    /// <inheritdoc />
    public EstadoSeguimiento Estado => (EstadoSeguimiento)_estado;

    /// <inheritdoc />
    public InstantaneaSeguimiento Instantanea => _instantanea;

    /// <inheritdoc />
    public event EventHandler<InstantaneaSeguimiento>? Cambiado;

    /// <inheritdoc />
    public bool OrdenesDeFrecuenciaBloqueadas
    {
        get
        {
            Sesion? s = _sesion;
            return s is not null && !s.SoloMostrar && Estado is EstadoSeguimiento.Preparando or EstadoSeguimiento.Siguiendo;
        }
    }

    /// <summary>
    /// Tiempo maximo sin latido del bucle antes de que el vigilante independiente detenga el rotor. Si es null se usa el mayor de
    /// 5 s y cinco intervalos de actualizacion.
    /// </summary>
    public TimeSpan? TiempoMaximoSinLatido { get; set; }

    private DateTime Ahora => _tiempo.GetUtcNow().UtcDateTime;

    // ------------------------------------------------------------------
    // Ordenes publicas
    // ------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<ResultadoOrdenSeguimiento> IniciarAsync(SolicitudSeguimiento solicitud, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        lock (_sync)
        {
            if (Estado is EstadoSeguimiento.Preparando or EstadoSeguimiento.Siguiendo or EstadoSeguimiento.Pausado or EstadoSeguimiento.Emergencia)
            {
                return ResultadoOrdenSeguimiento.Error("seguimiento_en_curso", 409, _sesion?.Satelite.Nombre);
            }

            _estado = (int)EstadoSeguimiento.Preparando;
        }

        Sesion? sesion = null;
        try
        {
            ConfiguracionSeguimiento cfg = _ajustes.Actual;
            bool simulacion = solicitud.Simulacion;
            bool soloMostrar = solicitud.SoloMostrar;
            DateTime ahora = Ahora;

            if (_demo.Activo && !simulacion && !soloMostrar)
            {
                return Rechazar("modo_demo", 409);
            }

            ConfiguracionCompleta? completa = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
            Coordenadas? observador = UbicacionEstacion.Resolver(completa?.Estacion);
            if (observador is null)
            {
                return Rechazar("sin_ubicacion", 400);
            }

            IReadOnlyList<SateliteAmateur> catalogo = await _catalogo.ObtenerSatelitesAsync(ct).ConfigureAwait(false);
            SateliteAmateur? satelite = catalogo.FirstOrDefault(x => x.NumeroNorad == solicitud.Norad);
            if (satelite is null)
            {
                return Rechazar("satelite_no_encontrado", 404);
            }

            TransponderSatelite? transpondedor = string.IsNullOrWhiteSpace(solicitud.Transpondedor)
                ? satelite.Transponders.FirstOrDefault()
                : satelite.Transponders.FirstOrDefault(x => string.Equals(x.Nombre, solicitud.Transpondedor, StringComparison.OrdinalIgnoreCase));
            if (transpondedor is null)
            {
                return Rechazar("transpondedor_no_encontrado", 404);
            }

            InfoElementosOrbitales info = await _fuente.ObtenerInfoAsync(solicitud.Norad, ct).ConfigureAwait(false);
            if (info.Nivel == NivelAntiguedadTle.Desconocido)
            {
                return Rechazar("sin_elementos_orbitales", 503);
            }

            if (info.Nivel == NivelAntiguedadTle.Caducado && !solicitud.ConfirmoElementosAntiguos)
            {
                return Rechazar("elementos_caducados", 503, info.AntiguedadDias?.ToString("F0", CultureInfo.InvariantCulture));
            }

            List<string> avisos = new();
            if (info.Nivel is NivelAntiguedadTle.Antiguo or NivelAntiguedadTle.Caducado)
            {
                avisos.Add("elementos_antiguos");
            }

            bool usaRotorReal = cfg.Rotor.Activado && !soloMostrar && !simulacion;
            if (usaRotorReal && !cfg.Rotor.Limites.Configurado)
            {
                return Rechazar("rotor_sin_limites", 400);
            }

            if (solicitud.Automatico && usaRotorReal && !cfg.ConfirmacionVigente(ahora))
            {
                return Rechazar("confirmacion_zona_requerida", 409);
            }

            if (solicitud.ConfirmoZonaDespejada)
            {
                cfg.ConfirmacionZonaDespejadaUtc = ahora;
                await _ajustes.GuardarAsync(cfg, ct).ConfigureAwait(false);
            }

            if (!simulacion && !soloMostrar && _reloj is not null && !string.IsNullOrWhiteSpace(cfg.ServidorHora))
            {
                ResultadoReloj reloj = await _reloj.ComprobarAsync(ct).ConfigureAwait(false);
                if (reloj.Disponible && reloj.Desfase.HasValue && Math.Abs(reloj.Desfase.Value.TotalSeconds) > cfg.DesfaseRelojMaximoSegundos)
                {
                    if (solicitud.Automatico)
                    {
                        return Rechazar("reloj_desfasado", 503, reloj.Desfase.Value.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture));
                    }

                    avisos.Add("reloj_desfasado");
                }
                else if (!reloj.Disponible)
                {
                    if (solicitud.Automatico)
                    {
                        return Rechazar("reloj_sin_verificar", 503);
                    }

                    avisos.Add("reloj_sin_verificar");
                }
            }

            // Paso
            DateTime desde = ahora.AddMinutes(-30);
            IReadOnlyList<PasoSatelite> pasos = await _fuente
                .PredecirPasosAsync(solicitud.Norad, observador.Value, desde, ahora.AddHours(24), cfg.ElevacionMinima, ct)
                .ConfigureAwait(false);
            PasoSatelite? paso = solicitud.AosUtc.HasValue
                ? pasos.FirstOrDefault(x => Math.Abs((x.Aos - solicitud.AosUtc.Value).TotalSeconds) < 90.0)
                : pasos.FirstOrDefault(x => x.Los > ahora);
            if (paso is null)
            {
                return Rechazar("paso_no_encontrado", 404);
            }

            // Equipos
            IControlRig? radio = null;
            IControlRotadorExtendido? rotor = null;
            EstadoEquipoSeguimiento estadoRadio = EstadoEquipoSeguimiento.NoUsado;
            EstadoEquipoSeguimiento estadoRotor = EstadoEquipoSeguimiento.NoUsado;
            LimitesRotor limites = cfg.Rotor.Limites;
            if (simulacion)
            {
                radio = new RadioSimulado();
                rotor = new RotorSimulado();
                estadoRadio = EstadoEquipoSeguimiento.Correcto;
                estadoRotor = EstadoEquipoSeguimiento.Correcto;
                if (!limites.Configurado)
                {
                    limites = new LimitesRotor { Configurado = true };
                }
            }
            else if (soloMostrar)
            {
                estadoRadio = EstadoEquipoSeguimiento.SoloMostrar;
                estadoRotor = cfg.Rotor.Activado ? EstadoEquipoSeguimiento.SoloMostrar : EstadoEquipoSeguimiento.NoUsado;
            }
            else
            {
                if (_contexto.Conectado && _rig.EstaConectado)
                {
                    radio = _rig;
                    estadoRadio = EstadoEquipoSeguimiento.Correcto;
                }
                else
                {
                    avisos.Add("radio_no_conectado");
                }

                if (cfg.Rotor.Activado)
                {
                    ResultadoMotorRotorSeguimiento conexion = await ConectarRotorAsync(cfg.Rotor, ct).ConfigureAwait(false);
                    if (conexion.Control is not null)
                    {
                        rotor = conexion.Control;
                        estadoRotor = EstadoEquipoSeguimiento.Correcto;
                    }
                    else
                    {
                        estadoRotor = conexion.Estado;
                        avisos.Add(conexion.Estado == EstadoEquipoSeguimiento.NoDisponible ? "rotor_no_disponible" : "rotor_sin_conexion");
                    }
                }

                if (radio is null && rotor is null)
                {
                    soloMostrar = true;
                    estadoRadio = EstadoEquipoSeguimiento.SoloMostrar;
                    avisos.Add("solo_mostrar_forzado");
                }
            }

            LimitadorRotor limitador = new(limites);
            if (rotor is not null)
            {
                ObjetivoRotor actual = await LeerRotorAsync(rotor, ct).ConfigureAwait(false);
                List<double> azimuts = await MuestrearAzimutsAsync(solicitud.Norad, observador.Value, paso, ct).ConfigureAwait(false);
                ResultadoPlanGiro plan = LimitadorRotor.PlanificarGiro(azimuts, actual.Azimut, limites);
                if (!plan.Posible)
                {
                    if (!simulacion)
                    {
                        await _rotor.DesconectarAsync(CancellationToken.None).ConfigureAwait(false);
                    }

                    return Rechazar("paso_imposible", 409);
                }

                limitador.FijarReferencia(new ObjetivoRotor(plan.AzimutInicial, actual.Elevacion));
            }

            EstadoRig? inicial = null;
            if (radio is not null && !simulacion)
            {
                try
                {
                    inicial = await radio.ObtenerEstadoAsync(ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is InvalidOperationException or IOException)
                {
                    _logger?.LogWarning(ex, "No se pudo leer el estado inicial del radio; no se podra restaurar.");
                }
            }

            PlanificadorSeguimiento planificador = new(cfg, transpondedor, limitador);
            sesion = new Sesion(solicitud, satelite, transpondedor, observador.Value, paso, cfg, planificador, limitador, radio, rotor, soloMostrar, simulacion, info, inicial)
            {
                EstadoRadio = estadoRadio,
                EstadoRotor = estadoRotor
            };
            sesion.Avisos.AddRange(avisos);
            double factor = Math.Clamp(solicitud.FactorSimulacion, 1.0, 600.0);
            sesion.Factor = simulacion ? factor : 1.0;
            sesion.InicioTiempo = _tiempo.GetTimestamp();
            sesion.InicioSimulado = simulacion
                ? paso.Aos - TimeSpan.FromMinutes(cfg.AntelacionPreparacionMinutos) - TimeSpan.FromSeconds(5)
                : Ahora;
            sesion.Latido = Stopwatch.GetTimestamp();

            lock (_sync)
            {
                _sesion = sesion;
                _motivo = (int)MotivoPausaSeguimiento.Ninguno;
                _estado = (int)EstadoSeguimiento.Preparando;
            }

            if (sesion.Radio is not null && !simulacion)
            {
                sesion.Radio.EstadoCambiado += AlCambiarElEstadoDelRadio;
                sesion.Suscrito = true;
            }

            Publicar(sesion, InstanteDe(sesion), null, null);
            if (_bucleAutomatico)
            {
                sesion.Cts = new CancellationTokenSource();
                sesion.Bucle = Task.Run(() => BucleAsync(sesion, sesion.Cts.Token));
                sesion.Vigilante = Task.Run(() => VigilanteAsync(sesion, sesion.Cts.Token));
            }

            return ResultadoOrdenSeguimiento.Ok;
        }
        catch (OperationCanceledException)
        {
            if (sesion is null)
            {
                lock (_sync)
                {
                    _estado = (int)EstadoSeguimiento.Inactivo;
                }
            }

            throw;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or ArgumentException)
        {
            _logger?.LogWarning(ex, "No se pudo iniciar el seguimiento del satelite {Norad}.", solicitud.Norad);
            if (sesion is null)
            {
                lock (_sync)
                {
                    _estado = (int)EstadoSeguimiento.Inactivo;
                }
            }

            return ResultadoOrdenSeguimiento.Error("error_calculo", 503, ex.Message);
        }

        ResultadoOrdenSeguimiento Rechazar(string codigo, int http, string? detalle = null)
        {
            lock (_sync)
            {
                if (_sesion is null)
                {
                    _estado = (int)EstadoSeguimiento.Inactivo;
                }
            }

            _auditoria?.Registrar("local", "IniciarSeguimiento", "rechazado", http, codigo);
            return ResultadoOrdenSeguimiento.Error(codigo, http, detalle);
        }
    }

    /// <inheritdoc />
    public async Task<ResultadoOrdenSeguimiento> PausarAsync(CancellationToken ct = default)
    {
        Sesion? s = _sesion;
        if (s is null || Estado is not (EstadoSeguimiento.Preparando or EstadoSeguimiento.Siguiendo))
        {
            return ResultadoOrdenSeguimiento.Error("sin_seguimiento_activo", 409);
        }

        await PausarPorAsync(s, MotivoPausaSeguimiento.Usuario).ConfigureAwait(false);
        return ResultadoOrdenSeguimiento.Ok;
    }

    /// <inheritdoc />
    public async Task<ResultadoOrdenSeguimiento> ReanudarAsync(CancellationToken ct = default)
    {
        Sesion? s = _sesion;
        if (s is null || Estado is not (EstadoSeguimiento.Pausado or EstadoSeguimiento.Emergencia))
        {
            return ResultadoOrdenSeguimiento.Error("sin_pausa", 409);
        }

        if (_demo.Activo && !s.SoloMostrar && !s.Simulacion)
        {
            return ResultadoOrdenSeguimiento.Error("modo_demo", 409);
        }

        if (!s.SoloMostrar && !s.Simulacion && s.Radio is not null && !(_contexto.Conectado && _rig.EstaConectado))
        {
            return ResultadoOrdenSeguimiento.Error("radio_no_disponible", 503);
        }

        s.Planificador.OlvidarEnviado();
        s.Latido = Stopwatch.GetTimestamp();
        DateTime t = InstanteDe(s);
        lock (_sync)
        {
            _motivo = (int)MotivoPausaSeguimiento.Ninguno;
            _estado = (int)(s.Preparado && t >= s.Paso.Aos ? EstadoSeguimiento.Siguiendo : EstadoSeguimiento.Preparando);
        }

        _auditoria?.Registrar("local", "ReanudarSeguimiento", "ok", 200, s.Satelite.Nombre);
        Publicar(s, t, null, null);
        await Task.CompletedTask.ConfigureAwait(false);
        return ResultadoOrdenSeguimiento.Ok;
    }

    /// <inheritdoc />
    public async Task<ResultadoOrdenSeguimiento> DetenerAsync(CancellationToken ct = default)
    {
        Sesion? s = _sesion;
        if (s is null || Estado is EstadoSeguimiento.Inactivo or EstadoSeguimiento.Finalizado)
        {
            return ResultadoOrdenSeguimiento.Error("sin_seguimiento_activo", 409);
        }

        await FinalizarAsync(s, "detenido").ConfigureAwait(false);
        return ResultadoOrdenSeguimiento.Ok;
    }

    /// <inheritdoc />
    public async Task<ResultadoOrdenSeguimiento> ParadaEmergenciaAsync(string origen, CancellationToken ct = default)
    {
        Stopwatch reloj = Stopwatch.StartNew();
        Sesion? s = _sesion;
        bool activo = s is not null && Estado is EstadoSeguimiento.Preparando or EstadoSeguimiento.Siguiendo or EstadoSeguimiento.Pausado;
        if (activo)
        {
            lock (_sync)
            {
                _estado = (int)EstadoSeguimiento.Emergencia;
                _motivo = (int)MotivoPausaSeguimiento.Emergencia;
            }
        }

        // Rotor y PTT en paralelo, cada uno con su limite de tiempo: la orden no espera a la otra.
        IControlRotadorExtendido? rotor = s?.Rotor ?? _rotor.Control;
        Task detenerRotor = rotor is null ? Task.CompletedTask : ConLimiteAsync(async t => await rotor.DetenerConfirmadoAsync(t).ConfigureAwait(false), _tiempoParada, "parada del rotor");
        Task liberarPtt = LiberarTransmisionConRespaldoAsync();
        try
        {
            await Task.WhenAll(detenerRotor, liberarPtt).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Fallo parcial en la parada de emergencia.");
        }

        reloj.Stop();
        _logger?.LogWarning("PARADA DE EMERGENCIA del seguimiento ({Origen}) completada en {Ms} ms.", origen, reloj.ElapsedMilliseconds);
        _auditoria?.Registrar(origen, "ParadaEmergenciaSeguimiento", "ok", 200, $"{reloj.ElapsedMilliseconds} ms");
        if (s is not null)
        {
            s.Planificador.OlvidarEnviado();
            Publicar(s, InstanteDe(s), null, null);
        }

        return ResultadoOrdenSeguimiento.Ok;
    }

    /// <inheritdoc />
    public Task DetenerAsync(string origen, CancellationToken ct = default)
    {
        return ParadaEmergenciaAsync(origen, ct);
    }

    /// <inheritdoc />
    public Task<ResultadoOrdenSeguimiento> AjustarBajadaAsync(long bajadaNominalHz, CancellationToken ct = default)
    {
        Sesion? s = _sesion;
        if (s is null || Estado is EstadoSeguimiento.Inactivo or EstadoSeguimiento.Finalizado)
        {
            return Task.FromResult(ResultadoOrdenSeguimiento.Error("sin_seguimiento_activo", 409));
        }

        if (bajadaNominalHz < 1_000_000 || bajadaNominalHz > 3_000_000_000)
        {
            return Task.FromResult(ResultadoOrdenSeguimiento.Error("frecuencia_invalida", 400));
        }

        s.Planificador.AjustarBajadaNominal(bajadaNominalHz);
        return Task.FromResult(ResultadoOrdenSeguimiento.Ok);
    }

    // ------------------------------------------------------------------
    // Ciclo de seguimiento
    // ------------------------------------------------------------------

    /// <summary>
    /// Ejecuta un ciclo del seguimiento para un instante. Lo invoca el bucle en segundo plano; las pruebas lo invocan a mano.
    /// </summary>
    /// <param name="instanteUtc">Instante UTC del ciclo.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task EjecutarCicloAsync(DateTime instanteUtc, CancellationToken ct = default)
    {
        Sesion? s = _sesion;
        if (s is not null)
        {
            await CicloAsync(s, instanteUtc, ct).ConfigureAwait(false);
        }
    }

    private async Task BucleAsync(Sesion s, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && Estado is not (EstadoSeguimiento.Finalizado or EstadoSeguimiento.Inactivo))
            {
                try
                {
                    await CicloAsync(s, InstanteDe(s), ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger?.LogError(ex, "Error inesperado en el ciclo de seguimiento.");
                    await PausarPorFalloAsync(s, MotivoPausaSeguimiento.FalloCalculo, ex.Message).ConfigureAwait(false);
                }

                await Task.Delay(TimeSpan.FromSeconds(s.Config.IntervaloSegundos), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Bucle detenido.
        }
    }

    private async Task VigilanteAsync(Sesion s, CancellationToken ct)
    {
        try
        {
            using PeriodicTimer temporizador = new(TimeSpan.FromSeconds(1));
            while (await temporizador.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (Estado is not (EstadoSeguimiento.Preparando or EstadoSeguimiento.Siguiendo))
                {
                    continue;
                }

                double maximo = TiempoMaximoSinLatido?.TotalSeconds ?? Math.Max(5.0, s.Config.IntervaloSegundos * 5.0);
                if (Stopwatch.GetElapsedTime(s.Latido).TotalSeconds > maximo)
                {
                    _logger?.LogError("El bucle de seguimiento no da latido desde hace mas de {Segundos:F0} s: parada de seguridad.", maximo);
                    await PausarPorFalloAsync(s, MotivoPausaSeguimiento.SinLatido, null).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Vigilante detenido.
        }
    }

    private async Task CicloAsync(Sesion s, DateTime t, CancellationToken ct)
    {
        s.Latido = Stopwatch.GetTimestamp();
        EstadoSeguimiento estadoActual = Estado;
        if (estadoActual is EstadoSeguimiento.Pausado or EstadoSeguimiento.Emergencia or EstadoSeguimiento.Finalizado or EstadoSeguimiento.Inactivo)
        {
            Publicar(s, t, null, null);
            return;
        }

        if (_demo.Activo && !s.SoloMostrar && !s.Simulacion)
        {
            await PausarPorAsync(s, MotivoPausaSeguimiento.ModoDemo).ConfigureAwait(false);
            return;
        }

        ConfiguracionSeguimiento cfg = s.Config;
        EstadoDopplerSatelite estado;
        try
        {
            estado = await _fuente.CalcularEstadoAsync(s.Satelite.NumeroNorad, s.Observador, t, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            await PausarPorFalloAsync(s, MotivoPausaSeguimiento.FalloCalculo, ex.Message).ConfigureAwait(false);
            return;
        }

        s.ElevacionMaxima = Math.Max(s.ElevacionMaxima, estado.Posicion.Elevacion);
        s.UltimaBeta = estado.Beta;

        if (estadoActual == EstadoSeguimiento.Preparando)
        {
            if (!s.Preparado && s.Paso.Aos - t <= TimeSpan.FromMinutes(cfg.AntelacionPreparacionMinutos))
            {
                await PrepararAsync(s, t, ct).ConfigureAwait(false);
                if (Estado != EstadoSeguimiento.Preparando)
                {
                    return;
                }
            }

            if (estado.Posicion.Elevacion < cfg.ElevacionMinima)
            {
                if (t >= s.Paso.Los)
                {
                    await FinalizarAsync(s, "completado").ConfigureAwait(false);
                    return;
                }

                Publicar(s, t, estado, null);
                return;
            }

            lock (_sync)
            {
                _estado = (int)EstadoSeguimiento.Siguiendo;
            }

            s.HaSeguido = true;
        }

        if (estado.Posicion.Elevacion < cfg.ElevacionMinima && (s.HaSeguido || t >= s.Paso.Los))
        {
            await FinalizarAsync(s, "completado").ConfigureAwait(false);
            return;
        }

        s.HaSeguido = true;
        double segundos = s.UltimoCiclo.HasValue ? Math.Max(0.0, (t - s.UltimoCiclo.Value).TotalSeconds) : 0.0;
        s.UltimoCiclo = t;

        EstadoDopplerSatelite estadoRotor = estado;
        if (Math.Abs(cfg.DesfaseTiempoRotorSegundos) > 0.001)
        {
            try
            {
                estadoRotor = await _fuente.CalcularEstadoAsync(s.Satelite.NumeroNorad, s.Observador, t.AddSeconds(cfg.DesfaseTiempoRotorSegundos), ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                await PausarPorFalloAsync(s, MotivoPausaSeguimiento.FalloCalculo, ex.Message).ConfigureAwait(false);
                return;
            }
        }

        PlanDeOrdenes plan = s.Planificador.Planificar(estado, estadoRotor, s.RotorActual, segundos, _coordinador.Transmitiendo);
        s.AvisosCiclo.Clear();
        if (plan.FueraDeBanda)
        {
            s.AvisosCiclo.Add("fuera_de_banda");
        }

        if (plan.SubidaDiferida)
        {
            s.AvisosCiclo.Add("subida_diferida");
        }

        if (plan.Rotor.Fuera && plan.Rotor.Motivo == "fuera_de_limites")
        {
            s.AvisosCiclo.Add("rotor_fuera_de_limites");
        }

        if (plan.Rotor.LimitadoPorVelocidad)
        {
            s.AvisosCiclo.Add("rotor_limitado_velocidad");
        }

        if (plan.Rotor.AvisoCenit)
        {
            s.AvisosCiclo.Add("cenit");
        }

        if (!s.SoloMostrar)
        {
            if (s.Rotor is not null && plan.EnviarRotor)
            {
                try
                {
                    await ConLimiteAsync(async tk => await s.Rotor.MoverAObjetivoAsync(plan.Rotor.Objetivo, tk).ConfigureAwait(false), _tiempoOrden, "movimiento del rotor", ct).ConfigureAwait(false);
                    s.Planificador.ConfirmarRotor(plan.Rotor.Objetivo);
                    s.RotorActual = plan.Rotor.Objetivo;
                    s.OrdenesRotor++;
                    s.FallosRotor = 0;
                }
                catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or System.Net.Sockets.SocketException)
                {
                    s.FallosRotor++;
                    _logger?.LogWarning(ex, "El rotor no responde (fallo {N}).", s.FallosRotor);
                    await PausarPorFalloAsync(s, MotivoPausaSeguimiento.FalloRotor, ex.Message).ConfigureAwait(false);
                    return;
                }
            }

            if (s.Radio is not null && Estado == EstadoSeguimiento.Siguiendo)
            {
                try
                {
                    await EnviarFrecuenciasAsync(s, plan, t, ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or System.Net.Sockets.SocketException)
                {
                    _logger?.LogWarning(ex, "El radio no responde durante el seguimiento.");
                    await PausarPorFalloAsync(s, MotivoPausaSeguimiento.FalloRadio, ex.Message).ConfigureAwait(false);
                    return;
                }
            }
        }

        Publicar(s, t, estado, plan);
    }

    private async Task EnviarFrecuenciasAsync(Sesion s, PlanDeOrdenes plan, DateTime t, CancellationToken ct)
    {
        IControlRig radio = s.Radio!;
        if (plan.EnviarBajada)
        {
            long hz = plan.Correccion.BajadaHz;
            await ConLimiteAsync(async tk => await radio.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(hz), tk).ConfigureAwait(false), _tiempoOrden, "frecuencia de bajada", ct).ConfigureAwait(false);
            s.Planificador.ConfirmarBajada(hz);
            s.Enviadas.Enqueue((t, hz));
            s.OrdenesFrecuencia++;
        }

        bool vfoSubidaDistinto = s.Transpondedor.EnlaceSubida.Hz != s.Transpondedor.EnlaceBajada.Hz || s.Transpondedor.EsLineal;
        if (plan.EnviarSubida && vfoSubidaDistinto)
        {
            long hz = plan.Correccion.SubidaHz;
            await ConLimiteAsync(async tk => await radio.CambiarFrecuenciaVfoBAsync(Frecuencia.DesdeHz(hz), tk).ConfigureAwait(false), _tiempoOrden, "frecuencia de subida", ct).ConfigureAwait(false);
            s.Planificador.ConfirmarSubida(hz);
            s.OrdenesFrecuencia++;
        }
        else if (plan.EnviarSubida)
        {
            // Transpondedor de frecuencia unica con subida igual a la bajada (balizas, datos): no hay VFO de subida distinto.
            s.Planificador.ConfirmarSubida(plan.Correccion.SubidaHz);
        }

        while (s.Enviadas.Count > 0 && (t - s.Enviadas.Peek().Instante).TotalSeconds > 6.0)
        {
            s.Enviadas.Dequeue();
        }
    }

    private async Task PrepararAsync(Sesion s, DateTime t, CancellationToken ct)
    {
        if (!s.SoloMostrar)
        {
            try
            {
                if (s.Radio is not null)
                {
                    (ModoOperacion modoBajada, SubModoOperacion subBajada) = ReglaRelacionTranspondedor.ModoBajada(s.Transpondedor);
                    await ConLimiteAsync(async tk => await s.Radio.CambiarModoAsync(modoBajada, subBajada == SubModoOperacion.Ninguno ? null : subBajada, tk).ConfigureAwait(false), _tiempoOrden, "modo de bajada", ct).ConfigureAwait(false);
                    if (s.Transpondedor.EnlaceSubida.Hz != s.Transpondedor.EnlaceBajada.Hz || s.Transpondedor.EsLineal)
                    {
                        (ModoOperacion modoSubida, SubModoOperacion subSubida) = ReglaRelacionTranspondedor.ModoSubida(s.Transpondedor);
                        await ConLimiteAsync(async tk => await s.Radio.CambiarVfoAsync('B', tk).ConfigureAwait(false), _tiempoOrden, "VFO B", ct).ConfigureAwait(false);
                        await ConLimiteAsync(async tk => await s.Radio.CambiarModoAsync(modoSubida, subSubida == SubModoOperacion.Ninguno ? null : subSubida, tk).ConfigureAwait(false), _tiempoOrden, "modo de subida", ct).ConfigureAwait(false);
                        await ConLimiteAsync(async tk => await s.Radio.CambiarVfoAsync('A', tk).ConfigureAwait(false), _tiempoOrden, "VFO A", ct).ConfigureAwait(false);
                        await ConLimiteAsync(async tk => await s.Radio.ActivarSplitAsync(true, tk).ConfigureAwait(false), _tiempoOrden, "split", ct).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or System.Net.Sockets.SocketException)
            {
                await PausarPorFalloAsync(s, MotivoPausaSeguimiento.FalloRadio, ex.Message).ConfigureAwait(false);
                return;
            }

            if (s.Rotor is not null)
            {
                try
                {
                    // El rotor se coloca donde estara el satelite cuando empiece el seguimiento (al alcanzar la elevacion minima), no en
                    // el punto de salida a 0 grados: asi no hay que dar un salto al empezar.
                    EstadoDopplerSatelite enInicio = await EstadoAlEmpezarElSeguimientoAsync(s, ct).ConfigureAwait(false);
                    ResultadoLimitador inicio = s.Limitador.Limitar(enInicio.Posicion.Azimut, Math.Max(0.0, enInicio.Posicion.Elevacion), s.RotorActual, 0.0);
                    if (inicio.Enviar)
                    {
                        await ConLimiteAsync(async tk => await s.Rotor.MoverAObjetivoAsync(inicio.Objetivo, tk).ConfigureAwait(false), _tiempoOrden, "posicion de salida", ct).ConfigureAwait(false);
                        s.RotorActual = inicio.Objetivo;
                        s.Planificador.ConfirmarRotor(inicio.Objetivo);
                        s.OrdenesRotor++;
                    }
                }
                catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or System.Net.Sockets.SocketException)
                {
                    await PausarPorFalloAsync(s, MotivoPausaSeguimiento.FalloRotor, ex.Message).ConfigureAwait(false);
                    return;
                }
            }
        }

        s.Preparado = true;
        s.Planificador.OlvidarEnviado();
    }

    // ------------------------------------------------------------------
    // Pausas, fallos y fin
    // ------------------------------------------------------------------

    private async Task PausarPorAsync(Sesion s, MotivoPausaSeguimiento motivo)
    {
        lock (_sync)
        {
            if (Estado is EstadoSeguimiento.Finalizado or EstadoSeguimiento.Inactivo)
            {
                return;
            }

            _estado = (int)EstadoSeguimiento.Pausado;
            _motivo = (int)motivo;
        }

        s.Planificador.OlvidarEnviado();
        await DetenerRotorSinEsperarAsync(s).ConfigureAwait(false);
        _auditoria?.Registrar("local", "PausaSeguimiento", "ok", 200, motivo.ToString());
        Publicar(s, InstanteDe(s), null, null);
    }

    private async Task PausarPorFalloAsync(Sesion s, MotivoPausaSeguimiento motivo, string? detalle)
    {
        lock (_sync)
        {
            if (Estado is EstadoSeguimiento.Finalizado or EstadoSeguimiento.Inactivo)
            {
                return;
            }

            _estado = (int)EstadoSeguimiento.Pausado;
            _motivo = (int)motivo;
        }

        if (motivo == MotivoPausaSeguimiento.FalloRotor)
        {
            s.EstadoRotor = EstadoEquipoSeguimiento.Fallo;
        }

        if (motivo == MotivoPausaSeguimiento.FalloRadio)
        {
            s.EstadoRadio = EstadoEquipoSeguimiento.Fallo;
        }

        s.Planificador.OlvidarEnviado();
        await DetenerRotorSinEsperarAsync(s).ConfigureAwait(false);
        _logger?.LogError("Seguimiento pausado por fallo ({Motivo}): {Detalle}", motivo, detalle);
        _auditoria?.Registrar("sistema", "FalloSeguimiento", "pausado", 503, $"{motivo}: {detalle}");
        Publicar(s, InstanteDe(s), null, null);
    }

    private async Task DetenerRotorSinEsperarAsync(Sesion s)
    {
        IControlRotadorExtendido? rotor = s.Rotor;
        if (rotor is null || s.SoloMostrar)
        {
            return;
        }

        try
        {
            await ConLimiteAsync(async tk => await rotor.DetenerAsync(tk).ConfigureAwait(false), _tiempoParada, "parada del rotor").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or System.Net.Sockets.SocketException or OperationCanceledException)
        {
            _logger?.LogError(ex, "No se pudo confirmar la parada del rotor.");
        }
    }

    private async Task FinalizarAsync(Sesion s, string resultado)
    {
        lock (_sync)
        {
            if (Estado is EstadoSeguimiento.Finalizado or EstadoSeguimiento.Inactivo || s.Terminada)
            {
                return;
            }

            s.Terminada = true;
        }

        s.Cts?.Cancel();
        if (s.Suscrito && s.Radio is not null)
        {
            s.Radio.EstadoCambiado -= AlCambiarElEstadoDelRadio;
            s.Suscrito = false;
        }

        if (!s.SoloMostrar)
        {
            if (s.Rotor is not null)
            {
                try
                {
                    PerfilRotor perfil = s.Config.Rotor;
                    if (!s.Simulacion && perfil.ReposoAzimut.HasValue && perfil.ReposoElevacion.HasValue && resultado is not ("emergencia" or "cierre"))
                    {
                        await ConLimiteAsync(async tk => await s.Rotor.MoverAObjetivoAsync(new ObjetivoRotor(perfil.ReposoAzimut.Value, perfil.ReposoElevacion.Value), tk).ConfigureAwait(false), _tiempoOrden, "posicion de reposo").ConfigureAwait(false);
                    }
                    else
                    {
                        await ConLimiteAsync(async tk => await s.Rotor.DetenerAsync(tk).ConfigureAwait(false), _tiempoParada, "parada del rotor").ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or System.Net.Sockets.SocketException or OperationCanceledException)
                {
                    _logger?.LogWarning(ex, "No se pudo llevar el rotor a reposo.");
                }
            }

            if (s.Radio is not null && s.RadioInicial is not null && !s.Simulacion)
            {
                await RestaurarRadioAsync(s).ConfigureAwait(false);
            }
        }

        if (!s.Simulacion && s.Rotor is not null)
        {
            try
            {
                await _rotor.DesconectarAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException)
            {
                _logger?.LogDebug(ex, "Error al cerrar la conexion del rotor.");
            }
        }

        lock (_sync)
        {
            _estado = (int)EstadoSeguimiento.Finalizado;
        }

        await _registro.RegistrarAsync(new ResumenPasoSeguido(
            s.InicioRealUtc, Ahora, s.Satelite.NumeroNorad, s.Satelite.Nombre, Math.Round(s.ElevacionMaxima, 1), resultado, s.OrdenesFrecuencia, s.OrdenesRotor)).ConfigureAwait(false);
        Publicar(s, InstanteDe(s), null, null);
    }

    private async Task RestaurarRadioAsync(Sesion s)
    {
        EstadoRig inicial = s.RadioInicial!;
        IControlRig radio = s.Radio!;
        try
        {
            await ConLimiteAsync(async tk =>
            {
                await radio.ActivarSplitAsync(inicial.SplitActivo, tk).ConfigureAwait(false);
                if (inicial.FrecuenciaVfoB.HasValue)
                {
                    await radio.CambiarVfoAsync('B', tk).ConfigureAwait(false);
                    await radio.CambiarFrecuenciaAsync(inicial.FrecuenciaVfoB.Value, tk).ConfigureAwait(false);
                }

                await radio.CambiarVfoAsync('A', tk).ConfigureAwait(false);
                await radio.CambiarModoAsync(inicial.Modo, inicial.SubModo, tk).ConfigureAwait(false);
                await radio.CambiarFrecuenciaAsync(inicial.Frecuencia, tk).ConfigureAwait(false);
                if (inicial.VfoActivo != 'A')
                {
                    await radio.CambiarVfoAsync(inicial.VfoActivo, tk).ConfigureAwait(false);
                }
            }, TimeSpan.FromSeconds(6), "restauracion del radio").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or System.Net.Sockets.SocketException or OperationCanceledException)
        {
            _logger?.LogWarning(ex, "No se pudo restaurar la configuracion previa del radio.");
        }
    }

    // ------------------------------------------------------------------
    // Eventos externos
    // ------------------------------------------------------------------

    private void AlCambiarElContextoDelRadio(object? remitente, EventArgs e)
    {
        Sesion? s = _sesion;
        if (s is null || s.SoloMostrar || s.Simulacion || Estado is not (EstadoSeguimiento.Preparando or EstadoSeguimiento.Siguiendo))
        {
            return;
        }

        _ = Task.Run(() => PausarPorAsync(s, MotivoPausaSeguimiento.CambioDePerfil));
    }

    private void AlCambiarElEstadoDelRadio(object? remitente, EstadoRig e)
    {
        Sesion? s = _sesion;
        if (s is null || s.SoloMostrar || Estado != EstadoSeguimiento.Siguiendo || e.VfoActivo != 'A')
        {
            return;
        }

        long observada = e.Frecuencia.Hz;
        int paso = s.Config.PasoMinimoPara(s.Transpondedor.Modo);
        foreach ((DateTime _, long enviada) in s.Enviadas)
        {
            if (Math.Abs(enviada - observada) <= 2L * paso + 25L)
            {
                return;
            }
        }

        // El usuario ha girado el mando de bajada: la bajada nominal pasa a ser la observada sin el Doppler y el offset.
        long nominal = (long)Math.Round((observada - s.Config.OffsetDopplerHz) * (1.0 + s.UltimaBeta));
        s.Planificador.AjustarBajadaNominal(nominal);
        s.AjustesManuales++;
    }

    // ------------------------------------------------------------------
    // Utilidades
    // ------------------------------------------------------------------

    private DateTime InstanteDe(Sesion s)
    {
        if (!s.Simulacion)
        {
            return Ahora;
        }

        TimeSpan transcurrido = _tiempo.GetElapsedTime(s.InicioTiempo);
        return s.InicioSimulado + TimeSpan.FromTicks((long)(transcurrido.Ticks * s.Factor));
    }

    private async Task<ResultadoMotorRotorSeguimiento> ConectarRotorAsync(PerfilRotor perfil, CancellationToken ct)
    {
        Nativo.Rotador.ResultadoMotorRotor resultado = await _rotor.ConectarAsync(perfil, ct).ConfigureAwait(false);
        return new ResultadoMotorRotorSeguimiento(resultado.Activo ? _rotor.Control : null, _rotor.Estado);
    }

    private static async Task<ObjetivoRotor> LeerRotorAsync(IControlRotadorExtendido rotor, CancellationToken ct)
    {
        try
        {
            return await ConLimiteAsync(async tk => await rotor.ObtenerObjetivoActualAsync(tk).ConfigureAwait(false), _tiempoOrden, "lectura del rotor", ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or FormatException)
        {
            return new ObjetivoRotor(180.0, 0.0);
        }
    }

    private async Task<EstadoDopplerSatelite> EstadoAlEmpezarElSeguimientoAsync(Sesion s, CancellationToken ct)
    {
        EstadoDopplerSatelite estado = await _fuente.CalcularEstadoAsync(s.Satelite.NumeroNorad, s.Observador, s.Paso.Aos, ct).ConfigureAwait(false);
        for (DateTime t = s.Paso.Aos; t <= s.Paso.Los && estado.Posicion.Elevacion < s.Config.ElevacionMinima; t = t.AddSeconds(5))
        {
            estado = await _fuente.CalcularEstadoAsync(s.Satelite.NumeroNorad, s.Observador, t, ct).ConfigureAwait(false);
        }

        return estado;
    }

    private async Task<List<double>> MuestrearAzimutsAsync(int norad, Coordenadas observador, PasoSatelite paso, CancellationToken ct)
    {
        List<double> azimuts = new();
        TimeSpan duracion = paso.Los - paso.Aos;
        int muestras = Math.Clamp((int)(duracion.TotalSeconds / 20.0), 8, 90);
        for (int i = 0; i <= muestras; i++)
        {
            DateTime t = paso.Aos + TimeSpan.FromTicks(duracion.Ticks * i / muestras);
            EstadoDopplerSatelite estado = await _fuente.CalcularEstadoAsync(norad, observador, t, ct).ConfigureAwait(false);
            azimuts.Add(estado.Posicion.Azimut);
        }

        return azimuts;
    }

    /// <summary>
    /// Libera la transmision por el coordinador de PTT (unico arbitro, con registro). Si el coordinador falla o no responde a tiempo,
    /// se intenta ademas desactivar el PTT directamente en el radio (segunda barrera).
    /// </summary>
    private async Task LiberarTransmisionConRespaldoAsync()
    {
        try
        {
            await ConLimiteAsync(async tk => await _coordinador.LiberarAsync(ClientePtt, true, tk).ConfigureAwait(false), _tiempoCoordinador, "liberacion del PTT").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or IOException or ArgumentException or OperationCanceledException)
        {
            _logger?.LogError(ex, "El coordinador de PTT fallo al liberar; se intenta desactivar el PTT directamente.");
            try
            {
                await ConLimiteAsync(async tk => await _rig.CambiarPttAsync(false, tk).ConfigureAwait(false), _tiempoPttDirecto, "PTT directo").ConfigureAwait(false);
            }
            catch (Exception ex2) when (ex2 is TimeoutException or InvalidOperationException or IOException or OperationCanceledException)
            {
                _logger?.LogError(ex2, "No se pudo desactivar el PTT directamente.");
            }
        }
    }

    private static async Task ConLimiteAsync(Func<CancellationToken, Task> operacion, TimeSpan maximo, string nombre, CancellationToken ct = default)
    {
        using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(maximo);
        Task tarea = operacion(limite.Token);
        Task espera = Task.Delay(maximo, ct);
        Task terminada = await Task.WhenAny(tarea, espera).ConfigureAwait(false);
        if (terminada != tarea)
        {
            limite.Cancel();
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException($"Tiempo agotado en {nombre}.");
        }

        await tarea.ConfigureAwait(false);
    }

    private static async Task<T> ConLimiteAsync<T>(Func<CancellationToken, Task<T>> operacion, TimeSpan maximo, string nombre, CancellationToken ct = default)
    {
        T resultado = default!;
        await ConLimiteAsync(async tk => { resultado = await operacion(tk).ConfigureAwait(false); }, maximo, nombre, ct).ConfigureAwait(false);
        return resultado;
    }

    private void Publicar(Sesion s, DateTime t, EstadoDopplerSatelite? estado, PlanDeOrdenes? plan)
    {
        InstantaneaSeguimiento previa = _instantanea;
        List<string> avisos = new(s.Avisos);
        avisos.AddRange(s.AvisosCiclo);

        long bajadaNominal = s.Planificador.BajadaNominalHz;
        long subidaNominal = s.Planificador.SubidaNominalHz;
        InstantaneaSeguimiento nueva = new()
        {
            Estado = Estado,
            Motivo = (MotivoPausaSeguimiento)_motivo,
            Norad = s.Satelite.NumeroNorad,
            Satelite = s.Satelite.Nombre,
            Transpondedor = s.Transpondedor.Nombre,
            Azimut = estado?.Posicion.Azimut ?? previa.Azimut,
            Elevacion = estado?.Posicion.Elevacion ?? previa.Elevacion,
            DistanciaKm = estado?.Posicion.Distancia ?? previa.DistanciaKm,
            VelocidadRadialKmS = estado?.VelocidadRadialKmS ?? previa.VelocidadRadialKmS,
            DopplerBajadaHz = plan?.Correccion.DopplerBajadaHz ?? previa.DopplerBajadaHz,
            DopplerSubidaHz = plan?.Correccion.DopplerSubidaHz ?? previa.DopplerSubidaHz,
            BajadaHz = plan?.Correccion.BajadaHz ?? previa.BajadaHz,
            SubidaHz = plan?.Correccion.SubidaHz ?? previa.SubidaHz,
            BajadaNominalHz = bajadaNominal,
            SubidaNominalHz = subidaNominal,
            RotorAzimutObjetivo = s.RotorActual?.Azimut,
            RotorElevacionObjetivo = s.RotorActual?.Elevacion,
            Radio = s.EstadoRadio,
            Rotor = s.EstadoRotor,
            SegundosRestantes = Math.Max(0.0, (s.Paso.Los - t).TotalSeconds),
            SegundosParaInicio = Math.Max(0.0, (s.Paso.Aos - t).TotalSeconds),
            AosUtc = s.Paso.Aos,
            LosUtc = s.Paso.Los,
            SoloMostrar = s.SoloMostrar,
            Simulacion = s.Simulacion,
            TonoAccesoHz = s.Transpondedor.TonoAccesoHz,
            Avisos = avisos.Distinct().ToList(),
            MomentoUtc = t
        };
        _instantanea = nueva;
        Cambiado?.Invoke(this, nueva);
    }

    // ------------------------------------------------------------------
    // Ciclo de vida del servicio alojado
    // ------------------------------------------------------------------

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// Al cerrar la aplicacion durante un seguimiento: rotor detenido y transmision liberada.
    /// </summary>
    /// <param name="cancellationToken">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        Sesion? s = _sesion;
        if (s is not null && Estado is EstadoSeguimiento.Preparando or EstadoSeguimiento.Siguiendo or EstadoSeguimiento.Pausado or EstadoSeguimiento.Emergencia)
        {
            await ParadaEmergenciaAsync("cierre", CancellationToken.None).ConfigureAwait(false);
            await FinalizarAsync(s, "cierre").ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _contexto.Cambiado -= AlCambiarElContextoDelRadio;
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private sealed record ResultadoMotorRotorSeguimiento(IControlRotadorExtendido? Control, EstadoEquipoSeguimiento Estado);

    private sealed class Sesion
    {
        public Sesion(
            SolicitudSeguimiento solicitud,
            SateliteAmateur satelite,
            TransponderSatelite transpondedor,
            Coordenadas observador,
            PasoSatelite paso,
            ConfiguracionSeguimiento config,
            PlanificadorSeguimiento planificador,
            LimitadorRotor limitador,
            IControlRig? radio,
            IControlRotadorExtendido? rotor,
            bool soloMostrar,
            bool simulacion,
            InfoElementosOrbitales info,
            EstadoRig? radioInicial)
        {
            Solicitud = solicitud;
            Satelite = satelite;
            Transpondedor = transpondedor;
            Observador = observador;
            Paso = paso;
            Config = config;
            Planificador = planificador;
            Limitador = limitador;
            Radio = radio;
            Rotor = rotor;
            SoloMostrar = soloMostrar;
            Simulacion = simulacion;
            Info = info;
            RadioInicial = radioInicial;
            InicioRealUtc = DateTime.UtcNow;
        }

        public SolicitudSeguimiento Solicitud { get; }

        public SateliteAmateur Satelite { get; }

        public TransponderSatelite Transpondedor { get; }

        public Coordenadas Observador { get; }

        public PasoSatelite Paso { get; }

        public ConfiguracionSeguimiento Config { get; }

        public PlanificadorSeguimiento Planificador { get; }

        public LimitadorRotor Limitador { get; }

        public IControlRig? Radio { get; }

        public IControlRotadorExtendido? Rotor { get; }

        public bool SoloMostrar { get; }

        public bool Simulacion { get; }

        public InfoElementosOrbitales Info { get; }

        public EstadoRig? RadioInicial { get; }

        public DateTime InicioRealUtc { get; }

        public double Factor { get; set; } = 1.0;

        public long InicioTiempo { get; set; }

        public DateTime InicioSimulado { get; set; }

        public long Latido { get; set; }

        public bool Preparado { get; set; }

        public bool HaSeguido { get; set; }

        public bool Terminada { get; set; }

        public bool Suscrito { get; set; }

        public DateTime? UltimoCiclo { get; set; }

        public double ElevacionMaxima { get; set; }

        public double UltimaBeta { get; set; }

        public int OrdenesFrecuencia { get; set; }

        public int OrdenesRotor { get; set; }

        public int AjustesManuales { get; set; }

        public int FallosRotor { get; set; }

        public ObjetivoRotor? RotorActual { get; set; }

        public EstadoEquipoSeguimiento EstadoRadio { get; set; }

        public EstadoEquipoSeguimiento EstadoRotor { get; set; }

        public List<string> Avisos { get; } = new();

        public List<string> AvisosCiclo { get; } = new();

        public Queue<(DateTime Instante, long Hz)> Enviadas { get; } = new();

        public CancellationTokenSource? Cts { get; set; }

        public Task? Bucle { get; set; }

        public Task? Vigilante { get; set; }
    }
}
