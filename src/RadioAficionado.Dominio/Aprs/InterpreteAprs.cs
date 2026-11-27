using System.Globalization;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Dominio.Aprs;

/// <summary>
/// Interprete de los formatos de APRS que se leen del campo de informacion y no necesitan red ni proyectos de infraestructura:
/// mensajes (con confirmaciones y rechazos), meteorologia, telemetria, estado y posiciones Mic-E.
/// La posicion normal y comprimida, y los objetos, siguen en <c>ParserAprs</c> (Infraestructura).
/// </summary>
/// <remarks>
/// Todas las funciones son puras y no lanzan excepciones por datos de entrada invalidos: devuelven <c>null</c>.
/// Los formatos se basan en la especificacion APRS 1.0.1 (capitulos de mensajes, meteorologia, telemetria y Mic-E).
/// </remarks>
public static class InterpreteAprs
{
    private const double NudosAKmh = 1.852;

    /// <summary>
    /// Interpreta un mensaje APRS: <c>:DESTINO  :texto{numero</c>, <c>:DESTINO  :ack123</c>, <c>:DESTINO  :rej123</c> o un boletin.
    /// A diferencia de <c>ParserAprs.ParsearMensaje</c>, el destinatario puede ser un nombre libre de APRS y se admite la variante.
    /// </summary>
    /// <param name="contenido">Campo de informacion completo (empieza por <c>:</c>).</param>
    /// <returns>El mensaje, o null si no tiene el formato de un mensaje.</returns>
    public static MensajeAprsInterpretado? ParsearMensaje(string? contenido)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(contenido) || contenido.Length < 11 || contenido[0] != ':' || contenido[10] != ':')
        {
            return null;
        }

        string destinatarioTexto = contenido[1..10].Trim();
        if (!IdentificadorAprs.TryParse(destinatarioTexto, out IdentificadorAprs? destinatario))
        {
            return null;
        }

        string resto = contenido[11..];

        if (resto.StartsWith("ack", StringComparison.Ordinal) && resto.Length > 3 && !resto.Contains(' ') && EsNumeroDeMensaje(resto[3..]))
        {
            return new MensajeAprsInterpretado(destinatario, string.Empty, null, TipoMensajeAprs.Confirmacion, resto[3..]);
        }

        if (resto.StartsWith("rej", StringComparison.Ordinal) && resto.Length > 3 && !resto.Contains(' ') && EsNumeroDeMensaje(resto[3..]))
        {
            return new MensajeAprsInterpretado(destinatario, string.Empty, null, TipoMensajeAprs.Rechazo, resto[3..]);
        }

        string texto = resto;
        string? numero = null;
        int llave = resto.LastIndexOf('{');
        if (llave >= 0)
        {
            texto = resto[..llave];
            numero = resto[(llave + 1)..];
            // Formato nuevo "{NNN}RRR": el numero util es el que va antes de la llave de cierre.
            int cierre = numero.IndexOf('}');
            if (cierre >= 0)
            {
                numero = numero[..cierre];
            }

            if (numero.Length is 0 or > 5)
            {
                // Una llave suelta dentro del texto, no un numero de seguimiento.
                texto = resto;
                numero = null;
            }
        }

        bool boletin = destinatario.Nombre.StartsWith("BLN", StringComparison.Ordinal);
        return new MensajeAprsInterpretado(destinatario, texto, numero, boletin ? TipoMensajeAprs.Boletin : TipoMensajeAprs.Mensaje);
    }

    /// <summary>
    /// Interpreta un informe de meteorologia: sin posicion (<c>_MMDDHHMMc...</c>) o con posicion (simbolo <c>_</c> tras las coordenadas).
    /// </summary>
    /// <param name="contenido">Campo de informacion completo.</param>
    /// <returns>El informe, o null si no es meteorologia o no trae ningun valor.</returns>
    public static MeteorologiaAprs? ParsearMeteorologia(string? contenido)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(contenido) || contenido.Length < 5)
        {
            return null;
        }

        string campos;
        Coordenadas? coordenadas = null;

        if (contenido[0] == '_')
        {
            // _MMDDHHMM (8 digitos de hora) y despues c###s###g###t###...
            campos = contenido.Length > 9 ? contenido[9..] : string.Empty;
        }
        else if (contenido[0] is '!' or '=' or '/' or '@')
        {
            int inicio = contenido[0] is '/' or '@' ? 8 : 1;
            if (contenido.Length < inicio + 19)
            {
                return null;
            }

            string posicion = contenido[inicio..];
            // Posicion sin comprimir: el simbolo (indice 18) debe ser '_' y la tabla va en el indice 8.
            if (posicion.Length >= 19 && posicion[18] == '_' && (posicion[7] is 'N' or 'S'))
            {
                coordenadas = LeerCoordenadasSinComprimir(posicion);
                campos = posicion[19..];
            }
            else if (posicion.Length >= 13 && posicion[9] == '_')
            {
                coordenadas = LeerCoordenadasComprimidas(posicion);
                campos = posicion[13..];
            }
            else
            {
                return null;
            }
        }
        else
        {
            return null;
        }

        int? direccion = null;
        double? viento = null;
        double? racha = null;
        double? temperatura = null;
        double? lluvia1h = null;
        double? lluvia24h = null;
        double? lluviaDia = null;
        int? humedad = null;
        double? presion = null;
        bool alguno = false;

        // En la forma con posicion, el viento viene como ###/### (direccion/velocidad) justo al principio.
        int i = 0;
        if (campos.Length >= 7 && campos[3] == '/' && TryEntero(campos[..3], out int dirBarra) && TryEntero(campos.Substring(4, 3), out int velBarra))
        {
            direccion = dirBarra;
            viento = velBarra;
            alguno = true;
            i = 7;
        }

        while (i < campos.Length)
        {
            char clave = campos[i];
            int longitud = clave switch
            {
                'c' or 's' or 'g' or 't' or 'r' or 'p' or 'P' => 3,
                'h' => 2,
                'b' => 5,
                'L' or 'l' => 3,
                _ => 0
            };

            if (longitud == 0 || i + 1 + longitud > campos.Length)
            {
                break;
            }

            string valor = campos.Substring(i + 1, longitud);
            i += 1 + longitud;

            // Un valor de solo puntos o espacios significa "dato no disponible".
            bool negativoPosible = clave == 't' && valor.StartsWith('-');
            if (!negativoPosible && !valor.All(char.IsDigit))
            {
                continue;
            }

            if (!int.TryParse(valor, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int numero))
            {
                continue;
            }

            switch (clave)
            {
                case 'c':
                    direccion = numero;
                    alguno = true;
                    break;
                case 's':
                    viento = numero;
                    alguno = true;
                    break;
                case 'g':
                    racha = numero;
                    alguno = true;
                    break;
                case 't':
                    temperatura = numero;
                    alguno = true;
                    break;
                case 'r':
                    lluvia1h = numero;
                    alguno = true;
                    break;
                case 'p':
                    lluvia24h = numero;
                    alguno = true;
                    break;
                case 'P':
                    lluviaDia = numero;
                    alguno = true;
                    break;
                case 'h':
                    humedad = numero == 0 ? 100 : numero;
                    alguno = true;
                    break;
                case 'b':
                    presion = numero / 10.0;
                    alguno = true;
                    break;
            }
        }

        if (!alguno)
        {
            return null;
        }

        return new MeteorologiaAprs(direccion, viento, racha, temperatura, lluvia1h, lluvia24h, lluviaDia, humedad, presion, coordenadas);
    }

    /// <summary>
    /// Interpreta la telemetria <c>T#sss,a1,a2,a3,a4,a5,bbbbbbbb</c>.
    /// </summary>
    /// <param name="contenido">Campo de informacion completo.</param>
    /// <returns>La telemetria, o null si el formato no es valido.</returns>
    public static TelemetriaAprs? ParsearTelemetria(string? contenido)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(contenido) || !contenido.StartsWith("T#", StringComparison.Ordinal))
        {
            return null;
        }

        string[] partes = contenido[2..].Split(',');
        if (partes.Length < 6 || partes[0].Length == 0 || partes[0].Length > 3)
        {
            return null;
        }

        List<int?> analogicos = new(5);
        for (int i = 1; i <= 5; i++)
        {
            if (int.TryParse(partes[i], NumberStyles.None, CultureInfo.InvariantCulture, out int valor) && valor is >= 0 and <= 255)
            {
                analogicos.Add(valor);
            }
            else if (string.IsNullOrWhiteSpace(partes[i]))
            {
                analogicos.Add(null);
            }
            else
            {
                return null;
            }
        }

        string bits = partes.Length > 6 ? partes[6].Trim() : string.Empty;
        if (bits.Length > 8 || bits.Any(c => c is not ('0' or '1')))
        {
            return null;
        }

        return new TelemetriaAprs(partes[0], analogicos.AsReadOnly(), bits);
    }

    /// <summary>
    /// Interpreta un informe de estado (<c>&gt;texto</c>), con o sin marca de hora <c>DDHHMMz</c>.
    /// </summary>
    /// <param name="contenido">Campo de informacion completo.</param>
    /// <returns>El estado, o null si no empieza por <c>&gt;</c>.</returns>
    public static EstadoAprs? ParsearEstado(string? contenido)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(contenido) || contenido[0] != '>')
        {
            return null;
        }

        string resto = contenido[1..];
        if (resto.Length >= 7 && resto[6] == 'z' && resto[..6].All(char.IsDigit))
        {
            return new EstadoAprs(resto[7..].Trim(), resto[..7]);
        }

        return new EstadoAprs(resto.Trim(), null);
    }

    /// <summary>
    /// Indica si un campo de informacion y un destino corresponden a una posicion Mic-E (tipos de dato <c>`</c>, <c>'</c>, 0x1C y 0x1D).
    /// </summary>
    /// <param name="destino">Campo de destino del paquete.</param>
    /// <param name="contenido">Campo de informacion.</param>
    /// <returns>True si tiene la forma de Mic-E.</returns>
    public static bool EsMicE(string? destino, string? contenido)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(destino) || destino.Length < 6 || string.IsNullOrEmpty(contenido) || contenido.Length < 9)
        {
            return false;
        }

        bool tipoMicE = contenido[0] is '`' or '\'' or '\u001c' or '\u001d';
        return tipoMicE && EsDestinoMicE(destino);
    }

    /// <summary>
    /// Decodifica una posicion Mic-E: la latitud va en los 6 primeros caracteres del destino y la longitud, el rumbo y la velocidad
    /// en el campo de informacion.
    /// </summary>
    /// <param name="destino">Campo de destino (por ejemplo <c>332UV4</c>), con o sin variante.</param>
    /// <param name="contenido">Campo de informacion completo (<c>`</c> seguido de 8 caracteres y comentario).</param>
    /// <returns>La posicion (velocidad en nudos, altitud en metros si la lleva), o null si no es Mic-E valido.</returns>
    public static PosicionAprs? DecodificarMicE(string? destino, string? contenido)
    {
        if (!EsMicE(destino, contenido))
        {
            return null;
        }

        string d = destino!.Split('-')[0];
        string info = contenido!;
        int[] digitos = new int[6];

        for (int i = 0; i < 6; i++)
        {
            int? valor = DigitoMicE(d[i]);
            if (valor is null)
            {
                return null;
            }

            digitos[i] = valor.Value;
        }

        bool norte = d[3] is >= 'P' and <= 'Z';
        bool desplazamiento100 = d[4] is >= 'P' and <= 'Z';
        bool este = d[5] is >= 'P' and <= 'Z';

        double latitud = (digitos[0] * 10) + digitos[1] + (((digitos[2] * 10) + digitos[3] + (((digitos[4] * 10) + digitos[5]) / 100.0)) / 60.0);
        if (!norte)
        {
            latitud = -latitud;
        }

        int grados = info[1] - 28;
        if (desplazamiento100)
        {
            grados += 100;
        }

        if (grados >= 190)
        {
            grados -= 190;
        }
        else if (grados >= 180)
        {
            grados -= 80;
        }

        int minutos = info[2] - 28;
        if (minutos >= 60)
        {
            minutos -= 60;
        }

        int centesimas = info[3] - 28;
        double longitud = grados + ((minutos + (centesimas / 100.0)) / 60.0);
        if (!este)
        {
            longitud = -longitud;
        }

        int sp = ((info[4] - 28) * 10) + ((info[5] - 28) / 10);
        int dc = (((info[5] - 28) % 10) * 100) + (info[6] - 28);
        if (sp >= 800)
        {
            sp -= 800;
        }

        if (dc >= 400)
        {
            dc -= 400;
        }

        char simbolo = info[7];
        char tabla = info[8];
        string comentario = info.Length > 9 ? info[9..] : string.Empty;

        double? altitud = null;
        int cierre = comentario.IndexOf('}');
        if (cierre >= 3)
        {
            // Altitud en metros respecto a 10 km por debajo del nivel del mar, en base 91 (3 caracteres antes de '}').
            int a = ((comentario[cierre - 3] - 33) * 91 * 91) + ((comentario[cierre - 2] - 33) * 91) + (comentario[cierre - 1] - 33);
            altitud = a - 10000;
            comentario = (comentario[..(cierre - 3)] + comentario[(cierre + 1)..]);
        }

        if (latitud is < -90 or > 90 || longitud is < -180 or > 180)
        {
            return null;
        }

        string? comentarioFinal = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim();
        double? velocidad = sp;
        double? rumbo = dc == 0 ? null : dc;
        return new PosicionAprs(new Coordenadas(latitud, longitud), simbolo, tabla, velocidad, rumbo, altitud, comentarioFinal);
    }

    /// <summary>Convierte nudos a kilometros por hora.</summary>
    /// <param name="nudos">Velocidad en nudos.</param>
    /// <returns>Velocidad en km/h, con un decimal.</returns>
    public static double NudosAKilometrosPorHora(double nudos) => Math.Round(nudos * NudosAKmh, 1);

    private static bool EsDestinoMicE(string destino)
    {
        string d = destino.Split('-')[0];
        if (d.Length < 6)
        {
            return false;
        }

        for (int i = 0; i < 6; i++)
        {
            if (DigitoMicE(d[i]) is null)
            {
                return false;
            }
        }

        return true;
    }

    private static int? DigitoMicE(char c)
    {
        if (c is >= '0' and <= '9')
        {
            return c - '0';
        }

        if (c is >= 'A' and <= 'J')
        {
            return c - 'A';
        }

        if (c is >= 'P' and <= 'Y')
        {
            return c - 'P';
        }

        // K, L y Z significan espacio (posicion ambigua): cuentan como 0.
        if (c is 'K' or 'L' or 'Z')
        {
            return 0;
        }

        return null;
    }

    private static bool EsNumeroDeMensaje(string texto) => texto.Length is >= 1 and <= 5 && texto.All(c => char.IsLetterOrDigit(c));

    private static bool TryEntero(string texto, out int valor)
    {
        return int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out valor);
    }

    private static Coordenadas? LeerCoordenadasSinComprimir(string dato)
    {
        try
        {
            double lat = int.Parse(dato[..2], CultureInfo.InvariantCulture) + (double.Parse(dato[2..7], CultureInfo.InvariantCulture) / 60.0);
            double lon = int.Parse(dato[9..12], CultureInfo.InvariantCulture) + (double.Parse(dato[12..17], CultureInfo.InvariantCulture) / 60.0);
            if (dato[7] == 'S')
            {
                lat = -lat;
            }

            if (dato[17] == 'W')
            {
                lon = -lon;
            }

            return new Coordenadas(lat, lon);
        }
        catch (Exception excepcion) when (excepcion is FormatException or ArgumentOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    private static Coordenadas? LeerCoordenadasComprimidas(string dato)
    {
        try
        {
            int lat = ((dato[1] - 33) * 753571) + ((dato[2] - 33) * 8281) + ((dato[3] - 33) * 91) + (dato[4] - 33);
            int lon = ((dato[5] - 33) * 753571) + ((dato[6] - 33) * 8281) + ((dato[7] - 33) * 91) + (dato[8] - 33);
            return new Coordenadas(90.0 - (lat / 380926.0), -180.0 + (lon / 190463.0));
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
