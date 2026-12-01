using FluentAssertions;
using RadioAficionado.Nativo.ModosDigitales.Ft8Gestionado;

namespace RadioAficionado.Infraestructura.Tests.ModosDigitales.Ft8Gestionado;

/// <summary>
/// Pruebas del desempaquetado de mensajes FT8 de 77 bits con vectores de ft8code.exe.
/// </summary>
public class DesempaquetadorMensajeFt8Tests
{
    public static IEnumerable<object[]> Vectores()
    {
        foreach (VectorFt8Referencia vector in VectoresFt8Referencia.Todos)
        {
            yield return new object[] { vector.Texto };
        }
    }

    [Theory]
    [MemberData(nameof(Vectores))]
    public void Desempaquetar_VectorFt8Code_DevuelveElTextoOriginal(string texto)
    {
        // Arrange
        VectorFt8Referencia vector = VectoresFt8Referencia.Todos.Single(v => v.Texto == texto);
        DesempaquetadorMensajeFt8 desempaquetador = new();

        // Act
        ResultadoDesempaquetadoFt8 resultado = desempaquetador.Desempaquetar(VectoresFt8Referencia.ABytes(vector.Bits77));

        // Assert
        resultado.Texto.Should().Be(texto);
    }

    [Fact]
    public void Desempaquetar_MensajeEstandar_ClasificaComoEstandar()
    {
        // Arrange
        DesempaquetadorMensajeFt8 desempaquetador = new();

        // Act
        ResultadoDesempaquetadoFt8 resultado = desempaquetador.Desempaquetar(
            VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[0].Bits77));

        // Assert
        resultado.Tipo.Should().Be(TipoMensajeFt8Gestionado.Estandar);
    }

    [Fact]
    public void Desempaquetar_TextoLibre_ClasificaComoTextoLibre()
    {
        // Arrange
        DesempaquetadorMensajeFt8 desempaquetador = new();
        VectorFt8Referencia vector = VectoresFt8Referencia.Todos.Single(v => v.Texto == "TNX BOB 73 GL");

        // Act
        ResultadoDesempaquetadoFt8 resultado = desempaquetador.Desempaquetar(VectoresFt8Referencia.ABytes(vector.Bits77));

        // Assert
        resultado.Tipo.Should().Be(TipoMensajeFt8Gestionado.TextoLibre);
    }

    [Fact]
    public void Desempaquetar_IndicativoNoEstandar_ClasificaComoNoEstandar()
    {
        // Arrange
        DesempaquetadorMensajeFt8 desempaquetador = new();
        VectorFt8Referencia vector = VectoresFt8Referencia.Todos.Single(v => v.Texto == "CQ PJ4/K1ABC");

        // Act
        ResultadoDesempaquetadoFt8 resultado = desempaquetador.Desempaquetar(VectoresFt8Referencia.ABytes(vector.Bits77));

        // Assert
        resultado.Tipo.Should().Be(TipoMensajeFt8Gestionado.IndicativoNoEstandar);
    }

    [Fact]
    public void Desempaquetar_TipoNoSoportado_DevuelveTextoDeTipoNoSoportadoSinFallar()
    {
        // Arrange: i3 = 5 (bits 74..76 = 101), el resto a cero.
        byte[] carga = new byte[10];
        carga[9] = 0x28;
        DesempaquetadorMensajeFt8 desempaquetador = new();

        // Act
        ResultadoDesempaquetadoFt8 resultado = desempaquetador.Desempaquetar(carga);

        // Assert
        resultado.Texto.Should().Be("<tipo no soportado>");
    }

    [Fact]
    public void Desempaquetar_TipoNoSoportado_MarcaComoNoSoportado()
    {
        // Arrange: i3 = 3 (ARRL RTTY).
        byte[] carga = new byte[10];
        carga[9] = 0x18;
        DesempaquetadorMensajeFt8 desempaquetador = new();

        // Act
        ResultadoDesempaquetadoFt8 resultado = desempaquetador.Desempaquetar(carga);

        // Assert
        resultado.Soportado.Should().BeFalse();
    }

    [Fact]
    public void Desempaquetar_CargaDemasiadoCorta_LanzaArgumentException()
    {
        // Arrange
        DesempaquetadorMensajeFt8 desempaquetador = new();

        // Act
        Action accion = () => desempaquetador.Desempaquetar(new byte[5]);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CalcularHash22_K1ABC_CoincideConHash22CalcDeWsjtx()
    {
        // Arrange (valor de hash22calc.exe de WSJT-X: K1ABC -> 2920267)

        // Act
        uint? hash = DesempaquetadorMensajeFt8.CalcularHash22("K1ABC");

        // Assert
        hash.Should().Be(2920267u);
    }

    [Fact]
    public void CalcularHash22_EA1XYZ_CoincideConHash22CalcDeWsjtx()
    {
        // Arrange (hash22calc.exe: EA1XYZ -> 1155907)

        // Act
        uint? hash = DesempaquetadorMensajeFt8.CalcularHash22("EA1XYZ");

        // Assert
        hash.Should().Be(1155907u);
    }

    [Fact]
    public void CalcularHash22_CaracterNoValido_DevuelveNull()
    {
        // Arrange

        // Act
        uint? hash = DesempaquetadorMensajeFt8.CalcularHash22("K1AB#");

        // Assert
        hash.Should().BeNull();
    }

    [Fact]
    public void Desempaquetar_IndicativoConHashSinRegistrar_MuestraPuntosSuspensivos()
    {
        // Arrange: "<K1ABC> EA1XYZ R-05" (22 bits de hash en el primer indicativo).
        byte[] carga = VectoresFt8Referencia.ABytes("00000100110000001100001100110011011010011111011011101010001111111010101110001");
        DesempaquetadorMensajeFt8 desempaquetador = new();

        // Act
        ResultadoDesempaquetadoFt8 resultado = desempaquetador.Desempaquetar(carga);

        // Assert
        resultado.Texto.Should().Be("<...> EA1XYZ R-05");
    }

    [Fact]
    public void Desempaquetar_IndicativoConHashRegistrado_MuestraElIndicativoEntreCorchetes()
    {
        // Arrange
        byte[] carga = VectoresFt8Referencia.ABytes("00000100110000001100001100110011011010011111011011101010001111111010101110001");
        DesempaquetadorMensajeFt8 desempaquetador = new();
        desempaquetador.RegistrarIndicativo("K1ABC");

        // Act
        ResultadoDesempaquetadoFt8 resultado = desempaquetador.Desempaquetar(carga);

        // Assert
        resultado.Texto.Should().Be("<K1ABC> EA1XYZ R-05");
    }

    [Fact]
    public void Desempaquetar_HashDeIndicativoNoVisto_SigueSinResolverTrasOtrosMensajes()
    {
        // Arrange: primero "W1AW EA1XYZ R-05" (aprende EA1XYZ y W1AW); luego un mensaje con hash de K1ABC no registrado.
        DesempaquetadorMensajeFt8 desempaquetador = new();
        desempaquetador.Desempaquetar(VectoresFt8Referencia.ABytes(VectoresFt8Referencia.Todos[2].Bits77));

        // Act
        ResultadoDesempaquetadoFt8 resultado = desempaquetador.Desempaquetar(
            VectoresFt8Referencia.ABytes("00000100110000001100001100110011011010011111011011101010001111111010101110001"));

        // Assert
        resultado.Texto.Should().Be("<...> EA1XYZ R-05");
    }
}
