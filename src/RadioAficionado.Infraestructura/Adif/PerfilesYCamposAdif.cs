using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;

namespace RadioAficionado.Infraestructura.Adif;

/// <summary>
/// Ajustes de exportacion de ADIF para un programa concreto. Los valores de cada perfil son hipotesis razonables sobre lo que
/// espera cada programa (no se han probado con Log4OM, WSJT-X ni N1MM+ reales: ver PENDIENTES.md).
/// </summary>
/// <param name="Id">Identificador del perfil: generico, wsjtx, log4om o n1mm.</param>
/// <param name="IncluirFechaFin">Escribir siempre QSO_DATE_OFF y TIME_OFF (con el inicio si no hay fin).</param>
/// <param name="IncluirMiLocalizador">Escribir MY_GRIDSQUARE con el localizador propio.</param>
/// <param name="IncluirBanda">Escribir BAND ademas de FREQ.</param>
/// <param name="HoraConSegundos">Escribir las horas como HHMMSS (si no, HHMM).</param>
public sealed record PerfilAdif(string Id, bool IncluirFechaFin, bool IncluirMiLocalizador, bool IncluirBanda, bool HoraConSegundos);

/// <summary>Perfiles de ADIF por programa.</summary>
public static class PerfilesAdif
{
    /// <summary>Perfil generico: todo lo que la aplicacion conoce, horas con segundos.</summary>
    public static PerfilAdif Generico { get; } = new("generico", false, true, true, true);

    /// <summary>Perfil de WSJT-X, JTDX y MSHV (registro de un contacto con fin explicito).</summary>
    public static PerfilAdif Wsjtx { get; } = new("wsjtx", true, true, true, true);

    /// <summary>Perfil de Log4OM (fin explicito).</summary>
    public static PerfilAdif Log4om { get; } = new("log4om", true, true, true, true);

    /// <summary>Perfil de N1MM Logger+ (horas HHMM, sin localizador propio).</summary>
    public static PerfilAdif N1mm { get; } = new("n1mm", true, false, true, false);

    /// <summary>Todos los perfiles disponibles.</summary>
    public static IReadOnlyList<PerfilAdif> Todos { get; } = new[] { Generico, Wsjtx, Log4om, N1mm };

    /// <summary>Obtiene un perfil por su identificador (generico si no existe).</summary>
    /// <param name="id">Identificador.</param>
    public static PerfilAdif Obtener(string? id)
    {
        return Todos.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Generico;
    }
}

/// <summary>
/// Conserva los campos ADIF que la aplicacion no interpreta: se extraen al importar, se guardan como JSON y se reaplican al
/// exportar, de modo que un contacto no pierde datos (SUBMODE, STATE, APP_xxx...) al pasar por la aplicacion.
/// </summary>
public static class CamposAdifDesconocidos
{
    private static readonly Regex _nombreValido = new(@"^[A-Z][A-Z0-9_]{0,63}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Campos que la aplicacion interpreta y guarda en el propio contacto.</summary>
    public static readonly IReadOnlySet<string> Soportados = new HashSet<string>(StringComparer.Ordinal)
    {
        "CALL", "STATION_CALLSIGN", "OPERATOR", "QSO_DATE", "TIME_ON", "QSO_DATE_OFF", "TIME_OFF",
        "FREQ", "BAND", "MODE", "RST_SENT", "RST_RCVD", "TX_PWR", "GRIDSQUARE", "COMMENT", "NOTES"
    };

    /// <summary>Extrae los campos no interpretados de un registro (nombres validos, valores no vacios y de longitud acotada).</summary>
    /// <param name="registro">Registro ADIF.</param>
    public static IReadOnlyDictionary<string, string> Extraer(RegistroAdif registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        Dictionary<string, string> resultado = new(StringComparer.Ordinal);
        int total = 0;

        // El contacto solo guarda UN indicativo propio y UN texto de notas: si el fichero trae los dos, el segundo se conserva aparte.
        bool operadorAparte = registro.TieneCampo("STATION_CALLSIGN") && registro.TieneCampo("OPERATOR");
        bool notasAparte = registro.TieneCampo("COMMENT") && registro.TieneCampo("NOTES");
        string modo = (registro["MODE"] ?? string.Empty).Trim().ToUpperInvariant();
        bool submodoDelModo = modo is "USB" or "LSB" && !registro.TieneCampo("SUBMODE");

        foreach (KeyValuePair<string, string> campo in registro.ObtenerTodosLosCampos())
        {
            string nombre = campo.Key.ToUpperInvariant();
            bool aparte = (nombre == "OPERATOR" && operadorAparte) || (nombre is "COMMENT" or "NOTES" && notasAparte);
            if ((Soportados.Contains(nombre) && !aparte) || !_nombreValido.IsMatch(nombre) || string.IsNullOrWhiteSpace(campo.Value) || campo.Value.Length > 1000)
            {
                continue;
            }

            total += nombre.Length + campo.Value.Length + 8;
            if (total > CamposAdifQso.LongitudMaximaJson - 64)
            {
                break;
            }

            resultado[nombre] = campo.Value;
        }

        if (submodoDelModo)
        {
            resultado["SUBMODE"] = modo;
        }

        return resultado;
    }

    /// <summary>Serializa los campos a JSON, o null si no hay ninguno.</summary>
    /// <param name="campos">Campos a guardar.</param>
    public static string? ASerializar(IReadOnlyDictionary<string, string> campos)
    {
        ArgumentNullException.ThrowIfNull(campos);
        return campos.Count == 0 ? null : JsonSerializer.Serialize(campos);
    }

    /// <summary>Interpreta el JSON guardado (vacio si es invalido: nunca lanza).</summary>
    /// <param name="json">JSON guardado.</param>
    public static IReadOnlyDictionary<string, string> Deserializar(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, string>();
        }

        try
        {
            Dictionary<string, string>? campos = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            return campos ?? new Dictionary<string, string>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>();
        }
    }

    /// <summary>Aplica los campos guardados a un registro de exportacion sin sobrescribir los ya escritos.</summary>
    /// <param name="registro">Registro de exportacion.</param>
    /// <param name="campos">Campos guardados.</param>
    public static void Aplicar(RegistroAdif registro, IReadOnlyDictionary<string, string> campos)
    {
        ArgumentNullException.ThrowIfNull(registro);
        ArgumentNullException.ThrowIfNull(campos);
        foreach (KeyValuePair<string, string> campo in campos)
        {
            // COMMENT y NOTES guardados aparte sustituyen al texto combinado que escribe el convertidor.
            bool sustituye = campo.Key is "COMMENT" or "NOTES";
            if (_nombreValido.IsMatch(campo.Key) && (sustituye || !registro.TieneCampo(campo.Key)))
            {
                registro[campo.Key] = campo.Value;
            }
        }
    }
}

/// <summary>Exporta contactos a ADIF con los ajustes de un programa y los campos desconocidos conservados.</summary>
public static class ExportadorAdif
{
    /// <summary>Genera el texto ADIF de los contactos.</summary>
    /// <param name="qsos">Contactos a exportar.</param>
    /// <param name="camposExtra">Campos no interpretados por contacto (JSON), o null.</param>
    /// <param name="perfil">Perfil por programa.</param>
    /// <param name="miLocalizador">Localizador propio para MY_GRIDSQUARE, si el perfil lo pide.</param>
    /// <param name="programa">Nombre del programa en la cabecera.</param>
    public static string Exportar(
        IEnumerable<Qso> qsos,
        IReadOnlyDictionary<Guid, string>? camposExtra,
        PerfilAdif perfil,
        string? miLocalizador,
        string programa = "RadioAficionado")
    {
        ArgumentNullException.ThrowIfNull(qsos);
        ArgumentNullException.ThrowIfNull(perfil);
        List<RegistroAdif> registros = new();

        foreach (Qso qso in qsos)
        {
            RegistroAdif registro = ConvertidorAdifQso.ConvertirAAdif(qso);

            if (!perfil.IncluirBanda)
            {
                registro["BAND"] = null;
            }

            if (perfil.IncluirFechaFin && !registro.TieneCampo("TIME_OFF"))
            {
                registro.FechaQsoFin = registro.FechaQso;
                registro.HoraFin = registro.HoraInicio;
            }

            if (perfil.IncluirMiLocalizador && !string.IsNullOrWhiteSpace(miLocalizador))
            {
                registro.MiLocalizador = miLocalizador.Trim().ToUpperInvariant();
            }

            if (!perfil.HoraConSegundos)
            {
                registro.HoraInicio = Recortar(registro.HoraInicio);
                registro.HoraFin = Recortar(registro.HoraFin);
            }

            if (camposExtra is not null && camposExtra.TryGetValue(qso.Id, out string? json))
            {
                CamposAdifDesconocidos.Aplicar(registro, CamposAdifDesconocidos.Deserializar(json));
            }

            registros.Add(registro);
        }

        return GeneradorAdif.Generar(registros, programa);
    }

    private static string? Recortar(string? hora)
    {
        return hora is { Length: > 4 } ? hora[..4] : hora;
    }
}
