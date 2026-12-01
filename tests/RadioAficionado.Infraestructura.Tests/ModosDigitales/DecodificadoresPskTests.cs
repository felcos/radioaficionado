using FluentAssertions;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Nativo.ModosDigitales;
using RadioAficionado.Nativo.ModosDigitales.Psk;
using RadioAficionado.Nativo.ModosDigitales.Psk125;
using RadioAficionado.Nativo.ModosDigitales.Psk250;
using RadioAficionado.Nativo.ModosDigitales.Psk31;
using RadioAficionado.Nativo.ModosDigitales.Psk63;

namespace RadioAficionado.Infraestructura.Tests.ModosDigitales;

/// <summary>Decodificadores PSK31, PSK63, PSK125 y PSK250 sobre el nucleo comun, con texto modulado por el modulador de referencia.</summary>
public class DecodificadoresPskTests
{
    private const int Tasa = 12_000;

    private static async Task<string> DecodificarAsync(IDecodificadorDigital decodificador, short[] audio)
    {
        List<string> textos = new();
        decodificador.MensajeDecodificadoRecibido += (_, m) => textos.Add(m.Texto);
        await decodificador.IniciarAsync();
        const int bloque = 2400;
        for (int i = 0; i < audio.Length; i += bloque)
        {
            short[] parte = audio.AsSpan(i, Math.Min(bloque, audio.Length - i)).ToArray();
            await decodificador.ProcesarAudioAsync(new MuestraAudio(parte, Tasa, DateTimeOffset.UtcNow));
        }

        await decodificador.DetenerAsync();
        return string.Join(" | ", textos);
    }

    [Fact]
    public async Task Psk31_TextoConSaltoDeLinea_EmiteElMensaje()
    {
        // Arrange
        short[] audio = CodificadorBpsk.Modular("CQ CQ DE EA1XYZ\n", Tasa, 1000.0, 31.25, retrasoMuestras: 211);
        using DecodificadorPsk31 decodificador = new();

        // Act
        string texto = await DecodificarAsync(decodificador, audio);

        // Assert
        texto.Should().Contain("CQ CQ DE EA1XYZ");
    }

    [Fact]
    public async Task Psk31_TextoSinSaltoDeLinea_SeEmiteAlCesarLaPortadora()
    {
        // Arrange: sin '\n' y con silencio detras; el mensaje sale al perder la portadora o al detener.
        short[] senal = CodificadorBpsk.Modular("73 DE EA1XYZ", Tasa, 1000.0, 31.25);
        short[] audio = new short[senal.Length + (Tasa * 2)];
        Array.Copy(senal, audio, senal.Length);
        using DecodificadorPsk31 decodificador = new();

        // Act
        string texto = await DecodificarAsync(decodificador, audio);

        // Assert
        texto.Should().Be("73 DE EA1XYZ");
    }

    [Fact]
    public async Task Psk63_DecodificaElTexto()
    {
        // Arrange
        short[] audio = CodificadorBpsk.Modular("QRZ DE EA1XYZ\n", Tasa, 1000.0 + 3.0, 62.5, simbolosDeReposo: 80, retrasoMuestras: 33);
        using DecodificadorPsk63 decodificador = new();

        // Act
        string texto = await DecodificarAsync(decodificador, audio);

        // Assert
        texto.Should().Contain("QRZ DE EA1XYZ");
    }

    [Fact]
    public async Task Psk125_DecodificaElTexto()
    {
        // Arrange
        short[] audio = CodificadorBpsk.Modular("TNX FER QSO\n", Tasa, 1000.0 - 6.0, 125.0, simbolosDeReposo: 100, retrasoMuestras: 70);
        using DecodificadorPsk125 decodificador = new();

        // Act
        string texto = await DecodificarAsync(decodificador, audio);

        // Assert
        texto.Should().Contain("TNX FER QSO");
    }

    [Fact]
    public async Task Psk250_DecodificaElTexto()
    {
        // Arrange
        short[] audio = CodificadorBpsk.Modular("EA1XYZ DE EA2ABC\n", Tasa, 1000.0 + 20.0, 250.0, simbolosDeReposo: 200, retrasoMuestras: 9);
        using DecodificadorPsk250 decodificador = new();

        // Act
        string texto = await DecodificarAsync(decodificador, audio);

        // Assert
        texto.Should().Contain("EA1XYZ DE EA2ABC");
    }

    [Fact]
    public async Task Psk31_Silencio_NoEmiteNada()
    {
        // Arrange
        using DecodificadorPsk31 decodificador = new();

        // Act
        string texto = await DecodificarAsync(decodificador, new short[Tasa * 3]);

        // Assert
        texto.Should().BeEmpty();
    }

    [Fact]
    public async Task Psk31_MensajeLleva_SubModoYFrecuenciaConAfc()
    {
        // Arrange
        short[] audio = CodificadorBpsk.Modular("HOLA\n", Tasa, 1005.0, 31.25, simbolosDeReposo: 80);
        using DecodificadorPsk31 decodificador = new();
        MensajeDecodificado? recibido = null;
        decodificador.MensajeDecodificadoRecibido += (_, m) => recibido = m;
        await decodificador.IniciarAsync();

        // Act
        await decodificador.ProcesarAudioAsync(new MuestraAudio(audio, Tasa, DateTimeOffset.UtcNow));

        // Assert
        recibido.Should().NotBeNull();
        recibido!.SubModo.Should().Be(SubModoOperacion.PSK31);
        recibido.FrecuenciaAudioHz.Should().BeInRange(1003, 1007);
    }

    [Theory]
    [InlineData(SubModoOperacion.PSK31)]
    [InlineData(SubModoOperacion.PSK63)]
    [InlineData(SubModoOperacion.PSK125)]
    [InlineData(SubModoOperacion.PSK250)]
    public void Registro_CadaVelocidadPskSeAlcanzaPorSuSubModo(SubModoOperacion subModo)
    {
        // Arrange
        RegistroDecodificadores registro = new(new IDecodificadorDigital[]
        {
            new DecodificadorPsk31(), new DecodificadorPsk63(), new DecodificadorPsk125(), new DecodificadorPsk250(),
        });

        // Act
        IDecodificadorDigital? resultado = registro.ObtenerPorSubModo(subModo);

        // Assert
        resultado.Should().NotBeNull();
        resultado!.SubModosSoportados.Should().Contain(subModo);
    }
}
