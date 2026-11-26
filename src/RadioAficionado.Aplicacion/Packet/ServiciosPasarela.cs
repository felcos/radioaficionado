using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Packet;

/// <summary>
/// Emisor de informacion APRS por radio: monta la trama UI con el indicativo propio y la entrega siempre a <see cref="IControladorTransmision"/>.
/// </summary>
public sealed class EmisorAprsRf : IEmisorAprs
{
    private readonly Func<ConfiguracionPacket> _configuracion;
    private readonly IProveedorEstacionPacket _estacion;
    private readonly IControladorTransmision _controlador;

    /// <summary>Crea el emisor.</summary>
    /// <param name="configuracion">Configuracion vigente.</param>
    /// <param name="estacion">Datos de la estacion.</param>
    /// <param name="controlador">Controlador de transmision.</param>
    public EmisorAprsRf(Func<ConfiguracionPacket> configuracion, IProveedorEstacionPacket estacion, IControladorTransmision controlador)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _estacion = estacion ?? throw new ArgumentNullException(nameof(estacion));
        _controlador = controlador ?? throw new ArgumentNullException(nameof(controlador));
    }

    /// <inheritdoc />
    public Task<ResultadoTransmision> EnviarAsync(
        string informacion,
        OrigenTransmision origen,
        string motivo,
        string? destino = null,
        string? ruta = null,
        int? ssid = null,
        IReservaTransmision? reserva = null,
        CancellationToken ct = default)
    {
        ConfiguracionBaliza b = _configuracion().Baliza;
        string basico = (_estacion.Indicativo ?? string.Empty).Trim().ToUpperInvariant();
        int guion = basico.IndexOf('-');
        if (guion >= 0)
        {
            basico = basico[..guion];
        }

        if (!DireccionAx25.TryParse(basico, out DireccionAx25? propio))
        {
            return Task.FromResult(new ResultadoTransmision(false, MotivoDenegacionTransmision.SinIndicativo, "Configura tu indicativo (hasta 6 caracteres) para transmitir."));
        }

        propio = propio with { Ssid = ssid ?? b.Ssid };
        if (!DireccionAx25.TryParse(destino ?? b.Destino, out DireccionAx25? direccionDestino))
        {
            return Task.FromResult(new ResultadoTransmision(false, MotivoDenegacionTransmision.TramaInvalida, "Destino no valido."));
        }

        string textoRuta = ruta ?? b.Ruta;
        if (!ValidadorConfiguracionPacket.RutaValida(textoRuta))
        {
            return Task.FromResult(new ResultadoTransmision(false, MotivoDenegacionTransmision.TramaInvalida, "Ruta de repetidores no valida."));
        }

        List<DireccionAx25> repetidores = new();
        foreach (string parte in textoRuta.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            DireccionAx25.TryParse(parte, out DireccionAx25? r);
            repetidores.Add(r with { Repetido = false });
        }

        TramaAx25 trama = TramaAx25.CrearUi(direccionDestino, propio, repetidores.AsReadOnly(), Encoding.Latin1.GetBytes(informacion));
        byte[] bytes = ConversorAx25.Codificar(trama);
        return _controlador.TransmitirAsync(new SolicitudTransmision(bytes, origen, ConversorAx25.ATexto(trama), motivo), reserva, ct);
    }
}

/// <summary>Resultado de intentar una baliza.</summary>
public enum ResultadoBaliza
{
    /// <summary>Se emitio.</summary>
    Emitida = 0,

    /// <summary>La baliza esta desactivada.</summary>
    NoActiva = 1,

    /// <summary>Aun no toca (intervalo minimo o configurado).</summary>
    AunNoToca = 2,

    /// <summary>La transmision no esta permitida ahora (desactivada, reservada...).</summary>
    Pausada = 3,

    /// <summary>No hay posicion configurada ni de la estacion.</summary>
    SinPosicion = 4,

    /// <summary>La transmision fue denegada al intentarlo.</summary>
    Denegada = 5
}

/// <summary>
/// Baliza periodica propia: emite la posicion con comentario, simbolo y ruta configurables, con un intervalo minimo que NUNCA se incumple,
/// con ambiguedad opcional y sin emitir si la transmision esta desactivada.
/// </summary>
/// <remarks>
/// Tras una pausa (reserva de otra funcion o transmision desactivada) se emite UNA sola baliza al reanudar, no las atrasadas.
/// </remarks>
public sealed class ServicioBaliza
{
    private readonly Func<ConfiguracionPacket> _configuracion;
    private readonly IProveedorEstacionPacket _estacion;
    private readonly IEmisorAprs _emisor;
    private readonly IControladorTransmision _controlador;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioBaliza>? _logger;
    private DateTime? _ultimaEmisionUtc;

    /// <summary>Crea el servicio.</summary>
    /// <param name="configuracion">Configuracion vigente.</param>
    /// <param name="estacion">Datos de la estacion (posicion).</param>
    /// <param name="emisor">Emisor por radio.</param>
    /// <param name="controlador">Controlador de transmision (para pausarse).</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    /// <param name="logger">Registro opcional.</param>
    public ServicioBaliza(
        Func<ConfiguracionPacket> configuracion,
        IProveedorEstacionPacket estacion,
        IEmisorAprs emisor,
        IControladorTransmision controlador,
        TimeProvider? reloj = null,
        ILogger<ServicioBaliza>? logger = null)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _estacion = estacion ?? throw new ArgumentNullException(nameof(estacion));
        _emisor = emisor ?? throw new ArgumentNullException(nameof(emisor));
        _controlador = controlador ?? throw new ArgumentNullException(nameof(controlador));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
    }

    /// <summary>Ultima baliza emitida (UTC), si hubo.</summary>
    public DateTime? UltimaEmisionUtc => _ultimaEmisionUtc;

    /// <summary>Resultado de la ultima transmision denegada de una baliza (para explicarla al usuario), si hubo.</summary>
    public ResultadoTransmision? UltimaDenegacion { get; private set; }

    /// <summary>
    /// Intervalo efectivo: el configurado, pero nunca menor que el minimo configurado.
    /// </summary>
    /// <param name="baliza">Ajustes de la baliza.</param>
    /// <param name="seAplicoMinimo">True si el intervalo configurado era menor que el minimo y se aplico el minimo (hay que avisar).</param>
    /// <returns>Intervalo efectivo.</returns>
    public static TimeSpan IntervaloEfectivo(ConfiguracionBaliza baliza, out bool seAplicoMinimo)
    {
        ArgumentNullException.ThrowIfNull(baliza);
        int minimo = Math.Max(ConfiguracionBaliza.SueloIntervaloMinimoMinutos, baliza.IntervaloMinimoMinutos);
        seAplicoMinimo = baliza.IntervaloMinutos < minimo;
        return TimeSpan.FromMinutes(Math.Max(minimo, baliza.IntervaloMinutos));
    }

    /// <summary>Instante en que tocaria la proxima baliza (null si nunca se emitio: toca ya).</summary>
    /// <returns>Instante UTC o null.</returns>
    public DateTime? ProximaUtc()
    {
        if (_ultimaEmisionUtc is null)
        {
            return null;
        }

        return _ultimaEmisionUtc + IntervaloEfectivo(_configuracion().Baliza, out _);
    }

    /// <summary>Construye el campo de informacion de la baliza actual (con ambiguedad y comprimida segun la configuracion).</summary>
    /// <returns>Campo de informacion, o null si no hay posicion.</returns>
    public string? ConstruirInformacion()
    {
        ConfiguracionBaliza b = _configuracion().Baliza;
        double? lat = b.Latitud ?? _estacion.Latitud;
        double? lon = b.Longitud ?? _estacion.Longitud;
        if (lat is null || lon is null || lat is < -90 or > 90 || lon is < -180 or > 180)
        {
            return null;
        }

        return ConstructorPaquetesAprs.Posicion(new Coordenadas(lat.Value, lon.Value), b.Simbolo, b.Tabla, b.Comentario, b.Ambiguedad, b.Comprimida);
    }

    /// <summary>
    /// Evalua si toca emitir la baliza y la emite. Lo llama una tarea de fondo cada pocos segundos.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Que paso.</returns>
    public async Task<ResultadoBaliza> TickAsync(CancellationToken ct = default)
    {
        ConfiguracionBaliza b = _configuracion().Baliza;
        if (!b.Activa)
        {
            return ResultadoBaliza.NoActiva;
        }

        return await IntentarAsync(forzada: false, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Emite una baliza ahora a peticion del usuario. Respeta el intervalo minimo: no se emite si la ultima fue hace menos que el minimo.
    /// </summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Que paso.</returns>
    public Task<ResultadoBaliza> EmitirAhoraAsync(CancellationToken ct = default)
    {
        return IntentarAsync(forzada: true, ct);
    }

    private async Task<ResultadoBaliza> IntentarAsync(bool forzada, CancellationToken ct)
    {
        ConfiguracionBaliza b = _configuracion().Baliza;
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        TimeSpan intervalo = IntervaloEfectivo(b, out _);
        TimeSpan minimo = TimeSpan.FromMinutes(Math.Max(ConfiguracionBaliza.SueloIntervaloMinimoMinutos, b.IntervaloMinimoMinutos));

        if (_ultimaEmisionUtc is { } ultima)
        {
            TimeSpan exigido = forzada ? minimo : intervalo;
            if (ahora - ultima < exigido)
            {
                return ResultadoBaliza.AunNoToca;
            }
        }

        if (!_controlador.Comprobar(OrigenTransmision.Baliza).Transmitida)
        {
            return ResultadoBaliza.Pausada;
        }

        string? informacion = ConstruirInformacion();
        if (informacion is null)
        {
            return ResultadoBaliza.SinPosicion;
        }

        ResultadoTransmision resultado = await _emisor.EnviarAsync(informacion, OrigenTransmision.Baliza, "baliza periodica", destino: b.Destino, ruta: b.Ruta, ssid: b.Ssid, ct: ct).ConfigureAwait(false);
        if (!resultado.Transmitida)
        {
            _logger?.LogInformation("Baliza no emitida: {Motivo}", resultado.Motivo);
            UltimaDenegacion = resultado;
            return ResultadoBaliza.Denegada;
        }

        UltimaDenegacion = null;
        _ultimaEmisionUtc = ahora;
        return ResultadoBaliza.Emitida;
    }
}

/// <summary>Decision del digipeater sobre una trama oida.</summary>
/// <param name="Retransmitir">True si hay que retransmitirla.</param>
/// <param name="Motivo">Codigo del motivo (<c>retransmitir</c>, <c>desactivado</c>, <c>propia</c>, <c>ya_repetida_por_mi</c>, <c>ruta_completa</c>, <c>sin_alias</c>, <c>duplicada</c>, <c>ruta_abusiva</c>, <c>limite_por_minuto</c>, <c>no_ui</c>, <c>ruta_larga</c>).</param>
/// <param name="Trama">Trama nueva a retransmitir (null si no se retransmite).</param>
public sealed record DecisionDigipeater(bool Retransmitir, string Motivo, TramaAx25? Trama);

/// <summary>
/// Digipeater opcional (desactivado por defecto): retransmite tramas ajenas segun las reglas de ruta de APRS (estilo WIDEn-N), una sola vez,
/// evitando bucles y repeticiones. NO es una funcion para activar sin saber lo que se hace: ver los limites legales anotados en PENDIENTES.md.
/// </summary>
/// <remarks>
/// Reglas: solo tramas UI; nunca una trama propia; nunca una que ya incluya el indicativo propio como repetidor usado; no repite una trama ya
/// retransmitida en los ultimos 30 s (ventana configurable); respeta el limite por minuto; el primer salto sin usar debe ser el indicativo propio o
/// un alias configurado con N mayor que 0 (si N es 1 se sustituye por el indicativo propio marcado como usado; si es mayor, se inserta el propio marcado y se decrementa N).
/// </remarks>
public sealed class ServicioDigipeater
{
    private readonly Func<ConfiguracionPacket> _configuracion;
    private readonly IProveedorEstacionPacket _estacion;
    private readonly IControladorTransmision _controlador;
    private readonly TimeProvider _reloj;
    private readonly Dictionary<string, DateTime> _vistas = new();
    private readonly LimitadorPorVentana _limite;
    private readonly object _cerrojo = new();
    private long _retransmitidas;
    private long _ignoradas;

    /// <summary>Crea el servicio.</summary>
    /// <param name="configuracion">Configuracion vigente.</param>
    /// <param name="estacion">Datos de la estacion.</param>
    /// <param name="controlador">Controlador de transmision.</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    public ServicioDigipeater(Func<ConfiguracionPacket> configuracion, IProveedorEstacionPacket estacion, IControladorTransmision controlador, TimeProvider? reloj = null)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _estacion = estacion ?? throw new ArgumentNullException(nameof(estacion));
        _controlador = controlador ?? throw new ArgumentNullException(nameof(controlador));
        _reloj = reloj ?? TimeProvider.System;
        _limite = new LimitadorPorVentana(TimeSpan.FromMinutes(1), _reloj);
    }

    /// <summary>Tramas retransmitidas desde que arranco.</summary>
    public long Retransmitidas => Interlocked.Read(ref _retransmitidas);

    /// <summary>Tramas oidas y no retransmitidas.</summary>
    public long Ignoradas => Interlocked.Read(ref _ignoradas);

    /// <summary>
    /// Decide que hacer con una trama oida (sin transmitir). Si decide retransmitir, anota la trama como vista.
    /// </summary>
    /// <param name="trama">Trama oida.</param>
    /// <returns>Decision.</returns>
    public DecisionDigipeater Decidir(TramaAx25 trama)
    {
        ArgumentNullException.ThrowIfNull(trama);
        ConfiguracionPacket config = _configuracion();
        ConfiguracionDigipeater d = config.Digipeater;

        if (!d.Activo)
        {
            return Ignorar("desactivado");
        }

        if (!trama.EsUi || trama.Pid != TramaAx25.PidSinCapa3)
        {
            return Ignorar("no_ui");
        }

        DireccionAx25? propio = Propio(config);
        if (propio is null)
        {
            return Ignorar("desactivado");
        }

        if (trama.Origen.TextoSinMarca == propio.TextoSinMarca)
        {
            return Ignorar("propia");
        }

        if (trama.Repetidores.Any(r => r.Repetido && r.TextoSinMarca == propio.TextoSinMarca))
        {
            return Ignorar("ya_repetida_por_mi");
        }

        int indice = -1;
        for (int i = 0; i < trama.Repetidores.Count; i++)
        {
            if (!trama.Repetidores[i].Repetido)
            {
                indice = i;
                break;
            }
        }

        if (indice < 0)
        {
            return Ignorar("ruta_completa");
        }

        DireccionAx25 salto = trama.Repetidores[indice];
        List<DireccionAx25> nueva = trama.Repetidores.ToList();
        DireccionAx25 propioUsado = propio with { Repetido = true };

        if (salto.TextoSinMarca == propio.TextoSinMarca)
        {
            nueva[indice] = propioUsado;
        }
        else if (salto.Ssid > 0 && d.Alias.Any(a => string.Equals(a, salto.Indicativo, StringComparison.OrdinalIgnoreCase)))
        {
            if (salto.Ssid > d.MaximoSaltosAceptados)
            {
                return Ignorar("ruta_abusiva");
            }

            if (salto.Ssid == 1)
            {
                nueva[indice] = propioUsado;
            }
            else
            {
                nueva[indice] = salto with { Ssid = salto.Ssid - 1 };
                nueva.Insert(indice, propioUsado);
            }
        }
        else
        {
            return Ignorar("sin_alias");
        }

        if (nueva.Count > TramaAx25.MaximoRepetidores)
        {
            return Ignorar("ruta_larga");
        }

        string clave = ClaveDeduplicacion(trama);
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        lock (_cerrojo)
        {
            Purgar(ahora, TimeSpan.FromSeconds(Math.Max(1, d.VentanaDeduplicacionSegundos)));
            if (_vistas.ContainsKey(clave))
            {
                return Ignorar("duplicada");
            }

            if (!_limite.TryContar(d.MaximoPorMinuto))
            {
                return Ignorar("limite_por_minuto");
            }

            _vistas[clave] = ahora;
        }

        return new DecisionDigipeater(true, "retransmitir", trama with { Repetidores = nueva.AsReadOnly() });
    }

    /// <summary>
    /// Procesa una trama oida: decide y, si procede, la retransmite por el controlador de transmision (que la denegara si la transmision esta desactivada o reservada).
    /// </summary>
    /// <param name="ax25">Trama AX.25 cruda oida.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>La decision, con el motivo.</returns>
    public async Task<DecisionDigipeater> ProcesarAsync(byte[] ax25, CancellationToken ct = default)
    {
        TramaAx25? trama = ConversorAx25.Decodificar(ax25);
        if (trama is null)
        {
            return Ignorar("no_ui");
        }

        if (!_controlador.Comprobar(OrigenTransmision.Digipeater).Transmitida)
        {
            return Ignorar("desactivado");
        }

        DecisionDigipeater decision = Decidir(trama);
        if (!decision.Retransmitir || decision.Trama is null)
        {
            return decision;
        }

        byte[] bytes = ConversorAx25.Codificar(decision.Trama);
        ResultadoTransmision resultado = await _controlador.TransmitirAsync(
            new SolicitudTransmision(bytes, OrigenTransmision.Digipeater, ConversorAx25.ATexto(decision.Trama), "digipeater de " + trama.Origen.TextoSinMarca), null, ct).ConfigureAwait(false);
        if (!resultado.Transmitida)
        {
            return Ignorar("denegada_" + resultado.Motivo);
        }

        Interlocked.Increment(ref _retransmitidas);
        return decision;
    }

    private DecisionDigipeater Ignorar(string motivo)
    {
        Interlocked.Increment(ref _ignoradas);
        return new DecisionDigipeater(false, motivo, null);
    }

    private DireccionAx25? Propio(ConfiguracionPacket config)
    {
        string basico = (_estacion.Indicativo ?? string.Empty).Trim().ToUpperInvariant();
        int guion = basico.IndexOf('-');
        if (guion >= 0)
        {
            basico = basico[..guion];
        }

        return DireccionAx25.TryParse(basico, out DireccionAx25? d) ? d with { Ssid = config.Baliza.Ssid } : null;
    }

    private static string ClaveDeduplicacion(TramaAx25 trama)
    {
        // La clave no incluye la ruta: la misma informacion de la misma estacion llegando por rutas distintas cuenta como duplicada.
        byte[] datos = Encoding.Latin1.GetBytes(trama.Origen.TextoSinMarca + ">" + trama.Destino.TextoSinMarca + ":");
        byte[] todo = datos.Concat(trama.Informacion).ToArray();
        return Convert.ToHexString(SHA256.HashData(todo));
    }

    private void Purgar(DateTime ahora, TimeSpan ventana)
    {
        foreach (string clave in _vistas.Where(p => ahora - p.Value > ventana).Select(p => p.Key).ToList())
        {
            _vistas.Remove(clave);
        }
    }
}

/// <summary>Decision del iGate sobre un paquete.</summary>
/// <param name="Pasar">True si hay que pasarlo.</param>
/// <param name="Motivo">Codigo (<c>pasar</c>, <c>desactivado</c>, <c>no_pasable</c>, <c>terceros</c>, <c>limite_por_minuto</c>, <c>no_local</c>, <c>origen_local</c>, <c>no_mensaje</c>, <c>sin_internet</c>, <c>propia</c>).</param>
/// <param name="Linea">Linea para APRS-IS (radio a Internet) o informacion de terceros para radio (Internet a radio).</param>
public sealed record DecisionIgate(bool Pasar, string Motivo, string? Linea);

/// <summary>
/// iGate opcional entre radio e Internet (desactivado por defecto). Radio a Internet: pasa las tramas pasables marcadas como pasadas por
/// esta estacion (<c>qAR</c>). Internet a radio: SOLO mensajes dirigidos a estaciones oidas por radio en los ultimos 30 minutos.
/// </summary>
/// <remarks>
/// No son pasables las tramas con <c>TCPIP</c>, <c>TCPXX</c>, <c>NOGATE</c> o <c>RFONLY</c> en la ruta, las de terceros (informacion que empieza por <c>}</c>) ni las propias.
/// El codigo de acceso de APRS-IS vive en el almacen cifrado: este servicio nunca lo ve ni lo registra.
/// </remarks>
public sealed class ServicioIgate
{
    private static readonly string[] _marcasNoPasables = { "TCPIP", "TCPXX", "NOGATE", "RFONLY" };

    private readonly Func<ConfiguracionPacket> _configuracion;
    private readonly IProveedorEstacionPacket _estacion;
    private readonly ConcentradorAprs _concentrador;
    private readonly IEmisorAprs _emisor;
    private readonly IControladorTransmision _controlador;
    private readonly TimeProvider _reloj;
    private readonly LimitadorPorVentana _limiteARed;
    private readonly LimitadorPorVentana _limiteARadio;
    private long _pasadasARed;
    private long _pasadasARadio;

    /// <summary>Crea el servicio.</summary>
    /// <param name="configuracion">Configuracion vigente.</param>
    /// <param name="estacion">Datos de la estacion.</param>
    /// <param name="concentrador">Concentrador (para saber que estaciones se oyen localmente).</param>
    /// <param name="emisor">Emisor por radio.</param>
    /// <param name="controlador">Controlador de transmision.</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    public ServicioIgate(
        Func<ConfiguracionPacket> configuracion,
        IProveedorEstacionPacket estacion,
        ConcentradorAprs concentrador,
        IEmisorAprs emisor,
        IControladorTransmision controlador,
        TimeProvider? reloj = null)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _estacion = estacion ?? throw new ArgumentNullException(nameof(estacion));
        _concentrador = concentrador ?? throw new ArgumentNullException(nameof(concentrador));
        _emisor = emisor ?? throw new ArgumentNullException(nameof(emisor));
        _controlador = controlador ?? throw new ArgumentNullException(nameof(controlador));
        _reloj = reloj ?? TimeProvider.System;
        _limiteARed = new LimitadorPorVentana(TimeSpan.FromMinutes(1), _reloj);
        _limiteARadio = new LimitadorPorVentana(TimeSpan.FromMinutes(1), _reloj);
    }

    /// <summary>Paquetes pasados de radio a Internet.</summary>
    public long PasadasARed => Interlocked.Read(ref _pasadasARed);

    /// <summary>Mensajes pasados de Internet a radio.</summary>
    public long PasadasARadio => Interlocked.Read(ref _pasadasARadio);

    /// <summary>Indicativo del iGate (con su variante), o null si falta el indicativo propio.</summary>
    /// <returns>Texto <c>EA4ABC-10</c>.</returns>
    public string? IndicativoIgate()
    {
        string basico = (_estacion.Indicativo ?? string.Empty).Trim().ToUpperInvariant();
        int guion = basico.IndexOf('-');
        if (guion >= 0)
        {
            basico = basico[..guion];
        }

        return DireccionAx25.TryParse(basico, out DireccionAx25? d) ? (d with { Ssid = _configuracion().Igate.Ssid }).TextoSinMarca : null;
    }

    /// <summary>
    /// Decide si una trama oida por radio se pasa a Internet y construye la linea de APRS-IS.
    /// </summary>
    /// <param name="trama">Trama oida por radio.</param>
    /// <returns>Decision con la linea a enviar.</returns>
    public DecisionIgate DecidirRadioAInternet(TramaAx25 trama)
    {
        ArgumentNullException.ThrowIfNull(trama);
        ConfiguracionIgate g = _configuracion().Igate;
        string? igate = IndicativoIgate();
        if (!g.Activo || igate is null)
        {
            return new DecisionIgate(false, "desactivado", null);
        }

        if (!trama.EsUi)
        {
            return new DecisionIgate(false, "no_pasable", null);
        }

        if (trama.Origen.TextoSinMarca == igate || trama.Origen.Indicativo == igate.Split('-')[0] && trama.Origen.Ssid == g.Ssid)
        {
            return new DecisionIgate(false, "propia", null);
        }

        foreach (DireccionAx25 r in trama.Repetidores)
        {
            if (_marcasNoPasables.Any(m => string.Equals(m, r.Indicativo, StringComparison.OrdinalIgnoreCase)))
            {
                return new DecisionIgate(false, "no_pasable", null);
            }
        }

        if (_marcasNoPasables.Any(m => string.Equals(m, trama.Destino.Indicativo, StringComparison.OrdinalIgnoreCase)))
        {
            return new DecisionIgate(false, "no_pasable", null);
        }

        string informacion = Encoding.Latin1.GetString(trama.Informacion);
        if (informacion.StartsWith('}'))
        {
            return new DecisionIgate(false, "terceros", null);
        }

        if (!_limiteARed.TryContar(g.MaximoPorMinuto))
        {
            return new DecisionIgate(false, "limite_por_minuto", null);
        }

        // Se conserva la ruta hasta el ultimo repetidor usado (con su *); los saltos sin usar se descartan, y se anade qAR con el iGate.
        int ultimoUsado = -1;
        for (int i = 0; i < trama.Repetidores.Count; i++)
        {
            if (trama.Repetidores[i].Repetido)
            {
                ultimoUsado = i;
            }
        }

        StringBuilder linea = new();
        linea.Append(trama.Origen.TextoSinMarca).Append('>').Append(trama.Destino.TextoSinMarca);
        for (int i = 0; i <= ultimoUsado; i++)
        {
            linea.Append(',').Append(trama.Repetidores[i].TextoSinMarca);
            if (i == ultimoUsado)
            {
                linea.Append('*');
            }
        }

        linea.Append(",qAR,").Append(igate).Append(':').Append(informacion);
        return new DecisionIgate(true, "pasar", linea.ToString());
    }

    /// <summary>
    /// Decide si un paquete de Internet se pasa a radio: solo mensajes para estaciones oidas por radio en la ventana.
    /// </summary>
    /// <param name="paquete">Paquete de Internet.</param>
    /// <param name="mensaje">Mensaje interpretado (null si el paquete no es un mensaje).</param>
    /// <returns>Decision con la informacion de terceros para radio.</returns>
    public DecisionIgate DecidirInternetARadio(PaqueteAprs paquete, MensajeAprsInterpretado? mensaje)
    {
        ArgumentNullException.ThrowIfNull(paquete);
        ConfiguracionIgate g = _configuracion().Igate;
        string? igate = IndicativoIgate();
        if (!g.Activo || !g.InternetARadio || igate is null)
        {
            return new DecisionIgate(false, "desactivado", null);
        }

        if (mensaje is null || mensaje.Tipo == TipoMensajeAprs.Boletin)
        {
            return new DecisionIgate(false, "no_mensaje", null);
        }

        TimeSpan ventana = TimeSpan.FromMinutes(Math.Max(1, g.VentanaEstacionLocalMinutos));
        string origen = paquete.Ssid is null or 0 ? paquete.Origen.Valor : paquete.Origen.Valor + "-" + paquete.Ssid.Value;
        if (!_concentrador.OidaPorRadioRecientemente(mensaje.Destinatario.Texto, ventana))
        {
            return new DecisionIgate(false, "no_local", null);
        }

        if (_concentrador.OidaPorRadioRecientemente(origen, ventana))
        {
            // El remitente tambien se oye por radio: el destinatario ya lo habra oido directamente.
            return new DecisionIgate(false, "origen_local", null);
        }

        if (!_limiteARadio.TryContar(g.MaximoPorMinuto))
        {
            return new DecisionIgate(false, "limite_por_minuto", null);
        }

        string terceros = "}" + origen + ">" + paquete.Destino + ",TCPIP," + igate + "*:" + paquete.Contenido;
        return new DecisionIgate(true, "pasar", terceros);
    }

    /// <summary>
    /// Pasa a radio (si procede) un mensaje recibido de Internet: la transmision va por el controlador, que respeta la activacion y la reserva.
    /// </summary>
    /// <param name="paquete">Paquete de Internet.</param>
    /// <param name="mensaje">Mensaje interpretado.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Decision.</returns>
    public async Task<DecisionIgate> ProcesarInternetARadioAsync(PaqueteAprs paquete, MensajeAprsInterpretado? mensaje, CancellationToken ct = default)
    {
        if (!_controlador.Comprobar(OrigenTransmision.Igate).Transmitida)
        {
            return new DecisionIgate(false, "desactivado", null);
        }

        DecisionIgate decision = DecidirInternetARadio(paquete, mensaje);
        if (!decision.Pasar || decision.Linea is null)
        {
            return decision;
        }

        ConfiguracionIgate g = _configuracion().Igate;
        ResultadoTransmision resultado = await _emisor.EnviarAsync(decision.Linea, OrigenTransmision.Igate, "iGate de Internet a radio para " + mensaje?.Destinatario.Texto, ruta: string.Empty, ssid: g.Ssid, ct: ct).ConfigureAwait(false);
        if (!resultado.Transmitida)
        {
            return new DecisionIgate(false, "denegada_" + resultado.Motivo, null);
        }

        Interlocked.Increment(ref _pasadasARadio);
        return decision;
    }

    /// <summary>Anota que se paso un paquete a Internet (para los contadores).</summary>
    public void AnotarPasadaARed()
    {
        Interlocked.Increment(ref _pasadasARed);
    }
}
