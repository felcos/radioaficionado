using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Infraestructura.Correo;

/// <summary>
/// Lectura y escritura del formato de mensaje de Winlink (B2F): cabeceras de texto, linea en blanco, cuerpo y adjuntos, con su longitud en bytes.
/// </summary>
/// <remarks>
/// <para><b>Formato (segun la documentacion publica; verificar con Pat real, ver PENDIENTES.md):</b> <c>Mid</c>, <c>Body</c> (longitud), <c>Date</c>
/// (<c>yyyy/MM/dd HH:mm</c>, UTC), <c>From</c>, <c>Mbo</c>, <c>Subject</c>, <c>To</c> (una por destinatario), <c>Cc</c>, <c>Type</c> (<c>Private</c>) y
/// <c>File: tamano nombre</c> (una por adjunto); lineas terminadas en CRLF; el cuerpo y cada adjunto van seguidos de CRLF. El texto se codifica en
/// ISO-8859-1 (los caracteres fuera de ese juego se sustituyen por <c>?</c>).</para>
/// <para><b>Lo que NO hace:</b> no comprime ni negocia la sesion (eso es del protocolo propio, PRP futuro) ni cifra nada.</para>
/// </remarks>
public sealed class CodecMensajeB2f : ICodecMensajeB2f
{
    private const string Crlf = "\r\n";
    private const string FormatoFecha = "yyyy/MM/dd HH:mm";
    private const string AlfabetoMid = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    private static readonly System.Text.RegularExpressions.Regex _midValido = new(
        @"^[A-Za-z0-9_-]{1,12}$", System.Text.RegularExpressions.RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>Indica si un identificador de mensaje es seguro: solo letras, digitos, guion y guion bajo, de 1 a 12 caracteres (M1: se usa como nombre de fichero).</summary>
    /// <param name="mid">Identificador.</param>
    /// <returns>Verdadero si es valido.</returns>
    public static bool EsMidValido(string? mid) => !string.IsNullOrWhiteSpace(mid) && _midValido.IsMatch(mid);

    private static readonly Encoding _latin1 = Encoding.Latin1;

    /// <inheritdoc />
    public byte[] Escribir(MensajeCorreo mensaje)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        if (!EsMidValido(mensaje.Mid))
        {
            throw new ArgumentException("El mensaje necesita un identificador de 1 a 12 caracteres (letras, digitos, guion y guion bajo).", nameof(mensaje));
        }

        byte[] cuerpo = _latin1.GetBytes(NormalizarSaltos(mensaje.Cuerpo ?? string.Empty));
        StringBuilder cabecera = new();
        cabecera.Append("Mid: ").Append(mensaje.Mid).Append(Crlf);
        cabecera.Append("Body: ").Append(cuerpo.Length.ToString(CultureInfo.InvariantCulture)).Append(Crlf);
        cabecera.Append("Date: ").Append(mensaje.Fecha.UtcDateTime.ToString(FormatoFecha, CultureInfo.InvariantCulture)).Append(Crlf);
        cabecera.Append("From: ").Append(Limpiar(mensaje.Origen)).Append(Crlf);
        cabecera.Append("Mbo: ").Append(Limpiar(mensaje.Origen)).Append(Crlf);
        cabecera.Append("Subject: ").Append(Limpiar(mensaje.Asunto)).Append(Crlf);
        foreach (string destino in mensaje.Destinos)
        {
            cabecera.Append("To: ").Append(Limpiar(destino)).Append(Crlf);
        }

        foreach (string copia in mensaje.Copia)
        {
            cabecera.Append("Cc: ").Append(Limpiar(copia)).Append(Crlf);
        }

        cabecera.Append("Type: Private").Append(Crlf);
        foreach (AdjuntoCorreo adjunto in mensaje.Adjuntos)
        {
            cabecera.Append("File: ").Append(adjunto.Tamano.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Limpiar(adjunto.Nombre)).Append(Crlf);
        }

        cabecera.Append(Crlf);

        using MemoryStream salida = new();
        byte[] bytesCabecera = _latin1.GetBytes(cabecera.ToString());
        salida.Write(bytesCabecera);
        salida.Write(cuerpo);
        salida.Write(_latin1.GetBytes(Crlf));
        foreach (AdjuntoCorreo adjunto in mensaje.Adjuntos)
        {
            salida.Write(adjunto.Contenido);
            salida.Write(_latin1.GetBytes(Crlf));
        }

        return salida.ToArray();
    }

    /// <inheritdoc />
    public MensajeCorreo Leer(byte[] datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        int posicion = 0;
        MensajeCorreo mensaje = new() { Carpeta = CarpetaCorreo.Entrada, Estado = EstadoMensajeCorreo.Recibido };
        int longitudCuerpo = -1;
        List<(int Tamano, string Nombre)> ficheros = [];
        bool hayCabecera = false;

        while (true)
        {
            string? linea = LeerLinea(datos, ref posicion);
            if (linea is null)
            {
                throw new FormatException("El mensaje termina antes del fin de las cabeceras.");
            }

            if (linea.Length == 0)
            {
                break;
            }

            int dosPuntos = linea.IndexOf(':', StringComparison.Ordinal);
            if (dosPuntos <= 0)
            {
                throw new FormatException("Cabecera mal formada.");
            }

            hayCabecera = true;
            string nombre = linea[..dosPuntos].Trim();
            string valor = linea[(dosPuntos + 1)..].Trim();
            switch (nombre.ToLowerInvariant())
            {
                case "mid":
                    mensaje.Mid = valor;
                    break;
                case "body":
                    if (!int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out longitudCuerpo) || longitudCuerpo < 0)
                    {
                        throw new FormatException("Longitud de cuerpo invalida.");
                    }

                    break;
                case "date":
                    mensaje.Fecha = DateTime.TryParseExact(valor, FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime fecha)
                        ? new DateTimeOffset(fecha, TimeSpan.Zero)
                        : DateTimeOffset.UtcNow;
                    break;
                case "from":
                    mensaje.Origen = valor;
                    break;
                case "subject":
                    mensaje.Asunto = valor;
                    break;
                case "to":
                    mensaje.Destinos.Add(valor);
                    break;
                case "cc":
                    mensaje.Copia.Add(valor);
                    break;
                case "file":
                    ficheros.Add(LeerFichero(valor));
                    break;
            }
        }

        if (!hayCabecera || string.IsNullOrWhiteSpace(mensaje.Mid))
        {
            throw new FormatException("Falta el identificador de mensaje (Mid).");
        }

        if (!EsMidValido(mensaje.Mid))
        {
            throw new FormatException("El identificador de mensaje no es valido (1 a 12 caracteres: letras, digitos, guion y guion bajo).");
        }

        if (string.IsNullOrWhiteSpace(mensaje.Origen))
        {
            throw new FormatException("Falta el remitente (From).");
        }

        if (longitudCuerpo < 0)
        {
            throw new FormatException("Falta la longitud del cuerpo (Body).");
        }

        mensaje.Cuerpo = _latin1.GetString(Tomar(datos, ref posicion, longitudCuerpo)).Replace(Crlf, "\n", StringComparison.Ordinal);
        SaltarCrlfOpcional(datos, ref posicion);
        foreach ((int tamano, string nombre) in ficheros)
        {
            byte[] contenido = Tomar(datos, ref posicion, tamano);
            SaltarCrlfOpcional(datos, ref posicion);
            mensaje.Adjuntos.Add(new AdjuntoCorreo { Nombre = nombre, Contenido = contenido });
        }

        return mensaje;
    }

    /// <inheritdoc />
    public string GenerarMid()
    {
        char[] caracteres = new char[MensajeCorreo.LongitudMaximaMid];
        for (int i = 0; i < caracteres.Length; i++)
        {
            caracteres[i] = AlfabetoMid[RandomNumberGenerator.GetInt32(AlfabetoMid.Length)];
        }

        return new string(caracteres);
    }

    private static (int Tamano, string Nombre) LeerFichero(string valor)
    {
        int espacio = valor.IndexOf(' ', StringComparison.Ordinal);
        if (espacio <= 0
            || !int.TryParse(valor[..espacio], NumberStyles.None, CultureInfo.InvariantCulture, out int tamano)
            || tamano < 0)
        {
            throw new FormatException("Cabecera File invalida.");
        }

        string nombre = Path.GetFileName(valor[(espacio + 1)..].Trim());
        if (string.IsNullOrWhiteSpace(nombre))
        {
            throw new FormatException("Adjunto sin nombre.");
        }

        return (tamano, nombre);
    }

    private static string? LeerLinea(byte[] datos, ref int posicion)
    {
        if (posicion >= datos.Length)
        {
            return null;
        }

        int inicio = posicion;
        while (posicion < datos.Length && datos[posicion] != (byte)'\n')
        {
            posicion++;
        }

        if (posicion >= datos.Length)
        {
            return null;
        }

        int fin = posicion;
        posicion++;
        if (fin > inicio && datos[fin - 1] == (byte)'\r')
        {
            fin--;
        }

        return _latin1.GetString(datos, inicio, fin - inicio);
    }

    private static byte[] Tomar(byte[] datos, ref int posicion, int cantidad)
    {
        if (cantidad > datos.Length - posicion)
        {
            throw new FormatException("El mensaje esta truncado: faltan datos del cuerpo o de un adjunto.");
        }

        byte[] resultado = new byte[cantidad];
        Array.Copy(datos, posicion, resultado, 0, cantidad);
        posicion += cantidad;
        return resultado;
    }

    private static void SaltarCrlfOpcional(byte[] datos, ref int posicion)
    {
        if (posicion + 1 < datos.Length && datos[posicion] == (byte)'\r' && datos[posicion + 1] == (byte)'\n')
        {
            posicion += 2;
        }
    }

    private static string Limpiar(string? texto)
    {
        return (texto ?? string.Empty).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
    }

    private static string NormalizarSaltos(string texto)
    {
        return texto.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", "\n", StringComparison.Ordinal).Replace("\n", Crlf, StringComparison.Ordinal);
    }
}
