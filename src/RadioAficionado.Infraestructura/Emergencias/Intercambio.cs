using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadioAficionado.Aplicacion.Emergencias;
using RadioAficionado.Dominio.Emergencias;

namespace RadioAficionado.Infraestructura.Emergencias;

/// <summary>Paquete de intercambio en formato abierto (JSON): sesion, check-ins, trafico y mensajes, con una huella de integridad.</summary>
public sealed class PaqueteEmergencias
{
    /// <summary>Identificador del formato.</summary>
    public const string NombreFormato = "ra-emergencias";

    /// <summary>Formato.</summary>
    public string Formato { get; set; } = NombreFormato;

    /// <summary>Version del formato.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Fecha de exportacion (UTC).</summary>
    public DateTimeOffset Exportado { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>True si contiene datos de ejercicio.</summary>
    public bool Ejercicio { get; set; }

    /// <summary>Sesion de red (opcional).</summary>
    public SesionRed? Sesion { get; set; }

    /// <summary>Check-ins.</summary>
    public List<CheckInRed> CheckIns { get; set; } = new();

    /// <summary>Anotaciones de trafico.</summary>
    public List<EntradaTrafico> Trafico { get; set; } = new();

    /// <summary>Mensajes (con su contenido en claro: el paquete NO va cifrado, avisar al exportar).</summary>
    public List<MensajeEmergencia> Mensajes { get; set; } = new();

    /// <summary>SHA-256 (hexadecimal) del contenido canonico.</summary>
    public string? Huella { get; set; }
}

/// <summary>Textos del documento exportado (es y en).</summary>
/// <param name="Titulo">Titulo del documento.</param>
/// <param name="Ejercicio">Banner de ejercicio.</param>
/// <param name="Sesion">Cabecera de la sesion.</param>
/// <param name="CheckIns">Titulo de check-ins.</param>
/// <param name="Trafico">Titulo de trafico.</param>
/// <param name="Mensajes">Titulo de mensajes.</param>
/// <param name="Indicativo">Columna indicativo.</param>
/// <param name="Nombre">Columna nombre.</param>
/// <param name="Lugar">Columna lugar.</param>
/// <param name="Estado">Columna estado.</param>
/// <param name="Hora">Columna hora.</param>
/// <param name="TraeTrafico">Columna trae trafico.</param>
/// <param name="Descripcion">Columna descripcion.</param>
/// <param name="Numero">Columna numero.</param>
/// <param name="Formulario">Columna formulario.</param>
/// <param name="Direccion">Columna sentido.</param>
/// <param name="Aviso">Aviso de datos personales.</param>
/// <param name="Si">Si.</param>
/// <param name="No">No.</param>
public sealed record TextosExportacion(
    string Titulo, string Ejercicio, string Sesion, string CheckIns, string Trafico, string Mensajes, string Indicativo, string Nombre,
    string Lugar, string Estado, string Hora, string TraeTrafico, string Descripcion, string Numero, string Formulario, string Direccion, string Aviso, string Si, string No)
{
    /// <summary>Textos en espanol.</summary>
    public static TextosExportacion Es { get; } = new(
        "Registro de emergencia", "EJERCICIO - NO ES UNA EMERGENCIA REAL", "Sesion de red", "Check-ins", "Trafico", "Mensajes", "Indicativo", "Nombre",
        "Lugar", "Estado", "Hora (UTC)", "Trae trafico", "Descripcion", "Numero", "Formulario", "Sentido",
        "Este documento puede contener datos personales: tratelo segun la normativa de su pais. Esta herramienta no sustituye a los procedimientos oficiales ni a los avisos de proteccion civil.", "si", "no");

    /// <summary>Textos en ingles.</summary>
    public static TextosExportacion En { get; } = new(
        "Emergency record", "EXERCISE - NOT A REAL EMERGENCY", "Net session", "Check-ins", "Traffic", "Messages", "Call sign", "Name",
        "Location", "Status", "Time (UTC)", "Has traffic", "Description", "Number", "Form", "Direction",
        "This document may contain personal data: handle it according to your country's regulations. This tool does not replace official procedures or civil protection warnings.", "yes", "no");

    /// <summary>Textos para un idioma (ingles si empieza por <c>en</c>; si no, espanol).</summary>
    /// <param name="idioma">Idioma.</param>
    /// <returns>Textos.</returns>
    public static TextosExportacion Para(string? idioma) => (idioma ?? "es").StartsWith("en", StringComparison.OrdinalIgnoreCase) ? En : Es;
}

/// <summary>Exporta mensajes y registros de red a CSV, JSON y HTML imprimible (formatos abiertos, sin librerias externas).</summary>
public static class ExportadorEmergencias
{
    private static readonly JsonSerializerOptions _opciones = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Opciones de serializacion del paquete (las usa tambien el importador).</summary>
    public static JsonSerializerOptions OpcionesJson => _opciones;

    /// <summary>Calcula la huella de integridad de un paquete (no depende del formato del JSON).</summary>
    /// <param name="paquete">Paquete.</param>
    /// <returns>SHA-256 en hexadecimal.</returns>
    public static string CalcularHuella(PaqueteEmergencias paquete)
    {
        ArgumentNullException.ThrowIfNull(paquete);
        StringBuilder canonico = new();
        canonico.Append(paquete.Formato).Append('|').Append(paquete.Version).Append('|').Append(paquete.Ejercicio ? '1' : '0').Append('\n');
        if (paquete.Sesion is SesionRed s)
        {
            canonico.Append("S|").Append(s.Id.ToString("N")).Append('|').Append(s.Nombre).Append('|').Append(s.Incidente).Append('|').Append(s.Canal).Append('|').Append(s.Modo).Append('|').Append(s.EstacionControl)
                .Append('|').Append(s.Inicio.UtcTicks).Append('|').Append(s.Fin?.UtcTicks).Append('|').Append(s.Ejercicio ? '1' : '0').Append('\n');
        }

        foreach (CheckInRed c in paquete.CheckIns.OrderBy(x => x.Id))
        {
            canonico.Append("C|").Append(c.Id.ToString("N")).Append('|').Append(c.SesionId.ToString("N")).Append('|').Append(c.Indicativo).Append('|').Append(c.Nombre).Append('|').Append(c.Lugar).Append('|').Append(c.Notas)
                .Append('|').Append(c.Estado).Append('|').Append(c.TraeTrafico ? '1' : '0').Append('|').Append(c.Hora.UtcTicks).Append('|').Append(string.Join(',', c.HistorialHoras.Select(h => h.UtcTicks))).Append('\n');
        }

        foreach (EntradaTrafico t in paquete.Trafico.OrderBy(x => x.Id))
        {
            canonico.Append("T|").Append(t.Id.ToString("N")).Append('|').Append(t.SesionId.ToString("N")).Append('|').Append(t.Hora.UtcTicks).Append('|').Append(t.Descripcion).Append('|').Append(t.MensajeId?.ToString("N")).Append('\n');
        }

        foreach (MensajeEmergencia m in paquete.Mensajes.OrderBy(x => x.Id))
        {
            canonico.Append("M|").Append(m.Id.ToString("N")).Append('|').Append(m.Incidente).Append('|').Append(m.Numero).Append('|').Append(m.FormularioCodigo).Append('|').Append(m.Estado).Append('|').Append(m.Direccion)
                .Append('|').Append(m.Ejercicio ? '1' : '0').Append('|').Append(m.Creado.UtcTicks);
            foreach (KeyValuePair<string, string> campo in m.Campos.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                canonico.Append('|').Append(campo.Key).Append('=').Append(campo.Value);
            }

            canonico.Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonico.ToString())));
    }

    /// <summary>Genera el JSON del paquete con su huella.</summary>
    /// <param name="paquete">Paquete (se rellena su huella).</param>
    /// <returns>Bytes UTF-8.</returns>
    public static byte[] Json(PaqueteEmergencias paquete)
    {
        ArgumentNullException.ThrowIfNull(paquete);
        paquete.Huella = CalcularHuella(paquete);
        return JsonSerializer.SerializeToUtf8Bytes(paquete, _opciones);
    }

    /// <summary>Genera el CSV de los mensajes del paquete (celdas protegidas contra formulas de hoja de calculo).</summary>
    /// <param name="paquete">Paquete.</param>
    /// <returns>Bytes UTF-8 con BOM.</returns>
    public static byte[] CsvMensajes(PaqueteEmergencias paquete)
    {
        ArgumentNullException.ThrowIfNull(paquete);
        StringBuilder csv = new();
        csv.Append("incidente,numero,sentido,formulario,estado,ejercicio,creado,actualizado,canal,confirmado_por_operador,contenido\r\n");
        foreach (MensajeEmergencia m in paquete.Mensajes.OrderBy(x => x.Creado))
        {
            string contenido = string.Join("; ", m.Campos.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + ": " + k.Value.Replace('\r', ' ').Replace('\n', ' ')));
            csv.Append(string.Join(',', new[]
            {
                CeldaCsv(m.Incidente), CeldaCsv(m.Numero), CeldaCsv(m.Direccion.ToString()), CeldaCsv(m.FormularioCodigo), CeldaCsv(m.Estado.ToString()),
                CeldaCsv(m.Ejercicio ? "true" : "false"), CeldaCsv(Hora(m.Creado)), CeldaCsv(Hora(m.Actualizado)), CeldaCsv(m.Canal ?? string.Empty),
                CeldaCsv(m.ConfirmadoPorOperador ? "true" : "false"), CeldaCsv(contenido)
            })).Append("\r\n");
        }

        return ConBom(csv.ToString());
    }

    /// <summary>Genera el CSV del registro de la red (check-ins y trafico).</summary>
    /// <param name="paquete">Paquete.</param>
    /// <returns>Bytes UTF-8 con BOM.</returns>
    public static byte[] CsvRegistroRed(PaqueteEmergencias paquete)
    {
        ArgumentNullException.ThrowIfNull(paquete);
        StringBuilder csv = new();
        csv.Append("tipo,hora,indicativo,nombre,lugar,estado,trae_trafico,descripcion,historial_horas\r\n");
        foreach (CheckInRed c in paquete.CheckIns.OrderBy(x => x.HistorialHoras.Count > 0 ? x.HistorialHoras[0] : x.Hora))
        {
            csv.Append(string.Join(',', new[]
            {
                "checkin", CeldaCsv(Hora(c.Hora)), CeldaCsv(c.Indicativo), CeldaCsv(c.Nombre), CeldaCsv(c.Lugar), CeldaCsv(c.Estado.ToString()), CeldaCsv(c.TraeTrafico ? "true" : "false"),
                CeldaCsv(c.Notas), CeldaCsv(string.Join(" ", c.HistorialHoras.Select(Hora)))
            })).Append("\r\n");
        }

        foreach (EntradaTrafico t in paquete.Trafico.OrderBy(x => x.Hora))
        {
            csv.Append(string.Join(',', new[] { "trafico", CeldaCsv(Hora(t.Hora)), string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, CeldaCsv(t.Descripcion), string.Empty })).Append("\r\n");
        }

        return ConBom(csv.ToString());
    }

    /// <summary>Genera un HTML imprimible autocontenido (sin scripts ni recursos externos; todo valor se codifica). Lleva la marca de ejercicio si la hay.</summary>
    /// <param name="paquete">Paquete.</param>
    /// <param name="formularios">Definiciones de los formularios por codigo (para las etiquetas); puede estar vacio.</param>
    /// <param name="idioma">Idioma.</param>
    /// <returns>Bytes UTF-8.</returns>
    public static byte[] HtmlImprimible(PaqueteEmergencias paquete, IReadOnlyDictionary<string, DefinicionFormulario> formularios, string idioma)
    {
        ArgumentNullException.ThrowIfNull(paquete);
        ArgumentNullException.ThrowIfNull(formularios);
        TextosExportacion tx = TextosExportacion.Para(idioma);
        bool ejercicio = paquete.Ejercicio || paquete.Mensajes.Any(m => m.Ejercicio) || paquete.Sesion?.Ejercicio == true;
        StringBuilder h = new();
        h.Append("<!DOCTYPE html>\n<html lang=\"").Append(E((idioma ?? "es").StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "es")).Append("\">\n<head>\n<meta charset=\"utf-8\">\n");
        h.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n<title>").Append(E(tx.Titulo)).Append("</title>\n");
        h.Append("<style>body{font-family:sans-serif;margin:1.5rem;color:CanvasText;background:Canvas;}table{border-collapse:collapse;width:100%;margin:.5rem 0 1.5rem;}th,td{border:1px solid currentColor;padding:.25rem .5rem;text-align:left;vertical-align:top;}");
        h.Append(".ejercicio{border:4px solid currentColor;padding:.5rem;font-weight:bold;text-align:center;margin-bottom:1rem;}.aviso{font-size:.85em;margin-top:1.5rem;}article{border:1px solid currentColor;padding:.5rem 1rem;margin:.75rem 0;break-inside:avoid;}");
        h.Append("dt{font-weight:bold;}@media print{body{margin:0;}}</style>\n</head>\n<body>\n");
        if (ejercicio)
        {
            h.Append("<div class=\"ejercicio\" role=\"note\">").Append(E(tx.Ejercicio)).Append("</div>\n");
        }

        h.Append("<h1>").Append(E(tx.Titulo)).Append("</h1>\n");
        if (paquete.Sesion is SesionRed s)
        {
            h.Append("<h2>").Append(E(tx.Sesion)).Append(": ").Append(E(s.Nombre)).Append("</h2>\n<p>")
                .Append(E(s.Canal)).Append(" ").Append(E(s.Modo)).Append(" - ").Append(E(s.EstacionControl)).Append(" - ")
                .Append(E(Hora(s.Inicio))).Append(s.Fin is DateTimeOffset fin ? " / " + E(Hora(fin)) : string.Empty).Append("</p>\n");
        }

        if (paquete.CheckIns.Count > 0)
        {
            h.Append("<h2>").Append(E(tx.CheckIns)).Append("</h2>\n<table><thead><tr>");
            foreach (string col in new[] { tx.Hora, tx.Indicativo, tx.Nombre, tx.Lugar, tx.Estado, tx.TraeTrafico })
            {
                h.Append("<th>").Append(E(col)).Append("</th>");
            }

            h.Append("</tr></thead><tbody>\n");
            foreach (CheckInRed c in paquete.CheckIns.OrderBy(x => x.HistorialHoras.Count > 0 ? x.HistorialHoras[0] : x.Hora))
            {
                h.Append("<tr><td>").Append(E(Hora(c.Hora))).Append("</td><td>").Append(E(c.Indicativo)).Append("</td><td>").Append(E(c.Nombre)).Append("</td><td>").Append(E(c.Lugar)).Append("</td><td>")
                    .Append(E(c.Estado.ToString())).Append("</td><td>").Append(E(c.TraeTrafico ? tx.Si : tx.No)).Append("</td></tr>\n");
            }

            h.Append("</tbody></table>\n");
        }

        if (paquete.Trafico.Count > 0)
        {
            h.Append("<h2>").Append(E(tx.Trafico)).Append("</h2>\n<table><thead><tr><th>").Append(E(tx.Hora)).Append("</th><th>").Append(E(tx.Descripcion)).Append("</th></tr></thead><tbody>\n");
            foreach (EntradaTrafico t in paquete.Trafico.OrderBy(x => x.Hora))
            {
                h.Append("<tr><td>").Append(E(Hora(t.Hora))).Append("</td><td>").Append(E(t.Descripcion)).Append("</td></tr>\n");
            }

            h.Append("</tbody></table>\n");
        }

        if (paquete.Mensajes.Count > 0)
        {
            h.Append("<h2>").Append(E(tx.Mensajes)).Append("</h2>\n");
            foreach (MensajeEmergencia m in paquete.Mensajes.OrderBy(x => x.Creado))
            {
                formularios.TryGetValue(m.FormularioCodigo, out DefinicionFormulario? def);
                string titulo = def is null ? m.FormularioCodigo : ServicioFormularios.Etiqueta(def.Titulo, idioma ?? "es", m.FormularioCodigo);
                h.Append("<article>\n<h3>").Append(E(titulo)).Append(" #").Append(E(m.Numero)).Append("</h3>\n");
                if (m.Ejercicio)
                {
                    h.Append("<p><strong>").Append(E(tx.Ejercicio)).Append("</strong></p>\n");
                }

                h.Append("<p>").Append(E(tx.Estado)).Append(": ").Append(E(m.Estado.ToString())).Append(" - ").Append(E(tx.Direccion)).Append(": ").Append(E(m.Direccion.ToString())).Append(" - ").Append(E(Hora(m.Creado))).Append("</p>\n<dl>\n");
                IEnumerable<string> orden = def is null ? m.Campos.Keys.OrderBy(k => k, StringComparer.Ordinal) : def.Campos.Select(c => c.Id).Where(m.Campos.ContainsKey);
                foreach (string id in orden)
                {
                    CampoFormulario? campo = def?.Campos.FirstOrDefault(c => c.Id == id);
                    string etiqueta = campo is null ? id : ServicioFormularios.Etiqueta(campo.Etiqueta, idioma ?? "es", id);
                    h.Append("<dt>").Append(E(etiqueta)).Append("</dt><dd style=\"white-space:pre-wrap\">").Append(E(m.Campos[id])).Append("</dd>\n");
                }

                h.Append("</dl>\n</article>\n");
            }
        }

        h.Append("<p class=\"aviso\">").Append(E(tx.Aviso)).Append("</p>\n</body>\n</html>\n");
        return Encoding.UTF8.GetBytes(h.ToString());
    }

    private static string E(string texto) => WebUtility.HtmlEncode(texto ?? string.Empty);

    private static string Hora(DateTimeOffset hora) => hora.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static byte[] ConBom(string texto) => new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(texto)).ToArray();

    /// <summary>Protege una celda CSV: comillas dobles y un apostrofo delante si empieza por un caracter que una hoja de calculo interpretaria como formula.</summary>
    /// <param name="valor">Valor.</param>
    /// <returns>Celda lista para escribir.</returns>
    public static string CeldaCsv(string? valor)
    {
        string texto = valor ?? string.Empty;
        if (texto.Length > 0 && texto[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            texto = "'" + texto;
        }

        return "\"" + texto.Replace("\"", "\"\"") + "\"";
    }
}

/// <summary>Resultado de importar un paquete.</summary>
/// <param name="MensajesNuevos">Mensajes guardados.</param>
/// <param name="MensajesDuplicados">Mensajes que ya estaban (no se duplican).</param>
/// <param name="Sesiones">Sesiones nuevas.</param>
/// <param name="CheckIns">Check-ins nuevos.</param>
/// <param name="Trafico">Anotaciones nuevas.</param>
public sealed record ResultadoImportacion(int MensajesNuevos, int MensajesDuplicados, int Sesiones, int CheckIns, int Trafico);

/// <summary>
/// Importa un paquete que exporta el propio sistema. Valida TODO antes de guardar nada (si el paquete es invalido o esta danado no se altera ningun dato); no duplica lo
/// que ya existe (por identificador); los mensajes que estaban pendientes o enviandose en origen se importan como borrador: importar nunca dispara un envio.
/// </summary>
public sealed class ImportadorPaquete
{
    /// <summary>Tamano maximo de un paquete (5 MB).</summary>
    public const int TamanoMaximoBytes = 5 * 1024 * 1024;

    private readonly IRepositorioEmergencias _repositorio;
    private readonly ServicioFormularios _formularios;
    private readonly IConfiguracionEmergencias _configuracion;

    /// <summary>Crea el importador.</summary>
    /// <param name="repositorio">Repositorio.</param>
    /// <param name="formularios">Servicio de formularios (para validar campos de formularios conocidos).</param>
    /// <param name="configuracion">Configuracion.</param>
    public ImportadorPaquete(IRepositorioEmergencias repositorio, ServicioFormularios formularios, IConfiguracionEmergencias configuracion)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _formularios = formularios ?? throw new ArgumentNullException(nameof(formularios));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
    }

    /// <summary>Importa un paquete.</summary>
    /// <param name="contenido">Bytes del JSON.</param>
    /// <param name="ct">Cancelacion.</param>
    /// <returns>Resultado.</returns>
    /// <exception cref="ErrorEmergenciasException">Paquete demasiado grande (<c>paquete_demasiado_grande</c>), invalido (<c>paquete_invalido</c>) o danado (<c>paquete_danado</c>).</exception>
    public async Task<ResultadoImportacion> ImportarAsync(byte[] contenido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        if (contenido.Length > TamanoMaximoBytes)
        {
            throw new ErrorEmergenciasException("paquete_demasiado_grande", "El paquete supera el tamano maximo.", TamanoMaximoBytes.ToString(CultureInfo.InvariantCulture));
        }

        PaqueteEmergencias paquete = Leer(contenido);
        await ValidarAsync(paquete, ct).ConfigureAwait(false);

        bool cifrar = _configuracion.Actual.CifrarContenido;
        int sesiones = 0;
        if (paquete.Sesion is SesionRed sesion && await _repositorio.ObtenerSesionAsync(sesion.Id, ct).ConfigureAwait(false) is null)
        {
            await _repositorio.GuardarSesionAsync(sesion, ct).ConfigureAwait(false);
            sesiones = 1;
        }

        int nuevos = 0;
        int duplicados = 0;
        foreach (MensajeEmergencia m in paquete.Mensajes)
        {
            if (m.Estado is EstadoMensajeEmergencia.Pendiente or EstadoMensajeEmergencia.Enviando)
            {
                m.Estado = EstadoMensajeEmergencia.Borrador;
            }

            if (m.SesionId is Guid sid && await _repositorio.ObtenerSesionAsync(sid, ct).ConfigureAwait(false) is null)
            {
                m.SesionId = null;
            }

            if (await _repositorio.GuardarMensajeAsync(m, cifrar, ct).ConfigureAwait(false))
            {
                nuevos++;
            }
            else
            {
                duplicados++;
            }
        }

        (int checkIns, int trafico) = (0, 0);
        if (paquete.Sesion is not null && (paquete.CheckIns.Count > 0 || paquete.Trafico.Count > 0))
        {
            (checkIns, trafico) = await _repositorio.ImportarRegistroAsync(paquete.CheckIns, paquete.Trafico, cifrar, ct).ConfigureAwait(false);
        }

        return new ResultadoImportacion(nuevos, duplicados, sesiones, checkIns, trafico);
    }

    private static PaqueteEmergencias Leer(byte[] contenido)
    {
        PaqueteEmergencias? paquete;
        try
        {
            paquete = JsonSerializer.Deserialize<PaqueteEmergencias>(contenido, ExportadorEmergencias.OpcionesJson);
        }
        catch (JsonException)
        {
            throw new ErrorEmergenciasException("paquete_invalido", "El fichero no es un paquete valido.");
        }

        if (paquete is null || paquete.Formato != PaqueteEmergencias.NombreFormato || paquete.Version != 1)
        {
            throw new ErrorEmergenciasException("paquete_invalido", "El fichero no es un paquete de emergencias de este sistema.");
        }

        string huella;
        try
        {
            huella = ExportadorEmergencias.CalcularHuella(paquete);
        }
        catch (NullReferenceException)
        {
            throw new ErrorEmergenciasException("paquete_invalido", "El paquete tiene datos que faltan.");
        }

        if (string.IsNullOrWhiteSpace(paquete.Huella) || !string.Equals(paquete.Huella, huella, StringComparison.OrdinalIgnoreCase))
        {
            throw new ErrorEmergenciasException("paquete_danado", "El paquete esta danado o fue modificado: la huella no coincide.");
        }

        return paquete;
    }

    private async Task ValidarAsync(PaqueteEmergencias paquete, CancellationToken ct)
    {
        HashSet<Guid> ids = new();
        foreach (MensajeEmergencia m in paquete.Mensajes)
        {
            if (m.Id == Guid.Empty || !ids.Add(m.Id) || string.IsNullOrWhiteSpace(m.FormularioCodigo) || m.FormularioCodigo.Length > 32 || m.Incidente is null || m.Incidente.Length > 120)
            {
                throw new ErrorEmergenciasException("paquete_invalido", "Hay un mensaje con datos invalidos.");
            }

            FormularioGuardado? formulario = await _formularios.ObtenerAsync(m.FormularioCodigo, ct).ConfigureAwait(false);
            if (formulario is not null && ValidadorMensajeEmergencia.Validar(formulario.Definicion, m.Campos ?? new Dictionary<string, string>(), completo: false).Count > 0)
            {
                throw new ErrorEmergenciasException("paquete_invalido", "Hay un mensaje con campos invalidos.", m.FormularioCodigo);
            }

            m.Campos ??= new Dictionary<string, string>();
            m.Numero ??= string.Empty;
        }

        Guid? sesionId = paquete.Sesion?.Id;
        foreach (CheckInRed c in paquete.CheckIns)
        {
            if (sesionId is null || c.SesionId != sesionId || !ValidadorMensajeEmergencia.EsIndicativo(c.Indicativo ?? string.Empty))
            {
                throw new ErrorEmergenciasException("paquete_invalido", "Hay un check-in con datos invalidos.");
            }
        }

        foreach (EntradaTrafico t in paquete.Trafico)
        {
            if (sesionId is null || t.SesionId != sesionId)
            {
                throw new ErrorEmergenciasException("paquete_invalido", "Hay una anotacion de trafico con datos invalidos.");
            }
        }
    }
}
