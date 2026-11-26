using RadioAficionado.Aplicacion.ServiciosLinea;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Movil;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.Tests.ServiciosLinea;

/// <summary>Reloj manual: el tiempo solo avanza cuando la prueba lo ordena (los topes y ritmos se comprueban sin esperar).</summary>
public sealed class RelojManualServiciosLinea : TimeProvider
{
    private DateTimeOffset _ahora;

    /// <summary>Crea el reloj.</summary>
    /// <param name="inicio">Hora inicial (UTC).</param>
    public RelojManualServiciosLinea(DateTimeOffset? inicio = null)
    {
        _ahora = inicio ?? new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    }

    /// <summary>Avanza el reloj.</summary>
    /// <param name="t">Tiempo.</param>
    public void Avanzar(TimeSpan t) => _ahora += t;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _ahora;
}

/// <summary>Configuracion en memoria.</summary>
public sealed class ConfiguracionMemoria : IConfiguracionServiciosLinea
{
    /// <summary>Crea la configuracion.</summary>
    /// <param name="actual">Valores iniciales.</param>
    public ConfiguracionMemoria(AjustesServiciosLinea? actual = null)
    {
        Actual = actual ?? new AjustesServiciosLinea();
    }

    /// <inheritdoc />
    public AjustesServiciosLinea Actual { get; private set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GuardarAsync(AjustesServiciosLinea nueva, CancellationToken ct = default)
    {
        Actual = nueva.Clonar();
        return Task.FromResult(Actual.Normalizar());
    }
}

/// <summary>Cache en memoria.</summary>
public sealed class CacheMemoria : ICacheIndicativos
{
    private readonly Dictionary<string, EntradaCacheIndicativo> _datos = new();

    /// <summary>Entradas guardadas.</summary>
    public IReadOnlyCollection<EntradaCacheIndicativo> Todas => _datos.Values;

    /// <inheritdoc />
    public Task<EntradaCacheIndicativo?> ObtenerAsync(string indicativo, FuenteServicioLinea fuente, CancellationToken ct = default) =>
        Task.FromResult(_datos.TryGetValue(indicativo + "|" + fuente, out EntradaCacheIndicativo? e) ? e : null);

    /// <inheritdoc />
    public Task GuardarAsync(EntradaCacheIndicativo entrada, CancellationToken ct = default)
    {
        _datos[entrada.Indicativo + "|" + entrada.Fuente] = entrada;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<int> BorrarPorFuenteAsync(FuenteServicioLinea fuente, CancellationToken ct = default) => Task.FromResult(Quitar(e => e.Fuente == fuente));

    /// <inheritdoc />
    public Task<int> BorrarIndicativoAsync(string indicativo, CancellationToken ct = default) => Task.FromResult(Quitar(e => e.Indicativo == indicativo));

    /// <inheritdoc />
    public Task<int> VaciarAsync(CancellationToken ct = default) => Task.FromResult(Quitar(_ => true));

    /// <inheritdoc />
    public Task<IReadOnlyList<EntradaCacheIndicativo>> ListarVigentesAsync(DateTimeOffset ahora, int maximo, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<EntradaCacheIndicativo>>(_datos.Values.Where(e => !e.EsNegativo && e.CaducaEn > ahora).Take(maximo).ToList());

    private int Quitar(Func<EntradaCacheIndicativo, bool> c)
    {
        List<string> k = _datos.Where(p => c(p.Value)).Select(p => p.Key).ToList();
        k.ForEach(x => _datos.Remove(x));
        return k.Count;
    }
}

/// <summary>Copia local en memoria.</summary>
/// <typeparam name="T">Tipo.</typeparam>
public sealed class CopiaMemoria<T> : ICopiaLocal<T>
    where T : class
{
    private (T, DateTimeOffset)? _valor;

    /// <inheritdoc />
    public Task<(T Datos, DateTimeOffset GuardadoEn)?> CargarAsync(CancellationToken ct = default) => Task.FromResult<(T Datos, DateTimeOffset GuardadoEn)?>(_valor);

    /// <inheritdoc />
    public Task GuardarAsync(T datos, DateTimeOffset ahora, CancellationToken ct = default)
    {
        _valor = (datos, ahora);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task BorrarAsync(CancellationToken ct = default)
    {
        _valor = null;
        return Task.CompletedTask;
    }
}

/// <summary>Fuente de indicativos programable que cuenta las llamadas (servidor falso local: no hay red).</summary>
public sealed class FuenteIndicativosFalsa : IFuenteIndicativos, IFuenteConSesion
{
    private readonly Func<string, CancellationToken, Task<RespuestaFuente<DatosIndicativo>>> _responder;

    /// <summary>Crea la fuente.</summary>
    /// <param name="fuente">Fuente que simula.</param>
    /// <param name="responder">Respuesta por llamada.</param>
    public FuenteIndicativosFalsa(FuenteServicioLinea fuente, Func<string, CancellationToken, Task<RespuestaFuente<DatosIndicativo>>> responder)
    {
        Fuente = fuente;
        _responder = responder;
    }

    /// <inheritdoc />
    public FuenteServicioLinea Fuente { get; }

    /// <summary>Llamadas recibidas.</summary>
    public int Llamadas { get; private set; }

    /// <summary>Veces que se cerro la sesion.</summary>
    public int SesionesCerradas { get; private set; }

    /// <inheritdoc />
    public void CerrarSesion() => SesionesCerradas++;

    /// <inheritdoc />
    public Task<RespuestaFuente<DatosIndicativo>> ConsultarAsync(string indicativo, CancellationToken ct = default)
    {
        Llamadas++;
        return _responder(indicativo, ct);
    }

    /// <inheritdoc />
    public Task<RespuestaFuente<string>> ProbarAsync(CancellationToken ct = default) => Task.FromResult(new RespuestaFuente<string>(ResultadoFuente.Ok, "ok"));

    /// <summary>Fuente que siempre devuelve datos.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="nombre">Nombre devuelto.</param>
    /// <returns>Fuente.</returns>
    public static FuenteIndicativosFalsa Con(FuenteServicioLinea fuente, string nombre = "Ana") =>
        new(fuente, (i, _) => Task.FromResult(new RespuestaFuente<DatosIndicativo>(ResultadoFuente.Ok, new DatosIndicativo(i, nombre, "Madrid", "Spain", "IN80", 14, 37, null, null, null, null, "x", DateTimeOffset.UnixEpoch, false, "Calle Mayor 1", "a@b.es"))));

    /// <summary>Fuente que siempre devuelve el resultado indicado sin datos.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="resultado">Resultado.</param>
    /// <returns>Fuente.</returns>
    public static FuenteIndicativosFalsa Sin(FuenteServicioLinea fuente, ResultadoFuente resultado) =>
        new(fuente, (_, _) => Task.FromResult(RespuestaFuente<DatosIndicativo>.Sin(resultado, resultado.ToString())));
}

/// <summary>Notificador que anota lo que recibe.</summary>
public sealed class NotificadorRegistro : INotificador
{
    /// <summary>Crea el notificador.</summary>
    /// <param name="canal">Canal.</param>
    public NotificadorRegistro(CanalAlerta canal)
    {
        Canal = canal;
    }

    /// <inheritdoc />
    public CanalAlerta Canal { get; }

    /// <summary>Eventos recibidos con el indicador de contenido minimo.</summary>
    public List<(EventoNotificacion Evento, bool Minimo)> Recibidos { get; } = [];

    /// <inheritdoc />
    public Task<bool> NotificarAsync(EventoNotificacion evento, bool contenidoMinimo, CancellationToken ct = default)
    {
        Recibidos.Add((evento, contenidoMinimo));
        return Task.FromResult(true);
    }
}

/// <summary>Almacen de credenciales en memoria.</summary>
public sealed class AlmacenCredencialesMemoria : IAlmacenCredenciales
{
    private readonly Dictionary<string, string> _d = new();

    /// <summary>Numero de secretos.</summary>
    public int Cantidad => _d.Count;

    /// <inheritdoc />
    public Task GuardarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, string secreto, CancellationToken ct = default)
    {
        _d[$"{servicio}|{cuenta}|{nombreSecreto}"] = secreto;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<string?> ObtenerAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default) =>
        Task.FromResult(_d.TryGetValue($"{servicio}|{cuenta}|{nombreSecreto}", out string? v) ? v : null);

    /// <inheritdoc />
    public Task<bool> EliminarAsync(ServicioExterno servicio, string cuenta, string nombreSecreto, CancellationToken ct = default) =>
        Task.FromResult(_d.Remove($"{servicio}|{cuenta}|{nombreSecreto}"));
}

/// <summary>Puerta de salida controlable.</summary>
public sealed class PuertaFalsa : IPuertaDeSalida
{
    /// <summary>true para permitir todas las fuentes.</summary>
    public bool Abierta { get; set; } = true;

    /// <summary>Consultas de permiso recibidas.</summary>
    public int Consultas { get; private set; }

    /// <inheritdoc />
    public bool Permitida(FuenteServicioLinea fuente, out string motivo)
    {
        Consultas++;
        motivo = Abierta ? string.Empty : "servicio_no_activado";
        return Abierta;
    }
}

/// <summary>Conjunto de piezas comunes ya cableadas para las pruebas del bloque.</summary>
public sealed class BancoServiciosLinea
{
    /// <summary>Crea el banco.</summary>
    /// <param name="fuentes">Fuentes de indicativos.</param>
    /// <param name="configuracion">Configuracion inicial (por defecto QRZ y HamQTH activados).</param>
    /// <param name="intervaloMinimo">Intervalo minimo entre peticiones (por defecto 1 s).</param>
    public BancoServiciosLinea(IEnumerable<IFuenteIndicativos> fuentes, AjustesServiciosLinea? configuracion = null, TimeSpan? intervaloMinimo = null)
    {
        Reloj = new RelojManualServiciosLinea();
        AjustesServiciosLinea c = configuracion ?? new AjustesServiciosLinea();
        if (configuracion is null)
        {
            c.Activar(FuenteServicioLinea.Qrz, true);
            c.Activar(FuenteServicioLinea.HamQth, true);
        }

        Config = new ConfiguracionMemoria(c);
        Estado = new RegistroEstadoFuentes();
        Limitador = new LimitadorDeRitmo(Reloj, Estado, f => Config.Actual.TopeDe(f), intervaloMinimo);
        Circuito = new InterruptorDeCircuito(Reloj);
        Puerta = new PuertaDeSalida(Config);
        Cache = new CacheMemoria();
        Historial = new HistorialConsultas();
        Servicio = new ServicioConsultaIndicativos(Config, fuentes, Cache, Limitador, Circuito, Estado, Puerta, Reloj, Historial);
        Ejecutor = new EjecutorFuente(Puerta, Circuito, Limitador, Estado, Reloj);
    }

    /// <summary>Reloj.</summary>
    public RelojManualServiciosLinea Reloj { get; }

    /// <summary>Configuracion.</summary>
    public ConfiguracionMemoria Config { get; }

    /// <summary>Estado.</summary>
    public RegistroEstadoFuentes Estado { get; }

    /// <summary>Limitador.</summary>
    public LimitadorDeRitmo Limitador { get; }

    /// <summary>Circuito.</summary>
    public InterruptorDeCircuito Circuito { get; }

    /// <summary>Puerta real.</summary>
    public PuertaDeSalida Puerta { get; }

    /// <summary>Cache.</summary>
    public CacheMemoria Cache { get; }

    /// <summary>Historial.</summary>
    public HistorialConsultas Historial { get; }

    /// <summary>Servicio de consulta.</summary>
    public ServicioConsultaIndicativos Servicio { get; }

    /// <summary>Ejecutor.</summary>
    public EjecutorFuente Ejecutor { get; }
}
