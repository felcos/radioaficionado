using System.Text.Json;
using System.Text.RegularExpressions;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.ServiciosLinea;

/// <summary>Tipo de referencia de premio asociada a un contacto.</summary>
public enum TipoReferenciaPremio
{
    /// <summary>Isla (IOTA), por ejemplo EU-005.</summary>
    Iota,

    /// <summary>Zona CQ (1 a 40) escrita por el usuario o importada.</summary>
    ZonaCq,

    /// <summary>Parque de POTA, por ejemplo K-0039.</summary>
    Pota,

    /// <summary>Cumbre de SOTA, por ejemplo W7W/LC-001.</summary>
    Sota
}

/// <summary>Quien puso la referencia (Manual no se sobrescribe por consultas posteriores).</summary>
public enum OrigenReferenciaPremio
{
    /// <summary>Importada de un fichero ADIF.</summary>
    Adif,

    /// <summary>Escrita o editada por el usuario.</summary>
    Manual,

    /// <summary>Obtenida de una consulta de indicativo.</summary>
    Consulta
}

/// <summary>Referencia de premio de un contacto (una por tipo y contacto).</summary>
public sealed class ReferenciaPremioQso
{
    /// <summary>Identificador.</summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>Contacto al que pertenece.</summary>
    public Guid QsoId { get; private set; }

    /// <summary>Tipo.</summary>
    public TipoReferenciaPremio Tipo { get; private set; }

    /// <summary>Valor validado por formato y normalizado.</summary>
    public string Valor { get; private set; } = string.Empty;

    /// <summary>Origen.</summary>
    public OrigenReferenciaPremio Origen { get; private set; }

    /// <summary>Crea una referencia validando su formato.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="tipo">Tipo.</param>
    /// <param name="valor">Valor escrito.</param>
    /// <param name="origen">Origen.</param>
    /// <returns>La referencia.</returns>
    /// <exception cref="ArgumentException">Si el formato no es valido.</exception>
    public static ReferenciaPremioQso Crear(Guid qsoId, TipoReferenciaPremio tipo, string valor, OrigenReferenciaPremio origen)
    {
        ResultadoValidacionReferencia r = ValidadorReferenciasPremio.Validar(tipo, valor);
        if (!r.Valida)
        {
            throw new ArgumentException(r.Motivo, nameof(valor));
        }

        return new ReferenciaPremioQso { QsoId = qsoId, Tipo = tipo, Valor = r.Normalizado, Origen = origen };
    }

    /// <summary>Intenta actualizar el valor respetando que lo manual no se sobrescribe desde fuentes automaticas.</summary>
    /// <param name="valor">Nuevo valor.</param>
    /// <param name="origen">Origen del cambio.</param>
    /// <returns>true si se aplico.</returns>
    public bool Actualizar(string valor, OrigenReferenciaPremio origen)
    {
        if (Origen == OrigenReferenciaPremio.Manual && origen != OrigenReferenciaPremio.Manual)
        {
            return false;
        }

        ResultadoValidacionReferencia r = ValidadorReferenciasPremio.Validar(Tipo, valor);
        if (!r.Valida)
        {
            return false;
        }

        Valor = r.Normalizado;
        Origen = origen;
        return true;
    }
}

/// <summary>Resultado de validar una referencia.</summary>
/// <param name="Valida">true si cumple el formato.</param>
/// <param name="Normalizado">Valor normalizado (mayusculas, sin espacios).</param>
/// <param name="Motivo">Motivo del rechazo (clave estable) si no es valida.</param>
public sealed record ResultadoValidacionReferencia(bool Valida, string Normalizado, string? Motivo);

/// <summary>Valida el formato de las referencias de premio.</summary>
public static partial class ValidadorReferenciasPremio
{
    [GeneratedRegex("^(AF|AN|AS|EU|NA|OC|SA)-\\d{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronIota();

    [GeneratedRegex("^[A-Z0-9]{1,3}-\\d{4,6}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronPota();

    [GeneratedRegex("^[A-Z0-9]{1,3}/[A-Z]{2}-\\d{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronSota();

    /// <summary>Valida y normaliza una referencia.</summary>
    /// <param name="tipo">Tipo.</param>
    /// <param name="valor">Valor escrito.</param>
    /// <returns>Resultado.</returns>
    public static ResultadoValidacionReferencia Validar(TipoReferenciaPremio tipo, string? valor)
    {
        string v = (valor ?? string.Empty).Trim().ToUpperInvariant();
        if (v.Length == 0)
        {
            return new ResultadoValidacionReferencia(false, v, "referencia_vacia");
        }

        switch (tipo)
        {
            case TipoReferenciaPremio.Iota:
                return PatronIota().IsMatch(v) ? new(true, v, null) : new(false, v, "formato_iota");
            case TipoReferenciaPremio.Pota:
                return PatronPota().IsMatch(v) ? new(true, v, null) : new(false, v, "formato_pota");
            case TipoReferenciaPremio.Sota:
                return PatronSota().IsMatch(v) ? new(true, v, null) : new(false, v, "formato_sota");
            case TipoReferenciaPremio.ZonaCq:
                if (int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int zona) && zona is >= 1 and <= 40)
                {
                    return new(true, zona.ToString(System.Globalization.CultureInfo.InvariantCulture), null);
                }

                return new(false, v, "formato_zona_cq");
            default:
                return new(false, v, "tipo_desconocido");
        }
    }
}

/// <summary>Repositorio de referencias de premio por contacto.</summary>
public interface IRepositorioReferenciasPremio
{
    /// <summary>Lista todas las referencias.</summary>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Referencias.</returns>
    Task<IReadOnlyList<ReferenciaPremioQso>> ListarAsync(CancellationToken ct = default);

    /// <summary>Lista las referencias de un contacto.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Referencias.</returns>
    Task<IReadOnlyList<ReferenciaPremioQso>> ListarPorQsoAsync(Guid qsoId, CancellationToken ct = default);

    /// <summary>Guarda o reemplaza la referencia de ese tipo y contacto respetando lo manual.</summary>
    /// <param name="referencia">Referencia.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si quedo guardada (false si habia una manual que prevalece).</returns>
    Task<bool> GuardarAsync(ReferenciaPremioQso referencia, CancellationToken ct = default);

    /// <summary>Elimina una referencia.</summary>
    /// <param name="qsoId">Contacto.</param>
    /// <param name="tipo">Tipo.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>true si existia.</returns>
    Task<bool> EliminarAsync(Guid qsoId, TipoReferenciaPremio tipo, CancellationToken ct = default);
}

/// <summary>
/// Extrae el prefijo de un indicativo segun la definicion de CQ WPX (letras y primer digito, con prefijos de visita y sufijos numericos).
/// Las reglas estan transcritas del premio y marcadas como no verificadas frente a la fuente oficial.
/// </summary>
public static partial class ExtractorPrefijoWpx
{
    private static readonly HashSet<string> _sufijosIgnorados = new(StringComparer.Ordinal) { "P", "M", "A", "B", "QRP", "QRPP", "LH", "LGT", "T", "R" };

    [GeneratedRegex("^[A-Z0-9]+(/[A-Z0-9]+){0,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronIndicativo();

    [GeneratedRegex("^(.*\\d)[A-Z]+$", RegexOptions.CultureInvariant)]
    private static partial Regex PatronConSufijo();

    /// <summary>Extrae el prefijo.</summary>
    /// <param name="indicativo">Indicativo (con o sin barras).</param>
    /// <returns>Prefijo, o nulo si no cuenta (movil maritimo o aeronautico) o no es valido.</returns>
    public static string? Extraer(string? indicativo)
    {
        string c = (indicativo ?? string.Empty).Trim().ToUpperInvariant();
        if (!PatronIndicativo().IsMatch(c))
        {
            return null;
        }

        List<string> partes = [.. c.Split('/')];
        if (partes.Exists(p => p is "MM" or "AM"))
        {
            return null;
        }

        partes = partes.Where(p => partes.Count == 1 || !_sufijosIgnorados.Contains(p)).ToList();
        string? digito = partes.FirstOrDefault(p => p.Length == 1 && char.IsDigit(p[0]));
        List<string> resto = partes.Where(p => !(p.Length == 1 && char.IsDigit(p[0]))).ToList();
        if (resto.Count == 0)
        {
            return null;
        }

        List<string> completos = resto.Where(EsIndicativoCompleto).ToList();
        string? baseCall = completos.Count == 0 ? null : completos.OrderBy(p => p.Length).Last();
        if (baseCall is null)
        {
            return PrefijoDeVisita(resto[0]);
        }

        List<string> otros = resto.Where(p => !ReferenceEquals(p, baseCall) && p != baseCall).ToList();
        if (otros.Count > 0)
        {
            return PrefijoDeVisita(otros[0]);
        }

        string prefijo = PrefijoBase(baseCall);
        if (digito is not null)
        {
            prefijo = prefijo.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') + digito;
        }

        return prefijo.Length == 0 ? null : prefijo;
    }

    private static bool EsIndicativoCompleto(string p) => p.Length >= 3 && PatronConSufijo().IsMatch(p);

    private static string PrefijoBase(string llamada)
    {
        Match m = PatronConSufijo().Match(llamada);
        if (m.Success)
        {
            return m.Groups[1].Value;
        }

        if (llamada.Any(char.IsDigit))
        {
            return llamada;
        }

        return llamada.Length >= 2 ? llamada[..2] + "0" : llamada + "0";
    }

    private static string PrefijoDeVisita(string visita)
    {
        if (char.IsDigit(visita[^1]))
        {
            return visita;
        }

        Match m = PatronConSufijo().Match(visita);
        return m.Success ? m.Groups[1].Value : visita + "0";
    }
}

/// <summary>Definicion de un premio (dato versionado, no codigo).</summary>
public sealed class DefinicionPremio
{
    /// <summary>Identificador estable (iota, wpx, marathon, pota_cazador, sota_cazador).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Nombre visible.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Version de la definicion.</summary>
    public int Version { get; set; } = 1;

    /// <summary>true solo si las reglas se han contrastado con la fuente oficial.</summary>
    public bool Verificada { get; set; }

    /// <summary>Enlace a las reglas oficiales.</summary>
    public string UrlReglas { get; set; } = string.Empty;

    /// <summary>Tipo de elemento que se cuenta: iota, wpx, marathon, pota o sota.</summary>
    public string Elemento { get; set; } = string.Empty;

    /// <summary>Umbrales de diploma o endoso.</summary>
    public List<int> Umbrales { get; set; } = [];

    /// <summary>true si solo cuentan los contactos del ano natural elegido.</summary>
    public bool AnioNatural { get; set; }
}

/// <summary>Carga definiciones de premio desde JSON.</summary>
public static class CargadorDefinicionesPremio
{
    private static readonly JsonSerializerOptions _opciones = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Elementos admitidos.</summary>
    public static readonly IReadOnlyList<string> ElementosValidos = ["iota", "wpx", "marathon", "pota", "sota"];

    private sealed class Documento
    {
        /// <summary>Premios definidos.</summary>
        public List<DefinicionPremio> Premios { get; set; } = [];
    }

    /// <summary>Parsea el documento; descarta las definiciones invalidas.</summary>
    /// <param name="json">Contenido JSON con la propiedad "premios".</param>
    /// <returns>Definiciones validas.</returns>
    public static IReadOnlyList<DefinicionPremio> Parsear(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            Documento? d = JsonSerializer.Deserialize<Documento>(json, _opciones);
            return d?.Premios.Where(p => !string.IsNullOrWhiteSpace(p.Id) && ElementosValidos.Contains(p.Elemento, StringComparer.Ordinal)).ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

/// <summary>Un umbral de premio y si se alcanza trabajado y confirmado.</summary>
/// <param name="Valor">Umbral.</param>
/// <param name="Trabajado">true si los trabajados lo alcanzan.</param>
/// <param name="Confirmado">true si los confirmados lo alcanzan.</param>
public sealed record UmbralAlcanzado(int Valor, bool Trabajado, bool Confirmado);

/// <summary>Progreso de un premio.</summary>
/// <param name="Id">Identificador del premio.</param>
/// <param name="Nombre">Nombre.</param>
/// <param name="Version">Version de la definicion.</param>
/// <param name="Verificada">true si la definicion esta contrastada con la fuente oficial.</param>
/// <param name="UrlReglas">Reglas oficiales.</param>
/// <param name="Trabajados">Elementos trabajados distintos.</param>
/// <param name="Confirmados">Elementos confirmados distintos.</param>
/// <param name="Total">Total conocido de elementos (nulo si no se conoce).</param>
/// <param name="ElementosTrabajados">Elementos trabajados.</param>
/// <param name="ElementosConfirmados">Elementos confirmados.</param>
/// <param name="Faltantes">Elementos que faltan (vacio si el universo no se conoce).</param>
/// <param name="Umbrales">Umbrales y su estado.</param>
/// <param name="PorBanda">Elementos distintos por banda.</param>
/// <param name="PorModo">Elementos distintos por modo.</param>
/// <param name="Anio">Ano natural aplicado (nulo si no es anual).</param>
public sealed record ProgresoPremio(
    string Id,
    string Nombre,
    int Version,
    bool Verificada,
    string UrlReglas,
    int Trabajados,
    int Confirmados,
    int? Total,
    IReadOnlyList<string> ElementosTrabajados,
    IReadOnlyList<string> ElementosConfirmados,
    IReadOnlyList<string> Faltantes,
    IReadOnlyList<UmbralAlcanzado> Umbrales,
    IReadOnlyDictionary<string, int> PorBanda,
    IReadOnlyDictionary<string, int> PorModo,
    int? Anio);

/// <summary>Contacto reducido a lo que necesitan los premios.</summary>
/// <param name="QsoId">Identificador.</param>
/// <param name="Indicativo">Indicativo del corresponsal.</param>
/// <param name="FechaUtc">Fecha UTC.</param>
/// <param name="Banda">Banda.</param>
/// <param name="Modo">Modo (nombre ADIF).</param>
/// <param name="Referencias">Referencias del contacto por tipo.</param>
public sealed record ContactoPremio(Guid QsoId, string Indicativo, DateTimeOffset FechaUtc, string? Banda, string Modo, IReadOnlyDictionary<TipoReferenciaPremio, string> Referencias)
{
    /// <summary>Construye el contacto desde un QSO y sus referencias.</summary>
    /// <param name="qso">Contacto.</param>
    /// <param name="referencias">Referencias del contacto.</param>
    /// <returns>Contacto reducido.</returns>
    public static ContactoPremio Desde(Qso qso, IEnumerable<ReferenciaPremioQso> referencias)
    {
        ArgumentNullException.ThrowIfNull(qso);
        ArgumentNullException.ThrowIfNull(referencias);
        Dictionary<TipoReferenciaPremio, string> mapa = referencias.Where(r => r.QsoId == qso.Id).GroupBy(r => r.Tipo).ToDictionary(g => g.Key, g => g.First().Valor);
        return new ContactoPremio(qso.Id, qso.IndicativoContacto.Valor, qso.FechaHoraInicio.ToUniversalTime(), qso.Frecuencia.ObtenerBanda() is BandaRadio banda ? NombresBanda.Corto(banda) : null, qso.Modo.ObtenerNombreAdif(), mapa);
    }
}

/// <summary>Motor de premios declarativo.</summary>
public interface IMotorPremios
{
    /// <summary>Definiciones cargadas.</summary>
    IReadOnlyList<DefinicionPremio> Definiciones { get; }

    /// <summary>Calcula el progreso de todos los premios.</summary>
    /// <param name="contactos">Contactos.</param>
    /// <param name="confirmados">Contactos confirmados (un contacto solo enviado NO esta aqui).</param>
    /// <param name="anio">Ano natural para los premios anuales (nulo = actual).</param>
    /// <returns>Progresos.</returns>
    IReadOnlyList<ProgresoPremio> Calcular(IReadOnlyList<ContactoPremio> contactos, IReadOnlySet<Guid> confirmados, int? anio = null);

    /// <summary>Calcula un premio.</summary>
    /// <param name="id">Identificador.</param>
    /// <param name="contactos">Contactos.</param>
    /// <param name="confirmados">Confirmados.</param>
    /// <param name="anio">Ano natural.</param>
    /// <returns>Progreso o nulo si no existe.</returns>
    ProgresoPremio? Calcular(string id, IReadOnlyList<ContactoPremio> contactos, IReadOnlySet<Guid> confirmados, int? anio = null);
}
