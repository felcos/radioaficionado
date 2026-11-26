using System.Globalization;
using System.Net.Sockets;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using RadioAficionado.Aplicacion.Packet;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Infraestructura.Aprs;
using RadioAficionado.Nativo.Packet;
using RadioAficionado.Servicio.Hubs;

namespace RadioAficionado.Servicio.Packet;

/// <summary>Resultado de probar la conexion con el TNC: que ocurre y que corregir.</summary>
/// <param name="Conectado">True si hay conexion.</param>
/// <param name="Estado">Estado del enlace.</param>
/// <param name="Causa">Causa del fallo.</param>
/// <param name="Accion">Codigo estable de la accion recomendada (para i18n).</param>
/// <param name="Detalle">Detalle tecnico.</param>
/// <param name="TramasUltimosSesentaSegundos">Tramas de radio recibidas en el ultimo minuto.</param>
/// <param name="PuertosAgw">Puertos del TNC si la conexion es AGW y respondio.</param>
public sealed record ResultadoProbarTnc(bool Conectado, EstadoEnlaceTnc Estado, CausaFalloTnc Causa, string Accion, string? Detalle, int TramasUltimosSesentaSegundos, IReadOnlyList<string>? PuertosAgw);

/// <summary>Resultado de activar el iGate.</summary>
/// <param name="Activado">True si quedo activo.</param>
/// <param name="Codigo">Codigo estable: <c>ok</c>, <c>sin_indicativo</c>, <c>sin_credenciales</c>, <c>sin_internet</c>, <c>credenciales_rechazadas</c>.</param>
/// <param name="CodigoHttp">Codigo del contrato de errores.</param>
public sealed record ResultadoActivarIgate(bool Activado, string Codigo, int CodigoHttp);

/// <summary>Estado de la reproduccion de una captura.</summary>
/// <param name="Activa">True mientras se reproduce.</param>
/// <param name="Total">Tramas validas de la captura.</param>
/// <param name="Entregadas">Tramas ya entregadas.</param>
/// <param name="Invalidas">Lineas omitidas por invalidas.</param>
public sealed record EstadoCaptura(bool Activa, int Total, int Entregadas, int Invalidas);

/// <summary>
/// Orquestador de Packet y APRS por radio en el Servicio (dueno unico del TNC, ADR-010): conecta las piezas (enlace con el TNC, APRS por radio,
/// APRS-IS del iGate, concentrador, mensajes, baliza, digipeater, iGate, registro de tramas), mantiene las tareas de fondo (baliza, reintentos,
/// reconexion del iGate) y avisa a la pantalla por SignalR. NADA transmite desde aqui: todo pasa por <see cref="IControladorTransmision"/>.
/// </summary>
public sealed class ServicioPacket : BackgroundService
{
    private static readonly TimeSpan _periodo = TimeSpan.FromSeconds(2);

    private readonly RadioAficionado.Dominio.Demo.IServicioModoDemo? _demo;
    private readonly RepositorioConfiguracionPacket _repositorio;
    private readonly EnlaceTncConmutable _enlace;
    private readonly ClienteAprsRf _rf;
    private readonly IPasarelaAprsIs _pasarela;
    private readonly ConcentradorAprs _concentrador;
    private readonly GestorMensajesAprs _mensajes;
    private readonly ServicioBaliza _baliza;
    private readonly ServicioDigipeater _digipeater;
    private readonly ServicioIgate _igate;
    private readonly IControladorTransmision _controlador;
    private readonly IRegistroTramas _registro;
    private readonly IGestorProcesoTnc _direwolf;
    private readonly ProveedorEstacionPacket _estacion;
    private readonly IAlmacenCredenciales _credenciales;
    private readonly IHubContext<HubPacket, IClienteHubPacket> _hub;
    private readonly ILogger<ServicioPacket> _logger;
    private readonly Channel<TramaRadioOida> _cola = Channel.CreateBounded<TramaRadioOida>(new BoundedChannelOptions(2000) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly SemaphoreSlim _cerrojoCaptura = new(1, 1);
    private CancellationTokenSource? _captura;
    private int _capturaTotal;
    private int _capturaEntregadas;
    private int _capturaInvalidas;
    private volatile bool _capturaActiva;
    private DateTime _proximaComprobacionIgateUtc = DateTime.MinValue;
    private bool _igateConectadoDeseado;

    /// <summary>Crea el servicio.</summary>
    /// <param name="repositorio">Configuracion.</param>
    /// <param name="enlace">Enlace conmutable con el TNC.</param>
    /// <param name="rf">Fuente de APRS por radio.</param>
    /// <param name="pasarela">Conexion con APRS-IS del iGate.</param>
    /// <param name="concentrador">Concentrador de estaciones.</param>
    /// <param name="mensajes">Gestor de mensajes.</param>
    /// <param name="baliza">Baliza.</param>
    /// <param name="digipeater">Digipeater.</param>
    /// <param name="igate">iGate.</param>
    /// <param name="controlador">Controlador de transmision.</param>
    /// <param name="registro">Registro de tramas.</param>
    /// <param name="direwolf">Gestor del proceso de Direwolf.</param>
    /// <param name="estacion">Datos de la estacion.</param>
    /// <param name="credenciales">Almacen cifrado de credenciales.</param>
    /// <param name="hub">Hub de la pantalla.</param>
    /// <param name="logger">Registro.</param>
    public ServicioPacket(
        RepositorioConfiguracionPacket repositorio,
        EnlaceTncConmutable enlace,
        ClienteAprsRf rf,
        IPasarelaAprsIs pasarela,
        ConcentradorAprs concentrador,
        GestorMensajesAprs mensajes,
        ServicioBaliza baliza,
        ServicioDigipeater digipeater,
        ServicioIgate igate,
        IControladorTransmision controlador,
        IRegistroTramas registro,
        IGestorProcesoTnc direwolf,
        ProveedorEstacionPacket estacion,
        IAlmacenCredenciales credenciales,
        IHubContext<HubPacket, IClienteHubPacket> hub,
        ILogger<ServicioPacket> logger,
        RadioAficionado.Dominio.Demo.IServicioModoDemo? demo = null)
    {
        _demo = demo;
        _repositorio = repositorio;
        _enlace = enlace;
        _rf = rf;
        _pasarela = pasarela;
        _concentrador = concentrador;
        _mensajes = mensajes;
        _baliza = baliza;
        _digipeater = digipeater;
        _igate = igate;
        _controlador = controlador;
        _registro = registro;
        _direwolf = direwolf;
        _estacion = estacion;
        _credenciales = credenciales;
        _hub = hub;
        _logger = logger;

        _rf.TramaOida += trama => _cola.Writer.TryWrite(trama);
        _pasarela.PaqueteRecibido += paquete => _ = ProcesarInternetAsync(paquete);
        _registro.Registrada += r => _ = Notificar(h => h.Trama(ProyeccionesPacket.Trama(r)));
        _concentrador.EstacionActualizada += e => _ = Notificar(h => h.Estacion(ProyeccionesPacket.Estacion(e)));
        _mensajes.MensajeSalienteCambiado += m => _ = Notificar(h => h.MensajeSaliente(ProyeccionesPacket.Saliente(m)));
        _mensajes.MensajeRecibido += m => _ = Notificar(h => h.MensajeEntrante(ProyeccionesPacket.Entrante(m)));
        _enlace.EstadoCambiado += estado => _ = NotificarEstado();
        _controlador.EstadoCambiado += () => _ = NotificarEstado();
        _direwolf.EstadoCambiado += estadoProceso => _ = NotificarEstado();
    }

    /// <summary>Configuracion vigente.</summary>
    public ConfiguracionPacket Configuracion => _repositorio.Actual;

    /// <summary>Estado de la reproduccion de una captura.</summary>
    public EstadoCaptura Captura => new(_capturaActiva, _capturaTotal, _capturaEntregadas, _capturaInvalidas);

    /// <summary>Region efectiva para las frecuencias y el aviso legal: la configurada o la de la estacion.</summary>
    /// <returns>Region ITU.</returns>
    public RegionItu RegionEfectiva()
    {
        return Enum.TryParse(Configuracion.Region, out RegionItu region) && Enum.IsDefined(region) ? region : _estacion.Region;
    }

    /// <summary>Estado completo para la pantalla.</summary>
    /// <returns>Objeto serializable.</returns>
    public async Task<object> EstadoAsync()
    {
        ConfiguracionPacket c = Configuracion;
        EstadisticasEnlace e = _enlace.Estadisticas;
        TimeSpan intervalo = ServicioBaliza.IntervaloEfectivo(c.Baliza, out bool aplicadoMinimo);
        RegionItu region = RegionEfectiva();
        long? hz = _estacion.FrecuenciaRadioHz;
        PresetFrecuenciaAprs principal = PresetsFrecuenciaAprs.Principal(region);
        EstadoTransmision t = _controlador.Estado;
        bool credenciales = await TieneCredencialesAsync().ConfigureAwait(false);

        return new
        {
            enlace = new
            {
                estado = _enlace.Estado.ToString(),
                causa = _enlace.UltimaCausa.ToString(),
                detalle = _enlace.UltimoDetalle,
                tipo = c.Tnc.Tipo.ToString(),
                estadisticas = new
                {
                    recibidas = e.TramasRecibidas,
                    enviadas = e.TramasEnviadas,
                    descartadasTamano = e.TramasDescartadasTamano,
                    descartadasFrecuencia = e.TramasDescartadasFrecuencia,
                    descartadasInvalidas = e.TramasDescartadasInvalidas,
                    reconexiones = e.Reconexiones,
                    origenInvalido = _rf.DescartadasOrigenInvalido
                }
            },
            transmision = new
            {
                activada = t.Activada,
                avisoLegalAceptado = t.AvisoLegalAceptado,
                avisoLegalRegion = c.Transmision.AvisoLegalRegion,
                propietarioReserva = t.PropietarioReserva,
                tramasUltimoMinuto = t.TramasUltimoMinuto,
                pttActivo = t.EstaPttActivo,
                pttPorCoordinador = c.Transmision.PttPorCoordinador,
                maximoTramasPorMinuto = c.Transmision.MaximoTramasPorMinuto
            },
            estacion = new { indicativo = _estacion.Indicativo, tieneIndicativo = _estacion.Indicativo.Length > 0, region = region.ToString(), latitud = _estacion.Latitud, longitud = _estacion.Longitud },
            baliza = new
            {
                activa = c.Baliza.Activa,
                intervaloEfectivoMinutos = intervalo.TotalMinutes,
                seAplicoMinimo = aplicadoMinimo,
                ultimaUtc = _baliza.UltimaEmisionUtc,
                proximaUtc = _baliza.ProximaUtc()
            },
            digipeater = new { activo = c.Digipeater.Activo, retransmitidas = _digipeater.Retransmitidas, ignoradas = _digipeater.Ignoradas },
            igate = new
            {
                activo = c.Igate.Activo,
                conectado = _pasarela.EstaConectado,
                verificado = _pasarela.LoginVerificado,
                tieneCredenciales = credenciales,
                pasadasARed = _igate.PasadasARed,
                pasadasARadio = _igate.PasadasARadio
            },
            direwolf = new { estado = _direwolf.Estado.ToString(), salida = _direwolf.SalidaReciente.TakeLast(40).ToArray(), rutaConfigurada = c.Direwolf.Ruta.Length > 0 },
            captura = Captura,
            frecuencia = new
            {
                hz,
                coincideConRegion = hz is null || PresetsFrecuenciaAprs.CoincideConRegion(hz.Value, region),
                presetRegion = principal.Nombre,
                presetHz = principal.FrecuenciaHz
            },
            mensajes = new { sinLeer = _mensajes.SinLeer() },
            estaciones = _concentrador.Cantidad
        };
    }

    /// <summary>Conecta con el TNC con la configuracion vigente (o la indicada).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si quedo conectado en el primer intento.</returns>
    public Task<bool> ConectarTncAsync(CancellationToken ct = default)
    {
        if (_demo?.EsSimulado == true)
        {
            // Modo demo o reproduccion: no se abre el TNC real.
            return Task.FromResult(false);
        }

        return _enlace.ConectarAsync(Configuracion.Tnc, ct);
    }

    /// <summary>Desconecta del TNC.</summary>
    /// <returns>Tarea.</returns>
    public Task DesconectarTncAsync()
    {
        return _enlace.DesconectarAsync();
    }

    /// <summary>
    /// Prueba la conexion con el TNC y explica que corregir: conecta (si no lo esta), espera el resultado y recomienda una accion.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado de la prueba.</returns>
    public async Task<ResultadoProbarTnc> ProbarTncAsync(CancellationToken ct = default)
    {
        if (_enlace.Estado != EstadoEnlaceTnc.Conectado && _demo?.EsSimulado != true)
        {
            await _enlace.ConectarAsync(Configuracion.Tnc, ct).ConfigureAwait(false);
        }

        bool conectado = _enlace.Estado == EstadoEnlaceTnc.Conectado;
        IReadOnlyList<string>? puertos = null;
        if (conectado && Configuracion.Tnc.Tipo == TipoEnlaceTnc.Agw)
        {
            puertos = await _enlace.Agw.ObtenerPuertosAsync(ct).ConfigureAwait(false);
        }

        DateTime desde = DateTime.UtcNow.AddSeconds(-60);
        int tramas = _registro.Recientes(1000).Count(r => r.Sentido == SentidoTrama.Recibida && r.FechaUtc >= desde);
        string accion = conectado
            ? (tramas == 0 ? "sin_tramas" : "correcto")
            : _enlace.UltimaCausa switch
            {
                CausaFalloTnc.ConexionRechazada => Configuracion.Tnc.Tipo == TipoEnlaceTnc.Agw ? "iniciar_tnc_agw" : "iniciar_tnc",
                CausaFalloTnc.PuertoSerieOcupado => "cerrar_otro_programa",
                CausaFalloTnc.PuertoSerieInexistente => "revisar_puerto_serie",
                CausaFalloTnc.DireccionInvalida => "revisar_direccion",
                CausaFalloTnc.SinRespuesta => "sin_respuesta",
                CausaFalloTnc.LimiteDeReintentos => "limite_reintentos",
                _ => "revisar_configuracion"
            };

        if (conectado && puertos is null && Configuracion.Tnc.Tipo == TipoEnlaceTnc.Agw)
        {
            accion = "sin_respuesta";
        }

        return new ResultadoProbarTnc(conectado, _enlace.Estado, _enlace.UltimaCausa, accion, _enlace.UltimoDetalle, tramas, puertos);
    }

    /// <summary>
    /// Activa la transmision tras confirmar el aviso legal de la region. Sin indicativo propio no se activa.
    /// </summary>
    /// <param name="region">Region cuyo aviso confirma el usuario (debe coincidir con la efectiva).</param>
    /// <returns>Codigo estable (<c>ok</c>, <c>sin_indicativo</c>, <c>region_distinta</c>) y codigo HTTP.</returns>
    public (string Codigo, int CodigoHttp) ActivarTransmision(string region)
    {
        if (string.IsNullOrWhiteSpace(_estacion.Indicativo))
        {
            return ("sin_indicativo", 403);
        }

        if (!string.Equals(region, RegionEfectiva().ToString(), StringComparison.Ordinal))
        {
            return ("region_distinta", 400);
        }

        ConfiguracionPacket copia = _repositorio.Copiar();
        copia.Transmision.Activada = true;
        copia.Transmision.AvisoLegalAceptado = true;
        copia.Transmision.AvisoLegalRegion = region;
        copia.Transmision.AvisoLegalFecha = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        _repositorio.Guardar(copia);
        _logger.LogInformation("Transmision de packet ACTIVADA por el usuario (aviso legal de {Region})", region);
        _ = NotificarEstado();
        return ("ok", 200);
    }

    /// <summary>Desactiva la transmision (y con ella baliza, digipeater y respuestas del iGate): la app vuelve a solo escuchar.</summary>
    public void DesactivarTransmision()
    {
        ConfiguracionPacket copia = _repositorio.Copiar();
        copia.Transmision.Activada = false;
        _repositorio.Guardar(copia);
        _logger.LogInformation("Transmision de packet DESACTIVADA");
        _ = NotificarEstado();
    }

    /// <summary>Indica si hay un codigo de acceso de APRS-IS guardado (sin devolver nunca el codigo).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si hay un codigo guardado.</returns>
    public async Task<bool> TieneCredencialesAsync(CancellationToken ct = default)
    {
        string? cuenta = CuentaCredenciales();
        return cuenta is not null && !string.IsNullOrEmpty(await _credenciales.ObtenerAsync(ServicioExterno.AprsIs, cuenta, "passcode", ct).ConfigureAwait(false));
    }

    /// <summary>Guarda cifrado el codigo de acceso de APRS-IS (nunca se registra ni se devuelve).</summary>
    /// <param name="passcode">Codigo numerico.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>False si falta el indicativo o el codigo no es un numero de 1 a 5 cifras.</returns>
    public async Task<bool> GuardarCredencialesAsync(string passcode, CancellationToken ct = default)
    {
        string? cuenta = CuentaCredenciales();
        if (cuenta is null || string.IsNullOrWhiteSpace(passcode) || passcode.Trim().Length > 6 || !int.TryParse(passcode.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int valor) || valor < -1 || valor > 32767)
        {
            return false;
        }

        await _credenciales.GuardarAsync(ServicioExterno.AprsIs, cuenta, "passcode", valor.ToString(CultureInfo.InvariantCulture), ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>Borra el codigo de acceso guardado.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>True si existia.</returns>
    public async Task<bool> EliminarCredencialesAsync(CancellationToken ct = default)
    {
        string? cuenta = CuentaCredenciales();
        return cuenta is not null && await _credenciales.EliminarAsync(ServicioExterno.AprsIs, cuenta, "passcode", ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Activa el iGate: comprueba indicativo y credenciales, intenta la conexion con APRS-IS y solo si el servidor acepta el login lo deja activo.
    /// Sin Internet se explica y NO se activa.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado con codigo estable.</returns>
    public async Task<ResultadoActivarIgate> ActivarIgateAsync(CancellationToken ct = default)
    {
        string? igate = _igate.IndicativoIgate();
        if (igate is null)
        {
            return new ResultadoActivarIgate(false, "sin_indicativo", 403);
        }

        string? passcode = await ObtenerPasscodeAsync(ct).ConfigureAwait(false);
        if (passcode is null)
        {
            return new ResultadoActivarIgate(false, "sin_credenciales", 400);
        }

        ResultadoActivarIgate resultado = await ConectarPasarelaAsync(igate, passcode, ct).ConfigureAwait(false);
        if (!resultado.Activado)
        {
            return resultado;
        }

        ConfiguracionPacket copia = _repositorio.Copiar();
        copia.Igate.Activo = true;
        _repositorio.Guardar(copia);
        _igateConectadoDeseado = true;
        _ = NotificarEstado();
        return resultado;
    }

    /// <summary>Desactiva el iGate y cierra la conexion con APRS-IS.</summary>
    /// <returns>Tarea.</returns>
    public async Task DesactivarIgateAsync()
    {
        ConfiguracionPacket copia = _repositorio.Copiar();
        copia.Igate.Activo = false;
        _repositorio.Guardar(copia);
        _igateConectadoDeseado = false;
        await _pasarela.DesconectarAsync().ConfigureAwait(false);
        _ = NotificarEstado();
    }

    /// <summary>Inicia Direwolf como proceso externo con la configuracion vigente.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Resultado.</returns>
    public Task<ResultadoProcesoTnc> IniciarDirewolfAsync(CancellationToken ct = default)
    {
        return _direwolf.IniciarAsync(Configuracion.Direwolf, _estacion.Indicativo, ct);
    }

    /// <summary>Detiene Direwolf.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public Task DetenerDirewolfAsync(CancellationToken ct = default)
    {
        return _direwolf.DetenerAsync(ct);
    }

    /// <summary>
    /// Reproduce una captura como si llegara por radio (sin radio ni TNC). No transmite nada.
    /// </summary>
    /// <param name="lineas">Lineas de la captura.</param>
    /// <param name="velocidad">Factor de velocidad.</param>
    /// <returns>True si arranco; false si ya hay una reproduccion en curso.</returns>
    public async Task<(bool Iniciada, CapturaTramas Captura)> ReproducirCapturaAsync(IEnumerable<string> lineas, double velocidad)
    {
        CapturaTramas captura = ReproductorTramas.Cargar(lineas);
        await _cerrojoCaptura.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_capturaActiva)
            {
                return (false, captura);
            }

            _capturaActiva = true;
            _capturaTotal = captura.Lineas.Count;
            _capturaEntregadas = 0;
            _capturaInvalidas = captura.Invalidas;
            _captura = new CancellationTokenSource();
            CancellationToken ct = _captura.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await ReproductorTramas.ReproducirAsync(captura, texto =>
                    {
                        TramaAx25? trama = ConversorAx25.DeTexto(texto);
                        if (trama is not null)
                        {
                            _rf.InyectarTrama(ConversorAx25.Codificar(trama));
                        }

                        Interlocked.Increment(ref _capturaEntregadas);
                        return Task.CompletedTask;
                    }, velocidad, null, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Detenida por el usuario.
                }
                finally
                {
                    _capturaActiva = false;
                    _ = NotificarEstado();
                }
            }, CancellationToken.None);
            return (true, captura);
        }
        finally
        {
            _cerrojoCaptura.Release();
        }
    }

    /// <summary>Detiene la reproduccion de la captura.</summary>
    public void DetenerCaptura()
    {
        _captura?.Cancel();
    }

    /// <summary>Hace una copia de la configuracion tras validarla y aplica los cambios de transmision de forma segura (no se activa nada desde aqui).</summary>
    /// <param name="nueva">Configuracion propuesta.</param>
    /// <returns>Problemas de validacion (vacio si se guardo).</returns>
    public IReadOnlyList<ProblemaConfiguracion> GuardarConfiguracion(ConfiguracionPacket nueva)
    {
        IReadOnlyList<ProblemaConfiguracion> problemas = ValidadorConfiguracionPacket.Validar(nueva);
        if (problemas.Count > 0)
        {
            return problemas;
        }

        ConfiguracionPacket actual = _repositorio.Actual;
        // La activacion de transmision, baliza, digipeater e iGate son decisiones expresas con su propio paso: no cambian desde aqui.
        nueva.Transmision.Activada = actual.Transmision.Activada;
        nueva.Transmision.AvisoLegalAceptado = actual.Transmision.AvisoLegalAceptado;
        nueva.Transmision.AvisoLegalRegion = actual.Transmision.AvisoLegalRegion;
        nueva.Transmision.AvisoLegalFecha = actual.Transmision.AvisoLegalFecha;
        nueva.Igate.Activo = actual.Igate.Activo;
        _repositorio.Guardar(nueva);
        _ = NotificarEstado();
        return Array.Empty<ProblemaConfiguracion>();
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await _estacion.ActualizarAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (Exception excepcion) when (excepcion is not OperationCanceledException)
        {
            _logger.LogWarning("No se pudo leer la configuracion de la estacion: {Tipo}", excepcion.GetType().Name);
        }

        if (_direwolf is GestorProcesoDirewolf gestor)
        {
            gestor.LimpiarHuerfano();
        }

        if (Configuracion.ConectarAlArrancar)
        {
            _ = Task.Run(() => _enlace.ConectarAsync(Configuracion.Tnc, stoppingToken), stoppingToken);
        }

        Task consumidor = ConsumirColaAsync(stoppingToken);
        using PeriodicTimer temporizador = new(_periodo);
        try
        {
            while (await temporizador.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await TareasPeriodicasAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }

        _cola.Writer.TryComplete();
        try
        {
            await consumidor.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        _captura?.Cancel();
        try
        {
            await _pasarela.DesconectarAsync().ConfigureAwait(false);
            await _enlace.DesconectarAsync().ConfigureAwait(false);
            await _direwolf.DetenerAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // El contenedor de dependencias ya libero alguno de los servicios: no queda nada que cerrar.
        }
    }

    private async Task TareasPeriodicasAsync(CancellationToken ct)
    {
        if (_demo?.EsSimulado == true)
        {
            // Modo demo o reproduccion: ni balizas, ni iGate, ni mensajes salen al exterior.
            return;
        }

        try
        {
            await _estacion.ActualizarAsync(ct).ConfigureAwait(false);
            await _baliza.TickAsync(ct).ConfigureAwait(false);
            await _mensajes.ProcesarVencimientosAsync(ct).ConfigureAwait(false);
            await MantenerPasarelaAsync(ct).ConfigureAwait(false);
        }
        catch (Exception excepcion) when (excepcion is not OperationCanceledException)
        {
            _logger.LogWarning(excepcion, "Error en las tareas periodicas de Packet");
        }
    }

    private async Task MantenerPasarelaAsync(CancellationToken ct)
    {
        ConfiguracionIgate g = Configuracion.Igate;
        if (!g.Activo)
        {
            if (_pasarela.EstaConectado && _igateConectadoDeseado)
            {
                await _pasarela.DesconectarAsync().ConfigureAwait(false);
                _igateConectadoDeseado = false;
            }

            return;
        }

        _igateConectadoDeseado = true;
        if (_pasarela.EstaConectado || DateTime.UtcNow < _proximaComprobacionIgateUtc)
        {
            return;
        }

        _proximaComprobacionIgateUtc = DateTime.UtcNow.AddSeconds(30);
        string? igate = _igate.IndicativoIgate();
        string? passcode = await ObtenerPasscodeAsync(ct).ConfigureAwait(false);
        if (igate is null || passcode is null)
        {
            return;
        }

        await ConectarPasarelaAsync(igate, passcode, ct).ConfigureAwait(false);
    }

    private async Task<ResultadoActivarIgate> ConectarPasarelaAsync(string igate, string passcode, CancellationToken ct)
    {
        ConfiguracionIgate g = Configuracion.Igate;
        try
        {
            using CancellationTokenSource limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(10));
            // El codigo viaja solo en esta llamada: no se registra ni se guarda (el record no se escribe nunca en el registro).
            ConfiguracionAprs conexion = new(g.Servidor, g.Puerto, igate, int.Parse(passcode, CultureInfo.InvariantCulture), string.IsNullOrWhiteSpace(g.Filtro) ? null : g.Filtro);
            await _pasarela.ConectarAsync(conexion, limite.Token).ConfigureAwait(false);
        }
        catch (Exception excepcion) when (excepcion is SocketException or IOException or OperationCanceledException or TimeoutException)
        {
            await _pasarela.DesconectarAsync().ConfigureAwait(false);
            _logger.LogWarning("iGate: no se pudo conectar con APRS-IS ({Tipo})", excepcion.GetType().Name);
            return new ResultadoActivarIgate(false, "sin_internet", 503);
        }

        if (_pasarela.LoginVerificado == false)
        {
            await _pasarela.DesconectarAsync().ConfigureAwait(false);
            _logger.LogWarning("iGate: el servidor rechazo las credenciales");
            return new ResultadoActivarIgate(false, "credenciales_rechazadas", 502);
        }

        return new ResultadoActivarIgate(true, "ok", 200);
    }

    private async Task<string?> ObtenerPasscodeAsync(CancellationToken ct)
    {
        string? cuenta = CuentaCredenciales();
        if (cuenta is null)
        {
            return null;
        }

        string? valor = await _credenciales.ObtenerAsync(ServicioExterno.AprsIs, cuenta, "passcode", ct).ConfigureAwait(false);
        return !string.IsNullOrEmpty(valor) && int.TryParse(valor, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _) ? valor : null;
    }

    private string? CuentaCredenciales()
    {
        string basico = _estacion.Indicativo.Split('-')[0];
        return string.IsNullOrWhiteSpace(basico) ? null : basico;
    }

    private async Task ConsumirColaAsync(CancellationToken ct)
    {
        try
        {
            await foreach (TramaRadioOida oida in _cola.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                try
                {
                    await ProcesarRadioAsync(oida, ct).ConfigureAwait(false);
                }
                catch (Exception excepcion) when (excepcion is not OperationCanceledException)
                {
                    _logger.LogWarning(excepcion, "Error al procesar una trama de radio");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Parada normal.
        }
    }

    private async Task ProcesarRadioAsync(TramaRadioOida oida, CancellationToken ct)
    {
        _registro.Registrar(new RegistroTrama(DateTime.UtcNow, SentidoTrama.Recibida, oida.Texto, oida.Paquete is null ? "no_aprs_o_origen_no_valido" : null, oida.Bytes));
        byte[] bytes = ConversorAx25.Codificar(oida.Trama);

        if (oida.Paquete is not null)
        {
            ResultadoConcentrador resultado = _concentrador.Procesar(oida.Paquete);
            if (resultado.Interpretacion.Mensaje is { } mensaje)
            {
                await _mensajes.ProcesarRecibidoAsync(oida.Paquete, mensaje, ct).ConfigureAwait(false);
            }
        }

        await _digipeater.ProcesarAsync(bytes, ct).ConfigureAwait(false);

        DecisionIgate decision = _igate.DecidirRadioAInternet(oida.Trama);
        if (decision.Pasar && decision.Linea is not null && _pasarela.EstaConectado && await _pasarela.EnviarLineaCrudaAsync(decision.Linea, ct).ConfigureAwait(false))
        {
            _igate.AnotarPasadaARed();
        }
    }

    private async Task ProcesarInternetAsync(PaqueteAprs paquete)
    {
        try
        {
            ResultadoConcentrador resultado = _concentrador.Procesar(paquete with { Fuente = FuentePaquete.Internet });
            if (resultado.Interpretacion.Mensaje is { } mensaje)
            {
                await _mensajes.ProcesarRecibidoAsync(paquete, mensaje).ConfigureAwait(false);
            }

            await _igate.ProcesarInternetARadioAsync(paquete, resultado.Interpretacion.Mensaje).ConfigureAwait(false);
        }
        catch (Exception excepcion)
        {
            _logger.LogWarning(excepcion, "Error al procesar un paquete de APRS-IS");
        }
    }

    private Task NotificarEstado()
    {
        return Notificar(async h => await h.Estado(await EstadoAsync().ConfigureAwait(false)).ConfigureAwait(false));
    }

    private async Task Notificar(Func<IClienteHubPacket, Task> envio)
    {
        try
        {
            await envio(_hub.Clients.All).ConfigureAwait(false);
        }
        catch (Exception excepcion) when (excepcion is not OperationCanceledException)
        {
            _logger.LogDebug(excepcion, "No se pudo avisar a la pantalla de Packet");
        }
    }
}

/// <summary>Proyecciones a objetos serializables para la API y el hub (camelCase).</summary>
public static class ProyeccionesPacket
{
    /// <summary>Estacion.</summary>
    /// <param name="e">Estacion.</param>
    /// <returns>Objeto serializable.</returns>
    public static object Estacion(EstacionAprs e)
    {
        return new
        {
            id = e.Identificador,
            latitud = e.Posicion?.Latitud,
            longitud = e.Posicion?.Longitud,
            posicionInvalida = e.PosicionInvalida,
            simbolo = e.Simbolo?.ToString(),
            tabla = e.Tabla?.ToString(),
            velocidadKmh = e.VelocidadNudos is null ? (double?)null : InterpreteAprs.NudosAKilometrosPorHora(e.VelocidadNudos.Value),
            rumbo = e.Rumbo,
            altitudM = e.AltitudMetros,
            comentario = e.Comentario,
            estado = e.Estado,
            porRadio = e.PorRadio,
            porInternet = e.PorInternet,
            ultimaRadioUtc = e.UltimaRadioUtc,
            ultimaInternetUtc = e.UltimaInternetUtc,
            ultimaUtc = e.UltimaVezUtc,
            contenido = e.UltimoContenido,
            ruta = e.UltimaRuta,
            paquetesRadio = e.PaquetesRadio,
            paquetesInternet = e.PaquetesInternet,
            micE = e.MicE,
            meteo = e.Meteorologia is null ? null : new
            {
                vientoDir = e.Meteorologia.DireccionVientoGrados,
                vientoKmh = e.Meteorologia.VelocidadVientoKmh,
                rachaMph = e.Meteorologia.RachaMph,
                temperaturaC = e.Meteorologia.TemperaturaC,
                humedad = e.Meteorologia.HumedadPorcentaje,
                presionHpa = e.Meteorologia.PresionHpa
            }
        };
    }

    /// <summary>Trama del monitor.</summary>
    /// <param name="r">Trama.</param>
    /// <returns>Objeto serializable.</returns>
    public static object Trama(RegistroTrama r)
    {
        return new { fechaUtc = r.FechaUtc, sentido = r.Sentido == SentidoTrama.Recibida ? "RX" : "TX", texto = r.Texto, detalle = r.Detalle, bytes = r.Bytes };
    }

    /// <summary>Mensaje saliente.</summary>
    /// <param name="m">Mensaje.</param>
    /// <returns>Objeto serializable.</returns>
    public static object Saliente(MensajeAprsSaliente m)
    {
        return new
        {
            id = m.Id,
            numero = m.Numero,
            destinatario = m.Destinatario,
            texto = m.Texto,
            estado = m.Estado.ToString(),
            intentos = m.Intentos,
            creadoUtc = m.CreadoUtc,
            ultimoIntentoUtc = m.UltimoIntentoUtc,
            proximoIntentoUtc = m.ProximoIntentoUtc,
            detalle = m.Detalle
        };
    }

    /// <summary>Mensaje entrante.</summary>
    /// <param name="m">Mensaje.</param>
    /// <returns>Objeto serializable.</returns>
    public static object Entrante(MensajeAprsEntrante m)
    {
        return new { id = m.Id, fechaUtc = m.FechaUtc, origen = m.Origen, texto = m.Texto, numero = m.Numero, fuente = m.Fuente.ToString(), esBoletin = m.EsBoletin, leido = m.Leido };
    }
}
