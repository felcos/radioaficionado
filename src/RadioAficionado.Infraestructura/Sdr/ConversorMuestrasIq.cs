using System.Buffers.Binary;
using RadioAficionado.Dominio.Sdr;

namespace RadioAficionado.Infraestructura.Sdr;

/// <summary>Convierte bytes de muestras IQ en bruto (cu8, cs8, cs16, cf32) a <c>float</c> entrelazado en [-1, 1].</summary>
public static class ConversorMuestrasIq
{
    /// <summary>Bytes que ocupa un valor (I o Q) del formato.</summary>
    /// <param name="formato">Formato.</param>
    /// <returns>Bytes por componente.</returns>
    public static int BytesPorComponente(FormatoMuestraIq formato) => formato switch
    {
        FormatoMuestraIq.Cu8 or FormatoMuestraIq.Cs8 => 1,
        FormatoMuestraIq.Cs16 => 2,
        _ => 4
    };

    /// <summary>Convierte un bloque de bytes (numero entero de componentes) a floats.</summary>
    /// <param name="bytes">Datos en bruto.</param>
    /// <param name="formato">Formato.</param>
    /// <param name="destino">Destino (al menos <c>bytes.Length / BytesPorComponente</c> valores).</param>
    /// <returns>Valores escritos (I y Q contados por separado).</returns>
    public static int Convertir(ReadOnlySpan<byte> bytes, FormatoMuestraIq formato, Span<float> destino)
    {
        int paso = BytesPorComponente(formato);
        int n = bytes.Length / paso;
        switch (formato)
        {
            case FormatoMuestraIq.Cu8:
                for (int i = 0; i < n; i++)
                {
                    destino[i] = (bytes[i] - 127.5f) / 127.5f;
                }

                break;
            case FormatoMuestraIq.Cs8:
                for (int i = 0; i < n; i++)
                {
                    destino[i] = (sbyte)bytes[i] / 128f;
                }

                break;
            case FormatoMuestraIq.Cs16:
                for (int i = 0; i < n; i++)
                {
                    destino[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(2 * i, 2)) / 32768f;
                }

                break;
            default:
                for (int i = 0; i < n; i++)
                {
                    destino[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes.Slice(4 * i, 4));
                }

                break;
        }

        return n;
    }
}
