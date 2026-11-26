using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadioAficionado.PruebasHardware.Modelo;

/// <summary>Resultado de una prueba. "No probada" nunca cuenta como superada.</summary>
public enum EstadoPrueba
{
    /// <summary>La prueba se ejecuto y cumple lo esperado.</summary>
    Superada = 0,

    /// <summary>La prueba se ejecuto y no cumple.</summary>
    Fallada = 1,

    /// <summary>No se pudo ejecutar (sin hardware, sin orden, sin datos): queda pendiente.</summary>
    NoProbada = 2,

    /// <summary>El usuario o la seguridad la cancelo (sin confirmacion, sin permiso o cancelada a medias).</summary>
    Cancelada = 3
}

/// <summary>Una medida con nombre, valor y unidad (latencia en ms, muestras perdidas, desviacion en ppm...).</summary>
/// <param name="Nombre">Nombre de la medida.</param>
/// <param name="Valor">Valor numerico.</param>
/// <param name="Unidad">Unidad (ms, ppm, muestras, s...).</param>
public sealed record Medida(string Nombre, double Valor, string Unidad);

/// <summary>Resultado persistido de una prueba (un JSON por prueba; ver el modelo de datos del PRP).</summary>
/// <param name="Id">Identificador estable (por ejemplo HW-RIG-03).</param>
/// <param name="Estado">Resultado.</param>
/// <param name="Fecha">Momento en formato ISO "O".</param>
/// <param name="VersionApp">Version de la herramienta y de los componentes.</param>
/// <param name="Sistema">Sistema operativo y arquitectura.</param>
/// <param name="Medidas">Medidas tomadas.</param>
/// <param name="Ajustes">Ajustes no secretos usados.</param>
/// <param name="Nota">Comentario del usuario o mensaje de error.</param>
/// <param name="Simulado">True si se ejecuto contra dispositivos simulados (no cuenta como confirmacion real).</param>
public sealed record ResultadoPrueba(
    string Id,
    EstadoPrueba Estado,
    string Fecha,
    string VersionApp,
    string Sistema,
    IReadOnlyList<Medida> Medidas,
    IReadOnlyDictionary<string, string> Ajustes,
    string? Nota,
    bool Simulado = false);

/// <summary>Resultado parcial que devuelve cada ejecutor; el motor le anade identificador, fecha y version.</summary>
/// <param name="Estado">Estado.</param>
/// <param name="Medidas">Medidas.</param>
/// <param name="Ajustes">Ajustes usados.</param>
/// <param name="Nota">Nota o mensaje de error.</param>
public sealed record ParcialPrueba(
    EstadoPrueba Estado,
    IReadOnlyList<Medida> Medidas,
    IReadOnlyDictionary<string, string> Ajustes,
    string? Nota)
{
    private static readonly IReadOnlyList<Medida> _sinMedidas = Array.Empty<Medida>();
    private static readonly IReadOnlyDictionary<string, string> _sinAjustes = new Dictionary<string, string>();

    /// <summary>Prueba superada.</summary>
    /// <param name="medidas">Medidas.</param>
    /// <param name="ajustes">Ajustes.</param>
    /// <param name="nota">Nota opcional.</param>
    /// <returns>El parcial.</returns>
    public static ParcialPrueba Superada(IReadOnlyList<Medida>? medidas = null, IReadOnlyDictionary<string, string>? ajustes = null, string? nota = null)
        => new(EstadoPrueba.Superada, medidas ?? _sinMedidas, ajustes ?? _sinAjustes, nota);

    /// <summary>Prueba fallada.</summary>
    /// <param name="nota">Motivo.</param>
    /// <param name="medidas">Medidas.</param>
    /// <param name="ajustes">Ajustes.</param>
    /// <returns>El parcial.</returns>
    public static ParcialPrueba Fallada(string nota, IReadOnlyList<Medida>? medidas = null, IReadOnlyDictionary<string, string>? ajustes = null)
        => new(EstadoPrueba.Fallada, medidas ?? _sinMedidas, ajustes ?? _sinAjustes, nota);

    /// <summary>Prueba no probada.</summary>
    /// <param name="nota">Motivo.</param>
    /// <returns>El parcial.</returns>
    public static ParcialPrueba NoProbada(string nota) => new(EstadoPrueba.NoProbada, _sinMedidas, _sinAjustes, nota);

    /// <summary>Prueba cancelada.</summary>
    /// <param name="nota">Motivo.</param>
    /// <returns>El parcial.</returns>
    public static ParcialPrueba Cancelada(string nota) => new(EstadoPrueba.Cancelada, _sinMedidas, _sinAjustes, nota);
}

/// <summary>Escenarios de prueba (cada uno con su guia y su prefijo de identificador).</summary>
public enum EscenarioPrueba
{
    /// <summary>Entorno del equipo (HW-ENT).</summary>
    Entorno = 0,

    /// <summary>Radio y CAT (HW-RIG).</summary>
    Rig = 1,

    /// <summary>PTT y transmision (HW-PTT).</summary>
    Ptt = 2,

    /// <summary>Receptor SDR (HW-SDR).</summary>
    Sdr = 3,

    /// <summary>Movil: emulador y telefono (HW-MOV).</summary>
    Movil = 4,

    /// <summary>Extremo a extremo radio, casa, web y movil (HW-E2E).</summary>
    E2E = 5,

    /// <summary>TNC KISS (HW-TNC), ampliacion de la Ronda 2.</summary>
    Tnc = 6
}

/// <summary>Forma de ejecutar una prueba.</summary>
public enum TipoPrueba
{
    /// <summary>La herramienta la ejecuta y mide sola.</summary>
    Automatica = 0,

    /// <summary>La herramienta pregunta al usuario por lo que ve.</summary>
    Manual = 1,

    /// <summary>La herramienta pide provocar un fallo (desenchufar, apagar, cortar la red), espera y mide la recuperacion.</summary>
    FalloGuiado = 2
}

/// <summary>Definicion de una prueba del catalogo (identificador, accion, resultado esperado y medida).</summary>
/// <param name="Id">Identificador estable que no se reutiliza.</param>
/// <param name="Escenario">Escenario al que pertenece.</param>
/// <param name="Titulo">Titulo en espanol.</param>
/// <param name="TituloEn">Titulo en ingles.</param>
/// <param name="Accion">Que se hace.</param>
/// <param name="Esperado">Resultado esperado o medida.</param>
/// <param name="Tipo">Forma de ejecucion.</param>
/// <param name="Transmite">True si la prueba puede transmitir.</param>
/// <param name="ConfirmacionAdicional">True si exige una segunda confirmacion escrita (excepciones de duracion).</param>
/// <param name="TopeTransmisionSegundos">Tope duro de transmision de la prueba (2 s salvo las tres excepciones, 12 s).</param>
public sealed record DefinicionPrueba(
    string Id,
    EscenarioPrueba Escenario,
    string Titulo,
    string TituloEn,
    string Accion,
    string Esperado,
    TipoPrueba Tipo,
    bool Transmite = false,
    bool ConfirmacionAdicional = false,
    double TopeTransmisionSegundos = 2);

/// <summary>Opciones JSON comunes (snake_case, enumeraciones en texto) para ficheros de resultados e informes.</summary>
public static class OpcionesJson
{
    /// <summary>Opciones con sangria para ficheros legibles.</summary>
    public static JsonSerializerOptions Legibles { get; } = Crear(true);

    /// <summary>Opciones compactas para calcular huellas.</summary>
    public static JsonSerializerOptions Compactas { get; } = Crear(false);

    private static JsonSerializerOptions Crear(bool sangria)
    {
        JsonSerializerOptions opciones = new()
        {
            WriteIndented = sangria,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        opciones.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower));
        return opciones;
    }
}
