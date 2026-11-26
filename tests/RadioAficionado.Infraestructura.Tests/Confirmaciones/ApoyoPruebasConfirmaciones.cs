using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Confirmaciones;
using RadioAficionado.Infraestructura.Persistencia;

namespace RadioAficionado.Infraestructura.Tests.Confirmaciones;

/// <summary>
/// Contexto EF sobre SQLite en memoria con el esquema real del modelo (incluye índices y CHECK).
/// </summary>
internal sealed class ContextoSqliteEnMemoria : IDisposable
{
    private readonly SqliteConnection _conexion;

    public ContextoRadioAficionado Contexto { get; }

    /// <summary>Lectura sin seguimiento de los registros de confirmación (refleja lo realmente guardado).</summary>
    public IQueryable<RadioAficionado.Dominio.Confirmaciones.RegistroConfirmacion> Registros => Contexto.RegistrosConfirmacion.AsNoTracking();

    public ContextoSqliteEnMemoria()
    {
        _conexion = new SqliteConnection("DataSource=:memory:");
        _conexion.Open();
        DbContextOptions<ContextoRadioAficionado> opciones = new DbContextOptionsBuilder<ContextoRadioAficionado>()
            .UseSqlite(_conexion)
            .Options;
        Contexto = new ContextoRadioAficionado(opciones);
        Contexto.Database.EnsureCreated();
    }

    /// <summary>Crea otro contexto sobre la misma base (simula otra petición con otro ámbito).</summary>
    public ContextoRadioAficionado NuevoContexto()
    {
        DbContextOptions<ContextoRadioAficionado> opciones = new DbContextOptionsBuilder<ContextoRadioAficionado>()
            .UseSqlite(_conexion)
            .Options;
        return new ContextoRadioAficionado(opciones);
    }

    public async Task<Qso> AgregarQsoAsync(string propio, string contacto, double mhz, ModoOperacion modo, string horaIso)
    {
        Qso qso = ApoyoQso.Crear(propio, contacto, mhz, modo, horaIso);
        Contexto.Qsos.Add(qso);
        await Contexto.SaveChangesAsync();
        return qso;
    }

    public void Dispose()
    {
        Contexto.Dispose();
        _conexion.Dispose();
    }
}

/// <summary>Fábrica de contactos de prueba.</summary>
internal static class ApoyoQso
{
    public static Qso Crear(string propio, string contacto, double mhz, ModoOperacion modo, string horaIso)
    {
        return Qso.Crear(
            new Indicativo(propio),
            new Indicativo(contacto),
            DateTimeOffset.Parse(horaIso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
            Frecuencia.DesdeMHz(mhz),
            modo,
            "59");
    }
}

/// <summary>Reloj controlable para probar pausas y fechas.</summary>
internal sealed class TiempoFalso : TimeProvider
{
    private DateTimeOffset _ahora;

    public TiempoFalso(DateTimeOffset ahora)
    {
        _ahora = ahora;
    }

    public override DateTimeOffset GetUtcNow() => _ahora;

    public void Avanzar(TimeSpan tiempo)
    {
        _ahora = _ahora.Add(tiempo);
    }
}

/// <summary>Ejecutor de procesos falso: ejecuta una función en lugar de lanzar un proceso real.</summary>
internal sealed class EjecutorFalso : IEjecutorProcesos
{
    private readonly Func<string, IReadOnlyList<string>, ResultadoProceso> _manejador;

    public List<(string Ejecutable, IReadOnlyList<string> Argumentos, string? Carpeta, TimeSpan Tiempo)> Llamadas { get; } = new();

    public EjecutorFalso(Func<string, IReadOnlyList<string>, ResultadoProceso> manejador)
    {
        _manejador = manejador;
    }

    public Task<ResultadoProceso> EjecutarAsync(
        string ejecutable,
        IReadOnlyList<string> argumentos,
        string? carpetaTrabajo,
        TimeSpan tiempoMaximo,
        CancellationToken ct = default)
    {
        Llamadas.Add((ejecutable, argumentos, carpetaTrabajo, tiempoMaximo));
        return Task.FromResult(_manejador(ejecutable, argumentos));
    }
}

/// <summary>Manejador HTTP falso que registra las peticiones y devuelve respuestas programadas.</summary>
internal sealed class ManejadorHttpFalso : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _respuesta;

    public List<HttpRequestMessage> Peticiones { get; } = new();

    public List<byte[]> Cuerpos { get; } = new();

    public ManejadorHttpFalso(Func<HttpRequestMessage, HttpResponseMessage> respuesta)
    {
        _respuesta = respuesta;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Peticiones.Add(request);
        Cuerpos.Add(request.Content is null ? Array.Empty<byte>() : await request.Content.ReadAsByteArrayAsync(cancellationToken));
        return _respuesta(request);
    }
}

/// <summary>Proveedor de registro que captura todos los mensajes formateados.</summary>
internal sealed class RegistroCapturado : ILoggerProvider
{
    private readonly List<string> _mensajes = new();

    public IReadOnlyList<string> Mensajes
    {
        get
        {
            lock (_mensajes)
            {
                return _mensajes.ToList();
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new Registrador(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class Registrador : ILogger
    {
        private readonly RegistroCapturado _padre;
        private readonly string _categoria;

        public Registrador(RegistroCapturado padre, string categoria)
        {
            _padre = padre;
            _categoria = categoria;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            string texto = $"{_categoria}: {formatter(state, exception)} {exception}";
            lock (_padre._mensajes)
            {
                _padre._mensajes.Add(texto);
            }
        }
    }
}
