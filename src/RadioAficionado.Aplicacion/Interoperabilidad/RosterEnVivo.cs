using RadioAficionado.Dominio.Configuracion;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Interoperabilidad;

/// <summary>Datos de una decodificacion llegada por UDP que permiten responderle al cliente que la origino.</summary>
/// <param name="IdCliente">Id de la aplicacion cliente (WSJT-X, JTDX, MSHV).</param>
/// <param name="Remoto">Direccion remota "ip:puerto" del cliente.</param>
/// <param name="TimeMs">Hora de la decodificacion (ms desde medianoche UTC).</param>
/// <param name="Snr">Relacion senal ruido.</param>
/// <param name="DeltaTime">Delta de tiempo.</param>
/// <param name="DeltaFrequency">Delta de frecuencia.</param>
/// <param name="ModoChar">Modo tal como lo envia el cliente.</param>
/// <param name="Mensaje">Mensaje tal como lo envia el cliente.</param>
public sealed record OrigenUdpDecodificacion(
    string IdCliente,
    string Remoto,
    uint TimeMs,
    int Snr,
    double DeltaTime,
    uint DeltaFrequency,
    string ModoChar,
    string Mensaje);

/// <summary>Una decodificacion de entrada al roster, venga de la decodificacion propia o del UDP de otra aplicacion.</summary>
/// <param name="Indicativo">Indicativo de la estacion que transmite.</param>
/// <param name="Destinatario">Indicativo al que va dirigido, si procede.</param>
/// <param name="Hora">Hora de la decodificacion.</param>
/// <param name="Mensaje">Texto del mensaje.</param>
/// <param name="Cuadricula">Cuadricula si el mensaje la lleva.</param>
/// <param name="Snr">Relacion senal ruido en dB.</param>
/// <param name="DeltaTiempo">Delta de tiempo.</param>
/// <param name="FrecuenciaAudioHz">Frecuencia de audio.</param>
/// <param name="Banda">Banda de la decodificacion si se conoce.</param>
/// <param name="Modo">Modo de la decodificacion si se conoce.</param>
/// <param name="Origen">Origen: "local" o el id del cliente UDP.</param>
/// <param name="Cq">Analisis de llamada CQ.</param>
/// <param name="Udp">Datos para responder por UDP, si vino por UDP.</param>
public sealed record DecodificacionRoster(
    string Indicativo,
    string? Destinatario,
    DateTimeOffset Hora,
    string Mensaje,
    string? Cuadricula,
    int Snr,
    double DeltaTiempo,
    int FrecuenciaAudioHz,
    BandaRadio? Banda,
    ModoOperacion? Modo,
    string Origen,
    InfoCq Cq,
    OrigenUdpDecodificacion? Udp);

/// <summary>Una estacion de la lista de llamadas con su necesidad calculada.</summary>
/// <param name="Clave">Clave unica (indicativo y banda).</param>
/// <param name="Indicativo">Indicativo.</param>
/// <param name="Destinatario">Destinatario del ultimo mensaje.</param>
/// <param name="Banda">Banda.</param>
/// <param name="Modo">Modo.</param>
/// <param name="Origen">Origen de la ultima decodificacion.</param>
/// <param name="Snr">Ultima relacion senal ruido.</param>
/// <param name="DeltaTiempo">Ultimo delta de tiempo.</param>
/// <param name="FrecuenciaAudioHz">Ultima frecuencia de audio.</param>
/// <param name="PrimeraVez">Primera decodificacion.</param>
/// <param name="UltimaVez">Ultima decodificacion.</param>
/// <param name="Veces">Numero de decodificaciones.</param>
/// <param name="Mensaje">Ultimo mensaje.</param>
/// <param name="Cq">Analisis de llamada CQ del ultimo mensaje (se conserva el ultimo CQ).</param>
/// <param name="Necesidad">Necesidades calculadas.</param>
/// <param name="DistanciaKm">Distancia a la estacion propia si se conocen ambas cuadriculas.</param>
/// <param name="RumboGrados">Rumbo inicial desde la estacion propia.</param>
/// <param name="Latitud">Latitud del centro de la cuadricula.</param>
/// <param name="Longitud">Longitud del centro de la cuadricula.</param>
/// <param name="Resaltada">Una aplicacion conectada pidio resaltarla.</param>
/// <param name="Udp">Datos para responder por UDP.</param>
public sealed record EstacionRoster(
    string Clave,
    string Indicativo,
    string? Destinatario,
    BandaRadio? Banda,
    ModoOperacion? Modo,
    string Origen,
    int Snr,
    double DeltaTiempo,
    int FrecuenciaAudioHz,
    DateTimeOffset PrimeraVez,
    DateTimeOffset UltimaVez,
    int Veces,
    string Mensaje,
    InfoCq Cq,
    NecesidadIndicativo Necesidad,
    double? DistanciaKm,
    double? RumboGrados,
    double? Latitud,
    double? Longitud,
    bool Resaltada,
    OrigenUdpDecodificacion? Udp);

/// <summary>Calculos geograficos sencillos entre cuadriculas.</summary>
public static class CalculadorGeografico
{
    /// <summary>Rumbo inicial en grados (0 a 360) de un punto a otro.</summary>
    /// <param name="desde">Punto de origen.</param>
    /// <param name="hasta">Punto de destino.</param>
    public static double Rumbo(Coordenadas desde, Coordenadas hasta)
    {
        double lat1 = desde.Latitud * Math.PI / 180.0;
        double lat2 = hasta.Latitud * Math.PI / 180.0;
        double dLon = (hasta.Longitud - desde.Longitud) * Math.PI / 180.0;
        double y = Math.Sin(dLon) * Math.Cos(lat2);
        double x = (Math.Cos(lat1) * Math.Sin(lat2)) - (Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(dLon));
        double grados = Math.Atan2(y, x) * 180.0 / Math.PI;
        return (grados + 360.0) % 360.0;
    }
}

/// <summary>Limita los avisos sonoros y visuales del roster: por categoria, por minuto y sin repetir el mismo indicativo y banda.</summary>
public sealed class LimitadorAvisos
{
    private readonly Dictionary<string, DateTimeOffset> _ultimos = new();
    private readonly Queue<DateTimeOffset> _recientes = new();
    private readonly object _candado = new();

    /// <summary>Decide si procede avisar y, si procede, lo registra.</summary>
    /// <param name="indicativo">Indicativo de la estacion.</param>
    /// <param name="banda">Banda (texto) de la estacion.</param>
    /// <param name="categorias">Categorias de la estacion.</param>
    /// <param name="configuracion">Ajustes de alertas.</param>
    /// <param name="ahora">Hora actual.</param>
    public bool IntentarAvisar(
        string indicativo,
        string banda,
        IEnumerable<CategoriaNecesidad> categorias,
        ConfiguracionAlertasRoster configuracion,
        DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(categorias);
        ArgumentNullException.ThrowIfNull(configuracion);

        if (!configuracion.Activas)
        {
            return false;
        }

        HashSet<string> elegidas = new(configuracion.Categorias, StringComparer.OrdinalIgnoreCase);
        if (!categorias.Any(c => elegidas.Contains(c.ToString())))
        {
            return false;
        }

        string clave = indicativo.ToUpperInvariant() + "|" + banda;
        TimeSpan repeticion = TimeSpan.FromMinutes(Math.Max(0, configuracion.RepeticionMin));

        lock (_candado)
        {
            if (_ultimos.TryGetValue(clave, out DateTimeOffset previo) && ahora - previo < repeticion)
            {
                return false;
            }

            while (_recientes.Count > 0 && ahora - _recientes.Peek() >= TimeSpan.FromMinutes(1))
            {
                _recientes.Dequeue();
            }

            if (_recientes.Count >= Math.Max(1, configuracion.MaximoPorMinuto))
            {
                return false;
            }

            _recientes.Enqueue(ahora);
            _ultimos[clave] = ahora;

            if (_ultimos.Count > 5000)
            {
                foreach (string vieja in _ultimos.Where(p => ahora - p.Value >= repeticion).Select(p => p.Key).ToList())
                {
                    _ultimos.Remove(vieja);
                }
            }

            return true;
        }
    }
}

/// <summary>
/// Lista de llamadas en vivo: recibe decodificaciones (propias o por UDP), calcula las necesidades de cada estacion y avisa
/// de los cambios. Es independiente de la presentacion: el Servicio la expone por SignalR y el Escritorio la enlaza a su panel.
/// </summary>
public sealed class RosterEnVivo
{
    /// <summary>Maximo de estaciones conservadas (proteccion de memoria ante trafico hostil o masivo).</summary>
    public const int MaximoEstaciones = 2000;

    private readonly IEvaluadorNecesidades _evaluador;
    private readonly TimeProvider _reloj;
    private readonly Dictionary<string, EstacionRoster> _estaciones = new(StringComparer.Ordinal);
    private readonly HashSet<string> _resaltadas = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _candado = new();
    private Coordenadas? _posicionPropia;
    private TimeSpan _caducidad = TimeSpan.FromMinutes(15);

    /// <summary>Se produce al anadir o actualizar una estacion (el segundo argumento indica si es nueva).</summary>
    public event EventHandler<(EstacionRoster Estacion, bool EsNueva)>? EstacionActualizada;

    /// <summary>Se produce al caducar estaciones.</summary>
    public event EventHandler<IReadOnlyList<string>>? EstacionesCaducadas;

    /// <summary>Se produce al vaciar el roster (con el motivo).</summary>
    public event EventHandler<string>? Limpiado;

    /// <summary>Crea el roster.</summary>
    /// <param name="evaluador">Evaluador de necesidades.</param>
    /// <param name="reloj">Reloj (se inyecta para poder probar la caducidad).</param>
    public RosterEnVivo(IEvaluadorNecesidades evaluador, TimeProvider? reloj = null)
    {
        _evaluador = evaluador ?? throw new ArgumentNullException(nameof(evaluador));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <summary>Numero de estaciones en la lista.</summary>
    public int Total
    {
        get
        {
            lock (_candado)
            {
                return _estaciones.Count;
            }
        }
    }

    /// <summary>Define la posicion propia a partir del localizador (null para quitarla: no hay distancia ni rumbo).</summary>
    /// <param name="localizador">Localizador Maidenhead de 4, 6 u 8 caracteres.</param>
    public void EstablecerLocalizadorPropio(string? localizador)
    {
        Coordenadas? nueva = null;
        if (!string.IsNullOrWhiteSpace(localizador))
        {
            try
            {
                nueva = new Localizador(localizador).ObtenerCoordenadas();
            }
            catch (ArgumentException)
            {
                nueva = null;
            }
        }

        lock (_candado)
        {
            _posicionPropia = nueva;
        }
    }

    /// <summary>Indica si se conoce la posicion propia.</summary>
    public bool TienePosicionPropia
    {
        get
        {
            lock (_candado)
            {
                return _posicionPropia.HasValue;
            }
        }
    }

    /// <summary>Define la caducidad de las estaciones, limitada de 1 a 120 minutos.</summary>
    /// <param name="minutos">Minutos sin nuevas decodificaciones.</param>
    public void EstablecerCaducidad(int minutos)
    {
        int limitado = Math.Clamp(minutos, 1, 120);
        lock (_candado)
        {
            _caducidad = TimeSpan.FromMinutes(limitado);
        }
    }

    /// <summary>Registra una decodificacion y devuelve la estacion resultante.</summary>
    /// <param name="decodificacion">Decodificacion.</param>
    public EstacionRoster Registrar(DecodificacionRoster decodificacion)
    {
        ArgumentNullException.ThrowIfNull(decodificacion);

        string clave = Clave(decodificacion.Indicativo, decodificacion.Banda);
        NecesidadIndicativo necesidad = _evaluador.Evaluar(decodificacion.Indicativo, decodificacion.Cuadricula, decodificacion.Banda, decodificacion.Modo);
        EstacionRoster resultado;
        bool esNueva;

        lock (_candado)
        {
            _estaciones.TryGetValue(clave, out EstacionRoster? previa);
            esNueva = previa is null;

            string? cuadricula = decodificacion.Cuadricula ?? (previa?.Necesidad.Cuadricula);
            (double? lat, double? lon, double? km, double? rumbo) = Posicion(cuadricula);
            InfoCq cq = decodificacion.Cq.EsCq || previa is null ? decodificacion.Cq : previa.Cq;

            resultado = new EstacionRoster(
                clave,
                necesidad.Indicativo,
                decodificacion.Destinatario,
                decodificacion.Banda,
                decodificacion.Modo,
                decodificacion.Origen,
                decodificacion.Snr,
                decodificacion.DeltaTiempo,
                decodificacion.FrecuenciaAudioHz,
                previa?.PrimeraVez ?? decodificacion.Hora,
                decodificacion.Hora,
                (previa?.Veces ?? 0) + 1,
                decodificacion.Mensaje,
                cq,
                necesidad,
                km,
                rumbo,
                lat,
                lon,
                _resaltadas.Contains(necesidad.Indicativo),
                decodificacion.Udp ?? previa?.Udp);

            _estaciones[clave] = resultado;
            if (_estaciones.Count > MaximoEstaciones)
            {
                EliminarMasAntigua();
            }
        }

        EstacionActualizada?.Invoke(this, (resultado, esNueva));
        return resultado;
    }

    /// <summary>Devuelve las estaciones vigentes, de la mas reciente a la mas antigua.</summary>
    public IReadOnlyList<EstacionRoster> ObtenerEstaciones()
    {
        PurgarCaducadas();
        lock (_candado)
        {
            return _estaciones.Values.OrderByDescending(e => e.UltimaVez).ToList();
        }
    }

    /// <summary>Busca una estacion por clave.</summary>
    /// <param name="clave">Clave de la estacion.</param>
    public EstacionRoster? Obtener(string clave)
    {
        lock (_candado)
        {
            return _estaciones.GetValueOrDefault(clave);
        }
    }

    /// <summary>Elimina las estaciones caducadas y devuelve sus claves.</summary>
    public IReadOnlyList<string> PurgarCaducadas()
    {
        List<string> caducadas;
        lock (_candado)
        {
            DateTimeOffset limite = _reloj.GetUtcNow() - _caducidad;
            caducadas = _estaciones.Where(p => p.Value.UltimaVez < limite).Select(p => p.Key).ToList();
            foreach (string clave in caducadas)
            {
                _estaciones.Remove(clave);
            }
        }

        if (caducadas.Count > 0)
        {
            EstacionesCaducadas?.Invoke(this, caducadas);
        }

        return caducadas;
    }

    /// <summary>Vacia el roster.</summary>
    /// <param name="motivo">Motivo para el registro y la interfaz (por ejemplo "orden de una aplicacion conectada").</param>
    public void Limpiar(string motivo)
    {
        lock (_candado)
        {
            _estaciones.Clear();
        }

        Limpiado?.Invoke(this, motivo ?? string.Empty);
    }

    /// <summary>Resalta o quita el resaltado de un indicativo (orden de una aplicacion conectada).</summary>
    /// <param name="indicativo">Indicativo.</param>
    /// <param name="activar">True para resaltar.</param>
    public void Resaltar(string indicativo, bool activar)
    {
        if (string.IsNullOrWhiteSpace(indicativo))
        {
            return;
        }

        string limpio = AnalizadorMensajeCq.LimpiarIndicativo(indicativo);
        List<EstacionRoster> afectadas = new();
        lock (_candado)
        {
            if (limpio == "CLEARALL!")
            {
                _resaltadas.Clear();
                foreach (string clave in _estaciones.Where(p => p.Value.Resaltada).Select(p => p.Key).ToList())
                {
                    _estaciones[clave] = _estaciones[clave] with { Resaltada = false };
                    afectadas.Add(_estaciones[clave]);
                }
            }
            else
            {
                if (activar)
                {
                    if (_resaltadas.Count >= 100)
                    {
                        return;
                    }

                    _resaltadas.Add(limpio);
                }
                else
                {
                    _resaltadas.Remove(limpio);
                }

                foreach (string clave in _estaciones.Where(p => string.Equals(p.Value.Indicativo, limpio, StringComparison.OrdinalIgnoreCase)).Select(p => p.Key).ToList())
                {
                    _estaciones[clave] = _estaciones[clave] with { Resaltada = activar };
                    afectadas.Add(_estaciones[clave]);
                }
            }
        }

        foreach (EstacionRoster estacion in afectadas)
        {
            EstacionActualizada?.Invoke(this, (estacion, false));
        }
    }

    /// <summary>Recalcula las necesidades de todas las estaciones (tras guardar, importar o borrar un contacto).</summary>
    public void Reevaluar()
    {
        List<EstacionRoster> actualizadas = new();
        List<EstacionRoster> actuales;
        lock (_candado)
        {
            actuales = _estaciones.Values.ToList();
        }

        foreach (EstacionRoster estacion in actuales)
        {
            NecesidadIndicativo nueva = _evaluador.Evaluar(estacion.Indicativo, estacion.Necesidad.Cuadricula, estacion.Banda, estacion.Modo);
            actualizadas.Add(estacion with { Necesidad = nueva });
        }

        lock (_candado)
        {
            foreach (EstacionRoster estacion in actualizadas)
            {
                if (_estaciones.ContainsKey(estacion.Clave))
                {
                    _estaciones[estacion.Clave] = estacion;
                }
            }
        }

        foreach (EstacionRoster estacion in actualizadas)
        {
            EstacionActualizada?.Invoke(this, (estacion, false));
        }
    }

    private static string Clave(string indicativo, BandaRadio? banda)
    {
        return AnalizadorMensajeCq.LimpiarIndicativo(indicativo) + "|" + (banda?.ToString() ?? "?");
    }

    private (double? Latitud, double? Longitud, double? Km, double? Rumbo) Posicion(string? cuadricula)
    {
        if (!AnalizadorMensajeCq.EsCuadricula(cuadricula))
        {
            return (null, null, null, null);
        }

        Coordenadas destino = new Localizador(cuadricula!).ObtenerCoordenadas();
        if (!_posicionPropia.HasValue)
        {
            return (destino.Latitud, destino.Longitud, null, null);
        }

        return (destino.Latitud, destino.Longitud, Math.Round(_posicionPropia.Value.CalcularDistancia(destino)), Math.Round(CalculadorGeografico.Rumbo(_posicionPropia.Value, destino)));
    }

    private void EliminarMasAntigua()
    {
        string? masAntigua = _estaciones.OrderBy(p => p.Value.UltimaVez).Select(p => p.Key).FirstOrDefault();
        if (masAntigua is not null)
        {
            _estaciones.Remove(masAntigua);
        }
    }
}
