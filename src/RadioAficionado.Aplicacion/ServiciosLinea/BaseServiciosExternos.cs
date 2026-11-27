using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.ServiciosLinea;

namespace RadioAficionado.Aplicacion.ServiciosLinea;

/// <summary>Quita de un mensaje todo lo que pueda contener credenciales o direcciones con parametros (Art. 6).</summary>
public static partial class SanitizadorMensajes
{
    [GeneratedRegex("https?://\\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PatronUrl();

    [GeneratedRegex("(password|passwd|pass|pwd|token|key|secret|session_id|session|u|p|id|s)=[^\\s;&]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PatronParametro();

    /// <summary>Limpia y recorta un mensaje.</summary>
    /// <param name="texto">Texto original.</param>
    /// <returns>Texto sin URL ni parametros sensibles, de 200 caracteres como mucho.</returns>
    public static string Limpiar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        string s = PatronUrl().Replace(texto, "[url]");
        s = PatronParametro().Replace(s, "$1=[oculto]");
        return s.Length > 200 ? s[..200] : s;
    }
}

/// <summary>Decision del limitador de ritmo.</summary>
public enum DecisionLimite
{
    /// <summary>La peticion puede salir ahora (ya contabilizada).</summary>
    Permitido,

    /// <summary>Debe esperar (ritmo por segundo o aviso del servicio).</summary>
    Esperar,

    /// <summary>Tope diario alcanzado: solo cache.</summary>
    TopeDiario
}

/// <summary>Resultado de pedir paso al limitador.</summary>
/// <param name="Decision">Decision.</param>
/// <param name="Espera">Espera necesaria (si Esperar).</param>
/// <param name="ReinicioEn">Hora UTC de reinicio del tope (si TopeDiario).</param>
public readonly record struct ResultadoLimite(DecisionLimite Decision, TimeSpan Espera, DateTimeOffset? ReinicioEn);

/// <summary>Instantanea del estado de una fuente (panel de estado y transparencia).</summary>
/// <param name="Fuente">Fuente.</param>
/// <param name="UltimoExito">Ultimo exito.</param>
/// <param name="UltimoError">Ultimo error.</param>
/// <param name="MensajeError">Mensaje sin datos sensibles.</param>
/// <param name="PeticionesHoy">Peticiones del dia UTC.</param>
/// <param name="FechaContador">Dia del contador (yyyy-MM-dd UTC).</param>
/// <param name="FormatoNoReconocido">true si se dejo de insistir por formato desconocido.</param>
/// <param name="RelojDesfasado">true si la hora local difiere mas de 2 minutos de la del servicio.</param>
/// <param name="DesfaseSegundos">Diferencia medida.</param>
public sealed record InstantaneaFuente(
    FuenteServicioLinea Fuente,
    DateTimeOffset? UltimoExito,
    DateTimeOffset? UltimoError,
    string? MensajeError,
    int PeticionesHoy,
    string FechaContador,
    bool FormatoNoReconocido,
    bool RelojDesfasado,
    int DesfaseSegundos);

/// <summary>Estado y contadores por fuente (ultimo exito y error, uso del dia, reloj).</summary>
public interface IEstadoFuentes
{
    /// <summary>Peticiones del dia UTC de la fuente.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ahora">Hora actual.</param>
    /// <returns>Contador.</returns>
    int PeticionesHoy(FuenteServicioLinea fuente, DateTimeOffset ahora);

    /// <summary>Suma una peticion al contador del dia.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ahora">Hora actual.</param>
    void SumarPeticion(FuenteServicioLinea fuente, DateTimeOffset ahora);

    /// <summary>Anota un exito.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ahora">Hora.</param>
    void RegistrarExito(FuenteServicioLinea fuente, DateTimeOffset ahora);

    /// <summary>Anota un error (el mensaje se sanea).</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ahora">Hora.</param>
    /// <param name="mensaje">Mensaje.</param>
    void RegistrarError(FuenteServicioLinea fuente, DateTimeOffset ahora, string? mensaje);

    /// <summary>Anota la hora que indica el servicio para detectar un reloj desfasado.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="fechaServidor">Hora del servidor.</param>
    /// <param name="ahora">Hora local.</param>
    void RegistrarFechaServidor(FuenteServicioLinea fuente, DateTimeOffset fechaServidor, DateTimeOffset ahora);

    /// <summary>Marca o desmarca el formato no reconocido.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="noReconocido">Valor.</param>
    void MarcarFormatoNoReconocido(FuenteServicioLinea fuente, bool noReconocido);

    /// <summary>Instantanea de una fuente.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="ahora">Hora actual.</param>
    /// <returns>Instantanea.</returns>
    InstantaneaFuente Instantanea(FuenteServicioLinea fuente, DateTimeOffset ahora);
}

/// <summary>Implementacion en memoria de <see cref="IEstadoFuentes"/> (segura entre hilos).</summary>
public sealed class RegistroEstadoFuentes : IEstadoFuentes
{
    /// <summary>Diferencia maxima tolerada entre el reloj local y el del servicio.</summary>
    public static readonly TimeSpan DesfaseMaximo = TimeSpan.FromMinutes(2);

    private sealed class Entrada
    {
        /// <summary>Instante del ultimo exito.</summary>
        public DateTimeOffset? UltimoExito;
        /// <summary>Instante del ultimo error.</summary>
        public DateTimeOffset? UltimoError;
        /// <summary>Mensaje del ultimo error.</summary>
        public string? Mensaje;
        /// <summary>Peticiones realizadas en el dia en curso.</summary>
        public int Peticiones;
        /// <summary>Dia (texto) al que corresponde el contador de peticiones.</summary>
        public string Dia = string.Empty;
        /// <summary>Indica si la ultima respuesta del servicio tenia un formato no reconocido.</summary>
        public bool Formato;
        /// <summary>Desfase del reloj del servicio respecto al local, en segundos.</summary>
        public int DesfaseSegundos;
        /// <summary>Indica si el reloj del servicio esta desfasado.</summary>
        public bool Desfasado;
    }

    private readonly ConcurrentDictionary<FuenteServicioLinea, Entrada> _entradas = new();

    private static string Dia(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private Entrada Obtener(FuenteServicioLinea f) => _entradas.GetOrAdd(f, _ => new Entrada());

    /// <inheritdoc />
    public int PeticionesHoy(FuenteServicioLinea fuente, DateTimeOffset ahora)
    {
        Entrada e = Obtener(fuente);
        lock (e)
        {
            return e.Dia == Dia(ahora) ? e.Peticiones : 0;
        }
    }

    /// <inheritdoc />
    public void SumarPeticion(FuenteServicioLinea fuente, DateTimeOffset ahora)
    {
        Entrada e = Obtener(fuente);
        lock (e)
        {
            string d = Dia(ahora);
            if (e.Dia != d)
            {
                e.Dia = d;
                e.Peticiones = 0;
            }

            e.Peticiones++;
        }
    }

    /// <inheritdoc />
    public void RegistrarExito(FuenteServicioLinea fuente, DateTimeOffset ahora)
    {
        Entrada e = Obtener(fuente);
        lock (e)
        {
            e.UltimoExito = ahora;
        }
    }

    /// <inheritdoc />
    public void RegistrarError(FuenteServicioLinea fuente, DateTimeOffset ahora, string? mensaje)
    {
        Entrada e = Obtener(fuente);
        lock (e)
        {
            e.UltimoError = ahora;
            e.Mensaje = SanitizadorMensajes.Limpiar(mensaje);
        }
    }

    /// <inheritdoc />
    public void RegistrarFechaServidor(FuenteServicioLinea fuente, DateTimeOffset fechaServidor, DateTimeOffset ahora)
    {
        Entrada e = Obtener(fuente);
        lock (e)
        {
            TimeSpan dif = ahora - fechaServidor;
            e.DesfaseSegundos = (int)dif.TotalSeconds;
            e.Desfasado = dif.Duration() > DesfaseMaximo;
        }
    }

    /// <inheritdoc />
    public void MarcarFormatoNoReconocido(FuenteServicioLinea fuente, bool noReconocido)
    {
        Entrada e = Obtener(fuente);
        lock (e)
        {
            e.Formato = noReconocido;
        }
    }

    /// <inheritdoc />
    public InstantaneaFuente Instantanea(FuenteServicioLinea fuente, DateTimeOffset ahora)
    {
        Entrada e = Obtener(fuente);
        lock (e)
        {
            int n = e.Dia == Dia(ahora) ? e.Peticiones : 0;
            return new InstantaneaFuente(fuente, e.UltimoExito, e.UltimoError, e.Mensaje, n, e.Dia, e.Formato, e.Desfasado, e.DesfaseSegundos);
        }
    }
}

/// <summary>
/// Limita el ritmo (1 peticion por segundo por defecto) y el volumen diario por fuente, respetando los avisos de espera del servicio.
/// Usa <see cref="TimeProvider"/> para poder probarlo con un reloj simulado.
/// </summary>
public sealed class LimitadorDeRitmo
{
    private sealed class Estado
    {
        /// <summary>Instante de la ultima peticion.</summary>
        public DateTimeOffset UltimaPeticion = DateTimeOffset.MinValue;
        /// <summary>Instante hasta el que el servicio esta bloqueado.</summary>
        public DateTimeOffset BloqueadoHasta = DateTimeOffset.MinValue;
    }

    private readonly TimeProvider _reloj;
    private readonly IEstadoFuentes _estado;
    private readonly Func<FuenteServicioLinea, int> _topeDe;
    private readonly TimeSpan _intervalo;
    private readonly ConcurrentDictionary<FuenteServicioLinea, Estado> _fuentes = new();

    /// <summary>Crea el limitador.</summary>
    /// <param name="reloj">Reloj.</param>
    /// <param name="estado">Contadores diarios.</param>
    /// <param name="topeDe">Funcion que da el tope diario de una fuente.</param>
    /// <param name="intervaloMinimo">Intervalo minimo entre peticiones (1 s por defecto).</param>
    public LimitadorDeRitmo(TimeProvider reloj, IEstadoFuentes estado, Func<FuenteServicioLinea, int> topeDe, TimeSpan? intervaloMinimo = null)
    {
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _estado = estado ?? throw new ArgumentNullException(nameof(estado));
        _topeDe = topeDe ?? throw new ArgumentNullException(nameof(topeDe));
        _intervalo = intervaloMinimo ?? TimeSpan.FromSeconds(1);
    }

    /// <summary>Pide paso sin esperar. Si se permite, la peticion queda contabilizada.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>Decision.</returns>
    public ResultadoLimite Intentar(FuenteServicioLinea fuente)
    {
        DateTimeOffset ahora = _reloj.GetUtcNow();
        Estado e = _fuentes.GetOrAdd(fuente, _ => new Estado());
        lock (e)
        {
            if (_estado.PeticionesHoy(fuente, ahora) >= _topeDe(fuente))
            {
                DateTimeOffset reinicio = new(ahora.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
                return new ResultadoLimite(DecisionLimite.TopeDiario, reinicio - ahora, reinicio);
            }

            if (e.BloqueadoHasta > ahora)
            {
                return new ResultadoLimite(DecisionLimite.Esperar, e.BloqueadoHasta - ahora, null);
            }

            DateTimeOffset proxima = e.UltimaPeticion + _intervalo;
            if (ahora < proxima)
            {
                return new ResultadoLimite(DecisionLimite.Esperar, proxima - ahora, null);
            }

            e.UltimaPeticion = ahora;
            _estado.SumarPeticion(fuente, ahora);
            return new ResultadoLimite(DecisionLimite.Permitido, TimeSpan.Zero, null);
        }
    }

    /// <summary>Pide paso esperando hasta <paramref name="esperaMaxima"/>; si hace falta mas, rechaza sin salir al servicio.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="esperaMaxima">Espera maxima aceptable.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Decision final.</returns>
    public async Task<ResultadoLimite> AdquirirAsync(FuenteServicioLinea fuente, TimeSpan esperaMaxima, CancellationToken ct = default)
    {
        ResultadoLimite r = Intentar(fuente);
        if (r.Decision != DecisionLimite.Esperar)
        {
            return r;
        }

        if (r.Espera > esperaMaxima)
        {
            return r;
        }

        await Task.Delay(r.Espera, _reloj, ct).ConfigureAwait(false);
        return Intentar(fuente);
    }

    /// <summary>Respeta un aviso de limite del servicio (Retry-After): ninguna peticion sale antes.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <param name="espera">Tiempo indicado.</param>
    public void RegistrarEspera(FuenteServicioLinea fuente, TimeSpan espera)
    {
        Estado e = _fuentes.GetOrAdd(fuente, _ => new Estado());
        DateTimeOffset hasta = _reloj.GetUtcNow() + espera;
        lock (e)
        {
            if (hasta > e.BloqueadoHasta)
            {
                e.BloqueadoHasta = hasta;
            }
        }
    }
}

/// <summary>Estado de un circuito.</summary>
/// <param name="Abierto">true si la fuente esta pausada.</param>
/// <param name="FallosSeguidos">Fallos consecutivos.</param>
/// <param name="ReintentoEn">Cuando se reintenta.</param>
/// <param name="FormatoBloqueado">true si se dejo de insistir por formato desconocido.</param>
public sealed record EstadoCircuito(bool Abierto, int FallosSeguidos, DateTimeOffset? ReintentoEn, bool FormatoBloqueado);

/// <summary>Pausa una fuente tras fallos seguidos y la reintenta con espera creciente (1 min, 2, 4... hasta 1 h).</summary>
public sealed class InterruptorDeCircuito
{
    private sealed class Circuito
    {
        /// <summary>Fallos consecutivos acumulados.</summary>
        public int Fallos;
        /// <summary>Veces que se ha abierto el cortacircuitos.</summary>
        public int Aperturas;
        /// <summary>Instante hasta el que el cortacircuitos permanece abierto.</summary>
        public DateTimeOffset AbiertoHasta = DateTimeOffset.MinValue;
        /// <summary>Indica si el circuito esta abierto por un formato de respuesta no reconocido (no se rearma solo por tiempo).</summary>
        public bool Formato;
    }

    private readonly TimeProvider _reloj;
    private readonly int _umbral;
    private readonly TimeSpan _espera;
    private readonly TimeSpan _maxima;
    private readonly ConcurrentDictionary<FuenteServicioLinea, Circuito> _circuitos = new();

    /// <summary>Crea el interruptor.</summary>
    /// <param name="reloj">Reloj.</param>
    /// <param name="umbral">Fallos seguidos que lo abren (5).</param>
    /// <param name="esperaBase">Primera espera (1 minuto).</param>
    /// <param name="esperaMaxima">Espera maxima (1 hora).</param>
    public InterruptorDeCircuito(TimeProvider reloj, int umbral = 5, TimeSpan? esperaBase = null, TimeSpan? esperaMaxima = null)
    {
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _umbral = umbral;
        _espera = esperaBase ?? TimeSpan.FromMinutes(1);
        _maxima = esperaMaxima ?? TimeSpan.FromHours(1);
    }

    private Circuito Obtener(FuenteServicioLinea f) => _circuitos.GetOrAdd(f, _ => new Circuito());

    /// <summary>Indica si se puede usar la fuente (pasado el plazo se permite una prueba).</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>true si puede salir una peticion.</returns>
    public bool Permitido(FuenteServicioLinea fuente)
    {
        Circuito c = Obtener(fuente);
        lock (c)
        {
            return !c.Formato && c.AbiertoHasta <= _reloj.GetUtcNow();
        }
    }

    /// <summary>Anota un exito: cierra el circuito.</summary>
    /// <param name="fuente">Fuente.</param>
    public void RegistrarExito(FuenteServicioLinea fuente)
    {
        Circuito c = Obtener(fuente);
        lock (c)
        {
            c.Fallos = 0;
            c.Aperturas = 0;
            c.AbiertoHasta = DateTimeOffset.MinValue;
        }
    }

    /// <summary>Anota un fallo; al llegar al umbral se abre con espera creciente.</summary>
    /// <param name="fuente">Fuente.</param>
    public void RegistrarFallo(FuenteServicioLinea fuente)
    {
        Circuito c = Obtener(fuente);
        lock (c)
        {
            c.Fallos++;
            if (c.Fallos >= _umbral)
            {
                c.Aperturas++;
                double factor = Math.Pow(2, Math.Min(c.Aperturas - 1, 20));
                TimeSpan espera = TimeSpan.FromTicks((long)Math.Min(_espera.Ticks * factor, _maxima.Ticks));
                c.AbiertoHasta = _reloj.GetUtcNow() + espera;
            }
        }
    }

    /// <summary>Deja de usar la fuente hasta nuevo arranque o prueba manual (formato no reconocido).</summary>
    /// <param name="fuente">Fuente.</param>
    public void MarcarFormatoNoReconocido(FuenteServicioLinea fuente)
    {
        Circuito c = Obtener(fuente);
        lock (c)
        {
            c.Formato = true;
        }
    }

    /// <summary>Reinicia el circuito (prueba manual).</summary>
    /// <param name="fuente">Fuente.</param>
    public void Reiniciar(FuenteServicioLinea fuente)
    {
        Circuito c = Obtener(fuente);
        lock (c)
        {
            c.Fallos = 0;
            c.Aperturas = 0;
            c.AbiertoHasta = DateTimeOffset.MinValue;
            c.Formato = false;
        }
    }

    /// <summary>Estado actual del circuito.</summary>
    /// <param name="fuente">Fuente.</param>
    /// <returns>Estado.</returns>
    public EstadoCircuito Estado(FuenteServicioLinea fuente)
    {
        Circuito c = Obtener(fuente);
        lock (c)
        {
            bool abierto = c.AbiertoHasta > _reloj.GetUtcNow();
            return new EstadoCircuito(abierto || c.Formato, c.Fallos, abierto ? c.AbiertoHasta : null, c.Formato);
        }
    }
}

/// <summary>Puerta de salida: una fuente solo sale si esta activada, sin modo sin conexion y fuera de la demo.</summary>
public sealed class PuertaDeSalida : IPuertaDeSalida
{
    private readonly IConfiguracionServiciosLinea _configuracion;
    private readonly IServicioModoDemo? _demo;

    /// <summary>Crea la puerta.</summary>
    /// <param name="configuracion">Configuracion.</param>
    /// <param name="demo">Conmutador del modo demo (opcional).</param>
    public PuertaDeSalida(IConfiguracionServiciosLinea configuracion, IServicioModoDemo? demo = null)
    {
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _demo = demo;
    }

    /// <inheritdoc />
    public bool Permitida(FuenteServicioLinea fuente, out string motivo)
    {
        AjustesServiciosLinea c = _configuracion.Actual;
        if (_demo is not null && _demo.EsSimulado)
        {
            motivo = "modo_demo";
            return false;
        }

        if (c.ModoSinConexion)
        {
            motivo = "modo_sin_conexion";
            return false;
        }

        if (!c.EstaActiva(fuente))
        {
            motivo = "servicio_no_activado";
            return false;
        }

        motivo = string.Empty;
        return true;
    }
}
