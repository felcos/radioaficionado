using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RadioAficionado.Compartido.Contratos;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Estaciones;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Servicio.EstacionCompartida;

/// <summary>
/// Cola duradera de eventos de actividad de la estacion hacia el registro encadenado de la web. Si el tunel esta caido los eventos se
/// guardan en <c>eventos-estacion-pendientes.jsonl</c> y se entregan al recuperar la conexion (el corte y los turnos no dependen de la web).
/// </summary>
public sealed class ColaEventosEstacion : IRegistroActividadEstacion
{
    private const int Capacidad = 10_000;
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private readonly string? _ruta;
    private readonly object _bloqueo = new();
    private readonly List<EventoEstacionDto> _pendientes = new();
    private readonly SemaphoreSlim _envio = new(1, 1);

    /// <summary>Entrega un lote a la web; devuelve true si se entrego (null = sin conexion).</summary>
    public Func<IReadOnlyList<EventoEstacionDto>, Task<bool>>? Enviador { get; set; }

    /// <summary>Crea la cola.</summary>
    /// <param name="ruta">Ruta del archivo de eventos pendientes (null = solo memoria).</param>
    public ColaEventosEstacion(string? ruta = null)
    {
        _ruta = ruta;
        if (ruta is not null && File.Exists(ruta))
        {
            try
            {
                foreach (string linea in File.ReadAllLines(ruta))
                {
                    EventoEstacionDto? e = JsonSerializer.Deserialize<EventoEstacionDto>(linea, _json);
                    if (e is not null)
                    {
                        _pendientes.Add(e);
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // Archivo danado: se empieza vacio.
                _pendientes.Clear();
            }
        }
    }

    /// <summary>Numero de eventos pendientes de entregar.</summary>
    public int Pendientes
    {
        get
        {
            lock (_bloqueo)
            {
                return _pendientes.Count;
            }
        }
    }

    /// <inheritdoc />
    public Task AnotarAsync(Guid estacionId, EventoActividad evento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(evento);
        EventoEstacionDto dto = new(evento.Tipo.ToString(), evento.UsuarioId, evento.Fecha, evento.Banda, evento.Modo, evento.FrecuenciaHz, evento.PotenciaW, evento.DuracionS, evento.Detalle);
        lock (_bloqueo)
        {
            if (_pendientes.Count >= Capacidad)
            {
                _pendientes.RemoveAt(0);
            }

            _pendientes.Add(dto);
            if (_ruta is not null)
            {
                try
                {
                    string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
                    if (!string.IsNullOrEmpty(carpeta))
                    {
                        Directory.CreateDirectory(carpeta);
                    }

                    File.AppendAllText(_ruta, JsonSerializer.Serialize(dto, _json) + "\n", new UTF8Encoding(false));
                }
                catch (IOException)
                {
                    // Sigue en memoria.
                }
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>Intenta entregar los eventos pendientes a la web.</summary>
    /// <returns>Numero de eventos entregados.</returns>
    public async Task<int> VaciarAsync()
    {
        Func<IReadOnlyList<EventoEstacionDto>, Task<bool>>? enviador = Enviador;
        if (enviador is null)
        {
            return 0;
        }

        await _envio.WaitAsync().ConfigureAwait(false);
        try
        {
            EventoEstacionDto[] lote;
            lock (_bloqueo)
            {
                lote = _pendientes.Take(200).ToArray();
            }

            if (lote.Length == 0)
            {
                return 0;
            }

            bool ok;
            try
            {
                ok = await enviador(lote).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or HttpRequestException)
            {
                ok = false;
            }

            if (!ok)
            {
                return 0;
            }

            lock (_bloqueo)
            {
                _pendientes.RemoveRange(0, Math.Min(lote.Length, _pendientes.Count));
                if (_ruta is not null)
                {
                    try
                    {
                        File.WriteAllLines(_ruta, _pendientes.Select(e => JsonSerializer.Serialize(e, _json)), new UTF8Encoding(false));
                    }
                    catch (IOException)
                    {
                        // Sigue en memoria.
                    }
                }
            }

            return lote.Length;
        }
        finally
        {
            _envio.Release();
        }
    }
}

/// <summary>
/// Tarea de fondo de la estacion compartida: temporizadores del turno (varias veces por segundo), proteccion por SWR, avisos de cuota al 80 y
/// 100 %, recordatorio de identificacion, tiempo conectado y entrega de eventos a la web. Todo ocurre en casa, sin depender de la web.
/// </summary>
public sealed class VigilanteEstacion : BackgroundService
{
    /// <summary>Intervalo del vigilante.</summary>
    public static readonly TimeSpan Intervalo = TimeSpan.FromMilliseconds(500);

    /// <summary>Cada cuanto se recuerda a un tercero en modo estricto que debe identificarse (10 minutos).</summary>
    public static readonly TimeSpan RecordatorioIdentificacion = TimeSpan.FromMinutes(10);

    private readonly ArbitroTurnosEstacion _arbitro;
    private readonly GuardiaTerceros _guardia;
    private readonly PoliticaEstacionLocal _politica;
    private readonly ContadoresCuotaEstacion _contadores;
    private readonly ICoordinadorPtt _coordinador;
    private readonly IRegistroActividadEstacion _registro;
    private readonly ColaEventosEstacion? _cola;
    private readonly Func<EstadoRadioActual?> _estadoRadio;
    private readonly TimeProvider _reloj;
    private readonly ILogger<VigilanteEstacion>? _logger;
    private DateTimeOffset _ultimaConexionAcumulada;
    private DateTimeOffset _ultimoVaciado;
    private readonly Dictionary<string, DateTimeOffset> _ultimoRecordatorio = new(StringComparer.Ordinal);

    /// <summary>Se dispara con los avisos que hay que entregar a una persona (los reenvia la web).</summary>
    public event EventHandler<AvisoEstacionDto>? AvisoEmitido;

    /// <summary>Crea el vigilante.</summary>
    /// <param name="arbitro">Arbitro de turnos.</param>
    /// <param name="guardia">Guardia de terceros.</param>
    /// <param name="politica">Politica local.</param>
    /// <param name="contadores">Contadores de cuota.</param>
    /// <param name="coordinador">Coordinador de PTT.</param>
    /// <param name="registro">Registro de actividad.</param>
    /// <param name="cola">Cola de eventos hacia la web (opcional).</param>
    /// <param name="estadoRadio">Estado actual de la radio.</param>
    /// <param name="reloj">Reloj (null = sistema).</param>
    /// <param name="logger">Registro tecnico.</param>
    public VigilanteEstacion(
        ArbitroTurnosEstacion arbitro,
        GuardiaTerceros guardia,
        PoliticaEstacionLocal politica,
        ContadoresCuotaEstacion contadores,
        ICoordinadorPtt coordinador,
        IRegistroActividadEstacion registro,
        ColaEventosEstacion? cola,
        Func<EstadoRadioActual?> estadoRadio,
        TimeProvider? reloj = null,
        ILogger<VigilanteEstacion>? logger = null)
    {
        _arbitro = arbitro ?? throw new ArgumentNullException(nameof(arbitro));
        _guardia = guardia ?? throw new ArgumentNullException(nameof(guardia));
        _politica = politica ?? throw new ArgumentNullException(nameof(politica));
        _contadores = contadores ?? throw new ArgumentNullException(nameof(contadores));
        _coordinador = coordinador ?? throw new ArgumentNullException(nameof(coordinador));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _cola = cola;
        _estadoRadio = estadoRadio ?? throw new ArgumentNullException(nameof(estadoRadio));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger;
        _ultimaConexionAcumulada = _reloj.GetUtcNow();
        _ultimoVaciado = _reloj.GetUtcNow();
    }

    /// <summary>Un ciclo del vigilante (publico para poder probarlo con un reloj controlado).</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Tarea.</returns>
    public async Task EjecutarCicloAsync(CancellationToken ct = default)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        // Primero la proteccion y los avisos (el aviso del 100 % debe salir aunque el turno termine justo por esa cuota) y despues los temporizadores.
        await VigilarSwrAsync(ahora, ct).ConfigureAwait(false);
        await VigilarCuotasYRecordatoriosAsync(ahora, ct).ConfigureAwait(false);
        await _arbitro.ProcesarTemporizadoresAsync(ct).ConfigureAwait(false);

        if (ahora - _ultimaConexionAcumulada >= TimeSpan.FromSeconds(1))
        {
            _guardia.AcumularConexion(ahora - _ultimaConexionAcumulada);
            _ultimaConexionAcumulada = ahora;
        }

        if (_cola is not null && ahora - _ultimoVaciado >= TimeSpan.FromSeconds(1))
        {
            _ultimoVaciado = ahora;
            await _cola.VaciarAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer temporizador = new(Intervalo);
        try
        {
            while (await temporizador.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await EjecutarCicloAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger?.LogError(ex, "Fallo un ciclo del vigilante de la estacion compartida");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Parada ordenada.
        }
    }

    private async Task VigilarSwrAsync(DateTimeOffset ahora, CancellationToken ct)
    {
        string? titular = _arbitro.Estado.Titular;
        EstadoRadioActual? radio = _estadoRadio();
        if (titular is null || radio is null || !radio.Transmitiendo || radio.Swr <= 0 || _politica.Politica is not { } p)
        {
            return;
        }

        // Solo vigila la transmision de un tercero (el propietario es responsable de su propia radio).
        if (string.Equals(titular, p.PropietarioId, StringComparison.Ordinal))
        {
            return;
        }

        if (radio.Swr > p.UmbralSwr)
        {
            await _arbitro.ExpulsarAsync(titular, MotivoFinTurno.ProteccionSwr, ct).ConfigureAwait(false);
            await _coordinador.LiberarAsync(GuardiaTerceros.ClientePtt(titular), forzar: true, ct).ConfigureAwait(false);
            await _registro.AnotarAsync(p.EstacionId, new EventoActividad(TipoEventoEstacion.ProteccionSwr, titular, ahora, Frecuencia.DesdeHz(Math.Max(1, radio.FrecuenciaHz)).ObtenerBanda()?.ToString(), radio.Modo, radio.FrecuenciaHz, null, null,
                new Dictionary<string, string> { ["swr"] = radio.Swr.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), ["umbral"] = p.UmbralSwr.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) }), ct).ConfigureAwait(false);
            AvisoEmitido?.Invoke(this, new AvisoEstacionDto(titular, "proteccion_swr", null));
            AvisoEmitido?.Invoke(this, new AvisoEstacionDto(p.PropietarioId, "proteccion_swr", new Dictionary<string, string> { ["usuario"] = titular }));
        }
    }

    private async Task VigilarCuotasYRecordatoriosAsync(DateTimeOffset ahora, CancellationToken ct)
    {
        string? titular = _arbitro.Estado.Titular;
        if (titular is null || _politica.Politica is not { } p || string.Equals(titular, p.PropietarioId, StringComparison.Ordinal))
        {
            return;
        }

        MiembroEfectivo? m = _politica.ObtenerMiembro(titular);
        if (m is null)
        {
            return;
        }

        foreach (AvisoCuota aviso in _contadores.AvisosPendientes(titular, m.Limites.Cuotas, _politica.Zona))
        {
            AvisoEmitido?.Invoke(this, new AvisoEstacionDto(aviso.ActorId, aviso.Agotada ? "cuota_agotada" : "cuota_80", new Dictionary<string, string> { ["cuota"] = aviso.Cuota.Codigo, ["reinicio"] = aviso.Cuota.ReinicioEn.ToString("O") }));
            await _registro.AnotarAsync(p.EstacionId, new EventoActividad(aviso.Agotada ? TipoEventoEstacion.CuotaAgotada : TipoEventoEstacion.CuotaAviso, aviso.ActorId, ahora, Detalle: new Dictionary<string, string> { ["cuota"] = aviso.Cuota.Codigo }), ct).ConfigureAwait(false);
            if (aviso.Agotada)
            {
                AvisoEmitido?.Invoke(this, new AvisoEstacionDto(p.PropietarioId, "cuota_agotada", new Dictionary<string, string> { ["usuario"] = aviso.ActorId }));
            }
        }

        // Modo estricto: cada 10 minutos operando se recuerda que debe identificarse con el indicativo de la estacion.
        if (p.ModoEstricto)
        {
            if (!_ultimoRecordatorio.TryGetValue(titular, out DateTimeOffset ultimo))
            {
                _ultimoRecordatorio[titular] = ahora;
            }
            else if (ahora - ultimo >= RecordatorioIdentificacion)
            {
                _ultimoRecordatorio[titular] = ahora;
                AvisoEmitido?.Invoke(this, new AvisoEstacionDto(titular, "recordar_identificacion", null));
                await _registro.AnotarAsync(p.EstacionId, new EventoActividad(TipoEventoEstacion.IdentificacionRecordada, titular, ahora), ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Cuando alguien pierde el turno se reinicia su recordatorio y se cierra su tiempo de transmision.</summary>
    /// <param name="cambio">Cambio de turno.</param>
    public void AlCambiarElTurno(CambioTurno cambio)
    {
        ArgumentNullException.ThrowIfNull(cambio);
        if (!cambio.Concedido)
        {
            _ultimoRecordatorio.Remove(cambio.ActorId);
            _contadores.FinalizarTransmision(cambio.ActorId, _politica.Zona);
        }
        else
        {
            _ultimoRecordatorio[cambio.ActorId] = _reloj.GetUtcNow();
        }
    }
}
