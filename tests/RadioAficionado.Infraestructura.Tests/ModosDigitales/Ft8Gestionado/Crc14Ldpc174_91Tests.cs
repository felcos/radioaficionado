using FluentAssertions;
using RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

namespace RadioAficionado.Infraestructura.Tests.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Pruebas deterministas del CRC-14 y del codigo LDPC(174,91) de FT8 contra vectores de ft8code.exe de WSJT-X.
/// </summary>
public class Crc14Ldpc174_91Tests
{
    private static string ABits(ReadOnlySpan<byte> bytes, int desde, int cantidad)
    {
        char[] resultado = new char[cantidad];
        for (int i = 0; i < cantidad; i++)
        {
            int bit = desde + i;
            resultado[i] = ((bytes[bit / 8] >> (7 - (bit % 8))) & 1) == 1 ? '1' : '0';
        }

        return new string(resultado);
    }

    public static IEnumerable<object[]> Vectores()
    {
        foreach (VectorFt8Referencia vector in VectoresFt8Referencia.Todos)
        {
            yield return new object[] { vector.Texto };
        }
    }

    private static VectorFt8Referencia Buscar(string texto)
    {
        return VectoresFt8Referencia.Todos.Single(v => v.Texto == texto);
    }

    [Theory]
    [MemberData(nameof(Vectores))]
    public void AnadirCrc_VectorFt8Code_CoincideConElCrcDeReferencia(string texto)
    {
        // Arrange
        VectorFt8Referencia vector = Buscar(texto);
        byte[] carga = VectoresFt8Referencia.ABytes(vector.Bits77);

        // Act
        byte[] a91 = Crc14.AnadirCrc(carga);

        // Assert
        ABits(a91, 77, 14).Should().Be(vector.Crc14);
    }

    [Theory]
    [MemberData(nameof(Vectores))]
    public void Codificar_VectorFt8Code_LaParidadCoincideConLaDeReferencia(string texto)
    {
        // Arrange
        VectorFt8Referencia vector = Buscar(texto);
        byte[] a91 = Crc14.AnadirCrc(VectoresFt8Referencia.ABytes(vector.Bits77));

        // Act
        byte[] codeword = Ldpc174_91.Codificar(a91);

        // Assert
        string paridad = string.Concat(codeword.Skip(91).Select(b => b == 1 ? '1' : '0'));
        paridad.Should().Be(vector.Paridad83);
    }

    [Theory]
    [MemberData(nameof(Vectores))]
    public void GenerarTonos_VectorFt8Code_CoincideConLos79TonosDeReferencia(string texto)
    {
        // Arrange
        VectorFt8Referencia vector = Buscar(texto);

        // Act
        int[] tonos = CodificadorFt8.GenerarTonos(VectoresFt8Referencia.ABytes(vector.Bits77));

        // Assert
        string.Concat(tonos).Should().Be(vector.Tonos);
    }

    [Fact]
    public void EsValido_BloqueConCrcCorrecto_DevuelveTrue()
    {
        // Arrange
        byte[] a91 = Crc14.AnadirCrc(VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[0].Bits77));

        // Act
        bool valido = Crc14.EsValido(a91);

        // Assert
        valido.Should().BeTrue();
    }

    [Fact]
    public void EsValido_BloqueConUnBitAlterado_DevuelveFalse()
    {
        // Arrange
        byte[] a91 = Crc14.AnadirCrc(VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[0].Bits77));
        a91[3] ^= 0x10;

        // Act
        bool valido = Crc14.EsValido(a91);

        // Assert
        valido.Should().BeFalse();
    }

    [Fact]
    public void Extraer_BloqueConCrc_DevuelveElCrcCalculado()
    {
        // Arrange
        byte[] carga = VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[1].Bits77);
        byte[] a91 = Crc14.AnadirCrc(carga);
        byte[] copia = (byte[])a91.Clone();
        copia[9] &= 0xF8;
        copia[10] = 0;

        // Act
        ushort extraido = Crc14.Extraer(a91);

        // Assert
        extraido.Should().Be(Crc14.Calcular(copia, 82));
    }

    [Fact]
    public void ComprobarParidad_CodewordValido_DevuelveCero()
    {
        // Arrange
        byte[] a91 = Crc14.AnadirCrc(VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[2].Bits77));
        byte[] codeword = Ldpc174_91.Codificar(a91);

        // Act
        int errores = Ldpc174_91.ComprobarParidad(codeword);

        // Assert
        errores.Should().Be(0);
    }

    [Fact]
    public void ComprobarParidad_CodewordConUnBitAlterado_DevuelveErrores()
    {
        // Arrange
        byte[] a91 = Crc14.AnadirCrc(VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[2].Bits77));
        byte[] codeword = Ldpc174_91.Codificar(a91);
        codeword[10] ^= 1;

        // Act
        int errores = Ldpc174_91.ComprobarParidad(codeword);

        // Assert
        errores.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Decodificar_CodewordLimpio_RecuperaLosBitsOriginales()
    {
        // Arrange
        byte[] a91 = Crc14.AnadirCrc(VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[3].Bits77));
        byte[] codeword = Ldpc174_91.Codificar(a91);
        float[] llr = codeword.Select(b => b == 1 ? 4f : -4f).ToArray();
        byte[] salida = new byte[174];

        // Act
        int errores = Ldpc174_91.Decodificar(llr, 30, salida);

        // Assert
        errores.Should().Be(0);
        salida.Should().Equal(codeword);
    }

    [Fact]
    public void Decodificar_ConErroresInyectados_LosCorrige()
    {
        // Arrange
        byte[] a91 = Crc14.AnadirCrc(VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[4].Bits77));
        byte[] codeword = Ldpc174_91.Codificar(a91);
        Random azar = new(1234);
        float[] llr = new float[174];
        for (int i = 0; i < 174; i++)
        {
            llr[i] = codeword[i] == 1 ? 4f : -4f;
        }

        // 12 bits con la decision equivocada pero poca confianza.
        HashSet<int> alterados = new();
        while (alterados.Count < 12)
        {
            alterados.Add(azar.Next(174));
        }

        foreach (int i in alterados)
        {
            llr[i] = codeword[i] == 1 ? -1.5f : 1.5f;
        }

        byte[] salida = new byte[174];

        // Act
        int errores = Ldpc174_91.Decodificar(llr, 50, salida);

        // Assert
        errores.Should().Be(0);
        salida.Should().Equal(codeword);
    }

    [Fact]
    public void Decodificar_RuidoPuro_NoConverge()
    {
        // Arrange
        Random azar = new(99);
        float[] llr = new float[174];
        for (int i = 0; i < 174; i++)
        {
            llr[i] = (float)((azar.NextDouble() * 2.0) - 1.0) * 5f;
        }

        byte[] salida = new byte[174];

        // Act
        int errores = Ldpc174_91.Decodificar(llr, 30, salida);

        // Assert
        errores.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Decodificar_AbandonoTemprano_RuidoPuroDevuelveErrores()
    {
        // Arrange
        Random azar = new(7);
        float[] llr = new float[174];
        for (int i = 0; i < 174; i++)
        {
            llr[i] = (float)((azar.NextDouble() * 2.0) - 1.0) * 5f;
        }

        byte[] salida = new byte[174];

        // Act
        int errores = Ldpc174_91.Decodificar(llr, 30, salida, 30, 5);

        // Assert
        errores.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Codificar_BloqueDeNoventaYUnBits_LosPrimerosNoventaYUnBitsSonSistematicos()
    {
        // Arrange
        byte[] a91 = Crc14.AnadirCrc(VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[5].Bits77));

        // Act
        byte[] codeword = Ldpc174_91.Codificar(a91);

        // Assert
        string.Concat(codeword.Take(91).Select(b => b == 1 ? '1' : '0')).Should().Be(ABits(a91, 0, 91));
    }
}
