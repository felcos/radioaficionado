using System.Xml;
using System.Xml.Linq;

namespace RadioAficionado.Compartido.Accesibilidad;

/// <summary>
/// Auditor estatico de accesibilidad para vistas Avalonia (<c>.axaml</c>) del Escritorio y del movil: controles sin nombre accesible para
/// los lectores de pantalla (UI Automation en Windows, VoiceOver, TalkBack), imagenes sin texto alternativo y controles que se quitan del orden de
/// tabulacion. Reparto del PRP: el PRP de temas pone <c>AutomationProperties</c> en los controles que crea o toca; este auditor cubre el resto
/// de las vistas.
/// </summary>
/// <remarks>
/// Reglas: AXA01 boton sin nombre; AXA02 campo de entrada sin nombre; AXA03 casilla, opcion o interruptor sin nombre; AXA04 imagen sin nombre;
/// AXA05 control interactivo con <c>Focusable="False"</c>; AXA06 tabla de datos sin nombre (aviso); AXA07 campo que solo tiene marca de agua
/// (aviso: la marca de agua desaparece al escribir y no siempre la lee el lector).
/// </remarks>
public static class AuditorAccesibilidadAxaml
{
    private static readonly HashSet<string> _botones = new(StringComparer.Ordinal)
    {
        "Button", "ToggleButton", "RepeatButton", "SplitButton", "ToggleSplitButton", "HyperlinkButton"
    };

    private static readonly HashSet<string> _entradas = new(StringComparer.Ordinal)
    {
        "TextBox", "AutoCompleteBox", "NumericUpDown", "ComboBox", "DatePicker", "TimePicker", "Slider", "MaskedTextBox", "CalendarDatePicker"
    };

    private static readonly HashSet<string> _opciones = new(StringComparer.Ordinal)
    {
        "CheckBox", "RadioButton", "ToggleSwitch"
    };

    private static readonly HashSet<string> _interactivos = new(StringComparer.Ordinal)
    {
        "Button", "ToggleButton", "RepeatButton", "TextBox", "ComboBox", "CheckBox", "RadioButton", "ToggleSwitch", "NumericUpDown", "Slider", "ListBox", "DataGrid", "TabControl"
    };

    /// <summary>
    /// Audita el contenido de un fichero <c>.axaml</c>.
    /// </summary>
    /// <param name="contenido">Texto XML.</param>
    /// <param name="nombreFichero">Nombre para los mensajes.</param>
    /// <returns>Hallazgos ordenados por linea. Un XML mal formado produce un hallazgo de error AXA00.</returns>
    public static IReadOnlyList<HallazgoAccesibilidad> Auditar(string contenido, string nombreFichero)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        ArgumentException.ThrowIfNullOrWhiteSpace(nombreFichero);

        XDocument documento;
        try
        {
            documento = XDocument.Parse(contenido, LoadOptions.SetLineInfo);
        }
        catch (XmlException ex)
        {
            return new[] { new HallazgoAccesibilidad("AXA00", GravedadAccesibilidad.Error, nombreFichero, ex.LineNumber, "XML mal formado: " + ex.Message) };
        }

        List<HallazgoAccesibilidad> hallazgos = new();
        foreach (XElement elemento in documento.Descendants())
        {
            string tipo = elemento.Name.LocalName;
            if (tipo.Contains('.', StringComparison.Ordinal))
            {
                continue;
            }

            int linea = ((IXmlLineInfo)elemento).LineNumber;
            bool conNombre = TieneNombreAutomatizacion(elemento);
            bool oculto = ValorDe(elemento, "AutomationProperties.AccessibilityView") == "Raw";

            if (oculto)
            {
                continue;
            }

            if (_interactivos.Contains(tipo) && string.Equals(ValorDe(elemento, "Focusable"), "False", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(ValorDe(elemento, "IsHitTestVisible"), "False", StringComparison.OrdinalIgnoreCase))
            {
                hallazgos.Add(Nuevo("AXA05", GravedadAccesibilidad.Error, nombreFichero, linea, $"<{tipo} Focusable=\"False\"> queda fuera del orden de tabulacion: no es operable con teclado."));
            }

            if (_botones.Contains(tipo))
            {
                if (!conNombre && !TieneContenidoConTexto(elemento))
                {
                    hallazgos.Add(Nuevo("AXA01", GravedadAccesibilidad.Error, nombreFichero, linea, $"<{tipo}> sin nombre accesible (Content con texto o AutomationProperties.Name)."));
                }
            }
            else if (_entradas.Contains(tipo))
            {
                if (!conNombre)
                {
                    bool soloMarcaDeAgua = !string.IsNullOrWhiteSpace(ValorDe(elemento, "Watermark")) || !string.IsNullOrWhiteSpace(ValorDe(elemento, "PlaceholderText"));
                    hallazgos.Add(soloMarcaDeAgua
                        ? Nuevo("AXA07", GravedadAccesibilidad.Aviso, nombreFichero, linea, $"<{tipo}> solo tiene marca de agua: anade AutomationProperties.Name o LabeledBy.")
                        : Nuevo("AXA02", GravedadAccesibilidad.Error, nombreFichero, linea, $"<{tipo}> sin nombre accesible (AutomationProperties.Name o LabeledBy)."));
                }
            }
            else if (_opciones.Contains(tipo))
            {
                if (!conNombre && !TieneContenidoConTexto(elemento) && string.IsNullOrWhiteSpace(ValorDe(elemento, "OnContent")))
                {
                    hallazgos.Add(Nuevo("AXA03", GravedadAccesibilidad.Error, nombreFichero, linea, $"<{tipo}> sin nombre accesible (Content con texto o AutomationProperties.Name)."));
                }
            }
            else if (tipo == "Image")
            {
                if (!conNombre)
                {
                    hallazgos.Add(Nuevo("AXA04", GravedadAccesibilidad.Error, nombreFichero, linea, "<Image> sin AutomationProperties.Name (o AccessibilityView=\"Raw\" si es decorativa)."));
                }
            }
            else if (tipo == "DataGrid" && !conNombre)
            {
                hallazgos.Add(Nuevo("AXA06", GravedadAccesibilidad.Aviso, nombreFichero, linea, "<DataGrid> sin AutomationProperties.Name: el lector no sabe de que tabla se trata."));
            }
        }

        return hallazgos.OrderBy(h => h.Linea).ToList();
    }

    private static string? ValorDe(XElement elemento, string atributo)
    {
        XAttribute? a = elemento.Attributes().FirstOrDefault(x => x.Name.LocalName == atributo);
        return a?.Value;
    }

    private static bool TieneNombreAutomatizacion(XElement elemento)
    {
        if (!string.IsNullOrWhiteSpace(ValorDe(elemento, "AutomationProperties.Name"))
            || !string.IsNullOrWhiteSpace(ValorDe(elemento, "AutomationProperties.LabeledBy")))
        {
            return true;
        }

        return elemento.Elements().Any(e => e.Name.LocalName.EndsWith(".AutomationProperties.Name", StringComparison.Ordinal) || e.Name.LocalName == "AutomationProperties.Name");
    }

    private static bool TieneContenidoConTexto(XElement elemento)
    {
        string? contenido = ValorDe(elemento, "Content") ?? ValorDe(elemento, "Header");
        if (!string.IsNullOrWhiteSpace(contenido) && (contenido.Contains('{', StringComparison.Ordinal) || contenido.Any(char.IsLetterOrDigit)))
        {
            return true;
        }

        // Contenido anidado: un TextBlock con Text, o texto directo.
        if (elemento.Nodes().OfType<XText>().Any(t => t.Value.Any(char.IsLetterOrDigit)))
        {
            return true;
        }

        foreach (XElement hijo in elemento.Descendants())
        {
            if (hijo.Name.LocalName is "TextBlock" or "AccessText" or "Run" or "Label")
            {
                string? texto = ValorDe(hijo, "Text") ?? ValorDe(hijo, "Content");
                if ((!string.IsNullOrWhiteSpace(texto) && (texto.Contains('{', StringComparison.Ordinal) || texto.Any(char.IsLetterOrDigit)))
                    || hijo.Nodes().OfType<XText>().Any(t => t.Value.Any(char.IsLetterOrDigit)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static HallazgoAccesibilidad Nuevo(string regla, GravedadAccesibilidad gravedad, string fichero, int linea, string mensaje) =>
        new(regla, gravedad, fichero, linea, mensaje);
}
