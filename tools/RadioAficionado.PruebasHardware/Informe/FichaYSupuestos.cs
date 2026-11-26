using System.Text;
using System.Text.RegularExpressions;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Seguridad;

namespace RadioAficionado.PruebasHardware.Informe;

/// <summary>Genera la ficha de compatibilidad por modelo de radio tras las pruebas de radio.</summary>
public static class FichaCompatibilidad
{
    /// <summary>Genera la ficha en Markdown.</summary>
    /// <param name="resultados">Resultados de la sesion (se usan los HW-RIG y HW-PTT).</param>
    /// <param name="versionMotor">Version del motor de la radio si se conoce.</param>
    /// <param name="soloLectura">True si se omitieron las pruebas que transmiten.</param>
    /// <param name="t">Traductor.</param>
    /// <param name="filtro">Filtro de secretos.</param>
    /// <returns>Modelo (para el nombre del fichero) y texto Markdown.</returns>
    public static (string Modelo, string Markdown) Generar(IReadOnlyList<ResultadoPrueba> resultados, string? versionMotor, bool soloLectura, Traductor t, FiltroSecretos filtro)
    {
        IReadOnlyList<ResultadoPrueba> radio = resultados.Where(r => r.Id.StartsWith("HW-RIG-", StringComparison.Ordinal) || r.Id.StartsWith("HW-PTT-", StringComparison.Ordinal)).ToList();
        string modelo = radio.SelectMany(r => r.Ajustes).Where(a => a.Key == "modelo_radio").Select(a => a.Value).FirstOrDefault() ?? t.T("ficha.modelo_desconocido");
        string fabricante = radio.SelectMany(r => r.Ajustes).Where(a => a.Key == "fabricante_adaptador").Select(a => a.Value).FirstOrDefault() ?? "-";

        Dictionary<string, string> ajustes = new();
        foreach (KeyValuePair<string, string> a in radio.SelectMany(r => r.Ajustes))
        {
            ajustes[a.Key] = a.Value;
        }

        StringBuilder sb = new();
        sb.AppendLine("# " + t.T("ficha.titulo", modelo));
        sb.AppendLine();
        sb.AppendLine($"- {t.T("ficha.modelo")}: {modelo}");
        sb.AppendLine($"- {t.T("ficha.motor")}: {(string.IsNullOrWhiteSpace(versionMotor) ? "-" : versionMotor)}");
        sb.AppendLine($"- {t.T("ficha.adaptador")}: {fabricante}");
        sb.AppendLine($"- {t.T("ficha.ajustes")}: {(ajustes.Count == 0 ? "-" : string.Join(", ", ajustes.Select(a => $"{a.Key}={a.Value}")))}");
        if (soloLectura)
        {
            sb.AppendLine($"- {t.T("ficha.solo_lectura")}");
        }

        sb.AppendLine();
        sb.AppendLine($"| ID | {t.T("inf.estado")} | {t.T("inf.medidas")} |");
        sb.AppendLine("|----|--------|---------|");
        foreach (ResultadoPrueba r in radio)
        {
            sb.AppendLine($"| {r.Id} | {GeneradorInforme.EtiquetaEstado(r, t)} | {GeneradorInforme.FormatearMedidas(r)} |");
        }

        return (modelo, filtro.Filtrar(sb.ToString()).Texto);
    }

    /// <summary>Nombre de fichero seguro a partir del modelo.</summary>
    /// <param name="modelo">Modelo de radio.</param>
    /// <returns>Nombre sin caracteres especiales.</returns>
    public static string NombreDeFichero(string modelo)
    {
        string limpio = Regex.Replace(modelo.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return "ficha-" + (limpio.Length == 0 ? "radio" : limpio) + ".md";
    }
}

/// <summary>Un supuesto leido de <c>PENDIENTES.md</c> con las pruebas que lo comprueban.</summary>
/// <param name="Resumen">Primeras palabras del supuesto.</param>
/// <param name="Pruebas">Identificadores de las pruebas HW que lo comprueban.</param>
/// <param name="Confirmado">True si esta marcado como confirmado.</param>
/// <param name="FechaConfirmacion">Fecha de confirmacion si aparece en el texto.</param>
public sealed record SupuestoPendiente(string Resumen, IReadOnlyList<string> Pruebas, bool Confirmado, string? FechaConfirmacion);

/// <summary>
/// Genera la matriz de supuestos leyendo <c>PENDIENTES.md</c> (fuente unica): no se mantiene una segunda lista a mano. Vincula cada
/// supuesto con las pruebas HW que lo comprueban, por identificador explicito o por palabras clave.
/// </summary>
public static class MatrizSupuestos
{
    private static readonly Regex _elemento = new(@"^\s*-\s*\[(?<marca>[ xX])\]\s*(?<texto>.+)$", RegexOptions.Compiled);
    private static readonly Regex _idExplicito = new(@"HW-(?:ENT|RIG|PTT|SDR|MOV|E2E|TNC)-\d{2}", RegexOptions.Compiled);
    private static readonly Regex _fecha = new(@"\b(\d{4}-\d{2}-\d{2})\b", RegexOptions.Compiled);

    private static readonly (Regex Patron, string[] Pruebas)[] _reglas =
    {
        (new Regex(@"\b(ptt|dtr|rts|cm108|gpio|transmit\w*|transmis\w*)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), new[] { "HW-PTT-01", "HW-PTT-02", "HW-PTT-03", "HW-PTT-04", "HW-PTT-06" }),
        (new Regex(@"\b(hamlib|rigctld?|cat|radio real|perfil de radio|por defecto por modelo)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), new[] { "HW-ENT-01", "HW-RIG-01", "HW-RIG-02" }),
        (new Regex(@"\b(sdr|soapy|rtl-?sdr|waterfall|receptor)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), new[] { "HW-SDR-01", "HW-SDR-02", "HW-SDR-04" }),
        (new Regex(@"\b(m[oó]vil|movil|emulador|android|ios|tel[eé]fono|mobile)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), new[] { "HW-MOV-01", "HW-MOV-02", "HW-MOV-03", "HW-MOV-08" }),
        (new Regex(@"\b(latencia|p95|percentil)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), new[] { "HW-RIG-02", "HW-PTT-07", "HW-MOV-03" }),
        (new Regex(@"\b(tnc|kiss|direwolf|packet|agw)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), new[] { "HW-TNC-01", "HW-TNC-02" }),
        (new Regex(@"\b(relay|t[uú]nel|extremo a extremo|web p[uú]blica|revocar)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), new[] { "HW-E2E-01", "HW-E2E-02", "HW-E2E-03" })
    };

    /// <summary>Lee los supuestos del texto de PENDIENTES.md.</summary>
    /// <param name="contenido">Texto del archivo.</param>
    /// <returns>Supuestos con sus pruebas (solo los que se vinculan a alguna prueba HW).</returns>
    public static IReadOnlyList<SupuestoPendiente> Leer(string contenido)
    {
        List<SupuestoPendiente> lista = new();
        foreach (string linea in contenido.Split('\n'))
        {
            Match m = _elemento.Match(linea.TrimEnd('\r'));
            if (!m.Success)
            {
                continue;
            }

            string texto = m.Groups["texto"].Value.Trim();
            HashSet<string> pruebas = new(StringComparer.Ordinal);
            foreach (Match id in _idExplicito.Matches(texto))
            {
                pruebas.Add(id.Value);
            }

            foreach ((Regex patron, string[] ids) in _reglas)
            {
                if (patron.IsMatch(texto))
                {
                    foreach (string id in ids)
                    {
                        pruebas.Add(id);
                    }
                }
            }

            if (pruebas.Count == 0)
            {
                continue;
            }

            bool confirmado = m.Groups["marca"].Value is "x" or "X";
            string? fecha = confirmado && _fecha.Match(texto) is { Success: true } f ? f.Groups[1].Value : null;
            string resumen = texto.Length > 140 ? texto[..140].TrimEnd() + "..." : texto;
            lista.Add(new SupuestoPendiente(resumen, pruebas.OrderBy(x => x, StringComparer.Ordinal).ToList(), confirmado, fecha));
        }

        return lista;
    }

    /// <summary>Genera la matriz en Markdown.</summary>
    /// <param name="contenidoPendientes">Texto de PENDIENTES.md.</param>
    /// <param name="t">Traductor.</param>
    /// <param name="filtro">Filtro de secretos.</param>
    /// <returns>Tabla Markdown.</returns>
    public static string Generar(string contenidoPendientes, Traductor t, FiltroSecretos filtro)
    {
        IReadOnlyList<SupuestoPendiente> supuestos = Leer(contenidoPendientes);
        StringBuilder sb = new();
        sb.AppendLine("# " + t.T("sup.titulo"));
        sb.AppendLine();
        sb.AppendLine(t.T("sup.fuente"));
        sb.AppendLine();
        sb.AppendLine($"| {t.T("sup.supuesto")} | {t.T("sup.pruebas")} | {t.T("sup.estado")} |");
        sb.AppendLine("|---|---|---|");
        foreach (SupuestoPendiente s in supuestos)
        {
            string estado = s.Confirmado ? t.T("sup.confirmado") + (s.FechaConfirmacion is null ? string.Empty : " " + s.FechaConfirmacion) : t.T("sup.pendiente");
            sb.AppendLine($"| {s.Resumen.Replace("|", "/", StringComparison.Ordinal)} | {string.Join(", ", s.Pruebas)} | {estado} |");
        }

        sb.AppendLine();
        sb.AppendLine(t.T("sup.total", supuestos.Count, supuestos.Count(s => s.Confirmado)));
        return filtro.Filtrar(sb.ToString()).Texto;
    }
}
