using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadioAficionado.Aplicacion.Calidad;

/// <summary>Estados posibles de una medicion de un modo (nunca se cuenta "no disponible" como cero).</summary>
public static class EstadosMedicion
{
    /// <summary>Se midio.</summary>
    public const string Medido = "medido";

    /// <summary>El decodificador o su biblioteca no esta disponible.</summary>
    public const string NoDisponible = "no_disponible";

    /// <summary>El decodificador solo detecta simbolos: no entrega mensajes comparables.</summary>
    public const string SoloSimbolos = "solo_simbolos";

    /// <summary>No hay referencia para ese modo y material.</summary>
    public const string SinReferencia = "sin_referencia";
}

/// <summary>Tipos de referencia contra los que se mide.</summary>
public static class TiposReferencia
{
    /// <summary>Historial real de WSJT-X (<c>ALL.TXT</c>).</summary>
    public const string Historial = "historial";

    /// <summary>Motor de WSJT-X reejecutado sobre el mismo audio.</summary>
    public const string Viva = "viva";

    /// <summary>Verdad conocida del material sintetico.</summary>
    public const string Sintetica = "sintetica";
}

/// <summary>Fuentes que se miden.</summary>
public static class FuentesMedicion
{
    /// <summary>Decodificador propio.</summary>
    public const string Propio = "propio";

    /// <summary>Motor externo de WSJT-X.</summary>
    public const string Externo = "externo";
}

/// <summary>Resultado de medir una fuente en un modo y material contra un tipo de referencia.</summary>
public sealed record ResumenModo(
    string Modo,
    string Fuente,
    string Material,
    string TipoReferencia,
    string Estado,
    string? Motivo,
    int Periodos,
    int Referencia,
    int Obtenidos,
    int Coincidentes,
    int Perdidos,
    int Extras,
    int ExtrasPlausibles,
    int ExtrasSospechosos,
    double? Recuperacion,
    double? PorcentajeExtras,
    double? ErrorSnrMedio,
    double? ErrorSnrDesviacion,
    double? ErrorTiempoMedio,
    double? ErrorFrecuenciaMedio);

/// <summary>Perdidos y extras de un periodo (solo se listan los periodos con alguno).</summary>
public sealed record DetallePeriodo(string Modo, string Fuente, string TipoReferencia, string IdPeriodo, IReadOnlyList<string> Perdidos, IReadOnlyList<string> Extras);

/// <summary>Curva de sensibilidad de una fuente.</summary>
public sealed record CurvaModo(string Modo, string Fuente, int Densidad, IReadOnlyList<PuntoCurva> Puntos, double? Umbral50, double? Umbral90);

/// <summary>Material que no se uso y por que.</summary>
public sealed record MaterialOmitido(string Nombre, string Motivo);

/// <summary>Coste de proceso (depende de la maquina: se excluye de la comparacion de identidad).</summary>
public sealed record CosteModo(string Modo, string Fuente, int Periodos, double SegundosMedios, double SegundosMaximos, double MemoriaMaximaMb, double RetardoMedioSegundos, int Concurrencia);

/// <summary>Datos del entorno de la medicion (no funcionales: fecha y equipo cambian entre ejecuciones).</summary>
public sealed record EntornoInforme(string FechaUtc, string Equipo, string SistemaOperativo, string? VersionMotorExterno, string Parametros, string HuellaMaterial, int Concurrencia);

/// <summary>
/// Informe de calidad de decodificadores. Todo lo funcional es determinista; el coste y el entorno van aparte.
/// </summary>
public sealed record InformeCalidad(
    int VersionEsquema,
    string Id,
    string Titulo,
    string Material,
    IReadOnlyList<ResumenModo> Modos,
    IReadOnlyList<CurvaModo> Curvas,
    IReadOnlyList<DetallePeriodo> Periodos,
    IReadOnlyList<MaterialOmitido> Omitidos,
    IReadOnlyList<string> Avisos,
    EntornoInforme Entorno,
    IReadOnlyList<CosteModo> Costes)
{
    /// <summary>Version actual del esquema del informe.</summary>
    public const int EsquemaActual = 1;

    /// <summary>Opciones de serializacion del informe (camelCase, indentado, sin escapes innecesarios).</summary>
    public static JsonSerializerOptions OpcionesJson { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Serializa a JSON.</summary>
    /// <returns>JSON del informe.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, OpcionesJson);

    /// <summary>Lee un informe de JSON.</summary>
    /// <param name="json">JSON.</param>
    /// <returns>Informe, o nulo si no es valido.</returns>
    public static InformeCalidad? DeJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<InformeCalidad>(json, OpcionesJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Huella de la parte funcional (recuentos, emparejado, recuperacion, extras, sensibilidad, errores, omitidos y avisos). Dos
    /// ejecuciones sobre el mismo material tienen la misma huella; fecha, equipo y costes no cuentan.
    /// </summary>
    /// <returns>SHA-256 en hexadecimal.</returns>
    public string HuellaFuncional()
    {
        object funcional = new
        {
            VersionEsquema,
            Titulo,
            Material,
            Modos,
            Curvas,
            Periodos,
            Omitidos,
            Avisos,
            Entorno.Parametros,
            Entorno.HuellaMaterial
        };
        string json = JsonSerializer.Serialize(funcional, OpcionesJson);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }
}

/// <summary>Diferencia de un modo entre dos informes.</summary>
public sealed record DiferenciaModo(string Clave, double? RecuperacionAntes, double? RecuperacionDespues, double? DeltaRecuperacion, int ExtrasAntes, int ExtrasDespues, string Veredicto);

/// <summary>Diferencia de un periodo entre dos informes.</summary>
public sealed record DiferenciaPeriodo(string Clave, IReadOnlyList<string> PerdidosNuevos, IReadOnlyList<string> PerdidosRecuperados);

/// <summary>Resultado de comparar dos informes.</summary>
public sealed record ComparacionInformes(IReadOnlyList<DiferenciaModo> Modos, IReadOnlyList<DiferenciaPeriodo> Periodos);

/// <summary>Compara dos informes (antes y despues de un cambio) por modo y por periodo.</summary>
public static class ComparadorInformes
{
    /// <summary>Margen de recuperacion bajo el cual la diferencia se considera sin cambio.</summary>
    public const double MargenSinCambio = 0.0005;

    /// <summary>Clave de un resumen: modo, fuente, material y tipo de referencia.</summary>
    /// <param name="r">Resumen.</param>
    /// <returns>Clave.</returns>
    public static string Clave(ResumenModo r) => $"{r.Modo}|{r.Fuente}|{r.Material}|{r.TipoReferencia}";

    /// <summary>Compara.</summary>
    /// <param name="antes">Informe anterior.</param>
    /// <param name="despues">Informe nuevo.</param>
    /// <returns>Diferencias por modo y por periodo.</returns>
    public static ComparacionInformes Comparar(InformeCalidad antes, InformeCalidad despues)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(despues);

        Dictionary<string, ResumenModo> a = antes.Modos.GroupBy(Clave).ToDictionary(g => g.Key, g => g.First());
        Dictionary<string, ResumenModo> d = despues.Modos.GroupBy(Clave).ToDictionary(g => g.Key, g => g.First());
        List<DiferenciaModo> modos = new();
        foreach (string clave in a.Keys.Union(d.Keys).OrderBy(k => k, StringComparer.Ordinal))
        {
            a.TryGetValue(clave, out ResumenModo? ra);
            d.TryGetValue(clave, out ResumenModo? rd);
            double? delta = ra?.Recuperacion is not null && rd?.Recuperacion is not null ? Math.Round(rd.Recuperacion.Value - ra.Recuperacion.Value, 4) : null;
            string veredicto = delta is null ? "sin_dato" : delta > MargenSinCambio ? "mejora" : delta < -MargenSinCambio ? "empeora" : "igual";
            modos.Add(new DiferenciaModo(clave, ra?.Recuperacion, rd?.Recuperacion, delta, ra?.Extras ?? 0, rd?.Extras ?? 0, veredicto));
        }

        Dictionary<string, DetallePeriodo> pa = antes.Periodos.GroupBy(p => $"{p.Modo}|{p.Fuente}|{p.TipoReferencia}|{p.IdPeriodo}").ToDictionary(g => g.Key, g => g.First());
        Dictionary<string, DetallePeriodo> pd = despues.Periodos.GroupBy(p => $"{p.Modo}|{p.Fuente}|{p.TipoReferencia}|{p.IdPeriodo}").ToDictionary(g => g.Key, g => g.First());
        List<DiferenciaPeriodo> periodos = new();
        foreach (string clave in pa.Keys.Union(pd.Keys).OrderBy(k => k, StringComparer.Ordinal))
        {
            IReadOnlyList<string> antesPerdidos = pa.TryGetValue(clave, out DetallePeriodo? x) ? x.Perdidos : Array.Empty<string>();
            IReadOnlyList<string> despuesPerdidos = pd.TryGetValue(clave, out DetallePeriodo? y) ? y.Perdidos : Array.Empty<string>();
            List<string> nuevos = despuesPerdidos.Except(antesPerdidos).ToList();
            List<string> recuperados = antesPerdidos.Except(despuesPerdidos).ToList();
            if (nuevos.Count > 0 || recuperados.Count > 0)
            {
                periodos.Add(new DiferenciaPeriodo(clave, nuevos, recuperados));
            }
        }

        return new ComparacionInformes(modos, periodos);
    }
}
