using System.Collections.Concurrent;
using System.Globalization;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Demo;
using RadioAficionado.Servicio.ControlRig;
using RadioAficionado.Servicio.Interoperabilidad;
using RadioAficionado.Servicio.Sdr;

namespace RadioAficionado.Servicio.Demo;

/// <summary>Error de negocio del modo demo (se traduce en 409, 400 o 404 en la API).</summary>
public sealed class ModoDemoException : Exception
{
    /// <summary>Crea la excepcion.</summary>
    /// <param name="codigo">Codigo estable (<c>Demo_Err_*</c>).</param>
    /// <param name="mensaje">Mensaje en espanol para el registro.</param>
    /// <param name="estadoHttp">Codigo HTTP sugerido.</param>
    public ModoDemoException(string codigo, string mensaje, int estadoHttp = 409) : base(mensaje)
    {
        Codigo = codigo;
        EstadoHttp = estadoHttp;
    }

    /// <summary>Codigo estable del error.</summary>
    public string Codigo { get; }

    /// <summary>Codigo HTTP sugerido.</summary>
    public int EstadoHttp { get; }
}

/// <summary>Estado compartido del modo de la aplicacion: lo leen todos los conmutadores (audio, libro, relay, UDP) y lo escribe solo el orquestador.</summary>
public sealed class EstadoModoDemo : IServicioModoDemo
{
    private volatile ModoAplicacion _modo = ModoAplicacion.Real;
    private volatile EscenarioDemo? _escenario;
    private volatile bool _remota;

    /// <inheritdoc />
    public ModoAplicacion Modo => _modo;

    /// <inheritdoc />
    public bool EsSimulado => _modo != ModoAplicacion.Real;

    /// <inheritdoc />
    public EscenarioDemo? Escenario => _escenario;

    /// <inheritdoc />
    public bool DemostracionRemotaActiva => _remota && EsSimulado;

    /// <inheritdoc />
    public event EventHandler<ModoAplicacion>? ModoCambiado;

    /// <inheritdoc />
    public event EventHandler<MensajeDecodificado>? DecodificacionGenerada;

    /// <summary>Cambia el modo (solo el orquestador).</summary>
    /// <param name="modo">Nuevo modo.</param>
    /// <param name="escenario">Escenario (solo demo).</param>
    public void Establecer(ModoAplicacion modo, EscenarioDemo? escenario)
    {
        _escenario = escenario;
        _modo = modo;
        if (modo == ModoAplicacion.Real)
        {
            _remota = false;
        }

        ModoCambiado?.Invoke(this, modo);
    }

    /// <summary>Activa o desactiva la demostracion a distancia (estado hacia la Web, siempre marcado como simulado).</summary>
    /// <param name="activa">True para activarla.</param>
    public void FijarDemostracionRemota(bool activa) => _remota = activa;

    /// <summary>Publica una decodificacion simulada.</summary>
    /// <param name="mensaje">Mensaje.</param>
    public void PublicarDecodificacion(MensajeDecodificado mensaje) => DecodificacionGenerada?.Invoke(this, mensaje);
}

/// <summary>Ajustes del modo demo.</summary>
public sealed class ConfiguracionModoDemo
{
    /// <summary>Carpeta de las sesiones.</summary>
    public string CarpetaSesiones { get; set; } = string.Empty;

    /// <summary>True para generar audio con el codificador externo si esta disponible (los decodificadores reales lo decodifican).</summary>
    public bool UsarAudioSintetico { get; set; }

    /// <summary>Cuota de espacio de sesiones en bytes (0 = sin limite).</summary>
    public long CuotaSesionesBytes { get; set; }

    /// <summary>Espacio minimo libre en disco para grabar.</summary>
    public long EspacioMinimoBytes { get; set; } = 100L * 1024 * 1024;

    /// <summary>Version de la aplicacion para el manifiesto.</summary>
    public string VersionAplicacion { get; set; } = "1.0";
}

/// <summary>Contacto de practica registrado en el libro de la demo.</summary>
/// <param name="Indicativo">Estacion virtual.</param>
/// <param name="Localizador">Su cuadricula.</param>
/// <param name="Inicio">Inicio del contacto.</param>
/// <param name="SnrEnviado">Reporte enviado.</param>
/// <param name="SnrRecibido">Reporte recibido.</param>
/// <param name="FrecuenciaHz">Frecuencia de dial.</param>
/// <param name="Modo">Modo.</param>
public sealed record ContactoPractica(string Indicativo, string Localizador, DateTimeOffset Inicio, int? SnrEnviado, int? SnrRecibido, long FrecuenciaHz, string Modo);

/// <summary>Resumen del estado de la demo para la API y las pantallas.</summary>
/// <param name="Modo">real, demo o reproduccion.</param>
/// <param name="Escenario">Escenario activo.</param>
/// <param name="Dificultad">Dificultad vigente.</param>
/// <param name="Fallo">Fallo inyectado.</param>
/// <param name="PeriodosGenerados">Periodos generados desde el inicio.</param>
/// <param name="AudioDisponible">True si se genera audio (si no, decodificaciones directas).</param>
/// <param name="MotivoSinAudio">Motivo de que no haya audio.</param>
/// <param name="ContactosPractica">Contactos del libro de practica.</param>
/// <param name="DemostracionRemota">True si se envia estado simulado a la Web.</param>
/// <param name="Indicativo">Indicativo propio usado en la demo.</param>
public sealed record EstadoDemoDto(
    string Modo,
    EscenarioDemo? Escenario,
    ConfiguracionDificultad? Dificultad,
    string Fallo,
    long PeriodosGenerados,
    bool AudioDisponible,
    string? MotivoSinAudio,
    int ContactosPractica,
    bool DemostracionRemota,
    string? Indicativo);

/// <summary>
/// Conmutador unico del modo demo (PRP modo-demo-grabacion). Al entrar: pausa lo real (satelites, SDR, DX Cluster), libera el transmisor y
/// el audio reales, activa la radio simulada y la fuente de audio simulada, cambia el libro al de practica y cierra las salidas (relay,
/// UDP). No hay camino al hardware real ni a servicios externos mientras esta activo; al salir nada real se reanuda solo.
/// </summary>
public sealed class ServicioModoDemo : IAsyncDisposable
{
    /// <summary>Segundos por periodo de la banda simulada.</summary>
    public const int SegundosPeriodo = 15;

    private readonly EstadoModoDemo _estado;
    private readonly ServicioConexionRig _conexion;
    private readonly PipelineAudioSimulado _audioSimulado;
    private readonly PipelineAudioConmutable? _audioConmutable;
    private readonly RepositorioQsoDemo _libro;
    private readonly RegistroModoDemo _registroUdp;
    private readonly IEnumerable<IParticipanteModoDemo> _participantes;
    private readonly IGeneradorSenalSintetica? _generador;
    private readonly IServicioOperacionDigital _operacion;
    private readonly IServicioConfiguracion? _configuracion;
    private readonly ConfiguracionModoDemo _ajustes;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioModoDemo> _logger;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private readonly ConcurrentQueue<(long Indice, RespuestaVirtual Respuesta)> _respuestas = new();
    private readonly List<IParticipanteModoDemo> _pausados = new();

    private MotorEscenarioDemo? _motor;
    private ReaccionEstacionVirtual? _reaccion;
    private ControlRigSimulado? _radio;
    private DecoradorMedidoresDemo? _medidores;
    private CancellationTokenSource? _cts;
    private Task? _bucle;
    private long _indiceActual = -1;
    private int _snrMaximo = -30;
    private string _indicativo = "N0CALL";
    private string _cuadricula = "AA00";
    private bool _txPrevio;
    private bool _suscritoOperacion;
    private readonly List<ContactoPractica> _contactos = new();

    /// <summary>Crea el orquestador.</summary>
    /// <param name="estado">Estado compartido del modo.</param>
    /// <param name="conexion">Dueno del hardware del radio.</param>
    /// <param name="audioSimulado">Fuente de audio simulada.</param>
    /// <param name="libro">Libro de practica.</param>
    /// <param name="registroUdp">Registro de demo del modulo de interoperabilidad (emisor UDP, N1MM, satelites).</param>
    /// <param name="participantes">Servicios a pausar al entrar.</param>
    /// <param name="operacion">Secuencia de contacto digital.</param>
    /// <param name="ajustes">Ajustes de la demo.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="logger">Registro.</param>
    /// <param name="audio">Pipeline de audio conmutable (para detener la captura real).</param>
    /// <param name="generador">Generador de audio sintetico (opcional).</param>
    /// <param name="configuracion">Configuracion de la estacion (indicativo y cuadricula).</param>
    public ServicioModoDemo(
        EstadoModoDemo estado,
        ServicioConexionRig conexion,
        PipelineAudioSimulado audioSimulado,
        RepositorioQsoDemo libro,
        RegistroModoDemo registroUdp,
        IEnumerable<IParticipanteModoDemo> participantes,
        IServicioOperacionDigital operacion,
        ConfiguracionModoDemo ajustes,
        TimeProvider reloj,
        ILogger<ServicioModoDemo> logger,
        IAudioPipeline? audio = null,
        IGeneradorSenalSintetica? generador = null,
        IServicioConfiguracion? configuracion = null)
    {
        _estado = estado;
        _conexion = conexion;
        _audioSimulado = audioSimulado;
        _audioConmutable = audio as PipelineAudioConmutable;
        _libro = libro;
        _registroUdp = registroUdp;
        _participantes = participantes;
        _operacion = operacion;
        _ajustes = ajustes;
        _reloj = reloj;
        _logger = logger;
        _generador = generador;
        _configuracion = configuracion;
    }

    /// <summary>Se dispara por cada contacto de practica completado.</summary>
    public event EventHandler<ContactoPractica>? ContactoRegistrado;

    /// <summary>Se dispara cuando el usuario transmite en demo (texto del mensaje y periodo).</summary>
    public event EventHandler<(string Texto, DateTimeOffset Utc)>? TransmisionUsuario;

    /// <summary>Modo actual.</summary>
    public ModoAplicacion Modo => _estado.Modo;

    /// <summary>Contactos del libro de practica de esta demo.</summary>
    public IReadOnlyList<ContactoPractica> Contactos
    {
        get
        {
            lock (_contactos)
            {
                return _contactos.ToList();
            }
        }
    }

    /// <summary>Radio simulada activa (nula fuera de la demo).</summary>
    public ControlRigSimulado? RadioSimulada => _radio;

    /// <summary>Estado resumido.</summary>
    /// <returns>Estado para la API.</returns>
    public EstadoDemoDto Estado()
    {
        EstadoDisponibilidad? audio = _estado.Escenario is null || _generador is null ? null : _generador.Disponibilidad(_estado.Escenario.Modo);
        bool conAudio = _ajustes.UsarAudioSintetico && audio?.Disponible == true;
        return new EstadoDemoDto(
            _estado.Modo.ToString().ToLowerInvariant(),
            _estado.Escenario,
            _motor?.Dificultad,
            (_radio?.Fallo ?? FalloRadioDemo.Ninguno).ToString(),
            Math.Max(0, _indiceActual + 1),
            conAudio,
            conAudio ? null : (audio?.Motivo ?? (_ajustes.UsarAudioSintetico ? "generador_no_registrado" : "audio_sintetico_desactivado")),
            Contactos.Count,
            _estado.DemostracionRemotaActiva,
            _estado.EsSimulado ? _indicativo : null);
    }

    /// <summary>Entra en modo demo con un escenario.</summary>
    /// <param name="escenario">Escenario (predefinido o propio).</param>
    /// <param name="indicativo">Indicativo propio (si es nulo se usa el de la configuracion o N0CALL).</param>
    /// <param name="cuadricula">Cuadricula propia.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    /// <exception cref="ModoDemoException">409 si ya esta en demo, si el transmisor real esta activo o si hay un contacto real en curso.</exception>
    public async Task IniciarAsync(EscenarioDemo escenario, string? indicativo = null, string? cuadricula = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(escenario);
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EntrarEnSimulacionAsync(ModoAplicacion.Demo, escenario, ct).ConfigureAwait(false);
            await ResolverIdentidadAsync(indicativo, cuadricula, ct).ConfigureAwait(false);

            EscenarioDemo saneado = escenario with { Dificultad = escenario.Dificultad.Sanear() };
            _motor = new MotorEscenarioDemo(saneado);
            _reaccion = new ReaccionEstacionVirtual(_motor, _indicativo);
            _indiceActual = -1;
            _respuestas.Clear();
            lock (_contactos)
            {
                _contactos.Clear();
            }

            _libro.Vaciar();

            // Radio simulada con medidores y fallos del escenario, enchufada al coordinador de PTT existente.
            _radio = new ControlRigSimulado(saneado.FrecuenciaHz, saneado.PotenciaVatios, _reloj);
            _medidores = new DecoradorMedidoresDemo(_radio, saneado.Medidores, () => _snrMaximo);
            await _medidores.ConectarAsync(ct: ct).ConfigureAwait(false);
            await _conexion.ActivarControlSimuladoAsync(_medidores, ct).ConfigureAwait(false);
            AplicarFallo(saneado.Fallo);

            await _audioSimulado.IniciarCapturaAsync(PipelineAudioSimulado.IdDispositivo, 12000, ct).ConfigureAwait(false);
            await _operacion.ConfigurarAsync(new ConfiguracionSecuencia(_indicativo, _cuadricula, 1500, true), ct).ConfigureAwait(false);
            SuscribirOperacion();

            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            _bucle = Task.Run(() => BucleAsync(token), token);
            _logger.LogInformation("Modo demo iniciado con el escenario {Escenario} (semilla {Semilla}).", saneado.Id, saneado.Semilla);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Entra en modo reproduccion: mismo aislamiento que la demo, sin generar banda (la rellena el reproductor).</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task IniciarReproduccionAsync(CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await EntrarEnSimulacionAsync(ModoAplicacion.Reproduccion, null, ct).ConfigureAwait(false);
            _radio = new ControlRigSimulado(14_074_000, 25, _reloj);
            _medidores = new DecoradorMedidoresDemo(_radio, PerfilMedidoresDemo.PorDefecto, () => _snrMaximo);
            await _medidores.ConectarAsync(ct: ct).ConfigureAwait(false);
            await _conexion.ActivarControlSimuladoAsync(_medidores, ct).ConfigureAwait(false);
            await _audioSimulado.IniciarCapturaAsync(PipelineAudioSimulado.IdDispositivo, 12000, ct).ConfigureAwait(false);
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Sale de la demo o de la reproduccion. Lo real no se reanuda solo.</summary>
    /// <param name="vaciarLibro">True para vaciar el libro de practica (exportalo antes si lo quieres).</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task SalirAsync(bool vaciarLibro = true, CancellationToken ct = default)
    {
        await _candado.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_estado.Modo == ModoAplicacion.Real)
            {
                return;
            }

            CancellationTokenSource? cts = _cts;
            Task? bucle = _bucle;
            _cts = null;
            _bucle = null;
            if (cts is not null)
            {
                await cts.CancelAsync().ConfigureAwait(false);
                try
                {
                    if (bucle is not null)
                    {
                        await bucle.ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Esperado al salir.
                }

                cts.Dispose();
            }

            DesuscribirOperacion();
            await _audioSimulado.DetenerCapturaAsync(ct).ConfigureAwait(false);

            // Al cerrar la radio simulada se suelta el PTT (el coordinador lo libera antes de desvincular).
            await _conexion.DesactivarControlSimuladoAsync(ct).ConfigureAwait(false);
            _radio = null;
            _medidores = null;
            _motor = null;
            _reaccion = null;

            _estado.Establecer(ModoAplicacion.Real, null);
            _registroUdp.Establecer(false);
            if (vaciarLibro)
            {
                _libro.Vaciar();
            }

            foreach (IParticipanteModoDemo p in _pausados)
            {
                try
                {
                    await p.AlSalirDeSimulacionAsync(ct).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "El participante {Nombre} fallo al salir de la simulacion.", p.Nombre);
                }
            }

            _pausados.Clear();
            _logger.LogInformation("Modo demo terminado: la radio real queda desconectada hasta que el usuario la conecte.");
        }
        finally
        {
            _candado.Release();
        }
    }

    /// <summary>Cambia la dificultad en caliente: la banda se adapta desde el siguiente periodo sin reiniciar.</summary>
    /// <param name="dificultad">Nueva dificultad.</param>
    /// <exception cref="ModoDemoException">409 si no hay una demo en marcha.</exception>
    public void CambiarDificultad(ConfiguracionDificultad dificultad)
    {
        MotorEscenarioDemo motor = _motor ?? throw new ModoDemoException("Demo_Err_NoActiva", "No hay una demo en marcha.");
        motor.CambiarDificultad(dificultad);
    }

    /// <summary>Inyecta o retira un fallo de la radio simulada.</summary>
    /// <param name="fallo">Fallo.</param>
    /// <exception cref="ModoDemoException">409 si no hay una demo en marcha.</exception>
    public void FijarFallo(FalloRadioDemo fallo)
    {
        if (_radio is null)
        {
            throw new ModoDemoException("Demo_Err_NoActiva", "No hay una demo en marcha.");
        }

        AplicarFallo(fallo);
    }

    /// <summary>Activa o desactiva la demostracion a distancia (estado hacia la Web marcado como simulado).</summary>
    /// <param name="activa">True para activarla.</param>
    public void FijarDemostracionRemota(bool activa) => _estado.FijarDemostracionRemota(activa);

    /// <summary>
    /// El usuario transmite un mensaje (por la secuencia automatica o por la API cuando no hay audio disponible): las estaciones virtuales
    /// reaccionan y su respuesta sale en el periodo siguiente.
    /// </summary>
    /// <param name="mensaje">Texto transmitido.</param>
    /// <returns>Respuesta prevista, o nulo si nadie contesta.</returns>
    /// <exception cref="ModoDemoException">409 si no hay una demo en marcha.</exception>
    public RespuestaVirtual? Transmitir(string mensaje)
    {
        ReaccionEstacionVirtual reaccion = _reaccion ?? throw new ModoDemoException("Demo_Err_NoActiva", "No hay una demo en marcha.");
        long indice = Math.Max(0, _indiceActual);
        TransmisionUsuario?.Invoke(this, (mensaje, _reloj.GetUtcNow()));
        RespuestaVirtual? respuesta = reaccion.Reaccionar(mensaje, indice);
        if (respuesta is not null)
        {
            _respuestas.Enqueue((indice + 1, respuesta));
        }

        return respuesta;
    }

    /// <summary>Ejecuta un periodo de la banda (publico para que las pruebas lo avancen sin esperar al reloj).</summary>
    /// <param name="indice">Indice del periodo.</param>
    /// <param name="inicioPeriodo">Instante UTC de inicio del periodo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Periodo emitido (con las respuestas virtuales incluidas).</returns>
    public async Task<PeriodoDemo?> EjecutarPeriodoAsync(long indice, DateTimeOffset inicioPeriodo, CancellationToken ct)
    {
        MotorEscenarioDemo? motor = _motor;
        EscenarioDemo? escenario = _estado.Escenario;
        if (motor is null || escenario is null)
        {
            return null;
        }

        _indiceActual = indice;
        PeriodoDemo basePeriodo = motor.GenerarPeriodo(indice);
        List<SenalDemo> senales = basePeriodo.Senales.ToList();
        List<RespuestaVirtual> contactosCompletos = new();
        int pendientes = _respuestas.Count;
        for (int i = 0; i < pendientes && _respuestas.TryDequeue(out (long Indice, RespuestaVirtual Respuesta) par); i++)
        {
            if (par.Indice > indice)
            {
                _respuestas.Enqueue(par);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(par.Respuesta.Texto))
            {
                senales.Add(new SenalDemo(par.Respuesta.Indicativo, par.Respuesta.Localizador, 1500, par.Respuesta.SnrDb, 0.2, par.Respuesta.Texto));
            }

            if (par.Respuesta.ContactoCompletado)
            {
                contactosCompletos.Add(par.Respuesta);
            }
        }

        PeriodoDemo periodo = new(indice, senales, basePeriodo.Interferencia, basePeriodo.FactorPropagacion);
        _snrMaximo = senales.Count > 0 ? senales.Max(s => s.SnrDb) : -30;

        // Audio: de las senales (si hay generador y esta activado) o ruido para que el waterfall se vea vivo.
        short[]? pcm = null;
        bool audioDeSenales = _ajustes.UsarAudioSintetico && _generador is not null && _generador.Disponibilidad(escenario.Modo).Disponible;
        if (audioDeSenales)
        {
            pcm = await _generador!.GenerarPeriodoAsync(escenario.Modo, periodo, escenario.Semilla, ct).ConfigureAwait(false);
        }

        pcm ??= GenerarRuido(escenario.Semilla, indice, periodo.Interferencia);
        _ = PublicarAudioAsync(pcm, escenario.Semilla + indice, ct);

        if (!audioDeSenales)
        {
            // Decodificaciones directas (sin audio): se publican como si las hubiera decodificado el decodificador.
            foreach (SenalDemo senal in senales)
            {
                MensajeDecodificado mensaje = ConstruirMensaje(senal, escenario.Modo, inicioPeriodo);
                _estado.PublicarDecodificacion(mensaje);
                await EntregarAlSecuenciadorAsync(mensaje, ct).ConfigureAwait(false);
            }
        }

        foreach (RespuestaVirtual completo in contactosCompletos)
        {
            await RegistrarContactoAsync(completo, escenario, inicioPeriodo).ConfigureAwait(false);
        }

        return periodo;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await SalirAsync(true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error al salir del modo demo durante el cierre.");
        }
    }

    private async Task EntrarEnSimulacionAsync(ModoAplicacion modo, EscenarioDemo? escenario, CancellationToken ct)
    {
        if (_estado.Modo != ModoAplicacion.Real)
        {
            throw new ModoDemoException("Demo_Err_YaActiva", "Ya hay una demo o una reproduccion en curso.");
        }

        if (_conexion.Coordinador?.Transmitiendo == true)
        {
            throw new ModoDemoException("Demo_Err_Transmitiendo", "El transmisor real esta activo: liberelo antes de entrar en demo.");
        }

        EstadoSecuencia fase = _operacion.EstadoActual;
        if (fase.TransmitiendoAhora || fase.Fase is not (FaseQsoFt8.Inactivo or FaseQsoFt8.QsoCompletado))
        {
            throw new ModoDemoException("Demo_Err_ContactoEnCurso", "Hay un contacto real en curso: terminelo antes de entrar en demo.");
        }

        // 1) Se pausa lo real (satelites, SDR real, DX Cluster...). Nada se reanuda solo al salir.
        _pausados.Clear();
        foreach (IParticipanteModoDemo p in _participantes)
        {
            try
            {
                await p.AlEntrarEnSimulacionAsync(ct).ConfigureAwait(false);
                _pausados.Add(p);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "El participante {Nombre} no pudo pausarse.", p.Nombre);
            }
        }

        // 2) Desde aqui todo lo que ve el resto del Servicio es simulado (libro, audio, relay, UDP).
        _estado.Establecer(modo, escenario);
        _registroUdp.Establecer(true);

        // 3) Se suelta la captura de audio real y se cierra la radio real (el puerto queda libre).
        if (_audioConmutable is not null)
        {
            await _audioConmutable.DetenerCapturaRealAsync(ct).ConfigureAwait(false);
        }
    }

    private async Task ResolverIdentidadAsync(string? indicativo, string? cuadricula, CancellationToken ct)
    {
        string? ind = indicativo;
        string? grid = cuadricula;
        if ((string.IsNullOrWhiteSpace(ind) || string.IsNullOrWhiteSpace(grid)) && _configuracion is not null)
        {
            try
            {
                ConfiguracionCompleta cfg = await _configuracion.CargarAsync(ct).ConfigureAwait(false);
                ind = string.IsNullOrWhiteSpace(ind) ? cfg.Estacion.IndicativoPropio : ind;
                grid = string.IsNullOrWhiteSpace(grid) ? cfg.Estacion.Localizador : grid;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "No se pudo leer la configuracion de la estacion; se usan valores de demo.");
            }
        }

        _indicativo = string.IsNullOrWhiteSpace(ind) ? "N0CALL" : ind.Trim().ToUpperInvariant();
        _cuadricula = string.IsNullOrWhiteSpace(grid) || grid.Trim().Length < 4 ? "AA00" : grid.Trim()[..4].ToUpperInvariant();
    }

    private void AplicarFallo(FalloRadioDemo fallo)
    {
        _radio?.FijarFallo(fallo);
        _audioSimulado.FraccionPerdidas = fallo == FalloRadioDemo.AudioConPerdidas ? 0.25 : 0.0;
        if (_medidores is not null)
        {
            _medidores.RoeElevada = fallo == FalloRadioDemo.TransmisionAtascada;
        }
    }

    private async Task BucleAsync(CancellationToken ct)
    {
        try
        {
            long indice = 0;
            DateTimeOffset ahora = _reloj.GetUtcNow();
            await EjecutarPeriodoAsync(indice++, AlinearAlPeriodo(ahora), ct).ConfigureAwait(false);
            while (!ct.IsCancellationRequested)
            {
                ahora = _reloj.GetUtcNow();
                long siguiente = ((ahora.ToUnixTimeSeconds() / SegundosPeriodo) + 1) * SegundosPeriodo;
                DateTimeOffset inicio = DateTimeOffset.FromUnixTimeSeconds(siguiente);
                await Task.Delay(inicio - ahora, _reloj, ct).ConfigureAwait(false);
                await EjecutarPeriodoAsync(indice++, inicio, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Salida normal.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "El bucle de la banda simulada termino con un error.");
        }
    }

    private static DateTimeOffset AlinearAlPeriodo(DateTimeOffset instante) =>
        DateTimeOffset.FromUnixTimeSeconds(instante.ToUnixTimeSeconds() / SegundosPeriodo * SegundosPeriodo);

    private async Task PublicarAudioAsync(short[] pcm, long semilla, CancellationToken ct)
    {
        try
        {
            // Se entrega al ritmo de una captura real (bloques de 0,1 s).
            for (int inicio = 0; inicio < pcm.Length && !ct.IsCancellationRequested; inicio += PipelineAudioSimulado.MuestrasPorBloque)
            {
                int longitud = Math.Min(PipelineAudioSimulado.MuestrasPorBloque, pcm.Length - inicio);
                _audioSimulado.Publicar(pcm.AsMemory(inicio, longitud), semilla + inicio);
                await Task.Delay(TimeSpan.FromMilliseconds(100), _reloj, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Al salir de la demo se corta el audio.
        }
    }

    private static short[] GenerarRuido(long semilla, long indice, bool interferencia)
    {
        GeneradorAleatorioDemo azar = new(unchecked((semilla * 1_000_003L) + indice));
        short[] pcm = new short[15 * 12000];
        double frecuencia = 1000 + (azar.SiguienteDouble() * 1500);
        for (int i = 0; i < pcm.Length; i++)
        {
            double valor = 1500.0 * azar.SiguienteGaussiano();
            if (interferencia)
            {
                valor += 1200.0 * Math.Sin(2.0 * Math.PI * frecuencia * i / 12000.0);
            }

            pcm[i] = (short)Math.Clamp(Math.Round(valor), short.MinValue, short.MaxValue);
        }

        return pcm;
    }

    private static MensajeDecodificado ConstruirMensaje(SenalDemo senal, ModoOperacion modo, DateTimeOffset inicioPeriodo)
    {
        string[] t = senal.Texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string? emisor = null;
        string? destinatario = null;
        string? localizador = null;
        string? reporte = null;
        if (t.Length >= 3 && t[0] == "CQ")
        {
            emisor = t[1];
            localizador = t[2];
        }
        else if (t.Length >= 3)
        {
            destinatario = t[0];
            emisor = t[1];
            if (t[2].Length == 4 && char.IsLetter(t[2][0]) && char.IsDigit(t[2][2]) && t[2] != "RR73")
            {
                localizador = t[2];
            }
            else
            {
                reporte = t[2];
            }
        }

        return new MensajeDecodificado(inicioPeriodo, senal.FrecuenciaAudioHz, senal.SnrDb, senal.DeltaTiempo, modo, senal.Texto, null, emisor, destinatario, localizador, reporte);
    }

    private async Task EntregarAlSecuenciadorAsync(MensajeDecodificado mensaje, CancellationToken ct)
    {
        if (!string.Equals(mensaje.IndicativoDestinatario, _indicativo, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            await _operacion.ProcesarDecodificacionAsync(mensaje.Texto, mensaje.IndicativoEmisor, mensaje.Snr, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "El secuenciador rechazo la decodificacion de demo.");
        }
    }

    private async Task RegistrarContactoAsync(RespuestaVirtual r, EscenarioDemo escenario, DateTimeOffset inicioPeriodo)
    {
        DateTimeOffset inicio = inicioPeriodo.AddSeconds(-SegundosPeriodo * 5);
        DateTimeOffset tope = DateTimeOffset.UtcNow.AddSeconds(-1);
        if (inicio > tope)
        {
            inicio = tope;
        }

        ContactoPractica contacto = new(r.Indicativo, r.Localizador, inicio, r.SnrEnviadoPorUsuario, r.SnrRecibidoPorUsuario, escenario.FrecuenciaHz, escenario.Modo.ToString());
        try
        {
            Qso qso = Qso.Crear(
                new Indicativo(_indicativo),
                new Indicativo(r.Indicativo),
                inicio,
                Frecuencia.DesdeHz(escenario.FrecuenciaHz),
                escenario.Modo,
                (r.SnrEnviadoPorUsuario ?? 0).ToString("+00;-00", CultureInfo.InvariantCulture),
                escenario.PotenciaVatios,
                new Localizador(r.Localizador),
                "Practica (modo demo)");
            qso.Completar(tope > inicio ? tope : inicio, (r.SnrRecibidoPorUsuario ?? 0).ToString("+00;-00", CultureInfo.InvariantCulture));

            // Solo puede ir al libro de practica: el conmutador de libro ya apunta ahi, pero aqui se escribe directo para no depender de el.
            await _libro.AgregarAsync(qso, CancellationToken.None).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            _logger.LogDebug(ex, "Contacto de practica con datos no validos para el libro; se conserva solo en la lista de la demo.");
        }

        lock (_contactos)
        {
            _contactos.Add(contacto);
        }

        ContactoRegistrado?.Invoke(this, contacto);
    }

    private void SuscribirOperacion()
    {
        if (_suscritoOperacion)
        {
            return;
        }

        _txPrevio = false;
        _operacion.EstadoCambiado += AlCambiarOperacion;
        _suscritoOperacion = true;
    }

    private void DesuscribirOperacion()
    {
        if (!_suscritoOperacion)
        {
            return;
        }

        _operacion.EstadoCambiado -= AlCambiarOperacion;
        _suscritoOperacion = false;
    }

    private void AlCambiarOperacion(object? remitente, EstadoSecuencia estado)
    {
        bool subida = estado.TransmitiendoAhora && !_txPrevio;
        _txPrevio = estado.TransmitiendoAhora;
        if (subida && !string.IsNullOrWhiteSpace(estado.MensajeTxActual) && _estado.Modo == ModoAplicacion.Demo)
        {
            try
            {
                Transmitir(estado.MensajeTxActual);
            }
            catch (ModoDemoException)
            {
                // La demo termino mientras tanto.
            }
        }
    }
}

/// <summary>Detiene el receptor SDR real al entrar en demo (no se reconecta solo al salir).</summary>
public sealed class ParticipanteSdrDemo : IParticipanteModoDemo
{
    private readonly IServiceProvider _servicios;

    /// <summary>Crea el participante.</summary>
    /// <param name="servicios">Proveedor de servicios (el SDR se resuelve al usarlo).</param>
    public ParticipanteSdrDemo(IServiceProvider servicios)
    {
        _servicios = servicios;
    }

    /// <inheritdoc />
    public string Nombre => "SDR";

    /// <inheritdoc />
    public async Task AlEntrarEnSimulacionAsync(CancellationToken ct)
    {
        ServicioSdr? sdr = _servicios.GetService(typeof(ServicioSdr)) as ServicioSdr;
        if (sdr is not null)
        {
            await sdr.DesconectarAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Task AlSalirDeSimulacionAsync(CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Desconecta el TNC y las salidas de Packet al entrar en demo (no se reconectan solos al salir).</summary>
public sealed class ParticipantePacketDemo : IParticipanteModoDemo
{
    private readonly IServiceProvider _servicios;

    /// <summary>Crea el participante.</summary>
    /// <param name="servicios">Proveedor de servicios (Packet se resuelve al usarlo).</param>
    public ParticipantePacketDemo(IServiceProvider servicios)
    {
        _servicios = servicios;
    }

    /// <inheritdoc />
    public string Nombre => "Packet";

    /// <inheritdoc />
    public async Task AlEntrarEnSimulacionAsync(CancellationToken ct)
    {
        if (_servicios.GetService(typeof(RadioAficionado.Servicio.Packet.ServicioPacket)) is RadioAficionado.Servicio.Packet.ServicioPacket packet)
        {
            await packet.DesconectarTncAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Task AlSalirDeSimulacionAsync(CancellationToken ct) => Task.CompletedTask;
}
