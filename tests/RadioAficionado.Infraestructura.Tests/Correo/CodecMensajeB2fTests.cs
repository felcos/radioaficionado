using System.Text;
using FluentAssertions;
using RadioAficionado.Dominio.Correo;
using RadioAficionado.Infraestructura.Correo;

namespace RadioAficionado.Infraestructura.Tests.Correo;

public sealed class CodecMensajeB2fTests
{
    private readonly CodecMensajeB2f _codec = new();

    private static MensajeCorreo Ejemplo()
    {
        MensajeCorreo mensaje = new()
        {
            Mid = "ABC123DEF456",
            Origen = "EA4ABC",
            Asunto = "Informe ñandú",
            Cuerpo = "Linea uno\nLinea dos con acentos: áéíóú",
            Fecha = new DateTimeOffset(2026, 11, 25, 10, 30, 0, TimeSpan.Zero),
            Destinos = ["EA4DEF", "EA4GHI"],
            Copia = ["usuario@ejemplo.org"]
        };
        mensaje.Adjuntos.Add(new AdjuntoCorreo { Nombre = "datos.bin", Contenido = [0, 1, 2, 13, 10, 255] });
        return mensaje;
    }

    [Fact]
    public void EscribirYLeer_IdaYVuelta_ConservaTodosLosCampos()
    {
        // Arrange
        MensajeCorreo original = Ejemplo();

        // Act
        MensajeCorreo leido = _codec.Leer(_codec.Escribir(original));

        // Assert
        leido.Mid.Should().Be("ABC123DEF456");
        leido.Origen.Should().Be("EA4ABC");
        leido.Asunto.Should().Be("Informe ñandú");
        leido.Cuerpo.Should().Be(original.Cuerpo);
        leido.Destinos.Should().Equal("EA4DEF", "EA4GHI");
        leido.Copia.Should().Equal("usuario@ejemplo.org");
        leido.Fecha.Should().Be(original.Fecha);
        leido.Adjuntos.Should().ContainSingle().Which.Contenido.Should().Equal(0, 1, 2, 13, 10, 255);
    }

    [Fact]
    public void Escribir_FormatoDeCabeceras_UsaCrlfYLongitudDeCuerpoEnBytes()
    {
        // Arrange
        MensajeCorreo mensaje = Ejemplo();

        // Act
        string texto = Encoding.Latin1.GetString(_codec.Escribir(mensaje));

        // Assert
        texto.Should().StartWith("Mid: ABC123DEF456\r\nBody: ");
        texto.Should().Contain("\r\nFile: 6 datos.bin\r\n\r\n");
        texto.Should().Contain("\r\nDate: 2026/11/25 10:30\r\n");
    }

    [Fact]
    public void Escribir_SinIdentificador_Lanza()
    {
        // Arrange
        MensajeCorreo mensaje = Ejemplo();
        mensaje.Mid = null;

        // Act
        Action accion = () => _codec.Escribir(mensaje);

        // Assert
        accion.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Leer_MensajeTruncado_LanzaFormatException()
    {
        // Arrange
        byte[] datos = _codec.Escribir(Ejemplo());
        byte[] truncado = datos[..(datos.Length - 4)];

        // Act
        Action accion = () => _codec.Leer(truncado);

        // Assert
        accion.Should().Throw<FormatException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("esto no es un mensaje")]
    [InlineData("Mid: ABC\r\nFrom: X\r\n\r\n")]
    [InlineData("Mid: ABCDEFGHIJKLM\r\nBody: 0\r\nFrom: X\r\n\r\n\r\n")]
    [InlineData("Mid: ABC\r\nBody: -4\r\nFrom: X\r\n\r\n")]
    public void Leer_ContenidoInvalido_LanzaFormatException(string contenido)
    {
        // Arrange
        byte[] datos = Encoding.Latin1.GetBytes(contenido);

        // Act
        Action accion = () => _codec.Leer(datos);

        // Assert
        accion.Should().Throw<FormatException>();
    }

    [Fact]
    public void Leer_NombreDeAdjuntoConRuta_SeQuedaSoloConElNombre()
    {
        // Arrange
        string cuerpo = "Mid: ABC\r\nBody: 2\r\nFrom: X\r\nFile: 3 ..\\..\\evil.exe\r\n\r\nhi\r\nabc\r\n";

        // Act
        MensajeCorreo leido = _codec.Leer(Encoding.Latin1.GetBytes(cuerpo));

        // Assert
        leido.Adjuntos.Should().ContainSingle().Which.Nombre.Should().Be("evil.exe");
    }

    [Fact]
    public void GenerarMid_ProduceDoceCaracteresValidosYDistintos()
    {
        // Act
        List<string> mids = Enumerable.Range(0, 50).Select(_ => _codec.GenerarMid()).ToList();

        // Assert
        mids.Should().OnlyContain(m => m.Length == 12 && m.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c)));
        mids.Distinct().Count().Should().Be(50);
    }
}
