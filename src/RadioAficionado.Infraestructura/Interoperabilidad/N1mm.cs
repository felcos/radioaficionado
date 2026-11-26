using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Infraestructura.Interoperabilidad;

/// <summary>Tipo de mensaje de contacto de N1MM Logger+.</summary>
public enum TipoMensajeN1mm
{
    /// <summary>Contacto nuevo (contactinfo).</summary>
    Contacto,

    /// <summary>Contacto editado (contactreplace).</summary>
    Reemplazo,

    /// <summary>Contacto borrado (contactdelete).</summary>
    Borrado,

    /// <summary>Intencion de trabajar a una estacion, antes de registrar el contacto (lookupinfo).</summary>
    Consulta,

    /// <summary>Estado de un radio (RadioInfo).</summary>
    Radio
}

/// <summary>Datos de un mensaje de contacto de N1MM+.</summary>
/// <param name="Tipo">Tipo de mensaje.</param>
/// <param name="Id">Identificador unico del contacto (GUID de 32 caracteres hexadecimales).</param>
/// <param name="Marca">Hora del contacto (UTC).</param>
/// <param name="Indicativo">Indicativo contactado.</param>
/// <param name="IndicativoPropio">Indicativo de la estacion.</param>
/// <param name="FrecuenciaHz">Frecuencia de recepcion en hercios.</param>
/// <param name="Modo">Modo.</param>
/// <param name="Enviado">Reporte enviado.</param>
/// <param name="Recibido">Reporte recibido.</param>
/// <param name="Localizador">Cuadricula.</param>
/// <param name="Comentario">Comentario.</param>
/// <param name="Potencia">Potencia indicada por la estacion contactada.</param>
/// <param name="IndicativoAnterior">En un reemplazo, indicativo original.</param>
/// <param name="MarcaAnterior">En un reemplazo, hora original.</param>
public sealed record ContactoN1mm(
    TipoMensajeN1mm Tipo,
    string Id,
    DateTimeOffset Marca,
    string Indicativo,
    string IndicativoPropio,
    long FrecuenciaHz,
    string Modo,
    string Enviado,
    string Recibido,
    string Localizador,
    string Comentario,
    string Potencia,
    string? IndicativoAnterior,
    DateTimeOffset? MarcaAnterior);

/// <summary>Datos de un mensaje de radio de N1MM+.</summary>
/// <param name="NombreEstacion">Nombre de la estacion de red.</param>
/// <param name="NumeroRadio">Numero de radio.</param>
/// <param name="FrecuenciaHz">Frecuencia en hercios.</param>
/// <param name="FrecuenciaTxHz">Frecuencia de transmision en hercios.</param>
/// <param name="Modo">Modo.</param>
/// <param name="Transmitiendo">N1MM+ inicio una transmision.</param>
public sealed record RadioN1mm(string NombreEstacion, int NumeroRadio, long FrecuenciaHz, long FrecuenciaTxHz, string Modo, bool Transmitiendo);

/// <summary>Resultado de analizar un datagrama XML de N1MM+.</summary>
/// <param name="Valido">El mensaje se interpreto correctamente.</param>
/// <param name="Motivo">Motivo del descarte.</param>
/// <param name="Contacto">Datos si es un mensaje de contacto.</param>
/// <param name="Radio">Datos si es un mensaje de radio.</param>
public sealed record ResultadoN1mm(bool Valido, string? Motivo, ContactoN1mm? Contacto, RadioN1mm? Radio);

/// <summary>
/// Interpreta de forma segura los mensajes XML de N1MM Logger+ (contactinfo, contactreplace, contactdelete, lookupinfo y
/// RadioInfo). Prohibe DTD, no resuelve entidades externas, limita el tamano y el numero de elementos y valida cada campo.
/// Formato verificado contra la documentacion oficial de N1MM Logger+ (apendice "External UDP Messages"): frecuencias en unidades
/// de 10 Hz, hora en UTC "aaaa-mm-dd hh:mm:ss" y puerto recomendado 12060.
/// </summary>
public static class ParserN1mmXml
{
    private const int MaximoElementos = 120;
    private const int MaximoLongitudCampo = 300;
    private static readonly Regex _espaciosEnHora = new(@"\s*:\s*", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Analiza el XML.</summary>
    /// <param name="datos">Bytes del datagrama (UTF-8).</param>
    /// <param name="maximoBytes">Tamano maximo aceptado.</param>
    public static ResultadoN1mm Analizar(byte[] datos, int maximoBytes)
    {
        if (datos is null || datos.Length == 0)
        {
            return Descartado("datagrama vacio");
        }

        if (datos.Length > maximoBytes)
        {
            return Descartado("el XML supera el tamano maximo");
        }

        string texto;
        try
        {
            texto = new UTF8Encoding(false, true).GetString(datos).TrimStart('﻿').Trim();
        }
        catch (ArgumentException)
        {
            return Descartado("el XML no es UTF-8 valido");
        }

        XmlReaderSettings ajustes = new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = maximoBytes,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true
        };

        string nombreRaiz;
        Dictionary<string, string> campos = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            using StringReader lector = new(texto);
            using XmlReader xml = XmlReader.Create(lector, ajustes);
            if (!xml.Read())
            {
                return Descartado("XML vacio");
            }

            while (xml.NodeType != XmlNodeType.Element)
            {
                if (!xml.Read())
                {
                    return Descartado("no hay elemento raiz");
                }
            }

            nombreRaiz = xml.LocalName.ToLowerInvariant();
            if (!xml.IsEmptyElement)
            {
                xml.Read();
                int elementos = 0;
                while (xml.NodeType != XmlNodeType.EndElement && !xml.EOF)
                {
                    if (xml.NodeType == XmlNodeType.Element)
                    {
                        if (++elementos > MaximoElementos)
                        {
                            return Descartado("demasiados elementos");
                        }

                        string nombre = xml.LocalName;
                        string valor = xml.ReadElementContentAsString();
                        if (valor.Length > MaximoLongitudCampo)
                        {
                            return Descartado("un campo supera la longitud maxima");
                        }

                        campos[nombre] = valor.Trim();
                    }
                    else
                    {
                        xml.Read();
                    }
                }
            }
        }
        catch (XmlException ex)
        {
            return Descartado("XML no valido o con contenido prohibido: " + Primeros(ex.Message, 80));
        }
        catch (InvalidOperationException ex)
        {
            return Descartado("XML no valido: " + Primeros(ex.Message, 80));
        }

        return nombreRaiz switch
        {
            "contactinfo" => ConstruirContacto(TipoMensajeN1mm.Contacto, campos),
            "contactreplace" => ConstruirContacto(TipoMensajeN1mm.Reemplazo, campos),
            "contactdelete" => ConstruirContacto(TipoMensajeN1mm.Borrado, campos),
            "lookupinfo" => ConstruirContacto(TipoMensajeN1mm.Consulta, campos),
            "radioinfo" => ConstruirRadio(campos),
            _ => Descartado("tipo de mensaje no reconocido")
        };
    }

    private static ResultadoN1mm ConstruirContacto(TipoMensajeN1mm tipo, Dictionary<string, string> c)
    {
        string indicativo = Valor(c, "call").ToUpperInvariant();
        if (!AnalizadorMensajeCq.PareceIndicativo(indicativo))
        {
            return Descartado("indicativo no valido");
        }

        if (!IntentarMarca(Valor(c, "timestamp"), out DateTimeOffset marca))
        {
            return Descartado("hora no valida");
        }

        long frecuencia = 0;
        if (tipo != TipoMensajeN1mm.Borrado && !IntentarFrecuencia(Valor(c, "rxfreq").Length > 0 ? Valor(c, "rxfreq") : Valor(c, "txfreq"), out frecuencia))
        {
            return Descartado("frecuencia no valida");
        }

        string id = Valor(c, "ID");
        if (id.Length > 64)
        {
            return Descartado("identificador no valido");
        }

        DateTimeOffset? marcaAnterior = IntentarMarca(Valor(c, "oldtimestamp"), out DateTimeOffset anterior) ? anterior : null;
        string indicativoAnterior = Valor(c, "oldcall").ToUpperInvariant();

        return new ResultadoN1mm(
            true,
            null,
            new ContactoN1mm(
                tipo,
                id,
                marca,
                indicativo,
                Valor(c, "mycall").ToUpperInvariant(),
                frecuencia,
                NormalizarModo(Valor(c, "mode")),
                Valor(c, "snt"),
                Valor(c, "rcv"),
                Valor(c, "gridsquare"),
                Valor(c, "comment"),
                Valor(c, "power"),
                indicativoAnterior.Length > 0 && AnalizadorMensajeCq.PareceIndicativo(indicativoAnterior) ? indicativoAnterior : null,
                marcaAnterior),
            null);
    }

    private static ResultadoN1mm ConstruirRadio(Dictionary<string, string> c)
    {
        if (!IntentarFrecuencia(Valor(c, "Freq"), out long frecuencia))
        {
            return Descartado("frecuencia no valida");
        }

        IntentarFrecuencia(Valor(c, "TXFreq"), out long frecuenciaTx);
        int.TryParse(Valor(c, "RadioNr"), NumberStyles.None, CultureInfo.InvariantCulture, out int numero);
        bool transmitiendo = string.Equals(Valor(c, "IsTransmitting"), "True", StringComparison.OrdinalIgnoreCase);
        return new ResultadoN1mm(true, null, null, new RadioN1mm(Primeros(Valor(c, "StationName"), 40), numero, frecuencia, frecuenciaTx, NormalizarModo(Valor(c, "Mode")), transmitiendo));
    }

    /// <summary>Convierte el modo de N1MM+ al nombre de modo de ADIF cuando difiere (por ejemplo PSK31 a PSK).</summary>
    /// <param name="modo">Modo de N1MM+.</param>
    public static string NormalizarModo(string modo)
    {
        string mayus = modo.Trim().ToUpperInvariant();
        return mayus switch
        {
            "USB" or "LSB" => "SSB",
            "CWR" => "CW",
            "PSK31" or "PSK63" or "PSK125" or "BPSK31" or "BPSK63" => "PSK",
            "FSK" => "RTTY",
            _ => mayus
        };
    }

    /// <summary>Analiza la hora "aaaa-mm-dd hh:mm:ss" (acepta espacios alrededor de los dos puntos, como en los ejemplos oficiales).</summary>
    /// <param name="texto">Texto de la hora.</param>
    /// <param name="marca">Hora UTC.</param>
    public static bool IntentarMarca(string texto, out DateTimeOffset marca)
    {
        marca = default;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        string limpio = _espaciosEnHora.Replace(texto.Trim(), ":");
        if (!DateTime.TryParseExact(limpio, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fecha))
        {
            return false;
        }

        marca = new DateTimeOffset(DateTime.SpecifyKind(fecha, DateTimeKind.Utc));
        return marca.Year is >= 2000 and <= 2100;
    }

    private static bool IntentarFrecuencia(string texto, out long hercios)
    {
        hercios = 0;
        if (!long.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out long diezHz) || diezHz <= 0 || diezHz > 10_000_000_000)
        {
            return false;
        }

        hercios = diezHz * 10;
        return true;
    }

    private static string Valor(Dictionary<string, string> campos, string nombre)
    {
        return campos.TryGetValue(nombre, out string? v) ? v : string.Empty;
    }

    private static string Primeros(string texto, int maximo)
    {
        return texto.Length <= maximo ? texto : texto[..maximo];
    }

    private static ResultadoN1mm Descartado(string motivo)
    {
        return new ResultadoN1mm(false, motivo, null, null);
    }
}

/// <summary>Convierte un contacto del logbook en el mensaje <c>contactinfo</c> de N1MM Logger+.</summary>
public static class FormateadorN1mm
{
    /// <summary>Crea el XML del mensaje de contacto.</summary>
    /// <param name="qso">Contacto.</param>
    /// <param name="nombreEstacion">Nombre de la estacion de red (acotado a 15 caracteres como en N1MM+).</param>
    public static string CrearContacto(Qso qso, string nombreEstacion)
    {
        ArgumentNullException.ThrowIfNull(qso);
        DateTime utc = qso.FechaHoraInicio.UtcDateTime;
        string marca = utc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        long diezHz = qso.Frecuencia.Hz / 10;
        double mhz = qso.Frecuencia.MHz;
        BandaRadio? banda = qso.Frecuencia.ObtenerBanda();
        EntidadDxcc? entidad = CatalogoDxcc.ObtenerPorPrefijo(NormalizadorPortable.ParaEntidad(qso.IndicativoContacto.Valor));
        string nombre = nombreEstacion.Length > 15 ? nombreEstacion[..15] : nombreEstacion;

        using MemoryStream flujo = new();
        XmlWriterSettings ajustes = new() { OmitXmlDeclaration = false, Encoding = new UTF8Encoding(false), Indent = false };
        using (XmlWriter xml = XmlWriter.Create(flujo, ajustes))
        {
            xml.WriteStartElement("contactinfo");
            Elemento(xml, "app", "RadioAficionado");
            Elemento(xml, "contestname", string.Empty);
            Elemento(xml, "contestnr", "0");
            Elemento(xml, "timestamp", marca);
            Elemento(xml, "mycall", qso.IndicativoPropio.Valor);
            Elemento(xml, "band", (banda.HasValue ? Math.Round(mhz, 3) : mhz).ToString("0.###", CultureInfo.InvariantCulture));
            Elemento(xml, "rxfreq", diezHz.ToString(CultureInfo.InvariantCulture));
            Elemento(xml, "txfreq", diezHz.ToString(CultureInfo.InvariantCulture));
            Elemento(xml, "operator", string.Empty);
            Elemento(xml, "mode", qso.Modo.ToString());
            Elemento(xml, "call", qso.IndicativoContacto.Valor);
            Elemento(xml, "countryprefix", entidad?.Prefijo ?? string.Empty);
            Elemento(xml, "wpxprefix", string.Empty);
            Elemento(xml, "stationprefix", qso.IndicativoPropio.Valor);
            Elemento(xml, "continent", entidad?.Continente ?? string.Empty);
            Elemento(xml, "snt", qso.SenalEnviada);
            Elemento(xml, "sntnr", "0");
            Elemento(xml, "rcv", qso.SenalRecibida);
            Elemento(xml, "rcvnr", "0");
            Elemento(xml, "gridsquare", qso.LocalizadorContacto?.Valor ?? string.Empty);
            Elemento(xml, "exchange1", string.Empty);
            Elemento(xml, "section", string.Empty);
            Elemento(xml, "comment", qso.Notas ?? string.Empty);
            Elemento(xml, "qth", string.Empty);
            Elemento(xml, "name", string.Empty);
            Elemento(xml, "power", qso.Potencia.HasValue ? qso.Potencia.Value.ToString("0.#", CultureInfo.InvariantCulture) : string.Empty);
            Elemento(xml, "misctext", string.Empty);
            Elemento(xml, "zone", entidad is null ? "0" : entidad.ZonaCq.ToString(CultureInfo.InvariantCulture));
            Elemento(xml, "prec", string.Empty);
            Elemento(xml, "ck", "0");
            Elemento(xml, "ismultiplier1", "0");
            Elemento(xml, "ismultiplier2", "0");
            Elemento(xml, "ismultiplier3", "0");
            Elemento(xml, "points", "1");
            Elemento(xml, "radionr", "1");
            Elemento(xml, "run1run2", "1");
            Elemento(xml, "RoverLocation", string.Empty);
            Elemento(xml, "RadioInterfaced", "0");
            Elemento(xml, "NetworkedCompNr", "0");
            Elemento(xml, "IsOriginal", "True");
            Elemento(xml, "NetBiosName", string.Empty);
            Elemento(xml, "IsRunQSO", "0");
            Elemento(xml, "StationName", nombre);
            Elemento(xml, "ID", qso.Id.ToString("N", CultureInfo.InvariantCulture));
            Elemento(xml, "IsClaimedQso", "1");
            Elemento(xml, "oldtimestamp", marca);
            Elemento(xml, "oldcall", qso.IndicativoContacto.Valor);
            Elemento(xml, "SentExchange", string.Empty);
            xml.WriteEndElement();
        }

        return Encoding.UTF8.GetString(flujo.ToArray());
    }

    private static void Elemento(XmlWriter xml, string nombre, string valor)
    {
        xml.WriteElementString(nombre, LimpiarControl(valor));
    }

    private static string LimpiarControl(string texto)
    {
        StringBuilder sb = new(texto.Length);
        foreach (char c in texto)
        {
            if (!char.IsControl(c))
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
