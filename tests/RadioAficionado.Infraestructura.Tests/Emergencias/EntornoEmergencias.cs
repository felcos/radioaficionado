using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;
using RadioAficionado.Infraestructura.Emergencias;
using RadioAficionado.Infraestructura.Emergencias.Persistencia;
using RadioAficionado.Infraestructura.Seguridad;
using RadioAficionado.Infraestructura.Sqlite;

namespace RadioAficionado.Infraestructura.Tests.Emergencias;

/// <summary>Reloj controlable.</summary>
public sealed class RelojDePrueba : TimeProvider
{
    private DateTimeOffset _ahora;

    /// <summary>Crea el reloj.</summary>
    /// <param name="inicio">Instante inicial.</param>
    public RelojDePrueba(DateTimeOffset inicio)
    {
        _ahora = inicio;
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _ahora;

    /// <summary>Avanza el reloj.</summary>
    /// <param name="intervalo">Intervalo.</param>
    public void Avanzar(TimeSpan intervalo)
    {
        _ahora += intervalo;
    }
}

/// <summary>Configuracion en memoria para las pruebas.</summary>
public sealed class ConfiguracionDePrueba : IConfiguracionEmergencias
{
    private static readonly JsonSerializerOptions _opciones = new() { PropertyNameCaseInsensitive = true };
    private ConfiguracionEmergencias _actual = new();

    /// <inheritdoc />
    public ConfiguracionEmergencias Actual => _actual;

    /// <inheritdoc />
    public ConfiguracionEmergencias Copiar() => JsonSerializer.Deserialize<ConfiguracionEmergencias>(JsonSerializer.Serialize(_actual, _opciones), _opciones)!;

    /// <inheritdoc />
    public IReadOnlyList<string> Guardar(ConfiguracionEmergencias configuracion)
    {
        _actual = configuracion;
        return [];
    }
}

/// <summary>Canal automatico de prueba en memoria: se puede dejar no disponible, hacer fallar y marcar como entregado.</summary>
public sealed class CanalDePrueba : ICanalDeEnvio
{
    private readonly Dictionary<string, EstadoEntregaCanal> _estados = new();
    private int _numero;

    /// <summary>Crea el canal.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="real">Si es un canal real.</param>
    public CanalDePrueba(string id = "winlink", bool real = true)
    {
        Id = id;
        EsReal = real;
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public TipoCanalEnvio Tipo => TipoCanalEnvio.Automatico;

    /// <inheritdoc />
    public bool EsReal { get; }

    /// <summary>Si el canal esta disponible.</summary>
    public bool Disponible { get; set; } = true;

    /// <summary>Si los envios fallan.</summary>
    public bool Falla { get; set; }

    /// <summary>Mensajes (identificadores) que el canal acepto, con repeticiones.</summary>
    public List<Guid> Enviados { get; } = [];

    /// <inheritdoc />
    public Task<DisponibilidadCanal> ConsultarDisponibilidadAsync(CancellationToken ct = default)
        => Task.FromResult(Disponible ? new DisponibilidadCanal(true) : new DisponibilidadCanal(false, "sin_pasarela", "configurar"));

    /// <inheritdoc />
    public Task<ResultadoEnvioCanal> EnviarAsync(SolicitudEnvioCanal solicitud, CancellationToken ct = default)
    {
        if (Falla)
        {
            return Task.FromResult(new ResultadoEnvioCanal(ResultadoEnvio.Fallo, Motivo: "fallo_canal"));
        }

        Enviados.Add(solicitud.Mensaje.Id);
        string referencia = Id + "-" + (++_numero);
        _estados[referencia] = EstadoEntregaCanal.EnCurso;
        return Task.FromResult(new ResultadoEnvioCanal(ResultadoEnvio.Aceptado, Referencia: referencia));
    }

    /// <inheritdoc />
    public Task<EstadoEntregaCanal> ConfirmarAsync(string referencia, CancellationToken ct = default)
        => Task.FromResult(_estados.TryGetValue(referencia, out EstadoEntregaCanal e) ? e : EstadoEntregaCanal.Desconocido);

    /// <summary>Marca todo lo enviado como entregado (o fallido).</summary>
    /// <param name="estado">Estado nuevo.</param>
    public void MarcarTodo(EstadoEntregaCanal estado)
    {
        foreach (string clave in _estados.Keys.ToList())
        {
            _estados[clave] = estado;
        }
    }
}

/// <summary>Modulo de emergencias real sobre SQLite en una carpeta temporal (con migraciones y cifrado local) para las pruebas.</summary>
public sealed class EntornoEmergencias : IDisposable
{
    private readonly ServiceProvider _servicios;

    /// <summary>Crea el entorno en una carpeta temporal nueva (o en la indicada, para simular un reinicio).</summary>
    /// <param name="carpeta">Carpeta existente (opcional).</param>
    /// <param name="canales">Canales a registrar en la cola (por defecto uno de prueba llamado winlink).</param>
    public EntornoEmergencias(string? carpeta = null, IEnumerable<ICanalDeEnvio>? canales = null)
    {
        Carpeta = carpeta ?? Path.Combine(Path.GetTempPath(), "ra-emg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Carpeta);
        RutaBaseDatos = Path.Combine(Carpeta, "emergencias.db");
        Protector = new ProtectorDatosLocales(Path.Combine(Carpeta, "seguridad"));
        ServiceCollection coleccion = new();
        coleccion.AgregarEmergenciasSqlite(RutaBaseDatos);
        _servicios = coleccion.BuildServiceProvider();
        Fabrica = _servicios.GetRequiredService<IDbContextFactory<ContextoEmergencias>>();
        using (ContextoEmergencias contexto = Fabrica.CreateDbContext())
        {
            contexto.Database.Migrate();
        }

        Reloj = new RelojDePrueba(new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero));
        Configuracion = new ConfiguracionDePrueba();
        Repositorio = new RepositorioEmergencias(Fabrica, new CifradorEmergencias(Protector));
        Formularios = new ServicioFormularios(Repositorio);
        Formularios.SembrarFabricaAsync().GetAwaiter().GetResult();
        Mensajes = new ServicioMensajesEmergencia(Repositorio, Formularios, Configuracion, Reloj);
        Red = new ServicioRedEmergencia(Repositorio, Configuracion, null, Reloj);
        Canal = new CanalDePrueba();
        Cola = new ColaMensajes(Repositorio, Formularios, canales ?? [Canal], Configuracion, Reloj);
        Retencion = new ServicioRetencion(Repositorio, Configuracion, Reloj);
        Configuracion.Actual.CanalesActivos["winlink"] = true;
    }

    /// <summary>Carpeta temporal.</summary>
    public string Carpeta { get; }

    /// <summary>Ruta del fichero de base de datos.</summary>
    public string RutaBaseDatos { get; }

    /// <summary>Protector local.</summary>
    public ProtectorDatosLocales Protector { get; }

    /// <summary>Fabrica de contextos.</summary>
    public IDbContextFactory<ContextoEmergencias> Fabrica { get; }

    /// <summary>Reloj.</summary>
    public RelojDePrueba Reloj { get; }

    /// <summary>Configuracion.</summary>
    public ConfiguracionDePrueba Configuracion { get; }

    /// <summary>Repositorio.</summary>
    public RepositorioEmergencias Repositorio { get; }

    /// <summary>Formularios.</summary>
    public ServicioFormularios Formularios { get; }

    /// <summary>Mensajes.</summary>
    public ServicioMensajesEmergencia Mensajes { get; }

    /// <summary>Red.</summary>
    public ServicioRedEmergencia Red { get; }

    /// <summary>Canal automatico de prueba.</summary>
    public CanalDePrueba Canal { get; }

    /// <summary>Cola.</summary>
    public ColaMensajes Cola { get; }

    /// <summary>Retencion.</summary>
    public ServicioRetencion Retencion { get; }

    /// <summary>Campos validos de un ICS-213.</summary>
    /// <param name="asunto">Asunto.</param>
    /// <returns>Campos.</returns>
    public static Dictionary<string, string> CamposIcs213(string asunto = "Necesitamos agua")
    {
        return new Dictionary<string, string>
        {
            ["incidente"] = "Riada",
            ["para"] = "Mando",
            ["de"] = "Puesto 3",
            ["asunto"] = asunto,
            ["fecha"] = "2026-11-25",
            ["hora"] = "10:00",
            ["mensaje"] = "Agua potable para 40 personas",
            ["aprobado_por"] = "J. Perez"
        };
    }

    /// <summary>Crea un mensaje ICS-213 listo para enviar (en la cola, pendiente).</summary>
    /// <param name="asunto">Asunto.</param>
    /// <returns>Mensaje pendiente.</returns>
    public async Task<MensajeEmergencia> CrearPendienteAsync(string asunto = "Necesitamos agua")
    {
        MensajeEmergencia borrador = await Mensajes.GuardarBorradorAsync(null, "ICS-213", CamposIcs213(asunto));
        return await Mensajes.PonerListoAsync(borrador.Id);
    }

    /// <summary>Lee TODOS los ficheros de la base de datos (principal, WAL y memoria compartida) como texto latino para buscar contenido legible.</summary>
    /// <returns>Contenido.</returns>
    public string LeerBaseDeDatosEnBruto()
    {
        SqliteConnection.ClearAllPools();
        System.Text.StringBuilder texto = new();
        foreach (string fichero in Directory.GetFiles(Carpeta, "emergencias.db*"))
        {
            using FileStream flujo = new(fichero, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using MemoryStream memoria = new();
            flujo.CopyTo(memoria);
            texto.Append(System.Text.Encoding.Latin1.GetString(memoria.ToArray()));
        }

        return texto.ToString();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _servicios.Dispose();
        Protector.Dispose();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Carpeta, true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }
}
