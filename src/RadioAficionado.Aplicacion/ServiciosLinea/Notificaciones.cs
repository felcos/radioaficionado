using System.Collections.Concurrent;
using System.Globalization;
using RadioAficionado.Dominio.Alertas;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.ServiciosLinea;

/// <summary>Filtro guardado con nombre (de spots o de alertas) que se reaplica despues y sobrevive al reinicio.</summary>
/// <param name="Nombre">Nombre.</param>
/// <param name="Tipo">spots o alertas.</param>
/// <param name="ContenidoJson">Filtro serializado.</param>
public sealed record FiltroGuardado(string Nombre, string Tipo, string ContenidoJson);

/// <summary>Filtros guardados con nombre.</summary>
public sealed class AlmacenFiltrosGuardados
{
    private readonly ICopiaLocal<List<FiltroGuardado>> _copia;
    private readonly TimeProvider _reloj;
    private readonly object _bloqueo = new();
    private List<FiltroGuardado>? _filtros;

    /// <summary>Crea el almacen.</summary>
    /// <param name="copia">Persistencia.</param>
    /// <param name="reloj">Reloj.</param>
    public AlmacenFiltrosGuardados(ICopiaLocal<List<FiltroGuardado>> copia, TimeProvider reloj)
    {
        _copia = copia ?? throw new ArgumentNullException(nameof(copia));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    /// <summary>Lista los filtros de un tipo.</summary>
    /// <param name="tipo">spots o alertas.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Filtros.</returns>
    public async Task<IReadOnlyList<FiltroGuardado>> ListarAsync(string tipo, CancellationToken ct = default)
    {
        await CargarAsync(ct).ConfigureAwait(false);
        lock (_bloqueo)
        {
            return _filtros!.Where(f => string.Equals(f.Tipo, tipo, StringComparison.OrdinalIgnoreCase)).ToList();
        }
    }

    /// <summary>Guarda o reemplaza un filtro por nombre y tipo.</summary>
    /// <param name="filtro">Filtro.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task GuardarAsync(FiltroGuardado filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (string.IsNullOrWhiteSpace(filtro.Nombre))
        {
            throw new ArgumentException("nombre_vacio", nameof(filtro));
        }

        await CargarAsync(ct).ConfigureAwait(false);
        List<FiltroGuardado> copia;
        lock (_bloqueo)
        {
            _filtros!.RemoveAll(f => f.Nombre == filtro.Nombre && f.Tipo == filtro.Tipo);
            _filtros.Add(filtro);
            copia = _filtros.ToList();
        }

        await _copia.GuardarAsync(copia, _reloj.GetUtcNow(), ct).ConfigureAwait(false);
    }

    /// <summary>Elimina un filtro.</summary>
    /// <param name="tipo">Tipo.</param>
    /// <param name="nombre">Nombre.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si existia.</returns>
    public async Task<bool> EliminarAsync(string tipo, string nombre, CancellationToken ct = default)
    {
        await CargarAsync(ct).ConfigureAwait(false);
        List<FiltroGuardado> copia;
        bool existia;
        lock (_bloqueo)
        {
            existia = _filtros!.RemoveAll(f => f.Nombre == nombre && string.Equals(f.Tipo, tipo, StringComparison.OrdinalIgnoreCase)) > 0;
            copia = _filtros.ToList();
        }

        if (existia)
        {
            await _copia.GuardarAsync(copia, _reloj.GetUtcNow(), ct).ConfigureAwait(false);
        }

        return existia;
    }

    private async Task CargarAsync(CancellationToken ct)
    {
        if (_filtros is not null)
        {
            return;
        }

        (List<FiltroGuardado> Datos, DateTimeOffset GuardadoEn)? c = await _copia.CargarAsync(ct).ConfigureAwait(false);
        lock (_bloqueo)
        {
            _filtros ??= c?.Datos ?? [];
        }
    }
}

/// <summary>Elemento del resumen de alertas acumuladas (por silencio o por limite por hora).</summary>
/// <param name="Evento">Evento.</param>
/// <param name="Motivo">silencio o limite_hora.</param>
public sealed record ElementoResumen(EventoNotificacion Evento, string Motivo);

/// <summary>Evento mostrado en la interfaz (pantalla, sonido o escritorio).</summary>
/// <param name="Canal">Canal.</param>
/// <param name="Evento">Evento.</param>
public sealed record EventoParaInterfaz(CanalAlerta Canal, EventoNotificacion Evento);

/// <summary>Cola acotada de eventos para la interfaz (la consulta el panel).</summary>
public sealed class BufferEventosNotificacion
{
    /// <summary>Maximo de eventos conservados.</summary>
    public const int Maximo = 200;

    private readonly ConcurrentQueue<EventoParaInterfaz> _cola = new();

    /// <summary>Anota un evento.</summary>
    /// <param name="e">Evento.</param>
    public void Anotar(EventoParaInterfaz e)
    {
        _cola.Enqueue(e);
        while (_cola.Count > Maximo && _cola.TryDequeue(out _))
        {
        }
    }

    /// <summary>Lista los eventos conservados.</summary>
    /// <returns>Eventos.</returns>
    public IReadOnlyList<EventoParaInterfaz> Listar() => _cola.ToList();

    /// <summary>Vacia la cola.</summary>
    public void Vaciar()
    {
        while (_cola.TryDequeue(out _))
        {
        }
    }
}

/// <summary>Canal de pantalla, sonido o escritorio: deja el evento en el buffer que consulta la interfaz.</summary>
public sealed class NotificadorEnBuffer : INotificador
{
    private readonly BufferEventosNotificacion _buffer;

    /// <summary>Crea el notificador.</summary>
    /// <param name="canal">Canal que atiende.</param>
    /// <param name="buffer">Buffer.</param>
    public NotificadorEnBuffer(CanalAlerta canal, BufferEventosNotificacion buffer)
    {
        Canal = canal;
        _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
    }

    /// <inheritdoc />
    public CanalAlerta Canal { get; }

    /// <inheritdoc />
    public Task<bool> NotificarAsync(EventoNotificacion evento, bool contenidoMinimo, CancellationToken ct = default)
    {
        _buffer.Anotar(new EventoParaInterfaz(Canal, evento));
        return Task.FromResult(true);
    }
}

/// <summary>Emisor de alertas al movil cuando la estacion no esta conectada a la Web: no entrega y no falla.</summary>
public sealed class EmisorAlertaMovilNulo : IEmisorAlertaMovil
{
    /// <inheritdoc />
    public bool Conectado => false;

    /// <inheritdoc />
    public Task<int> EnviarAsync(NotificacionPush notificacion, CancellationToken ct = default) => Task.FromResult(0);
}

/// <summary>Canal movil: reduce el contenido si procede y lo entrega por el tunel a la Web. Sin dispositivos o sin Web no hay error.</summary>
public sealed class NotificadorMovil : INotificador
{
    /// <summary>Titulo generico del modo de contenido minimo.</summary>
    public const string TituloGenerico = "RadioAficionado";

    private readonly IEmisorAlertaMovil _emisor;

    /// <summary>Crea el notificador.</summary>
    /// <param name="emisor">Emisor hacia la Web.</param>
    public NotificadorMovil(IEmisorAlertaMovil emisor)
    {
        _emisor = emisor ?? throw new ArgumentNullException(nameof(emisor));
    }

    /// <inheritdoc />
    public CanalAlerta Canal => CanalAlerta.Movil;

    /// <summary>Construye el contenido push segun el modo.</summary>
    /// <param name="evento">Evento.</param>
    /// <param name="contenidoMinimo">true para un aviso generico sin indicativos ni frecuencias.</param>
    /// <returns>Notificacion.</returns>
    public static NotificacionPush Construir(EventoNotificacion evento, bool contenidoMinimo)
    {
        ArgumentNullException.ThrowIfNull(evento);
        return contenidoMinimo ? new NotificacionPush(TituloGenerico, null, null) : new NotificacionPush(evento.Titulo, evento.Indicativo, evento.FrecuenciaHz);
    }

    /// <inheritdoc />
    public async Task<bool> NotificarAsync(EventoNotificacion evento, bool contenidoMinimo, CancellationToken ct = default)
    {
        if (!_emisor.Conectado)
        {
            return false;
        }

        int n = await _emisor.EnviarAsync(Construir(evento, contenidoMinimo), ct).ConfigureAwait(false);
        return n > 0;
    }
}

/// <summary>Entrega push en la Web: aplica limite por usuario y envia a cada dispositivo registrado por el proveedor.</summary>
public sealed class ServicioEntregaPush
{
    private readonly IProveedorPush _proveedor;
    private readonly IOrigenDispositivosPush _origen;
    private readonly TimeProvider _reloj;
    private readonly int _limitePorHora;
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _envios = new();

    /// <summary>Crea el servicio.</summary>
    /// <param name="proveedor">Proveedor push (real o simulado).</param>
    /// <param name="origen">Origen de dispositivos registrados.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="limitePorHoraUsuario">Maximo de envios por usuario y hora.</param>
    public ServicioEntregaPush(IProveedorPush proveedor, IOrigenDispositivosPush origen, TimeProvider reloj, int limitePorHoraUsuario = 60)
    {
        _proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
        _origen = origen ?? throw new ArgumentNullException(nameof(origen));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _limitePorHora = limitePorHoraUsuario;
    }

    /// <summary>Entrega una notificacion a los dispositivos del usuario.</summary>
    /// <param name="usuarioId">Usuario autenticado en la Web.</param>
    /// <param name="notificacion">Contenido.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Dispositivos a los que se envio (0 si no hay ninguno, el proveedor no esta configurado o se supero el limite).</returns>
    public async Task<int> EntregarAsync(string usuarioId, NotificacionPush notificacion, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(usuarioId) || notificacion is null || !_proveedor.Configurado)
        {
            return 0;
        }

        DateTimeOffset ahora = _reloj.GetUtcNow();
        Queue<DateTimeOffset> cola = _envios.GetOrAdd(usuarioId, _ => new Queue<DateTimeOffset>());
        lock (cola)
        {
            while (cola.Count > 0 && ahora - cola.Peek() > TimeSpan.FromHours(1))
            {
                cola.Dequeue();
            }

            if (cola.Count >= _limitePorHora)
            {
                return 0;
            }

            cola.Enqueue(ahora);
        }

        int enviados = 0;
        foreach (DestinoPush d in await _origen.ObtenerDestinosAsync(usuarioId, ct).ConfigureAwait(false))
        {
            if (await _proveedor.EnviarAsync(d.Plataforma, d.TokenPush, notificacion, ct).ConfigureAwait(false))
            {
                enviados++;
            }
        }

        return enviados;
    }
}

/// <summary>Resumen de lo acumulado por silencio o limite por hora.</summary>
/// <param name="Elementos">Elementos acumulados.</param>
public sealed record ResumenNotificaciones(IReadOnlyList<ElementoResumen> Elementos);

/// <summary>
/// Reglas de alerta ampliadas, horario de silencio, limite por hora y resumen. No sustituye a <c>ServicioAlertas</c>:
/// las reglas antiguas del DX cluster siguen funcionando igual en su servicio.
/// </summary>
public sealed class ServicioNotificaciones
{
    /// <summary>Tiempo durante el que no se repite la misma alerta.</summary>
    public static readonly TimeSpan VentanaRepeticion = TimeSpan.FromMinutes(30);

    private const CanalAlerta CanalesSilenciables = CanalAlerta.Sonido | CanalAlerta.Movil | CanalAlerta.Webhook;

    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly IReadOnlyList<INotificador> _notificadores;
    private readonly TimeProvider _reloj;
    private readonly ICopiaLocal<List<ReglaNotificacion>>? _copia;
    private readonly object _bloqueo = new();
    private readonly List<ReglaNotificacion> _reglas = [];
    private readonly Queue<DateTimeOffset> _entregadas = new();
    private readonly List<ElementoResumen> _resumen = [];
    private readonly Dictionary<string, DateTimeOffset> _vistos = new(StringComparer.Ordinal);

    /// <summary>Crea el servicio.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="notificadores">Canales disponibles.</param>
    /// <param name="reloj">Reloj.</param>
    /// <param name="copia">Persistencia de reglas (opcional).</param>
    public ServicioNotificaciones(IConfiguracionServiciosLinea configuracion, IEnumerable<INotificador> notificadores, TimeProvider reloj, ICopiaLocal<List<ReglaNotificacion>>? copia = null)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _notificadores = (notificadores ?? throw new ArgumentNullException(nameof(notificadores))).ToList();
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _copia = copia;
    }

    /// <summary>Carga las reglas guardadas.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task CargarAsync(CancellationToken ct = default)
    {
        if (_copia is null)
        {
            return;
        }

        (List<ReglaNotificacion> Datos, DateTimeOffset GuardadoEn)? c = await _copia.CargarAsync(ct).ConfigureAwait(false);
        if (c is null)
        {
            return;
        }

        lock (_bloqueo)
        {
            _reglas.Clear();
            _reglas.AddRange(c.Value.Datos);
        }
    }

    /// <summary>Reglas actuales.</summary>
    /// <returns>Reglas.</returns>
    public IReadOnlyList<ReglaNotificacion> Reglas()
    {
        lock (_bloqueo)
        {
            return _reglas.ToList();
        }
    }

    /// <summary>Agrega o reemplaza una regla.</summary>
    /// <param name="regla">Regla.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task GuardarReglaAsync(ReglaNotificacion regla, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(regla);
        lock (_bloqueo)
        {
            _reglas.RemoveAll(r => r.Id == regla.Id);
            _reglas.Add(regla);
        }

        await PersistirAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Elimina una regla.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si existia.</returns>
    public async Task<bool> EliminarReglaAsync(Guid id, CancellationToken ct = default)
    {
        bool existia;
        lock (_bloqueo)
        {
            existia = _reglas.RemoveAll(r => r.Id == id) > 0;
        }

        if (existia)
        {
            await PersistirAsync(ct).ConfigureAwait(false);
        }

        return existia;
    }

    private async Task PersistirAsync(CancellationToken ct)
    {
        if (_copia is null)
        {
            return;
        }

        List<ReglaNotificacion> copia;
        lock (_bloqueo)
        {
            copia = _reglas.ToList();
        }

        await _copia.GuardarAsync(copia, _reloj.GetUtcNow(), ct).ConfigureAwait(false);
    }

    /// <summary>Indica si ahora rige el horario de silencio (hora UTC; admite que cruce la medianoche).</summary>
    /// <param name="ahora">Hora actual.</param>
    /// <returns>true si hay silencio.</returns>
    public bool EnSilencio(DateTimeOffset ahora)
    {
        AjustesServiciosLinea c = _configuracion.Actual;
        if (!c.SilencioActivo || !TimeSpan.TryParse(c.SilencioInicio, CultureInfo.InvariantCulture, out TimeSpan ini) || !TimeSpan.TryParse(c.SilencioFin, CultureInfo.InvariantCulture, out TimeSpan fin))
        {
            return false;
        }

        TimeSpan h = ahora.UtcDateTime.TimeOfDay;
        return ini <= fin ? h >= ini && h < fin : h >= ini || h < fin;
    }

    /// <summary>Evalua un spot contra las reglas y notifica por los canales de cada regla que se cumple.</summary>
    /// <param name="spot">Spot.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Eventos generados (entregados o acumulados).</returns>
    public async Task<IReadOnlyList<EventoNotificacion>> ProcesarSpotAsync(SpotUnificado spot, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(spot);
        List<ReglaNotificacion> reglas;
        lock (_bloqueo)
        {
            reglas = _reglas.Where(r => r.Activa).ToList();
        }

        List<EventoNotificacion> eventos = [];
        foreach (ReglaNotificacion r in reglas.Where(r => Cumple(r, spot)))
        {
            EventoNotificacion e = new(r, r.Nombre, Describir(spot), spot.Indicativo, spot.FrecuenciaHz, spot.Hora);
            string clave = r.Id + "|" + spot.Indicativo + "|" + (spot.Referencia ?? string.Empty);
            if (EsRepetido(clave))
            {
                continue;
            }

            await EntregarAsync(e, ct).ConfigureAwait(false);
            eventos.Add(e);
        }

        return eventos;
    }

    /// <summary>Lanza las alertas de concursos proximos (recordatorios de favoritos) por las reglas ConcursoProximo activas.</summary>
    /// <param name="recordatorios">Recordatorios pendientes.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Eventos generados.</returns>
    public async Task<IReadOnlyList<EventoNotificacion>> ProcesarRecordatoriosAsync(IEnumerable<RecordatorioConcurso> recordatorios, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(recordatorios);
        List<ReglaNotificacion> reglas;
        lock (_bloqueo)
        {
            reglas = _reglas.Where(r => r.Activa && r.Tipo == TipoAlerta.ConcursoProximo).ToList();
        }

        List<EventoNotificacion> eventos = [];
        foreach (RecordatorioConcurso rec in recordatorios)
        {
            foreach (ReglaNotificacion r in reglas)
            {
                EventoNotificacion e = new(r, r.Nombre, rec.Concurso.Nombre + " (" + rec.Plazo.ToString(CultureInfo.InvariantCulture) + " h)", null, null, rec.Concurso.InicioUtc);
                await EntregarAsync(e, ct).ConfigureAwait(false);
                eventos.Add(e);
            }
        }

        return eventos;
    }

    /// <summary>Obtiene (y por defecto vacia) el resumen de alertas acumuladas.</summary>
    /// <param name="vaciar">true para vaciarlo tras leerlo.</param>
    /// <returns>Resumen.</returns>
    public ResumenNotificaciones ObtenerResumen(bool vaciar = true)
    {
        lock (_bloqueo)
        {
            ResumenNotificaciones r = new(_resumen.ToList());
            if (vaciar)
            {
                _resumen.Clear();
            }

            return r;
        }
    }

    /// <summary>Indica si una regla se cumple con un spot (publico para pruebas).</summary>
    /// <param name="r">Regla.</param>
    /// <param name="s">Spot.</param>
    /// <returns>true si se cumple.</returns>
    public static bool Cumple(ReglaNotificacion r, SpotUnificado s)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(s);
        bool BandaOk() => string.IsNullOrWhiteSpace(r.Banda) || string.Equals(r.Banda, s.Banda, StringComparison.OrdinalIgnoreCase);
        bool ModoOk() => string.IsNullOrWhiteSpace(r.Modo) || string.Equals(r.Modo, s.Modo, StringComparison.OrdinalIgnoreCase);
        bool RefOk() => string.IsNullOrWhiteSpace(r.Referencia) || string.Equals(r.Referencia, s.Referencia, StringComparison.OrdinalIgnoreCase);
        switch (r.Tipo)
        {
            case TipoAlerta.DxccNueva:
                return s.Necesidades.Contains(NecesidadSpot.EntidadNueva) && BandaOk();
            case TipoAlerta.Banda:
                return !string.IsNullOrWhiteSpace(r.Banda) && BandaOk();
            case TipoAlerta.Modo:
                return !string.IsNullOrWhiteSpace(r.Modo) && ModoOk();
            case TipoAlerta.BandaYModo:
                return !string.IsNullOrWhiteSpace(r.Banda) && !string.IsNullOrWhiteSpace(r.Modo) && BandaOk() && ModoOk();
            case TipoAlerta.Indicativo:
                return !string.IsNullOrWhiteSpace(r.Indicativo) && s.Indicativo.Contains(r.Indicativo, StringComparison.OrdinalIgnoreCase);
            case TipoAlerta.ActivacionPota:
                return s.Origenes.Contains(OrigenSpot.Pota) && RefOk() && BandaOk();
            case TipoAlerta.ActivacionSota:
                return s.Origenes.Contains(OrigenSpot.Sota) && RefOk() && BandaOk();
            case TipoAlerta.IslaNueva:
                return s.Necesidades.Contains(NecesidadSpot.IslaNueva) && RefOk();
            case TipoAlerta.PrefijoNuevo:
                return s.Necesidades.Contains(NecesidadSpot.PrefijoNuevo)
                    && (string.IsNullOrWhiteSpace(r.Prefijo) || string.Equals(ExtractorPrefijoWpx.Extraer(s.Indicativo), r.Prefijo, StringComparison.OrdinalIgnoreCase));
            default:
                return false;
        }
    }

    private static string Describir(SpotUnificado s)
    {
        string kHz = (s.FrecuenciaHz / 1000.0).ToString("0.#", CultureInfo.InvariantCulture);
        string resto = string.Join(' ', new[] { s.Banda, s.Modo, s.Referencia }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return (s.Indicativo + " " + kHz + " kHz " + resto).Trim();
    }

    private bool EsRepetido(string clave)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        lock (_bloqueo)
        {
            foreach (string k in _vistos.Where(p => ahora - p.Value > VentanaRepeticion).Select(p => p.Key).ToList())
            {
                _vistos.Remove(k);
            }

            if (_vistos.ContainsKey(clave))
            {
                return true;
            }

            _vistos[clave] = ahora;
            return false;
        }
    }

    private async Task EntregarAsync(EventoNotificacion e, CancellationToken ct)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        AjustesServiciosLinea cfg = _configuracion.Actual;
        CanalAlerta canales = e.Regla.Canales;
        bool silencio = EnSilencio(ahora);

        lock (_bloqueo)
        {
            while (_entregadas.Count > 0 && ahora - _entregadas.Peek() > TimeSpan.FromHours(1))
            {
                _entregadas.Dequeue();
            }

            if (_entregadas.Count >= cfg.LimitePorHora)
            {
                _resumen.Add(new ElementoResumen(e, "limite_hora"));
                return;
            }

            _entregadas.Enqueue(ahora);
            if (silencio)
            {
                _resumen.Add(new ElementoResumen(e, "silencio"));
            }
        }

        if (silencio)
        {
            canales &= ~CanalesSilenciables;
        }

        foreach (INotificador n in _notificadores.Where(x => canales.HasFlag(x.Canal) && x.Canal != CanalAlerta.Ninguno))
        {
            try
            {
                await n.NotificarAsync(e, cfg.ContenidoMinimo, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
            {
                // Un canal caido no impide los demas (degradacion elegante).
            }
        }
    }
}
