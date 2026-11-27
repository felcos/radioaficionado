using System.Text;

namespace RadioAficionado.Dominio.Packet;

/// <summary>
/// Conversor de tramas AX.25: bytes a <see cref="TramaAx25"/> y de vuelta, y trama a texto de APRS (formato TNC2,
/// <c>ORIGEN&gt;DESTINO,REPETIDOR*,WIDE2-1:informacion</c>) y de vuelta.
/// </summary>
/// <remarks>
/// Cada direccion ocupa 7 bytes: 6 caracteres desplazados un bit a la izquierda (relleno de espacios) y un byte con el bit de extension (1 en la
/// ultima direccion), la variante en los bits 1 a 4, los bits reservados 5 y 6 a 1 y el bit 7 (C en destino y origen, H, "ya repetido", en los repetidores).
/// En el texto, la marca <c>*</c> va tras el ultimo repetidor usado; en bytes llevan el bit H todos los usados.
/// El campo de informacion se trata como texto Latin-1 (un byte por caracter) para no perder ningun valor, por ejemplo en Mic-E.
/// </remarks>
public static class ConversorAx25
{
    private const int LongitudDireccion = 7;
    private const int MinimoTrama = (LongitudDireccion * 2) + 1;

    /// <summary>
    /// Decodifica una trama AX.25 cruda.
    /// </summary>
    /// <param name="datos">Bytes de la trama (sin encuadre KISS ni FCS).</param>
    /// <returns>La trama, o null si esta truncada o tiene campos invalidos.</returns>
    public static TramaAx25? Decodificar(ReadOnlySpan<byte> datos)
    {
        if (datos.Length < MinimoTrama)
        {
            return null;
        }

        List<DireccionAx25> direcciones = new(4);
        int posicion = 0;
        bool fin = false;
        while (!fin)
        {
            if (posicion + LongitudDireccion > datos.Length || direcciones.Count >= 2 + TramaAx25.MaximoRepetidores)
            {
                return null;
            }

            DireccionAx25? direccion = DecodificarDireccion(datos.Slice(posicion, LongitudDireccion), out fin);
            if (direccion is null)
            {
                return null;
            }

            direcciones.Add(direccion);
            posicion += LongitudDireccion;
        }

        if (direcciones.Count < 2 || posicion >= datos.Length)
        {
            return null;
        }

        byte control = datos[posicion++];
        byte? pid = null;
        bool llevaPid = (control & 0x01) == 0 || (control & 0xEF) == TramaAx25.ControlUi;
        if (llevaPid)
        {
            if (posicion >= datos.Length)
            {
                return null;
            }

            pid = datos[posicion++];
        }

        byte[] informacion = datos[posicion..].ToArray();

        // Destino y origen: el bit 7 es C (comando/respuesta), no "repetido".
        DireccionAx25 destino = direcciones[0] with { Repetido = false };
        DireccionAx25 origen = direcciones[1] with { Repetido = false };
        IReadOnlyList<DireccionAx25> repetidores = direcciones.Skip(2).ToList().AsReadOnly();
        return new TramaAx25(destino, origen, repetidores, control, pid, informacion);
    }

    /// <summary>
    /// Codifica una trama a bytes AX.25.
    /// </summary>
    /// <param name="trama">Trama a codificar.</param>
    /// <returns>Bytes de la trama.</returns>
    /// <exception cref="ArgumentException">Si la ruta tiene mas de 8 repetidores o un indicativo no valido.</exception>
    public static byte[] Codificar(TramaAx25 trama)
    {
        ArgumentNullException.ThrowIfNull(trama);
        if (trama.Repetidores.Count > TramaAx25.MaximoRepetidores)
        {
            throw new ArgumentException("AX.25 admite como maximo 8 repetidores.", nameof(trama));
        }

        List<byte> salida = new(LongitudDireccion * (2 + trama.Repetidores.Count) + 2 + trama.Informacion.Length);
        // UI: destino con C=1 y origen con C=0 (comando).
        EscribirDireccion(salida, trama.Destino, ultimo: false, bitAlto: true);
        EscribirDireccion(salida, trama.Origen, ultimo: trama.Repetidores.Count == 0, bitAlto: false);
        for (int i = 0; i < trama.Repetidores.Count; i++)
        {
            EscribirDireccion(salida, trama.Repetidores[i], ultimo: i == trama.Repetidores.Count - 1, bitAlto: trama.Repetidores[i].Repetido);
        }

        salida.Add(trama.Control);
        if (trama.Pid is not null)
        {
            salida.Add(trama.Pid.Value);
        }

        salida.AddRange(trama.Informacion);
        return salida.ToArray();
    }

    /// <summary>
    /// Convierte una trama a texto de APRS (formato TNC2) con la ruta y las marcas de repetido.
    /// </summary>
    /// <param name="trama">Trama.</param>
    /// <returns>Texto <c>ORIGEN&gt;DESTINO,RUTA:informacion</c>.</returns>
    public static string ATexto(TramaAx25 trama)
    {
        ArgumentNullException.ThrowIfNull(trama);
        StringBuilder texto = new();
        texto.Append(trama.Origen.TextoSinMarca).Append('>').Append(trama.Destino.TextoSinMarca);

        int ultimoUsado = -1;
        for (int i = 0; i < trama.Repetidores.Count; i++)
        {
            if (trama.Repetidores[i].Repetido)
            {
                ultimoUsado = i;
            }
        }

        for (int i = 0; i < trama.Repetidores.Count; i++)
        {
            texto.Append(',').Append(trama.Repetidores[i].TextoSinMarca);
            if (i == ultimoUsado)
            {
                texto.Append('*');
            }
        }

        texto.Append(':').Append(Encoding.Latin1.GetString(trama.Informacion));
        return texto.ToString();
    }

    /// <summary>
    /// Interpreta un texto de APRS (formato TNC2) como trama UI. Los repetidores hasta el que lleva <c>*</c> quedan marcados como usados.
    /// </summary>
    /// <param name="texto">Texto <c>ORIGEN&gt;DESTINO,RUTA:informacion</c>.</param>
    /// <returns>La trama UI, o null si el texto no es valido en AX.25 (indicativo mayor de 6, variante fuera de 0 a 15, mas de 8 repetidores).</returns>
    public static TramaAx25? DeTexto(string? texto)
    {
        // IsNullOrEmpty intencionado: el valor puede ser legitimamente solo espacios (payload o dato literal); se rechaza solo vacio.
        if (string.IsNullOrEmpty(texto))
        {
            return null;
        }

        int dosPuntos = texto.IndexOf(':');
        int flecha = texto.IndexOf('>');
        if (dosPuntos < 0 || flecha <= 0 || flecha > dosPuntos)
        {
            return null;
        }

        if (!DireccionAx25.TryParse(texto[..flecha], out DireccionAx25? origen))
        {
            return null;
        }

        string[] partes = texto[(flecha + 1)..dosPuntos].Split(',');
        if (!DireccionAx25.TryParse(partes[0], out DireccionAx25? destino))
        {
            return null;
        }

        List<DireccionAx25> repetidores = new();
        int ultimoUsado = -1;
        for (int i = 1; i < partes.Length; i++)
        {
            if (!DireccionAx25.TryParse(partes[i], out DireccionAx25? r))
            {
                return null;
            }

            if (r.Repetido)
            {
                ultimoUsado = i - 1;
            }

            repetidores.Add(r);
        }

        if (repetidores.Count > TramaAx25.MaximoRepetidores)
        {
            return null;
        }

        for (int i = 0; i < repetidores.Count; i++)
        {
            repetidores[i] = repetidores[i] with { Repetido = i <= ultimoUsado };
        }

        byte[] informacion = Encoding.Latin1.GetBytes(texto[(dosPuntos + 1)..]);
        return TramaAx25.CrearUi(origen: origen with { Repetido = false }, destino: destino with { Repetido = false }, repetidores: repetidores.AsReadOnly(), informacion: informacion);
    }

    private static DireccionAx25? DecodificarDireccion(ReadOnlySpan<byte> bytes, out bool ultima)
    {
        ultima = (bytes[6] & 0x01) != 0;
        StringBuilder indicativo = new(6);
        for (int i = 0; i < 6; i++)
        {
            // El bit bajo de cada caracter debe ser 0 (el caracter va desplazado a la izquierda).
            if ((bytes[i] & 0x01) != 0)
            {
                return null;
            }

            char c = (char)(bytes[i] >> 1);
            if (c == ' ')
            {
                continue;
            }

            bool valido = c is (>= 'A' and <= 'Z') or (>= '0' and <= '9');
            if (!valido)
            {
                return null;
            }

            indicativo.Append(c);
        }

        if (indicativo.Length == 0)
        {
            return null;
        }

        int ssid = (bytes[6] >> 1) & 0x0F;
        bool repetido = (bytes[6] & 0x80) != 0;
        return new DireccionAx25(indicativo.ToString(), ssid, repetido);
    }

    private static void EscribirDireccion(List<byte> salida, DireccionAx25 direccion, bool ultimo, bool bitAlto)
    {
        if (direccion.Ssid is < 0 or > 15 || direccion.Indicativo.Length is < 1 or > 6)
        {
            throw new ArgumentException("Direccion AX.25 no valida: " + direccion, nameof(direccion));
        }

        for (int i = 0; i < 6; i++)
        {
            char c = i < direccion.Indicativo.Length ? char.ToUpperInvariant(direccion.Indicativo[i]) : ' ';
            if (!(c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or ' '))
            {
                throw new ArgumentException("Caracter no valido en el indicativo AX.25: " + direccion.Indicativo, nameof(direccion));
            }

            salida.Add((byte)(c << 1));
        }

        byte ssid = (byte)(0x60 | (direccion.Ssid << 1) | (bitAlto ? 0x80 : 0) | (ultimo ? 0x01 : 0));
        salida.Add(ssid);
    }
}
