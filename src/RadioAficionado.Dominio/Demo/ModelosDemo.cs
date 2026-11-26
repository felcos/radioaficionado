using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Demo;

/// <summary>Modo en el que funciona la aplicacion (PRP modo-demo-grabacion).</summary>
public enum ModoAplicacion
{
    /// <summary>Operacion real con el hardware y los servicios de la estacion.</summary>
    Real,

    /// <summary>Radio simulada, banda sintetica y libro de practica: nada llega al mundo real.</summary>
    Demo,

    /// <summary>Reproduccion de una sesion grabada: tampoco toca el mundo real.</summary>
    Reproduccion
}

/// <summary>Fallo del radio que un escenario puede inyectar para probar la degradacion elegante (Art. 19).</summary>
public enum FalloRadioDemo
{
    /// <summary>Sin fallo.</summary>
    Ninguno,

    /// <summary>El radio se desconecta (las ordenes lanzan excepcion).</summary>
    Desconexion,

    /// <summary>Las ordenes tardan en responder.</summary>
    RetardoControl,

    /// <summary>El PTT se queda pegado: la orden de soltar no surte efecto hasta que el fallo se retire.</summary>
    TransmisionAtascada,

    /// <summary>El audio llega con huecos.</summary>
    AudioConPerdidas
}

/// <summary>Ajustes de dificultad de la banda simulada. Se pueden cambiar en caliente.</summary>
/// <param name="EstacionesPorPeriodo">Numero medio de estaciones que emiten en cada periodo de 15 s.</param>
/// <param name="SnrMinimoDb">Relacion senal a ruido minima.</param>
/// <param name="SnrMaximoDb">Relacion senal a ruido maxima.</param>
/// <param name="ProbabilidadDesvanecimiento">Probabilidad (0 a 1) de que una senal sufra un desvanecimiento de varios dB.</param>
/// <param name="DerivaHz">Deriva maxima de frecuencia de una estacion entre periodos.</param>
/// <param name="ProbabilidadInterferencia">Probabilidad (0 a 1) de que un periodo tenga una portadora interferente.</param>
/// <param name="PropagacionSimulada">True para que el numero de estaciones audibles suba y baje con aperturas y cierres de banda.</param>
/// <param name="PeriodoPropagacionSegundos">Duracion del ciclo apertura y cierre de la banda.</param>
public sealed record ConfiguracionDificultad(
    int EstacionesPorPeriodo,
    int SnrMinimoDb,
    int SnrMaximoDb,
    double ProbabilidadDesvanecimiento,
    int DerivaHz,
    double ProbabilidadInterferencia,
    bool PropagacionSimulada,
    int PeriodoPropagacionSegundos)
{
    /// <summary>Dificultad media por defecto.</summary>
    public static ConfiguracionDificultad PorDefecto { get; } = new(8, -22, 5, 0.15, 3, 0.05, false, 600);

    /// <summary>Devuelve una copia con los valores dentro de rangos validos.</summary>
    /// <returns>Dificultad saneada.</returns>
    public ConfiguracionDificultad Sanear()
    {
        int min = Math.Clamp(Math.Min(SnrMinimoDb, SnrMaximoDb), -30, 30);
        int max = Math.Clamp(Math.Max(SnrMinimoDb, SnrMaximoDb), -30, 30);
        return new ConfiguracionDificultad(
            Math.Clamp(EstacionesPorPeriodo, 0, 60),
            min,
            max,
            Math.Clamp(ProbabilidadDesvanecimiento, 0.0, 1.0),
            Math.Clamp(DerivaHz, 0, 50),
            Math.Clamp(ProbabilidadInterferencia, 0.0, 1.0),
            PropagacionSimulada,
            Math.Clamp(PeriodoPropagacionSegundos, 60, 7200));
    }
}

/// <summary>Medidores plausibles de la radio simulada.</summary>
/// <param name="RoeBase">ROE de base al transmitir (1,1 a 1,5 por defecto).</param>
/// <param name="RoeFallo">ROE que muestra el escenario cuando se pide subirla para probar la proteccion.</param>
/// <param name="EficienciaPotencia">Fraccion de la potencia ordenada que sale realmente (0 a 1).</param>
public sealed record PerfilMedidoresDemo(double RoeBase, double RoeFallo, double EficienciaPotencia)
{
    /// <summary>Perfil por defecto.</summary>
    public static PerfilMedidoresDemo PorDefecto { get; } = new(1.2, 3.5, 0.97);
}

/// <summary>Escenario de la demo: una banda con sus ajustes y su semilla. Con la misma semilla la secuencia es identica.</summary>
/// <param name="Id">Identificador estable (por ejemplo <c>ft8-concurrida-20m</c>).</param>
/// <param name="Nombre">Nombre legible (el catalogo predefinido lo traduce con la clave <c>Demo_Esc_{Id}</c>).</param>
/// <param name="Modo">Modo digital (FT8 o FT4).</param>
/// <param name="FrecuenciaHz">Frecuencia del dial.</param>
/// <param name="Semilla">Semilla del generador.</param>
/// <param name="Dificultad">Dificultad inicial.</param>
/// <param name="Fallo">Fallo de radio inyectado.</param>
/// <param name="PotenciaVatios">Potencia inicial de la radio simulada.</param>
/// <param name="Medidores">Perfil de medidores.</param>
/// <param name="EstacionesConversan">True para que las estaciones virtuales conversen entre si.</param>
/// <param name="EsPredefinido">True si viene del catalogo.</param>
public sealed record EscenarioDemo(
    string Id,
    string Nombre,
    ModoOperacion Modo,
    long FrecuenciaHz,
    long Semilla,
    ConfiguracionDificultad Dificultad,
    FalloRadioDemo Fallo,
    double PotenciaVatios,
    PerfilMedidoresDemo Medidores,
    bool EstacionesConversan,
    bool EsPredefinido);

/// <summary>Una estacion virtual que emite en un periodo del escenario.</summary>
/// <param name="Indicativo">Indicativo de la estacion.</param>
/// <param name="Localizador">Cuadricula de 4 caracteres.</param>
/// <param name="FrecuenciaAudioHz">Frecuencia de audio del primer tono.</param>
/// <param name="SnrDb">Relacion senal a ruido en dB.</param>
/// <param name="DeltaTiempo">Desfase de tiempo en segundos.</param>
/// <param name="Texto">Mensaje transmitido en el periodo.</param>
public sealed record SenalDemo(string Indicativo, string Localizador, int FrecuenciaAudioHz, int SnrDb, double DeltaTiempo, string Texto);

/// <summary>Resultado de generar un periodo del escenario.</summary>
/// <param name="Indice">Indice del periodo (0 es el primero tras iniciar la demo).</param>
/// <param name="Senales">Senales de ese periodo, en un orden estable.</param>
/// <param name="Interferencia">True si hay portadora interferente.</param>
/// <param name="FactorPropagacion">Factor de apertura de la banda (0 a 1).</param>
public sealed record PeriodoDemo(long Indice, IReadOnlyList<SenalDemo> Senales, bool Interferencia, double FactorPropagacion);

/// <summary>Evento de una sesion grabada. Los campos desconocidos de versiones futuras se conservan en <see cref="Datos"/>.</summary>
public sealed class EventoSesion
{
    /// <summary>Numero de orden total dentro de la sesion (se asigna al registrar, no al leer).</summary>
    [JsonPropertyName("n")]
    public long Orden { get; set; }

    /// <summary>Segundos desde el inicio de la sesion.</summary>
    [JsonPropertyName("t")]
    public double TiempoRelativoSegundos { get; set; }

    /// <summary>Instante UTC del evento.</summary>
    [JsonPropertyName("utc")]
    public DateTimeOffset Utc { get; set; }

    /// <summary>Tipo (<c>estado_rig</c>, <c>decodificacion</c>, <c>tx</c>, <c>contacto</c>, <c>marcador</c>, <c>nota</c>, <c>modo</c>, <c>audio</c>...).</summary>
    [JsonPropertyName("tipo")]
    public string Tipo { get; set; } = string.Empty;

    /// <summary>Datos del evento (campos propios de cada tipo y los desconocidos).</summary>
    [JsonPropertyName("datos")]
    public Dictionary<string, JsonElement> Datos { get; set; } = new();

    /// <summary>Crea un evento serializando un objeto de datos.</summary>
    /// <param name="tipo">Tipo del evento.</param>
    /// <param name="tiempoRelativoSegundos">Segundos desde el inicio.</param>
    /// <param name="utc">Instante UTC.</param>
    /// <param name="datos">Objeto con los datos (propiedades en camelCase).</param>
    /// <returns>Evento nuevo (sin <see cref="Orden"/>).</returns>
    public static EventoSesion Crear(string tipo, double tiempoRelativoSegundos, DateTimeOffset utc, object? datos)
    {
        Dictionary<string, JsonElement> diccionario = new();
        if (datos is not null)
        {
            JsonElement elemento = JsonSerializer.SerializeToElement(datos, OpcionesJsonSesion.Opciones);
            if (elemento.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty propiedad in elemento.EnumerateObject())
                {
                    diccionario[propiedad.Name] = propiedad.Value.Clone();
                }
            }
        }

        return new EventoSesion { Tipo = tipo, TiempoRelativoSegundos = tiempoRelativoSegundos, Utc = utc, Datos = diccionario };
    }

    /// <summary>Lee un campo de texto de los datos.</summary>
    /// <param name="nombre">Nombre del campo.</param>
    /// <returns>Texto o nulo si no existe o no es texto.</returns>
    public string? Texto(string nombre) =>
        Datos.TryGetValue(nombre, out JsonElement valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    /// <summary>Lee un campo numerico entero de los datos.</summary>
    /// <param name="nombre">Nombre del campo.</param>
    /// <returns>Valor o nulo.</returns>
    public long? Entero(string nombre) =>
        Datos.TryGetValue(nombre, out JsonElement valor) && valor.ValueKind == JsonValueKind.Number && valor.TryGetInt64(out long n) ? n : null;
}

/// <summary>Opciones de JSON comunes del formato de sesion (camelCase, sin sensibilidad al orden).</summary>
public static class OpcionesJsonSesion
{
    /// <summary>Opciones compartidas.</summary>
    public static JsonSerializerOptions Opciones { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>Opciones con sangrado para el manifiesto (legible por personas).</summary>
    public static JsonSerializerOptions OpcionesLegibles { get; } = new(Opciones) { WriteIndented = true };
}

/// <summary>Manifiesto de una sesion (<c>manifiesto.json</c>). Los campos desconocidos se conservan en <see cref="Extension"/>.</summary>
public sealed class ManifiestoSesion
{
    /// <summary>Version actual del esquema del formato <c>.rasesion</c>.</summary>
    public const string VersionActual = "1.0";

    /// <summary>Version mayor del esquema que esta aplicacion sabe abrir.</summary>
    public const int VersionMayorSoportada = 1;

    /// <summary>Version del esquema.</summary>
    public string VersionEsquema { get; set; } = VersionActual;

    /// <summary>Version de la aplicacion que grabo la sesion.</summary>
    public string VersionAplicacion { get; set; } = string.Empty;

    /// <summary>Identificador de la sesion.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nombre elegido por el usuario.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Inicio en UTC.</summary>
    public DateTimeOffset InicioUtc { get; set; }

    /// <summary>Duracion en segundos.</summary>
    public double DuracionSegundos { get; set; }

    /// <summary>Origen: <c>real</c> o <c>demo</c>.</summary>
    public string Origen { get; set; } = "demo";

    /// <summary>Identificador del escenario (solo demo).</summary>
    public string? Escenario { get; set; }

    /// <summary>Semilla del escenario (solo demo).</summary>
    public long? Semilla { get; set; }

    /// <summary>Indicativo propio (opcional; la anonimizacion lo elimina).</summary>
    public string? Indicativo { get; set; }

    /// <summary>Cuadricula propia (opcional; la anonimizacion la elimina).</summary>
    public string? Cuadricula { get; set; }

    /// <summary>Etiquetas.</summary>
    public List<string> Etiquetas { get; set; } = new();

    /// <summary>Notas libres.</summary>
    public string? Notas { get; set; }

    /// <summary>Pistas presentes (<c>eventos</c>, <c>audio</c>, <c>espectro</c>, <c>udp</c>).</summary>
    public List<string> Pistas { get; set; } = new();

    /// <summary>Contadores por tipo de evento.</summary>
    public Dictionary<string, long> Contadores { get; set; } = new();

    /// <summary>SHA-256 (hex en minusculas) de cada parte, por ruta relativa.</summary>
    public Dictionary<string, string> Huellas { get; set; } = new();

    /// <summary>Campos desconocidos de versiones futuras: se conservan al regrabar.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extension { get; set; }
}

/// <summary>Resultado de validar o abrir una sesion.</summary>
/// <param name="Valida">True si se puede abrir (quiza con avisos).</param>
/// <param name="Manifiesto">Manifiesto leido (puede ser nulo si estaba corrupto).</param>
/// <param name="Errores">Claves de error (<c>Demo_Err_*</c>) que impiden abrir total o parcialmente.</param>
/// <param name="Avisos">Claves de aviso (sesion migrada, huella distinta...).</param>
/// <param name="VersionAplicacionNecesaria">Version de la aplicacion necesaria si el formato es mas nuevo.</param>
public sealed record ResultadoValidacionSesion(
    bool Valida,
    ManifiestoSesion? Manifiesto,
    IReadOnlyList<string> Errores,
    IReadOnlyList<string> Avisos,
    string? VersionAplicacionNecesaria);

/// <summary>Resumen de una sesion de la biblioteca.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="InicioUtc">Inicio UTC.</param>
/// <param name="DuracionSegundos">Duracion.</param>
/// <param name="Origen">real o demo.</param>
/// <param name="Etiquetas">Etiquetas.</param>
/// <param name="TamanoBytes">Tamano en disco.</param>
/// <param name="Estado"><c>cerrada</c> o <c>sin_cerrar</c> (recuperable).</param>
public sealed record ResumenSesion(Guid Id, string Nombre, DateTimeOffset InicioUtc, double DuracionSegundos, string Origen, IReadOnlyList<string> Etiquetas, long TamanoBytes, string Estado);
