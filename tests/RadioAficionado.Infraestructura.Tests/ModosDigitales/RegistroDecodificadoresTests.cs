using FluentAssertions;
using Moq;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales;

namespace RadioAficionado.Infraestructura.Tests.ModosDigitales;

/// <summary>
/// Tests unitarios para el registro central de decodificadores digitales.
/// </summary>
public class RegistroDecodificadoresTests
{
    private Mock<IDecodificadorDigital> CrearMockDecodificador(ModoOperacion modo)
    {
        Mock<IDecodificadorDigital> mock = new();
        mock.Setup(d => d.Modo).Returns(modo);
        return mock;
    }

    [Fact]
    public void ObtenerTodos_SinDecodificadores_DevuelveVacio()
    {
        // Arrange
        RegistroDecodificadores registro = new();

        // Act
        IReadOnlyList<IDecodificadorDigital> resultado = registro.ObtenerTodos();

        // Assert
        resultado.Should().BeEmpty();
    }

    [Fact]
    public void Registrar_UnDecodificador_ObtenerTodosLoDevuelve()
    {
        // Arrange
        RegistroDecodificadores registro = new();
        Mock<IDecodificadorDigital> mockFt8 = CrearMockDecodificador(ModoOperacion.FT8);

        // Act
        registro.Registrar(mockFt8.Object);
        IReadOnlyList<IDecodificadorDigital> resultado = registro.ObtenerTodos();

        // Assert
        resultado.Should().HaveCount(1);
        resultado[0].Modo.Should().Be(ModoOperacion.FT8);
    }

    [Fact]
    public void Registrar_MultiplesDecodificadores_ObtenerTodosDevuelveTodos()
    {
        // Arrange
        RegistroDecodificadores registro = new();
        Mock<IDecodificadorDigital> mockFt8 = CrearMockDecodificador(ModoOperacion.FT8);
        Mock<IDecodificadorDigital> mockRtty = CrearMockDecodificador(ModoOperacion.RTTY);
        Mock<IDecodificadorDigital> mockPsk = CrearMockDecodificador(ModoOperacion.PSK);

        // Act
        registro.Registrar(mockFt8.Object);
        registro.Registrar(mockRtty.Object);
        registro.Registrar(mockPsk.Object);
        IReadOnlyList<IDecodificadorDigital> resultado = registro.ObtenerTodos();

        // Assert
        resultado.Should().HaveCount(3);
    }

    [Fact]
    public void Registrar_DecodificadorNull_LanzaExcepcion()
    {
        // Arrange
        RegistroDecodificadores registro = new();

        // Act
        Action accion = () => registro.Registrar(null!);

        // Assert
        accion.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ObtenerPorModo_ModoExistente_DevuelveDecodificador()
    {
        // Arrange
        RegistroDecodificadores registro = new();
        Mock<IDecodificadorDigital> mockRtty = CrearMockDecodificador(ModoOperacion.RTTY);
        registro.Registrar(mockRtty.Object);

        // Act
        IDecodificadorDigital? resultado = registro.ObtenerPorModo(ModoOperacion.RTTY);

        // Assert
        resultado.Should().NotBeNull();
        resultado!.Modo.Should().Be(ModoOperacion.RTTY);
    }

    [Fact]
    public void ObtenerPorModo_ModoInexistente_DevuelveNull()
    {
        // Arrange
        RegistroDecodificadores registro = new();
        Mock<IDecodificadorDigital> mockFt8 = CrearMockDecodificador(ModoOperacion.FT8);
        registro.Registrar(mockFt8.Object);

        // Act
        IDecodificadorDigital? resultado = registro.ObtenerPorModo(ModoOperacion.CW);

        // Assert
        resultado.Should().BeNull();
    }

    [Fact]
    public void ObtenerModosDisponibles_DevuelveModosSinDuplicados()
    {
        // Arrange
        RegistroDecodificadores registro = new();
        Mock<IDecodificadorDigital> mockFt8 = CrearMockDecodificador(ModoOperacion.FT8);
        Mock<IDecodificadorDigital> mockFt4 = CrearMockDecodificador(ModoOperacion.FT4);
        Mock<IDecodificadorDigital> mockRtty = CrearMockDecodificador(ModoOperacion.RTTY);
        Mock<IDecodificadorDigital> mockPsk = CrearMockDecodificador(ModoOperacion.PSK);

        registro.Registrar(mockFt8.Object);
        registro.Registrar(mockFt4.Object);
        registro.Registrar(mockRtty.Object);
        registro.Registrar(mockPsk.Object);

        // Act
        IReadOnlyList<ModoOperacion> modos = registro.ObtenerModosDisponibles();

        // Assert
        modos.Should().HaveCount(4);
        modos.Should().Contain(ModoOperacion.FT8);
        modos.Should().Contain(ModoOperacion.FT4);
        modos.Should().Contain(ModoOperacion.RTTY);
        modos.Should().Contain(ModoOperacion.PSK);
    }

    [Fact]
    public void ObtenerModosDisponibles_SinDecodificadores_DevuelveVacio()
    {
        // Arrange
        RegistroDecodificadores registro = new();

        // Act
        IReadOnlyList<ModoOperacion> modos = registro.ObtenerModosDisponibles();

        // Assert
        modos.Should().BeEmpty();
    }

    [Fact]
    public void Constructor_ConDecodificadoresIniciales_LosRegistra()
    {
        // Arrange
        Mock<IDecodificadorDigital> mockFt8 = CrearMockDecodificador(ModoOperacion.FT8);
        Mock<IDecodificadorDigital> mockRtty = CrearMockDecodificador(ModoOperacion.RTTY);
        List<IDecodificadorDigital> iniciales = new() { mockFt8.Object, mockRtty.Object };

        // Act
        RegistroDecodificadores registro = new(iniciales);
        IReadOnlyList<IDecodificadorDigital> resultado = registro.ObtenerTodos();

        // Assert
        resultado.Should().HaveCount(2);
    }

    [Fact]
    public void Constructor_ConDecodificadoresNull_LanzaExcepcion()
    {
        // Act
        Action accion = () => new RegistroDecodificadores(null!);

        // Assert
        accion.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ObtenerPorModo_MultiplesDecodificadoresMismoModo_DevuelvePrimero()
    {
        // Arrange
        RegistroDecodificadores registro = new();
        Mock<IDecodificadorDigital> mock1 = CrearMockDecodificador(ModoOperacion.FT8);
        Mock<IDecodificadorDigital> mock2 = CrearMockDecodificador(ModoOperacion.FT8);
        registro.Registrar(mock1.Object);
        registro.Registrar(mock2.Object);

        // Act
        IDecodificadorDigital? resultado = registro.ObtenerPorModo(ModoOperacion.FT8);

        // Assert
        resultado.Should().NotBeNull();
        resultado.Should().BeSameAs(mock1.Object);
    }

    [Fact]
    public void ObtenerPorSubModo_PskCompartenModo_CadaUnoSeAlcanzaPorSuSubModo()
    {
        // Arrange: PSK31 y PSK250 comparten Modo = PSK; por modo solo se ve el primero.
        RegistroDecodificadores registro = new();
        registro.Registrar(new RadioAficionado.Nativo.ModosDigitales.Psk31.DecodificadorPsk31());
        registro.Registrar(new RadioAficionado.Nativo.ModosDigitales.Psk250.DecodificadorPsk250());

        // Act
        IDecodificadorDigital? psk250 = registro.ObtenerPorSubModo(SubModoOperacion.PSK250);
        IDecodificadorDigital? psk = registro.ObtenerPorModo(ModoOperacion.PSK);

        // Assert
        psk250.Should().BeOfType<RadioAficionado.Nativo.ModosDigitales.Psk250.DecodificadorPsk250>();
        psk.Should().BeOfType<RadioAficionado.Nativo.ModosDigitales.Psk31.DecodificadorPsk31>();
    }

    [Fact]
    public void ObtenerPorSubModo_SubModoSoportado_DevuelveSuDecodificador()
    {
        // Arrange
        RegistroDecodificadores registro = new();
        registro.Registrar(new RadioAficionado.Nativo.ModosDigitales.Olivia.DecodificadorOlivia());

        // Act
        IDecodificadorDigital? resultado = registro.ObtenerPorSubModo(SubModoOperacion.OLIVIA_16_500);

        // Assert
        resultado.Should().NotBeNull();
    }

    [Theory]
    [InlineData("PSK63")]
    [InlineData("psk125")]
    [InlineData("Qpsk31")]
    [InlineData("PSK")]
    public void ObtenerPorNombre_ModoOSubModo_DevuelveUnDecodificador(string nombre)
    {
        // Arrange
        RegistroDecodificadores registro = new();
        registro.Registrar(new RadioAficionado.Nativo.ModosDigitales.Psk31.DecodificadorPsk31());
        registro.Registrar(new RadioAficionado.Nativo.ModosDigitales.Psk63.DecodificadorPsk63());
        registro.Registrar(new RadioAficionado.Nativo.ModosDigitales.Psk125.DecodificadorPsk125());
        registro.Registrar(new RadioAficionado.Nativo.ModosDigitales.Qpsk31.DecodificadorQpsk31());
        IRegistroDecodificadores interfaz = registro;

        // Act
        IDecodificadorDigital? resultado = interfaz.ObtenerPorNombre(nombre);

        // Assert
        resultado.Should().NotBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("NoExiste")]
    [InlineData("999")]
    public void ObtenerPorNombre_Invalido_DevuelveNull(string nombre)
    {
        // Arrange
        IRegistroDecodificadores registro = new RegistroDecodificadores();

        // Act
        IDecodificadorDigital? resultado = registro.ObtenerPorNombre(nombre);

        // Assert
        resultado.Should().BeNull();
    }

    [Fact]
    public void ObtenerPorNombre_Psk63_DevuelveElDecodificadorDePsk63()
    {
        // Arrange
        RegistroDecodificadores registro = new();
        registro.Registrar(new RadioAficionado.Nativo.ModosDigitales.Psk31.DecodificadorPsk31());
        registro.Registrar(new RadioAficionado.Nativo.ModosDigitales.Psk63.DecodificadorPsk63());
        IRegistroDecodificadores interfaz = registro;

        // Act
        IDecodificadorDigital? resultado = interfaz.ObtenerPorNombre("PSK63");

        // Assert
        resultado!.SubModosSoportados.Should().ContainSingle().Which.Should().Be(SubModoOperacion.PSK63);
    }
}
