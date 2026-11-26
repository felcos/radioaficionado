using System.Globalization;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Compliance;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Packet;

/// <summary>
/// Controlador unico de la transmision de packet y APRS. NADA sale por radio sin pasar por <see cref="TransmitirAsync"/>:
/// exige la activacion expresa, el aviso legal de la region, el indicativo propio, el plan de bandas, respeta la reserva de otras funciones,
/// limita las tramas por minuto, pide el PTT al coordinador unico (<see cref="ICoordinadorPtt"/>) y deja cada trama en el registro auditado.
/// </summary>
/// <remarks>
/// <para>Baliza, digipeater y respuestas del iGate se pausan mientras otra funcion tiene la reserva (ver <see cref="Reservar"/>); al liberarse
/// la reserva (o agotarse su tiempo maximo) se reanudan solas: la baliza emite una sola vez, no las atrasadas.</para>
/// <para>Un cliente de PTT interno (<c>interno:packet</c>) se identifica ante el coordinador; con <see cref="ConfiguracionTransmision.PttPorCoordinador"/>
/// en false el TNC lleva su propio PTT y la app solo comprueba que nadie mas este transmitiendo.</para>
/// </remarks>
public sealed class ControladorTransmision : IControladorTransmision
{
    /// <summary>Identificador del cliente de PTT ante el coordinador.</summary>
    public const string ClientePtt = "interno:packet";

    private readonly Func<ConfiguracionPacket> _configuracion;
    private readonly IProveedorEstacionPacket _estacion;
    private readonly IEnlaceTnc _enlace;
    private readonly ICoordinadorPtt _ptt;
    private readonly IServicioCompliance? _compliance;
    private readonly IRegistroTramas _registro;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ControladorTransmision>? _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly LimitadorPorVentana _limiteMinuto;
    private readonly SemaphoreSlim _cerrojoTransmision = new(1, 1);
    private readonly object _cerrojoReserva = new();
    private ReservaTransmision? _reserva;
    private volatile bool _pttActivo;

    /// <summary>Crea el controlador.</summary>
    /// <param name="configuracion">Proveedor de la configuracion vigente (se lee en cada trama: los cambios aplican al instante).</param>
    /// <param name="estacion">Datos de la estacion y del radio.</param>
    /// <param name="enlace">Enlace con el TNC.</param>
    /// <param name="ptt">Coordinador unico de PTT.</param>
    /// <param name="compliance">Plan de bandas (null: no se comprueba la banda).</param>
    /// <param name="registro">Registro de tramas (auditoria).</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    /// <param name="logger">Registro opcional.</param>
    /// <param name="esperar">Espera (null: <see cref="Task.Delay(TimeSpan, CancellationToken)"/>); las pruebas la sustituyen.</param>
    public ControladorTransmision(
        Func<ConfiguracionPacket> configuracion,
        IProveedorEstacionPacket estacion,
        IEnlaceTnc enlace,
        ICoordinadorPtt ptt,
        IServicioCompliance? compliance,
        IRegistroTramas registro,
        TimeProvider? reloj = null,
        ILogger<ControladorTransmision>? logger = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _estacion = estacion ?? throw new ArgumentNullException(nameof(estacion));
        _enlace = enlace ?? throw new ArgumentNullException(nameof(enlace));
        _ptt = ptt ?? throw new ArgumentNullException(nameof(ptt));
        _compliance = compliance;
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
        _esperar = esperar ?? ((t, ct) => Task.Delay(t, ct));
        _limiteMinuto = new LimitadorPorVentana(TimeSpan.FromMinutes(1), _reloj);
    }

    /// <inheritdoc />
    public event Action? EstadoCambiado;

    /// <inheritdoc />
    public EstadoTransmision Estado
    {
        get
        {
            ConfiguracionTransmision t = _configuracion().Transmision;
            return new EstadoTransmision(t.Activada, t.AvisoLegalAceptado, ReservaVigente()?.Propietario, _limiteMinuto.Contados(), _pttActivo);
        }
    }

    /// <inheritdoc />
    public IReservaTransmision? Reservar(string propietario, TimeSpan duracionMaxima, out string? ocupadoPor)
    {
        if (string.IsNullOrWhiteSpace(propietario))
        {
            throw new ArgumentException("Falta el nombre del propietario de la reserva.", nameof(propietario));
        }

        TimeSpan maximo = TimeSpan.FromSeconds(Math.Clamp(_configuracion().Transmision.ReservaMaximaSegundos, 10, 3600));
        TimeSpan duracion = duracionMaxima <= TimeSpan.Zero || duracionMaxima > maximo ? maximo : duracionMaxima;

        ReservaTransmision nueva;
        lock (_cerrojoReserva)
        {
            ReservaTransmision? actual = ReservaVigente();
            if (actual is not null)
            {
                ocupadoPor = actual.Propietario;
                return null;
            }

            nueva = new ReservaTransmision(propietario.Trim(), _reloj.GetUtcNow().UtcDateTime + duracion, _reloj, LiberarReserva);
            _reserva = nueva;
            ocupadoPor = null;
        }

        AvisarCambio();
        return nueva;
    }

    /// <inheritdoc />
    public ResultadoTransmision Comprobar(OrigenTransmision origen, IReservaTransmision? reserva = null)
    {
        ConfiguracionPacket config = _configuracion();
        ConfiguracionTransmision t = config.Transmision;

        if (!t.Activada)
        {
            return Denegada(MotivoDenegacionTransmision.Desactivada, "La transmision esta desactivada: la app solo escucha. Activala en Packet y APRS, Transmision.");
        }

        if (!t.AvisoLegalAceptado || !string.Equals(t.AvisoLegalRegion, _estacion.Region.ToString(), StringComparison.Ordinal))
        {
            return Denegada(MotivoDenegacionTransmision.SinAvisoLegal, "Falta aceptar el aviso legal de tu region antes de transmitir.");
        }

        if (!IndicativoValido(_estacion.Indicativo))
        {
            return Denegada(MotivoDenegacionTransmision.SinIndicativo, "Configura tu indicativo en Configuracion, Estacion: sin el no se puede transmitir.");
        }

        ReservaTransmision? vigente = ReservaVigente();
        if (vigente is not null)
        {
            bool esElPropietario = origen == OrigenTransmision.Reserva && reserva is not null && ReferenceEquals(reserva, vigente);
            if (!esElPropietario)
            {
                return new ResultadoTransmision(false, MotivoDenegacionTransmision.Reservada, "La transmision esta reservada por " + vigente.Propietario + ".", vigente.Propietario);
            }
        }
        else if (origen == OrigenTransmision.Reserva)
        {
            return Denegada(MotivoDenegacionTransmision.Reservada, "La reserva ya no esta vigente (se libero o agoto su tiempo maximo).");
        }

        ResultadoTransmision? banda = ComprobarBanda(t);
        if (banda is not null)
        {
            return banda;
        }

        if (!_limiteMinuto.Cabe(t.MaximoTramasPorMinuto))
        {
            return Denegada(MotivoDenegacionTransmision.LimiteDeTasa, $"Se alcanzo el limite de {t.MaximoTramasPorMinuto} tramas por minuto; espera un poco.");
        }

        return new ResultadoTransmision(true, MotivoDenegacionTransmision.Ninguno);
    }

    /// <inheritdoc />
    public async Task<ResultadoTransmision> TransmitirAsync(SolicitudTransmision solicitud, IReservaTransmision? reserva = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ConfiguracionPacket config = _configuracion();

        int maximoBytes = _enlace.Configuracion?.MaximoBytesTrama ?? config.Tnc.MaximoBytesTrama;
        if (solicitud.Trama is null || solicitud.Trama.Length == 0 || solicitud.Trama.Length > maximoBytes || ConversorAx25.Decodificar(solicitud.Trama) is null)
        {
            return Denegada(MotivoDenegacionTransmision.TramaInvalida, "La trama esta vacia, es demasiado grande o no es una trama AX.25 valida.");
        }

        await _cerrojoTransmision.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ResultadoTransmision permiso = Comprobar(solicitud.Origen, reserva);
            if (!permiso.Transmitida)
            {
                return permiso;
            }

            if (_enlace.Estado != EstadoEnlaceTnc.Conectado)
            {
                return Denegada(MotivoDenegacionTransmision.SinEnlace, "No hay conexion con el TNC. Conectalo en Packet y APRS, Enlace.");
            }

            ConfiguracionTransmision t = config.Transmision;
            bool pttTomado = false;
            try
            {
                if (t.PttPorCoordinador)
                {
                    RespuestaPtt respuesta = await _ptt.ActivarAsync(ClientePtt, exigirLatido: false, ct).ConfigureAwait(false);
                    if (!respuesta.Exito)
                    {
                        return respuesta.Resultado switch
                        {
                            ResultadoPtt.OcupadoPorOtro => Denegada(MotivoDenegacionTransmision.PttOcupado, "El PTT lo tiene " + (respuesta.Titular ?? "otro cliente") + "."),
                            ResultadoPtt.Bloqueado => Denegada(MotivoDenegacionTransmision.PttBloqueado, "El modo bloqueo del PTT esta activo."),
                            ResultadoPtt.SinRadio => Denegada(MotivoDenegacionTransmision.Error, "No hay radio conectado para el PTT. Si tu TNC lleva su propio PTT, desmarca \"PTT por el coordinador\"."),
                            _ => Denegada(MotivoDenegacionTransmision.Error, "El PTT fallo: " + respuesta.Motivo)
                        };
                    }

                    pttTomado = true;
                    _pttActivo = true;
                }
                else if (_ptt.Transmitiendo && !string.Equals(_ptt.Titular, ClientePtt, StringComparison.Ordinal))
                {
                    return Denegada(MotivoDenegacionTransmision.PttOcupado, "El PTT lo tiene " + (_ptt.Titular ?? "otro cliente") + ".");
                }

                if (t.RetardoPreviPttMs > 0 && pttTomado)
                {
                    await _esperar(TimeSpan.FromMilliseconds(t.RetardoPreviPttMs), ct).ConfigureAwait(false);
                }

                bool entregada = await _enlace.EnviarTramaAsync(solicitud.Trama, ct).ConfigureAwait(false);
                if (!entregada)
                {
                    return Denegada(MotivoDenegacionTransmision.Error, "El TNC no acepto la trama (" + _enlace.UltimaCausa + ").");
                }

                _limiteMinuto.TryContar(t.MaximoTramasPorMinuto);
                _registro.Registrar(new RegistroTrama(
                    _reloj.GetUtcNow().UtcDateTime,
                    SentidoTrama.Transmitida,
                    solicitud.Texto,
                    solicitud.Origen + ": " + solicitud.Motivo,
                    solicitud.Trama.Length));
                _logger?.LogInformation("Trama transmitida ({Origen}, {Bytes} bytes)", solicitud.Origen, solicitud.Trama.Length);

                if (pttTomado)
                {
                    // Se mantiene el PTT lo que dura la trama en el aire a 1200 baudios mas una cola.
                    double milisegundos = (solicitud.Trama.Length * 8.0 * 1000.0 / 1200.0) + 100.0;
                    await _esperar(TimeSpan.FromMilliseconds(milisegundos), ct).ConfigureAwait(false);
                }

                return new ResultadoTransmision(true, MotivoDenegacionTransmision.Ninguno);
            }
            finally
            {
                if (pttTomado)
                {
                    try
                    {
                        await _ptt.LiberarAsync(ClientePtt, forzar: false, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (Exception excepcion)
                    {
                        _logger?.LogWarning(excepcion, "No se pudo soltar el PTT tras la trama");
                    }

                    _pttActivo = false;
                }
            }
        }
        finally
        {
            _cerrojoTransmision.Release();
        }
    }

    private static ResultadoTransmision Denegada(MotivoDenegacionTransmision motivo, string detalle)
    {
        return new ResultadoTransmision(false, motivo, detalle);
    }

    private static bool IndicativoValido(string? indicativo)
    {
        if (string.IsNullOrWhiteSpace(indicativo))
        {
            return false;
        }

        string basico = indicativo.Trim().ToUpperInvariant();
        int guion = basico.IndexOf('-');
        if (guion >= 0)
        {
            basico = basico[..guion];
        }

        // En AX.25 el indicativo mide hasta 6 caracteres.
        return DireccionAx25.TryParse(basico, out DireccionAx25? d) && d.Ssid == 0;
    }

    private ResultadoTransmision? ComprobarBanda(ConfiguracionTransmision t)
    {
        long? hz = _estacion.FrecuenciaRadioHz;
        if (hz is null || _compliance is null)
        {
            return null;
        }

        try
        {
            string basico = _estacion.Indicativo.Trim().ToUpperInvariant();
            int guion = basico.IndexOf('-');
            if (guion >= 0)
            {
                basico = basico[..guion];
            }

            LicenciaOperador licencia = new(new Indicativo(basico), "XX", _estacion.Nivel, _estacion.Region, Math.Max(1, _estacion.PotenciaMaximaVatios));
            ResultadoCompliance resultado = _compliance.Verificar(Frecuencia.DesdeHz(hz.Value), ModoOperacion.PKT, licencia);
            if (resultado.EsPermitido || t.ConfirmarFueraDeBanda)
            {
                return null;
            }

            string frecuencia = (hz.Value / 1_000_000.0).ToString("0.000", CultureInfo.InvariantCulture);
            return Denegada(
                MotivoDenegacionTransmision.FueraDeBanda,
                $"El radio esta en {frecuencia} MHz, fuera del plan de bandas de packet de tu region ({resultado.Mensaje}). Cambia de frecuencia o confirma expresamente que quieres transmitir ahi.");
        }
        catch (Exception excepcion) when (excepcion is ArgumentException or ArgumentOutOfRangeException)
        {
            // No se pudo montar la licencia para comprobar: no se bloquea por una comprobacion imposible, pero se deja constancia.
            _logger?.LogWarning("No se pudo comprobar el plan de bandas: {Tipo}", excepcion.GetType().Name);
            return null;
        }
    }

    private ReservaTransmision? ReservaVigente()
    {
        lock (_cerrojoReserva)
        {
            if (_reserva is not null && !_reserva.Vigente)
            {
                _reserva = null;
                _ = Task.Run(AvisarCambio);
            }

            return _reserva;
        }
    }

    private void LiberarReserva(ReservaTransmision reserva)
    {
        lock (_cerrojoReserva)
        {
            if (ReferenceEquals(_reserva, reserva))
            {
                _reserva = null;
            }
        }

        AvisarCambio();
    }

    private void AvisarCambio()
    {
        try
        {
            EstadoCambiado?.Invoke();
        }
        catch (Exception excepcion)
        {
            _logger?.LogError(excepcion, "Error en un suscriptor de EstadoCambiado");
        }
    }
}

/// <summary>Reserva de transmision: caduca sola al agotar su tiempo maximo y se libera al desecharla.</summary>
public sealed class ReservaTransmision : IReservaTransmision
{
    private readonly TimeProvider _reloj;
    private readonly Action<ReservaTransmision> _alLiberar;
    private int _liberada;

    internal ReservaTransmision(string propietario, DateTime caducaUtc, TimeProvider reloj, Action<ReservaTransmision> alLiberar)
    {
        Propietario = propietario;
        CaducaUtc = caducaUtc;
        _reloj = reloj;
        _alLiberar = alLiberar;
    }

    /// <inheritdoc />
    public string Propietario { get; }

    /// <inheritdoc />
    public DateTime CaducaUtc { get; }

    /// <inheritdoc />
    public bool Vigente => Volatile.Read(ref _liberada) == 0 && _reloj.GetUtcNow().UtcDateTime < CaducaUtc;

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _liberada, 1) == 0)
        {
            _alLiberar(this);
        }
    }
}
