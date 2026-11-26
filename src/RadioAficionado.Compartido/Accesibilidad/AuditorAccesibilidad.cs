using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RadioAficionado.Compartido.Accesibilidad;

/// <summary>
/// Auditor estatico de accesibilidad para vistas Razor (<c>.cshtml</c>) y hojas de estilo (<c>.css</c>). No sustituye a una revision con
/// lector de pantalla (queda como pendiente manual), pero atrapa de forma repetible los errores mas habituales: controles sin etiqueta,
/// botones y enlaces sin nombre, imagenes sin texto alternativo, lienzos sin equivalente, tablas sin cabecera, foco invisible, zoom
/// bloqueado, tabulacion forzada y diseno comun sin regiones ni salto al contenido. Es puro (texto entra, hallazgos salen) y no toca disco.
/// </summary>
/// <remarks>
/// Reglas de vistas: AX01 imagen sin alt; AX02 boton sin nombre; AX03 enlace sin nombre; AX04 control sin etiqueta; AX05 tabindex positivo;
/// AX06 elemento no semantico con onclick; AX07 tabla sin cabecera; AX08 lienzo sin equivalente; AX09 iframe sin titulo; AX10 html sin lang;
/// AX11 diseno comun sin main; AX12 diseno comun sin salto al contenido; AX13 zoom bloqueado; AX14 rol interactivo sin tabindex;
/// AX15 aria-hidden sobre un elemento enfocable; AX16 referencia ARIA a un id inexistente (aviso); AX17 nav sin nombre (aviso);
/// AX18 campo con solo marcador de posicion (aviso); AX19 tabla rellenada por script sin <th> (aviso). Reglas de CSS: CSS01 foco eliminado sin sustituto; CSS02 objetivo tactil menor
/// de 24 px (aviso); CSS03 texto fijo menor de 11 px (aviso).
/// </remarks>
public static class AuditorAccesibilidad
{
    private const RegexOptions Opciones = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline;

    private static readonly Regex _comentariosRazor = new(@"@\*.*?\*@", Opciones);
    private static readonly Regex _comentariosHtml = new(@"<!--.*?-->", Opciones);
    private static readonly Regex _scriptsYEstilos = new(@"(<(script|style)\b[^>]*>)(.*?)(</\2>)", Opciones);

    private static readonly Regex _etiqueta = new(
        @"<(?<n>button|a|input|select|textarea|img|div|span|li|td|p|canvas|iframe|table|nav|html|meta|label|video|audio|svg)(?=[\s/>])(?<a>(?:""[^""]*""|'[^']*'|[^>""'])*)>",
        Opciones);

    private static readonly Regex _atributo = new(
        @"(?<![\w-])(?<k>[a-zA-Z][\w:-]*)(?:\s*=\s*(?:""(?<v>[^""]*)""|'(?<v>[^']*)'|(?<v>[^\s""'>]+)))?",
        Opciones);

    private static readonly Regex _entidades = new(@"&#?\w+;", Opciones);
    private static readonly Regex _marcas = new(@"<[^>]+>", Opciones);
    private static readonly Regex _imgConAlt = new(@"<img\b[^>]*\balt\s*=\s*""[^""]+""", Opciones);

    private static readonly HashSet<string> _rolesInteractivos = new(StringComparer.OrdinalIgnoreCase)
    {
        "button", "link", "tab", "menuitem", "checkbox", "switch", "radio", "option", "slider", "treeitem"
    };

    private static readonly HashSet<string> _tiposSinEtiqueta = new(StringComparer.OrdinalIgnoreCase)
    {
        "hidden", "submit", "reset", "button", "image"
    };

    /// <summary>
    /// Audita el texto de una vista Razor o de un HTML.
    /// </summary>
    /// <param name="contenido">Contenido del fichero.</param>
    /// <param name="nombreFichero">Nombre para los mensajes (por ejemplo <c>Index.cshtml</c>).</param>
    /// <returns>Hallazgos ordenados por linea.</returns>
    public static IReadOnlyList<HallazgoAccesibilidad> AuditarVista(string contenido, string nombreFichero)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        ArgumentException.ThrowIfNullOrWhiteSpace(nombreFichero);

        string limpio = Limpiar(contenido);
        List<HallazgoAccesibilidad> hallazgos = new();
        HashSet<string> idsDelFichero = ObtenerIds(limpio);
        List<(int Inicio, int Fin)> rangosLabel = ObtenerRangosLabel(limpio);
        HashSet<string> paraEtiquetados = ObtenerParaDeLabels(limpio);

        foreach (Match m in _etiqueta.Matches(limpio))
        {
            string nombre = m.Groups["n"].Value.ToLowerInvariant();
            Dictionary<string, string> atributos = LeerAtributos(m.Groups["a"].Value);
            int linea = LineaDe(limpio, m.Index);
            string interior = nombre is "button" or "a" or "canvas" or "iframe" or "table" ? InteriorDe(limpio, m, nombre) : string.Empty;

            bool ocultoParaLector = atributos.TryGetValue("aria-hidden", out string? oculto) && oculto == "true";
            bool enfocable = nombre is "button" or "select" or "textarea"
                || (nombre == "a" && atributos.ContainsKey("href"))
                || (nombre == "input" && Tipo(atributos) != "hidden");

            if (ocultoParaLector && enfocable)
            {
                hallazgos.Add(Nuevo("AX15", GravedadAccesibilidad.Error, nombreFichero, linea, $"<{nombre}> enfocable con aria-hidden=\"true\": el lector lo oculta pero el teclado llega a el."));
            }

            if (ocultoParaLector)
            {
                continue;
            }

            ComprobarTabindexYRoles(nombre, atributos, nombreFichero, linea, hallazgos);
            ComprobarAriaHuerfana(atributos, idsDelFichero, nombreFichero, linea, hallazgos);

            switch (nombre)
            {
                case "img":
                    if (!atributos.ContainsKey("alt"))
                    {
                        hallazgos.Add(Nuevo("AX01", GravedadAccesibilidad.Error, nombreFichero, linea, "Imagen sin atributo alt (usa alt=\"\" si es decorativa)."));
                    }

                    break;
                case "button":
                    if (!TieneNombreEnAtributos(atributos) && !TieneTextoVisible(interior))
                    {
                        hallazgos.Add(Nuevo("AX02", GravedadAccesibilidad.Error, nombreFichero, linea, "Boton sin nombre accesible (texto, aria-label o title)."));
                    }

                    break;
                case "a":
                    if (atributos.ContainsKey("href") && !TieneNombreEnAtributos(atributos) && !TieneTextoVisible(interior))
                    {
                        hallazgos.Add(Nuevo("AX03", GravedadAccesibilidad.Error, nombreFichero, linea, "Enlace sin nombre accesible (texto, aria-label o title)."));
                    }

                    break;
                case "input":
                case "select":
                case "textarea":
                    ComprobarControl(nombre, atributos, m.Index, rangosLabel, paraEtiquetados, nombreFichero, linea, hallazgos);
                    break;
                case "canvas":
                    if (!TieneNombreEnAtributos(atributos, incluirTitle: false)
                        && !(atributos.TryGetValue("role", out string? rolCanvas) && rolCanvas == "presentation")
                        && !TieneTextoVisible(interior))
                    {
                        hallazgos.Add(Nuevo("AX08", GravedadAccesibilidad.Error, nombreFichero, linea, "Lienzo (grafico) sin equivalente de texto: anade role=\"img\" y aria-label, o contenido alternativo."));
                    }

                    break;
                case "iframe":
                    if (!TieneNombreEnAtributos(atributos))
                    {
                        hallazgos.Add(Nuevo("AX09", GravedadAccesibilidad.Error, nombreFichero, linea, "iframe sin title."));
                    }

                    break;
                case "table":
                    bool presentacion = atributos.TryGetValue("role", out string? rolTabla) && (rolTabla == "presentation" || rolTabla == "none");
                    bool conCabecera = interior.Contains("<th", StringComparison.OrdinalIgnoreCase);
                    bool rellenaPorScript = Regex.IsMatch(interior, @"<tbody\b[^>]*>\s*</tbody>", Opciones);
                    bool conNombre = TieneNombreEnAtributos(atributos, incluirTitle: false) || interior.Contains("<caption", StringComparison.OrdinalIgnoreCase);
                    if (!presentacion && !conCabecera && rellenaPorScript && !conNombre)
                    {
                        hallazgos.Add(Nuevo("AX07", GravedadAccesibilidad.Error, nombreFichero, linea, "Tabla rellenada por script sin nombre (caption, aria-label o aria-labelledby) ni cabecera."));
                    }
                    else if (!presentacion && !conCabecera && rellenaPorScript)
                    {
                        hallazgos.Add(Nuevo("AX19", GravedadAccesibilidad.Aviso, nombreFichero, linea, "Tabla rellenada por script sin <th>: emite <th scope=\"row\"> o <thead> desde el script."));
                    }
                    else if (!presentacion && !conCabecera)
                    {
                        hallazgos.Add(Nuevo("AX07", GravedadAccesibilidad.Error, nombreFichero, linea, "Tabla sin celdas de cabecera <th> (o role=\"presentation\" si es de maquetacion)."));
                    }

                    break;
                case "nav":
                    if (!TieneNombreEnAtributos(atributos, incluirTitle: false))
                    {
                        hallazgos.Add(Nuevo("AX17", GravedadAccesibilidad.Aviso, nombreFichero, linea, "<nav> sin aria-label: con varias navegaciones el lector no las distingue."));
                    }

                    break;
                case "html":
                    if (!atributos.ContainsKey("lang"))
                    {
                        hallazgos.Add(Nuevo("AX10", GravedadAccesibilidad.Error, nombreFichero, linea, "Elemento <html> sin atributo lang."));
                    }

                    break;
                case "meta":
                    if (atributos.TryGetValue("name", out string? nombreMeta) && nombreMeta == "viewport"
                        && atributos.TryGetValue("content", out string? contenidoMeta)
                        && Regex.IsMatch(contenidoMeta, @"user-scalable\s*=\s*(no|0)|maximum-scale\s*=\s*1(\.0)?(?!\d)", Opciones))
                    {
                        hallazgos.Add(Nuevo("AX13", GravedadAccesibilidad.Error, nombreFichero, linea, "El viewport bloquea el zoom (user-scalable=no o maximum-scale=1)."));
                    }

                    break;
                default:
                    break;
            }
        }

        if (limpio.Contains("RenderBody()", StringComparison.Ordinal))
        {
            ComprobarDisenoComun(limpio, nombreFichero, hallazgos);
        }

        return hallazgos.OrderBy(h => h.Linea).ThenBy(h => h.Regla, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Audita el texto de una hoja de estilo.
    /// </summary>
    /// <param name="contenido">Contenido del fichero CSS.</param>
    /// <param name="nombreFichero">Nombre para los mensajes.</param>
    /// <returns>Hallazgos ordenados por linea.</returns>
    public static IReadOnlyList<HallazgoAccesibilidad> AuditarEstilos(string contenido, string nombreFichero)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        ArgumentException.ThrowIfNullOrWhiteSpace(nombreFichero);

        string sinComentarios = Regex.Replace(contenido, @"/\*.*?\*/", m => ConservarSaltos(m.Value), Opciones);
        List<HallazgoAccesibilidad> hallazgos = new();
        Regex regla = new(@"(?<sel>[^{}]+)\{(?<cuerpo>[^{}]*)\}", Opciones);
        HashSet<string> baseConFoco = new(StringComparer.Ordinal);
        foreach (Match m in regla.Matches(sinComentarios))
        {
            string sel = m.Groups["sel"].Value.Trim();
            string cuerpoRegla = m.Groups["cuerpo"].Value;
            bool esDeFoco = Regex.IsMatch(sel, @":focus(-visible|-within)?\b", Opciones);
            bool aporta = Regex.IsMatch(cuerpoRegla, @"box-shadow\s*:\s*(?!none)|outline\s*:\s*(?!none|0)\S", Opciones);
            if (esDeFoco && aporta)
            {
                baseConFoco.Add(Regex.Replace(sel, @":focus(-visible|-within)?\b", string.Empty, Opciones).Trim());
            }
        }


        foreach (Match m in regla.Matches(sinComentarios))
        {
            string selector = m.Groups["sel"].Value.Trim();
            string cuerpo = m.Groups["cuerpo"].Value;
            int desplazamiento = m.Groups["sel"].Value.Length - m.Groups["sel"].Value.TrimStart().Length;
            int linea = LineaDe(sinComentarios, m.Groups["sel"].Index + desplazamiento);

            bool sinContorno = Regex.IsMatch(cuerpo, @"(?<![\w-])outline\s*:\s*(none|0)\s*(;|!important|$)", Opciones);
            bool tieneSustituto = Regex.IsMatch(cuerpo, @"box-shadow\s*:\s*(?!none)|border(-color)?\s*:\s*[^;]*var\(--tema-foco|outline-color", Opciones);
            bool soloFocoDeRaton = selector.Contains(":focus:not(:focus-visible)", StringComparison.OrdinalIgnoreCase)
                || selector.Contains("[tabindex=\"-1\"]", StringComparison.OrdinalIgnoreCase)
                || selector.Contains("[tabindex='-1']", StringComparison.OrdinalIgnoreCase);

            if (sinContorno && !tieneSustituto && !soloFocoDeRaton && !baseConFoco.Contains(selector))
            {
                hallazgos.Add(Nuevo("CSS01", GravedadAccesibilidad.Error, nombreFichero, linea, $"'{selector}' elimina el contorno de foco sin un sustituto visible (box-shadow o borde con --tema-foco)."));
            }

            if (Regex.IsMatch(selector, @"(^|[\s,>+~])(button|\.btn[\w-]*|input|select|\.ra-boton[\w-]*)(?![\w-])", Opciones)
                && !Regex.IsMatch(selector, @"checkbox|radio|\[type=""?(range|color|file)", Opciones))
            {
                foreach (Match medida in Regex.Matches(cuerpo, @"(?<![\w-])(min-height|min-width|height|width)\s*:\s*(\d+(?:\.\d+)?)px", Opciones))
                {
                    double px = double.Parse(medida.Groups[2].Value, CultureInfo.InvariantCulture);
                    if (px > 0 && px < 24)
                    {
                        hallazgos.Add(Nuevo("CSS02", GravedadAccesibilidad.Aviso, nombreFichero, linea, $"'{selector}' fija {medida.Groups[1].Value}: {px}px, por debajo del objetivo tactil minimo de 24 px (WCAG 2.5.8)."));
                    }
                }
            }

            foreach (Match tamano in Regex.Matches(cuerpo, @"(?<![\w-])font-size\s*:\s*(\d+(?:\.\d+)?)px", Opciones))
            {
                if (double.Parse(tamano.Groups[1].Value, CultureInfo.InvariantCulture) < 11)
                {
                    hallazgos.Add(Nuevo("CSS03", GravedadAccesibilidad.Aviso, nombreFichero, linea, $"'{selector}' fija un texto de {tamano.Groups[1].Value}px: no escala con el tamano de texto del usuario y es muy pequeno."));
                }
            }
        }

        return hallazgos.OrderBy(h => h.Linea).ToList();
    }

    private static void ComprobarTabindexYRoles(string nombre, Dictionary<string, string> atributos, string fichero, int linea, List<HallazgoAccesibilidad> hallazgos)
    {
        if (atributos.TryGetValue("tabindex", out string? tab) && int.TryParse(tab, NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor) && valor > 0)
        {
            hallazgos.Add(Nuevo("AX05", GravedadAccesibilidad.Error, fichero, linea, $"tabindex=\"{valor}\" rompe el orden natural de tabulacion; usa 0 o -1."));
        }

        bool nativo = nombre is "button" or "input" or "select" or "textarea" || (nombre == "a" && atributos.ContainsKey("href"));
        bool tieneRol = atributos.TryGetValue("role", out string? rol);
        bool enfocable = atributos.ContainsKey("tabindex");

        if (!nativo && atributos.ContainsKey("onclick") && !(tieneRol && enfocable))
        {
            hallazgos.Add(Nuevo("AX06", GravedadAccesibilidad.Error, fichero, linea, $"<{nombre}> con onclick no es operable con teclado: usa <button> o anade role y tabindex."));
        }

        if (!nativo && tieneRol && rol is not null && _rolesInteractivos.Contains(rol) && !enfocable)
        {
            hallazgos.Add(Nuevo("AX14", GravedadAccesibilidad.Error, fichero, linea, $"<{nombre} role=\"{rol}\"> sin tabindex: el teclado no llega a el."));
        }
    }

    private static void ComprobarControl(string nombre, Dictionary<string, string> atributos, int indice, List<(int Inicio, int Fin)> rangosLabel,
        HashSet<string> paraEtiquetados, string fichero, int linea, List<HallazgoAccesibilidad> hallazgos)
    {
        string tipo = Tipo(atributos);
        bool oculto = atributos.ContainsKey("hidden")
            || (atributos.TryGetValue("style", out string? estilo) && Regex.IsMatch(estilo, @"display\s*:\s*none", Opciones));
        if (oculto && (nombre != "input" || tipo is "file" or "hidden"))
        {
            // Un selector de fichero oculto lo dispara un boton con nombre; un control oculto no entra en el orden de tabulacion.
            return;
        }

        if (nombre == "input" && _tiposSinEtiqueta.Contains(tipo))
        {
            bool esBoton = tipo is "button" or "submit" or "reset";
            if (esBoton && !atributos.ContainsKey("value") && !TieneNombreEnAtributos(atributos))
            {
                hallazgos.Add(Nuevo("AX02", GravedadAccesibilidad.Error, fichero, linea, $"<input type=\"{tipo}\"> sin value ni nombre accesible."));
            }

            return;
        }

        if (atributos.ContainsKey("asp-for") || TieneNombreEnAtributos(atributos))
        {
            return;
        }

        if (atributos.TryGetValue("id", out string? id) && !string.IsNullOrWhiteSpace(id)
            && (id.Contains('@', StringComparison.Ordinal) || paraEtiquetados.Contains(id)))
        {
            return;
        }

        if (rangosLabel.Any(r => indice > r.Inicio && indice < r.Fin))
        {
            return;
        }

        if (atributos.TryGetValue("placeholder", out string? marcador) && !string.IsNullOrWhiteSpace(marcador))
        {
            hallazgos.Add(Nuevo("AX18", GravedadAccesibilidad.Aviso, fichero, linea, $"<{nombre}> solo tiene placeholder: desaparece al escribir; anade <label> o aria-label."));
            return;
        }

        string detalleTipo = nombre == "input" ? " type=\"" + tipo + "\"" : string.Empty;
        hallazgos.Add(Nuevo("AX04", GravedadAccesibilidad.Error, fichero, linea, $"<{nombre}{detalleTipo}> sin etiqueta (label for, label envolvente, aria-label o aria-labelledby)."));
    }

    private static void ComprobarAriaHuerfana(Dictionary<string, string> atributos, HashSet<string> ids, string fichero, int linea, List<HallazgoAccesibilidad> hallazgos)
    {
        foreach (string clave in new[] { "aria-labelledby", "aria-describedby", "aria-controls" })
        {
            if (!atributos.TryGetValue(clave, out string? referencias) || referencias.Contains('@', StringComparison.Ordinal))
            {
                continue;
            }

            foreach (string referencia in referencias.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!ids.Contains(referencia))
                {
                    hallazgos.Add(Nuevo("AX16", GravedadAccesibilidad.Aviso, fichero, linea, $"{clave} apunta a '{referencia}', que no existe en este fichero (valido si lo define un parcial o el diseno comun)."));
                }
            }
        }
    }

    private static void ComprobarDisenoComun(string limpio, string fichero, List<HallazgoAccesibilidad> hallazgos)
    {
        if (!Regex.IsMatch(limpio, @"<main(?=[\s>])|role\s*=\s*""main""", Opciones))
        {
            hallazgos.Add(Nuevo("AX11", GravedadAccesibilidad.Error, fichero, 1, "El diseno comun no tiene region principal (<main> o role=\"main\")."));
        }

        Match salto = Regex.Match(limpio, @"<a\b[^>]*href\s*=\s*""#(?<id>[\w-]+)""[^>]*>", Opciones);
        if (!salto.Success || !ObtenerIds(limpio).Contains(salto.Groups["id"].Value))
        {
            hallazgos.Add(Nuevo("AX12", GravedadAccesibilidad.Error, fichero, 1, "El diseno comun no tiene un enlace de salto al contenido cuyo destino exista."));
        }
    }

    private static string Limpiar(string contenido)
    {
        string sinRazor = _comentariosRazor.Replace(contenido, m => ConservarSaltos(m.Value));
        string sinHtml = _comentariosHtml.Replace(sinRazor, m => ConservarSaltos(m.Value));
        return _scriptsYEstilos.Replace(sinHtml, m => m.Groups[1].Value + ConservarSaltos(m.Groups[3].Value) + m.Groups[4].Value);
    }

    private static string ConservarSaltos(string texto)
    {
        StringBuilder sb = new();
        foreach (char c in texto)
        {
            sb.Append(c == '\n' ? '\n' : ' ');
        }

        return sb.ToString();
    }

    private static int LineaDe(string texto, int indice)
    {
        int linea = 1;
        for (int i = 0; i < indice && i < texto.Length; i++)
        {
            if (texto[i] == '\n')
            {
                linea++;
            }
        }

        return linea;
    }

    private static Dictionary<string, string> LeerAtributos(string texto)
    {
        Dictionary<string, string> resultado = new(StringComparer.OrdinalIgnoreCase);
        foreach (Match a in _atributo.Matches(texto))
        {
            string clave = a.Groups["k"].Value;
            if (!resultado.ContainsKey(clave))
            {
                resultado[clave] = a.Groups["v"].Success ? a.Groups["v"].Value : string.Empty;
            }
        }

        return resultado;
    }

    private static string Tipo(Dictionary<string, string> atributos) =>
        atributos.TryGetValue("type", out string? t) && !string.IsNullOrWhiteSpace(t) ? t.ToLowerInvariant() : "text";

    private static bool TieneNombreEnAtributos(Dictionary<string, string> atributos, bool incluirTitle = true)
    {
        string[] claves = incluirTitle ? new[] { "aria-label", "aria-labelledby", "title" } : new[] { "aria-label", "aria-labelledby" };
        foreach (string clave in claves)
        {
            if (atributos.TryGetValue(clave, out string? valor) && !string.IsNullOrWhiteSpace(valor))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TieneTextoVisible(string interior)
    {
        if (_imgConAlt.IsMatch(interior))
        {
            return true;
        }

        string texto = _entidades.Replace(_marcas.Replace(interior, " "), " ");
        foreach (Rune r in texto.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(r) || r.Value == '@')
            {
                return true;
            }
        }

        return false;
    }

    private static string InteriorDe(string texto, Match apertura, string nombre)
    {
        int inicio = apertura.Index + apertura.Length;
        int cierre = texto.IndexOf("</" + nombre, inicio, StringComparison.OrdinalIgnoreCase);
        return cierre < 0 ? string.Empty : texto.Substring(inicio, cierre - inicio);
    }

    private static HashSet<string> ObtenerIds(string texto)
    {
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(texto, @"\bid\s*=\s*""(?<v>[^""]+)""", Opciones))
        {
            ids.Add(m.Groups["v"].Value);
        }

        return ids;
    }

    private static HashSet<string> ObtenerParaDeLabels(string texto)
    {
        HashSet<string> para = new(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(texto, @"<label\b[^>]*\bfor\s*=\s*""(?<v>[^""]+)""", Opciones))
        {
            para.Add(m.Groups["v"].Value);
        }

        return para;
    }

    private static List<(int Inicio, int Fin)> ObtenerRangosLabel(string texto)
    {
        List<(int Inicio, int Fin)> rangos = new();
        foreach (Match m in Regex.Matches(texto, @"<label\b[^>]*>(?<c>.*?)</label>", Opciones))
        {
            rangos.Add((m.Index, m.Index + m.Length));
        }

        return rangos;
    }

    private static HallazgoAccesibilidad Nuevo(string regla, GravedadAccesibilidad gravedad, string fichero, int linea, string mensaje) =>
        new(regla, gravedad, fichero, linea, mensaje);
}
