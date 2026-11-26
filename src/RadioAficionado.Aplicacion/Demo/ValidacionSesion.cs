using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadioAficionado.Dominio.Demo;

namespace RadioAficionado.Aplicacion.Demo;

/// <summary>Una parte de una sesion: ruta relativa y tamano.</summary>
/// <param name="Ruta">Ruta relativa dentro de la sesion (con <c>/</c>).</param>
/// <param name="Tamano">Tamano sin comprimir en bytes.</param>
public sealed record EntradaContenido(string Ruta, long Tamano);

/// <summary>Contenido de una sesion (archivo <c>.rasesion</c>, carpeta o memoria) tratado siempre como dato no confiable.</summary>
public interface IContenidoSesion
{
    /// <summary>Partes del contenido.</summary>
    IReadOnlyCollection<EntradaContenido> Entradas { get; }

    /// <summary>Abre una parte para lectura.</summary>
    /// <param name="ruta">Ruta relativa (ya validada).</param>
    /// <returns>Flujo de lectura.</returns>
    Stream Abrir(string ruta);
}

/// <summary>Contenido en memoria (pruebas y exportaciones).</summary>
public sealed class ContenidoSesionEnMemoria : IContenidoSesion
{
    private readonly Dictionary<string, byte[]> _partes = new(StringComparer.Ordinal);

    /// <summary>Anade o sustituye una parte.</summary>
    /// <param name="ruta">Ruta relativa.</param>
    /// <param name="datos">Bytes.</param>
    /// <returns>Este mismo contenido.</returns>
    public ContenidoSesionEnMemoria Con(string ruta, byte[] datos)
    {
        _partes[ruta] = datos;
        return this;
    }

    /// <summary>Anade o sustituye una parte de texto UTF-8.</summary>
    /// <param name="ruta">Ruta relativa.</param>
    /// <param name="texto">Texto.</param>
    /// <returns>Este mismo contenido.</returns>
    public ContenidoSesionEnMemoria Con(string ruta, string texto) => Con(ruta, Encoding.UTF8.GetBytes(texto));

    /// <inheritdoc />
    public IReadOnlyCollection<EntradaContenido> Entradas => _partes.Select(p => new EntradaContenido(p.Key, p.Value.LongLength)).ToList();

    /// <inheritdoc />
    public Stream Abrir(string ruta) => new MemoryStream(_partes[ruta], false);
}

/// <summary>Limites que se aplican al abrir una sesion recibida (proteccion contra archivos maliciosos).</summary>
/// <param name="MaxFicheros">Numero maximo de partes.</param>
/// <param name="MaxTamanoTotalBytes">Tamano total maximo sin comprimir.</param>
/// <param name="MaxTamanoParteBytes">Tamano maximo de una parte.</param>
/// <param name="MaxTamanoManifiestoBytes">Tamano maximo del manifiesto.</param>
/// <param name="MaxEventos">Numero maximo de eventos.</param>
/// <param name="MaxLineaEventoBytes">Tamano maximo de una linea de eventos.</param>
public sealed record LimitesSesion(int MaxFicheros, long MaxTamanoTotalBytes, long MaxTamanoParteBytes, long MaxTamanoManifiestoBytes, int MaxEventos, int MaxLineaEventoBytes)
{
    /// <summary>Limites por defecto.</summary>
    public static LimitesSesion PorDefecto { get; } = new(4000, 1L << 30, 512L << 20, 1L << 20, 2_000_000, 64 * 1024);
}

/// <summary>Sesion leida y validada: manifiesto y eventos.</summary>
/// <param name="Manifiesto">Manifiesto ya migrado a la version actual.</param>
/// <param name="Eventos">Eventos en orden.</param>
/// <param name="Resultado">Resultado de la validacion con avisos.</param>
public sealed record SesionLeida(ManifiestoSesion Manifiesto, IReadOnlyList<EventoSesion> Eventos, ResultadoValidacionSesion Resultado);

/// <summary>Nombres de las partes del formato <c>.rasesion</c> v1.</summary>
public static class PartesSesion
{
    /// <summary>Manifiesto.</summary>
    public const string Manifiesto = "manifiesto.json";

    /// <summary>Eventos (un JSON por linea).</summary>
    public const string Eventos = "eventos.jsonl";

    /// <summary>Espectro opcional.</summary>
    public const string Espectro = "espectro.bin";

    /// <summary>Trafico UDP opcional (compatible con el grabador UDP).</summary>
    public const string Udp = "udp.jsonl";

    /// <summary>Prefijo de los segmentos de audio.</summary>
    public const string CarpetaAudio = "audio/";
}

/// <summary>Validacion estricta de sesiones (rutas, limites, version, huellas) y lectura tolerante de eventos.</summary>
public static class ValidadorSesion
{
    /// <summary>Comprueba si una ruta de parte es segura: relativa, sin <c>..</c>, sin unidad ni caracteres de control.</summary>
    /// <param name="ruta">Ruta de la parte.</param>
    /// <returns>True si es segura.</returns>
    public static bool RutaSegura(string? ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta) || ruta.Length > 200)
        {
            return false;
        }

        if (ruta.StartsWith('/') || ruta.StartsWith('\\') || ruta.Contains(':') || ruta.Contains('\\') || ruta.Any(char.IsControl))
        {
            return false;
        }

        return ruta.Split('/').All(segmento => segmento.Length > 0 && segmento != "." && segmento != "..");
    }

    /// <summary>Valida el contenido de una sesion y la lee.</summary>
    /// <param name="contenido">Contenido (no confiable).</param>
    /// <param name="limites">Limites de seguridad.</param>
    /// <param name="tolerante">True para abrir solo lo valido (recuperacion): huellas distintas o eventos truncados pasan a avisos.</param>
    /// <returns>Sesion leida o resultado de rechazo.</returns>
    public static (SesionLeida? Sesion, ResultadoValidacionSesion Resultado) Leer(IContenidoSesion contenido, LimitesSesion? limites = null, bool tolerante = false)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        try
        {
            return LeerInterno(contenido, limites, tolerante);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or KeyNotFoundException)
        {
            // Contenedor corrupto o parte que miente sobre su tamano: se rechaza sin tocar nada fuera de la sesion.
            return (null, new ResultadoValidacionSesion(false, null, new[] { "Demo_Err_ArchivoCorrupto" }, Array.Empty<string>(), null));
        }
    }

    private static (SesionLeida? Sesion, ResultadoValidacionSesion Resultado) LeerInterno(IContenidoSesion contenido, LimitesSesion? limites, bool tolerante)
    {
        LimitesSesion lim = limites ?? LimitesSesion.PorDefecto;
        List<string> errores = new();
        List<string> avisos = new();

        IReadOnlyCollection<EntradaContenido> entradas = contenido.Entradas;
        if (entradas.Count > lim.MaxFicheros)
        {
            errores.Add("Demo_Err_DemasiadosFicheros");
            return (null, Rechazo(null, errores, avisos, null));
        }

        long total = 0;
        foreach (EntradaContenido entrada in entradas)
        {
            if (!RutaSegura(entrada.Ruta))
            {
                errores.Add("Demo_Err_RutaSospechosa");
                return (null, Rechazo(null, errores, avisos, null));
            }

            total += entrada.Tamano;
            if (entrada.Tamano > lim.MaxTamanoParteBytes || total > lim.MaxTamanoTotalBytes || entrada.Tamano < 0)
            {
                errores.Add("Demo_Err_TamanoDesproporcionado");
                return (null, Rechazo(null, errores, avisos, null));
            }
        }

        EntradaContenido? entradaManifiesto = entradas.FirstOrDefault(e => e.Ruta == PartesSesion.Manifiesto);
        if (entradaManifiesto is null)
        {
            errores.Add("Demo_Err_SesionSinManifiesto");
            return (null, Rechazo(null, errores, avisos, null));
        }

        if (entradaManifiesto.Tamano > lim.MaxTamanoManifiestoBytes)
        {
            errores.Add("Demo_Err_TamanoDesproporcionado");
            return (null, Rechazo(null, errores, avisos, null));
        }

        JsonObject? raiz;
        try
        {
            using Stream flujo = contenido.Abrir(PartesSesion.Manifiesto);
            raiz = JsonNode.Parse(flujo, null, new JsonDocumentOptions { MaxDepth = 16 }) as JsonObject;
        }
        catch (JsonException)
        {
            raiz = null;
        }

        if (raiz is null)
        {
            errores.Add("Demo_Err_ManifiestoInvalido");
            return (null, Rechazo(null, errores, avisos, null));
        }

        MigracionManifiesto migracion = MigradorSesion.Migrar(raiz);
        if (migracion.VersionNoSoportada)
        {
            errores.Add("Demo_Err_VersionNoSoportada");
            return (null, Rechazo(null, errores, avisos, migracion.VersionAplicacionNecesaria ?? "?"));
        }

        if (migracion.Manifiesto is null)
        {
            errores.Add("Demo_Err_ManifiestoInvalido");
            return (null, Rechazo(null, errores, avisos, null));
        }

        ManifiestoSesion manifiesto = migracion.Manifiesto;
        if (migracion.Migrado)
        {
            avisos.Add("Demo_Aviso_SesionMigrada");
        }

        // Huellas: detectan corrupcion, no autoria.
        foreach (EntradaContenido entrada in entradas.Where(e => e.Ruta != PartesSesion.Manifiesto))
        {
            if (!manifiesto.Huellas.TryGetValue(entrada.Ruta, out string? esperada))
            {
                avisos.Add("Demo_Aviso_ParteSinHuella");
                continue;
            }

            using Stream flujo = contenido.Abrir(entrada.Ruta);
            string real = Convert.ToHexString(SHA256.HashData(flujo)).ToLowerInvariant();
            if (!string.Equals(real, esperada, StringComparison.OrdinalIgnoreCase))
            {
                if (tolerante)
                {
                    avisos.Add("Demo_Aviso_HuellaNoCoincide");
                }
                else
                {
                    errores.Add("Demo_Err_HuellaNoCoincide");
                }
            }
        }

        if (errores.Count > 0)
        {
            return (null, Rechazo(manifiesto, errores, avisos, null));
        }

        List<EventoSesion> eventos = LeerEventos(contenido, entradas, manifiesto, lim, tolerante, errores, avisos);
        if (errores.Count > 0)
        {
            return (null, Rechazo(manifiesto, errores, avisos, null));
        }

        ResultadoValidacionSesion resultado = new(true, manifiesto, errores, avisos.Distinct().ToList(), null);
        return (new SesionLeida(manifiesto, eventos, resultado), resultado);
    }

    private static List<EventoSesion> LeerEventos(IContenidoSesion contenido, IReadOnlyCollection<EntradaContenido> entradas, ManifiestoSesion manifiesto, LimitesSesion lim, bool tolerante, List<string> errores, List<string> avisos)
    {
        List<EventoSesion> eventos = new();
        if (!entradas.Any(e => e.Ruta == PartesSesion.Eventos))
        {
            return eventos;
        }

        using Stream flujo = contenido.Abrir(PartesSesion.Eventos);
        using StreamReader lector = new(flujo, Encoding.UTF8);
        long numero = 0;
        string? linea;
        while ((linea = lector.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(linea))
            {
                continue;
            }

            if (Encoding.UTF8.GetByteCount(linea) > lim.MaxLineaEventoBytes || eventos.Count >= lim.MaxEventos)
            {
                errores.Add("Demo_Err_TamanoDesproporcionado");
                return eventos;
            }

            EventoSesion? evento = null;
            try
            {
                evento = JsonSerializer.Deserialize<EventoSesion>(linea, OpcionesJsonSesion.Opciones);
            }
            catch (JsonException)
            {
                evento = null;
            }

            if (evento is null || string.IsNullOrWhiteSpace(evento.Tipo))
            {
                // Linea invalida: lo normal tras un cierre brusco es que sea la ultima (truncada). Se conserva lo anterior.
                if (tolerante)
                {
                    avisos.Add("Demo_Aviso_EventosTruncados");
                    return eventos;
                }

                errores.Add("Demo_Err_EventosInvalidos");
                return eventos;
            }

            numero++;
            if (evento.Orden == 0)
            {
                evento.Orden = numero;
            }

            if (evento.Utc == default)
            {
                evento.Utc = manifiesto.InicioUtc.AddSeconds(evento.TiempoRelativoSegundos);
            }

            eventos.Add(evento);
        }

        return eventos;
    }

    private static ResultadoValidacionSesion Rechazo(ManifiestoSesion? manifiesto, List<string> errores, List<string> avisos, string? versionNecesaria) =>
        new(false, manifiesto, errores.ToList(), avisos.ToList(), versionNecesaria);

    /// <summary>Calcula la huella SHA-256 (hex en minusculas) de unos bytes.</summary>
    /// <param name="datos">Bytes.</param>
    /// <returns>Huella.</returns>
    public static string Huella(ReadOnlySpan<byte> datos) => Convert.ToHexString(SHA256.HashData(datos)).ToLowerInvariant();

    /// <summary>Convierte un numero a texto invariante (utilidad para los nombres de segmentos).</summary>
    /// <param name="valor">Valor.</param>
    /// <returns>Texto.</returns>
    internal static string Inv(long valor) => valor.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Resultado de migrar un manifiesto.</summary>
/// <param name="Manifiesto">Manifiesto en la version actual (nulo si no se pudo interpretar).</param>
/// <param name="Migrado">True si venia de una version anterior.</param>
/// <param name="VersionNoSoportada">True si el formato es de una version mayor.</param>
/// <param name="VersionAplicacionNecesaria">Version de la aplicacion necesaria (la que grabo la sesion, si consta).</param>
public sealed record MigracionManifiesto(ManifiestoSesion? Manifiesto, bool Migrado, bool VersionNoSoportada, string? VersionAplicacionNecesaria);

/// <summary>
/// Migra manifiestos de versiones anteriores del formato. La version 0.9 (previa, usada en las sesiones de ejemplo de las pruebas) llamaba
/// <c>version</c> a la version del esquema, <c>inicio</c> al inicio y <c>duracion</c> a la duracion.
/// </summary>
public static class MigradorSesion
{
    /// <summary>Migra un manifiesto a la version actual o indica que es de una version mayor.</summary>
    /// <param name="raiz">Objeto JSON del manifiesto.</param>
    /// <returns>Resultado de la migracion.</returns>
    public static MigracionManifiesto Migrar(JsonObject raiz)
    {
        ArgumentNullException.ThrowIfNull(raiz);
        string? version = LeerTexto(raiz, "versionEsquema") ?? LeerTexto(raiz, "version");
        if (!TryMayor(version, out int mayor))
        {
            return new MigracionManifiesto(null, false, false, null);
        }

        if (mayor > ManifiestoSesion.VersionMayorSoportada)
        {
            return new MigracionManifiesto(null, false, true, LeerTexto(raiz, "versionAplicacion") ?? LeerTexto(raiz, "app"));
        }

        bool migrado = false;
        if (mayor < 1)
        {
            migrado = true;
            Renombrar(raiz, "version", "versionEsquema");
            Renombrar(raiz, "inicio", "inicioUtc");
            Renombrar(raiz, "duracion", "duracionSegundos");
            Renombrar(raiz, "app", "versionAplicacion");
            raiz["versionEsquema"] = ManifiestoSesion.VersionActual;
        }

        try
        {
            ManifiestoSesion? manifiesto = raiz.Deserialize<ManifiestoSesion>(OpcionesJsonSesion.Opciones);
            if (manifiesto is null)
            {
                return new MigracionManifiesto(null, migrado, false, null);
            }

            manifiesto.Etiquetas ??= new List<string>();
            manifiesto.Pistas ??= new List<string>();
            manifiesto.Contadores ??= new Dictionary<string, long>();
            manifiesto.Huellas ??= new Dictionary<string, string>();

            // Un manifiesto de una version menor de la misma mayor (1.x) se conserva tal cual, con sus campos desconocidos.
            return new MigracionManifiesto(manifiesto, migrado, false, null);
        }
        catch (JsonException)
        {
            return new MigracionManifiesto(null, migrado, false, null);
        }
    }

    private static string? LeerTexto(JsonObject raiz, string nombre) =>
        raiz.TryGetPropertyValue(nombre, out JsonNode? nodo) && nodo is JsonValue valor && valor.TryGetValue(out string? texto) ? texto : null;

    private static void Renombrar(JsonObject raiz, string antiguo, string nuevo)
    {
        if (raiz.TryGetPropertyValue(antiguo, out JsonNode? nodo) && !raiz.ContainsKey(nuevo))
        {
            raiz.Remove(antiguo);
            raiz[nuevo] = nodo;
        }
    }

    private static bool TryMayor(string? version, out int mayor)
    {
        mayor = 0;
        if (string.IsNullOrWhiteSpace(version))
        {
            return false;
        }

        string primero = version.Split('.')[0];
        return int.TryParse(primero, NumberStyles.None, CultureInfo.InvariantCulture, out mayor);
    }
}
