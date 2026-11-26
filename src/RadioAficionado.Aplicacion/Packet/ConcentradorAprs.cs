using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Aplicacion.Packet;

/// <summary>Filtro de la lista de estaciones por la via por la que se oyeron.</summary>
public enum FiltroFuenteAprs
{
    /// <summary>Todas.</summary>
    Todas = 0,

    /// <summary>Solo las oidas por radio (se ocultan las que solo llegaron por Internet).</summary>
    SoloRadio = 1,

    /// <summary>Solo las de Internet.</summary>
    SoloInternet = 2
}

/// <summary>Estacion APRS unificada: una sola entrada por estacion con las dos fuentes.</summary>
public sealed class EstacionAprs
{
    /// <summary>Identificador con variante (<c>EA4ABC-9</c>).</summary>
    public string Identificador { get; init; } = string.Empty;

    /// <summary>Posicion, si se conoce y es valida.</summary>
    public Coordenadas? Posicion { get; set; }

    /// <summary>True si la estacion mando una posicion fuera de rango o mal formada (se muestra sin colocarla en el mapa).</summary>
    public bool PosicionInvalida { get; set; }

    /// <summary>Simbolo APRS.</summary>
    public char? Simbolo { get; set; }

    /// <summary>Tabla de simbolos.</summary>
    public char? Tabla { get; set; }

    /// <summary>Velocidad en nudos.</summary>
    public double? VelocidadNudos { get; set; }

    /// <summary>Rumbo en grados.</summary>
    public double? Rumbo { get; set; }

    /// <summary>Altitud en metros.</summary>
    public double? AltitudMetros { get; set; }

    /// <summary>Comentario.</summary>
    public string? Comentario { get; set; }

    /// <summary>Texto de estado.</summary>
    public string? Estado { get; set; }

    /// <summary>Ultima meteorologia.</summary>
    public MeteorologiaAprs? Meteorologia { get; set; }

    /// <summary>Ultima telemetria.</summary>
    public TelemetriaAprs? Telemetria { get; set; }

    /// <summary>True si se oyo por radio alguna vez.</summary>
    public bool PorRadio { get; set; }

    /// <summary>True si llego por Internet alguna vez.</summary>
    public bool PorInternet { get; set; }

    /// <summary>Ultima vez que se oyo por radio (UTC).</summary>
    public DateTime? UltimaRadioUtc { get; set; }

    /// <summary>Ultima vez que llego por Internet (UTC).</summary>
    public DateTime? UltimaInternetUtc { get; set; }

    /// <summary>Ultimo paquete en texto crudo (nunca se pierde un formato desconocido).</summary>
    public string UltimoContenido { get; set; } = string.Empty;

    /// <summary>Ultima ruta de repetidores conocida.</summary>
    public string UltimaRuta { get; set; } = string.Empty;

    /// <summary>Paquetes recibidos por radio.</summary>
    public int PaquetesRadio { get; set; }

    /// <summary>Paquetes recibidos por Internet.</summary>
    public int PaquetesInternet { get; set; }

    /// <summary>True si la ultima posicion vino en formato Mic-E.</summary>
    public bool MicE { get; set; }

    /// <summary>Ultima vez que se supo algo de la estacion por cualquier via (UTC).</summary>
    public DateTime UltimaVezUtc => new[] { UltimaRadioUtc ?? DateTime.MinValue, UltimaInternetUtc ?? DateTime.MinValue }.Max();
}

/// <summary>Objeto o elemento de APRS visto en el aire, con la estacion que lo emite.</summary>
/// <param name="Nombre">Nombre del objeto.</param>
/// <param name="Emisor">Estacion que lo emite.</param>
/// <param name="Coordenadas">Posicion.</param>
/// <param name="Vivo">True si esta activo.</param>
/// <param name="Comentario">Comentario.</param>
/// <param name="UltimaVezUtc">Ultima vez que se oyo.</param>
/// <param name="PorRadio">True si se oyo por radio.</param>
public sealed record ObjetoVisto(string Nombre, string Emisor, Coordenadas Coordenadas, bool Vivo, string? Comentario, DateTime UltimaVezUtc, bool PorRadio);

/// <summary>Resultado de procesar un paquete en el concentrador.</summary>
/// <param name="Estacion">Estacion actualizada.</param>
/// <param name="Interpretacion">Interpretacion del paquete.</param>
/// <param name="EraNueva">True si la estacion no estaba en la lista.</param>
public sealed record ResultadoConcentrador(EstacionAprs Estacion, InterpretacionAprs Interpretacion, bool EraNueva);

/// <summary>
/// Concentrador de APRS: une las estaciones oidas por radio y por Internet en una sola lista, sin duplicarlas y marcando las fuentes; guarda
/// objetos, aplica caducidad y tope de memoria y responde a "estacion oida por radio en los ultimos N minutos" (para el iGate).
/// </summary>
public sealed class ConcentradorAprs
{
    private readonly IInterpretePaqueteAprs _interprete;
    private readonly Func<ConfiguracionPacket> _configuracion;
    private readonly TimeProvider _reloj;
    private readonly Dictionary<string, EstacionAprs> _estaciones = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ObjetoVisto> _objetos = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _cerrojo = new();

    /// <summary>Crea el concentrador.</summary>
    /// <param name="interprete">Interprete de paquetes.</param>
    /// <param name="configuracion">Configuracion vigente (caducidad y tope).</param>
    /// <param name="reloj">Reloj (null: el del sistema).</param>
    public ConcentradorAprs(IInterpretePaqueteAprs interprete, Func<ConfiguracionPacket> configuracion, TimeProvider? reloj = null)
    {
        _interprete = interprete ?? throw new ArgumentNullException(nameof(interprete));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Se dispara cuando una estacion se crea o actualiza.</summary>
    public event Action<EstacionAprs>? EstacionActualizada;

    /// <summary>Numero de estaciones en la lista.</summary>
    public int Cantidad
    {
        get
        {
            lock (_cerrojo)
            {
                return _estaciones.Count;
            }
        }
    }

    /// <summary>
    /// Procesa un paquete de cualquier fuente: interpreta su contenido y actualiza una unica entrada por estacion.
    /// </summary>
    /// <param name="paquete">Paquete recibido.</param>
    /// <returns>Resultado con la estacion y la interpretacion.</returns>
    public ResultadoConcentrador Procesar(PaqueteAprs paquete)
    {
        ArgumentNullException.ThrowIfNull(paquete);
        InterpretacionAprs interpretacion = _interprete.Interpretar(paquete);
        string id = paquete.Ssid is null or 0 ? paquete.Origen.Valor : paquete.Origen.Valor + "-" + paquete.Ssid.Value;
        DateTime ahora = _reloj.GetUtcNow().UtcDateTime;
        EstacionAprs estacion;
        bool nueva;

        lock (_cerrojo)
        {
            nueva = !_estaciones.TryGetValue(id, out EstacionAprs? existente);
            estacion = existente ?? new EstacionAprs { Identificador = id };
            _estaciones[id] = estacion;

            if (paquete.Fuente == FuentePaquete.Radio)
            {
                estacion.PorRadio = true;
                estacion.UltimaRadioUtc = ahora;
                estacion.PaquetesRadio++;
            }
            else
            {
                estacion.PorInternet = true;
                estacion.UltimaInternetUtc = ahora;
                estacion.PaquetesInternet++;
            }

            estacion.UltimoContenido = paquete.Contenido;
            estacion.UltimaRuta = string.Join(',', paquete.Ruta);

            if (interpretacion.Posicion is { } posicion)
            {
                estacion.Posicion = posicion.Coordenadas;
                estacion.PosicionInvalida = false;
                estacion.Simbolo = posicion.Simbolo;
                estacion.Tabla = posicion.Tabla;
                estacion.VelocidadNudos = posicion.Velocidad;
                estacion.Rumbo = posicion.Rumbo;
                estacion.AltitudMetros = posicion.Altitud;
                estacion.MicE = interpretacion.EsMicE;
                if (!string.IsNullOrWhiteSpace(posicion.Comentario))
                {
                    estacion.Comentario = posicion.Comentario;
                }
            }
            else if (interpretacion.PosicionInvalida)
            {
                estacion.PosicionInvalida = true;
            }

            if (interpretacion.Meteorologia is { } meteo)
            {
                estacion.Meteorologia = meteo;
                if (meteo.Coordenadas is { } c && estacion.Posicion is null)
                {
                    estacion.Posicion = c;
                }
            }

            if (interpretacion.Estado is { } estado)
            {
                estacion.Estado = estado.Texto;
            }

            if (interpretacion.Telemetria is { } telemetria)
            {
                estacion.Telemetria = telemetria;
            }

            if (interpretacion.Objeto is { } objeto)
            {
                _objetos[objeto.Nombre] = new ObjetoVisto(objeto.Nombre, id, objeto.Coordenadas, objeto.Vivo, objeto.Comentario, ahora, paquete.Fuente == FuentePaquete.Radio);
            }

            Recortar(ahora);
        }

        try
        {
            EstacionActualizada?.Invoke(estacion);
        }
        catch (Exception)
        {
            // Un suscriptor defectuoso no debe parar la recepcion.
        }

        return new ResultadoConcentrador(estacion, interpretacion, nueva);
    }

    /// <summary>Lista las estaciones segun el filtro, de la mas reciente a la mas antigua, descartando las caducadas.</summary>
    /// <param name="filtro">Filtro por fuente.</param>
    /// <returns>Estaciones.</returns>
    public IReadOnlyList<EstacionAprs> Estaciones(FiltroFuenteAprs filtro = FiltroFuenteAprs.Todas)
    {
        lock (_cerrojo)
        {
            Recortar(_reloj.GetUtcNow().UtcDateTime);
            return _estaciones.Values
                .Where(e => filtro switch
                {
                    FiltroFuenteAprs.SoloRadio => e.PorRadio,
                    FiltroFuenteAprs.SoloInternet => e.PorInternet,
                    _ => true
                })
                .OrderByDescending(e => e.UltimaVezUtc)
                .ToList()
                .AsReadOnly();
        }
    }

    /// <summary>Busca una estacion.</summary>
    /// <param name="identificador">Identificador (<c>EA4ABC-9</c>).</param>
    /// <returns>La estacion, o null.</returns>
    public EstacionAprs? Buscar(string identificador)
    {
        lock (_cerrojo)
        {
            return _estaciones.TryGetValue(identificador, out EstacionAprs? e) ? e : null;
        }
    }

    /// <summary>Objetos y elementos vistos, del mas reciente al mas antiguo.</summary>
    /// <returns>Objetos.</returns>
    public IReadOnlyList<ObjetoVisto> Objetos()
    {
        lock (_cerrojo)
        {
            return _objetos.Values.OrderByDescending(o => o.UltimaVezUtc).ToList().AsReadOnly();
        }
    }

    /// <summary>
    /// Indica si una estacion se oyo POR RADIO en los ultimos minutos (la regla del iGate para pasar mensajes de Internet a radio).
    /// </summary>
    /// <param name="identificador">Identificador con variante.</param>
    /// <param name="ventana">Ventana de tiempo.</param>
    /// <returns>True si se oyo por radio dentro de la ventana.</returns>
    public bool OidaPorRadioRecientemente(string identificador, TimeSpan ventana)
    {
        lock (_cerrojo)
        {
            return _estaciones.TryGetValue(identificador, out EstacionAprs? e)
                && e.UltimaRadioUtc is { } vez
                && _reloj.GetUtcNow().UtcDateTime - vez <= ventana;
        }
    }

    /// <summary>Vacia la lista (accion del usuario).</summary>
    public void Limpiar()
    {
        lock (_cerrojo)
        {
            _estaciones.Clear();
            _objetos.Clear();
        }
    }

    private void Recortar(DateTime ahora)
    {
        ConfiguracionPacket config = _configuracion();
        DateTime limite = ahora - TimeSpan.FromMinutes(Math.Max(1, config.CaducidadEstacionMinutos));
        foreach (string clave in _estaciones.Where(par => par.Value.UltimaVezUtc < limite).Select(par => par.Key).ToList())
        {
            _estaciones.Remove(clave);
        }

        foreach (string clave in _objetos.Where(par => par.Value.UltimaVezUtc < limite).Select(par => par.Key).ToList())
        {
            _objetos.Remove(clave);
        }

        int exceso = _estaciones.Count - Math.Max(10, config.MaximoEstaciones);
        if (exceso > 0)
        {
            foreach (string clave in _estaciones.OrderBy(par => par.Value.UltimaVezUtc).Take(exceso).Select(par => par.Key).ToList())
            {
                _estaciones.Remove(clave);
            }
        }
    }
}
