using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RadioAficionado.Compartido.Plataforma;

/// <summary>Permisos acotados de las credenciales locales de la interfaz del Servicio.</summary>
public static class PermisosLocales
{
    /// <summary>Leer informacion (estado, contactos, ajustes no sensibles).</summary>
    public const string Lectura = "lectura";

    /// <summary>Anadir, modificar o importar contactos del libro de guardia.</summary>
    public const string EscrituraLog = "escritura-log";

    /// <summary>Controlar la radio, el rotor, packet y otros equipos (puede transmitir).</summary>
    public const string Control = "control";

    /// <summary>Cambiar la configuracion, copias, extensiones y credenciales.</summary>
    public const string Config = "config";

    /// <summary>Todos los permisos conocidos.</summary>
    public static readonly IReadOnlyList<string> Todos = [Lectura, EscrituraLog, Control, Config];

    /// <summary>Indica si un permiso existe.</summary>
    /// <param name="permiso">Nombre del permiso.</param>
    /// <returns>True si es uno de los conocidos.</returns>
    public static bool Existe(string? permiso) => permiso is not null && Todos.Contains(permiso, StringComparer.Ordinal);
}

/// <summary>
/// Decide que permiso exige cada punto de acceso de la interfaz local. Una sola tabla, probada, para que ninguna ruta nueva quede sin proteger por
/// olvido: por defecto una escritura exige <see cref="PermisosLocales.Config"/>.
/// </summary>
public static class PoliticaPermisosApi
{
    private static readonly string[] _prefijosControl =
    [
        "/api/rig", "/api/ptt", "/api/control-rig", "/api/seguimiento-satelites", "/api/packet", "/api/sdr", "/api/rotador", "/api/demo", "/api/emergencias"
    ];

    private static readonly string[] _prefijosLogEscritura = ["/api/logbook", "/api/activaciones", "/api/contest", "/api/interop"];

    private static readonly string[] _lecturasSensibles =
    [
        "/api/plataforma/credenciales", "/api/plataforma/exportar", "/api/plataforma/diagnostico", "/api/plataforma/extensiones", "/api/plataforma/telemetria", "/api/plataforma/webhooks",
        "/api/plataforma/copias", "/api/plataforma/auditoria", "/api/plataforma/ajustes", "/api/plataforma/carpeta-datos", "/api/plataforma/actualizaciones",
        // M6 (auditoria 2026-11-26): datos privados que una credencial de solo lectura no debe leer (buzon de Winlink, emergencias, estacion compartida...).
        "/api/correo", "/api/emergencias", "/api/estacion", "/api/servicios-linea", "/api/confirmaciones", "/api/demo"
    ];

    /// <summary>Permiso necesario para una peticion.</summary>
    /// <param name="metodo">Metodo HTTP.</param>
    /// <param name="ruta">Ruta (por ejemplo <c>/api/logbook/registrar</c>).</param>
    /// <returns>El permiso exigido.</returns>
    public static string Requerido(string metodo, string ruta)
    {
        string r = (ruta ?? string.Empty).ToLowerInvariant();
        bool lectura = string.Equals(metodo, "GET", StringComparison.OrdinalIgnoreCase)
            || string.Equals(metodo, "HEAD", StringComparison.OrdinalIgnoreCase)
            || string.Equals(metodo, "OPTIONS", StringComparison.OrdinalIgnoreCase);
        if (lectura)
        {
            return _lecturasSensibles.Any(p => r.StartsWith(p, StringComparison.Ordinal)) ? PermisosLocales.Config : PermisosLocales.Lectura;
        }

        if (_prefijosControl.Any(p => r.StartsWith(p, StringComparison.Ordinal)))
        {
            return PermisosLocales.Control;
        }

        if (_prefijosLogEscritura.Any(p => r.StartsWith(p, StringComparison.Ordinal)))
        {
            return PermisosLocales.EscrituraLog;
        }

        return PermisosLocales.Config;
    }
}

/// <summary>Un error de validacion de un manifiesto de extension.</summary>
/// <param name="Campo">Campo afectado.</param>
/// <param name="Codigo">Codigo estable del motivo.</param>
public sealed record ErrorManifiesto(string Campo, string Codigo);

/// <summary>Contribucion de datos de una extension (tema, idioma, plantilla, tabla).</summary>
/// <param name="Tipo">Tipo: <c>tema</c>, <c>idioma</c>, <c>plantilla</c> o <c>tabla</c>.</param>
/// <param name="Fichero">Fichero dentro de la carpeta de la extension.</param>
public sealed record ContribucionExtension(string Tipo, string Fichero);

/// <summary>
/// Manifiesto de una extension (<c>extension.json</c>). Solo datos y procesos externos: nunca se carga codigo de la extension en la aplicacion.
/// </summary>
/// <param name="Id">Identificador estable (minusculas, digitos, punto y guion).</param>
/// <param name="Nombre">Nombre visible.</param>
/// <param name="Version">Version (X.Y o X.Y.Z).</param>
/// <param name="Tipo"><c>datos</c> o <c>proceso</c>.</param>
/// <param name="Descripcion">Para que sirve (se muestra al conceder permisos).</param>
/// <param name="Permisos">Permisos que pide (de <see cref="PermisosLocales"/>).</param>
/// <param name="Contribuciones">Datos que aporta (extensiones de datos).</param>
/// <param name="Comando">Programa externo relativo a la carpeta (extensiones de proceso). No se ejecuta desde la aplicacion: lo lanza el usuario.</param>
public sealed record ManifiestoExtension(
    string Id,
    string Nombre,
    string Version,
    string Tipo,
    string? Descripcion,
    IReadOnlyList<string> Permisos,
    IReadOnlyList<ContribucionExtension>? Contribuciones,
    string? Comando)
{
    /// <summary>Nombre del manifiesto dentro de la carpeta de la extension.</summary>
    public const string NombreFichero = "extension.json";

    /// <summary>Tipos de contribucion admitidos.</summary>
    public static readonly IReadOnlyList<string> TiposContribucion = ["tema", "idioma", "plantilla", "tabla"];

    private static readonly Regex _patronId = new("^[a-z0-9][a-z0-9.-]{2,63}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    /// <summary>Lee un manifiesto de texto JSON.</summary>
    /// <param name="json">JSON.</param>
    /// <returns>Manifiesto o nulo si no es JSON legible.</returns>
    public static ManifiestoExtension? Leer(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ManifiestoExtension>(json, _json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Serializa el manifiesto.</summary>
    /// <returns>JSON.</returns>
    public string ALJson() => JsonSerializer.Serialize(this, _json);

    /// <summary>Valida el manifiesto.</summary>
    /// <returns>Lista de errores (vacia si es valido).</returns>
    public IReadOnlyList<ErrorManifiesto> Validar()
    {
        List<ErrorManifiesto> errores = [];
        if (string.IsNullOrWhiteSpace(Id) || !_patronId.IsMatch(Id))
        {
            errores.Add(new ErrorManifiesto("id", "id_invalido"));
        }

        if (string.IsNullOrWhiteSpace(Nombre) || Nombre.Length > 80)
        {
            errores.Add(new ErrorManifiesto("nombre", "nombre_invalido"));
        }

        if (string.IsNullOrWhiteSpace(Version) || !System.Version.TryParse(Version, out System.Version? v) || v.Major < 0)
        {
            errores.Add(new ErrorManifiesto("version", "version_invalida"));
        }

        bool esDatos = string.Equals(Tipo, "datos", StringComparison.Ordinal);
        bool esProceso = string.Equals(Tipo, "proceso", StringComparison.Ordinal);
        if (!esDatos && !esProceso)
        {
            errores.Add(new ErrorManifiesto("tipo", "tipo_invalido"));
        }

        if (Permisos is null)
        {
            errores.Add(new ErrorManifiesto("permisos", "permisos_ausentes"));
        }
        else
        {
            foreach (string permiso in Permisos.Where(p => !PermisosLocales.Existe(p)))
            {
                errores.Add(new ErrorManifiesto("permisos", "permiso_desconocido:" + permiso));
            }
        }

        if (esDatos)
        {
            if (Contribuciones is null || Contribuciones.Count == 0)
            {
                errores.Add(new ErrorManifiesto("contribuciones", "sin_contribuciones"));
            }
            else
            {
                foreach (ContribucionExtension c in Contribuciones)
                {
                    if (!TiposContribucion.Contains(c.Tipo, StringComparer.Ordinal))
                    {
                        errores.Add(new ErrorManifiesto("contribuciones", "tipo_contribucion_invalido:" + c.Tipo));
                    }

                    if (!EsRutaRelativaSegura(c.Fichero))
                    {
                        errores.Add(new ErrorManifiesto("contribuciones", "ruta_insegura:" + c.Fichero));
                    }
                }
            }
        }

        if (esProceso && (string.IsNullOrWhiteSpace(Comando) || !EsRutaRelativaSegura(Comando)))
        {
            errores.Add(new ErrorManifiesto("comando", "comando_invalido"));
        }

        return errores;
    }

    /// <summary>Indica si una ruta es relativa y no sale de la carpeta (sin <c>..</c>, sin raiz, sin unidad).</summary>
    /// <param name="ruta">Ruta a comprobar.</param>
    /// <returns>True si es segura.</returns>
    public static bool EsRutaRelativaSegura(string? ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta) || ruta.Contains('\0') || Path.IsPathRooted(ruta) || ruta.Contains(':'))
        {
            return false;
        }

        string[] partes = ruta.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return partes.Length > 0 && partes.All(p => p != ".." && p != ".");
    }
}

/// <summary>Firma de mensajes de webhook con HMAC-SHA256 (el receptor la verifica con el secreto compartido).</summary>
public static class FirmaWebhook
{
    /// <summary>Nombre de la cabecera con la firma.</summary>
    public const string CabeceraFirma = "X-RadioAficionado-Firma";

    /// <summary>Nombre de la cabecera con la marca de tiempo (segundos Unix) que forma parte de lo firmado.</summary>
    public const string CabeceraMarcaTiempo = "X-RadioAficionado-Marca";

    /// <summary>Calcula la firma <c>sha256=hex</c> de <c>marca.cuerpo</c>.</summary>
    /// <param name="secreto">Secreto compartido.</param>
    /// <param name="marcaTiempoUnix">Marca de tiempo en segundos Unix.</param>
    /// <param name="cuerpo">Cuerpo exacto enviado.</param>
    /// <returns>Valor de la cabecera de firma.</returns>
    public static string Firmar(string secreto, long marcaTiempoUnix, string cuerpo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secreto);
        byte[] mensaje = Encoding.UTF8.GetBytes(marcaTiempoUnix.ToString(CultureInfo.InvariantCulture) + "." + cuerpo);
        byte[] mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), mensaje);
        return "sha256=" + Convert.ToHexString(mac).ToLowerInvariant();
    }

    /// <summary>Verifica una firma recibida (tiempo constante y ventana de tiempo contra repeticiones).</summary>
    /// <param name="secreto">Secreto compartido.</param>
    /// <param name="marcaTiempoUnix">Marca recibida.</param>
    /// <param name="cuerpo">Cuerpo recibido.</param>
    /// <param name="firmaRecibida">Firma recibida.</param>
    /// <param name="ahora">Hora actual.</param>
    /// <param name="tolerancia">Diferencia maxima admitida con la hora actual.</param>
    /// <returns>True si es autentica y reciente.</returns>
    public static bool Verificar(string secreto, long marcaTiempoUnix, string cuerpo, string firmaRecibida, DateTimeOffset ahora, TimeSpan tolerancia)
    {
        if (string.IsNullOrWhiteSpace(firmaRecibida) || Math.Abs(ahora.ToUnixTimeSeconds() - marcaTiempoUnix) > tolerancia.TotalSeconds)
        {
            return false;
        }

        string esperada = Firmar(secreto, marcaTiempoUnix, cuerpo);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(esperada), Encoding.ASCII.GetBytes(firmaRecibida.Trim().ToLowerInvariant()));
    }
}
