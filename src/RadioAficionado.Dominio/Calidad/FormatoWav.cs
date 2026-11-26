using System.Text;

namespace RadioAficionado.Dominio.Calidad;

/// <summary>Audio PCM de 16 bits y un canal leido de un WAV.</summary>
/// <param name="Muestras">Muestras.</param>
/// <param name="TasaHz">Tasa de muestreo.</param>
public sealed record AudioWav(short[] Muestras, int TasaHz)
{
    /// <summary>Duracion en segundos.</summary>
    public double DuracionSegundos => TasaHz > 0 ? (double)Muestras.Length / TasaHz : 0;

    /// <summary>
    /// Segundos completos que contienen alguna muestra distinta de cero. WSJT-X deja a veces ficheros con audio solo en el primer
    /// segundo y el resto a cero: no sirven como material de prueba.
    /// </summary>
    /// <returns>Numero de segundos con senal.</returns>
    public int SegundosConSenal()
    {
        if (TasaHz <= 0)
        {
            return 0;
        }

        int segundos = 0;
        int total = Muestras.Length / TasaHz;
        for (int s = 0; s < total; s++)
        {
            bool hay = false;
            int inicio = s * TasaHz;
            for (int i = inicio; i < inicio + TasaHz; i++)
            {
                if (Muestras[i] != 0)
                {
                    hay = true;
                    break;
                }
            }

            if (hay)
            {
                segundos++;
            }
        }

        return segundos;
    }
}

/// <summary>Lectura y escritura minima de WAV PCM de 16 bits mono (formato de las grabaciones de WSJT-X).</summary>
public static class FormatoWav
{
    /// <summary>Lee un WAV PCM de 16 bits mono.</summary>
    /// <param name="ruta">Ruta del fichero.</param>
    /// <returns>El audio.</returns>
    /// <exception cref="InvalidDataException">Si el formato no es PCM de 16 bits mono o el fichero esta cortado.</exception>
    public static AudioWav Leer(string ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            throw new ArgumentException("Ruta vacia.", nameof(ruta));
        }

        byte[] datos = File.ReadAllBytes(ruta);
        return Interpretar(datos);
    }

    /// <summary>Interpreta los bytes de un WAV PCM de 16 bits mono.</summary>
    /// <param name="datos">Contenido del fichero.</param>
    /// <returns>El audio.</returns>
    /// <exception cref="InvalidDataException">Si el formato no es valido.</exception>
    public static AudioWav Interpretar(byte[] datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (datos.Length < 44 || Encoding.ASCII.GetString(datos, 0, 4) != "RIFF" || Encoding.ASCII.GetString(datos, 8, 4) != "WAVE")
        {
            throw new InvalidDataException("No es un WAV RIFF.");
        }

        int posicion = 12;
        int tasa = 0;
        int canales = 0;
        int bits = 0;
        int formato = 0;
        while (posicion + 8 <= datos.Length)
        {
            string id = Encoding.ASCII.GetString(datos, posicion, 4);
            int tamano = BitConverter.ToInt32(datos, posicion + 4);
            int cuerpo = posicion + 8;
            if (id == "fmt " && cuerpo + 16 <= datos.Length)
            {
                formato = BitConverter.ToInt16(datos, cuerpo);
                canales = BitConverter.ToInt16(datos, cuerpo + 2);
                tasa = BitConverter.ToInt32(datos, cuerpo + 4);
                bits = BitConverter.ToInt16(datos, cuerpo + 14);
            }
            else if (id == "data")
            {
                if (formato != 1 || canales != 1 || bits != 16)
                {
                    throw new InvalidDataException($"Formato no admitido (formato {formato}, canales {canales}, bits {bits}): se espera PCM de 16 bits mono.");
                }

                int disponibles = Math.Min(tamano < 0 ? int.MaxValue : tamano, datos.Length - cuerpo);
                int cantidad = disponibles / 2;
                short[] muestras = new short[cantidad];
                Buffer.BlockCopy(datos, cuerpo, muestras, 0, cantidad * 2);
                return new AudioWav(muestras, tasa);
            }

            posicion = cuerpo + tamano + (tamano & 1);
            if (tamano < 0)
            {
                break;
            }
        }

        throw new InvalidDataException("El WAV no contiene bloque de datos.");
    }

    /// <summary>Escribe un WAV PCM de 16 bits mono.</summary>
    /// <param name="ruta">Ruta de salida.</param>
    /// <param name="muestras">Muestras.</param>
    /// <param name="tasaHz">Tasa de muestreo.</param>
    public static void Escribir(string ruta, ReadOnlySpan<short> muestras, int tasaHz)
    {
        if (string.IsNullOrWhiteSpace(ruta))
        {
            throw new ArgumentException("Ruta vacia.", nameof(ruta));
        }

        int bytesDatos = muestras.Length * 2;
        using FileStream flujo = new(ruta, FileMode.Create, FileAccess.Write, FileShare.None);
        using BinaryWriter escritor = new(flujo, Encoding.ASCII, leaveOpen: false);
        escritor.Write(Encoding.ASCII.GetBytes("RIFF"));
        escritor.Write(36 + bytesDatos);
        escritor.Write(Encoding.ASCII.GetBytes("WAVE"));
        escritor.Write(Encoding.ASCII.GetBytes("fmt "));
        escritor.Write(16);
        escritor.Write((short)1);
        escritor.Write((short)1);
        escritor.Write(tasaHz);
        escritor.Write(tasaHz * 2);
        escritor.Write((short)2);
        escritor.Write((short)16);
        escritor.Write(Encoding.ASCII.GetBytes("data"));
        escritor.Write(bytesDatos);
        byte[] crudo = new byte[bytesDatos];
        System.Runtime.InteropServices.MemoryMarshal.AsBytes(muestras).CopyTo(crudo);
        escritor.Write(crudo);
    }
}
