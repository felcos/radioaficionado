using System.Globalization;
using System.Net;
using System.Text;

namespace RadioAficionado.Aplicacion.Calidad;

/// <summary>Exporta un informe de calidad a CSV (hoja de calculo), Markdown y HTML local sin recursos externos.</summary>
public static class ExportadorInforme
{
    private static readonly IReadOnlyDictionary<string, string> _es = new Dictionary<string, string>
    {
        ["titulo"] = "Informe de calidad de decodificadores",
        ["nota"] = "La referencia es la salida de WSJT-X, no la verdad absoluta: los resultados son una comparacion. La verdad conocida solo existe en el material sintetico.",
        ["resumen"] = "Resumen por modo",
        ["modo"] = "Modo",
        ["fuente"] = "Fuente",
        ["material"] = "Material",
        ["referencia"] = "Referencia",
        ["estado"] = "Estado",
        ["periodos"] = "Periodos",
        ["refMsgs"] = "Mensajes de la referencia",
        ["obtenidos"] = "Decodificados",
        ["coinciden"] = "Coinciden",
        ["perdidos"] = "Perdidos",
        ["extras"] = "Extras",
        ["plausibles"] = "Extras plausibles",
        ["sospechosos"] = "Extras sospechosos",
        ["recuperacion"] = "Recuperacion",
        ["pcExtras"] = "Extras sobre decodificados",
        ["curvas"] = "Curvas de sensibilidad",
        ["snr"] = "SNR (dB)",
        ["intentos"] = "Intentos",
        ["probabilidad"] = "Probabilidad",
        ["umbral50"] = "Umbral 50 %",
        ["umbral90"] = "Umbral 90 %",
        ["detalle"] = "Periodos con perdidos o extras",
        ["periodo"] = "Periodo",
        ["omitidos"] = "Material omitido",
        ["motivo"] = "Motivo",
        ["costes"] = "Coste de proceso (depende de la maquina)",
        ["segMedios"] = "Segundos medios",
        ["segMax"] = "Segundos maximos",
        ["memoria"] = "Memoria maxima (MB)",
        ["retardo"] = "Retardo medio (s)",
        ["avisos"] = "Avisos",
        ["entorno"] = "Entorno",
        ["habladoModo"] = "{0} con {1} sobre material {2}: estado {3}.",
        ["habladoMedido"] = "{0} con {1} sobre material {2}: recupera el {3} de {4} mensajes de la referencia, con {5} extras.",
        ["resumenHablado"] = "Resumen hablado",
        ["sinDatos"] = "Sin datos.",
        ["graficaDesc"] = "Grafica de probabilidad de decodificar frente a SNR: {0}.",
        ["pendiente"] = "pendiente"
    };

    private static readonly IReadOnlyDictionary<string, string> _en = new Dictionary<string, string>
    {
        ["titulo"] = "Decoder quality report",
        ["nota"] = "The reference is WSJT-X output, not absolute truth: results are a comparison. Known truth only exists in the synthetic material.",
        ["resumen"] = "Summary by mode",
        ["modo"] = "Mode",
        ["fuente"] = "Source",
        ["material"] = "Material",
        ["referencia"] = "Reference",
        ["estado"] = "Status",
        ["periodos"] = "Periods",
        ["refMsgs"] = "Reference messages",
        ["obtenidos"] = "Decoded",
        ["coinciden"] = "Matched",
        ["perdidos"] = "Missed",
        ["extras"] = "Extras",
        ["plausibles"] = "Plausible extras",
        ["sospechosos"] = "Suspicious extras",
        ["recuperacion"] = "Recovery",
        ["pcExtras"] = "Extras over decoded",
        ["curvas"] = "Sensitivity curves",
        ["snr"] = "SNR (dB)",
        ["intentos"] = "Attempts",
        ["probabilidad"] = "Probability",
        ["umbral50"] = "50 % threshold",
        ["umbral90"] = "90 % threshold",
        ["detalle"] = "Periods with misses or extras",
        ["periodo"] = "Period",
        ["omitidos"] = "Omitted material",
        ["motivo"] = "Reason",
        ["costes"] = "Processing cost (machine dependent)",
        ["segMedios"] = "Mean seconds",
        ["segMax"] = "Max seconds",
        ["memoria"] = "Peak memory (MB)",
        ["retardo"] = "Mean delay (s)",
        ["avisos"] = "Warnings",
        ["entorno"] = "Environment",
        ["habladoModo"] = "{0} with {1} on {2} material: status {3}.",
        ["habladoMedido"] = "{0} with {1} on {2} material: recovers {3} of {4} reference messages, with {5} extras.",
        ["resumenHablado"] = "Spoken summary",
        ["sinDatos"] = "No data.",
        ["graficaDesc"] = "Chart of decoding probability versus SNR: {0}.",
        ["pendiente"] = "pending"
    };

    /// <summary>Devuelve el diccionario de textos del idioma (es o en; por defecto es).</summary>
    /// <param name="idioma">Codigo de idioma.</param>
    /// <returns>Textos.</returns>
    public static IReadOnlyDictionary<string, string> Textos(string? idioma) =>
        string.Equals(idioma, "en", StringComparison.OrdinalIgnoreCase) ? _en : _es;

    /// <summary>Formatea un porcentaje con un decimal (o un guion si no hay dato).</summary>
    /// <param name="valor">Fraccion de 0 a 1.</param>
    /// <returns>Texto.</returns>
    public static string Porcentaje(double? valor) => valor is null ? "-" : (valor.Value * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %";

    private static string Numero(double? valor) => valor is null ? "-" : valor.Value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string EstadoTexto(ResumenModo r) => r.Motivo is null ? r.Estado : $"{r.Estado} ({r.Motivo})";

    /// <summary>Genera la tabla CSV (separador punto y coma, comillas en los campos con separador, decimales con punto).</summary>
    /// <param name="informe">Informe.</param>
    /// <returns>Texto CSV.</returns>
    public static string ACsv(InformeCalidad informe)
    {
        ArgumentNullException.ThrowIfNull(informe);
        StringBuilder sb = new();
        sb.AppendLine("modo;fuente;material;referencia;estado;motivo;periodos;mensajes_referencia;decodificados;coinciden;perdidos;extras;extras_plausibles;extras_sospechosos;recuperacion;porcentaje_extras;error_snr_medio;error_snr_desviacion;error_tiempo_medio;error_frecuencia_medio");
        foreach (ResumenModo r in informe.Modos)
        {
            sb.AppendLine(string.Join(';', new[]
            {
                Campo(r.Modo), Campo(r.Fuente), Campo(r.Material), Campo(r.TipoReferencia), Campo(r.Estado), Campo(r.Motivo ?? string.Empty),
                r.Periodos.ToString(CultureInfo.InvariantCulture), r.Referencia.ToString(CultureInfo.InvariantCulture), r.Obtenidos.ToString(CultureInfo.InvariantCulture),
                r.Coincidentes.ToString(CultureInfo.InvariantCulture), r.Perdidos.ToString(CultureInfo.InvariantCulture), r.Extras.ToString(CultureInfo.InvariantCulture),
                r.ExtrasPlausibles.ToString(CultureInfo.InvariantCulture), r.ExtrasSospechosos.ToString(CultureInfo.InvariantCulture),
                r.Recuperacion?.ToString("0.####", CultureInfo.InvariantCulture) ?? string.Empty, r.PorcentajeExtras?.ToString("0.####", CultureInfo.InvariantCulture) ?? string.Empty,
                Numero(r.ErrorSnrMedio), Numero(r.ErrorSnrDesviacion), Numero(r.ErrorTiempoMedio), Numero(r.ErrorFrecuenciaMedio)
            }));
        }

        if (informe.Curvas.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("curva_modo;curva_fuente;densidad;snr_db;intentos;decodificadas;probabilidad;umbral50;umbral90");
            foreach (CurvaModo c in informe.Curvas)
            {
                foreach (PuntoCurva p in c.Puntos)
                {
                    sb.AppendLine(string.Join(';', new[]
                    {
                        Campo(c.Modo), Campo(c.Fuente), c.Densidad.ToString(CultureInfo.InvariantCulture), p.SnrDb.ToString("0.##", CultureInfo.InvariantCulture),
                        p.Intentos.ToString(CultureInfo.InvariantCulture), p.Decodificadas.ToString(CultureInfo.InvariantCulture),
                        p.Probabilidad.ToString("0.####", CultureInfo.InvariantCulture), Numero(c.Umbral50), Numero(c.Umbral90)
                    }));
                }
            }
        }

        return sb.ToString();
    }

    private static string Campo(string valor)
    {
        // Evita la inyeccion de formulas al abrir el CSV en una hoja de calculo.
        string limpio = valor.Length > 0 && "=+-@".Contains(valor[0], StringComparison.Ordinal) ? "'" + valor : valor;
        return limpio.Contains(';') || limpio.Contains('"') || limpio.Contains('\n') ? "\"" + limpio.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : limpio;
    }

    /// <summary>Genera el resumen hablado (frases completas, utiles para lectores de pantalla y para pegar en un mensaje).</summary>
    /// <param name="informe">Informe.</param>
    /// <param name="idioma">Idioma (es o en).</param>
    /// <returns>Frases, una por modo medido.</returns>
    public static IReadOnlyList<string> ResumenHablado(InformeCalidad informe, string? idioma = "es")
    {
        ArgumentNullException.ThrowIfNull(informe);
        IReadOnlyDictionary<string, string> t = Textos(idioma);
        List<string> frases = new();
        foreach (ResumenModo r in informe.Modos)
        {
            frases.Add(r.Estado == EstadosMedicion.Medido
                ? string.Format(CultureInfo.InvariantCulture, t["habladoMedido"], r.Modo, r.Fuente, r.Material, Porcentaje(r.Recuperacion), r.Referencia, r.Extras)
                : string.Format(CultureInfo.InvariantCulture, t["habladoModo"], r.Modo, r.Fuente, r.Material, EstadoTexto(r)));
        }

        return frases;
    }

    /// <summary>Genera el resumen en Markdown.</summary>
    /// <param name="informe">Informe.</param>
    /// <param name="idioma">Idioma (es o en).</param>
    /// <returns>Texto Markdown.</returns>
    public static string AMarkdown(InformeCalidad informe, string? idioma = "es")
    {
        ArgumentNullException.ThrowIfNull(informe);
        IReadOnlyDictionary<string, string> t = Textos(idioma);
        StringBuilder sb = new();
        sb.AppendLine($"# {t["titulo"]}: {informe.Titulo}").AppendLine();
        sb.AppendLine($"> {t["nota"]}").AppendLine();
        sb.AppendLine($"## {t["resumen"]}").AppendLine();
        sb.AppendLine($"| {t["modo"]} | {t["fuente"]} | {t["material"]} | {t["referencia"]} | {t["estado"]} | {t["periodos"]} | {t["refMsgs"]} | {t["obtenidos"]} | {t["perdidos"]} | {t["extras"]} | {t["plausibles"]} | {t["recuperacion"]} |");
        sb.AppendLine("|---|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (ResumenModo r in informe.Modos)
        {
            sb.AppendLine($"| {r.Modo} | {r.Fuente} | {r.Material} | {r.TipoReferencia} | {EstadoTexto(r)} | {r.Periodos} | {r.Referencia} | {r.Obtenidos} | {r.Perdidos} | {r.Extras} | {r.ExtrasPlausibles} | {Porcentaje(r.Recuperacion)} |");
        }

        sb.AppendLine().AppendLine($"## {t["resumenHablado"]}").AppendLine();
        foreach (string frase in ResumenHablado(informe, idioma))
        {
            sb.AppendLine($"- {frase}");
        }

        if (informe.Curvas.Count > 0)
        {
            sb.AppendLine().AppendLine($"## {t["curvas"]}").AppendLine();
            foreach (CurvaModo c in informe.Curvas)
            {
                sb.AppendLine($"### {c.Modo} / {c.Fuente} / {c.Densidad}").AppendLine();
                sb.AppendLine($"{t["umbral50"]}: {Numero(c.Umbral50)} dB; {t["umbral90"]}: {Numero(c.Umbral90)} dB").AppendLine();
                sb.AppendLine($"| {t["snr"]} | {t["intentos"]} | {t["probabilidad"]} |").AppendLine("|---:|---:|---:|");
                foreach (PuntoCurva p in c.Puntos)
                {
                    sb.AppendLine($"| {Numero(p.SnrDb)} | {p.Intentos} | {Porcentaje(p.Probabilidad)} |");
                }

                sb.AppendLine();
            }
        }

        if (informe.Periodos.Count > 0)
        {
            sb.AppendLine().AppendLine($"## {t["detalle"]}").AppendLine();
            foreach (DetallePeriodo p in informe.Periodos.Take(200))
            {
                sb.AppendLine($"- {p.Modo}/{p.Fuente}/{p.TipoReferencia} {p.IdPeriodo}: {t["perdidos"]} {p.Perdidos.Count}, {t["extras"]} {p.Extras.Count}");
                foreach (string m in p.Perdidos)
                {
                    sb.AppendLine($"  - {t["perdidos"]}: {m}");
                }

                foreach (string m in p.Extras)
                {
                    sb.AppendLine($"  - {t["extras"]}: {m}");
                }
            }
        }

        if (informe.Omitidos.Count > 0)
        {
            sb.AppendLine().AppendLine($"## {t["omitidos"]}").AppendLine();
            foreach (IGrouping<string, MaterialOmitido> g in informe.Omitidos.GroupBy(o => o.Motivo).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                sb.AppendLine($"- {g.Key}: {g.Count()}");
            }
        }

        if (informe.Avisos.Count > 0)
        {
            sb.AppendLine().AppendLine($"## {t["avisos"]}").AppendLine();
            foreach (string a in informe.Avisos)
            {
                sb.AppendLine($"- {a}");
            }
        }

        sb.AppendLine().AppendLine($"## {t["costes"]}").AppendLine();
        sb.AppendLine($"| {t["modo"]} | {t["fuente"]} | {t["periodos"]} | {t["segMedios"]} | {t["segMax"]} | {t["memoria"]} | {t["retardo"]} |").AppendLine("|---|---|---:|---:|---:|---:|---:|");
        foreach (CosteModo c in informe.Costes)
        {
            sb.AppendLine($"| {c.Modo} | {c.Fuente} | {c.Periodos} | {Numero(c.SegundosMedios)} | {Numero(c.SegundosMaximos)} | {Numero(c.MemoriaMaximaMb)} | {Numero(c.RetardoMedioSegundos)} |");
        }

        sb.AppendLine().AppendLine($"## {t["entorno"]}").AppendLine();
        sb.AppendLine($"- UTC: {informe.Entorno.FechaUtc}").AppendLine($"- {informe.Entorno.Equipo} ({informe.Entorno.SistemaOperativo})");
        sb.AppendLine($"- WSJT-X: {informe.Entorno.VersionMotorExterno ?? "-"}").AppendLine($"- {informe.Entorno.Parametros}");
        return sb.ToString();
    }

    private static string H(string? texto) => WebUtility.HtmlEncode(texto ?? string.Empty);

    /// <summary>
    /// Genera el HTML local autocontenido: sin CDN, con tokens de color (claro y oscuro segun el sistema), tablas con cabeceras,
    /// resumen hablado y descripcion textual de cada grafica.
    /// </summary>
    /// <param name="informe">Informe.</param>
    /// <param name="idioma">Idioma (es o en).</param>
    /// <returns>Documento HTML.</returns>
    public static string AHtml(InformeCalidad informe, string? idioma = "es")
    {
        ArgumentNullException.ThrowIfNull(informe);
        IReadOnlyDictionary<string, string> t = Textos(idioma);
        string lang = string.Equals(idioma, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "es";
        StringBuilder sb = new();
        sb.AppendLine("<!doctype html>");
        sb.AppendLine($"<html lang=\"{lang}\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.AppendLine($"<title>{H(t["titulo"])} - {H(informe.Titulo)}</title>");
        sb.AppendLine("<style>:root{--fondo:#f4f8fc;--texto:#12263a;--borde:#9fb6cc;--acento:#0b5cad;--aviso:#8a4b00;--serie1:#0b5cad;--serie2:#a3470b;--serie3:#1d6b3a}"
            + "@media (prefers-color-scheme:dark){:root{--fondo:#10161d;--texto:#dce6f0;--borde:#43566a;--acento:#6cb2ff;--aviso:#f0b35a;--serie1:#6cb2ff;--serie2:#f0a070;--serie3:#7fd39b}}"
            + "body{background:var(--fondo);color:var(--texto);font-family:system-ui,sans-serif;margin:1rem auto;max-width:72rem;padding:0 1rem}"
            + "table{border-collapse:collapse;width:100%;margin:.5rem 0}th,td{border:1px solid var(--borde);padding:.25rem .5rem;text-align:left}td.n,th.n{text-align:right}"
            + "caption{text-align:left;font-weight:600;padding:.25rem 0}blockquote{border-left:4px solid var(--aviso);margin:.5rem 0;padding:.25rem .75rem}"
            + "svg{max-width:100%;height:auto}.s1{stroke:var(--serie1);fill:none;stroke-width:2}.s2{stroke:var(--serie2);fill:none;stroke-width:2;stroke-dasharray:6 3}.s3{stroke:var(--serie3);fill:none;stroke-width:2;stroke-dasharray:2 3}"
            + ".eje{stroke:var(--borde)}text{fill:var(--texto);font-size:11px}@media print{body{max-width:none}}</style></head><body>");
        sb.AppendLine($"<h1>{H(t["titulo"])}: {H(informe.Titulo)}</h1>");
        sb.AppendLine($"<blockquote>{H(t["nota"])}</blockquote>");

        sb.AppendLine($"<h2>{H(t["resumenHablado"])}</h2><ul>");
        foreach (string frase in ResumenHablado(informe, idioma))
        {
            sb.AppendLine($"<li>{H(frase)}</li>");
        }

        sb.AppendLine("</ul>");
        sb.AppendLine("<table><caption>" + H(t["resumen"]) + "</caption><thead><tr>");
        foreach (string clave in new[] { "modo", "fuente", "material", "referencia", "estado" })
        {
            sb.Append($"<th scope=\"col\">{H(t[clave])}</th>");
        }

        foreach (string clave in new[] { "periodos", "refMsgs", "obtenidos", "perdidos", "extras", "plausibles", "recuperacion" })
        {
            sb.Append($"<th scope=\"col\" class=\"n\">{H(t[clave])}</th>");
        }

        sb.AppendLine("</tr></thead><tbody>");
        foreach (ResumenModo r in informe.Modos)
        {
            sb.AppendLine($"<tr><th scope=\"row\">{H(r.Modo)}</th><td>{H(r.Fuente)}</td><td>{H(r.Material)}</td><td>{H(r.TipoReferencia)}</td><td>{H(EstadoTexto(r))}</td>"
                + $"<td class=\"n\">{r.Periodos}</td><td class=\"n\">{r.Referencia}</td><td class=\"n\">{r.Obtenidos}</td><td class=\"n\">{r.Perdidos}</td><td class=\"n\">{r.Extras}</td><td class=\"n\">{r.ExtrasPlausibles}</td><td class=\"n\">{H(Porcentaje(r.Recuperacion))}</td></tr>");
        }

        sb.AppendLine("</tbody></table>");

        if (informe.Curvas.Count > 0)
        {
            sb.AppendLine($"<h2>{H(t["curvas"])}</h2>");
            sb.AppendLine(Grafica(informe.Curvas, t));
            foreach (CurvaModo c in informe.Curvas)
            {
                sb.AppendLine($"<table><caption>{H(c.Modo)} / {H(c.Fuente)} / {c.Densidad} - {H(t["umbral50"])}: {H(Numero(c.Umbral50))} dB, {H(t["umbral90"])}: {H(Numero(c.Umbral90))} dB</caption>"
                    + $"<thead><tr><th scope=\"col\" class=\"n\">{H(t["snr"])}</th><th scope=\"col\" class=\"n\">{H(t["intentos"])}</th><th scope=\"col\" class=\"n\">{H(t["probabilidad"])}</th></tr></thead><tbody>");
                foreach (PuntoCurva p in c.Puntos)
                {
                    sb.AppendLine($"<tr><td class=\"n\">{H(Numero(p.SnrDb))}</td><td class=\"n\">{p.Intentos}</td><td class=\"n\">{H(Porcentaje(p.Probabilidad))}</td></tr>");
                }

                sb.AppendLine("</tbody></table>");
            }
        }

        if (informe.Periodos.Count > 0)
        {
            sb.AppendLine($"<h2>{H(t["detalle"])}</h2><table><thead><tr><th scope=\"col\">{H(t["modo"])}</th><th scope=\"col\">{H(t["periodo"])}</th><th scope=\"col\">{H(t["perdidos"])}</th><th scope=\"col\">{H(t["extras"])}</th></tr></thead><tbody>");
            foreach (DetallePeriodo p in informe.Periodos.Take(300))
            {
                sb.AppendLine($"<tr><td>{H(p.Modo)}/{H(p.Fuente)}/{H(p.TipoReferencia)}</td><th scope=\"row\">{H(p.IdPeriodo)}</th><td>{H(string.Join(" | ", p.Perdidos))}</td><td>{H(string.Join(" | ", p.Extras))}</td></tr>");
            }

            sb.AppendLine("</tbody></table>");
        }

        if (informe.Omitidos.Count > 0)
        {
            sb.AppendLine($"<h2>{H(t["omitidos"])}</h2><ul>");
            foreach (IGrouping<string, MaterialOmitido> g in informe.Omitidos.GroupBy(o => o.Motivo).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                sb.AppendLine($"<li>{H(g.Key)}: {g.Count()}</li>");
            }

            sb.AppendLine("</ul>");
        }

        if (informe.Avisos.Count > 0)
        {
            sb.AppendLine($"<h2>{H(t["avisos"])}</h2><ul>");
            foreach (string a in informe.Avisos)
            {
                sb.AppendLine($"<li>{H(a)}</li>");
            }

            sb.AppendLine("</ul>");
        }

        sb.AppendLine($"<h2>{H(t["costes"])}</h2><table><thead><tr><th scope=\"col\">{H(t["modo"])}</th><th scope=\"col\">{H(t["fuente"])}</th><th scope=\"col\" class=\"n\">{H(t["periodos"])}</th><th scope=\"col\" class=\"n\">{H(t["segMedios"])}</th><th scope=\"col\" class=\"n\">{H(t["segMax"])}</th><th scope=\"col\" class=\"n\">{H(t["memoria"])}</th><th scope=\"col\" class=\"n\">{H(t["retardo"])}</th></tr></thead><tbody>");
        foreach (CosteModo c in informe.Costes)
        {
            sb.AppendLine($"<tr><th scope=\"row\">{H(c.Modo)}</th><td>{H(c.Fuente)}</td><td class=\"n\">{c.Periodos}</td><td class=\"n\">{H(Numero(c.SegundosMedios))}</td><td class=\"n\">{H(Numero(c.SegundosMaximos))}</td><td class=\"n\">{H(Numero(c.MemoriaMaximaMb))}</td><td class=\"n\">{H(Numero(c.RetardoMedioSegundos))}</td></tr>");
        }

        sb.AppendLine("</tbody></table>");
        sb.AppendLine($"<h2>{H(t["entorno"])}</h2><p>UTC {H(informe.Entorno.FechaUtc)}. {H(informe.Entorno.Equipo)} ({H(informe.Entorno.SistemaOperativo)}). WSJT-X: {H(informe.Entorno.VersionMotorExterno ?? "-")}. {H(informe.Entorno.Parametros)}</p>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    private static string Grafica(IReadOnlyList<CurvaModo> curvas, IReadOnlyDictionary<string, string> t)
    {
        const int ancho = 640;
        const int alto = 260;
        const int margen = 40;
        double minimo = curvas.SelectMany(c => c.Puntos).Select(p => p.SnrDb).DefaultIfEmpty(-26).Min();
        double maximo = curvas.SelectMany(c => c.Puntos).Select(p => p.SnrDb).DefaultIfEmpty(-10).Max();
        if (maximo - minimo < 1)
        {
            maximo = minimo + 1;
        }

        string descripcion = string.Join("; ", curvas.Select(c => $"{c.Modo}/{c.Fuente}: 50 % {Numero(c.Umbral50)} dB, 90 % {Numero(c.Umbral90)} dB"));
        StringBuilder sb = new();
        sb.AppendLine($"<svg role=\"img\" aria-label=\"{H(string.Format(CultureInfo.InvariantCulture, t["graficaDesc"], descripcion))}\" viewBox=\"0 0 {ancho} {alto}\">");
        sb.AppendLine($"<line class=\"eje\" x1=\"{margen}\" y1=\"{alto - margen}\" x2=\"{ancho - 10}\" y2=\"{alto - margen}\"/><line class=\"eje\" x1=\"{margen}\" y1=\"10\" x2=\"{margen}\" y2=\"{alto - margen}\"/>");
        sb.AppendLine($"<text x=\"{ancho / 2}\" y=\"{alto - 8}\">{H(t["snr"])}</text><text x=\"4\" y=\"16\">100 %</text><text x=\"4\" y=\"{alto - margen}\">0 %</text>");
        int serie = 0;
        foreach (CurvaModo c in curvas)
        {
            serie = (serie % 3) + 1;
            string puntos = string.Join(' ', c.Puntos.Select(p =>
            {
                double x = margen + ((p.SnrDb - minimo) / (maximo - minimo) * (ancho - margen - 10));
                double y = (alto - margen) - (p.Probabilidad * (alto - margen - 10));
                return x.ToString("0.#", CultureInfo.InvariantCulture) + "," + y.ToString("0.#", CultureInfo.InvariantCulture);
            }));
            sb.AppendLine($"<polyline class=\"s{serie}\" points=\"{puntos}\"><title>{H(c.Modo)}/{H(c.Fuente)}</title></polyline>");
            sb.AppendLine($"<text x=\"{ancho - 160}\" y=\"{20 + (serie * 14)}\">{H(c.Modo)}/{H(c.Fuente)} (s{serie})</text>");
        }

        sb.AppendLine("</svg>");
        return sb.ToString();
    }
}
